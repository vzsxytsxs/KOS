#include "BarCore.h"
#include <cstring>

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

    Settings ReadSettings(int64_t parts, int64_t allMonitors, int64_t where, int64_t backdrop)
    {
        Settings s;
        if (parts >= 0 && parts <= AllParts) s.Show = static_cast<uint32_t>(parts);
        if (allMonitors == 0 || allMonitors == 1) s.AllMonitors = allMonitors == 1;
        if (where == 0 || where == 1) s.Where = where == 1 ? Place::LeftEdge : Place::NearTray;
        if (backdrop == 0 || backdrop == 1) s.Backdrop = backdrop == 1;
        return s;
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

/// out: show, allMonitors, where, backdrop.
extern "C" __declspec(dllexport) void KosBarSettings(long long parts, long long allMonitors, long long where, long long backdrop, int* out)
{
    const auto s = KosBar::ReadSettings(parts, allMonitors, where, backdrop);
    out[0] = static_cast<int>(s.Show);
    out[1] = s.AllMonitors ? 1 : 0;
    out[2] = s.Where == KosBar::Place::LeftEdge ? 1 : 0;
    out[3] = s.Backdrop ? 1 : 0;
}

extern "C" __declspec(dllexport) int KosBarPackagedAppId(const wchar_t* id) { return KosBar::PackagedAppId(id ? id : L"") ? 1 : 0; }

extern "C" __declspec(dllexport) int KosBarTitleLine(const wchar_t* title, const wchar_t* artist, wchar_t* out, int outLength)
{
    return Copy(KosBar::TitleLine(title ? title : L"", artist ? artist : L""), out, outLength);
}
