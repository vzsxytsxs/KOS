// KOS Bar: a label widget on the taskbar (Phase 19). A separate program, started by KOS Engine only while the widget is on: nothing is
// injected into Explorer. On each taskbar (or only the main one) it puts a child window of its own, transparent and drawn by itself,
// beside the notification area: what is playing (Windows' media session, with previous / play-pause / next), CPU and memory (read
// here), and what only the engine knows (GPU, temperatures, device batteries) from a read-only block the engine hands it.
// It runs as the user, without privileges, and never sends anything to the engine. If it ends, its windows go with it; the engine
// starts it again later. Its window thread never waits on anything slow: the media session lives on its own thread.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <d2d1.h>
#include <dwrite.h>
#include <shellapi.h>
#include <shcore.h>
#include <wincodec.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Media.Control.h>
#include <winrt/Windows.Storage.Streams.h>
#include "BarCore.h"

using winrt::com_ptr;
using namespace KosBar;
namespace Media = winrt::Windows::Media::Control;

namespace
{
    constexpr wchar_t HostClass[] = L"KosBar.Host", BarClass[] = L"KosBar.Widget";
    constexpr wchar_t SettingsKey[] = L"Software\\TheKOS\\Bar";
    constexpr UINT WmMedia = WM_APP + 1, WmSettings = WM_APP + 2, WmClick = WM_APP + 3;
    constexpr UINT_PTR TickTimer = 1;
    constexpr int TitleMaxDip = 220, Gap = 6;

    HINSTANCE g_instance;
    HWND g_host;
    UINT g_taskbarCreated;
    Settings g_settings;
    bool g_light;

    // ---- drawing ----
    com_ptr<ID2D1Factory> g_d2d;
    com_ptr<IDWriteFactory> g_dw;
    com_ptr<ID2D1DCRenderTarget> g_rt;
    HDC g_memDc;
    std::wstring g_textFont = L"Segoe UI Variable Text", g_iconFont = L"Segoe Fluent Icons";

    // ---- what is shown ----
    struct MediaState
    {
        bool Present = false, Playing = false, CanPrevious = false, CanToggle = false, CanNext = false;
        std::wstring Title, Artist, App;
        std::vector<uint8_t> Cover; // 32x32 premultiplied BGRA, empty = none
    };
    std::mutex g_mediaLock;
    MediaState g_media;          // written by the media thread, copied by the window thread
    Media::GlobalSystemMediaTransportControlsSession g_session{ nullptr }; // media thread only (commands go through it)
    std::mutex g_sessionLock;

    int g_cpu = -1, g_memory = -1;
    ULONGLONG g_idle0, g_total0;
    EngineData g_engine;
    HANDLE g_section;
    const uint8_t* g_view;

    // ---- two windows per taskbar: the parts on the right (by the notification area) and the parts on the left ----
    enum class Zone { None, Previous, Toggle, Next, Title, Readings, Battery };
    struct Hit { Zone What; D2D1_RECT_F Box; uint32_t Id; uint32_t Part; };
    struct Span { uint32_t Part; float Left, Right; }; // a part's pieces in the window, in DIPs
    struct Widget
    {
        HWND Taskbar = nullptr, Window = nullptr;
        Side Where = Side::Right;
        bool Main = false, Hidden = false, Empty = false;
        bool Ready = false; // it has a picture to show now (a classic taskbar keeps room for it)
        UINT Dpi = 96;
        SIZE Size{};
        HBITMAP Dib = nullptr;
        SIZE DibSize{};
        std::vector<Hit> Hits;
        std::vector<Span> Spans;
        Zone Hover = Zone::None;
        uint32_t HoverId = 0;
        std::wstring Drawn; // what the last picture showed: nothing changed = no new picture
    };
    std::vector<Widget> g_widgets;
    Layout g_layout;

    // ---- dragging a part to another place or side (the mouse is captured from the press to the release) ----
    struct Drag
    {
        bool Pressed = false, Moving = false;
        HWND From = nullptr;
        POINT Start{};
        Zone What = Zone::None; // what was pressed: a release on the same piece without a drag is a click
        uint32_t Id = 0, Part = 0;
        Drop To{};
        HWND Marker = nullptr; // where it would be dropped: a bar of its own on the taskbar
        HDC MarkerDc = nullptr;
        HBITMAP MarkerDib = nullptr;
    };
    Drag g_drag;

    // Moving a window of the taskbar waits for Explorer's thread, and while it waits Windows hands this thread the messages other
    // threads send it. One that makes the windows again (TaskbarCreated) or draws (a settings change) in the middle of a drawing or
    // a drag would pull the widgets from under it: while anything here is at work, HostProc puts those back in the queue.
    // So nothing that waits with messages running (opening a program) may happen while it counts: a click's action is posted
    // to HostProc, which runs it before it counts itself.
    int g_busy;
    struct Busy { Busy() { g_busy++; } ~Busy() { g_busy--; } };

    std::wstring ReadString(HKEY root, const wchar_t* path, const wchar_t* name)
    {
        wchar_t buffer[512]; DWORD size = sizeof buffer;
        return RegGetValueW(root, path, name, RRF_RT_REG_SZ, nullptr, buffer, &size) == ERROR_SUCCESS ? buffer : L"";
    }

    int64_t ReadDword(const wchar_t* name)
    {
        DWORD value = 0, size = sizeof value;
        return RegGetValueW(HKEY_CURRENT_USER, SettingsKey, name, RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS ? value : -1;
    }

    void LoadSettings()
    {
        g_settings = ReadSettings(ReadDword(L"Parts"), ReadDword(L"AllMonitors"), ReadDword(L"Place"), ReadDword(L"Backdrop"));
        g_layout = ReadLayout(ReadDword(L"Layout"), g_settings.Where == Place::LeftEdge);
        DWORD light = 0, size = sizeof light;
        g_light = RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", L"SystemUsesLightTheme",
                               RRF_RT_REG_DWORD, nullptr, &light, &size) == ERROR_SUCCESS && light != 0;
    }

    /// A change under HKCU\Software\TheKOS\Bar (the toolbox switched a part) wakes the window thread; nothing is polled.
    void WatchSettings()
    {
        HKEY key;
        if (RegCreateKeyExW(HKEY_CURRENT_USER, SettingsKey, 0, nullptr, 0, KEY_NOTIFY | KEY_READ, nullptr, &key, nullptr) != ERROR_SUCCESS) return;
        const auto changed = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        while (changed && RegNotifyChangeKeyValue(key, FALSE, REG_NOTIFY_CHANGE_LAST_SET, changed, TRUE) == ERROR_SUCCESS)
        {
            if (WaitForSingleObject(changed, INFINITE) != WAIT_OBJECT_0) break;
            PostMessageW(g_host, WmSettings, 0, 0);
        }
    }

    // ---- the media session (its own thread, multithreaded apartment) ----
    std::vector<uint8_t> Cover(const Media::GlobalSystemMediaTransportControlsSessionMediaProperties& props)
    {
        std::vector<uint8_t> pixels;
        try
        {
            const auto reference = props.Thumbnail();
            if (!reference) return pixels;
            const auto stream = reference.OpenReadAsync().get();
            com_ptr<IStream> native;
            if (FAILED(CreateStreamOverRandomAccessStream(winrt::get_unknown(stream), IID_PPV_ARGS(native.put())))) return pixels;
            com_ptr<IWICImagingFactory> wic;
            if (FAILED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put())))) return pixels;
            com_ptr<IWICBitmapDecoder> decoder;
            com_ptr<IWICBitmapFrameDecode> frame;
            com_ptr<IWICBitmapScaler> scaler;
            com_ptr<IWICFormatConverter> converter;
            if (FAILED(wic->CreateDecoderFromStream(native.get(), nullptr, WICDecodeMetadataCacheOnDemand, decoder.put())) || FAILED(decoder->GetFrame(0, frame.put()))
                || FAILED(wic->CreateBitmapScaler(scaler.put())) || FAILED(scaler->Initialize(frame.get(), 32, 32, WICBitmapInterpolationModeFant))
                || FAILED(wic->CreateFormatConverter(converter.put()))
                || FAILED(converter->Initialize(scaler.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom))) return pixels;
            pixels.resize(32 * 32 * 4);
            if (FAILED(converter->CopyPixels(nullptr, 32 * 4, static_cast<UINT>(pixels.size()), pixels.data()))) pixels.clear();
        }
        catch (...) { pixels.clear(); }
        return pixels;
    }

    void ReadSession(const Media::GlobalSystemMediaTransportControlsSessionManager& manager)
    {
        MediaState next;
        try
        {
            const auto session = manager.GetCurrentSession();
            { std::lock_guard lock(g_sessionLock); g_session = session; }
            if (session)
            {
                const auto info = session.GetPlaybackInfo();
                const auto controls = info.Controls();
                next.Present = true;
                next.Playing = info.PlaybackStatus() == Media::GlobalSystemMediaTransportControlsSessionPlaybackStatus::Playing;
                next.CanPrevious = controls.IsPreviousEnabled();
                next.CanNext = controls.IsNextEnabled();
                next.CanToggle = controls.IsPlayPauseToggleEnabled() || (next.Playing ? controls.IsPauseEnabled() : controls.IsPlayEnabled());
                next.App = session.SourceAppUserModelId().c_str();
                const auto props = session.TryGetMediaPropertiesAsync().get();
                next.Title = props.Title().c_str();
                next.Artist = props.Artist().c_str();
                next.Cover = Cover(props);
                if (next.Title.empty() && next.Artist.empty()) next.Present = false; // a session with nothing to show (a paused tab): hidden
            }
        }
        catch (...) { next = {}; }
        { std::lock_guard lock(g_mediaLock); g_media = std::move(next); }
        PostMessageW(g_host, WmMedia, 0, 0);
    }

    void MediaThread()
    {
        winrt::init_apartment(winrt::apartment_type::multi_threaded);
        try
        {
            const auto manager = Media::GlobalSystemMediaTransportControlsSessionManager::RequestAsync().get();
            const auto wake = CreateEventW(nullptr, FALSE, TRUE, nullptr);
            winrt::event_token propsToken{}, playToken{};
            Media::GlobalSystemMediaTransportControlsSession watched{ nullptr };
            manager.CurrentSessionChanged([wake](auto&&, auto&&) { SetEvent(wake); });
            while (WaitForSingleObject(wake, INFINITE) == WAIT_OBJECT_0)
            {
                const auto current = manager.GetCurrentSession();
                if (current != watched)
                {
                    if (watched) { watched.MediaPropertiesChanged(propsToken); watched.PlaybackInfoChanged(playToken); }
                    watched = current;
                    if (watched)
                    {
                        propsToken = watched.MediaPropertiesChanged([wake](auto&&, auto&&) { SetEvent(wake); });
                        playToken = watched.PlaybackInfoChanged([wake](auto&&, auto&&) { SetEvent(wake); });
                    }
                }
                ReadSession(manager);
            }
        }
        catch (...) {} // no media session here: that part stays empty
    }

    /// A button: straight to Windows' media session, on a short-lived thread (the window thread never waits).
    void Command(Zone zone)
    {
        Media::GlobalSystemMediaTransportControlsSession session{ nullptr };
        { std::lock_guard lock(g_sessionLock); session = g_session; }
        if (!session) return;
        std::thread([session, zone] {
            winrt::init_apartment(winrt::apartment_type::multi_threaded);
            try
            {
                if (zone == Zone::Previous) session.TrySkipPreviousAsync().get();
                else if (zone == Zone::Next) session.TrySkipNextAsync().get();
                else session.TryTogglePlayPauseAsync().get();
            }
            catch (...) {} // the player went away or refused: the next media event redraws the buttons as they are
        }).detach();
    }

    // ---- readings ----
    ULONGLONG Ticks(const FILETIME& f) { return (static_cast<ULONGLONG>(f.dwHighDateTime) << 32) | f.dwLowDateTime; }

    void ReadCpuMemory()
    {
        FILETIME idle, kernel, user;
        if ((g_settings.Show & Cpu) && GetSystemTimes(&idle, &kernel, &user))
        {
            const auto i = Ticks(idle), t = Ticks(kernel) + Ticks(user);
            if (g_total0 != 0 && t > g_total0) g_cpu = static_cast<int>(std::lround(100.0 * (1.0 - static_cast<double>(i - g_idle0) / static_cast<double>(t - g_total0))));
            g_idle0 = i; g_total0 = t;
        }
        else if (!(g_settings.Show & Cpu)) { g_cpu = -1; g_total0 = 0; }
        MEMORYSTATUSEX m{ sizeof m };
        g_memory = (g_settings.Show & Memory) && GlobalMemoryStatusEx(&m) ? static_cast<int>(m.dwMemoryLoad) : -1;
    }

    /// Copies the block out of the section; false when it changed meanwhile (being written) or the view can't be read.
    bool CopyBlock(uint8_t* copy)
    {
        __try
        {
            const auto before = *reinterpret_cast<const volatile uint32_t*>(g_view + offsetof(Block, Sequence));
            std::memcpy(copy, g_view, sizeof(Block));
            const auto after = *reinterpret_cast<const volatile uint32_t*>(g_view + offsetof(Block, Sequence));
            return before == after;
        }
        __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
    }

    /// The engine's block, copied only when it wasn't being written; anything that fails Parse is dropped as a whole.
    void ReadEngine()
    {
        if (!g_view) return;
        uint8_t copy[sizeof(Block)];
        if (!CopyBlock(copy)) return;
        EngineData data;
        std::wstring why;
        if (Parse(copy, sizeof copy, data, why)) g_engine = std::move(data);
        if (g_engine.Written != 0 && GetTickCount64() - g_engine.Written > StaleMs) g_engine = {};
    }

    /// The engine handed a read-only handle to its section: only a section mapping as such is kept. Any program of this user can post
    /// the message, so a value that doesn't map is left alone (it may be another handle of this process), and only the first section is
    /// taken: the engine hands it once per KosBar, and a later message could otherwise swap in, then close, a handle KosBar uses elsewhere.
    void TakeChannel(HANDLE handle)
    {
        if (g_section) return;
        const auto view = static_cast<const uint8_t*>(MapViewOfFile(handle, FILE_MAP_READ, 0, 0, SectionBytes));
        if (!view) return;
        g_view = view; g_section = handle;
    }

    // ---- taskbars ----
    bool Fullscreen(HMONITOR monitor)
    {
        const auto fg = GetForegroundWindow();
        if (!fg || MonitorFromWindow(fg, MONITOR_DEFAULTTONULL) != monitor) return false;
        wchar_t cls[64]{};
        GetClassNameW(fg, cls, 64);
        if (!wcscmp(cls, L"Progman") || !wcscmp(cls, L"WorkerW") || !wcscmp(cls, L"Shell_TrayWnd") || !wcscmp(cls, L"Shell_SecondaryTrayWnd")) return false;
        RECT w{}; MONITORINFO mi{ sizeof mi };
        return GetWindowRect(fg, &w) && GetMonitorInfoW(monitor, &mi) && w.left <= mi.rcMonitor.left && w.top <= mi.rcMonitor.top
               && w.right >= mi.rcMonitor.right && w.bottom >= mi.rcMonitor.bottom;
    }

    /// The taskbar shows: on screen (not slid away by auto-hide) and no full-screen program in front on its monitor.
    bool Showing(const Widget& w)
    {
        RECT r{}; MONITORINFO mi{ sizeof mi };
        const auto monitor = MonitorFromWindow(w.Taskbar, MONITOR_DEFAULTTONEAREST);
        if (!IsWindowVisible(w.Taskbar) || !GetWindowRect(w.Taskbar, &r) || !GetMonitorInfoW(monitor, &mi)) return false;
        RECT seen{};
        if (!IntersectRect(&seen, &r, &mi.rcMonitor) || (seen.right - seen.left) * (seen.bottom - seen.top) < (r.right - r.left) * (r.bottom - r.top) / 2) return false;
        return !Fullscreen(monitor);
    }

    Box ChildBox(HWND parent, HWND child)
    {
        RECT r{};
        if (!child || !GetWindowRect(child, &r)) return {};
        MapWindowPoints(nullptr, parent, reinterpret_cast<POINT*>(&r), 2);
        return { r.left, r.top, r.right, r.bottom };
    }

    // ---- the classic taskbar (Windows 10's own, and ExplorerPatcher's on Windows 11) ----
    // There the apps' buttons (MSTaskSwWClass, the only band of ReBarWindow32) take everything between the Start button and the
    // notification area, so nothing is free. KosBar makes room the way taskbar monitors always did on that taskbar: it narrows that
    // one window of Explorer's (SetWindowPos from here; nothing runs inside Explorer) by what each side needs, and puts its own
    // windows in the room. Explorer lays the band out again by itself (a tray icon comes, the resolution changes): every look puts the
    // room back. When KosBar closes, the buttons get their width back; when it is killed, they get it at the next start (the nudge
    // below) or at Explorer's next layout. A classic taskbar on a second monitor has another structure: it shows no widget.
    struct ClassicBar { HWND Taskbar, Rebar, List; int Inset; };
    std::vector<ClassicBar> g_classic;

    /// The classic taskbar's windows, or false on Windows 11's own taskbar (drawn in XAML, with free room read from its windows).
    /// Both windows belong to the taskbar's own process (Explorer): nothing of another program is ever resized.
    bool Explorers(HWND taskbar, HWND rebar, HWND list)
    {
        DWORD explorer = 0, rebarPid = 0, listPid = 0;
        return GetWindowThreadProcessId(taskbar, &explorer) && GetWindowThreadProcessId(rebar, &rebarPid) && GetWindowThreadProcessId(list, &listPid)
               && rebarPid == explorer && listPid == explorer;
    }

    bool Classic(HWND taskbar, ClassicBar& out)
    {
        const auto forget = [&] { g_classic.erase(std::remove_if(g_classic.begin(), g_classic.end(), [&](const ClassicBar& c) { return c.Taskbar == taskbar; }), g_classic.end()); };
        if (FindWindowExW(taskbar, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr)) { forget(); return false; }
        for (const auto& c : g_classic)
            if (c.Taskbar == taskbar)
            {
                if (Explorers(taskbar, c.Rebar, c.List)) { out = c; return true; } // a handle may have gone and come back as another window
                forget();
                break;
            }
        const auto rebar = FindWindowExW(taskbar, nullptr, L"ReBarWindow32", nullptr);
        const auto list = rebar ? FindWindowExW(rebar, nullptr, L"MSTaskSwWClass", nullptr) : nullptr;
        const auto tray = FindWindowExW(taskbar, nullptr, L"TrayNotifyWnd", nullptr);
        if (!list || !tray || !IsWindowVisible(rebar)) return false;
        // Only Explorer's own windows are narrowed: another program's window with these class names is left alone.
        if (!Explorers(taskbar, rebar, list)) return false;
        const auto bar = ChildBox(taskbar, rebar);
        if (bar.Right < ChildBox(taskbar, tray).Left - 8) return false; // free room after the buttons: not the classic layout
        // A KosBar that was killed left the buttons narrowed: one pixel narrower and back makes the rebar lay its band out again,
        // so what is read next is Explorer's own layout.
        SetWindowPos(rebar, nullptr, 0, 0, bar.Width() - 1, bar.Height(), SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        SetWindowPos(rebar, nullptr, 0, 0, bar.Width(), bar.Height(), SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        out = { taskbar, rebar, list, ChildBox(rebar, list).Left };
        g_classic.push_back(out);
        return true;
    }

    /// Both sides of a classic taskbar at once: the buttons give each side its width (ClassicRoom: never more than half of theirs),
    /// and each window goes into its room, the left one after the Start button, the right one before the notification area.
    void PlaceClassic(HWND taskbar, const ClassicBar& c, int gap)
    {
        Widget* left = nullptr;
        Widget* right = nullptr;
        for (auto& o : g_widgets)
            if (o.Taskbar == taskbar) (o.Where == Side::Left ? left : right) = &o;
        RECT bar{}, client{};
        GetClientRect(taskbar, &bar);
        GetClientRect(c.Rebar, &client);
        const bool flat = bar.right - bar.left >= bar.bottom - bar.top; // a vertical taskbar never has it
        int l = flat && left && left->Ready ? left->Size.cx + 2 * gap : 0, r = flat && right && right->Ready ? right->Size.cx + 2 * gap : 0;
        ClassicRoom(client.right - c.Inset, l, r);
        const auto now = ChildBox(c.Rebar, c.List);
        if (now.Left != c.Inset + l || now.Right != client.right - r)
            SetWindowPos(c.List, nullptr, c.Inset + l, now.Top, client.right - r - c.Inset - l, now.Height(), SWP_NOZORDER | SWP_NOACTIVATE);
        POINT origin{};
        MapWindowPoints(c.Rebar, taskbar, &origin, 1);
        const auto put = [&](Widget* o, int room, int x) {
            if (!o || !o->Ready) return;
            o->Hidden = room == 0;
            if (o->Hidden) { ShowWindow(o->Window, SW_HIDE); return; }
            SetWindowPos(o->Window, HWND_TOP, origin.x + x, bar.top + (bar.bottom - bar.top - o->Size.cy) / 2, o->Size.cx, o->Size.cy, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        };
        put(left, l, c.Inset + gap);
        put(right, r, client.right - r + gap);
    }

    /// The buttons of every classic taskbar get their whole width back (KosBar closes, or its windows are made again).
    void RestoreClassic()
    {
        for (const auto& c : g_classic)
        {
            RECT client{};
            if (!Explorers(c.Taskbar, c.Rebar, c.List) || !GetClientRect(c.Rebar, &client)) continue;
            const auto now = ChildBox(c.Rebar, c.List);
            SetWindowPos(c.List, nullptr, c.Inset, now.Top, client.right - c.Inset, now.Height(), SWP_NOZORDER | SWP_NOACTIVATE);
        }
        g_classic.clear();
    }

    /// A window stopped showing anything (its parts went away, a full-screen program came): on a classic taskbar its room goes back.
    void Unplace(Widget& w)
    {
        if (!w.Ready) return;
        w.Ready = false;
        ClassicBar c;
        if (Classic(w.Taskbar, c)) PlaceClassic(w.Taskbar, c, MulDiv(Gap, static_cast<int>(w.Dpi), 96));
    }

    /// The drag ends without a drop: the capture was lost, the taskbars were made again, a full-screen program came.
    void ForgetDrag()
    {
        const bool captured = g_drag.Pressed, moved = g_drag.Moving;
        if (g_drag.Marker) DestroyWindow(g_drag.Marker);
        if (g_drag.MarkerDc) DeleteDC(g_drag.MarkerDc);
        if (g_drag.MarkerDib) DeleteObject(g_drag.MarkerDib);
        g_drag = {}; // before the release: WM_CAPTURECHANGED finds nothing pressed
        if (captured) ReleaseCapture();
        if (moved) SetCursor(LoadCursorW(nullptr, MAKEINTRESOURCEW(32512))); // IDC_ARROW: the move cursor would stay until the mouse moves
    }

    void CreateWidgets()
    {
        ForgetDrag();
        RestoreClassic();
        for (auto& w : g_widgets) if (w.Window && IsWindow(w.Window)) DestroyWindow(w.Window);
        for (auto& w : g_widgets) if (w.Dib) DeleteObject(w.Dib);
        g_widgets.clear();
        std::vector<HWND> bars;
        if (const auto main = FindWindowW(L"Shell_TrayWnd", nullptr)) bars.push_back(main);
        if (g_settings.AllMonitors)
            for (HWND h = nullptr; (h = FindWindowExW(nullptr, h, L"Shell_SecondaryTrayWnd", nullptr)) != nullptr;) bars.push_back(h);
        for (const auto bar : bars)
            for (const auto side : { Side::Right, Side::Left }) // the right one first: the left one is placed around it
            {
                Widget w;
                w.Taskbar = bar;
                w.Where = side;
                w.Main = bar == bars[0];
                // A child of the taskbar, made by this process: Explorer runs none of our code; layered for per-pixel transparency.
                w.Window = CreateWindowExW(WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_NOPARENTNOTIFY, BarClass, L"", WS_CHILD | WS_CLIPSIBLINGS, 0, 0, 1, 1, bar, nullptr, g_instance, nullptr);
                if (w.Window) g_widgets.push_back(std::move(w));
            }
    }

    // ---- drawing ----
    D2D1_COLOR_F Ink(float alpha = 1) { return g_light ? D2D1::ColorF(0, 0, 0, alpha) : D2D1::ColorF(1, 1, 1, alpha); }

    com_ptr<IDWriteTextFormat> Format(const std::wstring& family, float size)
    {
        com_ptr<IDWriteTextFormat> f;
        g_dw->CreateTextFormat(family.c_str(), nullptr, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"", f.put());
        if (f)
        {
            f->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
            f->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        }
        return f;
    }

    float TextWidth(IDWriteTextFormat* f, const std::wstring& text, float max = 4096)
    {
        com_ptr<IDWriteTextLayout> layout;
        DWRITE_TEXT_METRICS m{};
        if (!f || FAILED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), f, max, 100, layout.put())) || FAILED(layout->GetMetrics(&m))) return 0;
        return std::min(max, m.widthIncludingTrailingWhitespace);
    }

    const wchar_t* GlyphFor(Glyph kind)
    {
        switch (kind)
        {
        case Glyph::Mouse: return L"\uE962";
        case Glyph::Headset: return L"\uE7F6";
        case Glyph::Keyboard: return L"\uE765";
        case Glyph::Controller: return L"\uE7FC";
        default: return L"\uE83F";
        }
    }

    /// Whether this window shows a part: turned on, and on this window's side.
    bool Shows(const Widget& w, uint32_t part)
    {
        if (!(g_settings.Show & part)) return false;
        for (const auto& slot : g_layout) if (slot.Part == part) return slot.Where == w.Where;
        return false;
    }

    /// What the widget would show now, as one string: equal = nothing to draw again.
    std::wstring Describe(const MediaState& media, const Widget& w)
    {
        std::wstring s = std::to_wstring(w.Dpi) + L"|" + std::to_wstring(g_light) + std::to_wstring(g_settings.Backdrop) + L"|" + std::to_wstring(static_cast<int>(w.Hover)) + L"," + std::to_wstring(w.HoverId)
                         + L"|" + std::to_wstring(PackLayout(g_layout)) + L"," + std::to_wstring(g_drag.Moving ? g_drag.Part : 0);
        if (Shows(w, NowPlaying) && media.Present)
            s += L"|m" + media.Title + L"\x1F" + media.Artist + std::to_wstring(media.Playing) + std::to_wstring(media.CanPrevious) + std::to_wstring(media.CanToggle)
                 + std::to_wstring(media.CanNext) + std::to_wstring(media.Cover.size());
        if (Shows(w, Cpu)) s += L"|c" + std::to_wstring(g_cpu);
        if (Shows(w, Memory)) s += L"|r" + std::to_wstring(g_memory);
        if (Shows(w, Gpu)) s += L"|g" + std::to_wstring(g_engine.GpuLoad);
        if (Shows(w, Temperatures)) s += L"|t" + std::to_wstring(g_engine.CpuTemp) + L"," + std::to_wstring(g_engine.GpuTemp);
        if (Shows(w, Batteries))
            for (const auto& b : g_engine.Batteries)
                s += L"|b" + std::to_wstring(b.Id) + L"," + std::to_wstring(b.Percent) + std::to_wstring(b.Charging) + std::to_wstring(b.Asleep) + std::to_wstring(b.Low) + b.Name;
        return s;
    }

    bool Surface(Widget& w, SIZE size)
    {
        if (w.Dib && w.DibSize.cx == size.cx && w.DibSize.cy == size.cy) return true;
        BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), size.cx, -size.cy, 1, 32, BI_RGB } };
        void* bits = nullptr;
        const auto dib = CreateDIBSection(g_memDc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (!dib) return false;
        if (w.Dib) DeleteObject(w.Dib);
        w.Dib = dib; w.DibSize = size;
        return true;
    }

    /// What is around the widget on its taskbar, in the taskbar's coordinates.
    /// Split: left of it a dragged part goes to the left side. LeftStart: where the left side begins.
    struct Around { Box Bar, Tray, Tasks; bool Centred = true, Classic = false; std::vector<Box> Taken; int Gap = 0, Split = 0, LeftStart = 0; ClassicBar Buttons{}; };

    Around Look(const Widget& w)
    {
        Around a;
        RECT bar{};
        GetClientRect(w.Taskbar, &bar);
        a.Bar = { bar.left, bar.top, bar.right, bar.bottom };
        const auto trayWnd = FindWindowExW(w.Taskbar, nullptr, L"TrayNotifyWnd", nullptr);
        a.Tray = trayWnd ? ChildBox(w.Taskbar, trayWnd) : Box{ bar.right, bar.top, bar.right, bar.bottom };
        if (!w.Main)
            if (const auto clock = FindWindowExW(w.Taskbar, nullptr, L"ClockButton", nullptr)) a.Tray = ChildBox(w.Taskbar, clock);
        // The Start button and the running apps' buttons. Windows 11's taskbar draws them in XAML but keeps ReBarWindow32 (and the hidden
        // Start window) sized to where they are, left-aligned or centred (seen in the KOS-test VM on 26300); the classic taskbar stretches
        // ReBarWindow32 to the notification area, which leaves no room there (the widget isn't shown).
        a.Tasks = { bar.left, bar.top, bar.left, bar.bottom };
        bool found = false;
        auto take = [&](HWND child) {
            const auto b = ChildBox(w.Taskbar, child);
            if (b.Width() <= 0) return;
            a.Tasks = found ? Box{ std::min(a.Tasks.Left, b.Left), bar.top, std::max(a.Tasks.Right, b.Right), bar.bottom } : Box{ b.Left, bar.top, b.Right, bar.bottom };
            found = true;
        };
        if (const auto rebar = FindWindowExW(w.Taskbar, nullptr, L"ReBarWindow32", nullptr); rebar && IsWindowVisible(rebar)) take(rebar);
        if (const auto start = FindWindowExW(w.Taskbar, nullptr, L"Start", nullptr)) take(start);
        DWORD centredValue = 1, size = sizeof centredValue;
        RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"TaskbarAl", RRF_RT_REG_DWORD, nullptr, &centredValue, &size);
        a.Centred = centredValue != 0;
        if (a.Centred && !found) a.Tasks = { a.Bar.Width() / 2, bar.top, a.Bar.Width() / 2, bar.bottom }; // nothing to read: the middle
        // Other programs' windows on the taskbar (another widget): not ours, not Explorer's own.
        DWORD explorer = 0; GetWindowThreadProcessId(w.Taskbar, &explorer);
        for (HWND c = nullptr; (c = FindWindowExW(w.Taskbar, c, nullptr, nullptr)) != nullptr;)
        {
            DWORD pid = 0; GetWindowThreadProcessId(c, &pid);
            if (pid != explorer && pid != GetCurrentProcessId() && IsWindowVisible(c)) a.Taken.push_back(ChildBox(w.Taskbar, c));
        }
        a.Gap = MulDiv(Gap, static_cast<int>(w.Dpi), 96);
        a.Classic = Classic(w.Taskbar, a.Buttons);
        if (a.Classic)
        {
            POINT origin{};
            MapWindowPoints(a.Buttons.Rebar, w.Taskbar, &origin, 1);
            a.LeftStart = origin.x + a.Buttons.Inset + a.Gap;
            a.Split = (origin.x + a.Tray.Left) / 2;
        }
        else if (a.Centred) { a.LeftStart = a.Bar.Left + a.Gap; a.Split = (a.Tasks.Left + a.Tasks.Right) / 2; }
        else { a.LeftStart = a.Tasks.Right + a.Gap; a.Split = (a.Tasks.Right + a.Tray.Left) / 2; }
        return a;
    }

    void Place(Widget& w, int width, int height)
    {
        const auto a = Look(w);
        if (a.Classic) { PlaceClassic(w.Taskbar, a.Buttons, a.Gap); return; }
        // A second monitor's taskbar that isn't Windows 11's own (the classic one there has another structure): nothing is known
        // about where its buttons are, so it shows no widget.
        if (!w.Main && !FindWindowExW(w.Taskbar, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr)) { w.Hidden = true; ShowWindow(w.Window, SW_HIDE); return; }
        int x;
        if (w.Where == Side::Right) x = PlaceX(a.Bar, a.Tray, a.Tasks, a.Taken, width, KosBar::Place::NearTray, a.Centred, a.Gap);
        else
        {
            // The right side keeps its place; the left one gives way when both don't fit in the same free span.
            int rightX = NoRoom;
            for (const auto& o : g_widgets)
                if (o.Taskbar == w.Taskbar && o.Where == Side::Right && !o.Hidden && !o.Empty && IsWindowVisible(o.Window)) rightX = ChildBox(w.Taskbar, o.Window).Left;
            x = PlaceLeft(a.Bar, a.Tray, a.Tasks, a.Taken, width, a.Centred, a.Gap, rightX);
        }
        w.Hidden = x == NoRoom;
        if (w.Hidden) { ShowWindow(w.Window, SW_HIDE); return; }
        SetWindowPos(w.Window, HWND_TOP, x, a.Bar.Top + (a.Bar.Height() - height) / 2, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    /// An icon in the middle of its slot by its ink, not by the font's box (each glyph sits differently in its own: the mouse came out
    /// high and to the left). ink > 0: also sized until its larger side is that many DIPs, so every device looks the same size.
    void DrawIcon(const std::wstring& glyph, IDWriteTextFormat* font, float left, float width, float height, float ink, float scale, ID2D1Brush* brush)
    {
        constexpr float Room = 64;
        const DWRITE_TEXT_RANGE all{ 0, static_cast<UINT32>(glyph.size()) };
        com_ptr<IDWriteTextLayout> layout;
        if (FAILED(g_dw->CreateTextLayout(glyph.c_str(), all.length, font, Room, Room, layout.put()))) return;
        layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
        DWRITE_OVERHANG_METRICS over{}; // how far the ink goes past the layout's box on each side (negative: inside it)
        if (FAILED(layout->GetOverhangMetrics(&over))) return;
        float w = Room + over.left + over.right, h = Room + over.top + over.bottom;
        if (ink > 0 && w > 0 && h > 0)
        {
            layout->SetFontSize(std::clamp(font->GetFontSize() * ink / std::max(w, h), 8.0f, 18.0f), all);
            if (FAILED(layout->GetOverhangMetrics(&over))) return;
            w = Room + over.left + over.right; h = Room + over.top + over.bottom;
        }
        const auto snap = [scale](float v) { return std::round(v * scale) / scale; }; // whole pixels: the icon stays sharp
        g_rt->DrawTextLayout(D2D1::Point2F(snap(left + (width - w) / 2) + over.left, snap((height - h) / 2) + over.top), layout.get(), brush);
    }

    void Paint(Widget& w, const MediaState& media, bool force)
    {
        w.Dpi = GetDpiForWindow(w.Taskbar);
        if (!Showing(w)) { if (IsWindowVisible(w.Window)) ShowWindow(w.Window, SW_HIDE); w.Drawn.clear(); Unplace(w); return; }
        const auto described = Describe(media, w);
        if (!force && described == w.Drawn)
        {
            if (w.Empty) return; // none of this side's parts has anything to show
            // Nothing new to draw, but the apps' buttons and the other side move: the place is looked at again.
            if (!w.Hidden) { Place(w, w.Size.cx, w.Size.cy); if (!w.Hidden) return; }
        }
        const float scale = w.Dpi / 96.0f;
        RECT bar{};
        GetClientRect(w.Taskbar, &bar);
        const float height = std::max(24.0f, (bar.bottom - bar.top) / scale - 4);
        auto text = Format(g_textFont, 12), label = Format(g_textFont, 11), icons = Format(g_iconFont, 12);
        // Layout, in DIPs, left to right: this side's parts in the user's order. Before = extra room before a piece; Ink = an icon's size.
        struct Piece { Zone What; uint32_t Id, Part; std::wstring Text; IDWriteTextFormat* Font; float Width; D2D1_COLOR_F Color; bool Cover, Icon; float Before, Ink; };
        constexpr float PartGap = 8, ButtonsGap = 6, DeviceInk = 12;
        std::vector<Piece> pieces;
        auto value = [](const wchar_t* name, int v, const wchar_t* unit) { return v < 0 ? std::wstring() : std::wstring(name) + L" " + std::to_wstring(v) + unit; };
        auto reading = [&](uint32_t part, const std::wstring& line) {
            if (!line.empty()) pieces.push_back({ Zone::Readings, part, part, line, label.get(), TextWidth(label.get(), line), Ink(), false, false, 0, 0 });
        };
        for (const auto& slot : g_layout)
        {
            if (!Shows(w, slot.Part)) continue;
            const auto first = pieces.size();
            switch (slot.Part)
            {
            case NowPlaying:
                if (media.Present)
                {
                    if (!media.Cover.empty()) pieces.push_back({ Zone::Title, 0, NowPlaying, L"", nullptr, 22, Ink(), true, false, 0, 0 });
                    const auto title = TitleLine(media.Title, media.Artist);
                    pieces.push_back({ Zone::Title, 0, NowPlaying, title, text.get(), std::min<float>(TitleMaxDip, TextWidth(text.get(), title)), Ink(), false, false, 0, 0 });
                    pieces.push_back({ Zone::Previous, 0, NowPlaying, L"\uE892", icons.get(), 22, Ink(media.CanPrevious ? 1.0f : 0.35f), false, true, ButtonsGap, 0 });
                    pieces.push_back({ Zone::Toggle, 0, NowPlaying, media.Playing ? L"\uE769" : L"\uE768", icons.get(), 22, Ink(media.CanToggle ? 1.0f : 0.35f), false, true, 0, 0 });
                    pieces.push_back({ Zone::Next, 0, NowPlaying, L"\uE893", icons.get(), 22, Ink(media.CanNext ? 1.0f : 0.35f), false, true, 0, 0 });
                }
                break;
            case Cpu: reading(Cpu, value(L"CPU", g_cpu, L"%")); break;
            case Memory: reading(Memory, value(L"RAM", g_memory, L"%")); break;
            case Gpu: reading(Gpu, value(L"GPU", g_engine.GpuLoad, L"%")); break;
            case Temperatures:
            {
                const auto cpu = value(L"CPU", g_engine.CpuTemp, L"\u00B0"), gpu = value(L"GPU", g_engine.GpuTemp, L"\u00B0");
                reading(Temperatures, cpu + (cpu.empty() || gpu.empty() ? L"" : L"  ") + gpu);
                break;
            }
            case Batteries:
                for (const auto& b : g_engine.Batteries)
                {
                    // Red is the only colour: at or under the device's warning level. Asleep = dimmed. Charging = a bolt after the level.
                    const auto color = b.Low && !b.Charging ? D2D1::ColorF(0.93f, 0.26f, 0.26f, 1) : Ink(b.Asleep ? 0.4f : 1.0f);
                    pieces.push_back({ Zone::Battery, b.Id, Batteries, GlyphFor(b.Kind), icons.get(), 18, color, false, true, pieces.size() > first ? 4.0f : 0.0f, DeviceInk });
                    const auto level = std::to_wstring(b.Percent) + L"%" + (b.Charging ? L"\u26A1" : L"");
                    pieces.push_back({ Zone::Battery, b.Id, Batteries, level, label.get(), TextWidth(label.get(), level), color, false, false, 0, 0 });
                }
                break;
            }
            if (pieces.size() > first && first > 0) pieces[first].Before += PartGap;
            if (g_drag.Moving && g_drag.Part == slot.Part)
                for (auto i = first; i < pieces.size(); i++) pieces[i].Color.a *= 0.35f; // the part being dragged
        }
        w.Hits.clear();
        w.Spans.clear();
        w.Empty = pieces.empty();
        if (w.Empty) { ShowWindow(w.Window, SW_HIDE); w.Drawn = described; Unplace(w); return; }
        float width = 8;
        for (const auto& p : pieces) width += p.Before + p.Width + 4;
        width += 4;
        const SIZE px{ static_cast<LONG>(std::ceil(width * scale)), static_cast<LONG>(std::ceil(height * scale)) };
        if (!Surface(w, px)) return;
        SelectObject(g_memDc, w.Dib);
        RECT all{ 0, 0, px.cx, px.cy };
        if (FAILED(g_rt->BindDC(g_memDc, &all))) return;
        g_rt->SetDpi(static_cast<float>(w.Dpi), static_cast<float>(w.Dpi));
        com_ptr<ID2D1SolidColorBrush> brush;
        g_rt->BeginDraw();
        // Alpha 1/255 everywhere: invisible, yet the whole widget takes the clicks (a fully clear pixel lets them through to the taskbar).
        g_rt->Clear(D2D1::ColorF(0, 0, 0, 1.0f / 255));
        g_rt->CreateSolidColorBrush(Ink(), brush.put());
        if (g_settings.Backdrop)
        {
            brush->SetColor(g_light ? D2D1::ColorF(1, 1, 1, 0.75f) : D2D1::ColorF(0.08f, 0.08f, 0.08f, 0.75f));
            g_rt->FillRoundedRectangle(D2D1::RoundedRect(D2D1::RectF(0.5f, 2, width - 0.5f, height - 2), 7, 7), brush.get());
        }
        float x = 8;
        for (const auto& p : pieces)
        {
            x += p.Before;
            const auto box = D2D1::RectF(x - 2, 2, x + p.Width + 2, height - 2);
            if (w.Hover == p.What && w.HoverId == p.Id && p.What != Zone::None)
            {
                brush->SetColor(Ink(0.12f));
                g_rt->FillRoundedRectangle(D2D1::RoundedRect(box, 7, 7), brush.get());
            }
            brush->SetColor(p.Color);
            if (p.Cover)
            {
                com_ptr<ID2D1Bitmap> bitmap;
                if (SUCCEEDED(g_rt->CreateBitmap(D2D1::SizeU(32, 32), media.Cover.data(), 32 * 4, D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED)), bitmap.put())))
                    g_rt->DrawBitmap(bitmap.get(), D2D1::RectF(x, height / 2 - 10, x + 20, height / 2 + 10), p.Color.a);
            }
            else if (p.Icon) DrawIcon(p.Text, p.Font, x, p.Width, height, p.Ink, scale, brush.get());
            else if (p.Font)
            {
                com_ptr<IDWriteTextLayout> layout;
                if (SUCCEEDED(g_dw->CreateTextLayout(p.Text.c_str(), static_cast<UINT32>(p.Text.size()), p.Font, p.Width, height, layout.put())))
                {
                    // One line that ends in an ellipsis when it doesn't fit; never wraps.
                    com_ptr<IDWriteInlineObject> ellipsis;
                    g_dw->CreateEllipsisTrimmingSign(p.Font, ellipsis.put());
                    const DWRITE_TRIMMING trimming{ DWRITE_TRIMMING_GRANULARITY_CHARACTER, 0, 0 };
                    layout->SetTrimming(&trimming, ellipsis.get());
                    g_rt->DrawTextLayout(D2D1::Point2F(x, 0), layout.get(), brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP);
                }
            }
            if (p.What != Zone::None) w.Hits.push_back({ p.What, box, p.Id, p.Part });
            if (w.Spans.empty() || w.Spans.back().Part != p.Part) w.Spans.push_back({ p.Part, box.left, box.right });
            else w.Spans.back().Right = box.right;
            x += p.Width + 4;
        }
        if (FAILED(g_rt->EndDraw())) { g_rt = nullptr; return; }
        w.Size = px;
        w.Ready = true;
        Place(w, px.cx, px.cy);
        if (w.Hidden) return;
        POINT src{};
        BLENDFUNCTION blend{ AC_SRC_OVER, 0, 255, AC_SRC_ALPHA };
        UpdateLayeredWindow(w.Window, nullptr, nullptr, const_cast<SIZE*>(&px), g_memDc, &src, 0, &blend, ULW_ALPHA);
        w.Drawn = described;
    }

    bool EnsureTarget()
    {
        if (g_rt) return true;
        const auto props = D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_DEFAULT, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
        if (FAILED(g_d2d->CreateDCRenderTarget(&props, g_rt.put()))) return false;
        g_rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        return true;
    }

    void PaintAll(bool force = false)
    {
        // A drawing moves windows on Explorer's taskbar, and a message sent meanwhile (the capture lost, a click from another
        // program) may ask for a drawing too: that one runs when this one ends, once, never inside it (they share the bitmap).
        static bool painting, again, againForce;
        if (painting) { again = true; againForce |= force; return; }
        painting = true;
        for (bool first = true; first || again; first = false)
        {
            const bool all = (first && force) || againForce;
            again = againForce = false;
            if (!EnsureTarget()) break;
            MediaState media;
            { std::lock_guard lock(g_mediaLock); media = g_media; }
            for (auto& w : g_widgets) Paint(w, media, all);
        }
        painting = again = againForce = false;
    }

    /// The 1 s tick runs only while something on screen changes by itself (CPU, memory, the engine's part) and a taskbar shows.
    void Schedule()
    {
        const bool readings = g_settings.Show & (Cpu | Memory | Gpu | Temperatures | Batteries);
        const bool anyShowing = std::any_of(g_widgets.begin(), g_widgets.end(), [](const Widget& w) { return Showing(w); });
        if (readings && anyShowing) SetTimer(g_host, TickTimer, 1000, nullptr);
        else KillTimer(g_host, TickTimer);
    }

    void Open(const std::wstring& arguments)
    {
        // KOS Toolbox, installed beside the engine's folder (KOS\engine\KosBar.exe → KOS\toolbox\KosToolbox.exe); it elevates itself when needed.
        wchar_t self[MAX_PATH];
        if (!GetModuleFileNameW(nullptr, self, MAX_PATH)) return;
        std::wstring path(self);
        path = path.substr(0, path.find_last_of(L'\\'));
        path = path.substr(0, path.find_last_of(L'\\')) + L"\\toolbox\\KosToolbox.exe";
        SHELLEXECUTEINFOW run{ sizeof run };
        run.fMask = SEE_MASK_FLAG_NO_UI; // no "Windows cannot find" box: without the Toolbox a click does nothing
        run.lpFile = path.c_str();
        run.lpParameters = arguments.c_str();
        run.nShow = SW_SHOWNORMAL;
        ShellExecuteExW(&run);
    }

    /// The program that is playing: its window comes forward, else it is opened by its app id.
    void ShowPlayer(const std::wstring& app)
    {
        if (app.empty()) return;
        HWND found = nullptr;
        std::pair<const std::wstring*, HWND*> search(&app, &found);
        EnumWindows([](HWND h, LPARAM p) -> BOOL {
            auto& [want, out] = *reinterpret_cast<std::pair<const std::wstring*, HWND*>*>(p);
            if (!IsWindowVisible(h) || GetWindow(h, GW_OWNER)) return TRUE;
            DWORD pid = 0; GetWindowThreadProcessId(h, &pid);
            if (const auto process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid))
            {
                wchar_t image[MAX_PATH]; DWORD size = MAX_PATH;
                const bool ok = QueryFullProcessImageNameW(process, 0, image, &size);
                CloseHandle(process);
                if (ok)
                {
                    std::wstring name(image);
                    name = name.substr(name.find_last_of(L'\\') + 1);
                    if (_wcsicmp(name.c_str(), want->c_str()) == 0) { *out = h; return FALSE; }
                }
            }
            return TRUE;
        }, reinterpret_cast<LPARAM>(&search));
        if (found)
        {
            if (IsIconic(found)) ShowWindow(found, SW_RESTORE);
            SetForegroundWindow(found);
            return;
        }
        if (!PackagedAppId(app)) return;
        const auto target = L"shell:AppsFolder\\" + app;
        SHELLEXECUTEINFOW run{ sizeof run };
        run.fMask = SEE_MASK_FLAG_NO_UI; // an app id that names nothing opens nothing, without a box
        run.lpFile = target.c_str();
        run.nShow = SW_SHOWNORMAL;
        ShellExecuteExW(&run);
    }

    Widget* Find(HWND h)
    {
        for (auto& w : g_widgets) if (w.Window == h) return &w;
        return nullptr;
    }

    const Hit* HitAt(const Widget& w, LPARAM l)
    {
        const float scale = w.Dpi / 96.0f;
        const float x = GET_X_LPARAM(l) / scale, y = GET_Y_LPARAM(l) / scale;
        for (const auto& h : w.Hits)
            if (x >= h.Box.left && x < h.Box.right && y >= h.Box.top && y < h.Box.bottom) return &h;
        return nullptr;
    }

    /// Every part a taskbar shows, in its coordinates (each side in the order shown).
    std::vector<PartBox> Shown(HWND taskbar)
    {
        std::vector<PartBox> shown;
        for (const auto& w : g_widgets)
        {
            if (w.Taskbar != taskbar || w.Hidden || w.Empty || !IsWindowVisible(w.Window)) continue;
            const auto box = ChildBox(taskbar, w.Window);
            const float scale = w.Dpi / 96.0f;
            for (const auto& s : w.Spans) shown.push_back({ s.Part, w.Where, box.Left + static_cast<int>(s.Left * scale), box.Left + static_cast<int>(s.Right * scale) });
        }
        return shown;
    }

    /// The drop marker: a thin bar where the part would go. A window of its own on the taskbar, so it also shows on a side that has
    /// no part yet. Made at the first move of a drag, gone with the drag.
    void MoveMarker(const Widget& w, int x)
    {
        const int width = std::max(2, MulDiv(3, static_cast<int>(w.Dpi), 96)), height = std::max(8, static_cast<int>(w.Size.cy) - MulDiv(8, static_cast<int>(w.Dpi), 96));
        if (!g_drag.Marker)
        {
            g_drag.Marker = CreateWindowExW(WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_NOPARENTNOTIFY | WS_EX_TRANSPARENT, BarClass, L"", WS_CHILD, 0, 0, 1, 1, w.Taskbar, nullptr, g_instance, nullptr);
            g_drag.MarkerDc = CreateCompatibleDC(nullptr);
            BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), width, -height, 1, 32, BI_RGB } };
            void* bits = nullptr;
            if (g_drag.MarkerDc) g_drag.MarkerDib = CreateDIBSection(g_drag.MarkerDc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
            if (!g_drag.Marker || !g_drag.MarkerDib) return;
            std::fill_n(static_cast<uint32_t*>(bits), width * height, g_light ? 0xFF000000u : 0xFFFFFFFFu);
            SelectObject(g_drag.MarkerDc, g_drag.MarkerDib);
            SIZE size{ width, height };
            POINT src{};
            BLENDFUNCTION blend{ AC_SRC_OVER, 0, 255, AC_SRC_ALPHA };
            UpdateLayeredWindow(g_drag.Marker, nullptr, nullptr, &size, g_drag.MarkerDc, &src, 0, &blend, ULW_ALPHA);
        }
        if (!g_drag.MarkerDib) return;
        RECT bar{};
        GetClientRect(w.Taskbar, &bar);
        SetWindowPos(g_drag.Marker, HWND_TOP, x - width / 2, bar.top + (bar.bottom - bar.top - height) / 2, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    /// The mouse moved with a part held: where it would be dropped now, and the marker goes there. The drag stays on the taskbar it began on.
    void DragTo(const Widget& w, POINT screen)
    {
        ScreenToClient(w.Taskbar, &screen);
        const auto a = Look(w);
        const auto shown = Shown(w.Taskbar);
        g_drag.To = DropAt(screen.x, a.Split, shown, g_drag.Part);
        // The marker: before the part it would go before, else after that side's last part, else where that side begins.
        int x = g_drag.To.Where == Side::Left ? a.LeftStart : a.Tray.Left - a.Gap;
        for (const auto& b : shown)
        {
            if (b.Where != g_drag.To.Where || b.Part == g_drag.Part) continue;
            if (b.Part == g_drag.To.Before) { x = b.Left - a.Gap / 2; break; }
            x = b.Right + a.Gap / 2;
        }
        MoveMarker(w, x);
    }

    /// The part goes where the marker is. The new order is kept under "Layout" (HKCU, this user's own key), only when it changed:
    /// the write wakes WatchSettings.
    bool KeepLayout(const Layout& next)
    {
        const DWORD packed = PackLayout(next);
        if (packed == PackLayout(g_layout)) return false;
        // Not kept (the registry refused): the order stays as it was, so what shows is always what the next start shows.
        if (RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"Layout", REG_DWORD, &packed, sizeof packed) != ERROR_SUCCESS) return false;
        g_layout = next;
        return true;
    }

    bool DropPart() { return KeepLayout(MovePart(g_layout, g_drag.Part, g_drag.To.Where, g_drag.To.Before)); }

    LRESULT CALLBACK BarProc(HWND h, UINT m, WPARAM wp, LPARAM lp)
    {
        const Busy busy;
        auto* w = Find(h);
        switch (m)
        {
        case WM_MOUSEACTIVATE: return MA_NOACTIVATE;
        case WM_LBUTTONDOWN:
            if (w)
            {
                // Between a part's pieces (two devices, the music buttons) nothing is clicked, but the part is held there too.
                const auto* hit = HitAt(*w, lp);
                const float x = GET_X_LPARAM(lp) * 96.0f / w->Dpi;
                const auto span = std::find_if(w->Spans.begin(), w->Spans.end(), [&](const Span& s) { return x >= s.Left && x < s.Right; });
                if (hit || span != w->Spans.end())
                {
                    ForgetDrag();
                    g_drag.Pressed = true;
                    g_drag.From = h;
                    g_drag.Start = { GET_X_LPARAM(lp), GET_Y_LPARAM(lp) };
                    g_drag.What = hit ? hit->What : Zone::None; g_drag.Id = hit ? hit->Id : 0; g_drag.Part = hit ? hit->Part : span->Part;
                    SetCapture(h); // until the release: the part can be dragged anywhere on the taskbar
                }
            }
            return 0;
        case WM_MOUSEMOVE:
            if (w && g_drag.Pressed && g_drag.From == h)
            {
                if (GetAsyncKeyState(VK_ESCAPE) < 0) { ForgetDrag(); PaintAll(); return 0; } // Esc: nothing moves
                const POINT p{ GET_X_LPARAM(lp), GET_Y_LPARAM(lp) };
                // A press that moves past Windows' drag distance is a drag; under it, the release is a click as before.
                const bool began = !g_drag.Moving && (std::abs(p.x - g_drag.Start.x) > GetSystemMetricsForDpi(SM_CXDRAG, w->Dpi) || std::abs(p.y - g_drag.Start.y) > GetSystemMetricsForDpi(SM_CYDRAG, w->Dpi));
                if (began) { g_drag.Moving = true; w->Hover = Zone::None; w->HoverId = 0; }
                if (g_drag.Moving)
                {
                    POINT screen = p;
                    ClientToScreen(h, &screen);
                    DragTo(*w, screen);
                    if (!g_drag.Pressed) { ForgetDrag(); PaintAll(); return 0; } // the drag ended inside that call (a message sent meanwhile): no marker stays
                    SetCursor(LoadCursorW(nullptr, MAKEINTRESOURCEW(32646))); // IDC_SIZEALL
                    if (began) PaintAll(); // the held part dims
                }
                return 0;
            }
            if (w)
            {
                const auto* hit = HitAt(*w, lp);
                const auto zone = hit ? hit->What : Zone::None;
                const auto id = hit ? hit->Id : 0;
                if (zone != w->Hover || id != w->HoverId) { w->Hover = zone; w->HoverId = id; PaintAll(); }
                TRACKMOUSEEVENT t{ sizeof t, TME_LEAVE, h, 0 };
                TrackMouseEvent(&t);
            }
            return 0;
        case WM_MOUSELEAVE:
            if (w && w->Hover != Zone::None) { w->Hover = Zone::None; w->HoverId = 0; PaintAll(); }
            return 0;
        case WM_CAPTURECHANGED:
            if (g_drag.Pressed && g_drag.From == h) { ForgetDrag(); PaintAll(); } // another window took the mouse: nothing moves
            return 0;
        case WM_LBUTTONUP:
            if (w && g_drag.Pressed && g_drag.From == h)
            {
                const bool moved = g_drag.Moving;
                const auto what = g_drag.What;
                const auto id = g_drag.Id;
                const auto side = g_drag.To.Where;
                const auto was = g_layout;
                const bool dropped = moved && GetAsyncKeyState(VK_ESCAPE) >= 0 && DropPart();
                ForgetDrag();
                if (moved) // a drag never clicks
                {
                    PaintAll(true);
                    // No room for that side with the part on it: the whole side would vanish, the part with it, and nothing would be
                    // left to drag back. The part returns to where it was.
                    if (dropped && std::any_of(g_widgets.begin(), g_widgets.end(), [&](const Widget& o) { return o.Taskbar == w->Taskbar && o.Where == side && o.Hidden; }))
                    {
                        KeepLayout(was);
                        PaintAll(true);
                    }
                    return 0;
                }
                const auto* hit = HitAt(*w, lp);
                if (!hit || hit->What != what || hit->Id != id) return 0; // released on something else: not a click
                PostMessageW(g_host, WmClick, static_cast<WPARAM>(hit->What), 0); // what it does runs in HostProc, outside the guard
            }
            return 0;
        case WM_NCHITTEST: return HTCLIENT;
        }
        return DefWindowProcW(h, m, wp, lp);
    }

    LRESULT CALLBACK HostProc(HWND h, UINT m, WPARAM wp, LPARAM lp)
    {
        if (m == WmClick) // a click on the bar. Before the guard below: opening a program may wait with messages running
        {
            MediaState media;
            { std::lock_guard lock(g_mediaLock); media = g_media; }
            switch (static_cast<Zone>(wp))
            {
            case Zone::Previous: if (media.CanPrevious) Command(Zone::Previous); break;
            case Zone::Toggle: if (media.CanToggle) Command(Zone::Toggle); break;
            case Zone::Next: if (media.CanNext) Command(Zone::Next); break;
            case Zone::Title: ShowPlayer(media.App); break;
            case Zone::Readings: Open(L"--page home"); break;
            case Zone::Battery: Open(L"--page peripherals"); break;
            default: break;
            }
            return 0;
        }
        if (g_busy > 0) // arrived in the middle of a drawing or a drag step: after it
        {
            if (m == WM_TIMER) return 0; // the next tick comes anyway
            // These three carry pointers that end with the message, so they can't be posted: WmSettings does what they do.
            if (m == WM_SETTINGCHANGE || m == WM_DISPLAYCHANGE || m == WM_DPICHANGED) { PostMessageW(h, WmSettings, 0, 0); return 0; }
            if ((m == g_taskbarCreated && g_taskbarCreated != 0) || m == WmMedia || m == WmSettings || m == ChannelMessage) { PostMessageW(h, m, wp, lp); return 0; }
        }
        const Busy busy;
        if (m == g_taskbarCreated && g_taskbarCreated != 0) { CreateWidgets(); PaintAll(true); Schedule(); return 0; } // Explorer restarted: back on the new taskbars
        switch (m)
        {
        case WM_TIMER:
            ReadCpuMemory();
            ReadEngine();
            PaintAll();
            Schedule();
            return 0;
        case WmMedia: PaintAll(); return 0;
        case WmSettings:
        {
            const bool all = g_settings.AllMonitors;
            LoadSettings();
            if (all != g_settings.AllMonitors) CreateWidgets();
            ReadCpuMemory();
            PaintAll(true);
            Schedule();
            return 0;
        }
        case WM_SETTINGCHANGE:
        case WM_DISPLAYCHANGE:
        case WM_DPICHANGED:
            LoadSettings();
            PaintAll(true);
            return 0;
        case ChannelMessage:
            if (wp == ChannelCookie && lp != 0) TakeChannel(reinterpret_cast<HANDLE>(lp));
            ReadEngine();
            PaintAll();
            Schedule();
            return 0;
        case WM_CLOSE: DestroyWindow(h); return 0;
        case WM_DESTROY: PostQuitMessage(0); return 0;
        }
        return DefWindowProcW(h, m, wp, lp);
    }

    void CALLBACK OnForeground(HWINEVENTHOOK, DWORD, HWND, LONG, LONG, DWORD, DWORD)
    {
        if (g_busy > 0) return; // in the middle of a drawing: the next tick or event sees it
        const Busy busy;
        // A full-screen program came or went: the widget on that monitor stops or comes back, and the tick follows.
        if (g_drag.Pressed)
            if (const auto* from = Find(g_drag.From); !from || !Showing(*from)) ForgetDrag(); // its taskbar is covered: nothing moves
        PaintAll();
        Schedule();
    }

    bool HasFont(const wchar_t* family)
    {
        com_ptr<IDWriteFontCollection> fonts;
        UINT32 index = 0; BOOL exists = FALSE;
        return SUCCEEDED(g_dw->GetSystemFontCollection(fonts.put())) && SUCCEEDED(fonts->FindFamilyName(family, &index, &exists)) && exists;
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int)
{
    g_instance = instance;
    const auto single = CreateMutexW(nullptr, TRUE, L"Local\\KosBar.Instance");
    if (!single || GetLastError() == ERROR_ALREADY_EXISTS) return 0;
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 1;
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, g_d2d.put())) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(g_dw.put())))) return 1;
    if (!HasFont(g_textFont.c_str())) g_textFont = L"Segoe UI";
    if (!HasFont(g_iconFont.c_str())) g_iconFont = L"Segoe MDL2 Assets";
    g_memDc = CreateCompatibleDC(nullptr);
    LoadSettings();
    g_taskbarCreated = RegisterWindowMessageW(L"TaskbarCreated");
    WNDCLASSW host{ 0, HostProc, 0, 0, instance, nullptr, nullptr, nullptr, nullptr, HostClass };
    WNDCLASSW bar{ 0, BarProc, 0, 0, instance, nullptr, LoadCursorW(nullptr, MAKEINTRESOURCEW(32512)), nullptr, nullptr, BarClass };
    RegisterClassW(&host);
    RegisterClassW(&bar);
    // A hidden top-level window (a message-only one gets no broadcast): TaskbarCreated, settings and the engine's channel come here.
    g_host = CreateWindowExW(WS_EX_TOOLWINDOW, HostClass, L"KOS Bar", WS_POPUP, 0, 0, 0, 0, nullptr, nullptr, instance, nullptr);
    if (!g_host) return 1;
    std::thread(WatchSettings).detach();
    std::thread(MediaThread).detach();
    SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, nullptr, OnForeground, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
    {
        const Busy busy; // a TaskbarCreated sent during the first drawing waits for it
        CreateWidgets();
        ReadCpuMemory();
        PaintAll(true);
        Schedule();
    }
    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    const Busy busy; // closing: nothing sent meanwhile makes the windows again
    RestoreClassic();
    for (auto& w : g_widgets) if (w.Window && IsWindow(w.Window)) DestroyWindow(w.Window);
    return 0;
}
