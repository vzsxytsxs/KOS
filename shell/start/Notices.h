#pragma once
// The notifications: the engine's own notices and, with the toolbox's option on, the other apps' (AppNotices.h), alone in the quick panel's
// window or above the calendar (Calendar.h).
#include "NoticeData.h"
#include "AppNotices.h"

namespace
{
    NoticesView g_notices;            // the menu thread's copy of g_noticesShared
    AppNoticesView g_others;          // and of g_appsShared
    int g_noticeOpen;                 // the one whose whole text shows (its id; 0: none)
    bool g_noticesOn, g_calendarOn;   // what the window shows, while its page is the clock's
    float g_noticesH, g_noticesTop;   // the list's part of the window, and where its scrolled part begins
    const float ClockGap = 12;

    bool BothOn() { return OnCalendar() && g_noticesOn && g_calendarOn; }
    bool TakeNotices()
    {
        std::lock_guard g(g_noticeLock);
        if (g_notices == g_noticesShared && g_others == g_appsShared) return false;
        g_notices = g_noticesShared; g_others = g_appsShared;
        return true;
    }
    /// KOS's icon, from the engine's own program (kept by Icon, which the hidden first drawing fills).
    ID2D1Bitmap* KosIcon()
    {
        static const std::wstring path = []
        {
            wchar_t own[MAX_PATH * 2];
            const DWORD n = GetModuleFileNameW(nullptr, own, static_cast<DWORD>(std::size(own)));
            const std::wstring exe(own, n < std::size(own) ? n : 0);
            return exe.empty() ? exe : exe.substr(0, exe.find_last_of(L'\\') + 1) + L"KosEngine.exe";
        }();
        return path.empty() ? nullptr : Icon(path, static_cast<int>(16 * g_panelScale + 0.5f));
    }
    void NoticeHit(const D2D1_RECT_F& r, PAct what, int arg) { PHitAdd(r, what, arg); g_panelHits.back().List = true; }

    float DrawNotice(const NoticeItem& n, float x, float y, float w)
    {
        const bool open = n.Id == g_noticeOpen, act = open && n.Act;
        const float left = x + 12, right = x + w - 38;
        const auto time = NoteTime(n.When);
        const float timeW = g_dry ? 40 : Width(time, Size::Small, false) + 1;
        com_ptr<IDWriteTextLayout> title, whole;
        float titleH = 20, textH = n.Text.empty() ? 0.0f : 20.0f;
        const auto measured = [](com_ptr<IDWriteTextLayout>& layout, const std::wstring& text, float width)
        {
            DWRITE_TEXT_METRICS m{};
            if ((layout = Wrapped(text, width))) layout->GetMetrics(&m);
            return (std::max)(20.0f, m.height);
        };
        if (open) { titleH = measured(title, n.Title, right - timeW - 8 - left); if (textH > 0) textH = measured(whole, n.Text, right - left); }
        const float height = 10 + titleH + textH + (act ? 42 : 0) + 10;
        const D2D1_RECT_F card{ x, y, x + w, y + height };
        if (y + height > g_noticesTop && y < g_noticesH) // on screen
        {
            Fill(card, S1, 8);
            Fill(card, S2, 8, 0.6f * Hot(PAct::NtCard, n.Id));
            const auto text = [&](const com_ptr<IDWriteTextLayout>& layout, float top, UINT32 color) { if (g_dry || !layout) return; g_brush->SetColor(Color(color)); g_rt->DrawTextLayout({ left, top }, layout.get(), g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP); };
            if (n.Warning) Fill({ x, y + 10, x + 3, y + height - 10 }, Light, 1.5f);
            if (title) text(title, y + 10, Light); else Write(n.Title, { left, y + 10, right - timeW - 8, y + 30 }, Size::Normal, false, Light);
            if (whole) text(whole, y + 10 + titleH, S3);
            else if (textH > 0) { auto line = n.Text; std::replace(line.begin(), line.end(), L'\n', L' '); Write(line, { left, y + 30, right, y + 50 }, Size::Normal, false, S3); }
            Write(time, { right - timeW, y + 12, right, y + 28 }, Size::Small, false, S3);
            if (Focused(PAct::NtCard, n.Id)) Outline(card, 8, Light, 2, -1);
        }
        NoticeHit(card, PAct::NtCard, n.Id);
        const D2D1_RECT_F cross{ x + w - 34, y + 6, x + w - 6, y + 34 };
        if (!g_dry) { Fill(cross, 0x3A3A40, 6, Hot(PAct::NtX, n.Id)); GlyphAt(0xE711, cross, Light, 10); }
        if (Focused(PAct::NtX, n.Id)) Outline(cross, 6, Light, 2, -1);
        NoticeHit(cross, PAct::NtX, n.Id); // over the card
        if (act)
        {
            const std::wstring name = Text::NoticeOpen();
            const float bw = (g_dry ? 60 : Width(name, Size::Normal, false)) + 24;
            const D2D1_RECT_F button{ left, y + height - 42, left + bw, y + height - 10 };
            Fill(button, Mix(Light, 0xDCDCDE, Hot(PAct::NtOpen, n.Id)), 6);
            Write(name, button, Size::Normal, false, Dark, DWRITE_TEXT_ALIGNMENT_CENTER);
            if (Focused(PAct::NtOpen, n.Id)) Outline(button, 6, Light, 2, 2);
            NoticeHit(button, PAct::NtOpen, n.Id);
        }
        return y + height + 6;
    }

    /// Whose the ones below it are.
    float NoticeHead(ID2D1Bitmap* picture, const std::wstring& name, float x, float y)
    {
        if (!g_dry)
        {
            const D2D1_RECT_F icon{ x, y + 7, x + 16, y + 23 };
            if (picture) g_rt->DrawBitmap(picture, icon); else GlyphAt(0xE8BD, icon, S3, 14);
            Write(name, { x + 24, y + 7, PanelW - 16, y + 23 }, Size::Small, false, S3);
        }
        return y + 30;
    }

    /// The list, in the window's first g_noticesH; returns the height it asks for.
    float DrawNotices()
    {
        const float x = 16, w = PanelW - 32;
        const auto& v = g_notices;
        const wchar_t* const under = v.ByGame ? Text::NoticesByGame() : v.Quiet && g_others.State == AppsState::On ? Text::NoticesQuietKos() : nullptr;
        const wchar_t* const apps = g_others.State == AppsState::WindowsOff ? Text::NoticesWindowsOff() : g_others.State == AppsState::Unreadable ? Text::NoticesUnreadable() : nullptr;
        g_noticesTop = under ? 70.0f : 52.0f;
        Write(Text::Notices(), { x, 9, PanelW - 140, 43 }, Size::Normal, true, Light);
        if (!v.Items.empty() || !g_others.Items.empty()) CalendarButton(PanelW - 50, 9, Text::NoticesClear(), false, PAct::NtClear, true);
        const D2D1_RECT_F moon{ PanelW - 46, 8, PanelW - 10, 44 };
        const float lit = Moving(L"notices quiet", v.Quiet ? 1.0f : 0.0f, 100);
        Fill(moon, Mix(Dark, Light, lit), 8);
        Fill(moon, Mix(S2, 0xDCDCDE, lit), 8, Hot(PAct::NtQuiet, 0));
        GlyphAt(0xE708, moon, Mix(v.There ? Light : S3, Dark, lit), 16);
        if (Focused(PAct::NtQuiet, 0)) Outline(moon, 8, lit > 0.5f ? S3 : Light, 2, -1);
        if (v.There) PHitAdd(moon, PAct::NtQuiet);
        if (under) Write(under, { x, 46, PanelW - 16, 64 }, Size::Small, false, S3);
        if (v.Items.empty() && g_others.Items.empty())
        {
            const float end = Centered(v.There ? Text::NoticesNone() : Text::NoticesNoEngine(), g_noticesTop + 8, S3);
            return (apps ? Centered(apps, end + 8, S3) : end) + 24;
        }
        if (!g_dry) g_rt->PushAxisAlignedClip({ 0, g_noticesTop, PanelW, g_noticesH }, D2D1_ANTIALIAS_MODE_ALIASED);
        const float scroll = g_dry ? 0 : g_listScroll;
        float y = g_noticesTop - scroll;
        if (!v.Items.empty()) y = NoticeHead(g_dry ? nullptr : KosIcon(), L"KOS", x, y);
        for (const auto& n : v.Items) y = DrawNotice(n, x, y, w);
        const std::wstring* app = nullptr;
        for (const auto& n : g_others.Items)
        {
            if (!app || *app != n.App) y = NoticeHead(g_dry || !AppIdOk(n.App) ? nullptr : Icon(n.App, static_cast<int>(16 * g_panelScale + 0.5f)), n.Name, x, y);
            app = &n.App;
            y = DrawNotice(n, x, y, w);
        }
        if (apps) y = Centered(apps, y + 8, S3) + 8;
        if (!g_dry)
        {
            g_rt->PopAxisAlignedClip();
            if (g_listMax > 0)
            {
                const float room = g_noticesH - g_noticesTop - 8, bar = (std::max)(24.0f, room * room / (room + g_listMax)), at = g_noticesTop + (room - bar) * g_listScroll / g_listMax;
                Fill({ PanelW - 6, at, PanelW - 3, at + bar }, S2, 1.5f);
            }
        }
        return y + scroll + 8;
    }

    /// Sizes the clock's page for a screen with this much room; returns its height and leaves how far the list scrolls in listMax.
    float PlaceClock(float room, float& listMax)
    {
        g_clocksOn = true;
        float calendar = g_calendarOn ? DrawCalendar() : 0;
        const float asked = g_noticesOn ? DrawNotices() : 0;
        if (g_noticesOn && g_calendarOn && room - calendar - ClockGap < (std::min)(asked, 220.0f)) { g_clocksOn = false; calendar = DrawCalendar(); }
        g_noticesH = g_noticesOn ? NoticesRoom(asked, room, calendar, ClockGap) : 0;
        listMax = (std::max)(0.0f, asked - g_noticesH);
        return g_noticesH + (BothOn() ? ClockGap : 0) + calendar;
    }
    float ClockTop() { return BothOn() ? g_noticesH + ClockGap : 0; }
    void DrawClock()
    {
        if (g_noticesOn) DrawNotices();
        if (!g_calendarOn) return;
        D2D1_MATRIX_3X2_F was;
        g_rt->GetTransform(&was);
        g_rt->SetTransform(D2D1::Matrix3x2F::Translation(0, ClockTop()) * *D2D1::Matrix3x2F::ReinterpretBaseType(&was));
        g_hitY = ClockTop();
        DrawCalendar();
        g_hitY = 0;
        g_rt->SetTransform(was);
    }

    /// What a click (or Enter) on a part of the list does: shown at once, and asked of the engine. False: not one of its parts.
    bool NoticeDo(PTarget t)
    {
        auto& items = g_notices.Items;
        auto& others = g_others.Items;
        const auto same = [&](const NoticeItem& n) { return n.Id == t.Arg; };
        const auto at = std::find_if(items.begin(), items.end(), same);
        const auto other = std::find_if(others.begin(), others.end(), same);
        switch (t.What)
        {
        case PAct::NtQuiet:
            if (g_notices.ByGame) break; // the line under the title says it goes off by itself
            g_notices.Quiet = !g_notices.Quiet;
            NoticeAsk(L"quiet", 0, g_notices.Quiet);
            break;
        case PAct::NtClear: NoticeAsk(L"clear"); items.clear(); if (!others.empty()) AppsDismiss(std::move(others), true); others.clear(); g_listScroll = 0; g_panelFocus = { PAct::NtQuiet }; break;
        case PAct::NtCard: g_noticeOpen = g_noticeOpen == t.Arg ? 0 : t.Arg; break;
        case PAct::NtOpen: 
            AllowSetForegroundWindow(ASFW_ANY);
            if (other != others.end()) { AppsOpen(*other); AppsDismiss({ *other }, false); others.erase(other); } // as Windows': opened, it leaves
            else NoticeAsk(L"open", t.Arg);
            PanelHide();
            break;
        case PAct::NtX:
        {
            std::vector<int> ids; // as drawn: the keyboard goes on to the next one
            for (const auto& n : items) ids.push_back(n.Id);
            for (const auto& n : others) ids.push_back(n.Id);
            const auto place = std::find(ids.begin(), ids.end(), t.Arg);
            if (place == ids.end()) break;
            const auto next = ids.erase(place);
            g_panelFocus = ids.empty() ? PTarget{ PAct::NtQuiet } : PTarget{ PAct::NtX, next == ids.end() ? ids.back() : *next };
            if (at != items.end()) { NoticeAsk(L"dismiss", t.Arg); items.erase(at); }
            else { AppsDismiss({ *other }, false); others.erase(other); }
            break;
        }
        default: return false;
        }
        return true;
    }
}
