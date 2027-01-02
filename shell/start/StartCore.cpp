#include <windows.h>
#include <aclapi.h>
#include <appmodel.h>
#include <sddl.h>
#undef GetCurrentTime
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Data.Json.h>
#include <winrt/Windows.Data.Xml.Dom.h>
#include <winsqlite/winsqlite3.h>
#include <algorithm>
#include <cwctype>
#include <utility>
#include <cmath>
#include "StartCore.h"
#include "TaskbarPin.h"
#include "BarClick.h"
#include "PanelCore.h"
#include "PhoneCore.h"
#include "CalendarCore.h"
#include "NoticeCore.h"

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
            if (root.HasKey(L"frames") && root.GetNamedValue(L"frames").ValueType() == JsonValueType::String) c.Sixty = root.GetNamedString(L"frames") == L"60";
            if (root.HasKey(L"panel") && root.GetNamedValue(L"panel").ValueType() == JsonValueType::String)
            {
                const std::wstring p{ root.GetNamedString(L"panel") };
                c.Panel = p == L"plain" ? PanelLook::Plain : p == L"list" ? PanelLook::List : PanelLook::Columns;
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
            if (root.HasKey(L"hidden") && root.GetNamedValue(L"hidden").ValueType() == JsonValueType::Array)
                for (const auto& v : root.GetNamedArray(L"hidden"))
                    if (v.ValueType() == JsonValueType::String)
                        if (std::wstring id{ v.GetString() }; id.size() < 1024 && GamePinOk(GamePrefix + id)
                            && std::find(c.Hidden.begin(), c.Hidden.end(), id) == c.Hidden.end() && c.Hidden.size() < MaxHidden) c.Hidden.push_back(id);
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
        if (config.Sixty) root.SetNamedValue(L"frames", JsonValue::CreateStringValue(L"60")); // unwritten: the monitor's own rate
        if (config.Panel != PanelLook::Columns) root.SetNamedValue(L"panel", JsonValue::CreateStringValue(config.Panel == PanelLook::Plain ? L"plain" : L"list")); // the default unwritten too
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
        if (!config.Hidden.empty()) // unwritten while couch mode hid nothing
        {
            JsonArray hidden;
            for (auto& h : config.Hidden) hidden.Append(JsonValue::CreateStringValue(h));
            root.SetNamedValue(L"hidden", hidden);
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

    bool RunAsAdminFor(const std::wstring& appId, const std::wstring& exe, const std::wstring& kos)
    {
        if (appId.find(L'!') != std::wstring::npos || exe.size() < 5 || (!kos.empty() && InFolder(exe, kos))) return false;
        return CompareStringOrdinal(exe.c_str() + exe.size() - 4, -1, L".exe", -1, TRUE) == CSTR_EQUAL;
    }

    std::vector<int> BarMenuRows(bool open, bool admin, PinRow pin, int taskbar, size_t windows, const std::vector<EndRefusal>& processes)
    {
        std::vector<int> rows;
        if (open) rows.push_back(static_cast<int>(BarHead::AppName));
        if (admin) rows.push_back(static_cast<int>(BarHead::RunAdmin));
        if (pin != PinRow::None) rows.push_back(static_cast<int>(pin == PinRow::Unpin ? BarRow::Unpin : pin == PinRow::Full ? BarRow::PinFull : BarRow::Pin));
        if (taskbar == 1 || taskbar == 2) rows.push_back(static_cast<int>(taskbar == 1 ? BarHead::TaskbarPin : BarHead::TaskbarUnpin));
        if (windows > 0) // a pinned app that isn't open has no close or end task rows
            for (const BarRow r : BarRows(windows, processes, PinRow::None)) rows.push_back(static_cast<int>(r));
        return rows;
    }

    // ---------- the app's jump list ----------
    unsigned long long JumpListHash(const std::wstring& appId)
    {
        std::wstring upper = appId;
        if (!upper.empty()) CharUpperBuffW(upper.data(), static_cast<DWORD>(upper.size()));
        unsigned long long crc = ~0ull;
        for (const wchar_t c : upper)
            for (const unsigned char byte : { static_cast<unsigned char>(c & 0xFF), static_cast<unsigned char>(c >> 8) })
            {
                crc ^= byte;
                for (int bit = 0; bit < 8; bit++) crc = (crc & 1) ? (crc >> 1) ^ 0x92C64265D32139A4ull : crc >> 1;
            }
        return crc;
    }

    namespace
    {
        /// A value at offset o, only when the whole of it is inside the data.
        template <class T> bool At(const unsigned char* data, size_t size, size_t o, T& value)
        {
            if (o > size || size - o < sizeof(T)) return false;
            memcpy(&value, data + o, sizeof(T));
            return true;
        }

        /// count UTF-16 characters at o (a trailing NUL dropped), only when they are inside the data.
        bool Text16(const unsigned char* data, size_t size, size_t o, size_t count, std::wstring& text)
        {
            if (o > size || (size - o) / 2 < count) return false;
            text.resize(count);
            if (count) memcpy(text.data(), data + o, count * 2); // the data may be unaligned
            if (const auto nul = text.find(L'\0'); nul != std::wstring::npos) text.resize(nul);
            return true;
        }

        /// n bytes in the ANSI code page, as UTF-16 (up to a NUL).
        std::wstring Ansi(const unsigned char* bytes, size_t n)
        {
            std::wstring text;
            if (n == 0 || n > JumpMaxPath) return text;
            const int length = MultiByteToWideChar(CP_ACP, 0, reinterpret_cast<const char*>(bytes), static_cast<int>(n), nullptr, 0);
            text.resize(static_cast<size_t>(length));
            MultiByteToWideChar(CP_ACP, 0, reinterpret_cast<const char*>(bytes), static_cast<int>(n), text.data(), length);
            if (const auto nul = text.find(L'\0'); nul != std::wstring::npos) text.resize(nul);
            return text;
        }

        /// A NUL-terminated string at o inside [o, end): UTF-16 when wide, else the ANSI code page's.
        bool Terminated(const unsigned char* data, size_t end, size_t o, bool wide, std::wstring& text)
        {
            if (o >= end) return false;
            if (wide)
            {
                size_t n = 0;
                while (o + 2 * n + 1 < end && (data[o + 2 * n] || data[o + 2 * n + 1])) n++;
                if (o + 2 * n + 1 >= end || n > JumpMaxPath) return false;
                return Text16(data, end, o, n, text);
            }
            size_t n = 0;
            while (o + n < end && data[o + n]) n++;
            if (o + n >= end || n > JumpMaxPath) return false;
            text = Ansi(data + o, n);
            return true;
        }

        constexpr unsigned EndOfChain = 0xFFFFFFFE;

        /// One stream of an OLE compound file (MS-CFB), by name; empty when the file isn't one or doesn't add up. Every sector
        /// number is checked against the file, and a chain longer than the file's sectors (a loop) ends the read.
        std::vector<unsigned char> CompoundStream(const unsigned char* data, size_t size, const wchar_t* name)
        {
            static const unsigned char signature[8] = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };
            unsigned short shift = 0, miniShift = 0;
            if (size < 512 || memcmp(data, signature, 8) != 0 || !At(data, size, 0x1E, shift) || !At(data, size, 0x20, miniShift)) return {};
            if ((shift != 9 && shift != 12) || miniShift != 6) return {};
            const size_t sector = size_t{ 1 } << shift;
            if (size < sector) return {};
            const size_t sectors = (size - sector) / sector; // the header takes the first sector's place
            const auto offset = [&](unsigned s) { return (static_cast<size_t>(s) + 1) * sector; };
            unsigned dirStart = 0, cutoff = 0, miniFatStart = 0, difatStart = 0, difatCount = 0;
            At(data, size, 0x30, dirStart); At(data, size, 0x38, cutoff); At(data, size, 0x3C, miniFatStart);
            At(data, size, 0x44, difatStart); At(data, size, 0x48, difatCount);

            std::vector<unsigned> fat; // the FAT's sectors, from the header's 109 entries and the DIFAT chain
            for (size_t i = 0; i < 109; i++)
            {
                unsigned s = 0;
                At(data, size, 0x4C + 4 * i, s);
                if (s < sectors) fat.push_back(s);
            }
            for (unsigned s = difatStart, n = 0; s < sectors && n < difatCount && n <= sectors; n++)
            {
                for (size_t i = 0; i + 1 < sector / 4; i++)
                {
                    unsigned f = 0;
                    At(data, size, offset(s) + 4 * i, f);
                    if (f < sectors) fat.push_back(f);
                }
                At(data, size, offset(s) + sector - 4, s);
            }
            if (fat.size() > sectors) return {};
            const size_t perSector = sector / 4;
            const auto next = [&](unsigned s) -> unsigned
            {
                if (s / perSector >= fat.size()) return EndOfChain;
                unsigned n = EndOfChain;
                At(data, size, offset(fat[s / perSector]) + 4 * (s % perSector), n);
                return n;
            };
            const auto chain = [&](unsigned start, std::vector<unsigned char>& out, size_t limit) -> bool
            {
                out.clear();
                for (unsigned s = start, n = 0; s != EndOfChain; s = next(s), n++)
                {
                    if (s >= sectors || n > sectors || out.size() >= limit) return false;
                    out.insert(out.end(), data + offset(s), data + offset(s) + sector);
                }
                return true;
            };

            std::vector<unsigned char> dir;
            if (!chain(dirStart, dir, size)) return {};
            unsigned rootStart = EndOfChain;
            unsigned long long rootSize = 0;
            for (size_t e = 0; e + 128 <= dir.size(); e += 128)
            {
                unsigned short nameBytes = 0;
                const unsigned char type = dir[e + 66];
                At(dir.data(), dir.size(), e + 64, nameBytes);
                if (type == 5 && e == 0) { At(dir.data(), dir.size(), e + 116, rootStart); At(dir.data(), dir.size(), e + 120, rootSize); continue; }
                if (type != 2 || nameBytes < 2 || nameBytes > 64) continue;
                std::wstring entry;
                Text16(dir.data(), dir.size(), e, nameBytes / 2 - 1, entry);
                if (CompareStringOrdinal(entry.c_str(), -1, name, -1, TRUE) != CSTR_EQUAL) continue;
                unsigned start = 0;
                unsigned long long length = 0;
                At(dir.data(), dir.size(), e + 116, start);
                At(dir.data(), dir.size(), e + 120, length);
                if (shift == 9) length &= 0xFFFFFFFF; // version 3 files keep only the low 32 bits
                if (length > size) return {};
                std::vector<unsigned char> out;
                if (length >= cutoff)
                {
                    if (!chain(start, out, size) || out.size() < length) return {};
                }
                else // in the mini stream: 64-byte sectors, chained by the mini FAT
                {
                    std::vector<unsigned char> mini, miniFat;
                    if (rootSize > size || !chain(rootStart, mini, size) || mini.size() < rootSize || !chain(miniFatStart, miniFat, size)) return {};
                    const size_t miniSectors = static_cast<size_t>(rootSize) / 64;
                    for (unsigned s = start, n = 0; s != EndOfChain && out.size() < length; n++)
                    {
                        if (s >= miniSectors || n > miniSectors) return {};
                        out.insert(out.end(), mini.begin() + s * 64, mini.begin() + s * 64 + 64);
                        unsigned following = EndOfChain;
                        if (!At(miniFat.data(), miniFat.size(), size_t{ s } * 4, following)) return {};
                        s = following;
                    }
                    if (out.size() < length) return {};
                }
                out.resize(static_cast<size_t>(length));
                return out;
            }
            return {};
        }

        bool SameGuid(const unsigned char* data, size_t size, size_t o, const GUID& guid)
        {
            return o <= size && size - o >= sizeof(GUID) && memcmp(data + o, &guid, sizeof(GUID)) == 0;
        }

        constexpr GUID ShellLinkClass = { 0x00021401, 0, 0, { 0xC0, 0, 0, 0, 0, 0, 0, 0x46 } };
        constexpr GUID TitleFormat = { 0xF29F85E0, 0x4FF9, 0x1068, { 0xAB, 0x91, 0x08, 0x00, 0x2B, 0x27, 0xB3, 0xD9 } };      // PKEY_Title (2)
        constexpr GUID AppUserModelFormat = { 0x9F4C2855, 0x9F79, 0x4B39, { 0xA8, 0xD0, 0xE1, 0xD4, 0x2D, 0xE1, 0xD5, 0xF3 } }; // IsDestListSeparator (6)

        /// A link's property store block (MS-PROPSTORE): its title and whether it is a separator.
        bool LinkProperties(const unsigned char* data, size_t end, size_t o, JumpLink& link)
        {
            for (int stores = 0; o + 4 <= end && stores < 16; stores++)
            {
                unsigned storeSize = 0, version = 0;
                At(data, end, o, storeSize);
                if (storeSize == 0) return true;
                if (storeSize < 24 || storeSize > end - o || !At(data, end, o + 4, version) || version != 0x53505331) return false;
                const bool title = SameGuid(data, end, o + 8, TitleFormat), model = SameGuid(data, end, o + 8, AppUserModelFormat);
                const size_t storeEnd = o + storeSize;
                for (size_t q = o + 24; (title || model) && q + 4 <= storeEnd;)
                {
                    unsigned valueSize = 0, id = 0;
                    unsigned short type = 0;
                    At(data, storeEnd, q, valueSize);
                    if (valueSize == 0) break;
                    if (valueSize < 13 || valueSize > storeEnd - q) return false;
                    At(data, storeEnd, q + 4, id);
                    At(data, storeEnd, q + 9, type);
                    unsigned length = 0;
                    if (title && id == 2 && type == 0x1F && At(data, q + valueSize, q + 13, length) && length <= JumpMaxText + 1)
                        Text16(data, q + valueSize, q + 17, length, link.Title);
                    short flag = 0;
                    if (model && id == 6 && type == 0x0B && At(data, q + valueSize, q + 13, flag)) link.Separator = flag != 0;
                    q += valueSize;
                }
                o = storeEnd;
            }
            return true;
        }

        /// A shell link (MS-SHLLINK) at o: its length and what the menu needs of it; false when it doesn't add up.
        bool ParseLink(const unsigned char* data, size_t size, size_t o, JumpLink& link)
        {
            unsigned header = 0, flags = 0;
            if (!At(data, size, o, header) || header != 0x4C || !At(data, size, o + 0x14, flags) || !At(data, size, o + 0x38, link.IconIndex)) return false;
            size_t p = o + 0x4C;
            if (flags & 0x1) // the target's IDList
            {
                unsigned short ids = 0;
                if (!At(data, size, p, ids) || ids > size - p - 2) return false;
                p += 2 + ids;
            }
            if (flags & 0x2) // LinkInfo: the target's local path
            {
                unsigned infoSize = 0, infoHeader = 0, infoFlags = 0, base = 0, suffix = 0, baseWide = 0, suffixWide = 0;
                if (!At(data, size, p, infoSize) || infoSize < 0x1C || infoSize > size - p) return false;
                const size_t end = p + infoSize;
                At(data, end, p + 4, infoHeader); At(data, end, p + 8, infoFlags);
                At(data, end, p + 16, base); At(data, end, p + 24, suffix);
                const bool wide = infoHeader >= 0x24 && At(data, end, p + 28, baseWide) && At(data, end, p + 32, suffixWide);
                std::wstring path, tail;
                if ((infoFlags & 1) && Terminated(data, end, p + (wide ? baseWide : base), wide, path))
                {
                    Terminated(data, end, p + (wide ? suffixWide : suffix), wide, tail);
                    link.Target = path + tail;
                }
                p = end;
            }
            const bool unicode = (flags & 0x80) != 0;
            std::wstring name;
            for (unsigned bit : { 0x4u, 0x8u, 0x10u, 0x20u, 0x40u }) // name, relative path, working folder, arguments, icon
            {
                if (!(flags & bit)) continue;
                unsigned short count = 0;
                if (!At(data, size, p, count)) return false;
                const size_t bytes = size_t{ count } * (unicode ? 2 : 1);
                if (bytes > size - p - 2) return false;
                std::wstring text;
                if (unicode) Text16(data, size, p + 2, count, text);
                else text = Ansi(data + p + 2, bytes);
                if (text.size() > JumpMaxPath) text.resize(JumpMaxPath);
                if (bit == 0x4) name = text;
                else if (bit == 0x20) link.Arguments = text;
                else if (bit == 0x40) link.Icon = text;
                p += 2 + bytes;
            }
            for (int blocks = 0;; blocks++) // the extra data blocks, until the terminal one (size under 4)
            {
                unsigned blockSize = 0, signature = 0;
                if (blocks > 64 || !At(data, size, p, blockSize)) return false;
                if (blockSize < 4) { p += 4; break; }
                if (blockSize < 8 || blockSize > size - p || !At(data, size, p + 4, signature)) return false;
                if (signature == 0xA0000009 && !LinkProperties(data, p + blockSize, p + 8, link)) return false;
                if (signature == 0xA0000001 && link.Target.empty() && blockSize >= 8 + 260 + 520) // the target with environment variables
                    Text16(data, p + blockSize, p + 8 + 260, 260, link.Target);
                p += blockSize;
            }
            if (link.Title.empty()) link.Title = name;
            if (link.Title.size() > JumpMaxText) link.Title.resize(JumpMaxText);
            link.Offset = o;
            link.Size = p - o;
            return true;
        }
    }

    std::vector<JumpEntry> ParseAutomaticDestinations(const unsigned char* data, size_t size)
    {
        const auto list = CompoundStream(data, size, L"DestList");
        const unsigned char* d = list.data();
        const size_t n = list.size();
        unsigned version = 0, count = 0;
        if (!At(d, n, 0, version) || !At(d, n, 4, count) || (version != 1 && version < 3) || version > 6 || count > JumpMaxEntries) return {};
        // Version 1 (Windows 7/8): 114 bytes then the path; 3 and later: 130 bytes, the path, 4 more bytes.
        const size_t fixed = version == 1 ? 114 : 130, tail = version == 1 ? 0 : 4;
        std::vector<JumpEntry> entries;
        for (size_t o = 32, i = 0; i < count; i++)
        {
            JumpEntry e;
            unsigned short length = 0;
            if (!At(d, n, o + 100, e.Time) || !At(d, n, o + 108, e.Pin) || !At(d, n, o + fixed - 2, length) || length > JumpMaxPath) return {};
            if (version != 1) At(d, n, o + 116, e.Uses);
            if (!Text16(d, n, o + fixed, length, e.Path) || n - (o + fixed + size_t{ length } * 2) < tail) return {};
            if (e.Pin < -1) e.Pin = -1;
            o += fixed + size_t{ length } * 2 + tail;
            // A path goes quoted on the app's command line: one with a quote or a control character (no file name has them) is left out.
            if (std::none_of(e.Path.begin(), e.Path.end(), [](wchar_t c) { return c == L'"' || c < 0x20; })) entries.push_back(std::move(e));
        }
        return entries;
    }

    std::vector<JumpCategory> ParseCustomDestinations(const unsigned char* data, size_t size)
    {
        unsigned version = 0, count = 0;
        std::vector<JumpCategory> categories;
        if (!At(data, size, 0, version) || version != 2 || !At(data, size, 4, count)) return categories;
        size_t o = 12;
        for (unsigned c = 0; c < count && c < JumpMaxCategories; c++)
        {
            JumpCategory category;
            unsigned links = 0, footer = 0;
            if (!At(data, size, o, category.Kind)) break;
            o += 4;
            if (category.Kind == 0)
            {
                unsigned short length = 0;
                if (!At(data, size, o, length) || length > JumpMaxText || !Text16(data, size, o + 2, length, category.Name)) break;
                o += 2 + size_t{ length } * 2;
            }
            if (category.Kind == 1)
            {
                if (!At(data, size, o, category.Known)) break;
                o += 4;
            }
            else if (category.Kind == 0 || category.Kind == 2)
            {
                if (!At(data, size, o, links) || links > JumpMaxLinks) break;
                o += 4;
                bool ok = true;
                for (unsigned l = 0; l < links && ok; l++)
                {
                    JumpLink link;
                    ok = SameGuid(data, size, o, ShellLinkClass) && ParseLink(data, size, o + 16, link); // only shell links: another kind's length is unknown
                    if (ok) { o = link.Offset + link.Size; category.Links.push_back(std::move(link)); }
                }
                if (!ok) break;
            }
            else break;
            if (!At(data, size, o, footer) || footer != 0xBABFFBAB) break;
            o += 4;
            categories.push_back(std::move(category));
        }
        return categories;
    }

    JumpMenu JumpListMenu(const std::vector<JumpEntry>& entries, const std::vector<JumpCategory>& categories, size_t max, bool explorer)
    {
        JumpMenu menu;
        menu.Frequent = explorer;
        for (const auto& c : categories)
        {
            if (c.Kind == 1) menu.Frequent = c.Known == 1;
            if (c.Kind == 2) for (const auto& l : c.Links) if (menu.Tasks.size() < JumpMaxLinks) menu.Tasks.push_back(l);
            if (c.Kind == 0 && !c.Links.empty() && !c.Name.empty())
            {
                menu.Custom.push_back(c);
                if (menu.Custom.back().Links.size() > max) menu.Custom.back().Links.resize(max);
            }
        }
        for (const auto& e : entries)
            if (!e.Path.empty()) (e.Pin >= 0 ? menu.Pinned : menu.Listed).push_back(e);
        std::stable_sort(menu.Pinned.begin(), menu.Pinned.end(), [](const JumpEntry& a, const JumpEntry& b) { return a.Pin < b.Pin; });
        if (menu.Frequent) std::stable_sort(menu.Listed.begin(), menu.Listed.end(), [](const JumpEntry& a, const JumpEntry& b) { return a.Uses != b.Uses ? a.Uses > b.Uses : a.Time > b.Time; });
        else std::stable_sort(menu.Listed.begin(), menu.Listed.end(), [](const JumpEntry& a, const JumpEntry& b) { return a.Time > b.Time; });
        if (menu.Listed.size() > max) menu.Listed.resize(max);
        if (menu.Pinned.size() > JumpMaxLinks) menu.Pinned.resize(JumpMaxLinks);
        while (!menu.Tasks.empty() && menu.Tasks.back().Separator) menu.Tasks.pop_back(); // a separator at the end separates nothing
        return menu;
    }

    // ---------- games (KOS Engine's library cache) ----------
    const wchar_t* const GameLaunchers[] = { L"steam:", L"epic:", L"ea:", L"ubisoft:", L"riot:", L"gog:", L"xbox:", L"battlenet:", L"rockstar:", L"minecraft:", L"added:" };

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
        // The launcher's own program, by its fixed name.
        const auto launcher = [&](const std::wstring& path, const wchar_t* name)
        {
            return !path.empty() && LocalPath(path) == path && _wcsicmp(path.substr(path.find_last_of(L'\\') + 1).c_str(), name) == 0 && isFile(path) && AdminOwned(path);
        };
        if (StartsWith(id, L"steam:") && Chars(rest(L"steam:"), 1, 10, Digit)) { start = { true, L"steam://rungameid/" + rest(L"steam:") }; return true; }
        if (StartsWith(id, L"riot:"))
        {
            const auto r = rest(L"riot:");
            const auto dot = r.find(L'.');
            const auto riotChar = [](wchar_t c) { return (c >= L'a' && c <= L'z') || Digit(c) || c == L'_'; };
            if (dot != std::wstring::npos && Chars(r.substr(0, dot), 1, 40, riotChar) && Chars(r.substr(dot + 1), 1, 20, riotChar))
            {
                const auto& client = game.LaunchData;
                if (!launcher(client, L"RiotClientServices.exe")) return false;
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
        const auto lowerDigit = [](wchar_t c) { return (c >= L'a' && c <= L'z') || Digit(c); };
        if (StartsWith(id, L"xbox:"))
        {
            // <package family>!<app>: Windows starts it, as its tile does.
            const auto app = rest(L"xbox:");
            const auto bang = app.find(L'!'), mark = app.find(L'_');
            const auto appId = [](wchar_t c) { return Letter(c) || Digit(c) || c == L'.'; };
            if (bang == std::wstring::npos || mark == std::wstring::npos || mark > bang || !Chars(app.substr(0, mark), 3, 50, [&](wchar_t c) { return appId(c) || c == L'-'; })
                || !Chars(app.substr(mark + 1, bang - mark - 1), 13, 13, lowerDigit) || !Chars(app.substr(bang + 1), 1, 64, appId) || !Letter(app[bang + 1])) return false;
            // Still installed: with the package gone, a shortcut any program made with the same id would open instead.
            UINT32 count = 0, length = 0;
            const LONG found = GetPackagesByPackageFamily(app.substr(0, bang).c_str(), &count, nullptr, &length, nullptr);
            if ((found != ERROR_SUCCESS && found != ERROR_INSUFFICIENT_BUFFER) || !count) return false;
            start = { true, L"shell:AppsFolder\\" + app };
            return true;
        }
        if (StartsWith(id, L"battlenet:") && Chars(rest(L"battlenet:"), 1, 40, [&](wchar_t c) { return lowerDigit(c) || c == L'_'; }))
        {
            const auto colon = game.LaunchData.find(L':');
            if (colon == std::wstring::npos || !Chars(game.LaunchData.substr(0, colon), 0, 8, [](wchar_t c) { return Letter(c) || Digit(c); })) return false;
            const auto client = game.LaunchData.substr(colon + 1);
            if (!launcher(client, L"Battle.net.exe")) return false;
            start = { false, client, colon ? L"--exec=\"launch " + game.LaunchData.substr(0, colon) + L"\"" : L"--game=" + rest(L"battlenet:") };
            return true;
        }
        if (id == L"minecraft:java")
        {
            if (!launcher(game.LaunchData, L"MinecraftLauncher.exe")) return false;
            start = { false, game.LaunchData };
            return true;
        }
        if ((StartsWith(id, L"gog:") && Chars(rest(L"gog:"), 1, 15, Digit)) || (StartsWith(id, L"rockstar:") && Chars(rest(L"rockstar:"), 1, 30, [&](wchar_t c) { return lowerDigit(c) || c == L'_'; })))
        {
            // GOG games carry no DRM: the program the game's own .info names; a Rockstar game's own program brings its launcher up. Inside the game's folder.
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

extern "C" int KosStartBarMenuRows(int open, int admin, int pin, int taskbar, int windows, const int* processes, int count, int* out)
{
    std::vector<KosStart::EndRefusal> refusals;
    for (int i = 0; i < count; i++) refusals.push_back(static_cast<KosStart::EndRefusal>(processes[i]));
    const auto rows = KosStart::BarMenuRows(open != 0, admin != 0, static_cast<KosStart::PinRow>(pin), taskbar, static_cast<size_t>(windows), refusals);
    for (size_t i = 0; i < rows.size() && i < 16; i++) out[i] = rows[i];
    return static_cast<int>((std::min)(rows.size(), size_t{ 16 }));
}

extern "C" int KosStartRunAsAdmin(const wchar_t* appId, const wchar_t* exe, const wchar_t* kos) { return KosStart::RunAsAdminFor(appId ? appId : L"", exe ? exe : L"", kos ? kos : L"") ? 1 : 0; }

extern "C" unsigned long long KosStartJumpHash(const wchar_t* appId) { return KosStart::JumpListHash(appId ? appId : L""); }

bool KosStart::ResourceTitleAllowed(const std::wstring& text)
{
    if (text.rfind(L"@{", 0) == 0) return true; // a package's resource
    if (text.empty() || text[0] != L'@') return false;
    const auto comma = text.find(L',');
    const auto raw = text.substr(1, comma == std::wstring::npos ? std::wstring::npos : comma - 1);
    wchar_t file[MAX_PATH] = {};
    const DWORD n = ExpandEnvironmentStringsW(raw.c_str(), file, MAX_PATH);
    if (!n || n > MAX_PATH) return false;
    for (auto& c : file) if (c == L'/') c = L'\\';
    if (file[0] && file[1] == L':' && file[2] == L'\\') return GetDriveTypeW(std::wstring(file, 3).c_str()) == DRIVE_FIXED;
    return !wcschr(file, L'\\') && !wcschr(file, L':'); // a bare file name (Windows' own search)
}

extern "C" int KosStartResourceTitle(const wchar_t* text) { return KosStart::ResourceTitleAllowed(text ? text : L"") ? 1 : 0; }

bool KosStart::StraightAlpha(const unsigned char* bgra, size_t pixels)
{
    for (size_t i = 0; i < pixels; i++, bgra += 4)
        if (bgra[0] > bgra[3] || bgra[1] > bgra[3] || bgra[2] > bgra[3]) return true;
    return false;
}

bool KosStart::SearchEdit(std::wstring& query, bool& all, SearchKey key, wchar_t ch)
{
    if (key == SearchKey::Char && (ch < 32 || ch == 127)) return false;
    const bool selected = all && !query.empty();
    all = key == SearchKey::SelectAll && !query.empty();
    if (selected && key != SearchKey::SelectAll && key != SearchKey::Other) query.clear();
    switch (key)
    {
    case SearchKey::Char:
        if (query.size() >= 100) return selected;
        query += ch;
        return true;
    case SearchKey::Back:
        if (selected) return true;
        if (query.empty()) return false;
        query.pop_back();
        return true;
    case SearchKey::WordBack:
        if (selected) return true;
        if (query.empty()) return false;
        while (!query.empty() && query.back() == L' ') query.pop_back();
        while (!query.empty() && query.back() != L' ') query.pop_back();
        return true;
    case SearchKey::Delete: return selected;
    default: return false;
    }
}

extern "C" int KosStartSearchEdit(wchar_t* query, int length, int* all, int key, wchar_t ch)
{
    if (!query || !all || length <= 0) return -1;
    std::wstring q(query, wcsnlen(query, length));
    bool a = *all != 0;
    const bool changed = KosStart::SearchEdit(q, a, static_cast<KosStart::SearchKey>(key), ch);
    if (q.size() >= static_cast<size_t>(length)) return -1;
    wcscpy_s(query, length, q.c_str());
    *all = a ? 1 : 0;
    return changed ? 1 : 0;
}

extern "C" int KosStartStraightAlpha(const unsigned char* bgra, int pixels) { return bgra && pixels > 0 && KosStart::StraightAlpha(bgra, pixels) ? 1 : 0; }

extern "C" int KosStartTaskbarIdPath(const wchar_t* appId) { return KosStart::TaskbarIdPath(appId ? appId : L""); }

namespace
{
    int Lines(const std::wstring& text, wchar_t* out, int outLength, int count)
    {
        if (static_cast<int>(text.size()) >= outLength) return -2;
        wcscpy_s(out, outLength, text.c_str());
        return count;
    }
}

extern "C" int KosStartParseAutomatic(const unsigned char* data, int size, wchar_t* out, int outLength)
try
{
    const auto entries = KosStart::ParseAutomaticDestinations(data, size > 0 ? static_cast<size_t>(size) : 0);
    std::wstring text;
    for (const auto& e : entries) text += std::to_wstring(e.Pin) + L"\t" + std::to_wstring(e.Time) + L"\t" + std::to_wstring(e.Uses) + L"\t" + e.Path + L"\n";
    return Lines(text, out, outLength, static_cast<int>(entries.size()));
}
catch (...) { return -3; }

extern "C" int KosStartParseCustom(const unsigned char* data, int size, wchar_t* out, int outLength)
try
{
    const auto categories = KosStart::ParseCustomDestinations(data, size > 0 ? static_cast<size_t>(size) : 0);
    std::wstring text;
    for (const auto& c : categories)
    {
        text += L"C\t" + std::to_wstring(c.Kind) + L"\t" + c.Name + L"\t" + std::to_wstring(c.Known) + L"\n";
        for (const auto& l : c.Links)
            text += L"L\t" + std::to_wstring(l.Offset) + L"\t" + std::to_wstring(l.Size) + L"\t" + l.Title + L"\t" + l.Target + L"\t" + l.Arguments + L"\t" +
                l.Icon + L"\t" + std::to_wstring(l.IconIndex) + L"\t" + (l.Separator ? L"1" : L"0") + L"\n";
    }
    return Lines(text, out, outLength, static_cast<int>(categories.size()));
}
catch (...) { return -3; }

extern "C" int KosStartJumpMenu(const unsigned char* automatic, int automaticSize, const unsigned char* custom, int customSize, int max, int explorer, wchar_t* out, int outLength)
try
{
    const auto menu = KosStart::JumpListMenu(KosStart::ParseAutomaticDestinations(automatic, automaticSize > 0 ? static_cast<size_t>(automaticSize) : 0),
        KosStart::ParseCustomDestinations(custom, customSize > 0 ? static_cast<size_t>(customSize) : 0), max > 0 ? static_cast<size_t>(max) : 0, explorer != 0);
    std::wstring text = menu.Frequent ? L"F\n" : L"R\n";
    for (const auto& e : menu.Pinned) text += L"P\t" + e.Path + L"\n";
    for (const auto& c : menu.Custom)
    {
        text += L"C\t" + c.Name + L"\n";
        for (const auto& l : c.Links) text += L"I\t" + l.Title + L"\n";
    }
    for (const auto& e : menu.Listed) text += L"L\t" + e.Path + L"\n";
    for (const auto& t : menu.Tasks) text += (t.Separator ? L"S\t" : L"T\t") + t.Title + L"\n";
    return Lines(text, out, outLength, static_cast<int>(menu.Pinned.size() + menu.Listed.size() + menu.Tasks.size()));
}
catch (...) { return -3; }

extern "C" int KosStartPanelLook(const wchar_t* config)
{
    try { return static_cast<int>(KosStart::ParseConfig(config ? config : L"").Panel); }
    catch (...) { return -3; }
}

extern "C" int KosStartFrames(const wchar_t* config, double hertz)
{
    try
    {
        const bool sixty = KosStart::ParseConfig(config ? config : L"").Sixty;
        int frames = 0;
        double last = -1000;
        for (int i = 0; i < static_cast<int>(hertz + 0.5); i++)
            if (const double at = i * 1000.0 / hertz; KosStart::FrameDue(at - last, sixty)) { frames++; last = at; }
        return frames;
    }
    catch (...) { return -3; }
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

// ---------- the phone's panel (PhoneCore.h) ----------
namespace KosStart
{
    static const wchar_t* const PictureEnds[] = { L".jpg", L".jpeg", L".png", L".webp", L".heic", L".heif", L".gif", L".bmp", L".avif", L".dng" };

    PhoneLine ParsePhoneLine(const std::wstring& json, PhoneView& view, PhoneExtra& extra)
    {
        JsonObject o{ nullptr };
        PhoneExtra x;
        const auto take = [&](PhoneLine kind) { extra = std::move(x); return kind; };
        if (json.empty() || json.size() > MaxPhoneLine || !DepthOk(json, 4) || !JsonObject::TryParse(json, o)) return PhoneLine::Bad;
        try // GetNamed* throws on a missing field or another type: such a line is bad as a whole
        {
            const auto text = [](const JsonObject& from, const wchar_t* name, size_t max)
            {
                std::wstring s{ from.GetNamedString(name) };
                if (s.size() > max) throw winrt::hresult_invalid_argument();
                return s;
            };
            const auto number = [](const JsonObject& from, const wchar_t* name, double low, double high)
            {
                const double n = from.GetNamedNumber(name);
                if (!(n >= low && n <= high)) throw winrt::hresult_invalid_argument();
                return n;
            };
            const std::wstring t = text(o, L"t", 16);
            if (t == L"none") { view = {}; return PhoneLine::None; }
            if (t == L"icon") { x.Id = text(o, L"id", 16); x.Data = text(o, L"image", (MaxPhoneIcon + 2) / 3 * 4); return take(PhoneLine::Icon); }
            if (o.HasKey(L"move")) x.Move = static_cast<int>(number(o, L"move", 1, 1e9));
            if (t == L"done") { x.Id = text(o, L"what", 16); x.Ok = o.GetNamedBoolean(L"ok"); return take(PhoneLine::Done); }
            if (t == L"photo") { x.Id = text(o, L"id", 16); x.Data = text(o, L"image", (MaxPhoneThumb + 2) / 3 * 4); return take(PhoneLine::Photo); }
            if (t == L"file-go") return take(PhoneLine::FileGo);
            if (t == L"file-got") { x.Size = static_cast<long long>(number(o, L"size", 0, static_cast<double>(MaxPhoneFile))); return take(PhoneLine::FileGot); }
            if (t == L"photo-send") { x.Id = text(o, L"name", 120); x.Size = static_cast<long long>(number(o, L"size", 1, static_cast<double>(MaxPhonePicture))); return take(PhoneLine::PhotoSend); }
            if (t == L"photo-data") { x.Data = text(o, L"data", (PhonePart + 2) / 3 * 4); return take(PhoneLine::PhotoData); }
            if (t == L"text") { x.Data = text(o, L"text", 4000); return take(PhoneLine::Text); }
            if (t != L"phone") return PhoneLine::Bad;
            PhoneView v;
            v.There = true;
            v.Name = text(o, L"name", 64);
            v.Battery = static_cast<int>(number(o, L"battery", 0, 100));
            v.Charging = o.GetNamedBoolean(L"charging");
            v.FullMin = static_cast<int>(number(o, L"fullMin", -1, 6000));
            v.Dnd = static_cast<int>(number(o, L"dnd", -1, 1));
            v.Ring = o.GetNamedBoolean(L"ring");
            v.NotesOn = o.GetNamedBoolean(L"notesOn");
            v.Held = static_cast<int>(number(o, L"held", 0, MaxPhoneNotes));
            for (const auto& item : o.GetNamedArray(L"notes"))
            {
                if (v.Notes.size() >= MaxPhoneNotes) return PhoneLine::Bad;
                const auto n = item.GetObject();
                v.Notes.push_back({ text(n, L"id", 16), text(n, L"app", 40), text(n, L"icon", 16), text(n, L"title", 100), text(n, L"text", 1000),
                    static_cast<long long>(number(n, L"when", 0, 253402300799999.0)), n.GetNamedBoolean(L"clear"), n.GetNamedBoolean(L"reply") });
            }
            if (o.HasKey(L"media"))
            {
                const auto m = o.GetNamedObject(L"media");
                v.Media = true;
                v.Title = text(m, L"title", 100); v.Artist = text(m, L"artist", 100);
                v.Playing = m.GetNamedBoolean(L"playing"); v.Next = m.GetNamedBoolean(L"next");
            }
            if (o.HasKey(L"can"))
                for (const auto& item : o.GetNamedArray(L"can")) { const std::wstring can{ item.GetString() }; v.Files |= can == L"files"; v.Clip |= can == L"clip"; }
            if (o.HasKey(L"photos"))
                for (const auto& item : o.GetNamedArray(L"photos"))
                {
                    const std::wstring photo{ item.GetString() };
                    if (v.Photos.size() >= MaxPhonePhotos || photo.empty() || photo.size() > 16) return PhoneLine::Bad;
                    v.Photos.push_back(photo);
                }
            if (o.HasKey(L"call"))
            {
                const auto c = o.GetNamedObject(L"call");
                v.CallId = text(c, L"id", 16); v.Caller = text(c, L"name", 100);
                v.CallDecline = c.GetNamedBoolean(L"decline"); v.CallSilence = c.GetNamedBoolean(L"silence"); v.CallSilenced = c.GetNamedBoolean(L"silenced");
            }
            view = std::move(v);
            return PhoneLine::Phone;
        }
        catch (const winrt::hresult_error&) { return PhoneLine::Bad; }
    }

    bool ParseNotices(const std::wstring& json, NoticesView& view)
    {
        JsonObject o{ nullptr };
        if (json.empty() || json.size() > MaxPhoneLine || !DepthOk(json, 4) || !JsonObject::TryParse(json, o)) return false;
        try // as ParsePhoneLine: a missing field or another type makes the whole line bad
        {
            if (o.GetNamedString(L"t") != L"notices") return false;
            NoticesView v;
            v.There = true;
            v.Quiet = o.GetNamedBoolean(L"quiet");
            v.ByGame = o.GetNamedBoolean(L"byGame");
            const auto items = o.GetNamedArray(L"items");
            if (items.Size() > MaxNotices) return false;
            for (const auto& value : items)
            {
                const auto i = value.GetObject();
                NoticeItem n;
                const double id = i.GetNamedNumber(L"id"), when = i.GetNamedNumber(L"when");
                n.Title = i.GetNamedString(L"title"); n.Text = i.GetNamedString(L"text");
                if (!(id >= 1 && id <= 2147483647.0) || !(when >= 0 && when <= 4e12) || n.Title.size() > MaxNoticeTitle || n.Text.size() > MaxNoticeText) return false;
                n.Id = static_cast<int>(id); n.When = static_cast<long long>(when);
                n.Warning = i.GetNamedBoolean(L"warning"); n.Act = i.GetNamedBoolean(L"act");
                v.Items.push_back(std::move(n));
            }
            view = std::move(v);
            return true;
        }
        catch (const winrt::hresult_error&) { return false; }
    }

    std::wstring NoticeAskLine(const std::wstring& what, int id, bool on)
    {
        JsonObject o;
        o.SetNamedValue(L"t", JsonValue::CreateStringValue(what));
        if (what == L"quiet") o.SetNamedValue(L"on", JsonValue::CreateBooleanValue(on));
        if (id > 0) o.SetNamedValue(L"id", JsonValue::CreateStringValue(std::to_wstring(id)));
        return std::wstring(o.Stringify());
    }

    // ---------- the other apps' notifications ----------
    bool AppIdOk(const std::wstring& app)
    {
        return !app.empty() && app.size() <= 512 && app.find(L':') == std::wstring::npos && app.front() != L'\\' && app.front() != L'/' && app.find(L"..") == std::wstring::npos
            && std::none_of(app.begin(), app.end(), [](wchar_t c) { return c < 32; });
    }

    /// Cut to max, never in the middle of a pair, without the blanks around it.
    static std::wstring Shown(std::wstring_view text, size_t max)
    {
        const auto blank = L" \t\r\n";
        const auto from = text.find_first_not_of(blank);
        if (from == std::wstring_view::npos) return {};
        std::wstring s(text.substr(from, text.find_last_not_of(blank) - from + 1));
        std::erase(s, L'\r');
        if (s.size() > max) { s.resize(max); if (IS_HIGH_SURROGATE(s.back())) s.pop_back(); }
        return s;
    }

    bool ParseToast(const std::wstring& xml, AppNotice& notice)
    {
        using namespace winrt::Windows::Data::Xml::Dom;
        if (xml.empty() || xml.size() > MaxToast) return false;
        try
        {
            XmlLoadSettings settings; // no DTD and nothing from outside, as by default
            settings.MaxElementDepth(16);
            XmlDocument document;
            document.LoadXml(xml, settings);
            const auto root = document.DocumentElement();
            if (root.NodeName() != L"toast") return false;
            // shortcut: a text the app fills in later ("{name}", its values in NotificationData) shows as written; read that table if one ever matters.
            std::wstring title, text;
            const auto binding = root.SelectSingleNode(L"visual/binding[.//text]");
            if (!binding) return false;
            for (const auto& node : binding.SelectNodes(L".//text[not(@placement='attribution')]"))
            {
                const auto line = Shown(node.InnerText(), MaxNoticeText);
                if (line.empty()) continue;
                if (title.empty()) title = line; else if (text.size() < MaxNoticeText) text += (text.empty() ? L"" : L"\n") + line;
            }
            if (title.empty()) return false;
            notice.Title = Shown(title, MaxNoticeTitle); notice.Text = Shown(text, MaxNoticeText);
            notice.Uri.clear();
            // One meant for one app only (a sign-in's answer, say) isn't handed to whatever opens such links: that app is opened instead.
            if (root.GetAttribute(L"activationType") == L"protocol" && root.GetAttribute(L"protocolActivationTargetApplicationPfn").empty())
            {
                const std::wstring link(root.GetAttribute(L"launch"));
                const auto colon = link.find(L':'); // a scheme of its own: no drive letter, and no file
                if (colon != std::wstring::npos && colon >= 2 && link.size() <= 4096 && iswalpha(link[0]) && _wcsnicmp(link.c_str(), L"file:", 5) != 0
                    && std::all_of(link.begin(), link.begin() + colon, [](wchar_t c) { return c < 128 && (iswalnum(c) || c == L'+' || c == L'-' || c == L'.'); })
                    && std::none_of(link.begin(), link.end(), [](wchar_t c) { return c < 32; })) notice.Uri = link;
            }
            return true;
        }
        catch (const winrt::hresult_error&) { return false; }
    }

    void GroupByApp(std::vector<AppNotice>& notices)
    {
        std::vector<AppNotice> grouped;
        grouped.reserve(notices.size());
        for (size_t i = 0; i < notices.size(); i++)
        {
            const auto app = notices[i].App; // moved from below
            if (app.empty()) continue;
            for (size_t j = i; j < notices.size(); j++) if (notices[j].App == app) { grouped.push_back(std::move(notices[j])); notices[j].App.clear(); }
        }
        notices = std::move(grouped);
    }

    void OnlyListed(std::vector<AppNotice>& notices, const std::wstring& settings)
    {
        std::erase_if(notices, [&](const AppNotice& n)
        {
            DWORD listed = 1, size = sizeof listed;
            return RegGetValueW(HKEY_CURRENT_USER, (settings + L"\\" + n.App).c_str(), L"ShowInActionCenter", RRF_RT_REG_DWORD, nullptr, &listed, &size) == ERROR_SUCCESS && listed == 0;
        });
    }

    std::vector<long long> Dismissed::Save() const
    {
        std::vector<long long> n{ Until };
        for (const auto& [id, arrived] : Ones) { n.push_back(id); n.push_back(arrived); }
        return n;
    }
    void Dismissed::Load(const std::vector<long long>& n)
    {
        *this = {};
        if (n.size() % 2 == 0 || n.size() > 1 + 2 * MaxAppNotices) return;
        Until = n[0];
        for (size_t i = 1; i < n.size(); i += 2) Ones.push_back({ n[i], n[i + 1] });
    }

    /// Windows' own SQLite, loaded the first time it is needed: only with the option on.
    struct Sqlite
    {
#define KOS_SQLITE(name) decltype(&::sqlite3_##name) name = nullptr
        KOS_SQLITE(open_v2); KOS_SQLITE(close_v2); KOS_SQLITE(busy_timeout); KOS_SQLITE(prepare_v2); KOS_SQLITE(step); KOS_SQLITE(finalize);
        KOS_SQLITE(bind_int64); KOS_SQLITE(column_int64); KOS_SQLITE(column_blob); KOS_SQLITE(column_bytes);
#undef KOS_SQLITE
        bool Ok = false;
        Sqlite()
        {
            const auto dll = LoadLibraryExW(L"winsqlite3.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
            if (!dll) return;
            const auto take = [&](auto& f, const char* name) { f = reinterpret_cast<std::remove_reference_t<decltype(f)>>(GetProcAddress(dll, name)); return f != nullptr; };
            Ok = take(open_v2, "sqlite3_open_v2") && take(close_v2, "sqlite3_close_v2") && take(busy_timeout, "sqlite3_busy_timeout") && take(prepare_v2, "sqlite3_prepare_v2")
                && take(step, "sqlite3_step") && take(finalize, "sqlite3_finalize") && take(bind_int64, "sqlite3_bind_int64") && take(column_int64, "sqlite3_column_int64")
                && take(column_blob, "sqlite3_column_blob") && take(column_bytes, "sqlite3_column_bytes");
        }
    };
    static const Sqlite& Sql() { static const Sqlite s; return s; }

    void AppNoticeFile::Close()
    {
        if (_db) Sql().close_v2(static_cast<sqlite3*>(_db));
        _db = nullptr; _version = -1;
    }

    AppNoticeFile::Got AppNoticeFile::Read(const std::wstring& path, long long now, Dismissed& dismissed, std::vector<AppNotice>& notices)
    {
        const auto& q = Sql();
        if (!q.Ok) return Got::Failed;
        if (!_db)
        {
            sqlite3* db = nullptr;
            const int opened = q.open_v2(winrt::to_string(path).c_str(), &db, SQLITE_OPEN_READONLY, nullptr);
            _db = db; // even a failed one is closed
            if (opened != SQLITE_OK) { Close(); return Got::Failed; }
            q.busy_timeout(db, 200);
        }
        const auto db = static_cast<sqlite3*>(_db);
        struct Statement { const Sqlite& Q; sqlite3_stmt* S = nullptr; ~Statement() { Q.finalize(S); } };
        const auto failed = [&](int code) { if ((code & 0xFF) == SQLITE_BUSY || (code & 0xFF) == SQLITE_LOCKED) return Got::Busy; Close(); return Got::Failed; };

        int version = 0;
        {
            Statement s{ q };
            if (const int r = q.prepare_v2(db, "pragma data_version", -1, &s.S, nullptr); r != SQLITE_OK) return failed(r);
            if (const int r = q.step(s.S); r != SQLITE_ROW) return failed(r);
            version = static_cast<int>(q.column_int64(s.S, 0));
        }
        if (version == _version) return Got::Same;

        if (dismissed.Until > now) dismissed.Until = now; // the clock went back: what comes next still shows
        Statement s{ q };
        const char* sql = "select n.Id, n.ArrivalTime, h.PrimaryId, n.Tag, n.[Group], n.Payload from Notification n join NotificationHandler h on h.RecordId = n.HandlerId "
            "where n.Type = 'toast' and n.PayloadType = 'Xml' and length(n.Payload) <= ?3 and n.ArrivalTime > ?1 and (ifnull(n.ExpiryTime, 0) = 0 or n.ExpiryTime > ?2) order by n.ArrivalTime desc, n.Id desc limit ?4";
        if (const int r = q.prepare_v2(db, sql, -1, &s.S, nullptr); r != SQLITE_OK) return failed(r);
        q.bind_int64(s.S, 1, dismissed.Until); q.bind_int64(s.S, 2, now); q.bind_int64(s.S, 3, MaxToast); q.bind_int64(s.S, 4, MaxAppNotices);
        const auto text = [&](int column)
        {
            const auto bytes = static_cast<const char*>(q.column_blob(s.S, column));
            const int length = q.column_bytes(s.S, column);
            std::wstring w(bytes && length > 0 ? MultiByteToWideChar(CP_UTF8, 0, bytes, length, nullptr, 0) : 0, L'\0');
            if (!w.empty()) MultiByteToWideChar(CP_UTF8, 0, bytes, length, w.data(), static_cast<int>(w.size()));
            return w;
        };
        std::vector<AppNotice> read;
        std::vector<std::pair<long long, long long>> still;
        int r;
        while ((r = q.step(s.S)) == SQLITE_ROW)
        {
            AppNotice n;
            const long long id = q.column_int64(s.S, 0);
            n.Arrived = q.column_int64(s.S, 1);
            if (dismissed.Has(id, n.Arrived)) { still.push_back({ id, n.Arrived }); continue; }
            n.When = (n.Arrived - 116444736000000000) / 10000;
            n.App = text(2); n.Tag = text(3); n.Group = text(4);
            if (id < 1 || id > INT_MAX || n.When < 0 || n.When > 4000000000000 || n.App.empty() || n.App.size() > 512 || !ParseToast(text(5), n)) continue; // not one to show
            n.Id = -static_cast<int>(id);
            read.push_back(std::move(n));
        }
        if (r != SQLITE_DONE) return failed(r);
        dismissed.Ones = std::move(still);
        _version = version;
        GroupByApp(read);
        notices = std::move(read);
        return Got::New;
    }

    std::wstring PhoneAskLine(const std::wstring& what, bool on, const std::wstring& id, const std::wstring& text, int move)
    {
        JsonObject o;
        o.SetNamedValue(L"t", JsonValue::CreateStringValue(what));
        if (what == L"ring" || what == L"dnd" || what == L"open" || what == L"copied") o.SetNamedValue(L"on", JsonValue::CreateBooleanValue(on));
        if (!id.empty()) o.SetNamedValue(L"id", JsonValue::CreateStringValue(id));
        if (!text.empty()) o.SetNamedValue(what == L"media" || what == L"call" ? L"key" : L"text", JsonValue::CreateStringValue(text));
        if (move) o.SetNamedValue(L"move", JsonValue::CreateNumberValue(move));
        return std::wstring(o.Stringify());
    }

    std::wstring PhoneFileLine(const std::wstring& name, long long size, int move)
    {
        JsonObject o;
        o.SetNamedValue(L"t", JsonValue::CreateStringValue(L"file"));
        o.SetNamedValue(L"name", JsonValue::CreateStringValue(name));
        o.SetNamedValue(L"size", JsonValue::CreateNumberValue(static_cast<double>(size))); // exact: under 2^53
        if (move) o.SetNamedValue(L"move", JsonValue::CreateNumberValue(move));
        return std::wstring(o.Stringify());
    }

    std::wstring PictureName(const std::wstring& name)
    {
        std::wstring n;
        for (const wchar_t c : name) if (c >= 32 && c != 127 && !wcschr(L"<>:\"/\\|?*", c)) n += c;
        while (!n.empty() && (n.back() == L' ' || n.back() == L'.')) n.pop_back();
        const auto dot = n.find_last_of(L'.');
        if (dot == std::wstring::npos) return {};
        const auto end = n.substr(dot);
        if (std::none_of(std::begin(PictureEnds), std::end(PictureEnds), [&](const wchar_t* e) { return _wcsicmp(end.c_str(), e) == 0; })) return {};
        auto stem = n.substr(0, (std::min)(dot, static_cast<size_t>(100)));
        while (!stem.empty() && (stem.front() == L' ' || stem.front() == L'.')) stem.erase(0, 1);
        while (!stem.empty() && (stem.back() == L' ' || stem.back() == L'.')) stem.pop_back();
        // A device's name (CON, COM1...), also before a first dot, is no file's: with a mark before it, it is.
        const auto first = stem.substr(0, stem.find(L'.'));
        const bool device = _wcsicmp(first.c_str(), L"CON") == 0 || _wcsicmp(first.c_str(), L"PRN") == 0 || _wcsicmp(first.c_str(), L"AUX") == 0 || _wcsicmp(first.c_str(), L"NUL") == 0
            || (first.size() == 4 && (_wcsnicmp(first.c_str(), L"COM", 3) == 0 || _wcsnicmp(first.c_str(), L"LPT", 3) == 0));
        return (stem.empty() ? L"Photo" : device ? L"_" + stem : stem) + end;
    }
}

extern "C"
{
    /// Reads the lines one after another; writes what is known at the end and returns the last line's PhoneLine.
    __declspec(dllexport) int KosPhoneLines(const wchar_t* const* lines, int count, wchar_t* out, int length)
    {
        KosStart::PhoneView v;
        KosStart::PhoneExtra x;
        int last = 0;
        for (int i = 0; i < count; i++) last = static_cast<int>(KosStart::ParsePhoneLine(lines[i], v, x));
        std::wstring text = (v.There ? L"there|" : L"gone|") + v.Name + L"|" + std::to_wstring(v.Battery) + L"|" + std::to_wstring(v.FullMin) + L"|" + std::to_wstring(v.Dnd) + L"|" + std::to_wstring(v.Held)
            + L"|" + (v.Media ? v.Title : L"-") + L"|" + x.Id + L"|" + (x.Ok ? L"ok" : L"no");
        if (v.Files || v.Clip || !v.Photos.empty() || !v.CallId.empty() || x.Size) text += std::wstring(L"|") + (v.Files ? L"F" : L"") + (v.Clip ? L"C" : L"") + L"|" + std::to_wstring(v.Photos.size()) + L"|" + v.Caller
            + (v.CallDecline ? L"/decline" : L"") + (v.CallSilence ? L"/silence" : L"") + (v.CallSilenced ? L"/silenced" : L"") + L"|" + std::to_wstring(x.Size);
        if (x.Move) text += L"|m" + std::to_wstring(x.Move);
        for (const auto& n : v.Notes) text += L"\n" + n.Id + L"|" + n.Title + L"|" + n.Text + (n.Clear ? L"|x" : L"|") + (n.Reply ? L"|r" : L"|");
        return wcscpy_s(out, length, text.c_str()) == 0 ? last : -2;
    }
    __declspec(dllexport) int KosPhoneAsk(const wchar_t* what, int on, const wchar_t* id, const wchar_t* text, wchar_t* out, int length)
    {
        const auto line = KosStart::PhoneAskLine(what, on != 0, id, text);
        return wcscpy_s(out, length, line.c_str()) == 0 ? static_cast<int>(line.size()) : -2;
    }
    __declspec(dllexport) int KosPhonePictureName(const wchar_t* name, wchar_t* out, int length)
    {
        const auto n = KosStart::PictureName(name);
        return wcscpy_s(out, length, n.c_str()) == 0 ? static_cast<int>(n.size()) : -2;
    }
    __declspec(dllexport) int KosPhoneFile(const wchar_t* name, long long size, wchar_t* out, int length)
    {
        const auto line = KosStart::PhoneFileLine(name, size);
        return wcscpy_s(out, length, line.c_str()) == 0 ? static_cast<int>(line.size()) : -2;
    }
    __declspec(dllexport) int KosPhoneFits(int toTheLeft, int x, int width, int gap, int left, int right) { return KosStart::PhoneFits(toTheLeft != 0, x, width, gap, left, right) ? 1 : 0; }
    __declspec(dllexport) int KosPhonePipeId(const wchar_t* text) { return KosStart::PhonePipeId(text, wcslen(text)) ? 1 : 0; }
    __declspec(dllexport) int KosPhoneType(const wchar_t* keys, wchar_t* out, int length)
    {
        std::wstring text;
        for (; *keys; keys++) KosStart::ReplyType(text, *keys);
        return wcscpy_s(out, length, text.c_str()) == 0 ? static_cast<int>(text.size()) : -2;
    }
}

// ---------- tests of the quick panel's logic (PanelCore.h; declared here only: nothing but the tests calls them) ----------
extern "C"
{
    __declspec(dllexport) int KosPanelClockButton(const wchar_t* type, const wchar_t* name, int parts, int clocks) { return KosStart::TrayClockButton(type, name) && KosStart::ClockAlone(parts, clocks) ? 1 : 0; }
    __declspec(dllexport) int KosPanelTrayButton(const wchar_t* type, const wchar_t* name) { return KosStart::TrayGroupButton(type, name) ? 1 : 0; }
    /// Bits by Tile (has: 1 mic, 2 HDR, 4 VPN, 8 night light); writes the tiles in order.
    __declspec(dllexport) int KosPanelTiles(int has, int* out)
    {
        const auto tiles = KosStart::PanelTiles({ (has & 1) != 0, (has & 2) != 0, (has & 4) != 0, (has & 8) != 0 });
        for (size_t i = 0; i < tiles.size(); i++) out[i] = static_cast<int>(tiles[i]);
        return static_cast<int>(tiles.size());
    }
    __declspec(dllexport) int KosPanelLook(int available, int locked, int on) { return static_cast<int>(KosStart::LookOf(available != 0, locked != 0, on != 0)); }
    /// flags: 1 connected, 2 audio; writes "key|connected|audio|battery" lines.
    __declspec(dllexport) int KosPanelBluetooth(const wchar_t* const* keys, const wchar_t* const* names, const int* flags, const int* batteries, int count, wchar_t* out, int length)
    {
        std::vector<KosStart::BtDevice> found;
        for (int i = 0; i < count; i++) { KosStart::BtDevice d; d.Key = keys[i]; d.Name = names[i]; d.On = flags[i] & 1; d.Audio = (flags[i] & 2) != 0; d.Battery = batteries[i]; found.push_back(d); }
        std::wstring text;
        const auto list = KosStart::BtList(found);
        for (const auto& d : list) text += d.Key + L"|" + (d.On ? L"1" : L"0") + L"|" + (d.Audio ? L"1" : L"0") + L"|" + std::to_wstring(d.Battery) + L"\n";
        if (static_cast<int>(text.size()) >= length) return -2;
        wcscpy_s(out, length, text.c_str());
        return static_cast<int>(list.size());
    }
    __declspec(dllexport) int KosPanelDefaultOut(const wchar_t* const* ids, int count, const wchar_t* id)
    {
        std::vector<KosStart::SoundOut> outs;
        for (int i = 0; i < count; i++) outs.push_back({ ids[i] });
        return KosStart::DefaultOut(outs, id);
    }
    /// flags: 1 active, 2 Windows' own sounds, 4 mute; writes "file|volume|mute" lines.
    __declspec(dllexport) int KosPanelApps(const wchar_t* const* paths, const int* flags, const int* volumes, int count, wchar_t* out, int length)
    {
        std::vector<KosStart::SoundSession> sessions;
        for (int i = 0; i < count; i++) sessions.push_back({ paths[i], (flags[i] & 1) != 0, (flags[i] & 2) != 0, volumes[i], (flags[i] & 4) != 0 });
        std::wstring text;
        const auto apps = KosStart::SoundApps(sessions);
        for (const auto& a : apps) text += KosStart::FileName(a.Path) + L"|" + std::to_wstring(a.Volume) + L"|" + (a.Mute ? L"1" : L"0") + L"\n";
        if (static_cast<int>(text.size()) >= length) return -2;
        wcscpy_s(out, length, text.c_str());
        return static_cast<int>(apps.size());
    }
    __declspec(dllexport) int KosPanelBarValue(float x, float left, float width) { return KosStart::BarValue(x, left, width); }
    __declspec(dllexport) int KosPanelWheel(int value, int delta, int* rest) { return KosStart::WheelValue(value, delta, *rest); }
    __declspec(dllexport) int KosPanelBarHandle(int value) { return KosStart::BarHandle(value) ? 1 : 0; }
    __declspec(dllexport) int KosPanelListsVcp(const char* caps, unsigned code) { return KosStart::ListsVcp(caps, code) ? 1 : 0; }
    __declspec(dllexport) int KosPanelBrightnessShown(int internal, int listed, int answered, unsigned max) { return KosStart::BrightnessShown(internal != 0, listed != 0, answered != 0, max) ? 1 : 0; }
    __declspec(dllexport) int KosPanelSilent(int asked, int read, int before) { return KosStart::SilentMonitor(asked, read, before) ? 1 : 0; }
    /// The name Windows' per-app setting has for an endpoint id, and back.
    __declspec(dllexport) int KosPanelAppOut(const wchar_t* text, int back, wchar_t* out, int length)
    {
        const auto r = back ? KosStart::AppOutId(text) : KosStart::AppOutName(text);
        return wcscpy_s(out, length, r.c_str()) == 0 ? static_cast<int>(r.size()) : -2;
    }
    __declspec(dllexport) int KosPanelOutTitle(const wchar_t* name, const wchar_t* detail, int form, wchar_t* out, int length)
    {
        const auto r = KosStart::OutTitle({ L"", name, detail, form });
        return wcscpy_s(out, length, r.c_str()) == 0 ? static_cast<int>(r.size()) : -2;
    }
    __declspec(dllexport) int KosPanelPicture(const unsigned char* head)
    {
        uint8_t h[8];
        std::copy(head, head + 8, h);
        return static_cast<int>(KosStart::PictureKind(h));
    }
    __declspec(dllexport) int KosPanelScreenTitles(const wchar_t* const* names, int count, wchar_t* out, int length)
    {
        std::wstring text;
        const auto titles = KosStart::ScreenTitles({ names, names + count });
        for (const auto& t : titles) text += t + L"|";
        return wcscpy_s(out, length, text.c_str()) == 0 ? static_cast<int>(titles.size()) : -2;
    }
    __declspec(dllexport) unsigned KosPanelToMonitor(int percent, unsigned max) { return KosStart::ToMonitor(percent, max); }
    __declspec(dllexport) int KosPanelFromMonitor(unsigned value, unsigned max) { return KosStart::FromMonitor(value, max); }
    /// Events: a value 0-100 asked for, -1 the write that runs ends. Writes what is written to the monitor, in order, and 1000 where
    /// the last one is read back.
    __declspec(dllexport) int KosPanelWrites(const int* events, int count, int* out)
    {
        KosStart::LatestWrite w;
        int n = 0, value;
        for (int i = 0; i < count; i++)
        {
            if (events[i] >= 0) w.Want(events[i]);
            else if (w.Done()) out[n++] = 1000;
            if (w.Next(value)) out[n++] = value;
        }
        return n;
    }
    /// A glide from `from`, sent to `to` at 0 and (midAt >= 0) to `then` at midAt; its value at each time, and *busy at the last one.
    __declspec(dllexport) void KosPanelGlide(float from, float to, float ms, double midAt, float then, const double* times, int count, float* values, int* busy)
    {
        KosStart::Glide g{ from, from, 0, 0 };
        KosStart::GlideTo(g, to, 0, ms);
        bool mid = false;
        for (int i = 0; i < count; i++)
        {
            if (midAt >= 0 && !mid && times[i] >= midAt) { KosStart::GlideTo(g, then, midAt, ms); mid = true; }
            values[i] = KosStart::GlideAt(g, times[i]);
            *busy = KosStart::GlideBusy(g, times[i]) ? 1 : 0;
        }
    }
    /// A glide from 0 to 1 whose every drawing takes `cost` ms (held: of a bar the mouse holds still), drawn while the frames ask for it: the last value on screen, and in *drawings how many.
    __declspec(dllexport) float KosPanelSlowGlide(float ms, double cost, int held, int* drawings)
    {
        KosStart::Glide g{};
        KosStart::GlideTo(g, 1, 0, ms);
        KosStart::Midway midway;
        float shown = 0;
        *drawings = 0;
        for (double now = 0; *drawings < 1000; now += cost)
        {
            midway.Any = false;
            shown = midway.At(g, now);
            ++*drawings;
            if (KosStart::FrameNow(false, midway.Any, false, held != 0) != KosStart::Frame::Draw) break;
        }
        return shown;
    }
    __declspec(dllexport) int KosPanelFrameNow(int changed, int midway, int opening, int held) { return static_cast<int>(KosStart::FrameNow(changed != 0, midway != 0, opening != 0, held != 0)); }
    __declspec(dllexport) int KosPanelReadNight(const unsigned char* data, int size, unsigned long long* stamp) { return static_cast<int>(KosStart::ReadNight({ data, data + size }, *stamp)); }
    __declspec(dllexport) int KosPanelWriteNight(int on, unsigned long long now, unsigned long long there, unsigned long long fileTime, unsigned char* out)
    {
        const auto b = KosStart::WriteNight(on != 0, now, there, fileTime);
        std::copy(b.begin(), b.end(), out);
        return static_cast<int>(b.size());
    }
    __declspec(dllexport) void KosPanelSpot(unsigned edge, int left, int top, int right, int bottom, int width, int height, int gap, int* x, int* y)
    {
        const auto s = KosStart::PanelSpot(edge, left, top, right, bottom, width, height, gap);
        *x = s.X; *y = s.Y;
    }
}

// ---------- tests of the notifications (NoticeCore.h; declared here only) ----------
extern "C"
{
    /// Reads the lines one after another; "there|quiet|game" and each item's "id|title|text|when|w|a" lines. Returns whether the last was taken.
    __declspec(dllexport) int KosNotices(const wchar_t* const* lines, int count, wchar_t* out, int length)
    {
        KosStart::NoticesView v;
        bool ok = false;
        for (int i = 0; i < count; i++) ok = KosStart::ParseNotices(lines[i], v);
        std::wstring text = std::wstring(v.There ? L"1" : L"0") + (v.Quiet ? L"|1" : L"|0") + (v.ByGame ? L"|1" : L"|0");
        for (const auto& n : v.Items) text += L"\n" + std::to_wstring(n.Id) + L"|" + n.Title + L"|" + n.Text + L"|" + std::to_wstring(n.When) + (n.Warning ? L"|w" : L"|") + (n.Act ? L"|a" : L"|");
        return wcscpy_s(out, length, text.c_str()) == 0 ? (ok ? 1 : 0) : -2;
    }
    __declspec(dllexport) int KosNoticeAsk(const wchar_t* what, int id, int on, wchar_t* out, int length)
    {
        const auto line = KosStart::NoticeAskLine(what, id, on != 0);
        return wcscpy_s(out, length, line.c_str()) == 0 ? static_cast<int>(line.size()) : -2;
    }
    // The other apps': a toast's "title|text|uri" ("" when it isn't one), and Windows' file read twice by the same reader, with what was
    // dismissed (numbers, changed as Save says; its count returned) and each notice's "id|app|title|text|when|tag|group" lines.
    __declspec(dllexport) int KosToast(const wchar_t* xml, wchar_t* out, int length)
    {
        KosStart::AppNotice n;
        const bool ok = KosStart::ParseToast(xml, n);
        return wcscpy_s(out, length, ok ? (n.Title + L"|" + n.Text + L"|" + n.Uri).c_str() : L"") == 0 ? (ok ? 1 : 0) : -2;
    }
    __declspec(dllexport) int KosAppListed(const wchar_t* settings, const wchar_t* app)
    {
        std::vector<KosStart::AppNotice> one(1);
        one[0].App = app;
        KosStart::OnlyListed(one, settings);
        return static_cast<int>(one.size());
    }
    __declspec(dllexport) int KosAppIdOk(const wchar_t* app) { return KosStart::AppIdOk(app) ? 1 : 0; }
    __declspec(dllexport) void* KosAppNoticesOpen() { return new KosStart::AppNoticeFile; }
    __declspec(dllexport) void KosAppNoticesClose(void* reader) { delete static_cast<KosStart::AppNoticeFile*>(reader); }
    __declspec(dllexport) int KosAppNotices(void* reader, const wchar_t* path, long long now, long long* dismissed, int* count, wchar_t* out, int length)
    {
        KosStart::Dismissed d;
        d.Load({ dismissed, dismissed + *count });
        std::vector<KosStart::AppNotice> notices;
        const auto got = static_cast<KosStart::AppNoticeFile*>(reader)->Read(path, now, d, notices);
        const auto saved = d.Save();
        std::copy(saved.begin(), saved.end(), dismissed);
        *count = static_cast<int>(saved.size());
        std::wstring text;
        for (const auto& n : notices) text += (text.empty() ? L"" : L"\n") + std::to_wstring(n.Id) + L"|" + n.App + L"|" + n.Title + L"|" + n.Text + L"|" + std::to_wstring(n.When) + L"|" + n.Tag + L"|" + n.Group;
        return wcscpy_s(out, length, text.c_str()) == 0 ? static_cast<int>(got) : -2;
    }
    __declspec(dllexport) int KosNoticesView(int clock, int together) { return static_cast<int>(KosStart::ViewFor(clock != 0, together != 0)); }
    __declspec(dllexport) float KosNoticesRoom(float asked, float room, float calendar, float gap) { return KosStart::NoticesRoom(asked, room, calendar, gap); }
}

// ---------- tests of the calendar's days (CalendarCore.h; declared here only) ----------
extern "C"
{
    __declspec(dllexport) int KosCalendarDay(int y, int m, int d) { return KosStart::DayNumber({ y, m, d }); }
    __declspec(dllexport) void KosCalendarDate(int number, int* out) { const auto d = KosStart::DateOf(number); out[0] = d.Y; out[1] = d.M; out[2] = d.D; }
    __declspec(dllexport) int KosCalendarGrid(int y, int m, int first) { return KosStart::GridStart(y, m, first); }
    __declspec(dllexport) int KosCalendarDaysIn(int y, int m) { return KosStart::DaysIn(y, m); }
    /// The calendar opened on a day, with its months or its days shown (or, months -1, gone to the next month), and the focus on day (or
    /// month) `focus`: after the arrow dir (-1: only KeepFocus). out: the focus, the year and the month in view.
    __declspec(dllexport) void KosCalendarFocus(int y, int m, int d, int months, int focus, int dir, int* out)
    {
        KosStart::CalendarView v;
        v.Open({ y, m, d });
        v.Months = months == 1;
        if (months < 0) v.Go(1);
        out[0] = dir < 0 ? KosStart::KeepFocus(v, focus) : KosStart::WalkFocus(v, focus, dir);
        out[1] = v.Y; out[2] = v.M; out[3] = KosStart::FocusIn(v);
    }
    __declspec(dllexport) int KosPanelPress(int shown, int hidden, unsigned long long since, int want, int key) { return static_cast<int>(KosStart::PanelPress(shown, hidden, since, want, key != 0)); }
    __declspec(dllexport) int KosCalendarWheel(int delta, int* rest) { return KosStart::WheelNotches(delta, *rest); }
    /// Opened on today (year, month, day), then count steps of (what, value): 0 Go, 1 Pick, 2 Month, 3 Months, 4 Back, 5 NewDay (a day
    /// number). out: today, the chosen day, the year and month in view, whether the months show, how far the day is, AtToday.
    __declspec(dllexport) int KosCalendarView(const int* today, const int* steps, int count, int* out)
    {
        KosStart::CalendarView v;
        v.Open({ today[0], today[1], today[2] });
        for (int i = 0; i < count; i++)
        {
            const int value = steps[i * 2 + 1];
            switch (steps[i * 2])
            {
            case 0: v.Go(value); break;
            case 1: v.Pick(value); break;
            case 2: v.Month(value); break;
            case 3: v.Months = value != 0; break;
            case 4: v.Back(); break;
            default: v.NewDay(KosStart::DateOf(value)); break;
            }
        }
        const int all[] = { v.Today.Y, v.Today.M, v.Today.D, v.Day.Y, v.Day.M, v.Day.D, v.Y, v.M, v.Months ? 1 : 0, v.Away(), v.AtToday() ? 1 : 0 };
        std::copy(std::begin(all), std::end(all), out);
        return 11;
    }
}
