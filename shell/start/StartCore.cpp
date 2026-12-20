#include <windows.h>
#include <aclapi.h>
#include <sddl.h>
#undef GetCurrentTime
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Data.Json.h>
#include <algorithm>
#include <cwctype>
#include <utility>
#include <cmath>
#include "StartCore.h"

using namespace winrt::Windows::Data::Json;

namespace KosStart
{
    std::vector<std::wstring> DefaultPins()
    {
        return { L"KOS Toolbox", L"KOS Governor", L"KOS Firewall", L"File Explorer", L"Settings", L"Task Manager", L"Terminal" };
    }

    const wchar_t* LayoutName(LayoutKind layout) { return layout == LayoutKind::B1 ? L"B1" : layout == LayoutKind::B3 ? L"B3" : L"B5c"; }

    static bool KnownQuick(const std::wstring& id)
    {
        return std::any_of(std::begin(QuickIds), std::end(QuickIds), [&](const wchar_t* q) { return id == q; });
    }

    Config ParseConfig(const std::wstring& json)
    {
        Config c;
        c.Pins = DefaultPins();
        JsonObject root{ nullptr };
        if (json.empty() || !JsonObject::TryParse(json, root)) return c;
        try
        {
            if (!root.HasKey(L"version") || root.GetNamedValue(L"version").ValueType() != JsonValueType::Number || root.GetNamedNumber(L"version") != 1) return c;
            if (root.HasKey(L"layout") && root.GetNamedValue(L"layout").ValueType() == JsonValueType::String)
            {
                const std::wstring l{ root.GetNamedString(L"layout") };
                c.Layout = l == L"B1" ? LayoutKind::B1 : l == L"B3" ? LayoutKind::B3 : LayoutKind::B5c;
            }
            if (root.HasKey(L"animations") && root.GetNamedValue(L"animations").ValueType() == JsonValueType::String)
            {
                const std::wstring a{ root.GetNamedString(L"animations") };
                c.Animations = a == L"on" ? Motion::On : a == L"off" ? Motion::Off : Motion::Kos;
            }
            if (root.HasKey(L"quick") && root.GetNamedValue(L"quick").ValueType() == JsonValueType::Array)
            {
                std::vector<std::wstring> quick;
                for (const auto& v : root.GetNamedArray(L"quick"))
                    if (v.ValueType() == JsonValueType::String)
                        if (std::wstring id{ v.GetString() }; KnownQuick(id) && std::find(quick.begin(), quick.end(), id) == quick.end() && quick.size() < 4) quick.push_back(id);
                c.Quick = quick; // an empty list is a choice: no quick buttons
            }
            if (root.HasKey(L"folders") && root.GetNamedValue(L"folders").ValueType() == JsonValueType::Array)
            {
                Config read;
                read.Folders.clear();
                for (const auto& v : root.GetNamedArray(L"folders"))
                    if (v.ValueType() == JsonValueType::String) AddFolder(read, std::wstring(v.GetString()));
                c.Folders = read.Folders; // an empty list is a choice: no folders
                c.FoldersFromFile = true;
            }
            if (root.HasKey(L"pins") && root.GetNamedValue(L"pins").ValueType() == JsonValueType::Array)
            {
                std::vector<std::wstring> pins;
                for (const auto& v : root.GetNamedArray(L"pins"))
                    if (v.ValueType() == JsonValueType::String)
                        if (std::wstring id{ v.GetString() }; !id.empty() && id.size() < 1024 && (id.rfind(GamePrefix, 0) != 0 || GamePinOk(id))
                            && std::find(pins.begin(), pins.end(), id) == pins.end() && pins.size() < 24) pins.push_back(id);
                c.Pins = pins;
                c.PinsFromFile = true;
            }
        }
        catch (...) { Config d; d.Pins = DefaultPins(); return d; } // a value of a type the checks above missed
        return c;
    }

    std::wstring WriteConfig(const Config& config)
    {
        JsonObject root;
        root.SetNamedValue(L"version", JsonValue::CreateNumberValue(1));
        root.SetNamedValue(L"layout", JsonValue::CreateStringValue(LayoutName(config.Layout)));
        root.SetNamedValue(L"animations", JsonValue::CreateStringValue(config.Animations == Motion::On ? L"on" : config.Animations == Motion::Off ? L"off" : L"kos"));
        JsonArray quick, pins;
        for (auto& q : config.Quick) quick.Append(JsonValue::CreateStringValue(q));
        for (auto& p : config.Pins) pins.Append(JsonValue::CreateStringValue(p));
        root.SetNamedValue(L"quick", quick);
        root.SetNamedValue(L"pins", pins);
        if (config.FoldersFromFile) // the default list stays unwritten, so a later default reaches it
        {
            JsonArray folders;
            for (auto& f : config.Folders) folders.Append(JsonValue::CreateStringValue(f));
            root.SetNamedValue(L"folders", folders);
        }
        return std::wstring(root.Stringify());
    }

    bool UsableFolder(const std::wstring& folder)
    {
        if (std::any_of(std::begin(FolderNames), std::end(FolderNames), [&](const wchar_t* n) { return folder == n; })) return true;
        return folder.size() < 1024 && DrivePath(folder) && folder.find(L'\n') == std::wstring::npos;
    }

    bool AddFolder(Config& config, const std::wstring& folder)
    {
        if (!UsableFolder(folder) || config.Folders.size() >= MaxFolders) return false;
        auto key = [](std::wstring f) { while (f.size() > 3 && (f.back() == L'\\' || f.back() == L'/')) f.pop_back(); for (auto& ch : f) { ch = towlower(ch); if (ch == L'/') ch = L'\\'; } return f; };
        const auto k = key(folder);
        if (std::any_of(config.Folders.begin(), config.Folders.end(), [&](const std::wstring& f) { return key(f) == k; })) return false;
        config.Folders.push_back(folder);
        config.FoldersFromFile = true;
        return true;
    }

    bool RemoveFolder(Config& config, size_t index)
    {
        if (index >= config.Folders.size()) return false;
        config.Folders.erase(config.Folders.begin() + static_cast<std::ptrdiff_t>(index));
        config.FoldersFromFile = true;
        return true;
    }

    bool AnimationsOn(const Config& config, const std::wstring& toolboxSettings)
    {
        if (config.Animations != Motion::Kos) return config.Animations == Motion::On;
        JsonObject root{ nullptr };
        if (toolboxSettings.empty() || !JsonObject::TryParse(toolboxSettings, root)) return true;
        return !root.HasKey(L"EnableAnimations") || root.GetNamedValue(L"EnableAnimations").ValueType() != JsonValueType::Boolean || root.GetNamedBoolean(L"EnableAnimations");
    }

    static std::wstring Lower(const std::wstring& s)
    {
        std::wstring r(s);
        if (!r.empty()) CharLowerBuffW(r.data(), static_cast<DWORD>(r.size()));
        return r;
    }

    static bool WordStarts(const std::wstring& name, const std::wstring& q)
    {
        for (size_t i = 0; i + q.size() <= name.size(); i++)
            if ((i == 0 || !std::iswalnum(name[i - 1])) && name.compare(i, q.size(), q) == 0) return true;
        return false;
    }

    std::vector<int> Rank(const std::wstring& query, const std::vector<Item>& items, int max)
    {
        std::wstring q = Lower(query);
        q.erase(0, q.find_first_not_of(L' '));
        q.erase(q.find_last_not_of(L' ') + 1);
        std::vector<std::pair<int, int>> hits; // score, index
        if (q.empty()) return {};
        Command command;
        const bool isCommand = ParseCommand(q, command);
        for (int i = 0; i < static_cast<int>(items.size()); i++)
        {
            const auto n = Lower(items[i].Name);
            if (items[i].What == Kind::Command)
            {
                bool exact = false;
                if (isCommand) for (const auto& file : CommandFiles(command.Name)) exact = exact || file == n;
                if (exact) hits.emplace_back(command.Arguments.empty() ? -1 : -2, i); // -2: placed once the rest is known
                continue;
            }
            const int score = n.compare(0, q.size(), q) == 0 ? 0 : WordStarts(n, q) ? 1 : n.find(q) != std::wstring::npos ? 2 : Lower(items[i].Keys).find(q) != std::wstring::npos ? 3 : -1;
            if (score >= 0) hits.emplace_back(score, i);
        }
        // A command with arguments: first when nothing else matches the whole query, else last.
        const bool others = std::any_of(hits.begin(), hits.end(), [](auto& h) { return h.first >= 0; });
        for (auto& h : hits) if (h.first == -2) h.first = others ? 4 : -1;
        const auto order = [](Kind k) { return k == Kind::App ? 0 : k == Kind::Game ? 1 : static_cast<int>(k) + 1; }; // games right after apps
        std::stable_sort(hits.begin(), hits.end(), [&](auto& a, auto& b)
        {
            if (a.first != b.first) return a.first < b.first;
            if (items[a.second].What != items[b.second].What) return order(items[a.second].What) < order(items[b.second].What);
            return CompareStringOrdinal(items[a.second].Name.c_str(), -1, items[b.second].Name.c_str(), -1, TRUE) == CSTR_LESS_THAN;
        });
        std::vector<int> result;
        for (auto& h : hits) { if (static_cast<int>(result.size()) >= max) break; result.push_back(h.second); }
        return result;
    }

    const wchar_t* const CommandExtensions[] = { L".msc", L".exe", L".com", L".bat", L".cmd", L".cpl" };

    bool DrivePath(const std::wstring& path)
    {
        return path.size() >= 3 && ((path[0] >= L'A' && path[0] <= L'Z') || (path[0] >= L'a' && path[0] <= L'z')) && path[1] == L':' && (path[2] == L'\\' || path[2] == L'/');
    }

    std::wstring FindCommand(const std::wstring& dirs, const std::wstring& name, const std::function<bool(const std::wstring&)>& isFile)
    {
        const auto files = CommandFiles(name);
        for (size_t at = 0; at < dirs.size();)
        {
            auto end = dirs.find(L';', at);
            if (end == std::wstring::npos) end = dirs.size();
            std::wstring dir = dirs.substr(at, end - at);
            at = end + 1;
            if (dir.empty()) continue;
            if (dir.back() != L'\\' && dir.back() != L'/') dir += L'\\';
            for (const auto& file : files) if (isFile(dir + file)) return dir + file;
        }
        return {};
    }

    std::wstring CommandDirs(const std::wstring& system, const std::wstring& windows, const std::wstring& path, const std::function<bool(wchar_t)>& remote)
    {
        std::wstring dirs = system + L";" + windows;
        for (size_t at = 0; at <= path.size();)
        {
            auto end = path.find(L';', at);
            if (end == std::wstring::npos) end = path.size();
            std::wstring dir = path.substr(at, end - at);
            dir.erase(0, dir.find_first_not_of(L" \""));
            dir.erase(dir.find_last_not_of(L" \"") + 1);
            if (DrivePath(dir) && !remote(dir[0])) dirs += L";" + dir;
            at = end + 1;
        }
        return dirs;
    }

    bool ParseCommand(const std::wstring& query, Command& command)
    {
        std::wstring q = query;
        q.erase(0, q.find_first_not_of(L' '));
        q.erase(q.find_last_not_of(L' ') + 1);
        const auto space = q.find(L' ');
        const std::wstring name = Lower(q.substr(0, space));
        if (name.size() < 2 || name.find_first_of(L"\\/:*?\"<>|") != std::wstring::npos || name.front() == L'.' || name.back() == L'.') return false;
        if (const auto dot = name.rfind(L'.'); dot != std::wstring::npos)
        {
            bool known = false;
            for (auto e : CommandExtensions) known = known || name.compare(dot, std::wstring::npos, e) == 0;
            if (!known) return false;
        }
        command.Name = name;
        command.Arguments = space == std::wstring::npos ? L"" : q.substr(q.find_first_not_of(L' ', space));
        return true;
    }

    std::vector<std::wstring> CommandFiles(const std::wstring& name)
    {
        const auto n = Lower(name);
        if (n.rfind(L'.') != std::wstring::npos) return { n };
        std::vector<std::wstring> files;
        for (auto e : CommandExtensions) files.push_back(n + e);
        return files;
    }

    KeyAction WinKeyStep(WinKeys& state, unsigned vk, bool down, bool injected, bool menuThere, bool maskSent, unsigned held)
    {
        if (injected) return KeyAction::Pass; // the mask, and the Win tap that opens Windows' menu when KOS Start can't
        if (vk == 0) { if (down && state.Down) state.Other = true; return KeyAction::Pass; } // a click while Win is held: a shortcut
        const bool win = vk == VK_LWIN || vk == VK_RWIN;
        if (win && down)
        {
            if (state.Down) return KeyAction::Pass; // auto-repeat
            state.Down = true; state.Other = false;
            return menuThere ? KeyAction::SendMask : KeyAction::Pass;
        }
        if (win)
        {
            const bool alone = state.Down && !state.Other;
            state.Down = state.Other = false;
            return alone && maskSent ? KeyAction::Open : KeyAction::Pass;
        }
        if (down && state.Down) state.Other = true;
        if (vk == VK_ESCAPE)
        {
            const bool ctrlEsc = (held & 7) == 1;
            if (state.Esc && (!down || ctrlEsc)) { state.Esc = down; return KeyAction::Swallow; } // the taken Ctrl+Esc's repeats and up
            state.Esc = false; // a new press (the last one's up was missed)
            if (down && ctrlEsc && !state.Down && menuThere) { state.Esc = true; return KeyAction::OpenSwallow; }
        }
        return KeyAction::Pass;
    }

    void HookSaw(HookWatch& watch, unsigned long long now) { watch.Seen = now; }

    ClaimNext ClaimStep(bool timer, int claim, bool windowsStart)
    {
        if (claim != 1) return timer ? ClaimNext::Wait : ClaimNext::Post; // nothing pending: a timer has nothing to do, a press goes to the menu
        return timer && windowsStart ? ClaimNext::Abandon : ClaimNext::Wait;
    }

    bool RawMissed(HookWatch& watch, unsigned long long now)
    {
        if (now - watch.Seen <= 500) return false;
        watch.Seen = now;
        return true;
    }

    Spot MenuSpot(unsigned edge, int left, int top, int right, int bottom, int width, int height, bool centered, int gap)
    {
        const int x = edge == ABE_RIGHT ? right - width - gap : edge == ABE_LEFT || !centered ? left + gap : (left + right - width) / 2;
        const int y = edge == ABE_BOTTOM ? (std::max)(top + gap, bottom - height - gap) : top + gap;
        return { x, y };
    }

    KosLine KosStateLine(const std::wstring& json, const std::wstring& build, int& changed)
    {
        changed = 0;
        try
        {
            JsonObject o{ nullptr };
            if (json.empty() || !JsonObject::TryParse(json, o) || !o.HasKey(L"build") || !o.HasKey(L"changed")
                || o.GetNamedValue(L"build").ValueType() != JsonValueType::String || o.GetNamedValue(L"changed").ValueType() != JsonValueType::Number)
                return KosLine::NotChecked;
            if (std::wstring(o.GetNamedString(L"build")) != build) return KosLine::WindowsChanged;
            const double n = o.GetNamedNumber(L"changed");
            if (!(n >= 0 && n <= 100000) || n != static_cast<int>(n)) return KosLine::NotChecked; // not a count the toolbox writes
            changed = static_cast<int>(n);
            return changed == 0 ? KosLine::AsSet : KosLine::Changed;
        }
        catch (...) { return KosLine::NotChecked; }
    }

    int NextFocus(const std::vector<Box>& parts, int from, int dir)
    {
        if (parts.empty()) return -1;
        if (from < 0 || from >= static_cast<int>(parts.size())) return 0;
        const auto cx = [&](int i) { return (parts[i].Left + parts[i].Right) / 2; };
        const auto cy = [&](int i) { return (parts[i].Top + parts[i].Bottom) / 2; };
        const Box& f = parts[from];
        int best = from;
        float bestScore = 0;
        for (int i = 0; i < static_cast<int>(parts.size()); i++)
        {
            const Box& c = parts[i];
            // Only parts past this one's edge that way (1 px of overlap allowed): a wide part doesn't reach "right" of a narrow one above it.
            const bool past = dir == 0 ? c.Right <= f.Left + 1 : dir == 2 ? c.Left >= f.Right - 1 : dir == 1 ? c.Bottom <= f.Top + 1 : c.Top >= f.Bottom - 1;
            if (i == from || !past) continue;
            const bool horizontal = dir == 0 || dir == 2;
            const float along = horizontal ? std::abs(cx(i) - cx(from)) : std::abs(cy(i) - cy(from));
            // Across: the gap between the two parts' ranges (0 when they overlap), then a little of the centers' distance to break ties.
            const float gap = horizontal ? (std::max)({ 0.0f, c.Top - f.Bottom, f.Top - c.Bottom }) : (std::max)({ 0.0f, c.Left - f.Right, f.Left - c.Right });
            const float centers = horizontal ? std::abs(cy(i) - cy(from)) : std::abs(cx(i) - cx(from));
            if (const float score = along + 2 * gap + 0.1f * centers; best == from || score < bestScore) { best = i; bestScore = score; }
        }
        return best;
    }
}

namespace KosStart
{
    float PopupTop(float pointY, float height, float menuHeight, bool bottomTaskbar)
    {
        return pointY + height <= menuHeight - 8 || !bottomTaskbar ? pointY : pointY - height;
    }

    int PopupNext(const std::vector<bool>& disabled, int from, int step)
    {
        const int n = static_cast<int>(disabled.size());
        for (int k = 1, i = from; k <= n; k++)
        {
            i = ((i < 0 && step < 0 ? 0 : i) + step + n) % n;
            if (!disabled[i]) return i;
        }
        return from;
    }

    // ---------- the taskbar apps' right-click menu ----------
    bool OnTaskbar(const BarWindow& w) { return w.Visible && !w.Cloaked && (w.AppWindow || (!w.Tool && !w.Owned)); }

    std::vector<int> AppWindows(const std::wstring& appId, const std::vector<BarWindow>& windows)
    {
        std::vector<int> mine;
        if (appId.empty()) return mine;
        for (int i = 0; i < static_cast<int>(windows.size()); i++)
            if (OnTaskbar(windows[i]) && CompareStringOrdinal(windows[i].AppId.c_str(), -1, appId.c_str(), -1, TRUE) == CSTR_EQUAL) mine.push_back(i);
        return mine;
    }

    EndRefusal EndCheck(bool opened, unsigned long long created, unsigned long long createdNow, bool critical, const std::wstring& image, const std::wstring& windows, const std::wstring& kos)
    {
        if (!createdNow || createdNow != created) return EndRefusal::Gone;
        if (critical) return EndRefusal::Critical;
        if (image.empty()) return EndRefusal::Denied; // unreadable: it can't be told from Explorer or a KOS program
        if (CompareStringOrdinal(image.c_str(), -1, (windows + L"\\explorer.exe").c_str(), -1, TRUE) == CSTR_EQUAL) return EndRefusal::Explorer;
        if (!kos.empty() && InFolder(image, kos)) return EndRefusal::Kos;
        return opened ? EndRefusal::None : EndRefusal::Denied;
    }

    int PinIndex(const Config& config, const std::wstring& id, const std::wstring& name)
    {
        const bool game = id.rfind(GamePrefix, 0) == 0;
        const auto same = [](const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_EQUAL; };
        for (size_t i = 0; i < config.Pins.size(); i++)
            if (same(config.Pins[i], id) || (!game && !name.empty() && same(config.Pins[i], name))) return static_cast<int>(i);
        return -1;
    }

    PinChange TogglePin(Config& config, const std::wstring& id, const std::wstring& name)
    {
        if (const int at = PinIndex(config, id, name); at >= 0) { config.Pins.erase(config.Pins.begin() + at); return PinChange::Unpinned; }
        if (id.empty() || config.Pins.size() >= MaxPins) return PinChange::Full;
        config.Pins.push_back(id);
        return PinChange::Pinned;
    }

    PinRow PinFor(const Config& config, const std::wstring& id, const std::wstring& name, bool known)
    {
        if (PinIndex(config, id, name) >= 0) return PinRow::Unpin;
        return !known || id.empty() ? PinRow::None : config.Pins.size() >= MaxPins ? PinRow::Full : PinRow::Pin;
    }

    std::vector<BarRow> BarRows(size_t windows, const std::vector<EndRefusal>& processes, PinRow pin)
    {
        std::vector<BarRow> rows;
        rows.push_back(windows == 0 ? BarRow::NoWindows : windows == 1 ? BarRow::Close : BarRow::CloseAll);
        if (windows > 0)
        {
            const auto any = [&](EndRefusal r) { return std::find(processes.begin(), processes.end(), r) != processes.end(); };
            if (any(EndRefusal::None)) rows.push_back(BarRow::EndTask);
            else if (any(EndRefusal::Denied)) rows.push_back(BarRow::EndDenied);
        }
        if (pin != PinRow::None) rows.push_back(pin == PinRow::Unpin ? BarRow::Unpin : pin == PinRow::Full ? BarRow::PinFull : BarRow::Pin);
        return rows;
    }

    Spot BarSpot(int centerX, int top, int bottom, int width, int height, int left, int monitorTop, int right, int gap)
    {
        const int x = (std::max)(left + gap, (std::min)(centerX - width / 2, right - gap - width));
        const int above = top - gap - height;
        return { x, above >= monitorTop + gap ? above : bottom + gap };
    }

    // ---------- games (KOS Engine's library cache) ----------
    const wchar_t* const GameLaunchers[] = { L"steam:", L"epic:", L"ea:", L"ubisoft:", L"riot:", L"gog:", L"added:" };

    static bool StartsWith(const std::wstring& s, const wchar_t* prefix) { return s.rfind(prefix, 0) == 0; }

    bool GamePinOk(const std::wstring& pin)
    {
        if (!StartsWith(pin, GamePrefix) || std::any_of(pin.begin(), pin.end(), [](wchar_t c) { return c < 32 || (c >= 127 && c <= 159); })) return false; // .NET's char.IsControl, as the toolbox's profile import
        const std::wstring id = pin.substr(wcslen(GamePrefix));
        return std::any_of(std::begin(GameLaunchers), std::end(GameLaunchers), [&](const wchar_t* l) { return StartsWith(id, l) && id.size() > wcslen(l); });
    }

    /// No deeper than max brackets (outside strings): checked before the parser sees the text, so no file can nest it into a stack overflow.
    static bool DepthOk(const std::wstring& json, size_t max)
    {
        size_t depth = 0;
        bool text = false, escaped = false;
        for (wchar_t c : json)
        {
            if (text) { if (escaped) escaped = false; else if (c == L'\\') escaped = true; else if (c == L'"') text = false; continue; }
            if (c == L'"') text = true;
            else if (c == L'{' || c == L'[') { if (++depth > max) return false; }
            else if ((c == L'}' || c == L']') && depth) depth--;
        }
        return true;
    }

    std::vector<Game> ParseGames(const std::wstring& json)
    {
        std::vector<Game> games;
        JsonObject root{ nullptr };
        if (json.empty() || json.size() > MaxGamesBytes || !DepthOk(json, MaxGamesDepth) || !JsonObject::TryParse(json, root)) return games;
        try
        {
            if (!root.HasKey(L"Version") || root.GetNamedValue(L"Version").ValueType() != JsonValueType::Number || root.GetNamedNumber(L"Version") != 1
                || !root.HasKey(L"Games") || root.GetNamedValue(L"Games").ValueType() != JsonValueType::Array) return games;
            std::vector<std::wstring> seen;
            for (const auto& v : root.GetNamedArray(L"Games"))
            {
                if (games.size() >= MaxGames) break;
                if (v.ValueType() != JsonValueType::Object) continue;
                const auto o = v.GetObject();
                // A string field up to max characters; anything else is empty.
                const auto text = [&](const wchar_t* name, size_t max) -> std::wstring
                {
                    if (!o.HasKey(name) || o.GetNamedValue(name).ValueType() != JsonValueType::String) return {};
                    std::wstring s{ o.GetNamedString(name) };
                    return s.size() <= max ? s : std::wstring{};
                };
                Game g{ text(L"Id", 300), text(L"Name", 260), text(L"Launcher", 40), text(L"Folder", 260), text(L"Exe", 260), text(L"Cover", 260), text(L"Icon", 260), text(L"LaunchData", 300) };
                if (g.Id.empty() || g.Name.empty() || g.Launcher.empty()) continue;
                const auto key = Lower(g.Id);
                if (std::find(seen.begin(), seen.end(), key) != seen.end()) continue;
                seen.push_back(key);
                games.push_back(std::move(g));
            }
        }
        catch (...) { games.clear(); } // a value of a type the checks above missed: no games rather than half of them
        return games;
    }

    std::wstring LocalPath(const std::wstring& path)
    {
        if (path.size() > 260) return {};
        const auto first = path.find_first_not_of(L" \t\r\n\v\f");
        if (first == std::wstring::npos) return {};
        std::wstring p = path.substr(first, path.find_last_not_of(L" \t\r\n\v\f") - first + 1);
        std::replace(p.begin(), p.end(), L'/', L'\\');
        if (p.size() < 3 || !((p[0] >= L'A' && p[0] <= L'Z') || (p[0] >= L'a' && p[0] <= L'z')) || p[1] != L':' || p[2] != L'\\') return {};
        if (p.find(L':', 2) != std::wstring::npos || std::any_of(p.begin(), p.end(), [](wchar_t c) { return c < 32 || (c && wcschr(L"|\"<>*?", c)); })) return {};
        if ((p + L"\\").find(L"\\..\\") != std::wstring::npos) return {};
        while (!p.empty() && p.back() == L'\\') p.pop_back();
        return p;
    }

    bool InFolder(const std::wstring& path, const std::wstring& folder)
    {
        if (path.empty() || folder.size() < 4 || path.size() <= folder.size() + 1) return false;
        if (CompareStringOrdinal(path.c_str(), static_cast<int>(folder.size()), folder.c_str(), static_cast<int>(folder.size()), TRUE) != CSTR_EQUAL) return false;
        size_t end = folder.size();
        while (end > 0 && folder[end - 1] == L'\\') end--;
        return path[end] == L'\\';
    }

    /// .NET's ToLowerInvariant, as GameLibrary.AddedId lower-cases the path.
    static std::wstring LowerInvariant(const std::wstring& s)
    {
        if (s.empty()) return s;
        std::wstring r(s.size(), L'\0');
        const int n = LCMapStringEx(LOCALE_NAME_INVARIANT, LCMAP_LOWERCASE, s.c_str(), static_cast<int>(s.size()), r.data(), static_cast<int>(r.size()), nullptr, nullptr, 0);
        return n == static_cast<int>(s.size()) ? r : std::wstring{};
    }

    /// Every character passes ok, and the length is in [min, max] (the C# patterns' "[...]{min,max}").
    template <class Ok> static bool Chars(const std::wstring& s, size_t min, size_t max, Ok ok) { return s.size() >= min && s.size() <= max && std::all_of(s.begin(), s.end(), ok); }
    static bool Digit(wchar_t c) { return c >= L'0' && c <= L'9'; }
    static bool Letter(wchar_t c) { return (c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z'); }
    static bool ExeName(const std::wstring& p) { return p.size() > 4 && _wcsicmp(p.c_str() + p.size() - 4, L".exe") == 0; }

    bool AdminOwned(const std::wstring& path)
    {
        // a fixed drive only: a USB stick or a network drive can carry a file whose owner says Administrators from another PC
        if (path.size() < 3 || path[1] != L':' || GetDriveTypeW(path.substr(0, 3).c_str()) != DRIVE_FIXED) return false;
        PSID owner = nullptr;
        PSECURITY_DESCRIPTOR sd = nullptr;
        if (GetNamedSecurityInfoW(path.c_str(), SE_FILE_OBJECT, OWNER_SECURITY_INFORMATION, &owner, nullptr, nullptr, nullptr, &sd) != ERROR_SUCCESS) return false;
        bool ok = owner && (IsWellKnownSid(owner, WinLocalSystemSid) || IsWellKnownSid(owner, WinBuiltinAdministratorsSid));
        PSID trustedInstaller = nullptr;
        if (!ok && owner && ConvertStringSidToSidW(L"S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", &trustedInstaller))
        {
            ok = EqualSid(owner, trustedInstaller) != FALSE;
            LocalFree(trustedInstaller);
        }
        LocalFree(sd);
        return ok;
    }

    bool GameLaunch(const Game& game, GameStart& start, const std::function<bool(const std::wstring&)>& isFile)
    {
        start = {};
        const auto& id = game.Id;
        const auto rest = [&](const wchar_t* prefix) { return id.substr(wcslen(prefix)); };
        if (StartsWith(id, L"steam:") && Chars(rest(L"steam:"), 1, 10, Digit)) { start = { true, L"steam://rungameid/" + rest(L"steam:") }; return true; }
        if (StartsWith(id, L"riot:"))
        {
            const auto r = rest(L"riot:");
            const auto dot = r.find(L'.');
            const auto riotChar = [](wchar_t c) { return (c >= L'a' && c <= L'z') || Digit(c) || c == L'_'; };
            if (dot != std::wstring::npos && Chars(r.substr(0, dot), 1, 40, riotChar) && Chars(r.substr(dot + 1), 1, 20, riotChar))
            {
                const auto& client = game.LaunchData;
                const auto name = client.substr(client.find_last_of(L'\\') + 1);
                if (client.empty() || LocalPath(client) != client || _wcsicmp(name.c_str(), L"RiotClientServices.exe") != 0 || !isFile(client) || !AdminOwned(client)) return false;
                start = { false, client, L"--launch-product=" + r.substr(0, dot) + L" --launch-patchline=" + r.substr(dot + 1) };
                return true;
            }
        }
        if (StartsWith(id, L"epic:"))
        {
            std::vector<std::wstring> parts;
            for (size_t at = 0;;) { const auto end = game.LaunchData.find(L':', at); parts.push_back(game.LaunchData.substr(at, end - at)); if (end == std::wstring::npos) break; at = end + 1; }
            const auto epicChar = [](wchar_t c) { return Letter(c) || Digit(c) || c == L'_' || c == L'-'; };
            if (parts.size() != 3 || !std::all_of(parts.begin(), parts.end(), [&](const std::wstring& p) { return Chars(p, 1, 64, epicChar); }) || L"epic:" + parts[2] != id) return false;
            start = { true, L"com.epicgames.launcher://apps/" + parts[0] + L"%3A" + parts[1] + L"%3A" + parts[2] + L"?action=launch&silent=true" };
            return true;
        }
        if (StartsWith(id, L"ea:") && Chars(rest(L"ea:"), 1, 64, [](wchar_t c) { return Letter(c) || Digit(c) || (c && wcschr(L"._:-", c)); }))
        { start = { true, L"origin2://game/launch?offerIds=" + rest(L"ea:") + L"&autoDownload=1" }; return true; }
        if (StartsWith(id, L"ubisoft:") && Chars(rest(L"ubisoft:"), 1, 10, Digit)) { start = { true, L"uplay://launch/" + rest(L"ubisoft:") }; return true; }
        if (StartsWith(id, L"gog:") && Chars(rest(L"gog:"), 1, 15, Digit))
        {
            // GOG games carry no DRM: the program the game's own .info names, inside the game's folder.
            const auto& exe = game.Exe;
            if (!InFolder(exe, game.Folder) || LocalPath(exe) != exe || !ExeName(exe) || !isFile(exe) || !AdminOwned(exe)) return false;
            start = { false, exe };
            return true;
        }
        if (StartsWith(id, L"added:"))
        {
            const auto path = LocalPath(game.Exe);
            if (path.empty() || !ExeName(path) || L"added:" + LowerInvariant(path) != id || !isFile(path)) return false;
            start = { false, path };
            return true;
        }
        return false;
    }
}

extern "C" int KosStartParseGames(const wchar_t* json, wchar_t* out, int outLength)
{
    try
    {
        const auto games = KosStart::ParseGames(json ? json : L"");
        std::wstring text;
        for (const auto& g : games)
            text += g.Id + L"\t" + g.Name + L"\t" + g.Launcher + L"\t" + g.Folder + L"\t" + g.Exe + L"\t" + g.Cover + L"\t" + g.Icon + L"\t" + g.LaunchData + L"\n";
        if (static_cast<int>(text.size()) >= outLength) return -2;
        wcscpy_s(out, outLength, text.c_str());
        return static_cast<int>(games.size());
    }
    catch (...) { return -2; }
}

extern "C" int KosStartGameLaunch(const wchar_t* json, const wchar_t* id, const wchar_t* files, wchar_t* out, int outLength)
{
    try
    {
        const std::wstring list = L"|" + std::wstring(files ? files : L"") + L"|";
        for (const auto& g : KosStart::ParseGames(json ? json : L""))
        {
            if (g.Id != (id ? id : L"")) continue;
            KosStart::GameStart start;
            if (!KosStart::GameLaunch(g, start, [&](const std::wstring& path) { return list.find(L"|" + path + L"|") != std::wstring::npos; })) return -1;
            const auto text = start.Uri ? L"uri\n" + start.Program : L"run\n" + start.Program + L"\n" + start.Arguments;
            if (static_cast<int>(text.size()) >= outLength) return -2;
            wcscpy_s(out, outLength, text.c_str());
            return static_cast<int>(text.size());
        }
        return -1;
    }
    catch (...) { return -2; }
}

extern "C" float KosStartPopupTop(float pointY, float height, float menuHeight, int bottomTaskbar) { return KosStart::PopupTop(pointY, height, menuHeight, bottomTaskbar != 0); }

extern "C" int KosStartPopupNext(const int* disabled, int count, int from, int step)
{
    std::vector<bool> rows;
    for (int i = 0; i < count; i++) rows.push_back(disabled[i] != 0);
    return KosStart::PopupNext(rows, from, step);
}

extern "C" int KosStartBarWindows(const wchar_t* appId, const wchar_t* const* ids, const int* flags, int count, int* out)
{
    std::vector<KosStart::BarWindow> windows;
    for (int i = 0; i < count; i++)
        windows.push_back({ ids[i] ? ids[i] : L"", (flags[i] & 1) != 0, (flags[i] & 2) != 0, (flags[i] & 4) != 0, (flags[i] & 8) != 0, (flags[i] & 16) != 0 });
    const auto mine = KosStart::AppWindows(appId ? appId : L"", windows);
    std::copy(mine.begin(), mine.end(), out);
    return static_cast<int>(mine.size());
}

extern "C" int KosStartEndCheck(int opened, unsigned long long created, unsigned long long createdNow, int critical, const wchar_t* image, const wchar_t* windows, const wchar_t* kos)
{
    return static_cast<int>(KosStart::EndCheck(opened != 0, created, createdNow, critical != 0, image ? image : L"", windows ? windows : L"", kos ? kos : L""));
}

extern "C" int KosStartTogglePin(const wchar_t* json, const wchar_t* id, const wchar_t* name, int known, int* change, wchar_t* out, int outLength)
{
    try
    {
        auto config = KosStart::ParseConfig(json ? json : L"");
        const auto row = KosStart::PinFor(config, id ? id : L"", name ? name : L"", known != 0);
        *change = static_cast<int>(KosStart::TogglePin(config, id ? id : L"", name ? name : L""));
        const auto text = KosStart::WriteConfig(config);
        if (static_cast<int>(text.size()) >= outLength) return -1;
        wcscpy_s(out, outLength, text.c_str());
        return static_cast<int>(row);
    }
    catch (...) { return -1; }
}

extern "C" int KosStartBarRows(int windows, const int* processes, int count, int pin, int* out)
{
    std::vector<KosStart::EndRefusal> refusals;
    for (int i = 0; i < count; i++) refusals.push_back(static_cast<KosStart::EndRefusal>(processes[i]));
    const auto rows = KosStart::BarRows(static_cast<size_t>(windows), refusals, static_cast<KosStart::PinRow>(pin));
    for (size_t i = 0; i < rows.size() && i < 8; i++) out[i] = static_cast<int>(rows[i]);
    return static_cast<int>(rows.size());
}

extern "C" void KosStartBarSpot(int centerX, int top, int bottom, int width, int height, int left, int monitorTop, int right, int gap, int* x, int* y)
{
    const auto spot = KosStart::BarSpot(centerX, top, bottom, width, height, left, monitorTop, right, gap);
    *x = spot.X; *y = spot.Y;
}

extern "C" int KosStartAnimations(const wchar_t* config, const wchar_t* toolboxSettings)
{
    try { return KosStart::AnimationsOn(KosStart::ParseConfig(config ? config : L""), toolboxSettings ? toolboxSettings : L"") ? 1 : 0; }
    catch (...) { return -1; }
}

extern "C" int KosStartCommand(const wchar_t* query, wchar_t* out, int outLength)
{
    KosStart::Command command;
    if (!KosStart::ParseCommand(query ? query : L"", command)) return -1;
    std::wstring text = command.Name + L"\n" + command.Arguments + L"\n";
    for (const auto& f : KosStart::CommandFiles(command.Name)) text += (text.back() == L'\n' ? L"" : L"|") + f;
    if (static_cast<int>(text.size()) >= outLength) return -2;
    wcscpy_s(out, outLength, text.c_str());
    return static_cast<int>(text.size());
}

extern "C" int KosStartFindCommand(const wchar_t* dirs, const wchar_t* name, const wchar_t* files, wchar_t* out, int outLength)
{
    const std::wstring list = L"|" + std::wstring(files ? files : L"") + L"|";
    const auto found = KosStart::FindCommand(dirs ? dirs : L"", name ? name : L"", [&](const std::wstring& path)
    {
        std::wstring lower = path;
        for (auto& c : lower) c = towlower(c);
        std::wstring l = list;
        for (auto& c : l) c = towlower(c);
        return l.find(L"|" + lower + L"|") != std::wstring::npos;
    });
    if (static_cast<int>(found.size()) >= outLength) return -2;
    wcscpy_s(out, outLength, found.c_str());
    return static_cast<int>(found.size());
}

extern "C" int KosStartCommandDirs(const wchar_t* system, const wchar_t* windows, const wchar_t* path, const wchar_t* remoteDrives, wchar_t* out, int outLength)
{
    const std::wstring remote = remoteDrives ? remoteDrives : L"";
    const auto text = KosStart::CommandDirs(system ? system : L"", windows ? windows : L"", path ? path : L"",
        [&](wchar_t drive) { return remote.find(towupper(drive)) != std::wstring::npos; });
    if (static_cast<int>(text.size()) >= outLength) return -2;
    wcscpy_s(out, outLength, text.c_str());
    return static_cast<int>(text.size());
}

extern "C" int KosStartWinKeys(const int* events, int count, int* actions)
{
    KosStart::WinKeys state;
    for (int i = 0; i < count; i++)
    {
        const int e = events[i];
        actions[i] = static_cast<int>(KosStart::WinKeyStep(state, e & 0xFFFF, (e & 0x10000) != 0, (e & 0x20000) != 0, (e & 0x40000) != 0, (e & 0x80000) != 0, (e >> 20) & 7));
    }
    return count;
}

extern "C" int KosStartOwnKey(int injected, unsigned long long extraInfo) { return KosStart::OwnKey(injected != 0, extraInfo) ? 1 : 0; }

extern "C" int KosStartKosState(const wchar_t* json, const wchar_t* build, int* changed)
{
    int n = 0;
    const auto line = KosStart::KosStateLine(json ? json : L"", build ? build : L"", n);
    *changed = n;
    return static_cast<int>(line);
}

extern "C" int KosStartEditFolders(const wchar_t* json, const wchar_t* folder, int index, wchar_t* out, int outLength)
{
    try
    {
        auto config = KosStart::ParseConfig(json ? json : L"");
        const bool done = index < 0 ? KosStart::AddFolder(config, folder ? folder : L"") : KosStart::RemoveFolder(config, static_cast<size_t>(index));
        const auto text = KosStart::WriteConfig(config);
        if (static_cast<int>(text.size()) >= outLength) return -1;
        wcscpy_s(out, outLength, text.c_str());
        return done ? static_cast<int>(text.size()) : -2;
    }
    catch (...) { return -1; }
}

extern "C" int KosStartNormalizeConfig(const wchar_t* json, wchar_t* out, int outLength)
{
    try
    {
        const auto text = KosStart::WriteConfig(KosStart::ParseConfig(json ? json : L""));
        if (static_cast<int>(text.size()) >= outLength) return -1;
        wcscpy_s(out, outLength, text.c_str());
        return static_cast<int>(text.size());
    }
    catch (...) { return -1; }
}

extern "C" int KosStartRank(const wchar_t* query, const wchar_t* const* names, const wchar_t* const* keys, const int* kinds, int count, int* out, int max)
{
    try
    {
        std::vector<KosStart::Item> items;
        for (int i = 0; i < count; i++) items.push_back({ names[i], keys && keys[i] ? keys[i] : L"", static_cast<KosStart::Kind>(kinds[i]) });
        const auto r = KosStart::Rank(query ? query : L"", items, max);
        std::copy(r.begin(), r.end(), out);
        return static_cast<int>(r.size());
    }
    catch (...) { return -1; }
}

extern "C" int KosStartClaimStep(int timer, int claim, int windowsStart)
{
    return static_cast<int>(KosStart::ClaimStep(timer != 0, claim, windowsStart != 0));
}

extern "C" int KosStartHookWatch(const int* events, int count, int* missed)
{
    KosStart::HookWatch watch;
    for (int i = 0; i < count; i++)
    {
        const bool raw = (events[i] & 1) != 0;
        const unsigned long long now = static_cast<unsigned>(events[i]) >> 1;
        missed[i] = raw && KosStart::RawMissed(watch, now) ? 1 : 0;
        if (!raw) KosStart::HookSaw(watch, now);
    }
    return count;
}

extern "C" void KosStartMenuSpot(unsigned edge, int left, int top, int right, int bottom, int width, int height, int centered, int gap, int* x, int* y)
{
    const auto s = KosStart::MenuSpot(edge, left, top, right, bottom, width, height, centered != 0, gap);
    *x = s.X; *y = s.Y;
}

extern "C" int KosStartNextFocus(const float* boxes, int count, int from, int dir)
{
    std::vector<KosStart::Box> parts;
    for (int i = 0; i < count; i++) parts.push_back({ boxes[4 * i], boxes[4 * i + 1], boxes[4 * i + 2], boxes[4 * i + 3] });
    return KosStart::NextFocus(parts, from, dir);
}
