// KOS Bar: a label widget on the taskbar (Phase 19). A separate program, started by KOS Engine only while the widget is on: nothing is
// injected into Explorer. On each taskbar (or only the main one) it puts child windows of its own, transparent and drawn by itself,
// one per part: what is playing (Windows' media session, with previous / play-pause / next), CPU and memory (read here), and what
// only the engine knows (GPU, temperatures, device batteries) from a read-only block the engine hands it. Each part stays where
// the user drags it on the taskbar (PlaceAll), never over the taskbar's own buttons.
// It runs as the user at Explorer's own level (an administrator's only with UAC off) and never sends anything to the engine. If it ends, its windows go with it; the engine
// starts it again later. Its window thread never waits on anything slow: the media session lives on its own thread.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <d2d1.h>
#include <dwrite.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <propsys.h>
#include <appmodel.h>
#include <shcore.h>
#include <wincodec.h>
#include <oleacc.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>
#include <tuple>
#include <vector>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Media.Control.h>
#include <winrt/Windows.Storage.Streams.h>
#include "BarCore.h"
#include "BarDraw.h"

using winrt::com_ptr;
using namespace KosBar;
namespace Media = winrt::Windows::Media::Control;

namespace
{
    constexpr wchar_t HostClass[] = L"KosBar.Host", BarClass[] = L"KosBar.Widget";
    constexpr wchar_t SettingsKey[] = L"Software\\TheKOS\\Bar";
    constexpr UINT WmMedia = WM_APP + 1, WmSettings = WM_APP + 2, WmClick = WM_APP + 3;
    constexpr UINT_PTR TickTimer = 1;
    constexpr int TitleMaxDip = 220, Gap = 6, Between = 2; // Between: the least room between two parts, in DIPs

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

    // ---- one window per part on each taskbar: the user leaves each part where they want it ----
    enum class Zone { None, Previous, Toggle, Next, Title, Readings, Battery };
    struct Hit { Zone What; D2D1_RECT_F Box; uint32_t Id; };
    struct Widget
    {
        HWND Taskbar = nullptr, Window = nullptr;
        uint32_t Part = 0;
        bool Main = false, Hidden = false, Empty = false;
        bool Ready = false; // it has a picture to show now (it gets a place)
        bool Fresh = false; // its picture was drawn and isn't on the window yet
        UINT Dpi = 96;
        SIZE Size{};
        HBITMAP Dib = nullptr;
        SIZE DibSize{};
        std::vector<Hit> Hits;
        Zone Hover = Zone::None;
        uint32_t HoverId = 0;
        std::wstring Drawn; // what the last picture showed: nothing changed = no new picture
    };
    std::vector<Widget> g_widgets;
    Layout g_layout;
    Spot g_spots[PartCount]; // by the part's number - 1: where the user left it, or its end on Layout's side

    Spot& SpotOf(uint32_t part)
    {
        int i = 0;
        while (i < PartCount - 1 && (1u << i) != part) i++;
        return g_spots[i];
    }

    // ---- dragging a part anywhere on its taskbar (the mouse is captured from the press to the release) ----
    struct Drag
    {
        bool Pressed = false, Moving = false;
        HWND From = nullptr, Taskbar = nullptr; // the part's window, and its taskbar (the drag stays on it)
        POINT Start{};          // where the part was pressed, in its window
        Zone What = Zone::None; // what was pressed: a release on the same piece without a drag is a click
        uint32_t Id = 0;
        int X = 0;              // while it moves: where the part's left edge is wanted, in its taskbar's coordinates
        int Held = 0;           // where its left edge is (BarCore's DragStep from X: never over another part)
        bool Fresh = false;     // the mouse moved since the last step (a drawing without a move takes no step)
        int Speed = 0, SpeedX = 0; // the mouse's speed (pixels a second) and where it was at SpeedAt (GetMessageTime)
        LONG SpeedAt = 0;
        std::vector<std::pair<HWND, int>> Before; // the left edge of every part that taskbar showed when the drag began
        std::vector<std::pair<HWND, int>> Traded; // the parts that traded places with it, and their left edge now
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

    /// "Spot1" ... "Spot6", by the part's number as in "Layout".
    std::wstring SpotName(uint32_t part)
    {
        int number = 1;
        while (number < PartCount && (1u << (number - 1)) != part) number++;
        return L"Spot" + std::to_wstring(number);
    }

    void LoadSettings()
    {
        g_settings = ReadSettings(ReadDword(L"Parts"), ReadDword(L"AllMonitors"), ReadDword(L"Place"), ReadDword(L"Backdrop"), ReadDword(L"CpuDrawing"));
        g_layout = ReadLayout(ReadDword(L"Layout"), g_settings.Where == Place::LeftEdge);
        for (const auto& slot : g_layout)
            if (!ReadSpot(ReadDword(SpotName(slot.Part).c_str()), SpotOf(slot.Part))) SpotOf(slot.Part) = { slot.Where, 0 };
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
    // one window of Explorer's (SetWindowPos from here; nothing runs inside Explorer) to the widest stretch its parts leave free
    // (BarCore's ArrangeClassic), and puts its own windows in the room. Explorer lays the band out again by itself (a tray icon comes, the resolution changes): every look puts the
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

    /// ExplorerPatcher's taskbar with centred icons ("OldTaskbarAl", any value but 0): the buttons are centred on the taskbar,
    /// not in their window, so a narrowed window cuts them off instead of moving them.
    bool CentredClassic()
    {
        DWORD centred = 0, size = sizeof centred;
        return RegGetValueW(HKEY_CURRENT_USER, L"Software\\ExplorerPatcher", L"OldTaskbarAl", RRF_RT_REG_DWORD, nullptr, &centred, &size) == ERROR_SUCCESS && centred != 0;
    }

    /// Where the apps' buttons are on a classic taskbar, in the taskbar's coordinates: from the first one shown to the last (an
    /// empty box with none). The buttons' list says so itself (MSAA: the buttons are its children, in their order; a group's own
    /// entry is invisible and has no place, and the list ends with an empty slot). A few calls into Explorer, under a millisecond each in the VM; a drag looks at every
    /// move of the mouse, so an answer is kept for half a second. False when the list doesn't say.
    bool ClassicButtons(HWND taskbar, HWND buttons, Box& out)
    {
        static HWND asked;
        static ULONGLONG when;
        static Box last;
        static bool said, asking;
        const auto now = GetTickCount64();
        // The calls below wait for Explorer and let messages sent to this thread in meanwhile (a drag that loses the mouse looks
        // at the taskbar again): that look gets the answer before this one.
        if (!asking && (asked != buttons || now - when >= 500))
        {
            asking = true;
            Box box;
            bool answered = false;
            winrt::com_ptr<IAccessible> list;
            long count = 0;
            DWORD explorer = 0, owner = 0;
            const auto window = FindWindowExW(buttons, nullptr, L"MSTaskListWClass", nullptr);
            // Only Explorer's own list is asked: another program's window with that class name would have this thread call into it.
            if (window && GetWindowThreadProcessId(taskbar, &explorer) && GetWindowThreadProcessId(window, &owner) && owner == explorer
                && SUCCEEDED(AccessibleObjectFromWindow(window, static_cast<DWORD>(OBJID_CLIENT), IID_IAccessible, list.put_void())) && list && SUCCEEDED(list->get_accChildCount(&count)))
            {
                count = std::min(count, 1024L); // what another process says: never a long walk
                const auto place = [&](long child, RECT& r) {
                    VARIANT id{}, state{}, role{};
                    id.vt = VT_I4; id.lVal = child;
                    long left = 0, top = 0, width = 0, height = 0;
                    Box box;
                    const bool shown = SUCCEEDED(list->get_accState(id, &state)) && state.vt == VT_I4 && SUCCEEDED(list->get_accRole(id, &role)) && role.vt == VT_I4
                                       && list->accLocation(&left, &top, &width, &height, id) == S_OK && ShownButton(state.lVal, role.lVal, left, top, width, height, box);
                    VariantClear(&state); // either may come back as text
                    VariantClear(&role);
                    if (shown) r = { box.Left, box.Top, box.Right, box.Bottom };
                    return shown;
                };
                RECT ends[2]{};
                long first = 1, final = count;
                while (first <= count && !place(first, ends[0])) first++;
                while (final > first && !place(final, ends[1])) final--;
                answered = true;
                if (first <= count)
                {
                    if (final <= first) ends[1] = ends[0];
                    MapWindowPoints(nullptr, taskbar, reinterpret_cast<POINT*>(ends), 4);
                    box = { std::min(ends[0].left, ends[1].left), ends[0].top, std::max(ends[0].right, ends[1].right), ends[0].bottom };
                }
            }
            asked = buttons; when = now; last = box; said = answered; asking = false;
        }
        out = last;
        return said;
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

    /// The drag ends without a drop (the capture was lost, the taskbars were made again, a full-screen program came), or after it:
    /// the next drawing puts every part back where it is kept.
    void ForgetDrag()
    {
        const bool captured = g_drag.Pressed, moved = g_drag.Moving;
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
            for (const auto& slot : g_layout) // every part has its window, shown only while it has something to show
            {
                Widget w;
                w.Taskbar = bar;
                w.Part = slot.Part;
                w.Main = bar == bars[0];
                // A child of the taskbar, made by this process: Explorer runs none of our code; layered for per-pixel transparency.
                w.Window = CreateWindowExW(WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_NOPARENTNOTIFY, BarClass, L"", WS_CHILD | WS_CLIPSIBLINGS, 0, 0, 1, 1, bar, nullptr, g_instance, nullptr);
                if (w.Window) g_widgets.push_back(std::move(w));
            }
    }

    // ---- drawing ----
    D2D1_COLOR_F Ink(float alpha = 1) { return g_light ? D2D1::ColorF(0, 0, 0, alpha) : D2D1::ColorF(1, 1, 1, alpha); }

    com_ptr<IDWriteTextFormat> Format(const std::wstring& family, float size) { return KosBar::Format(g_dw.get(), family, size); }

    float TextWidth(IDWriteTextFormat* f, const std::wstring& text, float max = 4096) { return KosBar::TextWidth(g_dw.get(), f, text, max); }

    /// Whether this window shows a part: it is this window's, and turned on.
    bool Shows(const Widget& w, uint32_t part) { return w.Part == part && (g_settings.Show & part); }

    /// What the widget would show now, as one string: equal = nothing to draw again.
    std::wstring Describe(const MediaState& media, const Widget& w)
    {
        std::wstring s = std::to_wstring(w.Dpi) + L"|" + std::to_wstring(g_light) + std::to_wstring(g_settings.Backdrop) + L"|" + std::to_wstring(static_cast<int>(w.Hover)) + L"," + std::to_wstring(w.HoverId)
                         + L"|" + std::to_wstring(g_drag.Moving && g_drag.From == w.Window);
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

    /// What is around the parts on their taskbar, in the taskbar's coordinates. Lo..Hi: the run the parts may use (on a classic
    /// taskbar, the run of the apps' buttons as Explorer lays it out, which gives the parts room). Known: a classic taskbar with
    /// centred icons whose buttons' place was read (Tasks).
    struct Around { Box Bar, Tray, Tasks; bool Centred = true, Classic = false, Known = false; std::vector<Box> Taken; int Gap = 0, Lo = 0, Hi = 0; ClassicBar Buttons{}; };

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
        // The Start button and the running apps' buttons. Windows 11's taskbar draws them in XAML but keeps the hidden Start window
        // where the Start button is and ReBarWindow32 where the apps' buttons begin (TasksRun: how far they reach with centred icons);
        // the classic taskbar stretches ReBarWindow32 to the notification area and gives the parts room (PlaceAll).
        DWORD centredValue = 1, size = sizeof centredValue;
        RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"TaskbarAl", RRF_RT_REG_DWORD, nullptr, &centredValue, &size);
        a.Centred = centredValue != 0;
        const auto rebar = FindWindowExW(w.Taskbar, nullptr, L"ReBarWindow32", nullptr);
        a.Tasks = TasksRun(a.Bar, ChildBox(w.Taskbar, FindWindowExW(w.Taskbar, nullptr, L"Start", nullptr)), rebar && IsWindowVisible(rebar) ? ChildBox(w.Taskbar, rebar) : Box{}, a.Centred);
        // Other programs' windows on the taskbar (another widget): not ours, not Explorer's own.
        DWORD explorer = 0; GetWindowThreadProcessId(w.Taskbar, &explorer);
        for (HWND c = nullptr; (c = FindWindowExW(w.Taskbar, c, nullptr, nullptr)) != nullptr;)
        {
            DWORD pid = 0; GetWindowThreadProcessId(c, &pid);
            if (pid != explorer && pid != GetCurrentProcessId() && IsWindowVisible(c)) a.Taken.push_back(ChildBox(w.Taskbar, c));
        }
        a.Gap = MulDiv(Gap, static_cast<int>(w.Dpi), 96);
        a.Classic = Classic(w.Taskbar, a.Buttons);
        a.Lo = a.Bar.Left + a.Gap;
        a.Hi = a.Tray.Left - a.Gap;
        if (a.Classic)
        {
            RECT client{};
            GetClientRect(a.Buttons.Rebar, &client);
            POINT origin{};
            MapWindowPoints(a.Buttons.Rebar, w.Taskbar, &origin, 1);
            a.Lo = origin.x + a.Buttons.Inset + a.Gap;
            a.Hi = origin.x + client.right - a.Gap;
            a.Known = CentredClassic() && ClassicButtons(w.Taskbar, a.Buttons.List, a.Tasks);
        }
        return a;
    }

    /// Every part one taskbar shows goes where it is wanted (its spot; under the mouse while it is dragged), or to the free place
    /// nearest to that (BarCore's Arrange): never over the Start button, the apps' buttons, the notification area, another
    /// program's window or another part. A part with no room at all isn't shown.
    /// On a classic taskbar the apps' buttons take everything: the parts go where they are wanted all the same, taking half of
    /// that run at most, and the buttons' window is narrowed to the widest stretch they leave free (ArrangeClassic). With
    /// ExplorerPatcher's centred icons the buttons are read from their list instead and their window is left whole.
    void PlaceAll(HWND taskbar)
    {
        const Widget* any = nullptr;
        std::vector<Widget*> shown; // in Layout's order
        for (const auto& slot : g_layout)
            for (auto& w : g_widgets)
            {
                if (w.Taskbar != taskbar || w.Part != slot.Part) continue;
                any = &w;
                if (w.Ready && !w.Empty) shown.push_back(&w);
            }
        if (!any) return;
        const auto a = Look(*any);
        const int dpi = static_cast<int>(any->Dpi), between = MulDiv(Between, dpi, 96), count = static_cast<int>(shown.size());
        const bool flat = a.Bar.Width() >= a.Bar.Height(); // a vertical taskbar never has it
        // What no part may cover: other programs' windows, and the Start button and the apps' buttons where they are known (a
        // classic taskbar's buttons give way to the parts instead). ExplorerPatcher's centred icons stay in the middle of the
        // taskbar however wide their window is: the parts keep off them (and a Start button centred with them) as on Windows 11's.
        auto blocked = a.Taken;
        if (!a.Classic || a.Known) blocked.push_back(a.Tasks);
        if (a.Classic && a.Known) blocked.push_back(ChildBox(taskbar, FindWindowExW(taskbar, nullptr, L"Start", nullptr)));
        const bool dragging = g_drag.Moving && g_drag.Taskbar == taskbar;
        // While a part is dragged the others stay where they were when the drag began (or where they traded places with it).
        const auto dragX = [](HWND window) {
            for (const auto* list : { &g_drag.Traded, &g_drag.Before })
                for (const auto& [h, x] : *list) if (h == window) return x;
            return NoRoom;
        };
        int held = -1;
        std::vector<Spot> spots;
        for (int i = 0; i < count; i++)
        {
            if (dragging && shown[i]->Window == g_drag.From) held = i;
            spots.push_back(SpotOf(shown[i]->Part));
        }
        if (held >= 0 && g_drag.Fresh)
        {
            // One step towards the mouse, against the others where they stay (BarCore's DragStep).
            g_drag.Fresh = false;
            std::vector<Obstacle> others;
            std::vector<int> which;
            for (const auto& b : blocked) { others.push_back({ b.Left, b.Right, a.Gap, false }); which.push_back(-1); }
            for (int i = 0; i < count; i++)
                if (const int x = dragX(shown[i]->Window); i != held && x != NoRoom) { others.push_back({ x, x + static_cast<int>(shown[i]->Size.cx), between, true }); which.push_back(i); }
            const auto step = DragStep(g_drag.X, g_drag.Held, shown[held]->Size.cx, a.Lo, a.Hi, others, g_drag.Speed, MulDiv(FastDips, dpi, 96));
            g_drag.Held = step.X;
            if (step.Moved >= 0)
            {
                const HWND moved = shown[which[step.Moved]]->Window;
                std::erase_if(g_drag.Traded, [&](const auto& t) { return t.first == moved; });
                g_drag.Traded.push_back({ moved, step.MovedX });
            }
        }
        // The held part belongs to the end it is nearer to now, at the distance it has now, and goes first.
        if (held >= 0) spots[held] = SpotAt(g_drag.Held, a.Lo, a.Hi, shown[held]->Size.cx, dpi);
        const auto order = PlaceOrder(spots, held);
        std::vector<int> xs(count, NoRoom);
        std::vector<Want> wants;
        if (flat)
            for (const int i : order)
            {
                const int x = i == held ? g_drag.Held : dragging ? dragX(shown[i]->Window) : NoRoom;
                wants.push_back({ x != NoRoom ? x : SpotX(spots[i], a.Lo, a.Hi, shown[i]->Size.cx, dpi), static_cast<int>(shown[i]->Size.cx), spots[i].From });
            }
        if (a.Classic)
        {
            // The buttons' window gets the widest stretch the parts leave (all of its run when none is shown), also while one is
            // dragged: what is seen under the mouse is what a drop gives. ExplorerPatcher's centred icons keep all of their run.
            Box buttons{ a.Lo - a.Gap, 0, a.Hi + a.Gap, 0 };
            const auto placed = a.Known ? Arrange(a.Lo, a.Hi, blocked, wants, a.Gap, between) : ArrangeClassic(a.Lo, a.Hi, blocked, wants, a.Gap, between, buttons);
            for (size_t k = 0; k < placed.size(); k++) xs[order[k]] = placed[k];
            POINT origin{};
            MapWindowPoints(a.Buttons.Rebar, taskbar, &origin, 1);
            const auto now = ChildBox(a.Buttons.Rebar, a.Buttons.List);
            // (No stretch at all, when other programs' windows take every one: the buttons' window stays as it is, never 0 wide.)
            if (buttons.Width() > 0 && (now.Left != buttons.Left - origin.x || now.Right != buttons.Right - origin.x))
                SetWindowPos(a.Buttons.List, nullptr, buttons.Left - origin.x, now.Top, buttons.Width(), now.Height(), SWP_NOZORDER | SWP_NOACTIVATE);
        }
        // A second monitor's taskbar that isn't Windows 11's own (the classic one there has another structure): nothing is known
        // about where its buttons are, so it shows no part.
        else if (flat && (any->Main || FindWindowExW(taskbar, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr)))
        {
            const auto placed = Arrange(a.Lo, a.Hi, blocked, wants, a.Gap, between);
            for (int k = 0; k < count; k++) xs[order[k]] = placed[k];
        }
        for (int i = 0; i < count; i++)
        {
            auto& w = *shown[i];
            w.Hidden = xs[i] == NoRoom;
            if (w.Hidden) { ShowWindow(w.Window, SW_HIDE); continue; }
            const int y = a.Bar.Top + (a.Bar.Height() - w.Size.cy) / 2;
            // A drag looks at the places at every move of the mouse, and each move of a window waits for Explorer: only the
            // windows that go somewhere else. (Otherwise every look also puts the window back on top.)
            if (const auto now = ChildBox(taskbar, w.Window); g_drag.Moving && IsWindowVisible(w.Window) && now.Left == xs[i] && now.Top == y && now.Width() == w.Size.cx && now.Height() == w.Size.cy) continue;
            SetWindowPos(w.Window, HWND_TOP, xs[i], y, w.Size.cx, w.Size.cy, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    /// A music button's icon in the middle of its slot by its ink, on whole pixels. (A device's icon: DrawDeviceIcon in BarDraw.h.)
    void DrawIcon(const std::wstring& glyph, IDWriteTextFormat* font, float left, float width, float height, float scale, ID2D1Brush* brush)
    {
        const auto icon = SizeIcon(g_dw.get(), glyph, font, 0);
        if (!icon.Layout) return;
        const auto snap = [scale](float v) { return std::round(v * scale) / scale; };
        g_rt->DrawTextLayout(D2D1::Point2F(snap(left + (width - icon.Width) / 2) - icon.Left, snap((height - icon.Height) / 2) - icon.Top), icon.Layout.get(), brush);
    }

    /// Draws one part's picture when what it shows changed (or force). Where its window goes, and the picture onto it: PaintAll.
    void Paint(Widget& w, const MediaState& media, bool force)
    {
        w.Dpi = GetDpiForWindow(w.Taskbar);
        if (!w.Dpi) w.Dpi = 96; // the taskbar is gone: nothing is drawn below, and nothing divides by it
        if (!Showing(w)) { if (IsWindowVisible(w.Window)) ShowWindow(w.Window, SW_HIDE); w.Drawn.clear(); w.Ready = false; return; }
        const auto described = Describe(media, w);
        if (!force && described == w.Drawn) return;
        const float scale = w.Dpi / 96.0f;
        RECT bar{};
        GetClientRect(w.Taskbar, &bar);
        const float height = std::max(24.0f, (bar.bottom - bar.top) / scale - 4);
        auto text = Format(g_textFont, 12), label = Format(g_textFont, 11), icons = Format(g_iconFont, 12);
        // Layout, in DIPs, left to right: the part's pieces. Before = extra room before a piece; Ink = an icon's size.
        struct Piece { Zone What; uint32_t Id; std::wstring Text; IDWriteTextFormat* Font; float Width; D2D1_COLOR_F Color; bool Cover, Icon; float Before, Ink; };
        constexpr float ButtonsGap = 6, Pad = 5; // Pad: before the first piece and after the last one
        std::vector<Piece> pieces;
        auto value = [](const wchar_t* name, int v, const wchar_t* unit) { return v < 0 ? std::wstring() : std::wstring(name) + L" " + std::to_wstring(v) + unit; };
        auto reading = [&](const std::wstring& line) {
            if (!line.empty()) pieces.push_back({ Zone::Readings, w.Part, line, label.get(), TextWidth(label.get(), line), Ink(), false, false, 0, 0 });
        };
        if (g_settings.Show & w.Part)
            switch (w.Part)
            {
            case NowPlaying:
                if (media.Present)
                {
                    if (!media.Cover.empty()) pieces.push_back({ Zone::Title, 0, L"", nullptr, 22, Ink(), true, false, 0, 0 });
                    const auto title = TitleLine(media.Title, media.Artist);
                    pieces.push_back({ Zone::Title, 0, title, text.get(), std::min<float>(TitleMaxDip, TextWidth(text.get(), title)), Ink(), false, false, 0, 0 });
                    pieces.push_back({ Zone::Previous, 0, L"\uE892", icons.get(), 22, Ink(media.CanPrevious ? 1.0f : 0.35f), false, true, ButtonsGap, 0 });
                    pieces.push_back({ Zone::Toggle, 0, media.Playing ? L"\uE769" : L"\uE768", icons.get(), 22, Ink(media.CanToggle ? 1.0f : 0.35f), false, true, 0, 0 });
                    pieces.push_back({ Zone::Next, 0, L"\uE893", icons.get(), 22, Ink(media.CanNext ? 1.0f : 0.35f), false, true, 0, 0 });
                }
                break;
            case Cpu: reading(value(L"CPU", g_cpu, L"%")); break;
            case Memory: reading(value(L"RAM", g_memory, L"%")); break;
            case Gpu: reading(value(L"GPU", g_engine.GpuLoad, L"%")); break;
            case Temperatures:
            {
                const auto cpu = value(L"CPU", g_engine.CpuTemp, L"\u00B0"), gpu = value(L"GPU", g_engine.GpuTemp, L"\u00B0");
                reading(cpu + (cpu.empty() || gpu.empty() ? L"" : L"  ") + gpu);
                break;
            }
            case Batteries:
                for (const auto& b : g_engine.Batteries)
                {
                    // Red is the only colour: at or under the device's warning level. Asleep = dimmed. Charging = a bolt after the level.
                    const auto color = b.Low && !b.Charging ? D2D1::ColorF(0.93f, 0.26f, 0.26f, 1) : Ink(b.Asleep ? 0.4f : 1.0f);
                    pieces.push_back({ Zone::Battery, b.Id, GlyphFor(b.Kind), icons.get(), DeviceIconWidth(Device(g_d2d.get(), g_settings.CpuDrawing, g_dw.get(), GlyphFor(b.Kind), icons.get(), scale), scale), color, false, true, pieces.empty() ? 0.0f : 4.0f, DeviceInk });
                    const auto level = std::to_wstring(b.Percent) + L"%" + (b.Charging ? L"\u26A1" : L"");
                    pieces.push_back({ Zone::Battery, b.Id, level, label.get(), TextWidth(label.get(), level), color, false, false, 0, 0 });
                }
                break;
            }
        if (g_drag.Moving && g_drag.From == w.Window)
            for (auto& p : pieces) p.Color.a *= 0.6f; // the part being dragged
        w.Hits.clear();
        w.Empty = pieces.empty();
        w.Drawn = described;
        if (w.Empty) { ShowWindow(w.Window, SW_HIDE); w.Ready = false; return; }
        const auto device = [](const Piece& p) { return p.Icon && p.Ink > 0; }; // drawn by its ink beside its level (BarDraw.h)
        float width = Pad;
        for (const auto& p : pieces)
        {
            width += p.Before;
            if (device(p)) width = OnPixel(width, scale);
            width += p.Width + PieceGap;
        }
        width += Pad - PieceGap;
        const float middle = DigitsMiddle(g_d2d.get(), g_settings.CpuDrawing, g_dw.get(), label.get(), height, scale);
        const SIZE px{ static_cast<LONG>(std::ceil(width * scale)), static_cast<LONG>(std::ceil(height * scale)) };
        w.Drawn.clear(); // until the picture is whole: a failure below is drawn again at the next look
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
        // Where each piece goes, then one rectangle for the mouse over each run of pieces that do the same on a click.
        std::vector<float> lefts;
        std::vector<Target> targets;
        float x = Pad;
        for (const auto& p : pieces)
        {
            x += p.Before;
            if (device(p)) x = OnPixel(x, scale);
            lefts.push_back(x);
            targets.push_back({ static_cast<uint32_t>(p.What), p.Id });
            x += p.Width + PieceGap;
        }
        for (const auto& run : Runs(targets))
        {
            const auto& first = pieces[run.First];
            const auto box = D2D1::RectF(lefts[run.First] - 2, 2, lefts[run.Last] + pieces[run.Last].Width + 2, height - 2);
            if (first.What == Zone::None) continue;
            w.Hits.push_back({ first.What, box, first.Id });
            if (w.Hover != first.What || w.HoverId != first.Id) continue;
            brush->SetColor(Ink(0.12f));
            g_rt->FillRoundedRectangle(D2D1::RoundedRect(box, 7, 7), brush.get());
        }
        for (size_t i = 0; i < pieces.size(); i++)
        {
            const auto& p = pieces[i];
            x = lefts[i];
            brush->SetColor(p.Color);
            if (p.Cover)
            {
                com_ptr<ID2D1Bitmap> bitmap;
                if (SUCCEEDED(g_rt->CreateBitmap(D2D1::SizeU(32, 32), media.Cover.data(), 32 * 4, D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED)), bitmap.put())))
                    g_rt->DrawBitmap(bitmap.get(), D2D1::RectF(x, height / 2 - 10, x + 20, height / 2 + 10), p.Color.a);
            }
            else if (device(p)) DrawDeviceIcon(g_rt.get(), Device(g_d2d.get(), g_settings.CpuDrawing, g_dw.get(), p.Text, p.Font, scale), x, middle, scale, brush.get());
            else if (p.Icon) DrawIcon(p.Text, p.Font, x, p.Width, height, scale, brush.get());
            else if (p.Font) DrawLine(g_dw.get(), g_rt.get(), p.Text, p.Font, x, p.Width, height, brush.get());
        }
        if (FAILED(g_rt->EndDraw())) { g_rt = nullptr; return; }
        w.Size = px;
        w.Ready = w.Fresh = true;
        w.Drawn = described;
    }

    bool EnsureTarget()
    {
        if (g_rt) return true;
        const auto props = TargetKind(g_settings.CpuDrawing); // changed while it runs: the engine starts KosBar again (BarHost)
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
            // Every picture first (a part's width is part of where the others go), then every place, then the new pictures
            // onto the windows that show.
            HWND placed = nullptr;
            for (auto& w : g_widgets)
            {
                if (!g_rt && !EnsureTarget()) break; // a drawing failed: the target is made again
                Paint(w, media, all);
            }
            for (const auto& w : g_widgets) // a taskbar's windows are one after the other (CreateWidgets)
                if (w.Taskbar != placed) PlaceAll(placed = w.Taskbar);
            for (auto& w : g_widgets)
            {
                if (!w.Fresh || !w.Ready || w.Empty || w.Hidden) continue;
                SelectObject(g_memDc, w.Dib);
                POINT src{};
                BLENDFUNCTION blend{ AC_SRC_OVER, 0, 255, AC_SRC_ALPHA };
                w.Fresh = !UpdateLayeredWindow(w.Window, nullptr, nullptr, &w.Size, g_memDc, &src, 0, &blend, ULW_ALPHA);
            }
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

    /// The app id a window carries itself (a browser gives each of its windows one), empty when it has none.
    std::wstring WindowAppId(HWND h)
    {
        static const PROPERTYKEY appId{ { 0x9F4C2855, 0x9F79, 0x4B39, { 0xA8, 0xD0, 0xE1, 0xD4, 0x2D, 0xE1, 0xD5, 0xF3 } }, 5 }; // PKEY_AppUserModel_ID
        std::wstring id;
        com_ptr<IPropertyStore> store;
        PROPVARIANT value;
        PropVariantInit(&value);
        if (SUCCEEDED(SHGetPropertyStoreForWindow(h, IID_PPV_ARGS(store.put()))) && SUCCEEDED(store->GetValue(appId, &value)) && value.vt == VT_LPWSTR && value.pwszVal)
            id = value.pwszVal;
        PropVariantClear(&value);
        return id;
    }

    /// The program that is playing: its window comes forward (the first one in front when it has several), else it is opened by its app id.
    void ShowPlayer(const std::wstring& app)
    {
        if (app.empty()) return;
        HWND found = nullptr, saysSo = nullptr; // by its process; only by the id the window gives itself (the first of each, front to back)
        std::tuple<const std::wstring*, HWND*, HWND*> search(&app, &found, &saysSo);
        EnumWindows([](HWND h, LPARAM p) -> BOOL {
            auto& [want, out, second] = *reinterpret_cast<std::tuple<const std::wstring*, HWND*, HWND*>*>(p);
            if (!IsWindowVisible(h) || GetWindow(h, GW_OWNER)) return TRUE;
            std::wstring image, packaged;
            DWORD pid = 0; GetWindowThreadProcessId(h, &pid);
            if (const auto process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid))
            {
                wchar_t text[MAX_PATH]; DWORD size = MAX_PATH;
                if (QueryFullProcessImageNameW(process, 0, text, &size)) { image = text; image = image.substr(image.find_last_of(L'\\') + 1); }
                wchar_t id[APPLICATION_USER_MODEL_ID_MAX_LENGTH]; UINT32 length = ARRAYSIZE(id);
                if (GetApplicationUserModelId(process, &length, id) == ERROR_SUCCESS) packaged = id;
                CloseHandle(process);
            }
            if (PlayerWindow(*want, L"", packaged, image)) { *out = h; return FALSE; }
            if (!*second && PlayerWindow(*want, WindowAppId(h), L"", L"")) *second = h;
            return TRUE;
        }, reinterpret_cast<LPARAM>(&search));
        if (!found) found = saysSo;
        if (found)
        {
            if (IsIconic(found)) ShowWindowAsync(found, SW_RESTORE); // never waits on a program that stopped answering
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

    /// A part's spot goes under "Spot1" ... "Spot6" (HKCU, this user's own key; the write wakes WatchSettings). Not kept (the
    /// registry refused): the part stays where it was, so what shows is always what the next start shows.
    void WriteSpot(uint32_t part, const Spot& spot)
    {
        const DWORD packed = PackSpot(spot);
        if (packed != PackSpot(SpotOf(part)) && RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, SpotName(part).c_str(), REG_DWORD, &packed, sizeof packed) == ERROR_SUCCESS)
            SpotOf(part) = spot;
    }

    /// The drop: the places of the parts shown become their spots, so the look after it is the drag's last one. The spots are the same on every taskbar (each one counts from its own ends).
    void KeepSpots(const Widget& held)
    {
        const auto a = Look(held);
        std::vector<const Widget*> parts;
        std::vector<int> before, now;
        int which = -1;
        for (const auto& w : g_widgets)
        {
            if (w.Taskbar != held.Taskbar) continue;
            if (&w == &held) which = static_cast<int>(parts.size());
            parts.push_back(&w);
            now.push_back(w.Ready && !w.Empty && !w.Hidden ? ChildBox(w.Taskbar, w.Window).Left : NoRoom);
            const auto was = std::find_if(g_drag.Before.begin(), g_drag.Before.end(), [&](const auto& b) { return b.first == w.Window; });
            before.push_back(was == g_drag.Before.end() ? NoRoom : was->second);
        }
        // Every part shown keeps its place (DropKeeps' classic rule): the parts that never moved may be at their end only by their
        // turn there, and a part that traded places with the held one would otherwise take its turn back at the next look.
        const auto keeps = DropKeeps(before, now, which, true);
        for (size_t i = 0; i < parts.size(); i++)
            if (keeps[i]) WriteSpot(parts[i]->Part, SpotAt(now[i], a.Lo, a.Hi, parts[i]->Size.cx, static_cast<int>(parts[i]->Dpi)));
    }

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
                // A press anywhere on a part holds it; only one on a piece that does something can end as a click.
                const auto* hit = HitAt(*w, lp);
                ForgetDrag();
                g_drag.Pressed = true;
                g_drag.From = h;
                g_drag.Taskbar = w->Taskbar;
                g_drag.Start = { GET_X_LPARAM(lp), GET_Y_LPARAM(lp) };
                g_drag.What = hit ? hit->What : Zone::None; g_drag.Id = hit ? hit->Id : 0;
                SetCapture(h); // until the release: the part can be dragged anywhere on the taskbar
            }
            return 0;
        case WM_MOUSEMOVE:
            if (w && g_drag.Pressed && g_drag.From == h)
            {
                if (GetAsyncKeyState(VK_ESCAPE) < 0) { ForgetDrag(); PaintAll(); return 0; } // Esc: nothing moves
                const POINT p{ GET_X_LPARAM(lp), GET_Y_LPARAM(lp) };
                // A press that moves past Windows' drag distance is a drag; under it, the release is a click as before.
                if (!g_drag.Moving && (std::abs(p.x - g_drag.Start.x) > GetSystemMetricsForDpi(SM_CXDRAG, w->Dpi) || std::abs(p.y - g_drag.Start.y) > GetSystemMetricsForDpi(SM_CYDRAG, w->Dpi)))
                {
                    g_drag.Moving = true; w->Hover = Zone::None; w->HoverId = 0;
                    for (const auto& o : g_widgets)
                        if (o.Taskbar == w->Taskbar && o.Ready && !o.Empty && !o.Hidden) g_drag.Before.push_back({ o.Window, ChildBox(o.Taskbar, o.Window).Left });
                    g_drag.Held = ChildBox(w->Taskbar, h).Left;
                    g_drag.SpeedAt = GetMessageTime();
                    g_drag.SpeedX = g_drag.Held + g_drag.Start.x;
                }
                if (g_drag.Moving)
                {
                    // The part follows the mouse, held where it was pressed, on the taskbar it began on; the others stay where they are
                    // and it stops against one or passes it by the mouse's speed (PlaceAll, DragStep).
                    // Where the mouse was when the message was made, on the screen: the window it is relative to moves meanwhile.
                    const DWORD at = GetMessagePos();
                    POINT mouse{ GET_X_LPARAM(at), GET_Y_LPARAM(at) };
                    ScreenToClient(w->Taskbar, &mouse);
                    g_drag.X = mouse.x - g_drag.Start.x;
                    g_drag.Fresh = true;
                    // The speed over at least 20 ms (moves come closer than that, some with the same time).
                    if (const LONG now = GetMessageTime(); now - g_drag.SpeedAt >= 20)
                    {
                        g_drag.Speed = MulDiv(mouse.x - g_drag.SpeedX, 1000, now - g_drag.SpeedAt);
                        g_drag.SpeedX = mouse.x;
                        g_drag.SpeedAt = now;
                    }
                    SetCursor(LoadCursorW(nullptr, MAKEINTRESOURCEW(32646))); // IDC_SIZEALL
                    PaintAll(); // a message sent meanwhile may end the drag in there: the drawing after it puts everything back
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
                std::vector<std::pair<uint32_t, Spot>> was;
                for (const auto& slot : g_layout) was.push_back({ slot.Part, SpotOf(slot.Part) });
                if (moved && GetAsyncKeyState(VK_ESCAPE) >= 0) KeepSpots(*w);
                ForgetDrag();
                if (moved) // a drag never clicks
                {
                    PaintAll(true);
                    // Let go, the part is placed in its turn again, and the ones before it may leave it no room: it would vanish,
                    // with nothing left to drag back. Every part returns to where it was.
                    if (w->Ready && !w->Empty && w->Hidden)
                    {
                        for (const auto& [part, spot] : was) WriteSpot(part, spot);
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

    bool HasFont(const wchar_t* family) { return KosBar::HasFont(g_dw.get(), family); }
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
