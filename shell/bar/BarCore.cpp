#include "BarCore.h"
#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <cwctype>

namespace KosBar
{
    bool Parse(const uint8_t* data, size_t length, EngineData& out, std::wstring& why)
    {
        if (data == nullptr || length < sizeof(Block)) { why = L"too short"; return false; }
        Block b;
        std::memcpy(&b, data, sizeof b);
        if (b.Magic != Magic) { why = L"not a KOS Bar block"; return false; }
        if (b.Version != Version) { why = L"another version"; return false; }
        if (b.Size != sizeof(Block)) { why = L"wrong size"; return false; }
        if (b.Sequence & 1) { why = L"being written"; return false; }
        if (b.Count > MaxBatteries) { why = L"too many devices"; return false; }
        if (b.GpuLoad < -1 || b.GpuLoad > 100 || b.GpuTemp < -1 || b.GpuTemp > 150 || b.CpuTemp < -1 || b.CpuTemp > 150) { why = L"reading out of range"; return false; }
        EngineData data2{ b.GpuLoad, b.GpuTemp, b.CpuTemp, b.Written, b.Sequence, {} };
        for (uint32_t i = 0; i < b.Count; i++)
        {
            const auto& d = b.Batteries[i];
            if (d.Percent < 0 || d.Percent > 100 || d.WarnAt > 100 || (d.Flags & ~(FlagCharging | FlagAsleep | FlagLow)) != 0 || d.Kind > static_cast<uint8_t>(Glyph::Controller))
            { why = L"device out of range"; return false; }
            size_t n = 0;
            while (n < NameChars && d.Name[n] != 0)
            {
                if (d.Name[n] < 0x20 || (d.Name[n] >= 0x7F && d.Name[n] < 0xA0)) { why = L"control character in a name"; return false; }
                n++;
            }
            if (n == NameChars) { why = L"name not terminated"; return false; }
            Battery battery;
            battery.Id = d.Id;
            battery.Percent = d.Percent;
            battery.Charging = (d.Flags & FlagCharging) != 0;
            battery.Asleep = (d.Flags & FlagAsleep) != 0;
            battery.Low = (d.Flags & FlagLow) != 0;
            battery.Kind = static_cast<Glyph>(d.Kind);
            battery.WarnAt = d.WarnAt;
            battery.Name.assign(d.Name, n);
            data2.Batteries.push_back(std::move(battery));
        }
        out = std::move(data2);
        why.clear();
        return true;
    }

    int PlaceX(const Box& bar, const Box& tray, const Box& tasks, const std::vector<Box>& taken, int width, Place where, bool centred, int gap)
    {
        if (bar.Height() > bar.Width() || width <= 0) return NoRoom;
        auto over = [&](int x) -> const Box* {
            for (const auto& t : taken)
                if (x < t.Right && x + width > t.Left) return &t;
            return nullptr;
        };
        int x;
        if (where == Place::LeftEdge && centred)
        {
            x = bar.Left + gap;
            for (size_t i = 0; i <= taken.size(); i++)
                if (const auto* t = over(x)) x = t->Right + gap; else break;
            return over(x) == nullptr && x + width + gap <= tasks.Left ? x : NoRoom;
        }
        x = tray.Left - gap - width;
        for (size_t i = 0; i <= taken.size(); i++)
            if (const auto* t = over(x)) x = t->Left - gap - width; else break;
        return over(x) == nullptr && x >= tasks.Right + gap && x >= bar.Left ? x : NoRoom;
    }

    Settings ReadSettings(int64_t parts, int64_t allMonitors, int64_t where, int64_t backdrop, int64_t cpuDrawing)
    {
        Settings s;
        if (parts >= 0 && parts <= AllParts) s.Show = static_cast<uint32_t>(parts);
        if (allMonitors == 0 || allMonitors == 1) s.AllMonitors = allMonitors == 1;
        if (where == 0 || where == 1) s.Where = where == 1 ? Place::LeftEdge : Place::NearTray;
        if (backdrop == 0 || backdrop == 1) s.Backdrop = backdrop == 1;
        s.CpuDrawing = cpuDrawing == 1;
        return s;
    }

    Layout ReadLayout(int64_t value, bool allLeft)
    {
        auto unpack = [](uint32_t packed, bool left) {
            Layout layout;
            for (int i = 0; i < PartCount; i++)
            {
                const auto digit = (packed >> (4 * i)) & 0xF;
                layout.push_back({ 1u << ((digit & 7) - 1), left || (digit & 8) ? Side::Left : Side::Right });
            }
            return layout;
        };
        if (value < 0 || value > 0xFFFFFF) return unpack(DefaultLayout, allLeft);
        uint32_t seen = 0;
        for (int i = 0; i < PartCount; i++)
        {
            const auto number = (static_cast<uint32_t>(value) >> (4 * i)) & 7;
            if (number < 1 || number > PartCount || (seen & (1u << number))) return unpack(DefaultLayout, allLeft);
            seen |= 1u << number;
        }
        return unpack(static_cast<uint32_t>(value), false);
    }

    uint32_t PackLayout(const Layout& layout)
    {
        uint32_t packed = 0;
        for (size_t i = 0; i < layout.size() && i < PartCount; i++)
        {
            uint32_t number = 1;
            while ((1u << (number - 1)) != layout[i].Part && number < PartCount) number++;
            packed |= (number | (layout[i].Where == Side::Left ? 8u : 0u)) << (4 * i);
        }
        return packed;
    }

    Layout MovePart(Layout layout, uint32_t part, Side side, uint32_t before)
    {
        const auto same = [](uint32_t p) { return [p](const Slot& s) { return s.Part == p; }; };
        const auto from = std::find_if(layout.begin(), layout.end(), same(part));
        if (from == layout.end() || before == part) return layout;
        layout.erase(from);
        auto at = before != 0 ? std::find_if(layout.begin(), layout.end(), same(before)) : layout.end();
        if (at == layout.end())
        {
            // after the side's last part (a side without parts: at the end)
            for (auto i = layout.begin(); i != layout.end(); ++i)
                if (i->Where == side) at = i + 1;
        }
        layout.insert(at, { part, side });
        return layout;
    }

    Drop DropAt(int x, int split, const std::vector<PartBox>& shown, uint32_t dragged)
    {
        Drop drop{ x < split ? Side::Left : Side::Right, 0 };
        for (const auto& b : shown)
            if (b.Part != dragged && b.Where == drop.Where && x < (b.Left + b.Right) / 2) { drop.Before = b.Part; break; }
        return drop;
    }

    int PlaceLeft(const Box& bar, const Box& tray, const Box& tasks, const std::vector<Box>& taken, int width, bool centred, int gap, int rightX)
    {
        if (centred) return PlaceX(bar, tray, tasks, taken, width, Place::LeftEdge, true, gap);
        if (bar.Height() > bar.Width() || width <= 0) return NoRoom;
        auto over = [&](int x) -> const Box* {
            for (const auto& t : taken)
                if (x < t.Right && x + width > t.Left) return &t;
            return nullptr;
        };
        int x = tasks.Right + gap;
        for (size_t i = 0; i <= taken.size(); i++)
            if (const auto* t = over(x)) x = t->Right + gap; else break;
        const int end = rightX != NoRoom ? std::min(rightX, tray.Left) : tray.Left;
        return over(x) == nullptr && x + width + gap <= end ? x : NoRoom;
    }

    bool ReadSpot(int64_t value, Spot& out)
    {
        if (value < 0 || value > (0x10000 | MaxOffset)) return false;
        out = { (value & 0x10000) ? Side::Left : Side::Right, static_cast<int>(value & MaxOffset) };
        return true;
    }

    uint32_t PackSpot(const Spot& spot) { return static_cast<uint32_t>(std::clamp(spot.Offset, 0, MaxOffset)) | (spot.From == Side::Left ? 0x10000u : 0u); }

    namespace
    {
        int Pixels(int eighths, int dpi) { return static_cast<int>(std::lround(eighths * (dpi / 96.0) / 8)); }
        int Eighths(int pixels, int dpi) { return std::clamp(static_cast<int>(std::lround(pixels * 8 * 96.0 / dpi)), 0, MaxOffset); }
    }

    int SpotX(const Spot& spot, int lo, int hi, int width, int dpi)
    {
        return spot.From == Side::Left ? lo + Pixels(spot.Offset, dpi) : hi - Pixels(spot.Offset, dpi) - width;
    }

    Spot SpotAt(int x, int lo, int hi, int width, int dpi)
    {
        const int left = x - lo, right = hi - (x + width);
        return left < right ? Spot{ Side::Left, Eighths(left, dpi) } : Spot{ Side::Right, Eighths(right, dpi) };
    }

    std::vector<int> Arrange(int lo, int hi, const std::vector<Box>& blocked, const std::vector<Want>& parts, int gap, int between)
    {
        struct Span { int Left, Right; };
        std::vector<Span> taken; // where no part may be
        for (const auto& b : blocked) taken.push_back({ b.Left - gap, b.Right + gap });
        std::vector<int> placed;
        for (const auto& p : parts)
        {
            int best = NoRoom;
            if (p.Width > 0 && hi - lo >= p.Width)
            {
                const auto fits = [&](int x) {
                    if (x < lo || x + p.Width > hi) return false;
                    for (const auto& t : taken)
                        if (x < t.Right && x + p.Width > t.Left) return false;
                    return true;
                };
                const int wanted = std::clamp(p.X, lo, hi - p.Width);
                std::vector<int> tries{ wanted };
                for (const auto& t : taken) { tries.push_back(t.Left - p.Width); tries.push_back(t.Right); }
                for (const int x : tries)
                {
                    if (!fits(x)) continue;
                    const int far = std::abs(x - wanted), bestFar = best == NoRoom ? 0 : std::abs(best - wanted);
                    if (best == NoRoom || far < bestFar || (far == bestFar && (p.From == Side::Left ? x < best : x > best))) best = x;
                }
            }
            placed.push_back(best);
            if (best != NoRoom) taken.push_back({ best - between, best + p.Width + between });
        }
        return placed;
    }

    bool ShownButton(long state, long role, long left, long top, long width, long height, Box& out)
    {
        constexpr long Invisible = 0x8000, Whitespace = 59, Far = 1 << 20; // STATE_SYSTEM_INVISIBLE, ROLE_SYSTEM_WHITESPACE
        if ((state & Invisible) || role == Whitespace || width <= 0) return false;
        left = std::clamp(left, -Far, Far);
        top = std::clamp(top, -Far, Far);
        out = { left, top, left + std::min(width, Far), top + std::clamp(height, 0L, Far) };
        return true;
    }

    std::vector<int> ArrangeClassic(int lo, int hi, const std::vector<Box>& blocked, std::vector<Want> parts, int gap, int between, Box& buttons)
    {
        int used = 0;
        for (auto& p : parts)
            if (used + p.Width > (hi - lo) / 2) p.Width = 0; // Arrange shows no part without a width
            else used += p.Width + between;
        const auto placed = Arrange(lo, hi, blocked, parts, gap, between);
        std::vector<std::pair<int, int>> taken; // where the buttons can't be
        for (const auto& b : blocked) taken.push_back({ b.Left - gap, b.Right + gap });
        for (size_t i = 0; i < parts.size(); i++)
            if (placed[i] != NoRoom) taken.push_back({ placed[i] - gap, placed[i] + parts[i].Width + gap });
        taken.push_back({ hi + gap, hi + gap }); // the run's end closes the last stretch
        std::sort(taken.begin(), taken.end());
        // shortcut: two stretches within a few pixels of each other trade the buttons when a part's text changes width; keep the
        // one the buttons are in (hysteresis) if that shows on a real taskbar.
        buttons = { lo - gap, 0, lo - gap, 0 };
        int from = lo - gap;
        for (const auto& [left, right] : taken)
        {
            const int end = std::min(left, hi + gap);
            if (end - from > buttons.Width()) { buttons.Left = from; buttons.Right = end; }
            from = std::max(from, right);
        }
        return placed;
    }

    std::vector<int> PlaceOrder(const std::vector<Spot>& spots, int held)
    {
        std::vector<int> order;
        for (int i = 0; i < static_cast<int>(spots.size()); i++) order.push_back(i);
        std::stable_sort(order.begin(), order.end(), [&](int a, int b) {
            if ((a == held) != (b == held)) return a == held;
            if (spots[a].Offset != spots[b].Offset) return spots[a].Offset < spots[b].Offset;
            if (spots[a].From != spots[b].From) return spots[a].From == Side::Right;
            return spots[a].From == Side::Right ? a > b : a < b;
        });
        return order;
    }

    std::vector<int> PackEnd(int end, Side from, const std::vector<int>& widths, int between)
    {
        std::vector<int> lefts;
        for (const int width : widths)
        {
            lefts.push_back(from == Side::Left ? end : end - width);
            end += from == Side::Left ? width + between : -(width + between);
        }
        return lefts;
    }

    Box TasksRun(const Box& bar, const Box& start, const Box& buttons, bool centred)
    {
        const bool hasStart = start.Width() > 0, hasButtons = buttons.Width() > 0;
        if (!hasStart && !hasButtons)
        {
            const int at = centred ? (bar.Left + bar.Right) / 2 : bar.Left;
            return { at, bar.Top, at, bar.Bottom };
        }
        Box run{ hasStart ? start.Left : buttons.Left, bar.Top, hasStart ? start.Right : buttons.Right, bar.Bottom };
        if (hasStart && hasButtons) { run.Left = std::min(start.Left, buttons.Left); run.Right = std::max(start.Right, buttons.Right); }
        if (centred && hasStart && start.Left - bar.Left >= start.Width()) run.Right = std::max(run.Right, bar.Left + bar.Right - start.Left);
        return run;
    }

    Spot ClassicTurn(int x, int width, int lo, int hi, Side from, bool held)
    {
        const int middle = x + width / 2;
        if (held) from = middle - lo < hi - middle ? Side::Left : Side::Right;
        return { from, from == Side::Left ? middle - lo : hi - middle };
    }

    Step DragStep(int wanted, int last, int width, int lo, int hi, const std::vector<Obstacle>& others, int speed, int fast)
    {
        wanted = std::clamp(wanted, lo, std::max(lo, hi - width));
        if (wanted == last) return { last };
        if (wanted < last)
        {
            // Leftwards is the same step in a mirror.
            std::vector<Obstacle> mirror;
            for (const auto& o : others) mirror.push_back({ -o.Right, -o.Left, o.Keep, o.Part });
            auto step = DragStep(-(wanted + width), -(last + width), width, -hi, -lo, mirror, speed, fast);
            step.X = -(step.X + width);
            if (step.Moved >= 0) step.MovedX = -(step.MovedX + others[step.Moved].Right - others[step.Moved].Left);
            return step;
        }
        const auto free = [&](int x, int w, int skip) {
            for (int j = 0; j < static_cast<int>(others.size()); j++)
                if (j != skip && x < others[j].Right + others[j].Keep && x + w > others[j].Left - others[j].Keep) return false;
            return true;
        };
        const bool quick = std::abs(speed) >= fast;
        int pos = last;
        for (size_t round = 0; round <= others.size(); round++)
        {
            // The nearest thing ahead (its middle right of the held part's).
            int n = -1;
            for (int j = 0; j < static_cast<int>(others.size()); j++)
                if (others[j].Left + others[j].Right > 2 * pos + width && (n < 0 || others[j].Left < others[n].Left)) n = j;
            if (n < 0 || wanted + width <= others[n].Left - others[n].Keep) return { std::max(wanted, pos) };
            const auto& p = others[n];
            const int dock = p.Left - p.Keep - width, after = p.Right + p.Keep;
            if (!quick && wanted < after) return { dock };
            if (after + width <= hi && free(after, width, -1)) { pos = after; continue; } // past it, and on towards the mouse
            // No room past it: a part trades places (it takes the held part's place against it, the held part ends where it ended).
            const int x = p.Right - width, movedX = p.Left - p.Keep - width;
            if (p.Part && movedX >= lo && free(movedX, p.Right - p.Left, n) && free(x, width, n)) return { x, n, movedX };
            return { dock };
        }
        return { pos };
    }

    std::vector<bool> DropKeeps(const std::vector<int>& before, const std::vector<int>& now, int held, bool classic)
    {
        std::vector<bool> keeps(now.size(), false);
        if (held < 0 || held >= static_cast<int>(now.size()) || now[held] == NoRoom) return keeps;
        for (int i = 0; i < static_cast<int>(now.size()); i++)
            keeps[i] = now[i] != NoRoom && (i == held || classic || (before[i] != NoRoom && before[i] != now[i]));
        return keeps;
    }

    void ClassicRoom(int width, int& left, int& right)
    {
        if (left + right > width / 2) left = 0;
        if (right > width / 2) right = 0;
    }

    std::vector<Run> Runs(const std::vector<Target>& pieces)
    {
        std::vector<Run> runs;
        for (int i = 0; i < static_cast<int>(pieces.size()); i++)
            if (!runs.empty() && pieces[i].What != 0 && pieces[i].What == pieces[runs.back().First].What && pieces[i].Id == pieces[runs.back().First].Id) runs.back().Last = i;
            else runs.push_back({ i, i });
        return runs;
    }

    int PlayerWindow(const std::wstring& app, const std::wstring& windowId, const std::wstring& processId, const std::wstring& image)
    {
        const auto same = [](const std::wstring& a, const std::wstring& b) {
            return a.size() == b.size() && std::equal(a.begin(), a.end(), b.begin(), [](wchar_t x, wchar_t y) { return towlower(x) == towlower(y); });
        };
        if (app.empty()) return 0;
        if (same(app, processId) || same(app, image) || same(app + L".exe", image)) return 2;
        return same(app, windowId) ? 1 : 0;
    }

    bool PackagedAppId(const std::wstring& id)
    {
        if (id.empty() || id.size() > 256 || id.find(L"..") != std::wstring::npos) return false;
        const auto bang = id.find(L'!');
        if (bang == 0 || bang == std::wstring::npos || bang == id.size() - 1 || id.find(L'!', bang + 1) != std::wstring::npos) return false;
        for (const auto c : id)
            if (!((c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z') || (c >= L'0' && c <= L'9') || c == L'.' || c == L'-' || c == L'_' || c == L'!')) return false;
        return true;
    }

    std::wstring TitleLine(const std::wstring& title, const std::wstring& artist)
    {
        if (title.empty()) return artist;
        if (artist.empty()) return title;
        return title + L" \u2014 " + artist;
    }
}

// ---- C exports for the xUnit tests (KosBarCore.dll) ----
namespace
{
    int Copy(const std::wstring& text, wchar_t* out, int outLength)
    {
        if (out == nullptr || outLength <= 0) return -1;
        const auto n = static_cast<int>(text.size() < static_cast<size_t>(outLength - 1) ? text.size() : static_cast<size_t>(outLength - 1));
        std::wmemcpy(out, text.c_str(), n);
        out[n] = 0;
        return n;
    }
}

/// 1 and the block as text ("gpu=;gpuTemp=;cpuTemp=;written=;n=" then "|id,percent,flags,kind,warn,name" per device), or 0 and why.
extern "C" __declspec(dllexport) int KosBarParse(const uint8_t* data, int length, wchar_t* out, int outLength)
{
    KosBar::EngineData d;
    std::wstring why;
    if (length < 0 || !KosBar::Parse(data, static_cast<size_t>(length), d, why)) { Copy(why, out, outLength); return 0; }
    auto text = L"gpu=" + std::to_wstring(d.GpuLoad) + L";gpuTemp=" + std::to_wstring(d.GpuTemp) + L";cpuTemp=" + std::to_wstring(d.CpuTemp)
        + L";written=" + std::to_wstring(d.Written) + L";n=" + std::to_wstring(d.Batteries.size());
    for (const auto& b : d.Batteries)
        text += L"|" + std::to_wstring(b.Id) + L"," + std::to_wstring(b.Percent) + L"," + std::to_wstring((b.Charging ? 1 : 0) | (b.Asleep ? 2 : 0) | (b.Low ? 4 : 0))
            + L"," + std::to_wstring(static_cast<int>(b.Kind)) + L"," + std::to_wstring(b.WarnAt) + L"," + b.Name;
    Copy(text, out, outLength);
    return 1;
}

/// Boxes as left, top, right, bottom; taken as takenCount boxes in a row.
extern "C" __declspec(dllexport) int KosBarPlaceX(const int* bar, const int* tray, const int* tasks, const int* taken, int takenCount, int width, int where, int centred, int gap)
{
    auto box = [](const int* v) { return KosBar::Box{ v[0], v[1], v[2], v[3] }; };
    std::vector<KosBar::Box> others;
    for (int i = 0; i < takenCount; i++) others.push_back(box(taken + i * 4));
    return KosBar::PlaceX(box(bar), box(tray), box(tasks), others, width, where == 1 ? KosBar::Place::LeftEdge : KosBar::Place::NearTray, centred != 0, gap);
}

/// out: show, allMonitors, where, backdrop, cpuDrawing.
extern "C" __declspec(dllexport) void KosBarSettings(long long parts, long long allMonitors, long long where, long long backdrop, long long cpuDrawing, int* out)
{
    const auto s = KosBar::ReadSettings(parts, allMonitors, where, backdrop, cpuDrawing);
    out[0] = static_cast<int>(s.Show);
    out[1] = s.AllMonitors ? 1 : 0;
    out[2] = s.Where == KosBar::Place::LeftEdge ? 1 : 0;
    out[3] = s.Backdrop ? 1 : 0;
    out[4] = s.CpuDrawing ? 1 : 0;
}

/// The layout a registry value means, packed again (see DefaultLayout).
extern "C" __declspec(dllexport) unsigned KosBarLayout(long long value, int allLeft) { return KosBar::PackLayout(KosBar::ReadLayout(value, allLeft != 0)); }

extern "C" __declspec(dllexport) unsigned KosBarMovePart(unsigned packed, unsigned part, int left, unsigned before)
{
    return KosBar::PackLayout(KosBar::MovePart(KosBar::ReadLayout(packed, false), part, left ? KosBar::Side::Left : KosBar::Side::Right, before));
}

/// shown: count rows of part, left side (0/1), left, right. Returns the part to drop before (0 = after the last), plus 0x100 for the left side.
extern "C" __declspec(dllexport) int KosBarDropAt(int x, int split, const int* shown, int count, unsigned dragged)
{
    std::vector<KosBar::PartBox> boxes;
    for (int i = 0; i < count; i++) boxes.push_back({ static_cast<uint32_t>(shown[i * 4]), shown[i * 4 + 1] ? KosBar::Side::Left : KosBar::Side::Right, shown[i * 4 + 2], shown[i * 4 + 3] });
    const auto drop = KosBar::DropAt(x, split, boxes, dragged);
    return static_cast<int>(drop.Before) | (drop.Where == KosBar::Side::Left ? 0x100 : 0);
}

extern "C" __declspec(dllexport) int KosBarPlaceLeft(const int* bar, const int* tray, const int* tasks, const int* taken, int takenCount, int width, int centred, int gap, int rightX)
{
    auto box = [](const int* v) { return KosBar::Box{ v[0], v[1], v[2], v[3] }; };
    std::vector<KosBar::Box> others;
    for (int i = 0; i < takenCount; i++) others.push_back(box(taken + i * 4));
    return KosBar::PlaceLeft(box(bar), box(tray), box(tasks), others, width, centred != 0, gap, rightX);
}

/// Returns left << 16 | right after ClassicRoom.
extern "C" __declspec(dllexport) int KosBarClassicRoom(int width, int left, int right)
{
    KosBar::ClassicRoom(width, left, right);
    return left << 16 | right;
}

/// The spot a registry value means, packed again, or 0xFFFFFFFF for none.
extern "C" __declspec(dllexport) unsigned KosBarReadSpot(long long value)
{
    KosBar::Spot spot;
    return KosBar::ReadSpot(value, spot) ? KosBar::PackSpot(spot) : 0xFFFFFFFFu;
}

extern "C" __declspec(dllexport) int KosBarSpotX(long long spot, int lo, int hi, int width, int dpi)
{
    KosBar::Spot s;
    return KosBar::ReadSpot(spot, s) ? KosBar::SpotX(s, lo, hi, width, dpi) : KosBar::NoRoom;
}

extern "C" __declspec(dllexport) unsigned KosBarSpotAt(int x, int lo, int hi, int width, int dpi) { return KosBar::PackSpot(KosBar::SpotAt(x, lo, hi, width, dpi)); }

/// blocked: blockedCount boxes of left, top, right, bottom. parts: count rows of x, width, left side (0/1). out: the left edge of each (NoRoom = INT32_MIN).
extern "C" __declspec(dllexport) void KosBarArrange(int lo, int hi, const int* blocked, int blockedCount, const int* parts, int count, int gap, int between, int* out)
{
    std::vector<KosBar::Box> boxes;
    for (int i = 0; i < blockedCount; i++) boxes.push_back({ blocked[i * 4], blocked[i * 4 + 1], blocked[i * 4 + 2], blocked[i * 4 + 3] });
    std::vector<KosBar::Want> wants;
    for (int i = 0; i < count; i++) wants.push_back({ parts[i * 3], parts[i * 3 + 1], parts[i * 3 + 2] ? KosBar::Side::Left : KosBar::Side::Right });
    const auto placed = KosBar::Arrange(lo, hi, boxes, wants, gap, between);
    for (int i = 0; i < count; i++) out[i] = placed[i];
}

/// out: the button's box (left, top, right, bottom) when it is one that is shown.
extern "C" __declspec(dllexport) int KosBarShownButton(long state, long role, long left, long top, long width, long height, int* out)
{
    KosBar::Box box;
    if (!KosBar::ShownButton(state, role, left, top, width, height, box)) return 0;
    out[0] = box.Left; out[1] = box.Top; out[2] = box.Right; out[3] = box.Bottom;
    return 1;
}

/// As KosBarArrange; buttons: the stretch the apps' buttons get (left, right). False for a count that is no count.
extern "C" __declspec(dllexport) int KosBarArrangeClassic(int lo, int hi, const int* blocked, int blockedCount, const int* parts, int count, int gap, int between, int* out, int* buttons)
{
    if (blockedCount < 0 || blockedCount > 64 || count < 0 || count > 64) return 0;
    std::vector<KosBar::Box> boxes;
    for (int i = 0; i < blockedCount; i++) boxes.push_back({ blocked[i * 4], blocked[i * 4 + 1], blocked[i * 4 + 2], blocked[i * 4 + 3] });
    std::vector<KosBar::Want> wants;
    for (int i = 0; i < count; i++) wants.push_back({ parts[i * 3], parts[i * 3 + 1], parts[i * 3 + 2] ? KosBar::Side::Left : KosBar::Side::Right });
    KosBar::Box stretch;
    const auto placed = KosBar::ArrangeClassic(lo, hi, boxes, wants, gap, between, stretch);
    for (int i = 0; i < count; i++) out[i] = placed[i];
    buttons[0] = stretch.Left;
    buttons[1] = stretch.Right;
    return 1;
}

/// spots: count packed spots in Layout's order. out: the indices in the order they are placed.
extern "C" __declspec(dllexport) void KosBarPlaceOrder(const unsigned* spots, int count, int held, int* out)
{
    std::vector<KosBar::Spot> all(count);
    for (int i = 0; i < count; i++) KosBar::ReadSpot(spots[i], all[i]);
    const auto order = KosBar::PlaceOrder(all, held);
    for (int i = 0; i < count; i++) out[i] = order[i];
}

extern "C" __declspec(dllexport) void KosBarPackEnd(int end, int left, const int* widths, int count, int between, int* out)
{
    const auto lefts = KosBar::PackEnd(end, left ? KosBar::Side::Left : KosBar::Side::Right, std::vector<int>(widths, widths + count), between);
    for (int i = 0; i < count; i++) out[i] = lefts[i];
}

extern "C" __declspec(dllexport) unsigned KosBarClassicTurn(int x, int width, int lo, int hi, int left, int held)
{
    return KosBar::PackSpot(KosBar::ClassicTurn(x, width, lo, hi, left ? KosBar::Side::Left : KosBar::Side::Right, held != 0));
}

/// others: count rows of left, right, keep, part (0/1). out: x, moved, movedX. False for a count that is no count.
extern "C" __declspec(dllexport) int KosBarDragStep(int wanted, int last, int width, int lo, int hi, const int* others, int count, int speed, int fast, int* out)
{
    if (count < 0 || count > 64) return 0;
    std::vector<KosBar::Obstacle> all;
    for (int i = 0; i < count; i++) all.push_back({ others[i * 4], others[i * 4 + 1], others[i * 4 + 2], others[i * 4 + 3] != 0 });
    const auto step = KosBar::DragStep(wanted, last, width, lo, hi, all, speed, fast);
    out[0] = step.X; out[1] = step.Moved; out[2] = step.MovedX;
    return 1;
}

/// Returns one bit per part (bit i = part i's place is kept).
extern "C" __declspec(dllexport) unsigned KosBarDropKeeps(const int* before, const int* now, int count, int held, int classic)
{
    if (count < 0 || count > 32) return 0;
    const auto keeps = KosBar::DropKeeps(std::vector<int>(before, before + count), std::vector<int>(now, now + count), held, classic != 0);
    unsigned bits = 0;
    for (int i = 0; i < count; i++) bits |= keeps[i] ? 1u << i : 0;
    return bits;
}

/// Boxes as left, top, right, bottom.
extern "C" __declspec(dllexport) void KosBarTasksRun(const int* bar, const int* start, const int* buttons, int centred, int* out)
{
    auto box = [](const int* v) { return KosBar::Box{ v[0], v[1], v[2], v[3] }; };
    const auto run = KosBar::TasksRun(box(bar), box(start), box(buttons), centred != 0);
    out[0] = run.Left; out[1] = run.Top; out[2] = run.Right; out[3] = run.Bottom;
}

/// targets: count pairs of what, id. out: a pair of first, last per run. Returns the number of runs.
extern "C" __declspec(dllexport) int KosBarRuns(const unsigned* targets, int count, int* out)
{
    std::vector<KosBar::Target> pieces;
    for (int i = 0; i < count; i++) pieces.push_back({ targets[i * 2], targets[i * 2 + 1] });
    const auto runs = KosBar::Runs(pieces);
    for (size_t i = 0; i < runs.size(); i++) { out[i * 2] = runs[i].First; out[i * 2 + 1] = runs[i].Last; }
    return static_cast<int>(runs.size());
}

extern "C" __declspec(dllexport) int KosBarPlayerWindow(const wchar_t* app, const wchar_t* windowId, const wchar_t* processId, const wchar_t* image)
{
    return KosBar::PlayerWindow(app ? app : L"", windowId ? windowId : L"", processId ? processId : L"", image ? image : L"");
}

extern "C" __declspec(dllexport) int KosBarPackagedAppId(const wchar_t* id) { return KosBar::PackagedAppId(id ? id : L"") ? 1 : 0; }

extern "C" __declspec(dllexport) int KosBarTitleLine(const wchar_t* title, const wchar_t* artist, wchar_t* out, int outLength)
{
    return Copy(KosBar::TitleLine(title ? title : L"", artist ? artist : L""), out, outLength);
}
