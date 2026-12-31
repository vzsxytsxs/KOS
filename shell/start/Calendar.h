#pragma once
// The clock's calendar, a page of the quick panel's window (Panel.h: its place, its opening, its keyboard focus), opened by the taskbar's
// clock instead of by the network button. Its days are CalendarCore.h's; every name, the order of the week and the time's format are
// Windows' own (the user's regional format), and its few words of KOS's follow that language too, so one line never mixes two.
#include "CalendarCore.h"

namespace
{
    CalendarView g_calendar;
    SYSTEMTIME g_calendarNow{};
    int g_calendarRest;
    com_ptr<IDWriteTextFormat> g_calendarTime; // the time's own size (28)
    struct WorldClock { std::wstring Name; DYNAMIC_TIME_ZONE_INFORMATION Zone{}; };
    bool g_clocksOn = true; // a low screen with the notifications above it: the clocks give them their place
    std::vector<WorldClock> g_clocks; // Windows' additional clocks (Settings: up to two)

    std::wstring LocaleText(LCTYPE what)
    {
        wchar_t t[128] = L"";
        GetLocaleInfoEx(LOCALE_NAME_USER_DEFAULT, what, t, static_cast<int>(std::size(t)));
        return t;
    }
    std::wstring Capital(std::wstring t) { if (!t.empty()) CharUpperBuffW(t.data(), 1); return t; }
    const wchar_t* CalendarText(const Text::Pair& p) { return _wcsnicmp(LocaleText(LOCALE_SISO639LANGNAME).c_str(), L"pt", 2) == 0 ? p.Pt : p.En; }
    std::wstring DateText(const Date& d, DWORD flags, const wchar_t* format)
    {
        const SYSTEMTIME s{ static_cast<WORD>(d.Y), static_cast<WORD>(d.M), 0, static_cast<WORD>(d.D) };
        wchar_t t[128] = L"";
        // shortcut: a region whose own calendar isn't the Gregorian one (Thailand, Saudi Arabia) names the month in it over a Gregorian grid;
        // Windows' lunar and other calendars, if someone asks for them.
        return GetDateFormatEx(LOCALE_NAME_USER_DEFAULT, flags, &s, format, t, static_cast<int>(std::size(t)), nullptr) ? Capital(t) : std::wstring();
    }
    /// "Sunday, December 27": the weekday and Windows' own order of day and month.
    std::wstring DayText(const Date& d) { return DateText(d, 0, (L"dddd, " + LocaleText(LOCALE_SMONTHDAY)).c_str()); }
    std::wstring TimeText(const SYSTEMTIME& s)
    {
        wchar_t t[64] = L"";
        return GetTimeFormatEx(LOCALE_NAME_USER_DEFAULT, TIME_NOSECONDS, &s, nullptr, t, static_cast<int>(std::size(t))) ? t : L"";
    }

    /// Windows' additional clocks, read only (the zones are listed only when one is on).
    void ReadClocks()
    {
        g_clocks.clear();
        for (const wchar_t* n : { L"1", L"2" })
        {
            const auto key = std::wstring(L"Control Panel\\TimeDate\\AdditionalClocks\\") + n;
            if (RegDword(HKEY_CURRENT_USER, key.c_str(), L"Enable", 0) != 1) continue;
            wchar_t name[128] = L"", zone[128] = L"";
            DWORD nameSize = sizeof name, zoneSize = sizeof zone;
            if (RegGetValueW(HKEY_CURRENT_USER, key.c_str(), L"DisplayName", RRF_RT_REG_SZ, nullptr, name, &nameSize) != ERROR_SUCCESS) name[0] = 0;
            if (RegGetValueW(HKEY_CURRENT_USER, key.c_str(), L"TzRegKeyName", RRF_RT_REG_SZ, nullptr, zone, &zoneSize) != ERROR_SUCCESS) continue;
            WorldClock c;
            for (DWORD i = 0; EnumDynamicTimeZoneInformation(i, &c.Zone) == ERROR_SUCCESS; i++)
                if (SameText(c.Zone.TimeZoneKeyName, zone)) { c.Name = *name ? name : c.Zone.TimeZoneKeyName; g_clocks.push_back(c); break; }
        }
    }

    Date Today() { return { g_calendarNow.wYear, g_calendarNow.wMonth, g_calendarNow.wDay }; }
    void CalendarOpen()
    {
        GetLocalTime(&g_calendarNow);
        g_calendar.Open(Today());
        g_calendarRest = 0;
        ReadClocks();
    }
    /// After the month in view changed: other boxes under the mouse, and the keyboard's day still in sight.
    void CalendarMoved()
    {
        g_glides.clear();
        if (g_panelFocus.What == PAct::CalDay) g_panelFocus.Arg = KeepFocus(g_calendar, g_panelFocus.Arg);
    }
    /// Once a second while it is open: true when the minute (or the day) is another one.
    bool CalendarTick()
    {
        const auto before = g_calendarNow;
        GetLocalTime(&g_calendarNow);
        const bool day = g_calendar.NewDay(Today());
        if (day) CalendarMoved();
        return day || before.wMinute != g_calendarNow.wMinute || before.wHour != g_calendarNow.wHour;
    }

    /// A button without a background of its own (34 high): its text, lit under the mouse. Returns its width.
    float CalendarButton(float x, float y, const std::wstring& text, bool bold, PAct what, bool toRight)
    {
        const float w = (g_dry ? 60 : Width(text, Size::Normal, bold)) + 21;
        const D2D1_RECT_F r{ toRight ? x - w : x, y, toRight ? x : x + w, y + 34 };
        Fill(r, S2, 8, Hot(what, 0));
        Write(text, r, Size::Normal, bold, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
        if (Focused(what, 0)) Outline(r, 8, Light, 2, -1);
        PHitAdd(r, what);
        return w;
    }

    /// A day's or a month's box: today's is light, the chosen one has a ring.
    void CalendarBox(const D2D1_RECT_F& r, PAct what, int arg, const std::wstring& text, bool now, bool chosen, UINT32 back, UINT32 front)
    {
        if (now) Fill(r, Light, 8);
        else { if (back != Dark) Fill(r, back, 8); Fill(r, S2, 8, Hot(what, arg)); }
        Write(text, r, Size::Normal, now, now ? Dark : front, DWRITE_TEXT_ALIGNMENT_CENTER);
        if (chosen) Outline(r, 8, S3, 2, -1);
        if (Focused(what, arg)) Outline(r, 8, now ? S3 : Light, 2, now ? 2.0f : -1.0f);
        PHitAdd(r, what, arg);
    }

    /// The calendar; returns its height.
    float DrawCalendar()
    {
        const float x = 16, w = PanelW - 32;
        float y = 14;
        if (!g_dry)
        {
            if (!g_calendarTime) g_calendarTime = Format(L"Segoe UI Variable Display", 28, DWRITE_FONT_WEIGHT_BOLD);
            const auto time = TimeText(g_calendarNow);
            com_ptr<IDWriteTextLayout> layout;
            DWRITE_TEXT_METRICS m{};
            if (g_calendarTime && SUCCEEDED(g_dw->CreateTextLayout(time.c_str(), static_cast<UINT32>(time.size()), g_calendarTime.get(), w, 34, layout.put())))
            {
                layout->GetMetrics(&m);
                g_brush->SetColor(Color(Light));
                g_rt->DrawTextLayout({ x, y }, layout.get(), g_brush.get());
            }
            Write(DayText(g_calendar.Today), { x + m.width + 12, y + 8, x + w, y + 32 }, Size::Normal, false, S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
        }
        y += 44;
        const auto& c = g_calendar;
        wchar_t year[8];
        swprintf_s(year, L"%d", c.Y);
        CalendarButton(x - 8, y, c.Months ? std::wstring(year) : DateText({ c.Y, c.M, 1 }, DATE_YEARMONTH, nullptr), true, PAct::CalTitle, false);
        const float arrows = x + w + 8 - 68;
        if (!c.AtToday()) CalendarButton(arrows - 4, y, CalendarText(Text::CalendarToday), false, PAct::CalToday, true);
        for (int i = 0; i < 2; i++)
        {
            const auto what = i ? PAct::CalNext : PAct::CalPrevious;
            const D2D1_RECT_F r{ arrows + 34 * i, y, arrows + 34 * (i + 1), y + 34 };
            Fill(r, S2, 8, Hot(what, 0));
            GlyphAt(i ? 0xE70D : 0xE70E, r, Light, 16);
            if (Focused(what, 0)) Outline(r, 8, Light, 2, -1);
            PHitAdd(r, what);
        }
        y += 38;
        if (c.Months)
        {
            const float cw = (w - 12) / 3, ch = (232 - 18) / 4.0f;
            for (int m = 0; m < 12; m++)
            {
                const float left = x + (m % 3) * (cw + 6), top = y + static_cast<float>(m / 3) * (ch + 6);
                CalendarBox({ left, top, left + cw, top + ch }, PAct::CalMonth, m + 1, Capital(LocaleText(LOCALE_SABBREVMONTHNAME1 + m)), c.Y == c.Today.Y && m + 1 == c.Today.M, false, S1, Light);
            }
        }
        else
        {
            const int first = _wtoi(LocaleText(LOCALE_IFIRSTDAYOFWEEK).c_str()) % 7, start = GridStart(c.Y, c.M, first), today = DayNumber(c.Today), chosen = DayNumber(c.Day);
            const float cw = w / 7;
            for (int i = 0; i < 7; i++)
                Write(LocaleText(LOCALE_SABBREVDAYNAME1 + (first + i) % 7), { x + i * cw, y, x + (i + 1) * cw, y + 28 }, Size::Small, false, S3, DWRITE_TEXT_ALIGNMENT_CENTER);
            for (int i = 0; i < 42; i++)
            {
                const float left = x + (i % 7) * cw, top = y + 28 + static_cast<float>(i / 7) * 34;
                const Date d = DateOf(start + i);
                CalendarBox({ left, top, left + cw, top + 34 }, PAct::CalDay, start + i, std::to_wstring(d.D), start + i == today, start + i == chosen, Dark, d.M == c.M ? Light : 0x77777E);
            }
        }
        y += 232 + 8;
        if (const int away = c.Away())
        {
            const int n = std::abs(away);
            const auto& format = away > 0 ? (n == 1 ? Text::CalendarInOne : Text::CalendarInFormat) : (n == 1 ? Text::CalendarAgoOne : Text::CalendarAgoFormat);
            wchar_t distance[64];
            swprintf_s(distance, CalendarText(format), n);
            Write(DayText(c.Day) + L", " + distance, { x, y, x + w, y + 20 }, Size::Small, false, S3);
        }
        y += 20;
        if (g_clocksOn && !g_clocks.empty())
        {
            y += 10;
            const float cw = (w - 6) / 2;
            SYSTEMTIME utc;
            GetSystemTime(&utc);
            for (size_t i = 0; i < g_clocks.size(); i++)
            {
                const D2D1_RECT_F r{ x + i * (cw + 6), y, x + i * (cw + 6) + cw, y + 52 };
                SYSTEMTIME there{};
                Fill(r, S1, 8);
                Write(g_clocks[i].Name, { r.left + 12, y + 8, r.right - 12, y + 24 }, Size::Small, false, S3);
                if (SystemTimeToTzSpecificLocalTimeEx(&g_clocks[i].Zone, &utc, &there)) Write(TimeText(there), { r.left + 12, y + 24, r.right - 12, y + 44 }, Size::Normal, false, Light);
            }
            y += 52;
        }
        return y + 16;
    }

    bool CalendarDo(PTarget t)
    {
        const bool months = g_calendar.Months;
        const int y = g_calendar.Y, m = g_calendar.M;
        switch (t.What)
        {
        case PAct::CalTitle: g_calendar.Months = !months; break;
        case PAct::CalToday: g_calendar.Back(); if (g_panelKeys) g_panelFocus = { PAct::CalDay, DayNumber(g_calendar.Today) }; break; // the button goes away
        case PAct::CalPrevious: g_calendar.Go(-1); break;
        case PAct::CalNext: g_calendar.Go(1); break;
        case PAct::CalMonth: g_calendar.Month(t.Arg); if (g_panelKeys) g_panelFocus = { PAct::CalDay, DayNumber({ g_calendar.Y, g_calendar.M, 1 }) }; break;
        case PAct::CalDay: g_calendar.Pick(t.Arg); break;
        default: return false;
        }
        if (g_calendar.Months != months || g_calendar.Y != y || g_calendar.M != m) CalendarMoved();
        return true;
    }

    /// The arrows walk the days (or the months), on to the next month at the end; Page Up and Page Down go a month; Tab stops once in the
    /// days. False: the panel's own keys (Enter, Esc, the arrows on the buttons above).
    bool CalendarKey(WPARAM key)
    {
        auto& c = g_calendar;
        const PAct box = c.Months ? PAct::CalMonth : PAct::CalDay;
        const bool inside = g_panelKeys && g_panelFocus.What == box;
        const auto shown = [&] { return PTarget{ box, FocusIn(c) }; };
        if (key == VK_PRIOR || key == VK_NEXT)
        {
            c.Go(key == VK_PRIOR ? -1 : 1);
            CalendarMoved();
            return true;
        }
        if (key == VK_TAB)
        {
            std::vector<PTarget> stops;
            for (const auto& h : g_panelHits) if (h.What != box) stops.push_back({ h.What, h.Arg });
            stops.push_back(inside ? g_panelFocus : shown());
            const int count = static_cast<int>(stops.size()), back = GetKeyState(VK_SHIFT) < 0 ? count - 1 : 1;
            const auto at = g_panelKeys ? std::find(stops.begin(), stops.end(), g_panelFocus) : stops.end();
            g_panelFocus = stops[at == stops.end() ? (back == 1 ? 0 : count - 1) : (static_cast<int>(at - stops.begin()) + back) % count];
            g_panelKeys = true;
            for (size_t i = 0; i < g_panelHits.size(); i++) if (PTarget{ g_panelHits[i].What, g_panelHits[i].Arg } == g_panelFocus) { PanelFocus(static_cast<int>(i)); break; } // a notification: scrolled into sight
            return true;
        }
        const int dir = key == VK_LEFT ? 0 : key == VK_UP ? 1 : key == VK_RIGHT ? 2 : key == VK_DOWN ? 3 : -1;
        if (dir < 0 || (g_panelKeys && g_panelFocus.What != PAct::None && !inside)) return false;
        g_panelKeys = true;
        if (!inside) { g_panelFocus = shown(); return true; }
        const int y = c.Y, m = c.M;
        g_panelFocus.Arg = WalkFocus(c, g_panelFocus.Arg, dir);
        if (c.Y != y || c.M != m) g_glides.clear();
        return true;
    }

    void CalendarWheel(int delta)
    {
        const int n = WheelNotches(delta, g_calendarRest);
        if (!n) return;
        g_calendar.Go(-n);
        CalendarMoved();
        PanelRedraw(false);
    }
}
