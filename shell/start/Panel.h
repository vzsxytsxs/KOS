#pragma once
// The quick panel: KOS Start's own quick settings, shown for a click on the Windows 11 tray's network/volume/battery button (KosShell.dll's
// KosStartHook.cpp) and for Win+A, through the same claim as the Start menu. Its window exists from the start and is only shown; a click
// reads nothing (PanelData.h's workers do). Part of KosStart.cpp: it draws with the menu's render target, colors, texts and motion.
// Motion: the panel is shown, focused and takes clicks and keys from its first frame; only the way the finished picture reaches the
// screen moves, and without a glide under way nothing is drawn. The switch is the menu's (AnimationsOn), read at each open.
#include "PanelData.h"
#include "PhoneFiles.h"

namespace
{
    enum class PAct { None, Previous, PlayPause, Next, Bar, Mute, Sound, Tile, Devices, Gear, Back, Output, MoreSound, Device, AddDevice, BtSwitch, Toolbox, AppOutput, AppOutTo,
        PhRing, PhDnd, PhNote, PhX, PhClear, PhReply, PhSend, PhPlay, PhNext, PhOpen, PhFile, PhClip, PhStop, PhPhoto, PhHush, PhDecline, // the phone's (PhonePanel.h)
        CalTitle, CalToday, CalPrevious, CalNext, CalDay, CalMonth, // the calendar's (Calendar.h)
        NtQuiet, NtClear, NtCard, NtX, NtOpen }; // the notifications' (Notices.h)
    enum class PPage { Main, Sound, Bluetooth, AppOut, Phone, Calendar };
    struct PHit { D2D1_RECT_F R; PAct What; int Arg = 0; bool List = false, Phone = false; }; // List: inside the page's (or the phone's) scrolled part
    struct PTarget { PAct What = PAct::None; int Arg = 0; bool operator==(const PTarget&) const = default; };
    const int VolumeBar = 0, LightBar = 1, AppBar = 100; // a bar's Arg; a screen's is LightBar + its place in Screens, an app's AppBar + its place in Apps

    const float PanelW = 368, HeadH = 52, FootH = 48;
    HDC g_panelDc; HBITMAP g_panelDib; SIZE g_panelDibSize{}, g_panelSize{}; POINT g_panelPos{};
    float g_panelScale = 1, g_panelH = 400, g_mainH = 400;
    bool g_panelDown = true;     // the taskbar is below the panel: it slides up from it
    bool g_panelAnimate, g_panelKeys; // g_panelKeys: the keyboard moves (the focus has its outline)
    PanelData g_pd;              // the menu thread's copy of g_shared
    PPage g_page = PPage::Main;
    float g_listScroll, g_listMax;
    PanelApp g_outApp;           // the app whose output page is open (it may stop playing meanwhile)
    std::vector<PHit> g_panelHits;
    PTarget g_panelHover, g_panelFocus, g_panelPress;
    int g_drag = -1; float g_dragX, g_dragW; bool g_dragMoved; int g_wheelRest;
    std::atomic<ULONGLONG> g_winDownAt; // when the Windows key last went down (the hook thread writes it)
    ULONGLONG g_panelShownAt;
    std::atomic<ULONGLONG> g_panelHiddenAt; // also read by the hook thread
    const int NoView = -1, QuickView = 0; // what the window shows (PanelPress); the clock's are ClockView's
    int g_hiddenView = NoView; // when it closed last
    ULONGLONG g_touched[2]; // when the user last moved the volume or the brightness: what was read before that doesn't move it back
    com_ptr<ID2D1Bitmap> g_cover; ID2D1RenderTarget* g_coverFor; bool g_coverNew = true;
    com_ptr<ID2D1Layer> g_pageLayer; ID2D1RenderTarget* g_pageLayerFor;
    const UINT_PTR PanelTick = 2;
    const UINT WmPanelPaint = WM_APP + 2, WmPanelFrame = WM_APP + 3, WmPanelInstead = WM_APP + 4;
    FramePacer& g_panelPacer = *new FramePacer(WmPanelFrame);
    bool g_panelPlace; // the next drawing sizes and places the panel again (not needed for a value or the mouse)
    bool g_panelDirty; // a dragged bar moved since the last frame
    bool g_panelPosted;

    // ---------- motion ----------
    std::map<std::wstring, Glide> g_glides; // by what moves; empty while the panel is closed
    Glide g_openGlide, g_pageGlide; int g_pageFrom = 1; // 1: the page comes from the right (going in), -1: from the left (back)
    /// The thing's value on screen now, on its way to target. The first time it is drawn, and with animations off, it is there at once.
    float Moving(const std::wstring& key, float target, float ms)
    {
        if (g_dry) return target;
        const auto [it, first] = g_glides.try_emplace(key, Glide{ target, target });
        if (!first) GlideTo(it->second, target, Now(), g_panelAnimate ? ms : 0);
        return GlideAt(it->second, Now());
    }
    bool PanelMoving()
    {
        const double now = Now();
        return GlideBusy(g_openGlide, now) || GlideBusy(g_pageGlide, now) || std::any_of(g_glides.begin(), g_glides.end(), [&](const auto& g) { return GlideBusy(g.second, now); });
    }
    UINT32 Mix(UINT32 a, UINT32 b, float t) { return MixColor(a, b, t); }

    // ---------- drawing ----------
    std::map<int, com_ptr<IDWriteTextFormat>> g_glyphSizes;
    void GlyphAt(wchar_t g, const D2D1_RECT_F& r, UINT32 color, int size)
    {
        if (g_dry) return;
        auto& f = g_glyphSizes[size];
        if (!f) { f = Format(g_iconFont, static_cast<float>(size), DWRITE_FONT_WEIGHT_REGULAR); if (!f) return; f->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER); }
        g_brush->SetColor(Color(color));
        g_rt->DrawText(&g, 1, f.get(), r, g_brush.get());
    }
    void Outline(const D2D1_RECT_F& r, float radius, UINT32 color, float width, float out)
    {
        if (g_dry) return;
        g_brush->SetColor(Color(color));
        g_rt->DrawRoundedRectangle(D2D1::RoundedRect({ r.left - out, r.top - out, r.right + out, r.bottom + out }, radius + out, radius + out), g_brush.get(), width);
    }
    std::wstring PKey(PAct what, int arg) { return std::to_wstring(static_cast<int>(what)) + L":" + std::to_wstring(arg); }
    /// How far the mouse's background has faded in over a part.
    float Hot(PAct what, int arg) { return Moving(L"hover " + PKey(what, arg), g_panelHover == PTarget{ what, arg } ? 1.0f : 0.0f, 80); }
    bool Focused(PAct what, int arg) { return g_panelKeys && g_panelFocus == PTarget{ what, arg }; }
    extern float g_hitX;
    extern bool g_phonePage;
    void DrawPhoneWay(const D2D1_RECT_F& r);
    void DrawPhone(float height);
    float DrawCalendar();
    void DrawClock();
    void PanelHide();
    void PanelFocus(int i);
    int ViewNow();
    float g_hitY; // where the calendar's part of the window begins, for its hits
    void PanelRedraw(bool place = true);
    bool OnCalendar() { return g_page == PPage::Calendar; }
    void PHitAdd(const D2D1_RECT_F& r, PAct what, int arg = 0) { g_panelHits.push_back({ { r.left + g_hitX, r.top + g_hitY, r.right + g_hitX, r.bottom + g_hitY }, what, arg, false }); }

    /// A square button (36) with one glyph.
    void Square(float x, float y, wchar_t glyph, PAct what, bool enabled = true)
    {
        const D2D1_RECT_F r{ x, y, x + 36, y + 36 };
        Fill(r, S2, 8, enabled ? Hot(what, 0) : 0);
        GlyphAt(glyph, r, enabled ? Light : S3, 16);
        if (Focused(what, 0)) Outline(r, 8, Light, 2, -1);
        if (enabled) PHitAdd(r, what);
    }

    /// A wide bar: light up to its value, with the icon the number and the name (an app's, the output's) drawn twice, dark over the light part
    /// and light over the rest, each clipped to its side.
    void WideBar(const D2D1_RECT_F& r, int arg, const std::wstring& key, wchar_t glyph, const std::wstring& image, const std::wstring& name, int value, bool mute, bool canMute)
    {
        const bool app = arg >= AppBar;
        const float shown = Moving(L"bar " + key, static_cast<float>(value), g_drag == arg && g_dragMoved ? 0.0f : 100.0f);
        if (!g_dry)
        {
            const float edge = r.left + (r.right - r.left) * shown / 100;
            const float named = app || name.empty() ? 0 : r.left + 42 + (std::min)(Width(name, Size::Normal, false), r.right - r.left - 104) + 6; // the handle never covers the name
            const auto side = [&](float from, float to, UINT32 back, UINT32 front, bool on)
            {
                if (to <= from) return;
                g_rt->PushAxisAlignedClip({ from, r.top, to, r.bottom }, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
                Fill(r, back, 8);
                const D2D1_RECT_F icon{ r.left + 14, r.top, r.left + 30, r.bottom };
                ID2D1Bitmap* picture = image.empty() || mute ? nullptr : Icon(image, static_cast<int>(16 * g_panelScale + 0.5f));
                if (picture) { const float cy = (r.top + r.bottom) / 2; g_rt->DrawBitmap(picture, { icon.left, cy - 8, icon.right, cy + 8 }); }
                else GlyphAt(glyph, { icon.left - 4, icon.top, icon.right + 4, icon.bottom }, front, 16);
                if (!name.empty()) Write(name, { r.left + 42, r.top, r.right - (app ? 52 : 62), r.bottom }, Size::Normal, false, front);
                Write(std::to_wstring(value), { r.right - 60, r.top, r.right - 14, r.bottom }, Size::Normal, !app, front, DWRITE_TEXT_ALIGNMENT_TRAILING);
                if (on && !app && BarHandle(value) && edge - 9 > named) { const float cy = (r.top + r.bottom) / 2; Fill({ edge - 9, cy - 8, edge - 6, cy + 8 }, front, 1.5f, 0.35f); }
                g_rt->PopAxisAlignedClip();
            };
            side(edge, r.right, S2, Light, false);
            side(r.left, edge, mute ? 0x55555B : Light, mute ? Light : Dark, true);
            if (Focused(PAct::Bar, arg)) Outline(r, 8, S3, 2, -1);
            if (Focused(PAct::Mute, arg)) Outline({ r.left, r.top, r.left + 44, r.bottom }, 8, S3, 2, -4);
        }
        PHitAdd(r, PAct::Bar, arg);
        if (canMute) PHitAdd({ r.left, r.top, r.left + 44, r.bottom }, PAct::Mute, arg); // over the bar: its icon
    }

    wchar_t OutGlyph(const SoundOut& o) { return o.Form == Headphones || o.Form == Headset ? 0xE7F6 : o.Form == DigitalAudioDisplayDevice ? 0xE7F4 : 0xE7F5; }

    std::wstring Counted(const Text::Pair& format, int n) { wchar_t t[96]; swprintf_s(t, format(), n); return t; }

    /// A block: its look, its name and, with a page of its own (Bluetooth's devices), an arrow.
    struct TileFace { Tile What; std::wstring Name; wchar_t Glyph; TileLook Look; bool Arrow = false; };

    /// Two columns: the icon and the name inside (44 high); the arrow takes the right end.
    void TileWide(const D2D1_RECT_F& r, const TileFace& t, float on)
    {
        const int arg = static_cast<int>(t.What);
        const bool locked = t.Look == TileLook::Locked, missing = t.Look == TileLook::Missing;
        const UINT32 front = locked || missing ? S3 : Mix(Light, Dark, on);
        const float cut = t.Arrow ? r.right - 40 : r.right;
        const auto part = [&](float left, float right, PAct what, int which)
        {
            if (!g_dry) g_rt->PushAxisAlignedClip({ left, r.top, right, r.bottom }, D2D1_ANTIALIAS_MODE_ALIASED);
            Fill(r, Mix(Mix(S1, Light, on), Mix(S2, 0xDCDCDE, on), missing ? 0 : Hot(what, which)), 8);
            if (!g_dry) g_rt->PopAxisAlignedClip();
        };
        part(r.left, cut, PAct::Tile, arg);
        if (t.Arrow)
        {
            part(cut, r.right, PAct::Devices, 0);
            Fill({ cut, r.top, cut + 1, r.bottom }, Mix(Dark, 0xC8C8CC, on), 0);
            GlyphAt(0xE76C, { cut, r.top, r.right, r.bottom }, front, 12);
        }
        GlyphAt(locked ? 0xE72E : t.Glyph, { r.left + 10, r.top, r.left + 34, r.bottom }, front, 16);
        Write(t.Name, { r.left + 42, r.top, cut - 6, r.bottom }, Size::Normal, false, front);
        if (Focused(PAct::Tile, arg)) Outline({ r.left, r.top, cut, r.bottom }, 8, Light, 2, 2);
        if (Focused(PAct::Devices, 0) && t.Arrow) Outline({ cut, r.top, r.right, r.bottom }, 8, Light, 2, 2);
        if (!missing && !(locked && t.What == Tile::Game)) PHitAdd({ r.left, r.top, cut, r.bottom }, PAct::Tile, arg);
        if (t.Arrow) PHitAdd({ cut, r.top, r.right, r.bottom }, PAct::Devices);
    }

    /// No box: grey when off; lit, bold and underlined when on (66 high). The name opens the page when it has the arrow.
    void TileBare(const D2D1_RECT_F& r, const TileFace& t, float on)
    {
        const int arg = static_cast<int>(t.What);
        const bool locked = t.Look == TileLook::Locked, missing = t.Look == TileLook::Missing;
        const UINT32 front = missing ? 0x55555B : Mix(S3, Light, on);
        const float split = t.Arrow ? r.top + 38 : r.bottom;
        if (!missing) Fill({ r.left, r.top, r.right, split }, S1, 8, Hot(PAct::Tile, arg));
        if (t.Arrow) Fill({ r.left, split, r.right, r.bottom }, S1, 8, Hot(PAct::Devices, 0));
        GlyphAt(locked ? 0xE72E : t.Glyph, { r.left, r.top + 6, r.right, r.top + 34 }, front, 22);
        const D2D1_RECT_F name{ r.left, r.top + 38, r.right, r.top + 56 };
        const bool bold = on > 0.5f;
        if (t.Arrow)
        {
            const float width = g_dry ? 0 : Width(t.Name, Size::Small, bold), left = (r.left + r.right - width - 12) / 2;
            Write(t.Name, { left, name.top, left + width + 1, name.bottom }, Size::Small, bold, front);
            GlyphAt(0xE76C, { left + width + 4, name.top, left + width + 12, name.bottom }, front, 8);
        }
        else Write(t.Name, name, Size::Small, bold, front, DWRITE_TEXT_ALIGNMENT_CENTER);
        const float center = (r.left + r.right) / 2;
        if (on > 0.01f) Fill({ center - 12 * on, r.bottom - 6, center + 12 * on, r.bottom - 3 }, Light, 1.5f);
        if (Focused(PAct::Tile, arg)) Outline({ r.left, r.top, r.right, split }, 8, Light, 2, -1);
        if (Focused(PAct::Devices, 0) && t.Arrow) Outline({ r.left, split, r.right, r.bottom }, 8, Light, 2, -1);
        if (!missing && !(locked && t.What == Tile::Game)) PHitAdd({ r.left, r.top, r.right, split }, PAct::Tile, arg);
        if (t.Arrow) PHitAdd({ r.left, split, r.right, r.bottom }, PAct::Devices);
    }

    /// A row with a square-cornered switch at its end (38 high); what is before the switch opens the page when it has the arrow.
    void TileRow(const D2D1_RECT_F& r, const TileFace& t, float on)
    {
        const int arg = static_cast<int>(t.What);
        const bool locked = t.Look == TileLook::Locked, missing = t.Look == TileLook::Missing;
        const UINT32 front = locked || missing ? S3 : Light;
        const float cut = r.right - 160; // the page's part: between the name and the switch
        if (!missing) Fill(r, S1, 8, Hot(PAct::Tile, arg));
        if (t.Arrow) Fill({ cut, r.top + 3, r.right - 54, r.bottom - 3 }, S2, 6, Hot(PAct::Devices, 0));
        GlyphAt(t.Glyph, { r.left + 10, r.top, r.left + 34, r.bottom }, front, 16);
        Write(t.Name, { r.left + 42, r.top, t.Arrow ? cut : r.right - 54, r.bottom }, Size::Normal, false, front);
        const float cy = (r.top + r.bottom) / 2, side = r.right - 46;
        if (missing) Write(Text::NotAvailable(), { cut, r.top, r.right - 14, r.bottom }, Size::Small, false, S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
        else if (locked) GlyphAt(0xE72E, { side, r.top, r.right - 14, r.bottom }, S3, 14);
        else
        {
            Fill({ side, cy - 9, side + 32, cy + 9 }, Mix(0x2C2C31, Light, on), 5);
            Fill({ side + 3 + 14 * on, cy - 6, side + 15 + 14 * on, cy + 6 }, Mix(S3, Dark, on), 3);
        }
        if (t.Arrow)
        {
            std::wstring state;
            const auto& devices = g_pd.Devices;
            if (g_pd.Bluetooth == 1 && !devices.empty()) state = devices[0].On ? devices[0].Name : devices.size() == 1 ? std::wstring(Text::PanelPaired()) : Counted(Text::PanelPairedFormat, static_cast<int>(devices.size()));
            Write(state, { cut + 6, r.top, r.right - 78, r.bottom }, Size::Small, false, S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
            GlyphAt(0xE76C, { r.right - 76, r.top, r.right - 56, r.bottom }, S3, 12);
        }
        if (Focused(PAct::Tile, arg)) Outline(r, 8, Light, 2, -1);
        if (Focused(PAct::Devices, 0) && t.Arrow) Outline({ cut, r.top + 3, r.right - 54, r.bottom - 3 }, 6, Light, 2, 0);
        if (!missing && !(locked && t.What == Tile::Game)) PHitAdd(r, PAct::Tile, arg);
        if (t.Arrow) PHitAdd({ cut, r.top, r.right - 54, r.bottom }, PAct::Devices); // over the row
    }

    /// The blocks from y in the chosen look; returns where the foot goes.
    float DrawTiles(float x, float y, float w, const std::vector<TileFace>& tiles)
    {
        const int columns = g_config.Panel == PanelLook::Columns ? 2 : g_config.Panel == PanelLook::Plain ? 3 : 1;
        const float gap = g_config.Panel == PanelLook::Columns ? 8.0f : 0.0f, height = g_config.Panel == PanelLook::Columns ? 44.0f : g_config.Panel == PanelLook::Plain ? 66.0f : 38.0f, step = g_config.Panel == PanelLook::Columns ? 52.0f : g_config.Panel == PanelLook::Plain ? 72.0f : 38.0f;
        const float cw = (w - gap * (columns - 1)) / columns, top = y + (g_config.Panel == PanelLook::Columns ? 4.0f : 0.0f);
        for (size_t i = 0; i < tiles.size(); i++)
        {
            const float left = x + (i % columns) * (cw + gap), at = top + static_cast<float>(i / columns) * step;
            const D2D1_RECT_F r{ left, at, left + cw, at + height };
            const float on = Moving(L"tile " + std::to_wstring(static_cast<int>(tiles[i].What)), tiles[i].Look == TileLook::On ? 1.0f : 0.0f, 100);
            if (g_config.Panel == PanelLook::Columns) TileWide(r, tiles[i], on); else if (g_config.Panel == PanelLook::Plain) TileBare(r, tiles[i], on); else TileRow(r, tiles[i], on);
        }
        return top + static_cast<float>((tiles.size() + columns - 1) / columns) * step + (g_config.Panel == PanelLook::Columns ? 8.0f : 10.0f);
    }


    /// The media card (80 high): it and its texts fade in when the track changes or the card appears.
    float DrawMedia(float x, float y, float w)
    {
        const auto& m = g_pd.Media;
        const D2D1_RECT_F card{ x, y, x + w, y + 80 };
        Fill(card, S1, 8);
        const float seen = Moving(L"media", 1, 100), buttons = card.right - 12 - 3 * 36;
        const D2D1_RECT_F cover{ x + 12, y + 12, x + 68, y + 68 };
        if (!g_dry)
        {
            if (g_coverNew || g_coverFor != g_rt.get())
            {
                g_cover = nullptr; g_coverNew = false; g_coverFor = g_rt.get();
                if (m.Cover.size() == static_cast<size_t>(CoverPx) * CoverPx * 4)
                    g_rt->CreateBitmap({ CoverPx, CoverPx }, m.Cover.data(), CoverPx * 4, D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED)), g_cover.put());
            }
            com_ptr<ID2D1BitmapBrush> picture;
            if (g_cover && SUCCEEDED(g_rt->CreateBitmapBrush(g_cover.get(), picture.put())))
            {
                picture->SetTransform(D2D1::Matrix3x2F::Scale(56.0f / CoverPx, 56.0f / CoverPx) * D2D1::Matrix3x2F::Translation(cover.left, cover.top));
                picture->SetOpacity(seen);
                g_rt->FillRoundedRectangle(D2D1::RoundedRect(cover, 6, 6), picture.get());
            }
            else { Fill(cover, S2, 6); GlyphAt(0xE8D6, cover, S3, 24); }
        }
        const float left = cover.right + 12, right = buttons - 8;
        Write(m.Title, { left, y + 13, right, y + 33 }, Size::Normal, true, Mix(S1, Light, seen));
        Write(m.Artist, { left, y + 33, right, y + 50 }, Size::Small, false, Mix(S1, S3, seen));
        Write(m.App, { left, y + 50, right, y + 67 }, Size::Small, false, Mix(S1, S3, seen));
        Square(buttons, y + 22, 0xE892, PAct::Previous, m.Previous);
        Square(buttons + 36, y + 22, m.Playing ? 0xE769 : 0xE768, PAct::PlayPause, m.Toggle);
        Square(buttons + 72, y + 22, 0xE893, PAct::Next, m.Next);
        return y + 80;
    }

    /// The main page; returns its height (what is under the grid, up to `height`, stays empty when the panel is taller).
    float DrawMain(float height)
    {
        const float x = 16, w = PanelW - 32;
        float y = 16;
        if (g_phonePage) { DrawPhoneWay({ x, y, x + w, y + 56 }); y += 68; }
        if (g_pd.Media.Present) y = DrawMedia(x, y, w) + 12;
        if (g_pd.HasVolume) { WideBar({ x, y, x + w, y + 44 }, VolumeBar, L"volume", VolumeGlyph(g_pd.Volume, g_pd.Mute), L"", g_pd.Out >= 0 ? OutTitle(g_pd.Outs[g_pd.Out]) : L"", g_pd.Volume, g_pd.Mute, true); y += 52; }
        // One brightness bar per screen that takes one, wherever the panel is; with a single one it has no name.
        std::vector<std::wstring> screens;
        for (const auto& [device, s] : g_pd.Screens) screens.push_back(!s.Name.empty() ? s.Name : std::wstring(s.Internal ? Text::PanelOwnScreen() : Text::PanelScreenName()));
        const auto titles = ScreenTitles(screens);
        int light = 0;
        for (const auto& [device, s] : g_pd.Screens)
        {
            WideBar({ x, y, x + w, y + 44 }, LightBar + light, L"brightness " + device, 0xE706, L"", titles[light], s.Value, false, false);
            light++; y += 52;
        }
        const D2D1_RECT_F row{ x, y, x + w, y + 40 };
        const bool out = g_pd.Out >= 0;
        Fill(row, S1, 8, Hot(PAct::Sound, 0));
        GlyphAt(out ? OutGlyph(g_pd.Outs[g_pd.Out]) : 0xE74F, { x + 10, y, x + 34, y + 40 }, out ? Light : S3, 16);
        const std::wstring name = out ? g_pd.Outs[g_pd.Out].Name : std::wstring(Text::PanelNoOutput());
        const int playing = static_cast<int>(g_pd.Apps.size());
        const std::wstring apps = playing ? Counted(playing == 1 ? Text::PanelAppFormat : Text::PanelAppsFormat, playing) : L"";
        const float appsW = g_dry || apps.empty() ? 0 : Width(apps, Size::Normal, false) + 10, nameW = g_dry ? 0 : (std::min)(Width(name, Size::Normal, false) + 1, w - 42 - 34 - appsW);
        Write(name, { x + 42, y, x + 42 + nameW, y + 40 }, Size::Normal, false, out ? Light : S3);
        Write(apps, { x + 42 + nameW + 8, y, x + w - 30, y + 40 }, Size::Normal, false, S3);
        GlyphAt(0xE76C, { x + w - 28, y, x + w - 12, y + 40 }, S3, 12);
        if (Focused(PAct::Sound, 0)) Outline(row, 8, Light, 2, -1);
        PHitAdd(row, PAct::Sound);
        y += 52;
        PanelHas has;
        has.Mic = g_pd.HasMic; has.Hdr = g_pd.HasHdr; has.Vpn = g_pd.HasVpn; has.Night = g_pd.HasNight;
        const auto tiles = PanelTiles(has);
        std::vector<TileFace> faces;
        for (const auto t : tiles)
            switch (t)
            {
            case Tile::Wifi: faces.push_back({ t, g_pd.Wifi == 1 && !g_pd.Ssid.empty() ? g_pd.Ssid : std::wstring(Text::Wifi()), 0xE701, LookOf(g_pd.Wifi >= 0, false, g_pd.Wifi == 1) }); break;
            case Tile::Bluetooth: faces.push_back({ t, Text::Bluetooth(), 0xE702, LookOf(g_pd.Bluetooth >= 0, g_pd.BluetoothLocked, g_pd.Bluetooth == 1), true }); break;
            case Tile::Game: faces.push_back({ t, Text::PanelGame(), 0xE7FC, LookOf(true, g_pd.GameLocked, g_pd.Game) }); break;
            case Tile::Mic: faces.push_back({ t, Text::PanelMic(), static_cast<wchar_t>(g_pd.Mic ? 0xE720 : 0xEC54), LookOf(true, false, g_pd.Mic) }); break;
            case Tile::Hdr: faces.push_back({ t, Text::PanelHdr(), 0xE7F4, LookOf(true, false, g_pd.Hdr) }); break;
            case Tile::Vpn: faces.push_back({ t, Text::PanelVpn(), 0xE705, LookOf(true, false, g_pd.Vpn) }); break;
            default: faces.push_back({ t, Text::PanelNight(), 0xE708, LookOf(true, false, g_pd.Night) }); break;
            }
        y = DrawTiles(x, y, w, faces);
        const float natural = y + FootH, foot = (std::max)(natural, height) - FootH;
        Fill({ 0, foot, PanelW, foot + FootH }, S1, 0);
        if (g_pd.Battery)
        {
            GlyphAt(BatteryGlyph(g_pd.BatteryPercent), { 14, foot, 38, foot + FootH }, Light, 16);
            const std::wstring percent = std::to_wstring(g_pd.BatteryPercent) + L"%";
            const float pw = g_dry ? 0 : Width(percent, Size::Normal, true);
            Write(percent, { 42, foot, 42 + pw + 1, foot + FootH }, Size::Normal, true, Light);
            wchar_t left[64] = L"";
            if (g_pd.Plugged) wcscpy_s(left, Text::PanelCharging());
            else if (g_pd.BatterySeconds > 0) swprintf_s(left, Text::PanelTimeFormat(), g_pd.BatterySeconds / 3600, g_pd.BatterySeconds / 60 % 60);
            Write(left, { 42 + pw + 8, foot, PanelW - 56, foot + FootH }, Size::Normal, false, S3);
        }
        Square(PanelW - 46, foot + 6, 0xE713, PAct::Gear);
        return natural;
    }

    /// A page's head: back, its title and, for Bluetooth, its switch.
    void DrawHead(const wchar_t* title, bool withSwitch)
    {
        Square(10, 8, 0xE72B, PAct::Back);
        Write(title, { 54, 8, PanelW - 120, 44 }, Size::Normal, true, Light);
        if (!withSwitch) return;
        const std::wstring text = g_pd.Bluetooth == 1 ? Text::On() : Text::Off();
        const float w = g_dry ? 80 : Width(text, Size::Small, false) + 24, on = Moving(L"switch", g_pd.Bluetooth == 1 ? 1.0f : 0.0f, 100);
        const D2D1_RECT_F r{ PanelW - 16 - w, 10, PanelW - 16, 42 };
        Fill(r, Mix(S2, Light, on), 8);
        Write(text, r, Size::Small, false, Mix(Light, Dark, on), DWRITE_TEXT_ALIGNMENT_CENTER);
        if (Focused(PAct::BtSwitch, 0)) Outline(r, 8, Light, 2, 2);
        PHitAdd(r, PAct::BtSwitch);
    }

    /// A row of a list (48): a square with the icon (light when it is the one in use or connected), two lines, and what goes at the right.
    float ListRow(float y, PAct what, int arg, wchar_t glyph, const std::wstring& name, const std::wstring& detail, bool on, const std::wstring& right, wchar_t mark, bool acts, const std::wstring& key)
    {
        const D2D1_RECT_F r{ 10, y, PanelW - 10, y + 48 };
        const float lit = Moving(L"row " + key, on ? 1.0f : 0.0f, 100);
        if (acts) Fill(r, S1, 8, Hot(what, arg));
        const D2D1_RECT_F icon{ 16, y + 6, 52, y + 42 };
        Fill(icon, Mix(S2, Light, lit), 8);
        GlyphAt(glyph, icon, Mix(Light, Dark, lit), 16);
        const float end = PanelW - 24 - (right.empty() && !mark ? 0.0f : 48.0f);
        if (detail.empty()) Write(name, { 64, y, end, y + 48 }, Size::Normal, false, Light);
        else { Write(name, { 64, y + 6, end, y + 26 }, Size::Normal, false, Light); Write(detail, { 64, y + 26, end, y + 42 }, Size::Small, false, S3); }
        if (!right.empty()) Write(right, { PanelW - 80, y, PanelW - 24, y + 48 }, Size::Normal, false, S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
        if (mark) GlyphAt(mark, { PanelW - 44, y, PanelW - 20, y + 48 }, Light, 16);
        if (Focused(what, arg)) Outline(r, 8, Light, 2, -1);
        if (acts) PHitAdd(r, what, arg);
        return y + 52;
    }

    /// The sound page's list from y; returns its bottom.
    float DrawSound(float y, float bottom)
    {
        Write(Text::PanelOutput(), { 16, y + 2, PanelW - 16, y + 18 }, Size::Small, false, S3);
        y += 26;
        for (size_t i = 0; i < g_pd.Outs.size(); i++)
            y = ListRow(y, PAct::Output, static_cast<int>(i), OutGlyph(g_pd.Outs[i]), g_pd.Outs[i].Name, g_pd.Outs[i].Detail, static_cast<int>(i) == g_pd.Out, L"", static_cast<int>(i) == g_pd.Out ? 0xE73E : 0, true, g_pd.Outs[i].Id);
        Write(Text::PanelAppVolume(), { 16, y + 10, PanelW - 16, y + 26 }, Size::Small, false, S3);
        y += 34;
        for (size_t i = 0; i < g_pd.Apps.size(); i++)
        {
            const auto& a = g_pd.Apps[i];
            const float right = PanelW - (g_pd.AppOutputs ? 60 : 16);
            if (g_pd.AppOutputs) // where it plays: lit when it has an output of its own
            {
                const int arg = static_cast<int>(i);
                const D2D1_RECT_F r{ PanelW - 52, y, PanelW - 16, y + 36 };
                const auto own = std::find_if(g_pd.Outs.begin(), g_pd.Outs.end(), [&](const SoundOut& o) { return SameText(o.Id, a.Out); });
                const float lit = Moving(L"out " + a.Sound.Path, a.Out.empty() ? 0.0f : 1.0f, 100);
                Fill(r, Mix(Mix(S1, Light, lit), Mix(S2, 0xDCDCDE, lit), Hot(PAct::AppOutput, arg)), 8);
                GlyphAt(own != g_pd.Outs.end() ? OutGlyph(*own) : 0xE7F5, r, Mix(Light, Dark, lit), 16);
                if (Focused(PAct::AppOutput, arg)) Outline(r, 8, Light, 2, 2);
                PHitAdd(r, PAct::AppOutput, arg);
            }
            WideBar({ 16, y, right, y + 36 }, AppBar + static_cast<int>(i), a.Sound.Path, a.Sound.Mute ? 0xE74F : 0xE71D, a.Sound.Path, a.Name, a.Sound.Volume, a.Sound.Mute, true);
            y += 44;
        }
        if (g_pd.Apps.empty()) { Write(Text::PanelSilent(), { 24, y + 16, PanelW - 24, y + 40 }, Size::Normal, false, S3, DWRITE_TEXT_ALIGNMENT_CENTER); y += 60; }
        y = (std::max)(y, bottom - 56); // at the page's bottom when the list leaves room
        const D2D1_RECT_F more{ 16, y, PanelW - 16, y + 40 };
        Fill(more, S1, 8, Hot(PAct::MoreSound, 0));
        Write(Text::PanelMoreSound(), { 30, y, PanelW - 30, y + 40 }, Size::Normal, false, Light);
        if (Focused(PAct::MoreSound, 0)) Outline(more, 8, Light, 2, -1);
        PHitAdd(more, PAct::MoreSound);
        return y + 56;
    }

    /// One app's output: Windows' default, or one of its own.
    float DrawAppOut(float y)
    {
        const std::wstring none;
        y = ListRow(y, PAct::AppOutTo, 0, 0xE770, Text::PanelAppDefault(), Text::PanelAppDefaultHow(), g_outApp.Out.empty(), none, g_outApp.Out.empty() ? 0xE73E : 0, true, L"default");
        for (size_t i = 0; i < g_pd.Outs.size(); i++)
        {
            const bool on = SameText(g_pd.Outs[i].Id, g_outApp.Out);
            y = ListRow(y, PAct::AppOutTo, static_cast<int>(i) + 1, OutGlyph(g_pd.Outs[i]), g_pd.Outs[i].Name, g_pd.Outs[i].Detail, on, none, on ? 0xE73E : 0, true, L"to " + g_pd.Outs[i].Id);
        }
        return y + 12;
    }

    /// Text on as many lines as it needs, centered.
    float Centered(const wchar_t* text, float y, UINT32 color, bool bold = false)
    {
        com_ptr<IDWriteTextLayout> layout;
        DWRITE_TEXT_METRICS m{};
        if (FAILED(g_dw->CreateTextLayout(text, static_cast<UINT32>(wcslen(text)), g_text[1][bold].get(), PanelW - 64, 200, layout.put()))) return y;
        layout->SetWordWrapping(DWRITE_WORD_WRAPPING_WRAP);
        layout->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
        layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
        layout->GetMetrics(&m);
        if (!g_dry) { g_brush->SetColor(Color(color)); g_rt->DrawTextLayout({ 32, y }, layout.get(), g_brush.get()); }
        return y + m.height;
    }

    float DrawBluetooth(float y)
    {
        if (g_pd.BluetoothLocked)
        {
            GlyphAt(0xE72E, { 0, y + 20, PanelW, y + 44 }, S3, 24);
            y = Centered(Text::PanelBtLocked(), y + 54, Light, true);
            y = Centered(Text::PanelBtLockedHow(), y + 10, S3) + 10;
            const float w = g_dry ? 100 : Width(Text::PanelOpenToolbox(), Size::Normal, false) + 32;
            const D2D1_RECT_F r{ (PanelW - w) / 2, y, (PanelW + w) / 2, y + 36 };
            Fill(r, Mix(Light, 0xDCDCDE, Hot(PAct::Toolbox, 0)), 8);
            Write(Text::PanelOpenToolbox(), r, Size::Normal, false, Dark, DWRITE_TEXT_ALIGNMENT_CENTER);
            if (Focused(PAct::Toolbox, 0)) Outline(r, 8, Light, 2, 2);
            PHitAdd(r, PAct::Toolbox);
            return y + 56;
        }
        if (g_pd.Bluetooth != 1) return Centered(g_pd.Bluetooth < 0 ? Text::PanelBtNone() : Text::PanelBtOff(), y + 20, S3) + 36;
        for (size_t i = 0; i < g_pd.Devices.size(); i++)
        {
            const auto& d = g_pd.Devices[i];
            y = ListRow(y, PAct::Device, static_cast<int>(i), BtGlyph(d), d.Name, d.Busy ? (d.On ? Text::PanelDisconnecting() : Text::PanelConnecting()) : d.On ? Text::PanelConnected() : Text::PanelPaired(),
                d.On, d.On && d.Battery >= 0 ? std::to_wstring(d.Battery) + L"%" : L"", 0, d.Audio && !d.Busy, d.Key);
        }
        return ListRow(y, PAct::AddDevice, 0, 0xE710, Text::PanelAddDevice(), L"", false, L"", 0, true, L"add") + 12;
    }

    /// Everything inside the panel; returns the height the page asks for.
    float DrawPage(PPage page, float height)
    {
        if (page == PPage::Main) return DrawMain(height);
        if (page == PPage::Calendar) { DrawClock(); return height; }
        if (page == PPage::Phone) { DrawHead(Text::PhoneTitle(), false); DrawPhone(height); return height; }
        wchar_t title[160];
        _snwprintf_s(title, _TRUNCATE, Text::PanelAppOutFormat(), g_outApp.Name.c_str());
        DrawHead(page == PPage::Sound ? Text::PanelSound() : page == PPage::AppOut ? title : Text::Bluetooth(), page == PPage::Bluetooth && !g_pd.BluetoothLocked && g_pd.Bluetooth >= 0);
        const size_t head = g_panelHits.size();
        const bool clip = !g_dry;
        if (clip) g_rt->PushAxisAlignedClip({ 0, HeadH, PanelW, height }, D2D1_ANTIALIAS_MODE_ALIASED);
        const float top = HeadH + 4 - (g_dry ? 0 : g_listScroll);
        const float end = page == PPage::Sound ? DrawSound(top, g_dry ? 0 : height - (g_listMax > 0 ? 1e6f : 0)) : page == PPage::AppOut ? DrawAppOut(top) : DrawBluetooth(top);
        if (clip)
        {
            g_rt->PopAxisAlignedClip();
            if (g_listMax > 0) // where the list is
            {
                const float room = height - HeadH - 8, bar = (std::max)(24.0f, room * room / (room + g_listMax)), at = HeadH + 4 + (room - bar) * g_listScroll / g_listMax;
                Fill({ PanelW - 6, at, PanelW - 3, at + bar }, S2, 1.5f);
            }
        }
        for (size_t i = head; i < g_panelHits.size(); i++) g_panelHits[i].List = true;
        return end;
    }

}
#include "PhonePanel.h"
#include "Calendar.h"
#include "Notices.h"
namespace
{
    // ---------- the window ----------
    bool PanelSurface()
    {
        if (!g_panelDc) g_panelDc = CreateCompatibleDC(nullptr);
        if (!g_panelDc) return false;
        if (g_panelDib && g_panelDibSize.cx == g_panelSize.cx && g_panelDibSize.cy == g_panelSize.cy) return true;
        BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), g_panelSize.cx, -g_panelSize.cy, 1, 32, BI_RGB } };
        void* bits = nullptr;
        const auto dib = CreateDIBSection(g_panelDc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (!dib) return false;
        SelectObject(g_panelDc, dib);
        if (g_panelDib) DeleteObject(g_panelDib);
        g_panelDib = dib; g_panelDibSize = g_panelSize;
        return true;
    }

    MONITORINFOEXW g_panelMonitor{};
    /// Sizes the panel to its page (never lower than the main one, never taller than the screen: then the list scrolls) and puts it at
    /// the tray's end of the taskbar.
    void PlacePanel()
    {
        g_panelScale = GetDpiForWindow(g_panel) / 96.0f;
        const auto& wa = g_panelMonitor.rcWork;
        const float room = (wa.bottom - wa.top) / g_panelScale - 24;
        APPBARDATA bar{ sizeof bar };
        const UINT edge = SHAppBarMessage(ABM_GETTASKBARPOS, &bar) ? bar.uEdge : ABE_BOTTOM;
        // The phone beside it, when the screen has room for both; the quick panel stays where it is either way. No room: a page of it.
        const int w = static_cast<int>(PanelW * g_panelScale), gap = static_cast<int>(PhoneGap * g_panelScale), away = static_cast<int>(PhoneAway * g_panelScale), edgeGap = static_cast<int>(12 * g_panelScale);
        g_phoneLeft = edge != ABE_LEFT;
        bool fits = PhoneFits(g_phoneLeft, PanelSpot(edge, wa.left, wa.top, wa.right, wa.bottom, w, 1, edgeGap).X, w, gap, wa.left, wa.right);
#ifdef KOS_START_PROBE
        if (wcsstr(GetCommandLineW(), L"--test-narrow")) fits = false;
#endif
        g_phoneShown = g_phoneWanted && fits;
        g_phonePage = g_phoneWanted && !fits;
        if (g_page == PPage::Phone && !g_phonePage) g_page = PPage::Main; // the phone left, or there is room now
        g_dry = true;
        const auto hits = g_panelHits;
        float clockMax = 0;
        g_mainH = OnCalendar() ? PlaceClock(room, clockMax) : DrawMain(0);
        const float asked = OnCalendar() || g_page == PPage::Main ? g_mainH : g_page == PPage::Phone ? (std::max)(g_mainH, 420.0f) : (std::max)(g_mainH, DrawPage(g_page, 0));
        g_panelHits = hits;
        g_dry = false;
        g_panelH = (std::min)(asked, room);
        g_listMax = OnCalendar() ? clockMax : g_page == PPage::Main || g_page == PPage::Phone ? 0 : (std::max)(0.0f, asked - g_panelH);
        g_listScroll = std::clamp(g_listScroll, 0.0f, g_listMax);
        g_panelDown = edge != ABE_TOP;
        const int h = static_cast<int>(g_panelH * g_panelScale + 0.5f), margin = static_cast<int>(Margin * g_panelScale);
        const auto at = PanelSpot(edge, wa.left, wa.top, wa.right, wa.bottom, w, h, edgeGap);
        const bool before = g_phoneShown && g_phoneLeft;
        g_quickX = Margin + (before ? static_cast<float>(away) / g_panelScale : 0); // whole pixels, as the window's place
        g_panelPos = { at.X - margin - (before ? away : 0), at.Y - margin };
        g_panelSize = { w + 2 * margin + (g_phoneShown ? away : 0), h + 2 * margin };
    }

#ifdef KOS_START_PROBE
    double g_paintFrom;
    /// The frames of each movement, logged when it ends: how many, the time from one to the next, and what drawing one takes.
    void FrameSeen(const wchar_t* what, bool more)
    {
        static std::vector<double> at, cost;
        at.push_back(Now()); cost.push_back(g_paintFrom > 0 ? Now() - g_paintFrom : 0); g_paintFrom = 0; // 0: only moved, not drawn
        if (more) return;
        if (at.size() > 3)
        {
            std::vector<double> gaps;
            for (size_t i = 1; i < at.size(); i++) gaps.push_back(at[i] - at[i - 1]);
            std::sort(gaps.begin(), gaps.end()); std::sort(cost.begin(), cost.end());
            wchar_t line[200];
            swprintf_s(line, L"frames %s: %zu, median gap %.2f ms, 90%% %.2f, longest %.2f; drawing median %.2f ms, longest %.2f", what, at.size(), gaps[gaps.size() / 2], gaps[gaps.size() * 9 / 10], gaps.back(), cost[cost.size() / 2], cost.back());
            Log(line);
        }
        at.clear(); cost.clear();
    }
#endif
    /// The drawn picture on screen, where and as clear as the opening has it now.
    bool PresentPanel()
    {
        const float open = GlideAt(g_openGlide, Now());
        POINT src{}, pos = g_panelPos;
        pos.y += static_cast<LONG>(10 * (1 - open) * g_panelScale) * (g_panelDown ? 1 : -1);
        BLENDFUNCTION blend{ AC_SRC_OVER, 0, static_cast<BYTE>((0.35f + 0.65f * open) * 255), AC_SRC_ALPHA };
        const bool shown = UpdateLayeredWindow(g_panel, nullptr, &pos, &g_panelSize, g_panelDc, &src, 0, &blend, ULW_ALPHA);
        const bool more = PanelMoving() || g_drag >= 0;
        if (more) g_panelPacer.Start(g_panel, MonitorFromWindow(g_panel, MONITOR_DEFAULTTONEAREST)); else g_panelPacer.Stop();
#ifdef KOS_START_PROBE
        FrameSeen(L"panel", more);
#endif
        return shown;
    }

    bool PaintPanel()
    {
#ifdef KOS_START_PROBE
        g_paintFrom = Now();
#endif
        if (!EnsureTarget() || !PanelSurface()) return false;
        RECT rc{ 0, 0, g_panelSize.cx, g_panelSize.cy };
        if (FAILED(g_rt->BindDC(g_panelDc, &rc))) return false;
        if (g_pageLayerFor != g_rt.get()) { g_pageLayer = nullptr; g_rt->CreateLayer(nullptr, g_pageLayer.put()); g_pageLayerFor = g_rt.get(); }
        g_rt->SetDpi(g_panelScale * 96, g_panelScale * 96);
        g_rt->BeginDraw();
        g_rt->Clear(D2D1::ColorF(0, 0, 0, 0));
        const D2D1_RECT_F body{ g_quickX, Margin, g_quickX + PanelW, Margin + g_panelH };
        com_ptr<ID2D1RoundedRectangleGeometry> shape;
        if (BothOn()) // two boxes, one above the other; nothing in them reaches a corner
            for (const auto& box : { D2D1_RECT_F{ body.left, body.top, body.right, body.top + g_noticesH }, D2D1_RECT_F{ body.left, body.top + ClockTop(), body.right, body.bottom } }) { Shadow(box); Fill(box, Dark, Radius); }
        else
        {
            Shadow(body);
            g_d2d->CreateRoundedRectangleGeometry(D2D1::RoundedRect(body, Radius, Radius), shape.put());
            Fill(body, Dark, Radius);
        }
        if (shape) g_rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), shape.get()), g_clip.get());
        const float page = GlideAt(g_pageGlide, Now());
        const bool sliding = page < 1 && g_pageLayer;
        if (sliding) g_rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), nullptr, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE, D2D1::IdentityMatrix(), 0.7f + 0.3f * page), g_pageLayer.get());
        g_rt->SetTransform(D2D1::Matrix3x2F::Translation(g_quickX + g_pageFrom * 12 * (1 - page), Margin));
        g_panelHits.clear();
        DrawPage(g_page, g_panelH);
        if (g_page == PPage::Phone && g_phoneScroll > g_phoneMax) { g_phoneScroll = g_phoneMax; PanelRedraw(false); } // the list got shorter
        if (sliding) g_rt->PopLayer();
        if (shape) g_rt->PopLayer();
        g_rt->SetTransform(D2D1::Matrix3x2F::Identity());
        if (g_phoneShown)
        {
            g_hitX = g_phoneLeft ? -PhoneAway : PhoneAway;
            const float left = g_quickX + g_hitX;
            const D2D1_RECT_F half{ left, Margin, left + PanelW, Margin + g_panelH };
            Shadow(half);
            com_ptr<ID2D1RoundedRectangleGeometry> edge;
            g_d2d->CreateRoundedRectangleGeometry(D2D1::RoundedRect(half, Radius, Radius), edge.put());
            Fill(half, Dark, Radius);
            if (edge) g_rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), edge.get()), g_clip.get());
            g_rt->SetTransform(D2D1::Matrix3x2F::Translation(left, Margin));
            const size_t first = g_panelHits.size();
            const float was = g_phoneMax;
            DrawPhone(g_panelH);
            if (g_phoneScroll > g_phoneMax && was != g_phoneMax) { g_phoneScroll = g_phoneMax; g_panelHits.resize(first); Fill({ 0, 0, PanelW, g_panelH }, Dark, 0); DrawPhone(g_panelH); } // the list got shorter
            if (edge) g_rt->PopLayer();
            g_rt->SetTransform(D2D1::Matrix3x2F::Identity());
            g_hitX = 0;
        }
        const HRESULT hr = g_rt->EndDraw();
        if (hr == D2DERR_RECREATE_TARGET) { g_rt = nullptr; g_brush = nullptr; g_clip = nullptr; return false; }
        if (FAILED(hr)) return false;
        return PresentPanel();
    }
    /// Drawn once for all that changed in this turn of messages.
    /// place: its parts may have changed; a value or the mouse alone changes no size.
    void PanelRedraw(bool place)
    {
        g_panelPlace |= place;
        if (g_drag >= 0 && g_panelPacer.On) { g_panelDirty = true; return; } // the next frame draws it
        if (!g_panelPosted && IsWindowVisible(g_panel)) g_panelPosted = PostMessageW(g_panel, WmPanelPaint, 0, 0) != FALSE;
    }

    /// The main button, wherever it is: the key state is the physical one, whatever the user swapped.
    bool DragButtonDown() { return GetAsyncKeyState(GetSystemMetrics(SM_SWAPBUTTON) ? VK_RBUTTON : VK_LBUTTON) < 0; }

    void PanelHide()
    {
        if (!IsWindowVisible(g_panel)) return;
        if (g_phoneWanted) PhoneAsk(L"open", false);
        KillTimer(g_panel, DropTick); g_dropOver = false;
        GhostStart(g_panelDc, g_panelPos, g_panelSize, g_panelScale, g_panelDown, g_panelAnimate);
        g_panelHiddenAt = GetTickCount64();
        g_hiddenView = ViewNow();
        if (OnCalendar() && g_noticesOn) AppsEnd();
        ShowWindow(g_panel, SW_HIDE);
        g_panelPacer.Stop(); KillTimer(g_panel, PanelTick);
        if (g_drag >= 0) { g_drag = -1; ReleaseCapture(); }
        g_glides.clear(); g_openGlide = g_pageGlide = { 1, 1 };
        PostThreadMessageW(g_hookThread, HookReinstall, 0, 0);
    }

    /// The newest of what the workers read. A bar the user is moving, or moved just now, keeps its value (what was read is older).
    /// True when something changed: only then is the panel drawn again.
    bool TakePanelData()
    {
        const PanelData before = g_pd;
        const int volume = g_pd.Volume; const bool mute = g_pd.Mute;
        const auto apps = g_pd.Apps;
        const auto title = g_pd.Media.Title + L"\n" + g_pd.Media.Artist;
        const bool media = g_pd.Media.Present;
        { std::lock_guard g(g_sharedLock); g_pd = g_shared; }
        const auto now = GetTickCount64();
        if (now - g_touched[0] < 300 || g_drag == VolumeBar) { g_pd.Volume = volume; g_pd.Mute = mute; }
        const bool lightDrag = g_drag >= LightBar && g_drag < AppBar;
        if (lightDrag && !std::equal(before.Screens.begin(), before.Screens.end(), g_pd.Screens.begin(), g_pd.Screens.end(), [](const auto& a, const auto& b) { return a.first == b.first; }))
            g_drag = -1; // the screens changed: that place may be another one's now
        if (now - g_touched[1] < 1500 || lightDrag) for (auto& [device, s] : g_pd.Screens) if (const auto old = before.Screens.find(device); old != before.Screens.end()) s.Value = old->second.Value;
        if (g_drag >= AppBar || now - g_touched[0] < 300) for (auto& a : g_pd.Apps) for (const auto& old : apps) if (SameText(old.Sound.Path, a.Sound.Path)) a.Sound = old.Sound;
        if (g_drag >= AppBar && g_drag - AppBar >= static_cast<int>(g_pd.Apps.size())) g_drag = -1; // that app stopped
        for (const auto& a : g_pd.Apps) if (g_page == PPage::AppOut && SameText(a.Sound.Path, g_outApp.Sound.Path)) g_outApp = a;
        if (g_pd.Media.Cover != before.Media.Cover) g_coverNew = true;
        if (g_pd.Media.Present && (!media || title != g_pd.Media.Title + L"\n" + g_pd.Media.Artist) && IsWindowVisible(g_panel) && g_panelAnimate)
            g_glides[L"media"] = { 0, 1, Now(), 100 };
        return !(g_pd == before);
    }

    // ---------- what the parts do ----------
    bool IsLight(int bar) { return bar >= LightBar && bar < AppBar; }
    /// A brightness bar's screen, or end().
    auto ScreenOf(int bar) { return bar - LightBar < static_cast<int>(g_pd.Screens.size()) ? std::next(g_pd.Screens.begin(), bar - LightBar) : g_pd.Screens.end(); }
    int BarNow(int bar)
    {
        if (bar == VolumeBar) return g_pd.Volume;
        if (IsLight(bar)) { const auto s = ScreenOf(bar); return s == g_pd.Screens.end() ? 0 : s->second.Value; }
        const size_t i = static_cast<size_t>(bar - AppBar);
        return i < g_pd.Apps.size() ? g_pd.Apps[i].Sound.Volume : 0;
    }
    /// The value on screen at once, the device after it.
    void SetBar(int bar, int value)
    {
        value = std::clamp(value, 0, 100);
        const size_t i = static_cast<size_t>(bar - AppBar);
        g_touched[IsLight(bar) ? 1 : 0] = GetTickCount64();
        if (bar == VolumeBar) { g_pd.Volume = value; g_pd.Mute = false; SetVolume(L"", value); }
        else if (IsLight(bar)) { if (const auto s = ScreenOf(bar); s != g_pd.Screens.end() && s->second.Value != value) { s->second.Value = value; SetLight(s->first, value); } }
        else if (i < g_pd.Apps.size()) { auto& a = g_pd.Apps[i].Sound; a.Volume = value; a.Mute = false; SetVolume(a.Path, value); }
        PanelRedraw(false);
    }
    void ToggleMute(int bar)
    {
        const size_t i = static_cast<size_t>(bar - AppBar);
        if (bar == VolumeBar) { g_touched[0] = GetTickCount64(); g_pd.Mute = !g_pd.Mute; SetMute(L"", g_pd.Mute); }
        else if (bar >= AppBar && i < g_pd.Apps.size()) { g_touched[0] = GetTickCount64(); auto& a = g_pd.Apps[i].Sound; a.Mute = !a.Mute; SetMute(a.Path, a.Mute); }
    }

    void PanelGo(PPage page)
    {
        const auto from = g_page;
        g_page = page;
        g_listScroll = 0;
        g_panelHover = {};
        g_panelFocus = page != PPage::Main ? PTarget{ PAct::Back } : PTarget{ from == PPage::Bluetooth ? PAct::Devices : from == PPage::Phone ? PAct::PhOpen : PAct::Sound };
        g_pageFrom = page == PPage::Main || from == PPage::AppOut ? -1 : 1;
        g_pageGlide = g_panelAnimate ? Glide{ 0, 1, Now(), 100 } : Glide{ 1, 1 };
        std::erase_if(g_glides, [](const auto& g) { return g.first != L"media"; }); // the new page's parts are there at once
        if (page == PPage::Sound) SoundSoon();
        if (page == PPage::Bluetooth) DevicesSoon();
    }

    /// Back from a page: an app's output goes back to the sound page, the others to the main one.
    void PanelBack() { PanelGo(g_page == PPage::AppOut ? PPage::Sound : PPage::Main); }

    void PanelTile(Tile tile)
    {
        const auto flip = [&](bool& on) { on = !on; SetTile(tile, on); };
        switch (tile)
        {
        case Tile::Wifi: g_pd.Wifi = g_pd.Wifi == 1 ? 0 : 1; SetTile(tile, g_pd.Wifi == 1); break;
        case Tile::Bluetooth:
            if (g_pd.BluetoothLocked) { PanelGo(PPage::Bluetooth); break; }
            if (g_pd.Bluetooth < 0) break;
            g_pd.Bluetooth = g_pd.Bluetooth == 1 ? 0 : 1; SetTile(tile, g_pd.Bluetooth == 1); break;
        case Tile::Game: if (!g_pd.GameLocked) flip(g_pd.Game); break;
        case Tile::Mic: flip(g_pd.Mic); break;
        case Tile::Hdr: flip(g_pd.Hdr); break;
        case Tile::Vpn: flip(g_pd.Vpn); break;
        case Tile::Night: flip(g_pd.Night); break;
        default: break;
        }
    }

    void PanelDo(PTarget t)
    {
        if (PhoneDo(t) || CalendarDo(t) || NoticeDo(t)) { PanelRedraw(); return; }
        const size_t i = static_cast<size_t>(t.Arg);
        switch (t.What)
        {
        case PAct::Previous: MediaCommand(-1); break;
        case PAct::PlayPause: g_pd.Media.Playing = !g_pd.Media.Playing; MediaCommand(0); break;
        case PAct::Next: MediaCommand(1); break;
        case PAct::Mute: ToggleMute(t.Arg); break;
        case PAct::Sound: PanelGo(PPage::Sound); break;
        case PAct::PhOpen: g_phoneScroll = 0; PanelGo(PPage::Phone); break;
        case PAct::Devices: PanelGo(PPage::Bluetooth); break;
        case PAct::Back: PanelBack(); break;
        case PAct::AppOutput: if (i < g_pd.Apps.size()) { g_outApp = g_pd.Apps[i]; PanelGo(PPage::AppOut); } break;
        case PAct::AppOutTo:
            if (i > g_pd.Outs.size()) break;
            g_outApp.Out = i ? g_pd.Outs[i - 1].Id : L"";
            {
                std::lock_guard g(g_sharedLock); // on screen at once, until it is read back
                for (auto list : { &g_shared.Apps, &g_pd.Apps }) for (auto& a : *list) if (SameText(a.Sound.Path, g_outApp.Sound.Path)) a.Out = g_outApp.Out;
            }
            SetAppOutput(g_outApp.Sound.Path, g_outApp.Sound.Pid, g_outApp.Out);
            break;
        case PAct::Tile: PanelTile(static_cast<Tile>(t.Arg)); break;
        case PAct::BtSwitch: PanelTile(Tile::Bluetooth); break;
        case PAct::Output: if (i < g_pd.Outs.size()) { g_pd.Out = t.Arg; SetOutput(g_pd.Outs[i].Id); } break;
        case PAct::Device: if (i < g_pd.Devices.size()) { auto& d = g_pd.Devices[i]; d.Busy = true; ConnectBluetooth(d.Key, !d.On); } break;
        case PAct::Gear: PanelHide(); OpenUri(L"ms-settings:"); return;
        case PAct::MoreSound: PanelHide(); OpenUri(L"ms-settings:sound"); return;
        case PAct::AddDevice: PanelHide(); OpenUri(L"ms-settings:bluetooth"); return;
        case PAct::Toolbox: PanelHide(); OpenToolbox(L"--item bluetooth"); return;
        default: return;
        }
        PanelRedraw();
    }

    // ---------- open ----------
    /// Shows the panel on the monitor under the mouse. False when it can't be drawn (Windows' own opens then).
    bool PanelOpen(LONGLONG clicked, int view)
    {
        const bool calendar = view != QuickView; // one of the clock's
        LARGE_INTEGER from; QueryPerformanceCounter(&from);
        if (ReadLanguage()) g_glides.clear();
        LoadConfig();
        g_windowsQuick = WindowsQuickThere();
        g_windowsCalendar = WindowsCalendarThere();
        g_panelAnimate = AnimationsOn(g_config, ReadText(ToolboxSettingsPath()));
        g_sixty = g_config.Sixty;
        GhostEnd();
        POINT cursor; GetCursorPos(&cursor);
        g_panelMonitor.cbSize = sizeof g_panelMonitor;
        GetMonitorInfoW(MonitorFromPoint(cursor, MONITOR_DEFAULTTOPRIMARY), &g_panelMonitor);
        SetWindowPos(g_panel, HWND_TOPMOST, g_panelMonitor.rcWork.left, g_panelMonitor.rcWork.top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE); // that monitor's scale
        g_page = calendar ? PPage::Calendar : PPage::Main; g_listScroll = 0; g_panelHover = g_panelFocus = g_panelPress = {}; g_panelKeys = false; g_wheelRest = 0; g_drag = -1;
        g_glides.clear();
        TakePanelData();
        TakePhone();
        g_calendarOn = calendar && view != static_cast<int>(ClockView::Notices);
        g_noticesOn = calendar && view != static_cast<int>(ClockView::Calendar);
        if (g_calendarOn) CalendarOpen();
        if (g_noticesOn) { g_noticeOpen = 0; TakeNotices(); NoticeAsk(L"look"); AppsSoon(); }
        g_phoneWanted = g_phone.There && !calendar; g_phoneScroll = 0; g_noteOpen.clear(); g_reply.clear(); g_said.clear();
        g_openGlide = g_panelAnimate ? Glide{ 0, 1, Now(), 120 } : Glide{ 1, 1 };
        g_pageGlide = { 1, 1 };
        PlacePanel();
        if (!PaintPanel()) { g_openGlide = { 1, 1 }; g_panelPacer.Stop(); return false; }
        ShowWindow(g_panel, SW_SHOW);
        g_panelShownAt = GetTickCount64();
        const int shown = static_cast<int>(Since(from) * 10);
        if (!TakeForeground(3, g_panel)) Log(L"the quick panel didn't get the foreground: the keyboard stays with the window in front");
        if (g_perf)
        {
            LARGE_INTEGER now; QueryPerformanceCounter(&now);
            Log(std::wstring(calendar ? L"perf: calendar or notifications shown " : L"perf: quick panel shown ") + (clicked > 0 && clicked < from.QuadPart ? std::to_wstring((from.QuadPart - clicked) * 1000 / g_freq.QuadPart + shown / 10) + L" ms after the press" : std::wstring(L"without a press time"))
                + L" (" + std::to_wstring(shown / 10) + L"." + std::to_wstring(shown % 10) + L" ms from the message), animations " + (g_panelAnimate ? L"on" : L"off"));
        }
        // What may have changed since: read now, on the workers.
        if (!calendar)
        {
            SoundSoon(); PcSoon(); DevicesSoon();
            for (const auto& [device, s] : g_pd.Screens) ReadLightSoon(device);
        }
        SetTimer(g_panel, PanelTick, 1000, nullptr);
        if (g_phoneWanted) PhoneAsk(L"open", true);
        return true;
    }

    /// A pixel of the window from the quick panel's left, in DIPs.
    float PanelX(int x) { return x / g_panelScale - g_quickX; }
    float ListTop() { return OnCalendar() ? g_noticesTop : HeadH; }
    float ListBottom() { return OnCalendar() ? g_noticesH : g_panelH; }
    int PanelHitAt(POINT p)
    {
        const float x = PanelX(p.x), y = p.y / g_panelScale - Margin;
        for (int i = static_cast<int>(g_panelHits.size()) - 1; i >= 0; i--)
        {
            const auto& h = g_panelHits[i];
            if (x >= h.R.left && x < h.R.right && y >= h.R.top && y < h.R.bottom && (!h.List || (y >= (h.Phone ? PhoneList() : ListTop()) && y < (h.Phone ? g_panelH : ListBottom())))) return i;
        }
        return -1;
    }
    void PanelHoverAt(POINT p)
    {
        const int i = PanelHitAt(p);
        const PTarget t = i < 0 ? PTarget{} : PTarget{ g_panelHits[i].What, g_panelHits[i].Arg };
        if (!(t == g_panelHover)) { g_panelHover = t; PanelRedraw(false); }
    }
    void DragTo(int x) { SetBar(g_drag, BarValue(PanelX(x), g_dragX, g_dragW)); }

    /// The keyboard's focus to a part, scrolled into sight.
    void PanelFocus(int i)
    {
        const auto& h = g_panelHits[i];
        g_panelFocus = { h.What, h.Arg };
        if (!h.List) return;
        if (h.Phone) { PhoneIntoSight(h.R); return; }
        if (h.R.top < ListTop() + 4) g_listScroll += h.R.top - ListTop() - 4;
        if (h.R.bottom > ListBottom() - 8) g_listScroll += h.R.bottom - ListBottom() + 8;
        g_listScroll = std::clamp(g_listScroll, 0.0f, g_listMax);
    }

    bool PanelKey(WPARAM key)
    {
        const bool hadKeys = g_panelKeys || g_panelFocus.What == PAct::PhReply;
        if (PhoneFieldKey(key) || (OnCalendar() && g_calendarOn && CalendarKey(key))) { PanelRedraw(); return true; }
        int at = -1;
        for (size_t i = 0; i < g_panelHits.size(); i++) if (hadKeys && PTarget{ g_panelHits[i].What, g_panelHits[i].Arg } == g_panelFocus) at = static_cast<int>(i);
        const bool onBar = at >= 0 && (g_panelFocus.What == PAct::Bar);
        if (key == VK_ESCAPE) { if (g_page == PPage::Main || OnCalendar()) { PanelHide(); return true; } g_panelKeys = true; PanelBack(); PanelRedraw(); return true; }
        if (key == VK_BACK && g_page != PPage::Main && !OnCalendar()) { g_panelKeys = true; PanelBack(); PanelRedraw(); return true; }
        const int step = key == VK_LEFT ? -2 : key == VK_RIGHT ? 2 : key == VK_PRIOR ? 10 : key == VK_NEXT ? -10 : key == VK_HOME ? -100 : key == VK_END ? 100 : 0;
        if (onBar && step) { SetBar(g_panelFocus.Arg, BarNow(g_panelFocus.Arg) + step); return true; }
        if (key == 'M' && at >= 0 && (onBar || g_panelFocus.What == PAct::Mute)) { ToggleMute(g_panelFocus.Arg); PanelRedraw(); return true; }
        const int count = static_cast<int>(g_panelHits.size());
        if (key == VK_TAB && count)
        {
            g_panelKeys = true;
            PanelFocus(at < 0 ? (GetKeyState(VK_SHIFT) < 0 ? count - 1 : 0) : (at + (GetKeyState(VK_SHIFT) < 0 ? count - 1 : 1)) % count);
            PanelRedraw();
            return true;
        }
        if (key == VK_LEFT || key == VK_UP || key == VK_RIGHT || key == VK_DOWN)
        {
            std::vector<Box> parts; std::vector<int> which; int from = -1; // without the mute buttons, which lie inside their bars
            for (int i = 0; i < count; i++)
            {
                const auto& h = g_panelHits[i];
                if (h.What == PAct::Mute && i != at) continue;
                if (i == at) from = static_cast<int>(parts.size());
                parts.push_back({ h.R.left, h.R.top, h.R.right, h.R.bottom });
                which.push_back(i);
            }
            const int next = NextFocus(parts, from, key == VK_LEFT ? 0 : key == VK_UP ? 1 : key == VK_RIGHT ? 2 : 3);
            g_panelKeys = true;
            if (next >= 0) PanelFocus(which[next]);
            PanelRedraw();
            return true;
        }
        if ((key == VK_RETURN || key == VK_SPACE) && at >= 0) { if (g_panelFocus.What != PAct::Bar) PanelDo(g_panelFocus); return true; }
        return false;
    }

    void WindowsPanel();
    HWND WindowsPanelShown();
    LRESULT CALLBACK PanelProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l)
    {
        switch (msg)
        {
        case WmPanelData: // several at once are taken together
        {
            MSG more;
            while (PeekMessageW(&more, hwnd, WmPanelData, WmPanelData, PM_REMOVE)) {}
            const bool notices = TakeNotices();
            if (const bool phone = TakePhone() || notices; IsWindowVisible(hwnd)) { if (TakePanelData() || phone) PanelRedraw(); }
            return 0;
        }
        case WmPanelPaint:
            g_panelPosted = false;
            if (IsWindowVisible(hwnd))
            {
                if (g_panelPlace) PlacePanel();
                g_panelPlace = g_panelDirty = false;
                PaintPanel();
                POINT p; // another page, or parts that moved: what is under the mouse now
                if (g_drag < 0 && GetCursorPos(&p) && WindowFromPoint(p) == hwnd && ScreenToClient(hwnd, &p)) PanelHoverAt(p);
            }
            return 0;
        case WM_TIMER:
            // shortcut: what plays, and the devices of the open page, are asked for once a second while the panel is open; Windows'
            // session events would spare that, if the once-a-second read ever shows up in a measure.
            if (w == DropTick && !DragButtonDown())
            {
                static int waits; // the button is up over the phone: its drop comes next (a second at most)
                if (g_dropOver && ++waits < 17) return 0;
                waits = 0;
                KillTimer(hwnd, DropTick);
                if (GetForegroundWindow() != hwnd) PanelHide();
                return 0;
            }
            if (w == PanelTick)
            {
                // Windows' own opened by another program over this one without the front: ForegroundChanged never hears of it.
                if (const HWND windows = WindowsPanelShown()) PostMessageW(windows, WM_CLOSE, 0, 0);
                if (OnCalendar()) { if (g_noticesOn) AppsSoon(); if (g_calendarOn && CalendarTick()) PanelRedraw(); return 0; }
                if (g_drag < 0) SoundSoon();
                if (!g_said.empty() && GetTickCount64() >= g_saidUntil) { g_said.clear(); PanelRedraw(false); }
                if (g_page == PPage::Bluetooth) { DevicesSoon(); PcSoon(); }
            }
            return 0;
        case WmPanelInstead: if (!IsWindowVisible(hwnd) && !PanelOpen(0, QuickView)) WindowsPanel(); return 0; // Windows' own were closed for it
        case WmPanelFrame:
        {
            g_panelPacer.Taken();
            if (!g_panelPacer.On || !IsWindowVisible(hwnd)) return 0;
            const double now = Now();
            const bool drawing = g_panelDirty || GlideBusy(g_pageGlide, now) || std::any_of(g_glides.begin(), g_glides.end(), [&](const auto& g) { return now < g.second.Start + g.second.Ms + 20; });
            if (g_panelPlace && g_panelDirty) { PlacePanel(); g_panelPlace = false; }
            g_panelDirty = false;
            // Opening alone only moves the picture: it isn't drawn again. A held, still bar draws nothing.
            if (drawing) PaintPanel(); else if (GlideBusy(g_openGlide, now) || g_drag < 0) PresentPanel();
            return 0;
        }
        case WM_ACTIVATE:
            if (LOWORD(w) != WA_INACTIVE) return 0;
            if (DropMay() && DragButtonDown()) SetTimer(hwnd, DropTick, 60, nullptr); // the press may be the start of a drag to the phone: closed when the button goes up
            else PanelHide();
            return 0;
        case WM_MOUSEMOVE:
        {
            const POINT p{ GET_X_LPARAM(l), GET_Y_LPARAM(l) };
            if (g_drag >= 0)
            {
                static int last; // Windows sends a move for a still mouse too
                if (!g_dragMoved) { g_dragMoved = p.x != static_cast<int>(g_panelPress.Arg); last = p.x; if (!g_dragMoved) return 0; }
                else if (p.x == last) return 0;
                last = p.x;
                DragTo(p.x);
                return 0;
            }
            PanelHoverAt(p);
            TRACKMOUSEEVENT t{ sizeof t, TME_LEAVE, hwnd };
            TrackMouseEvent(&t);
            return 0;
        }
        case WM_MOUSELEAVE: if (g_drag < 0) { g_panelHover = {}; PanelRedraw(); } return 0;
        case WM_LBUTTONDOWN: case WM_LBUTTONDBLCLK:
        {
            const int i = PanelHitAt({ GET_X_LPARAM(l), GET_Y_LPARAM(l) });
            g_panelKeys = false;
            g_panelPress = {};
            if (i < 0) { PanelRedraw(); return 0; }
            const auto h = g_panelHits[i];
            g_panelFocus = { h.What, h.Arg };
            if (h.What == PAct::Bar)
            {
                g_drag = h.Arg; g_dragX = h.R.left; g_dragW = h.R.right - h.R.left; g_dragMoved = false;
                g_panelPress = { PAct::None, GET_X_LPARAM(l) }; // where the drag started
                SetCapture(hwnd);
                DragTo(GET_X_LPARAM(l));
            }
            else g_panelPress = g_panelFocus;
            return 0;
        }
        case WM_LBUTTONUP:
        {
            if (g_drag >= 0) { g_drag = -1; ReleaseCapture(); PanelRedraw(false); return 0; }
            const int i = PanelHitAt({ GET_X_LPARAM(l), GET_Y_LPARAM(l) });
            const auto pressed = g_panelPress;
            g_panelPress = {};
            if (i >= 0 && PTarget{ g_panelHits[i].What, g_panelHits[i].Arg } == pressed) PanelDo(pressed);
            return 0;
        }
        case WM_CAPTURECHANGED: g_drag = -1; PanelRedraw(false); return 0;
        case WM_MOUSEWHEEL:
        {
            POINT p{ GET_X_LPARAM(l), GET_Y_LPARAM(l) };
            ScreenToClient(hwnd, &p);
            const int i = PanelHitAt(p), delta = GET_WHEEL_DELTA_WPARAM(w);
            const bool bar = i >= 0 && (g_panelHits[i].What == PAct::Bar || g_panelHits[i].What == PAct::Mute);
            if (OnCalendar())
            {
                if (g_calendarOn && p.y / g_panelScale - Margin >= ClockTop()) CalendarWheel(delta);
                else if (g_listMax > 0) { g_listScroll = std::clamp(g_listScroll - delta / 120.0f * 60, 0.0f, g_listMax); PanelRedraw(false); }
            }
            else if (g_page == PPage::Phone || (g_phoneShown && (g_phoneLeft ? PanelX(p.x) < -PhoneGap : PanelX(p.x) >= PanelW + PhoneGap))) { if (g_phoneMax > 0) { g_phoneScroll = std::clamp(g_phoneScroll - delta / 120.0f * 60, 0.0f, g_phoneMax); PanelRedraw(false); } }
            else if (g_listMax > 0) { g_listScroll = std::clamp(g_listScroll - delta / 120.0f * 60, 0.0f, g_listMax); PanelRedraw(); } // a list longer than the page scrolls
            else if (bar) { const int now = BarNow(g_panelHits[i].Arg), next = WheelValue(now, delta, g_wheelRest); if (next != now) SetBar(g_panelHits[i].Arg, next); }
            return 0;
        }
        case WM_KEYDOWN:
            if (PanelKey(w)) return 0;
            break;
        case WM_CHAR:
            if (g_panelFocus.What == PAct::PhReply && w != VK_TAB && w != VK_RETURN && w != VK_ESCAPE) { ReplyType(g_reply, static_cast<wchar_t>(w)); PanelRedraw(false); }
            return 0;
        case WM_DPICHANGED: case WM_SETTINGCHANGE: PanelRedraw(); return 0;
        case WM_DISPLAYCHANGE: // HDR switched, another resolution or monitor: it stays, where that screen is now
            FindScreensSoon();
            GetMonitorInfoW(MonitorFromWindow(hwnd, MONITOR_DEFAULTTOPRIMARY), &g_panelMonitor);
            PanelRedraw();
            return 0;
        case WM_CLOSE: PanelHide(); return 0; // it lives as long as the menu's window
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    bool CreatePanel(HINSTANCE instance)
    {
        WNDCLASSW wc{ 0, PanelProc, 0, 0, instance, nullptr, LoadCursorW(nullptr, IDC_ARROW), nullptr, nullptr, L"KosStart.Panel" };
        RegisterClassW(&wc);
        g_panel = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_LAYERED, wc.lpszClassName, L"KOS", WS_POPUP, 0, 0, 368, 400, nullptr, nullptr, instance, nullptr);
        if (!g_panel) { Log(L"quick panel: no window (" + std::to_wstring(GetLastError()) + L"): Windows' own opens"); return false; }
        const DWM_WINDOW_CORNER_PREFERENCE square = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(g_panel, DWMWA_WINDOW_CORNER_PREFERENCE, &square, sizeof square);
        g_openGlide = g_pageGlide = { 1, 1 };
        if (SUCCEEDED(OleInitialize(nullptr))) RegisterDragDrop(g_panel, winrt::make<PhoneDrop>().get()); // no drag without it: the button still sends
        PanelWarm();
#ifdef KOS_START_PROBE // --test-notices: a list to look at without the engine; --test-together: as the toolbox's choice
        if (wcsstr(GetCommandLineW(), L"--test-notices"))
        {
            FILETIME now; GetSystemTimeAsFileTime(&now);
            const long long ms = static_cast<long long>(((static_cast<ULONGLONG>(now.dwHighDateTime) << 32 | now.dwLowDateTime) - 116444736000000000ull) / 10000);
            g_noticesShared = { true, wcsstr(GetCommandLineW(), L"--test-quiet") != nullptr, wcsstr(GetCommandLineW(), L"--test-quiet") != nullptr, {} };
            for (int i = 0; i < 9; i++)
                g_noticesShared.Items.push_back({ i + 1, i == 1 ? L"Resumo da sess\u00E3o" : L"Bateria do mouse em 12%", i == 1 ? L"Counter-Strike 2, 1 h 42 min. Dois drivers interromperam o jogo por mais de 1 ms: abra a p\u00E1gina Estabilidade para ver quais foram e quando." : L"Carregue antes da pr\u00F3xima partida.", ms - i * 3600000ll * 5, i % 3 == 0, i == 1 });
        }
#endif
        return true;
    }

    std::atomic<ULONGLONG> g_windowsPanelAt; // when we last asked for it
    /// Any program may use that class name.
    bool ShellHostWindow(HWND window)
    {
        DWORD pid = 0;
        wchar_t system[MAX_PATH];
        return GetWindowThreadProcessId(window, &pid) && GetSystemDirectoryW(system, MAX_PATH)
            && _wcsicmp(ImageOf(pid).c_str(), (std::wstring(system) + L"\\ShellHost.exe").c_str()) == 0;
    }
    /// Windows' own quick settings on screen; null when they aren't.
    HWND WindowsPanelShown()
    {
        for (HWND w = nullptr; (w = FindWindowExW(nullptr, w, L"ControlCenterWindow", nullptr)) != nullptr;)
        {
            DWORD cloaked = 1;
            if (IsWindowVisible(w) && SUCCEEDED(DwmGetWindowAttribute(w, DWMWA_CLOAKED, &cloaked, sizeof cloaked)) && !cloaked && ShellHostWindow(w)) return w;
        }
        return nullptr;
    }
    /// Windows' own quick settings, by their own address (Win+A is KosStart.exe's).
    void WindowsPanel()
    {
        if (!(g_windowsQuick = WindowsQuickThere())) { Log(L"Windows' quick settings are off (no ShellHost.exe): nothing to open"); return; }
        g_windowsPanelAt = GetTickCount64();
        static std::atomic<int> last;
        const int mine = ++last;
        AllowSetForegroundWindow(ASFW_ANY); // the press gave KosStart.exe the right to the front: passed on, to a ShellHost.exe that may not run yet
        Launch([mine]
        {
            OpenUriNow(L"ms-actioncenter:controlcenter/&showFooter=true");
            // Windows may refuse them the front (seen with the taskbar in front), and then going to another window wouldn't close them.
            const HWND before = GetForegroundWindow();
            GetAsyncKeyState(VK_ESCAPE); // forgets an earlier press
            for (int i = 0; i < 600; i++)
            {
                Sleep(100);
                if (mine != last) return; // a later press watches them now
                const HWND panel = WindowsPanelShown(), front = GetForegroundWindow();
                if (!panel) { if (i < 10) { g_windowsPanelAt = GetTickCount64(); continue; } return; }
                g_windowsPanelAt = GetTickCount64(); // shown late, or clicked later: still the ones asked for
                if (front == panel || (i < 10 && SetForegroundWindow(panel))) return; // only at first: later the user may be typing
                if ((front && front != before) || GetAsyncKeyState(VK_ESCAPE)) break;
            }
            if (const HWND panel = WindowsPanelShown()) PostMessageW(panel, WM_CLOSE, 0, 0);
        });
    }

    /// Windows' own calendar (with its notifications), when it is there.
    void WindowsCalendar()
    {
        if (!(g_windowsCalendar = WindowsCalendarThere())) { Log(L"Windows' calendar is off (no ShellExperienceHost.exe): nothing to open"); return; }
        AllowSetForegroundWindow(ASFW_ANY); // as WindowsPanel
        OpenUri(L"ms-actioncenter:");
    }

    bool XamlTaskbar()
    {
        const auto tray = FindWindowW(L"Shell_TrayWnd", nullptr);
        return tray && FindWindowExW(tray, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr);
    }

    /// Windows' own notifications and calendar in front: a window of ShellExperienceHost.exe's.
    bool WindowsCalendarFront(HWND window)
    {
        wchar_t name[64], windows[MAX_PATH];
        DWORD pid = 0;
        return window && GetClassNameW(window, name, 64) && wcscmp(name, L"Windows.UI.Core.CoreWindow") == 0 && GetWindowThreadProcessId(window, &pid) && GetWindowsDirectoryW(windows, MAX_PATH)
            && _wcsicmp(ImageOf(pid).c_str(), (std::wstring(windows) + L"\\SystemApps\\ShellExperienceHost_cw5n1h2txyewy\\ShellExperienceHost.exe").c_str()) == 0;
    }
    /// Closes them as the user would, with an Esc of KOS's own (it goes to the window in front, which is theirs).
    void CloseWindowsCalendar()
    {
        INPUT in[2]{};
        in[0].type = in[1].type = INPUT_KEYBOARD;
        in[0].ki.wVk = in[1].ki.wVk = VK_ESCAPE;
        in[0].ki.dwExtraInfo = in[1].ki.dwExtraInfo = OwnInput;
        in[1].ki.dwFlags = KEYEVENTF_KEYUP;
        SendInput(2, in, sizeof(INPUT));
    }

    /// Windows' own quick settings came to the front without us asking for them: Win+A when the hotkey couldn't be had, or a way in
    /// that isn't taken (the tray's button used from the keyboard). The KOS panel takes their place; when
    /// it was the panel that press meant to close, they are only closed.
    void CALLBACK ForegroundChanged(HWINEVENTHOOK, DWORD, HWND window, LONG object, LONG, DWORD, DWORD time)
    {
        wchar_t name[64];
        if (object != OBJID_WINDOW || !XamlTaskbar()) return;
        // Win+N with the list in front: Windows doesn't call this program's keyboard hook then, so its own opens. That press meant to close
        // the list (which lost the focus to it just now): both close.
        if (WindowsCalendarFront(window) && g_winDownAt > g_panelShownAt && GetTickCount64() - g_winDownAt < 1500 /* a press since the list opened: not the bell's click */ && (IsWindowVisible(g_panel) || GetTickCount64() - g_panelHiddenAt < 1500) && g_noticesOn && (OnCalendar() || g_hiddenView > QuickView))
        {
            PanelHide();
            // It may not take keys from its first moment.
            Launch([] { for (int i = 0; i < 12 && WindowsCalendarFront(GetForegroundWindow()); i++) { CloseWindowsCalendar(); Sleep(120); } });
            return;
        }
        if (!GetClassNameW(window, name, 64) || wcscmp(name, L"ControlCenterWindow") != 0) return;
        if (!ShellHostWindow(window)) return;
        const auto now = GetTickCount64();
        const auto asked = g_windowsPanelAt.load();
        // The event's own time: it may have waited for this thread, the reason Windows' own were asked for.
        if (now - (DWORD)((DWORD)now - time) < asked + 1500) return;
        static int logged;
        if (logged++ < 5) Log(L"Windows' quick settings opened by themselves: the quick panel takes their place");
        PostThreadMessageW(g_hookThread, HookNoTap, 0, 0);
        if (IsWindowVisible(g_menu)) Hide();
        const bool open = (!IsWindowVisible(g_panel) || OnCalendar()) && now - g_panelHiddenAt >= 500;
        PanelHide();
        // They are drawn above every other window, and may never have had the front: closed first, then the panel opens.
        static std::atomic<bool> closing;
        if (closing.exchange(true)) return;
        Launch([window, open, asked]
        {
            const auto wanted = [asked] { return g_windowsPanelAt != asked; }; // asked for meanwhile: they stay
            for (int i = 0; i < 20 && !WindowsPanelShown(); i++) Sleep(40); // the event comes before they are on screen
            for (int i = 0; i < 20 && !wanted() && WindowsPanelShown() == window; i++) { PostMessageW(window, WM_CLOSE, 0, 0); Sleep(60); }
            if (!wanted() && WindowsPanelShown() == window) Log(L"Windows' quick settings didn't close");
            closing = false;
            if (open && !wanted()) PostMessageW(g_panel, WmPanelInstead, 0, 0);
        });
    }

    /// Closes what a press closes (PanelPress); true when it then opens its own view.
    int ViewNow() { return !OnCalendar() ? QuickView : static_cast<int>(BothOn() ? ClockView::Both : g_calendarOn ? ClockView::Calendar : ClockView::Notices); }
    bool PanelTurn(int want, bool key)
    {
        const int shown = g_panel && IsWindowVisible(g_panel) ? ViewNow() : NoView;
        const auto step = PanelPress(shown, g_hiddenView, GetTickCount64() - g_panelHiddenAt, want, key);
        if (step == PanelStep::Close || step == PanelStep::Switch) PanelHide();
        return step == PanelStep::Open || step == PanelStep::Switch;
    }

    /// The tray's click (key false) or Win+A, already claimed: opens or closes the panel. On a Windows 10-style taskbar Win+A stays Windows', while Windows' are there.
    void PanelToggle(bool key, LONGLONG pressed)
    {
        if (!PanelTurn(QuickView, key)) return;
        if (key && !XamlTaskbar() && WindowsQuickThere()) { WindowsPanel(); return; }
        if (!g_panel || !PanelOpen(pressed, QuickView)) { Log(L"the quick panel can't be drawn: Windows' own"); WindowsPanel(); }
    }
    /// The clock's click, or Win+N (key), already claimed: opens or closes the calendar, the notifications or both (the toolbox's choice);
    /// the quick panel, open, gives them its place. On a Windows 10-style taskbar Win+N stays Windows'.
    void CalendarToggle(bool key, LONGLONG pressed)
    {
        if (key && !XamlTaskbar()) { WindowsCalendar(); return; }
        bool together = RegDword(HKEY_CURRENT_USER, L"Software\\TheKOS\\Start", L"PanelsTogether", 0) == 1;
#ifdef KOS_START_PROBE
        together |= wcsstr(GetCommandLineW(), L"--test-together") != nullptr;
#endif
        const int want = static_cast<int>(ViewFor(!key, together));
        if (!PanelTurn(want, key)) return;
        if (WindowsCalendarFront(GetForegroundWindow())) // KOS's takes their place, once they are gone: the Esc must not reach it
        {
            CloseWindowsCalendar();
            for (int i = 0; i < 12 && WindowsCalendarFront(GetForegroundWindow()); i++) Sleep(15);
        }
        if (!g_panel || !PanelOpen(pressed, want)) { Log(L"the calendar can't be drawn: Windows' own"); WindowsCalendar(); }
    }
}
