// KOS Couch: couch mode's window, a full-screen app for a controller with the games of KOS's library and the PC's basics. KOS Engine
// starts it (without administrator rights, in a job, hidden) while couch mode is on and keeps it open, so the logo button shows it at
// once. It talks to the engine through two named pipes the engine made (their names on the command line), a line each way
// (CouchCore.h's Feed and Verb). It never reads a controller: the engine does, and sends the buttons; keyboard and mouse are read here.
// No network library is linked. "KosCouch.exe" alone (the Start menu shortcut) only asks that instance to open couch mode, or the
// engine when couch mode is on only with a controller connected and no instance runs; "--register" and "--unregister" make and
// remove that shortcut.
#include <windows.h>
#include <windowsx.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <exdisp.h>
#include <shldisp.h>
#include <tlhelp32.h>
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "uuid.lib")
#include <d2d1.h>
#include <d2d1helper.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <dwmapi.h>
#undef GetCurrentTime
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.ApplicationModel.h>
#include <winrt/Windows.Management.Deployment.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <ctime>
#include <deque>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include "CouchCore.h"
#include "CouchDraw.h"
#include "Text.h"
#include "TextExtras.h"
#include "SteamOverlay.h"
#include "../start/StartCore.h"
#include <powrprof.h>
#pragma comment(lib, "powrprof.lib") // the power plan's screen-off time (idle darkening)
#include "../video/Player.h"

using namespace KosCouch;

namespace
{
    constexpr UINT WmLine = WM_APP + 1, WmGameBar = WM_APP + 2, WmGone = WM_APP + 3, WmOpen = WM_APP + 4, WmPicture = WM_APP + 5;
    constexpr UINT WmClip = WM_APP + 6, WmFrame = WM_APP + 7, WmSteam = WM_APP + 8;
    // The clock's second; the end of an opening's wait in the dark; the end of the scene's going away after Play.
    constexpr UINT_PTR TickTimer = 1, OpenTimer = 2, LeaveTimer = 3;
    const wchar_t* const WindowClass = L"KosCouch";
    const wchar_t* const ClipClass = L"KosCouchClip";
    const wchar_t* const GameBarFamily = L"Microsoft.XboxGamingOverlay_8wekyb3d8bbwe";

    HWND g_window;
    HANDLE g_in = INVALID_HANDLE_VALUE, g_out = INVALID_HANDLE_VALUE;
    // The engine's lines, from the reader's thread to the window's. WmLine only says "look": any program can post a message to this
    // window, so no message carries a pointer or a line.
    std::mutex g_linesLock;
    std::deque<std::wstring> g_lines;
    State g_state;
    std::unique_ptr<Painter> g_painter;
    winrt::com_ptr<ID2D1HwndRenderTarget> g_target;
    std::vector<Box> g_boxes;
    std::wstring g_toast, g_clock;
    double g_toastUntil; // on Now()'s clock
    bool g_animate = true, g_noCursor;
    POINT g_mouse{ -1, -1 };
    // What moves on the screen: when each move began.
    Motion g_motion;
    // How the moves were drawn since the window came to the front: the frames that followed another, the time they spanned and the
    // time spent drawing them (milliseconds). The engine's log gets them when the window leaves the front (Frames).
    int g_frames;
    double g_movedMs, g_drawMs, g_frameAt;
    // Phase 26d: a notice in the corner and until when; the last button, key or mouse (Now()'s clock), when the window darkens after
    // it (DimAfterMs; 0 never) and whether it is dark now.
    std::wstring g_corner;
    double g_cornerUntil, g_lastInput;
    long long g_dimAfter;

    // ---------- files (as KOS Start reads and writes its own) ----------
    std::wstring Local(const wchar_t* tail)
    {
        wchar_t* local = nullptr;
        std::wstring path;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &local))) path = std::wstring(local) + tail;
        CoTaskMemFree(local);
        return path;
    }
    /// KOS Start's config: its game pins are couch mode's favorites.
    std::wstring StartConfig() { return Local(L"\\KOS\\Start\\start.json"); }

    /// A UTF-8 file's text; empty when it is missing. unread (when asked for): the file is there and couldn't be read whole (in use, or
    /// not under 1 MB), so what comes back must not be written over it.
    std::wstring ReadText(const std::wstring& path, bool* unread = nullptr)
    {
        if (unread) *unread = false;
        const auto f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE)
        {
            if (unread) *unread = GetLastError() != ERROR_FILE_NOT_FOUND && GetLastError() != ERROR_PATH_NOT_FOUND;
            return {};
        }
        LARGE_INTEGER size{};
        std::string bytes;
        bool whole = GetFileSizeEx(f, &size) && size.QuadPart < 1024 * 1024;
        if (whole && size.QuadPart > 0)
        {
            bytes.resize(static_cast<size_t>(size.QuadPart));
            DWORD read = 0;
            whole = ReadFile(f, bytes.data(), static_cast<DWORD>(bytes.size()), &read, nullptr) && read == bytes.size();
            if (!whole) bytes.clear();
        }
        CloseHandle(f);
        if (unread) *unread = !whole;
        if (bytes.size() >= 3 && static_cast<unsigned char>(bytes[0]) == 0xEF && static_cast<unsigned char>(bytes[1]) == 0xBB && static_cast<unsigned char>(bytes[2]) == 0xBF) bytes.erase(0, 3);
        const int n = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
        std::wstring text(n, L'\0');
        MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), text.data(), n);
        return text;
    }

    std::string Utf8(const std::wstring& text)
    {
        std::string bytes(WideCharToMultiByte(CP_UTF8, 0, text.data(), static_cast<int>(text.size()), nullptr, 0, nullptr, nullptr), '\0');
        WideCharToMultiByte(CP_UTF8, 0, text.data(), static_cast<int>(text.size()), bytes.data(), static_cast<int>(bytes.size()), nullptr, nullptr);
        return bytes;
    }

    /// Written to a temp file next to it and moved over it: KOS Start never reads half a file.
    bool WriteText(const std::wstring& path, const std::wstring& text)
    {
        SHCreateDirectoryExW(nullptr, path.substr(0, path.find_last_of(L'\\')).c_str(), nullptr);
        const auto temp = path + L".tmp";
        const auto f = CreateFileW(temp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE) return false;
        const auto bytes = Utf8(text);
        DWORD written = 0;
        const bool ok = WriteFile(f, bytes.data(), static_cast<DWORD>(bytes.size()), &written, nullptr) && written == bytes.size();
        CloseHandle(f);
        return ok && MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING);
    }

    // ---------- the engine's pipes ----------
    HANDLE OpenPipe(const std::wstring& name, DWORD access)
    {
        const auto path = L"\\\\.\\pipe\\" + name;
        for (int i = 0; i < 50; i++)
        {
            const HANDLE h = CreateFileW(path.c_str(), access, 0, nullptr, OPEN_EXISTING, 0, nullptr);
            if (h != INVALID_HANDLE_VALUE) return h;
            if (GetLastError() != ERROR_PIPE_BUSY && GetLastError() != ERROR_FILE_NOT_FOUND) break;
            Sleep(100);
        }
        return INVALID_HANDLE_VALUE;
    }

    void Send(const std::wstring& line)
    {
        if (line.empty() || g_out == INVALID_HANDLE_VALUE) return;
        const auto bytes = Utf8(line) + "\n";
        DWORD written = 0;
        WriteFile(g_out, bytes.data(), static_cast<DWORD>(bytes.size()), &written, nullptr);
    }

    /// The engine's lines, handed to the window's thread one by one. The pipe closing means the engine is gone: so is couch mode.
    void Reader()
    {
        std::string pending;
        char buffer[4096];
        DWORD read = 0;
        while (ReadFile(g_in, buffer, sizeof buffer, &read, nullptr) && read > 0)
        {
            pending.append(buffer, read);
            for (size_t end; (end = pending.find('\n')) != std::string::npos;)
            {
                const int n = MultiByteToWideChar(CP_UTF8, 0, pending.data(), static_cast<int>(end), nullptr, 0);
                std::wstring line(n, L'\0');
                MultiByteToWideChar(CP_UTF8, 0, pending.data(), static_cast<int>(end), line.data(), n);
                pending.erase(0, end + 1);
                {
                    const std::lock_guard lock(g_linesLock);
                    g_lines.push_back(std::move(line));
                }
                PostMessageW(g_window, WmLine, 0, 0);
            }
            if (pending.size() > 4 * MaxLine) pending.clear(); // a line that never ends is dropped (Feed takes none that long)
        }
        PostMessageW(g_window, WmGone, 0, 0);
    }

    // ---------- the window ----------
    bool Shown() { return IsWindowVisible(g_window) != 0; }
    /// The window is the one in front: only then does anything move, and only then does the clock's timer run. Behind a game it
    /// draws a frame when the engine says something changed, and no other.
    bool Front() { return Shown() && GetForegroundWindow() == g_window; }

    /// Milliseconds on a clock finer than a frame (GetTickCount64 steps by 10 to 16 ms, which a 144 Hz screen shows as stutter).
    double Now()
    {
        static const double perMs = [] { LARGE_INTEGER f{}; QueryPerformanceFrequency(&f); return f.QuadPart / 1000.0; }();
        LARGE_INTEGER count{};
        QueryPerformanceCounter(&count);
        return count.QuadPart / perMs;
    }

    // ---------- a clip in the viewer ----------
    // KOS Video's player (Windows' Media Engine, handed an open file) gives each frame to a Direct3D texture, and couch mode is
    // drawn by Direct2D on its own window. So a clip plays in a child window over the viewer, down to ViewBottom, whose swap
    // chain the frames go to. The model never sees the player (the tests' DLL doesn't link it): the window tells it how far the
    // clip has played (State::Clip) and does what its presses ask (ClipPlay, ClipSeek). The player, its device and its swap
    // chain are made when a clip opens and let go when the viewer leaves it: a hidden couch mode keeps none of them.
    HWND g_clipWindow;
    winrt::com_ptr<ID3D11Device> g_clipDevice;
    winrt::com_ptr<ID3D11DeviceContext> g_clipContext;
    winrt::com_ptr<IDXGISwapChain1> g_clipChain;
    KosVideo::Player g_player;
    std::wstring g_clipPath;   // the clip the viewer shows: open in the player, or one that failed (not tried twice)
    unsigned g_clipOpened;     // goes up with each clip opened or closed: what the player says of an older one is dropped
    bool g_clipPlay;           // the user wants it playing (A): what the player is told follows this, and what covers the clip
    bool g_clipDrawn;          // false: the frame is drawn again though the player has no newer one
    HANDLE g_ticking;          // set while the frames' ticker should run
    std::atomic<bool> g_framePending;
    ULONGLONG g_burstUntil;

    /// A controller's button was pressed (phase 26d): Windows doesn't count a controller as use, so its screen-off count is started
    /// again. Without ES_CONTINUOUS this is one reset and leaves the state ClipWake keeps as it is; an idle couch still lets the
    /// screen turn off at the power plan's time. (Every SetThreadExecutionState of this thread is here and in ClipWake.)
    void ScreenInUse() { SetThreadExecutionState(ES_DISPLAY_REQUIRED); }

    /// The ticker runs while the clip plays, and for `burst` milliseconds after it opens, seeks or stops (a paused clip still
    /// gets its new frame). The screen stays on while a clip plays, as it does for a game.
    void ClipWake(DWORD burst = 0)
    {
        if (burst) g_burstUntil = (std::max)(g_burstUntil, GetTickCount64() + burst);
        const bool playing = g_player.IsOpen() && !g_player.Paused() && !g_player.Ended();
        if (g_ticking && g_player.IsOpen() && (playing || GetTickCount64() < g_burstUntil)) SetEvent(g_ticking);
        else if (g_ticking) ResetEvent(g_ticking);
        static bool awake;
        if (awake != playing) SetThreadExecutionState((awake = playing) ? ES_CONTINUOUS | ES_DISPLAY_REQUIRED : ES_CONTINUOUS);
    }

    /// What the foot and the bar say of the clip: how far it is, read from the player, and whether A would play it (what the
    /// user asked for, not what the player does at this instant: a clip that waits under a toast still says "Pause"). The
    /// couch is drawn again when a second passed, or the clip stopped or started.
    void ClipSay()
    {
        if (!g_player.IsOpen()) return;
        const auto was = g_state.Clip;
        auto& now = g_state.Clip;
        now.Length = static_cast<int>(g_player.Length());
        now.At = g_player.Ended() ? now.Length : static_cast<int>(g_player.Time());
        now.Paused = !g_clipPlay;
        if (now.At != was.At || now.Length != was.Length || now.Paused != was.Paused) InvalidateRect(g_window, nullptr, FALSE);
    }

    /// Lets go of the player, its device and the picture's window.
    void ClipClose()
    {
        g_clipOpened++;
        g_player.Close();
        g_clipChain = nullptr;
        g_clipContext = nullptr;
        g_clipDevice = nullptr;
        g_clipPath.clear();
        g_clipPlay = false;
        if (g_clipWindow) ShowWindow(g_clipWindow, SW_HIDE);
        ClipWake();
    }

    /// The clip can't be played here: the viewer says so (the painter) and offers A no more; X still opens it in its own app.
    void ClipFail()
    {
        const auto path = g_clipPath;
        ClipClose();
        g_clipPath = path; // not tried again while it is the one shown
        g_state.Clip = {};
        g_state.Clip.Failed = true;
        InvalidateRect(g_window, nullptr, FALSE);
    }

    /// A Direct3D device that can decode video (Windows' software one where there is no GPU) and the clip window's swap chain.
    bool ClipDevice()
    {
        static const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
        const UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT;
        HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags, levels, 2, D3D11_SDK_VERSION, g_clipDevice.put(), nullptr, g_clipContext.put());
        if (FAILED(hr)) hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, flags, levels, 2, D3D11_SDK_VERSION, g_clipDevice.put(), nullptr, g_clipContext.put());
        winrt::com_ptr<IDXGIDevice1> dxgi;
        winrt::com_ptr<IDXGIAdapter> adapter;
        winrt::com_ptr<IDXGIFactory2> factory;
        if (SUCCEEDED(hr))
        {
            // The player decodes on its own threads with this device.
            if (const auto threads = g_clipDevice.try_as<ID3D10Multithread>()) threads->SetMultithreadProtected(TRUE);
            hr = g_clipDevice->QueryInterface(IID_PPV_ARGS(dxgi.put()));
        }
        if (SUCCEEDED(hr)) hr = dxgi->GetAdapter(adapter.put());
        if (SUCCEEDED(hr)) hr = adapter->GetParent(IID_PPV_ARGS(factory.put()));
        if (SUCCEEDED(hr))
        {
            DXGI_SWAP_CHAIN_DESC1 d{}; // the size is the window's own
            d.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            d.SampleDesc.Count = 1;
            d.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
            d.BufferCount = 2;
            d.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
            d.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
            hr = factory->CreateSwapChainForHwnd(g_clipDevice.get(), g_clipWindow, &d, nullptr, nullptr, g_clipChain.put());
        }
        if (SUCCEEDED(hr)) factory->MakeWindowAssociation(g_clipWindow, DXGI_MWA_NO_ALT_ENTER);
        return SUCCEEDED(hr);
    }

    /// The clip's frame as it is now, as large as fits its window, on black.
    void ClipDraw()
    {
        winrt::com_ptr<ID3D11Texture2D> buffer;
        winrt::com_ptr<ID3D11RenderTargetView> view;
        if (!g_clipChain || FAILED(g_clipChain->GetBuffer(0, IID_PPV_ARGS(buffer.put()))) || FAILED(g_clipDevice->CreateRenderTargetView(buffer.get(), nullptr, view.put()))) return;
        const float black[4]{ 0, 0, 0, 1 };
        g_clipContext->ClearRenderTargetView(view.get(), black);
        view = nullptr;
        RECT client{};
        GetClientRect(g_clipWindow, &client);
        unsigned w = 0, h = 0;
        if (g_player.Size(w, h) && client.right > 0 && client.bottom > 0)
        {
            const double fit = (std::min)(client.right / static_cast<double>(w), client.bottom / static_cast<double>(h));
            const long pw = (std::max)(1l, std::lround(w * fit)), ph = (std::max)(1l, std::lround(h * fit)), x = (client.right - pw) / 2, y = (client.bottom - ph) / 2;
            g_player.Draw(buffer.get(), RECT{ x, y, x + pw, y + ph });
        }
        g_clipDrawn = true;
        if (FAILED(g_clipChain->Present(1, 0))) ClipFail(); // the device is gone: said as any clip that can't be played
    }

    /// Opens the clip, to be played (ClipSync tells the player) at the volume KOS Video was left at.
    void ClipOpen(const std::wstring& path)
    {
        ClipClose();
        g_clipPath = path;
        g_state.Clip = {};
        RECT client{};
        GetClientRect(g_window, &client);
        SetWindowPos(g_clipWindow, HWND_TOP, 0, 0, client.right, static_cast<int>(client.bottom * ViewBottom / 1080), SWP_NOACTIVATE);
        const HWND window = g_window;
        const unsigned opened = g_clipOpened;
        long code = 0;
        // Windows' Media Foundation, loaded here from System32 before the first delay-loaded call into it: a Windows without
        // its media features has none, and that call would end the app.
        static const bool media = LoadLibraryExW(L"mfplat.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32) != nullptr;
        // A file on this PC's own disks, as for a tile's picture; the player is handed the open file, never an address. Opened
        // paused: it plays when ClipSync says so, never by itself under a notice.
        if (!media || !g_ticking || !LocalFile(path, { L".mp4" }, ~0ull) || !ClipDevice()
            || !g_player.Open(path.c_str(), g_clipDevice.get(), false, [window, opened](KosVideo::Player::Event event, long) { PostMessageW(window, WmClip, opened, static_cast<LPARAM>(event)); }, code))
        {
            ClipFail();
            return;
        }
        const auto volume = KosVideo::ReadVolume();
        g_player.Volume(volume.Volume);
        g_player.Mute(volume.Muted);
        g_clipPlay = true;
        g_clipDrawn = false;
        ClipWake(1500);
    }

    /// The clip follows what the viewer shows. Called after anything that may change which capture that is, whether the window
    /// is shown and in front, or whether a notice or a toast is to be read: those are drawn on the couch's own window, under
    /// the clip's, so the clip's window hides for them and the clip waits.
    void ClipSync()
    {
        const bool clip = Shown() && g_state.On == Screen::Viewer && g_state.Ki >= 0 && g_state.Ki < static_cast<int>(g_state.Captures.size()) && g_state.Captures[g_state.Ki].Clip;
        if (!clip)
        {
            if (!g_clipPath.empty()) ClipClose();
            return;
        }
        if (const auto& path = g_state.Captures[g_state.Ki].Path; path != g_clipPath) ClipOpen(path);
        if (!g_player.IsOpen()) return; // it failed: the painter says so
        const bool covered = g_state.Note != Notice::None || !g_toast.empty() || !g_corner.empty() || g_state.Dim; // the corner notice and the dark window are drawn under the clip too
        if (!Front()) g_clipPlay = false; // behind another window nothing plays: A plays it again
        if (const bool play = g_clipPlay && !covered; play == g_player.Paused()) // the player isn't doing what is wanted
        {
            if (play) g_player.Play();
            else g_player.Pause();
        }
        if (covered == (IsWindowVisible(g_clipWindow) != 0))
        {
            ShowWindow(g_clipWindow, covered ? SW_HIDE : SW_SHOWNA);
            g_clipDrawn = false;
        }
        ClipWake(g_clipDrawn ? 0 : 500);
        ClipSay();
    }

    LRESULT CALLBACK ClipProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        if (message == WM_ERASEBKGND) return 1;
        if (message == WM_PAINT)
        {
            ValidateRect(window, nullptr);
            if (g_player.IsOpen()) ClipDraw();
            return 0;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    /// How the moves were drawn, for the engine's log (the one place that shows whether this screen's refresh rate was reached).
    void Frames()
    {
        if (g_frames > 0)
            Send(L"frames\t" + std::to_wstring((std::min)(g_frames, 9999999)) + L"," + std::to_wstring((std::min)(99999999ll, std::llround(g_movedMs))) + L","
                + std::to_wstring((std::min)(99999999ll, std::llround(g_drawMs))));
        g_frames = 0;
        g_movedMs = g_drawMs = g_frameAt = 0;
    }

    void Clock()
    {
        wchar_t text[32]{};
        GetTimeFormatEx(LOCALE_NAME_USER_DEFAULT, TIME_NOSECONDS, nullptr, nullptr, text, 32);
        g_clock = text;
    }

    /// What changes by time alone: the clock's minute and the toast's end. true: the picture changed. Every frame asks, and so does
    /// the timer: a window that keeps drawing gets no timer message (Windows hands those out after the painting).
    bool Tick(double now)
    {
        const auto was = g_clock;
        Clock();
        const bool over = !g_toast.empty() && now >= g_toastUntil;
        if (over) g_toast.clear();
        const bool cornerOver = !g_corner.empty() && now >= g_cornerUntil;
        if (cornerOver) g_corner.clear();
        if (g_player.IsOpen() && !g_player.Paused() && !g_player.Ended()) g_lastInput = now; // a clip playing is the screen in use
        // Idle long enough, in front: the window darkens (behind a game it never does: the timer runs only in front).
        const bool darkens = Idle(g_state, static_cast<long long>(now - g_lastInput), g_dimAfter, Front());
        if (over || cornerOver || darkens) ClipSync(); // a clip that waited under the toast or the notice goes on; a dark window hides it
        return over || cornerOver || darkens || was != g_clock;
    }

    /// A button, key or mouse: the idle time starts again. A controller's button also tells Windows the screen is in use
    /// (ScreenInUse). A dark window is brought back by the model (Wake, in Press and Feed), that first touch doing nothing else.
    void Touched(bool pad)
    {
        g_lastInput = Now();
        if (pad) ScreenInUse();
    }

    /// The power plan's time before Windows turns the screen off, in seconds, on the power the PC runs on now; 0: never.
    long long ScreenOffSeconds()
    {
        GUID* scheme = nullptr;
        if (PowerGetActiveScheme(nullptr, &scheme) != ERROR_SUCCESS) return 0;
        SYSTEM_POWER_STATUS power{};
        const bool battery = GetSystemPowerStatus(&power) && power.ACLineStatus == 0;
        DWORD seconds = 0;
        const DWORD read = battery ? PowerReadDCValueIndex(nullptr, scheme, &GUID_VIDEO_SUBGROUP, &GUID_VIDEO_POWERDOWN_TIMEOUT, &seconds)
            : PowerReadACValueIndex(nullptr, scheme, &GUID_VIDEO_SUBGROUP, &GUID_VIDEO_POWERDOWN_TIMEOUT, &seconds);
        LocalFree(scheme);
        return read == ERROR_SUCCESS ? seconds : 0;
    }

    void Corner(const std::wstring& text)
    {
        g_corner = text;
        g_cornerUntil = Now() + 6000;
        ClipSync(); // a clip waits under the notice, as under a toast
        InvalidateRect(g_window, nullptr, FALSE);
    }

    void Paint(bool hidden = false)
    {
        if (!hidden && !Shown()) return;
        RECT rc{};
        GetClientRect(g_window, &rc);
        const auto size = D2D1::SizeU(rc.right, rc.bottom);
        if (!size.width || !size.height) return;
        if (!g_target)
        {
            // 96 DPI: the scene scales itself by the screen's height, in pixels. Presented at once: the pace of the frames is the
            // desktop's composition (below), the same on a hardware and on a software target.
            if (FAILED(g_painter->Factory()->CreateHwndRenderTarget(D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_DEFAULT,
                D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE), 96, 96),
                D2D1::HwndRenderTargetProperties(g_window, size, D2D1_PRESENT_OPTIONS_IMMEDIATELY), g_target.put()))) return;
        }
        else if (const auto has = g_target->GetPixelSize(); has.width != size.width || has.height != size.height) g_target->Resize(size);

        const double now = Now();
        Tick(now);
        const bool front = Front(), animate = g_animate && front, moving = Moving(g_motion, now, g_animate, front);

        Scene scene;
        scene.S = &g_state;
        scene.Width = static_cast<float>(size.width);
        scene.Height = static_cast<float>(size.height);
        scene.Scroll = ScrollAt(g_motion, now, animate);
        for (int i = 0; i < static_cast<int>(Moved::Count); i++) scene.Moves[i] = Progress(g_motion, static_cast<Moved>(i), now, animate);
        scene.BehindFrom = g_motion.BehindFrom;
        scene.GlowFrom = g_motion.GlowFrom;
        scene.Leaving = Leaving(g_motion, now);
        scene.Toast = g_toast;
        scene.Corner = g_corner;
        scene.Dim = g_state.Dim ? 1.0f : 0.0f;
        scene.Clock = g_clock;
        scene.Now = time(nullptr);
        tm local{};
        localtime_s(&local, &scene.Now);
        scene.Offset = static_cast<int>((_mkgmtime(&local) - scene.Now) / 60);
        g_target->BeginDraw();
        g_painter->Draw(g_target.get(), scene, &g_boxes);
        if (g_target->EndDraw() == D2DERR_RECREATE_TARGET)
        {
            g_painter->Drop();
            g_target = nullptr;
            InvalidateRect(g_window, nullptr, FALSE);
            return;
        }
        if (!moving)
        {
            g_frameAt = 0;
            ValidateRect(g_window, nullptr);
            return;
        }
        // While something moves: one frame for each composition of the desktop, which Windows makes at the screen's refresh rate.
        // Where it doesn't make this wait (the screen off, a remote session), a short sleep keeps the loop from spinning.
        const double drawn = Now();
        DwmFlush();
        double after = Now();
        if (after - drawn < 1)
        {
            Sleep(1);
            after = Now();
        }
        if (g_frameAt > 0)
        {
            g_frames++;
            g_movedMs += after - g_frameAt;
            g_drawMs += drawn - now;
        }
        g_frameAt = after;
        InvalidateRect(g_window, nullptr, FALSE); // the next frame, after the messages that wait: a button pressed comes first
    }

    // ---------- the menu's sounds ----------
    // Each is a WAV file made in memory once (WaveFile) and given to Windows' PlaySound, which plays on the default output at
    // Windows' own volume. Asked from a thread of its own: the window never waits for the sound device. One at a time: a newer
    // sound cuts the one still playing, as it should when the focus moves fast.
    // The user's own key. The switch "Menu sounds" is DWORD Sounds there (absent: on), and the choice "Opening sound" DWORD
    // OpenSound (1: the other one; absent or anything else: the default). The shortcut's request to the engine is QWORD OpenAsked
    // (wWinMain).
    const wchar_t* const CouchKey = L"Software\\TheKOS\\Couch";
    std::vector<unsigned char>* g_waves; // never freed: Windows may still be playing one as the process ends
    std::atomic<int> g_cue;
    HANDLE g_cueAsked;

    void StartSounds()
    {
        g_waves = new std::vector<unsigned char>[CueCount];
        for (int cue = 1; cue < CueCount; cue++) g_waves[cue] = WaveFile(static_cast<Cue>(cue));
        g_cueAsked = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        if (!g_cueAsked) return;
        std::thread([]
        {
            while (WaitForSingleObject(g_cueAsked, INFINITE) == WAIT_OBJECT_0)
                if (const int cue = g_cue.exchange(0); cue > 0 && cue < CueCount && !g_waves[cue].empty())
                    PlaySoundW(reinterpret_cast<const wchar_t*>(g_waves[cue].data()), nullptr, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
        }).detach();
    }

    /// Plays, once, the sound the last press or line asked for; nothing while the menu's sounds are off.
    void Hear()
    {
        const auto cue = Audible(g_state);
        g_state.Sound = Cue::None;
        if (cue == Cue::None || !g_cueAsked) return;
        g_cue = static_cast<int>(cue);
        SetEvent(g_cueAsked);
    }

    // ---------- Steam's overlay (the controllers' card) ----------
    // Steam's own: its key in the user's registry (where it is, who is signed in, the game it runs), its steam.exe among this
    // session's processes (the key's process id was seen 0 with Steam open), its "-shutdown" and its settings file
    // (SteamOverlay.h). This process has no administrator rights.
    const wchar_t* const SteamKey = L"Software\\Valve\\Steam", * const SteamNow = L"Software\\Valve\\Steam\\ActiveProcess";
    std::atomic<bool> g_steamBusy;
    std::atomic<int> g_steamResult{ -1 };
    bool g_steamOn, g_steamRead; // what was asked; the switch was read for the card that is up

    DWORD SteamNumber(const wchar_t* key, const wchar_t* name)
    {
        DWORD value = 0, size = sizeof value;
        return RegGetValueW(HKEY_CURRENT_USER, key, name, RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS ? value : 0;
    }

    /// A steam.exe of this session runs. One that can be asked for its image must be the one in Steam's folder; one that can't
    /// (run with administrator rights, as with UAC off) is taken by its name. ifUnknown: said when the processes can't be listed.
    bool SteamRuns(const std::wstring& exe, bool ifUnknown = false)
    {
        DWORD mine = 0;
        ProcessIdToSessionId(GetCurrentProcessId(), &mine);
        const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == INVALID_HANDLE_VALUE) return ifUnknown;
        bool found = false;
        PROCESSENTRY32W entry{ sizeof entry };
        for (BOOL more = Process32FirstW(snapshot, &entry); more && !found; more = Process32NextW(snapshot, &entry))
        {
            DWORD session = 0;
            if (_wcsicmp(entry.szExeFile, L"steam.exe") != 0 || !ProcessIdToSessionId(entry.th32ProcessID, &session) || session != mine) continue;
            found = true;
            const HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, entry.th32ProcessID);
            if (!process) continue;
            wchar_t image[MAX_PATH]{};
            DWORD length = MAX_PATH;
            if (QueryFullProcessImageNameW(process, 0, image, &length)) found = CompareStringOrdinal(image, -1, exe.c_str(), -1, TRUE) == CSTR_EQUAL;
            CloseHandle(process);
        }
        CloseHandle(snapshot);
        return found;
    }

    /// Starts a program through Explorer, as a double click would: with Explorer's rights, and outside this process's job,
    /// which ends with couch mode and would take Steam with it.
    bool StartFromExplorer(const std::wstring& file, const wchar_t* arguments)
    {
        try
        {
            const auto windows = winrt::create_instance<IShellWindows>(__uuidof(ShellWindows), CLSCTX_LOCAL_SERVER);
            VARIANT empty{};
            long window = 0;
            winrt::com_ptr<IDispatch> desktop, background, application;
            if (windows->FindWindowSW(&empty, &empty, SWC_DESKTOP, &window, SWFO_NEEDDISPATCH, desktop.put()) != S_OK) return false;
            winrt::com_ptr<IShellBrowser> browser;
            winrt::check_hresult(IUnknown_QueryService(desktop.get(), SID_STopLevelBrowser, IID_PPV_ARGS(browser.put())));
            winrt::com_ptr<IShellView> view;
            winrt::check_hresult(browser->QueryActiveShellView(view.put()));
            winrt::check_hresult(view->GetItemObject(SVGIO_BACKGROUND, IID_PPV_ARGS(background.put())));
            winrt::check_hresult(background.as<IShellFolderViewDual>()->get_Application(application.put()));
            const BSTR path = SysAllocString(file.c_str());
            VARIANT args{}, none{}, show{};
            args.vt = VT_BSTR;
            args.bstrVal = SysAllocString(arguments);
            show.vt = VT_I4;
            show.lVal = SW_SHOWNORMAL;
            const HRESULT started = application.as<IShellDispatch2>()->ShellExecute(path, args, none, none, show);
            VariantClear(&args);
            SysFreeString(path);
            return started == S_OK;
        }
        catch (...) { return false; }
    }

    Steam RealSteam()
    {
        wchar_t folder[MAX_PATH]{};
        DWORD size = sizeof folder;
        if (RegGetValueW(HKEY_CURRENT_USER, SteamKey, L"SteamPath", RRF_RT_REG_SZ, nullptr, folder, &size) != ERROR_SUCCESS) folder[0] = 0;
        const auto path = SteamFolder(folder);
        const auto exe = path + L"\\steam.exe";
        Steam steam;
        if (!path.empty() && SteamRuns(exe)) steam.File = SettingsFile(path, SteamNumber(SteamNow, L"ActiveUser"));
        steam.GameRunning = [] { return SteamNumber(SteamKey, L"RunningAppID") != 0; };
        steam.Close = [exe]
        {
            // through Explorer too: "-shutdown" then runs as Steam itself does (with UAC off, with administrator rights, which
            // this process hasn't)
            if (!StartFromExplorer(exe, L"-shutdown")) return false;
            for (int i = 0; i < 240 && SteamRuns(exe, true); i++) Sleep(250);
            return !SteamRuns(exe, true); // not known to have ended: nothing is written
        };
        steam.Start = [exe] { return StartFromExplorer(exe, L"-silent"); };
        return steam;
    }

    int ReadSteamOverlay()
    {
        const auto file = RealSteam().File;
        if (file.empty()) return OverlayClosed;
        const auto bytes = ReadBytes(file);
        return bytes ? OverlayIn(*bytes) : OverlayUnknown;
    }

    /// The switch is read as the controllers' card comes up.
    void SteamSync()
    {
        const bool card = g_state.Note == Notice::Pads || g_state.Note == Notice::SteamOverlay;
        if (card && !g_steamRead && !g_steamBusy) g_state.Overlay = ReadSteamOverlay();
        g_steamRead = card;
    }

    /// After anything changed the state: what changed starts moving to its new place or look.
    void Changed()
    {
        Clamp(g_state);
        SteamSync();
        Follow(g_motion, g_state, Now(), g_animate && Front());
        ClipSync();
        InvalidateRect(g_window, nullptr, FALSE);
    }

    void Toast(const wchar_t* text)
    {
        g_toast = text;
        const double now = Now();
        g_toastUntil = now + (std::min)(7000.0, 1600 + 45.0 * g_toast.size()); // the preview's 1.6 s, longer for a longer text
        Begin(g_motion, Moved::Toast, now);
        ClipSync();
        InvalidateRect(g_window, nullptr, FALSE);
    }

    /// What may have changed while the window was hidden: the language, the animations switch, the menu's sounds, the favorites,
    /// the screen.
    void Refresh()
    {
        wchar_t language[8] = L"";
        DWORD size = sizeof language;
        Text::Portuguese = RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS", L"Language", RRF_RT_REG_SZ, nullptr, language, &size) == ERROR_SUCCESS && wcscmp(language, L"pt-BR") == 0;
        DWORD sounds = 0, soundsSize = sizeof sounds, opening = 0, openingSize = sizeof opening;
        const bool soundsFound = RegGetValueW(HKEY_CURRENT_USER, CouchKey, L"Sounds", RRF_RT_REG_DWORD, nullptr, &sounds, &soundsSize) == ERROR_SUCCESS;
        const bool openingFound = RegGetValueW(HKEY_CURRENT_USER, CouchKey, L"OpenSound", RRF_RT_REG_DWORD, nullptr, &opening, &openingSize) == ERROR_SUCCESS;
        Kept(g_state, soundsFound, sounds, openingFound, opening); // the rule is the model's, where the tests reach it
        DWORD abc = 0, abcSize = sizeof abc; // the keyboard's letters as ABC (absent: QWERTY)
        g_state.Abc = RegGetValueW(HKEY_CURRENT_USER, CouchKey, L"KeysAbc", RRF_RT_REG_DWORD, nullptr, &abc, &abcSize) == ERROR_SUCCESS && abc == 1;
        DWORD dim = 5, dimSize = sizeof dim; // the toolbox's "darken when idle", in minutes (absent: 5; 0: never)
        if (RegGetValueW(HKEY_CURRENT_USER, CouchKey, L"DimMinutes", RRF_RT_REG_DWORD, nullptr, &dim, &dimSize) != ERROR_SUCCESS || dim > 120) dim = 5;
        g_dimAfter = DimAfterMs(static_cast<int>(dim), ScreenOffSeconds());
        g_animate = KosStart::AnimationsOn(KosStart::Config{}, ReadText(Local(L"\\KOS\\Toolbox\\settings.json")));
        g_state.Favorites = FavoriteIds(ReadText(StartConfig()));
        g_state.Hidden = HiddenIds(ReadText(StartConfig()));
        MONITORINFO monitor{ sizeof monitor };
        GetMonitorInfoW(MonitorFromPoint({ 0, 0 }, MONITOR_DEFAULTTOPRIMARY), &monitor);
        const auto& r = monitor.rcMonitor;
        SetWindowPos(g_window, nullptr, r.left, r.top, r.right - r.left, r.bottom - r.top, SWP_NOZORDER | SWP_NOACTIVATE);
        g_state.Cols = Columns(static_cast<float>(r.right - r.left), static_cast<float>(r.bottom - r.top));
        g_state.CaptureCols = CaptureColumns(static_cast<float>(r.right - r.left), static_cast<float>(r.bottom - r.top));
        Clamp(g_state);
    }

    void Show()
    {
        Refresh();
        g_lastInput = Now();
        g_state.Dim = false;
        Rest(g_motion, g_state);
        KillTimer(g_window, LeaveTimer);
        // Still behind another window (the engine brings this one to the front on "shown"): the scene waits in the dark for that, and
        // comes out of it in front of the user, not behind what they are looking at. OpenTimer ends a wait nothing else ends.
        if (g_animate && !Front())
        {
            Opening(g_motion, Now());
            SetTimer(g_window, OpenTimer, static_cast<UINT>(WaitMs), nullptr);
        }
        if (!Shown()) ShowWindow(g_window, SW_SHOWNA);
        Paint(); // the first frame is there before the window comes to the front
        SetForegroundWindow(g_window); // when Windows allows it; the engine brings it to the front on "shown" either way
        Send(L"shown");
    }

    /// leaving: the user left couch mode (the engine doesn't bring it back when a game closes).
    void Hide(bool leaving)
    {
        if (!Shown()) return;
        for (const auto timer : { TickTimer, OpenTimer, LeaveTimer }) KillTimer(g_window, timer);
        Frames();
        ShowWindow(g_window, SW_HIDE);
        Rest(g_motion, g_state); // no move is left half-way, and the going away after Play is over
        g_state.Note = Notice::None;
        g_toast.clear();
        g_painter->Drop(); // a hidden window keeps no covers
        ClipSync();        // and plays no clip
        if (leaving) Send(L"left");
    }

    void ToggleFavorite(const std::wstring& id)
    {
        bool unread = false;
        auto config = ReadText(StartConfig(), &unread);
        if (unread) { Toast(Text::ActionFailed()); return; } // never KOS Start's pins and layout replaced by the defaults plus one game
        const int result = KosCouch::ToggleFavorite(config, id);
        if (result < 0) Toast(Text::PinsFull());
        else if (!WriteText(StartConfig(), config)) Toast(Text::ActionFailed());
        g_state.Favorites = FavoriteIds(ReadText(StartConfig()));
    }

    /// Hides a game from the grid, or shows it again: kept in KOS Start's config, beside the pins.
    void ToggleHidden(const std::wstring& id)
    {
        bool unread = false;
        auto config = ReadText(StartConfig(), &unread);
        if (unread) { Toast(Text::ActionFailed()); return; } // as ToggleFavorite: never KOS Start's own choices replaced
        const int result = KosCouch::ToggleHidden(config, id);
        if (result < 0) Toast(Text::HiddenFull());
        else if (!WriteText(StartConfig(), config)) Toast(Text::ActionFailed());
        else Toast(result ? Text::HiddenNow() : Text::ShownAgain());
        g_state.Hidden = HiddenIds(ReadText(StartConfig()));
        Clamp(g_state);
    }

    /// Uninstalls the Game Bar for this user, the way KOS Toolbox removes a Store app (Windows' package manager); the result comes
    /// back as a message. On a thread of its own: it can take seconds.
    void RemoveGameBar()
    {
        std::thread([window = g_window]
        {
            bool removed = false;
            try
            {
                winrt::init_apartment();
                const winrt::Windows::Management::Deployment::PackageManager manager;
                for (const auto& package : manager.FindPackagesForUser(L"", GameBarFamily))
                    removed = manager.RemovePackageAsync(package.Id().FullName()).get().ExtendedErrorCode() >= 0;
            }
            catch (...) { removed = false; }
            // Windows' switch for the logo button goes off with it: left on, each press would ask for an app to open "ms-gamingoverlay".
            if (const DWORD off = 0; removed) RegSetKeyValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\GameBar", L"UseNexusForGameBarEnabled", REG_DWORD, &off, sizeof off);
            PostMessageW(window, WmGameBar, removed, 0);
        }).detach();
    }

    /// Closes Steam, switches its overlay and opens it again, on a thread of its own: it takes seconds. The result comes back as
    /// a message that carries nothing (any program can post one).
    void SwitchSteamOverlay(bool on)
    {
        if (g_state.Running && g_state.Now.Launcher == L"Steam") { Toast(Text::OverlayGame()); return; }
        if (g_steamBusy.exchange(true)) return;
        g_steamOn = on;
        g_state.Overlay = OverlayBusy;
        std::thread([window = g_window, on]
        {
            auto result = OverlayResult::NotWritten;
            try
            {
                winrt::init_apartment();
                result = SwitchOverlay(RealSteam(), on);
            }
            catch (...) {} // out of memory, or no apartment: every Windows call here says by its result; said as "not changed"
            g_steamResult = static_cast<int>(result);
            PostMessageW(window, WmSteam, 0, 0);
        }).detach();
    }

    void SteamSwitched()
    {
        const int result = g_steamResult.exchange(-1);
        if (result < 0) return; // not this app's own thread's
        g_steamBusy = false;
        const auto done = static_cast<OverlayResult>(result);
        const bool written = done == OverlayResult::Done || done == OverlayResult::NotReopened;
        g_state.Overlay = written ? g_steamOn : ReadSteamOverlay(); // Steam is still starting: what was written is what it is
        Toast(done == OverlayResult::Done ? (g_steamOn ? Text::OverlayDoneOn() : Text::OverlayDoneOff())
            : done == OverlayResult::NotOpen ? Text::OverlayNotOpen() : done == OverlayResult::GameRunning ? Text::OverlayGame()
            : done == OverlayResult::NotClosed ? Text::OverlayNotClosed() : done == OverlayResult::NotReopened ? Text::OverlayNotReopened() : Text::OverlayNotWritten());
        Changed();
    }

    void Do(const Action& action)
    {
        // After Play the scene goes away before the window hides, unless nothing moves (the animations off, or not in front).
        const bool leaving = action.What == Act::Play && g_animate && Front();
        // The engine starts the viewer, and this window is the one in front: whichever program shows the capture may take the
        // front from it (asked before the engine is, so the viewer never comes up behind the couch). The same for a game's or its
        // launcher's window, while the scene is still going away. Any program, not one: the engine starts it, so there is no process
        // to name here, and a game's window is rarely the process that was started. Until the next key or button another program
        // could take the front in that moment, as one can whenever the user starts something.
        if (action.What == Act::OpenCapture || leaving) AllowSetForegroundWindow(ASFW_ANY);
        Send(Verb(action));
        switch (action.What)
        {
        case Act::Play: // the launcher's own windows and the game come up on the desktop
            if (!leaving) { Hide(false); break; }
            // The engine was asked already: only the hiding waits, and for the clock, never for a frame. A frame that failed or was
            // skipped can't leave couch mode over the game.
            Leave(g_motion, Now());
            SetTimer(g_window, LeaveTimer, static_cast<UINT>(LeaveMs), nullptr);
            break;
        case Act::Exit: Hide(true); break;
        case Act::CloseGame: Toast(Text::GameClosing()); break;
        case Act::Favorite: ToggleFavorite(action.Text); break;
        case Act::Hide: ToggleHidden(action.Text); break;
        case Act::GameBarRemove: RemoveGameBar(); break;
        case Act::SteamOverlay: SwitchSteamOverlay(action.Value != 0); break;
        case Act::SteamBusy: Toast(Text::OverlayWait()); break;
        case Act::Sounds: case Act::OpenSound: case Act::KeyLayout: // kept for the next time couch mode opens (Refresh); where it can't be written, the default is back then
        {
            const DWORD on = action.Value != 0;
            RegSetKeyValueW(HKEY_CURRENT_USER, CouchKey, action.What == Act::Sounds ? L"Sounds" : action.What == Act::OpenSound ? L"OpenSound" : L"KeysAbc", REG_DWORD, &on, sizeof on);
            break;
        }
        case Act::ClipPlay: // A on a clip: play or pause; from its end, again from its start
            if (!g_player.IsOpen()) break;
            if (g_player.Ended())
            {
                g_player.Seek(0, true);
                g_clipPlay = true;
            }
            else g_clipPlay = !g_clipPlay;
            ClipWake(1500);
            ClipSync(); // a press from the engine's line that changes nothing in the model is followed by no Changed()
            break;
        case Act::ClipSeek: // left and right on a clip: that many seconds back or on
            if (!g_player.IsOpen() || g_player.Length() <= 0) break; // its length isn't known yet: nowhere to go
            g_player.Seek(std::clamp(g_player.Time() + action.Value, 0.0, g_player.Length()), true);
            ClipWake(1500);
            break;
        default: break;
        }
    }

    /// Play was pressed and the scene is going away: no button does anything until the window hides.
    bool Leaves() { return g_motion.Left > Never; }

    bool g_fieldSent = false;

    /// Tells the engine when the text field opens or closes: a paired phone types only while it is open and the window in front.
    void FieldSync()
    {
        const bool open = FieldOpen(g_state) && GetForegroundWindow() == g_window;
        if (open == g_fieldSent) return;
        g_fieldSent = open;
        Send(open ? L"field\t1" : L"field\t0");
    }

    /// The clipboard's text into the open field (Ctrl+V).
    void Paste()
    {
        if (!OpenClipboard(g_window)) return;
        if (const HANDLE data = GetClipboardData(CF_UNICODETEXT))
            if (const auto text = static_cast<const wchar_t*>(GlobalLock(data)))
            {
                SetQuery(g_state, g_state.Query + std::wstring(text, wcsnlen(text, (std::min)(GlobalSize(data) / sizeof(wchar_t), MaxQuery))));
                GlobalUnlock(data);
            }
        CloseClipboard();
    }

    void Pressed(Button button)
    {
        if (Leaves()) return;
        Touched(false);
        Do(Press(g_state, button));
        Changed();
        Hear();
    }

    void Line(const std::wstring& line)
    {
        if ((!Shown() || Leaves()) && line.rfind(L"pad\t", 0) == 0) return; // a button is for a window that can be seen, and is staying
        if (line.rfind(L"pad\t", 0) == 0) Touched(true); // the first button on a dark window only wakes it (Press)
        if (line.rfind(L"typed\t", 0) == 0 && GetForegroundWindow() != g_window) return; // a phone types only into the field in front
        if (line.rfind(L"padtest\t", 0) == 0) Touched(true); // a controller under test is one in use: the window doesn't darken over it
        const auto step = Feed(g_state, line);
        if (step.Quit) { DestroyWindow(g_window); return; }
        if (step.Hide) Hide(false);
        if (step.Show) Show();
        if (step.Toast) Toast(step.Toast);
        if (!step.Said.empty()) Toast(step.Said.c_str());
        if (!step.Corner.empty()) Corner(step.Corner);
        if (line.rfind(L"pad\t", 0) == 0 && !g_noCursor) { g_noCursor = true; SetCursor(nullptr); } // a controller in hand: no mouse pointer over the TV
        Do(step.Do);
        if (step.Changed && Shown()) Changed();
        if (Shown() || step.Do.What == Act::Exit || step.Do.What == Act::Back) Hear(); // never from behind a game, but for the press that leaves
        else g_state.Sound = Cue::None;
    }

    /// A click is the focus put there and A; on a value changed with left and right, the side of its row that was clicked
    /// (ClickControl: the mouse changes it at once, with nothing taken).
    void Click(int x, int y)
    {
        if (Leaves()) return;
        Touched(false);
        if (Wake(g_state)) { Changed(); return; } // the first click on a dark window only wakes it
        for (auto box = g_boxes.rbegin(); box != g_boxes.rend(); ++box) // the last drawn lies on top
        {
            if (x < box->Left || x >= box->Right || y < box->Top || y >= box->Bottom) continue;
            if (g_state.Note != Notice::None && box->What != Part::NoticeButton) return; // an open notice takes every press
            auto button = Button::A;
            if (box->What != Part::Key) g_state.Typing = false; // a click elsewhere leaves the search field (on its chip, A opens it again)
            switch (box->What)
            {
            case Part::Tab:
                if (box->Focus) { Changed(); return; } // the search field may have just closed
                Do(OpenTab(g_state, box->Index));
                Changed();
                Hear();
                return;
            case Part::Capture: g_state.Ki = box->Index; break;
            case Part::HeroButton: g_state.In = Zone::Hero; g_state.Hi = box->Index; break;
            case Part::Filter: g_state.In = Zone::Filters; g_state.Fi = box->Index; break;
            case Part::Cover: g_state.In = Zone::Grid; g_state.Gi = box->Index; break;
            case Part::PageButton:
                g_state.Di = box->Index;
                // a setting's row: the side clicked, as a control's value (down on the left, up on the right)
                if (box->Index >= SheetFps && box->Index < SheetCaptures) button = x >= box->Left + (box->Right - box->Left) * 0.75f ? Button::Right : Button::Left;
                break;
            case Part::NoticeButton: g_state.*NoteRow(g_state) = box->Index; break;
            case Part::Key:
                if (box->Index < 0) return;
                g_state.Key = box->Index;
                break;
            case Part::Control:
                Do(ClickControl(g_state, box->Index, x >= box->Left + (box->Right - box->Left) * 0.75f));
                Changed();
                Hear();
                return;
            }
            Pressed(button);
            return;
        }
    }

    bool Key(WPARAM key)
    {
        // in the search field these are text, or erase it (WM_CHAR takes them)
        if (FieldOpen(g_state) && (key == VK_BACK || key == VK_SPACE || key == 'X' || key == 'Y' || key == 'Q' || key == 'E')) return true;
        // a real keyboard's key puts the one on the screen away (it types by itself, and its arrows and Enter go to the games);
        // a key that does nothing here (Shift, a volume key) leaves it up
        const auto press = [](Button button) { g_state.Keys = false; Pressed(button); return true; };
        switch (key)
        {
        case VK_UP: return press(Button::Up);
        case VK_DOWN: return press(Button::Down);
        case VK_LEFT: return press(Button::Left);
        case VK_RIGHT: return press(Button::Right);
        case VK_RETURN: case VK_SPACE: return press(Button::A);
        case VK_ESCAPE: case VK_BACK: return press(Button::B);
        case 'X': return press(Button::X);
        case 'Y': return press(Button::Y);
        case 'Q': case VK_PRIOR: return press(Button::LB);
        case 'E': case VK_NEXT: case VK_TAB: return press(Button::RB);
        default: return false;
        }
    }

    LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
        case WM_PAINT: // valid first: Paint leaves it invalid again while something moves, and that is the next frame
            ValidateRect(window, nullptr);
            Paint();
            return 0;
        case WM_ERASEBKGND: return 1;
        case WM_ACTIVATE:
            if (LOWORD(wParam) == WA_INACTIVE) // behind another window (a game): no timer, and no frame but for what the engine says changed
            {
                if (g_fieldSent) { g_fieldSent = false; Send(L"field\t0"); } // behind a game no phone types here
                KillTimer(window, TickTimer);
                Frames();
                if (g_player.IsOpen()) // behind another window no clip plays (Windows may still name this one as in front here): A plays it again
                {
                    g_clipPlay = false;
                    g_player.Pause();
                    ClipWake();
                    ClipSay();
                }
                break;
            }
            if (Shown())
            {
                KillTimer(window, OpenTimer);
                Fronted(g_motion, Now()); // an opening that waited in the dark comes out of it now
                g_lastInput = Now();      // back in front (from a game, say): the idle time starts here, not when it was last used
                SetTimer(window, TickTimer, 1000, nullptr);
                InvalidateRect(window, nullptr, FALSE); // the clock, and what stopped half-way
            }
            // back in front on the Captures tab or in its viewer (from the app that showed one, or from the game): what was saved
            // meanwhile is listed
            if (g_state.On == Screen::Captures || g_state.On == Screen::Viewer) Send(L"captures");
            break;
        case WM_KEYDOWN:
        {
            const bool was = FieldOpen(g_state);
            if (!Key(wParam)) break;
            // the key that opened the search (Space, on its chip) has its character on the way (TranslateMessage): it is no text
            if (MSG typed; !was && FieldOpen(g_state)) PeekMessageW(&typed, window, WM_CHAR, WM_CHAR, PM_REMOVE);
            return 0;
        }
        case WM_CHAR:
            if (!FieldOpen(g_state) || Leaves()) break;
            if (wParam != 22 && wParam != 8 && wParam < 32) return 0; // another Ctrl shortcut: nothing changes
            g_state.Keys = false;
            if (wParam == 22) Paste();
            else TypeChar(g_state, static_cast<wchar_t>(wParam));
            Touched(false);
            Changed();
            return 0;
        case WM_LBUTTONUP: Click(GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)); return 0;
        case WM_RBUTTONUP: Pressed(Button::B); return 0;
        case WM_MOUSEWHEEL: Pressed(GET_WHEEL_DELTA_WPARAM(wParam) > 0 ? Button::Up : Button::Down); return 0;
        case WM_MOUSEMOVE:
            if (const POINT at{ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) }; at.x != g_mouse.x || at.y != g_mouse.y) // a real move, not the window appearing under the pointer
            {
                if (g_mouse.x >= 0)
                {
                    g_noCursor = false;
                    Touched(false);
                    if (Wake(g_state)) Changed();
                }
                g_mouse = at;
            }
            break;
        case WM_SETCURSOR:
            if (LOWORD(lParam) == HTCLIENT) { SetCursor(g_noCursor ? nullptr : LoadCursorW(nullptr, MAKEINTRESOURCEW(32512))); return TRUE; }
            break;
        case WM_TIMER:
            if (wParam == TickTimer && Tick(Now())) InvalidateRect(window, nullptr, FALSE); // the minute turned (the clock, "running for"), or the toast is over
            else if (wParam == OpenTimer) // the window never came to the front: the scene is shown whole, behind whatever is there
            {
                KillTimer(window, OpenTimer);
                g_motion.Waits = Never;
                InvalidateRect(window, nullptr, FALSE);
            }
            else if (wParam == LeaveTimer) Hide(false); // the scene has gone away: the launcher's own windows and the game come up on the desktop
            return 0;
        case WM_DISPLAYCHANGE:
            if (Shown())
            {
                ClipClose(); // shortcut: a clip starts again at the screen's new size, keep its place if that ever matters
                Refresh();
                Changed();
            }
            return 0;
        case WmLine:
            for (;;) // every line that waits: a message posted by another program finds none, or hurries one along
            {
                std::wstring line;
                {
                    const std::lock_guard lock(g_linesLock);
                    if (g_lines.empty()) return 0;
                    line = std::move(g_lines.front());
                    g_lines.pop_front();
                }
                Line(line);
            }
        case WmPicture: InvalidateRect(window, nullptr, FALSE); return 0; // a thumbnail is ready (anyone may post this: it only draws)
        case WmFrame: // the ticker's, once for each of the screen's refreshes while a clip may have a new frame (it only draws, too)
            g_framePending = false;
            if (g_player.IsOpen() && IsWindowVisible(g_clipWindow) && (g_player.NewFrame() || !g_clipDrawn)) ClipDraw();
            ClipWake();
            ClipSay();
            return 0;
        case WmClip: // the player's, from its own threads, for the clip wParam counts. One another program posts can at most stop the clip shown.
            if (wParam != g_clipOpened || !g_player.IsOpen()) return 0;
            switch (static_cast<KosVideo::Player::Event>(lParam))
            {
            case KosVideo::Player::Event::Failed: ClipFail(); return 0;
            case KosVideo::Player::Event::Ready: // a file Windows reads but has no decoder for (its sound alone would play): said as one that can't be played
                if (!g_player.HasVideo()) { ClipFail(); return 0; }
                break;
            case KosVideo::Player::Event::Ended: g_clipPlay = false; break; // A plays it again, from its start
            default: break;
            }
            g_clipDrawn = false;
            ClipWake(1500);
            ClipSync();
            return 0;
        case WmGameBar: Toast(wParam ? Text::GameBarRemoved() : Text::GameBarRemoveFailed()); return 0;
        case WmSteam: SteamSwitched(); return 0;
        case WmOpen:
            if (Shown()) SetForegroundWindow(window); // behind another window: the shortcut's start gave this process the right
            Send(L"open");
            return 0;
        case WM_CLOSE: Hide(true); return 0; // Alt+F4 leaves couch mode; the process stays for the next opening
        case WmGone: DestroyWindow(window); return 0;
        case WM_DESTROY:
            ClipClose(); // the player ends here, not while the process is being torn down
            PostQuitMessage(0);
            return 0;
        default: break;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    /// The Start menu shortcut ("KOS Couch"), for this user: the way into couch mode without a controller.
    bool Shortcut(bool make)
    {
        wchar_t* programs = nullptr;
        if (FAILED(SHGetKnownFolderPath(FOLDERID_Programs, 0, nullptr, &programs))) return false;
        const auto link = std::wstring(programs) + L"\\" + Text::AppName.En + L".lnk";
        CoTaskMemFree(programs);
        if (!make) return DeleteFileW(link.c_str()) || GetLastError() == ERROR_FILE_NOT_FOUND;
        wchar_t exe[MAX_PATH]{};
        if (!GetModuleFileNameW(nullptr, exe, MAX_PATH)) return false;
        winrt::com_ptr<IShellLinkW> shell;
        if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(shell.put())))) return false;
        const auto file = shell.try_as<IPersistFile>();
        return file && SUCCEEDED(shell->SetPath(exe)) && SUCCEEDED(shell->SetDescription(Text::AppName.En)) && SUCCEEDED(file->Save(link.c_str(), TRUE));
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, LPWSTR, int)
{
    int count = 0;
    const auto args = CommandLineToArgvW(GetCommandLineW(), &count);
    std::wstring in, out, verb;
    for (int i = 1; args && i < count; i++)
    {
        const std::wstring arg = args[i];
        if (arg == L"--pipe-in" && i + 1 < count) in = args[++i];
        else if (arg == L"--pipe-out" && i + 1 < count) out = args[++i];
        else verb = arg;
    }
    LocalFree(args);
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 1;
    if (verb == L"--register" || verb == L"--unregister") return Shortcut(verb == L"--register") ? 0 : 1;
    if (in.empty() || out.empty())
    {
        // The shortcut: the one couch mode window is the instance the engine started. This asks it to open (it asks the engine) and
        // lends it this process's right to come to the front. Couch mode off: no such window, nothing happens (on only with a
        // controller connected, and closed: see below). Every window of the
        // class whose process runs this same program file is asked, and no other: a window another program made under that name
        // neither hides the engine's instance nor is lent the right to come to the front.
        wchar_t self[MAX_PATH]{};
        if (!GetModuleFileNameW(nullptr, self, MAX_PATH)) return 1;
        bool asked = false;
        for (HWND found = nullptr; (found = FindWindowExW(nullptr, found, WindowClass, nullptr)) != nullptr;)
        {
            DWORD pid = 0;
            GetWindowThreadProcessId(found, &pid);
            const HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
            if (!process) continue;
            wchar_t path[MAX_PATH]{};
            DWORD length = MAX_PATH;
            const bool same = QueryFullProcessImageNameW(process, 0, path, &length) && _wcsicmp(path, self) == 0;
            CloseHandle(process);
            if (!same) continue;
            AllowSetForegroundWindow(pid);
            asked |= PostMessageW(found, WmOpen, 0, 0) != 0;
        }
        if (!asked)
        {
            // No window to ask. On only with a controller connected, the engine keeps this program closed until one is: it is asked
            // instead, through the couch's registry key (the time of asking; the engine looks every two seconds, removes the value
            // and starts the app). Couch mode off, or on in the plain way: nothing is written.
            DWORD mode = 0, size = sizeof mode;
            if (RegGetValueW(HKEY_CURRENT_USER, CouchKey, L"Enabled", RRF_RT_REG_DWORD, nullptr, &mode, &size) == ERROR_SUCCESS && mode == 2)
            {
                FILETIME now{};
                GetSystemTimeAsFileTime(&now);
                const ULONGLONG time = (static_cast<ULONGLONG>(now.dwHighDateTime) << 32) | now.dwLowDateTime;
                asked = RegSetKeyValueW(HKEY_CURRENT_USER, CouchKey, L"OpenAsked", REG_QWORD, &time, sizeof time) == ERROR_SUCCESS;
            }
        }
        return asked ? 0 : 1;
    }
    g_in = OpenPipe(in, GENERIC_READ);
    g_out = OpenPipe(out, GENERIC_WRITE);
    if (g_in == INVALID_HANDLE_VALUE || g_out == INVALID_HANDLE_VALUE) return 2;

    g_painter = std::make_unique<Painter>();
    WNDCLASSEXW wc{ sizeof wc };
    wc.lpfnWndProc = WindowProc;
    wc.hInstance = instance;
    wc.lpszClassName = WindowClass;
    wc.hCursor = LoadCursorW(nullptr, MAKEINTRESOURCEW(32512));
    wc.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    RegisterClassExW(&wc);
    // WS_CLIPCHILDREN: the couch never draws over the clip's window.
    g_window = CreateWindowExW(0, WindowClass, Text::AppName.En, WS_POPUP | WS_CLIPCHILDREN, 0, 0, 0, 0, nullptr, nullptr, instance, nullptr);
    if (!g_window) return 3;
    // The clip's window (disabled: the mouse stays the couch's) and the ticker that asks, once for each of the screen's
    // refreshes while a clip may have a new frame, that the window look for it. Without either a clip says it can't be played.
    WNDCLASSEXW clip{ sizeof clip };
    clip.lpfnWndProc = ClipProc;
    clip.hInstance = instance;
    clip.lpszClassName = ClipClass;
    RegisterClassExW(&clip);
    g_clipWindow = CreateWindowExW(WS_EX_NOPARENTNOTIFY, ClipClass, nullptr, WS_CHILD | WS_DISABLED, 0, 0, 0, 0, g_window, nullptr, instance, nullptr);
    g_ticking = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (g_ticking)
        std::thread([window = g_window]
        {
            while (WaitForSingleObject(g_ticking, INFINITE) == WAIT_OBJECT_0)
            {
                if (FAILED(DwmFlush())) Sleep(8);
                if (!g_framePending.exchange(true)) PostMessageW(window, WmFrame, 0, 0);
            }
        }).detach();
    g_painter->Loaded([] { PostMessageW(g_window, WmPicture, 0, 0); }); // from the thumbnails' thread: it only says "draw again"
    ShowWindow(g_window, SW_HIDE); // a process's first ShowWindow can take its starter's show command (the engine starts this hidden): spent here
    // Everything slow happens now, hidden: the screen's size, Direct2D's device and a first frame. Showing it later is one frame.
    Refresh();
    Paint(true);
    StartSounds();
    std::thread(Reader).detach();
    Send(L"ready");
    MSG message;
    while (GetMessageW(&message, nullptr, 0, 0) > 0)
    {
        TranslateMessage(&message);
        DispatchMessageW(&message);
        FieldSync();
    }
    g_target = nullptr;
    g_painter.reset(); // its thumbnails' thread ends here, not while the process is being torn down
    return 0;
}
