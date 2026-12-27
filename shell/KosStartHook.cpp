// KOS Start's part inside Explorer, in KosShell.dll (loaded the same way, through XAML diagnostics). It takes only the Start button's
// click, and the tray's network/volume/battery button's (the quick panel, the same way) and clock's (the calendar): once the Tap has found the taskbar's Start button (Taskbar.ExperienceToggleButton LaunchListButton with the AutomationId
// StartButton), a handler on the button's own template root sees the press before the button does, and marks it handled only when
// KosStart.exe's hook thread took it (its message-only window KosStart.Claim is there, belongs to the KosStart.exe next to this DLL and
// isn't hung; that thread then hands the press to the menu, or to Windows' Start menu when the menu doesn't claim it within 250 ms and
// Windows' menu is in place). In every other case the press goes on to Windows' own Start menu: it fails open by construction, except
// that choosing KOS Start in the toolbox renames Windows' menu away (user decision, 2026-12-06), and then such a press opens nothing. (On Windows 11 the taskbar's pointer input
// doesn't pass through Explorer's message queues, so a message hook can't see it.) A Win32 (Windows 10-style) taskbar has no XAML: its
// Start button is a window of class Start inside Shell_TrayWnd (or Shell_SecondaryTrayWnd) and its mouse input is posted to the taskbar's
// thread, so KosStartClassic's message hook on that thread sees the press before the button and, taken the same way, turns it (and its
// release) into WM_NULL. The Windows key is KosStart.exe's own (a low-level keyboard hook there). A right press (no Shift) on a taskbar
// app's button goes to KosStart.exe the same way, with the app id the button names. Nothing here draws, reads files or parses what
// another program wrote; data goes out only to KosStart.exe. The one thing done for it: its taskbar menu's "Pin to taskbar" row, through
// Explorer's own pin handler (start/TaskbarPin.h) for the app of the button this DLL itself saw pressed, on a thread of its own.
#include <windows.h>
#undef GetCurrentTime
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Devices.Input.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.Input.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Input.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <winrt/Windows.UI.Xaml.Automation.Peers.h>
#include <atomic>
#include <string>
#include <memory>
#include <mutex>
#include <vector>
#include "KosStartHook.h"
#include "start/BarClick.h"
#include "start/TaskbarPin.h"
#pragma comment(lib, "shell32.lib")

using namespace winrt::Windows::UI::Xaml;

extern HMODULE g_module;

namespace
{
    const UINT g_toggle = RegisterWindowMessageW(L"KosStart.Toggle");
    std::vector<winrt::weak_ref<UIElement>> g_attached; // the template roots that have the handlers (the Tap can report a button again)
    std::mutex g_attachedLock; // each monitor's taskbar may have its own UI thread

    void StartLog(const std::wstring& line)
    {
        OutputDebugStringW((L"KosStart hook: " + line + L"\n").c_str());
#ifdef KOS_START_PROBE // VM probe build (build.cmd startprobe): also %TEMP%\KosStart-hook.txt
        wchar_t path[MAX_PATH];
        if (GetTempPathW(MAX_PATH, path) && wcscat_s(path, L"KosStart-hook.txt") == 0)
            if (auto file = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, 0, nullptr); file != INVALID_HANDLE_VALUE)
            {
                const auto text = std::to_wstring(GetTickCount64()) + L" " + std::to_wstring(GetCurrentThreadId()) + L" " + line + L"\r\n";
                const auto bytes = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, nullptr, 0, nullptr, nullptr);
                std::string utf8(bytes, '\0');
                WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, utf8.data(), bytes, nullptr, nullptr);
                DWORD written;
                WriteFile(file, utf8.data(), static_cast<DWORD>(bytes - 1), &written, nullptr);
                CloseHandle(file);
            }
#endif
    }

    /// The KosStart.exe beside this DLL (the engine's folder, admin-only): a window of that class from any other program is not answered.
    bool Trusted(DWORD pid)
    {
        // Checked on every press (no cache: a pid can be reused by another program).
        wchar_t mine[MAX_PATH], image[MAX_PATH];
        const auto length = GetModuleFileNameW(g_module, mine, MAX_PATH);
        if (!length || length >= MAX_PATH) return false;
        std::wstring expected(mine, length);
        expected = expected.substr(0, expected.find_last_of(L'\\') + 1) + L"KosStart.exe";
        const auto process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
        if (!process) return false;
        DWORD size = MAX_PATH;
        const bool ok = QueryFullProcessImageNameW(process, 0, image, &size) && CompareStringOrdinal(image, -1, expected.c_str(), -1, TRUE) == CSTR_EQUAL;
        CloseHandle(process);
        return ok;
    }

    /// Hands the Start menu to KosStart.exe: true only when its hook thread's window took the message (then the press is handled here).
    /// That thread claims the press for the menu, or opens Windows' Start menu when the menu doesn't take it in time.
    /// button: 2 the Start button, 3 the tray's network/volume/battery one, 4 its clock (the same claim; late, Windows' own open).
    bool Forward(WPARAM button = 2)
    {
#ifdef KOS_START_TEST_NOFORWARD // VM failure build: the hook is there but never hands the click over
        StartLog(L"test build: not forwarded");
        return false;
#else
        const auto claim = FindWindowExW(HWND_MESSAGE, nullptr, L"KosStart.Claim", nullptr);
        DWORD pid = 0;
        if (!claim || !GetWindowThreadProcessId(claim, &pid) || !Trusted(pid)) { StartLog(L"no KOS Start: Windows' Start menu"); return false; }
        if (IsHungAppWindow(claim)) { StartLog(L"KOS Start not answering: Windows' Start menu"); return false; }
        AllowSetForegroundWindow(pid); // Explorer just got the input: the menu may take the foreground
        LARGE_INTEGER now; // when it was pressed: only for KosStart.log's times
        QueryPerformanceCounter(&now);
        if (!PostMessageW(claim, g_toggle, button, button > 2 ? static_cast<LPARAM>(now.QuadPart) : 0)) { StartLog(L"post failed: Windows' Start menu"); return false; }
        StartLog(L"click forwarded");
        return true;
#endif
    }

    /// The button's template root, the first time it is seen (null after that, or with no template yet). Once per root: two sets of
    /// handlers would toggle twice per press (open and close at once).
    UIElement NewRoot(const FrameworkElement& button)
    {
        if (Media::VisualTreeHelper::GetChildrenCount(button) == 0) return nullptr;
        const auto root = Media::VisualTreeHelper::GetChild(button, 0).try_as<UIElement>();
        if (!root) return nullptr;
        bool seen = false;
        std::lock_guard lock(g_attachedLock);
        std::erase_if(g_attached, [&](const winrt::weak_ref<UIElement>& w)
        {
            const auto alive = w.get();
            if (alive && alive == root) seen = true;
            return !alive;
        });
        if (seen) return nullptr;
        g_attached.push_back(winrt::make_weak(root));
        return root;
    }

    /// The KosStart.Claim window of the trusted KosStart.exe (see Trusted), answering; null otherwise.
    HWND TrustedClaim(DWORD& pid)
    {
        const auto claim = FindWindowExW(HWND_MESSAGE, nullptr, L"KosStart.Claim", nullptr);
        pid = 0;
        return claim && GetWindowThreadProcessId(claim, &pid) && Trusted(pid) && !IsHungAppWindow(claim) ? claim : nullptr;
    }

    /// The app a taskbar app's button names: its automation id is "Appid: " and the id the taskbar groups its windows by ("" without).
    std::wstring ButtonAppId(const FrameworkElement& button)
    {
        static const std::wstring prefix = L"Appid: ";
        const auto peer = Automation::Peers::FrameworkElementAutomationPeer::CreatePeerForElement(button);
        const std::wstring id = peer ? std::wstring(peer.GetAutomationId()) : std::wstring();
        return id.rfind(prefix, 0) == 0 ? id.substr(prefix.size()) : std::wstring();
    }

    // ---------- "Pin to taskbar" for KosStart's taskbar menu ----------
    // The last press handed to KosStart.exe: its app (read here, from the button) and the button. At each press this DLL's pin thread
    // tells KosStart.exe what Explorer's handler offers for that app (the menu's row). A change is made only when KosStart.exe, asked
    // by this DLL through the trusted window, answers for that same press, and the button still names that app: no path or command
    // ever comes from outside.
    struct Press { long long At = 0; std::wstring Id; winrt::weak_ref<FrameworkElement> Button; winrt::Windows::System::DispatcherQueue Queue{ nullptr }; };
    Press g_press;
    std::mutex g_pressLock;
    std::atomic<HWND> g_pinWindow;
    std::atomic<bool> g_pinOff; // the shell's pin handler faulted once: no more pins in this Explorer
    const UINT g_pinMessage = RegisterWindowMessageW(L"KosShell.Pin"); // from KosStart.exe, no data: "ask me about the last press"
    constexpr UINT PinQuery = WM_APP + 1;

    __declspec(noinline) int PinCall(const wchar_t* id, int change) { return KosStart::TaskbarPin(id, change); }
    /// TaskbarPin inside Explorer: an access violation in the shell's handler ends here (-1) and pinning goes off for this Explorer
    /// (catch (...) can't see it with /EHsc), like KosDark's guard; any other fault goes on to Explorer's own crash and restart.
    int PinGuarded(const wchar_t* id, int change)
    {
        __try { return PinCall(id, change); }
        __except (GetExceptionCode() == EXCEPTION_ACCESS_VIOLATION ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) { return -1; }
    }

    void PinReport(long long at, int state, int result)
    {
        DWORD pid;
        const HWND claim = TrustedClaim(pid);
        KosStart::BarPin pin{ at, state, result };
        COPYDATASTRUCT data{ KosStart::BarPinTag, sizeof pin, &pin };
        DWORD_PTR answer = 0;
        if (claim) SendMessageTimeoutW(claim, WM_COPYDATA, reinterpret_cast<WPARAM>(g_pinWindow.load()), reinterpret_cast<LPARAM>(&data), SMTO_ABORTIFHUNG, 500, &answer);
    }

    /// What the trusted KosStart.exe asks for this press: 1 pin, 2 unpin, 0 nothing (it answers once per click on its row).
    int PinAsked(long long at)
    {
        DWORD pid;
        const HWND claim = TrustedClaim(pid);
        COPYDATASTRUCT data{ KosStart::BarAskTag, sizeof at, &at };
        DWORD_PTR answer = 0;
        if (!claim || !SendMessageTimeoutW(claim, WM_COPYDATA, reinterpret_cast<WPARAM>(g_pinWindow.load()), reinterpret_cast<LPARAM>(&data), SMTO_ABORTIFHUNG, 500, &answer)) return 0;
        return answer == 1 || answer == 2 ? static_cast<int>(answer) : 0;
    }

    /// The press's button, read again on its own thread just before the change: true when it still names the app it named at the press.
    bool SameApp(long long at, const winrt::Windows::System::DispatcherQueue& queue)
    {
        struct Check { HANDLE Done = CreateEventW(nullptr, TRUE, FALSE, nullptr); std::atomic<bool> Same{ false }; ~Check() { if (Done) CloseHandle(Done); } };
        const auto check = std::make_shared<Check>();
        try
        {
            if (!check->Done || !queue || !queue.TryEnqueue([check, at]
            {
                try
                {
                    FrameworkElement button{ nullptr };
                    std::wstring id;
                    { std::lock_guard g(g_pressLock); if (g_press.At == at) { button = g_press.Button.get(); id = g_press.Id; } }
                    check->Same = button && !id.empty() && ButtonAppId(button) == id;
                }
                catch (...) { /* inside Explorer: never throw out of a handler; Same stays false, so nothing is changed */ }
                SetEvent(check->Done);
            })) return false;
        }
        catch (...) { return false; }
        return WaitForSingleObject(check->Done, 1000) == WAIT_OBJECT_0 && check->Same;
    }

    /// The pin thread's window: PinQuery after each press (the state for the menu), KosShell.Pin when KosStart.exe's row was clicked.
    void PinMessage(UINT msg);
    LRESULT CALLBACK PinProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l)
    {
        if (msg != PinQuery && msg != g_pinMessage) return DefWindowProcW(hwnd, msg, w, l);
        try { PinMessage(msg); }
        catch (...) { /* inside Explorer: never throw out of a window procedure; this press gets no pin row */ }
        return 0;
    }

    void PinMessage(UINT msg)
    {
        long long at;
        std::wstring id;
        winrt::Windows::System::DispatcherQueue queue{ nullptr };
        { std::lock_guard g(g_pressLock); at = g_press.At; id = g_press.Id; queue = g_press.Queue; }
        if (!at || g_pinOff) return;
        int change = 0;
        if (msg == g_pinMessage)
        {
            if ((change = PinAsked(at)) == 0) return; // nothing asked for this press (or not by the trusted KosStart.exe)
            if (!SameApp(at, queue)) { StartLog(L"pin: the button doesn't name that app any more"); PinReport(at, 0, 2); return; }
        }
        const int state = PinGuarded(id.c_str(), change);
        if (state < 0) { g_pinOff = true; StartLog(L"pin: Explorer's pin handler faulted: no pin rows any more"); }
        if (change) StartLog(std::wstring(change == 1 ? L"pin " : L"unpin ") + id + (state == 3 - change ? L": done" : L": not changed"));
        PinReport(at, state < 0 ? 0 : state, change == 0 ? 0 : state == 3 - change ? 1 : 2);
    }

    DWORD WINAPI PinThread(void*)
    {
        if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 0;
        const WNDCLASSW type{ 0, PinProc, 0, 0, g_module, nullptr, nullptr, nullptr, nullptr, L"KosShell.Pin" };
        RegisterClassW(&type);
        const HWND window = CreateWindowExW(0, type.lpszClassName, nullptr, 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, g_module, nullptr);
        if (!window) { StartLog(L"pin: no window"); return 0; }
        g_pinWindow = window;
        PostMessageW(window, PinQuery, 0, 0); // the press that started this thread
        MSG m;
        while (GetMessageW(&m, nullptr, 0, 0) > 0) DispatchMessageW(&m); // for Explorer's life, like the module (pinned by Setup)
        return 0;
    }

    /// A press KosStart.exe took: kept for the pin row, whose state the pin thread finds now (started at the first press).
    void PinPress(long long at, const std::wstring& id, const FrameworkElement& button)
    {
        { std::lock_guard g(g_pressLock); g_press = { at, id, winrt::make_weak(button), winrt::Windows::System::DispatcherQueue::GetForCurrentThread() }; }
        static std::once_flag once;
        std::call_once(once, [] { if (const auto t = CreateThread(nullptr, 0, PinThread, nullptr, 0, nullptr)) CloseHandle(t); });
        if (const HWND w = g_pinWindow) PostMessageW(w, PinQuery, 0, 0);
    }

    /// Hands a right click on a taskbar app's button to KosStart.exe (a BarClick, sent: the answer says whether its menu will show).
    /// The app is the one the button itself names (ButtonAppId). A button without one isn't taken (Windows' own menu opens), nor is any
    /// press KosStart.exe doesn't answer for within 100 ms.
    bool ForwardApp(const FrameworkElement& button, const Input::PointerRoutedEventArgs& e)
    {
#ifdef KOS_START_TEST_NOFORWARD
        StartLog(L"test build: app button not forwarded");
        return false;
#else
        const std::wstring id = ButtonAppId(button);
        KosStart::BarClick click{};
        if (id.empty() || id.size() >= std::size(click.AppId)) { StartLog(L"app button without an app id: Windows' menu"); return false; }
        wcscpy_s(click.AppId, id.c_str());
        // The button on screen, from the pointer: where it is on screen and where it is inside the button.
        POINT cursor;
        const auto root = button.XamlRoot();
        if (!GetCursorPos(&cursor) || !root) return false;
        const auto at = e.GetCurrentPoint(button).Position();
        const double scale = root.RasterizationScale();
        click.X = cursor.x + static_cast<int>((button.ActualWidth() / 2 - at.X) * scale);
        click.Top = cursor.y - static_cast<int>(at.Y * scale);
        click.Bottom = click.Top + static_cast<int>(button.ActualHeight() * scale);
        LARGE_INTEGER now;
        QueryPerformanceCounter(&now);
        click.At = now.QuadPart;
        DWORD pid;
        const HWND claim = TrustedClaim(pid);
        if (!claim) { StartLog(L"no KOS Start for an app button: Windows' menu"); return false; }
        AllowSetForegroundWindow(pid); // Explorer just got the input: the menu may take the foreground
        COPYDATASTRUCT data{ KosStart::BarClickTag, sizeof click, &click };
        DWORD_PTR taken = 0;
        // SMTO_BLOCK: nothing else runs on the taskbar's thread inside this handler while it waits.
        if (!SendMessageTimeoutW(claim, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&data), SMTO_ABORTIFHUNG | SMTO_BLOCK, 100, &taken) || taken != 1) { StartLog(L"KOS Start didn't take the app button: Windows' menu"); return false; }
        StartLog(L"app button forwarded");
        try { if (!g_pinOff) PinPress(click.At, id, button); }
        catch (...) { /* the press is KosStart's already: only its pin row is missing */ }
        return true;
#endif
    }

    /// A taskbar app's button (Taskbar.TaskListButton): the mouse's right press, without Shift (Shift + right click stays Windows'
    /// window menu), goes to KosStart.exe; taken, it and what follows from it (the release, the right tap, the context request) are
    /// handled here, so Windows' own menu doesn't open as well. The buttons are reused for other apps: the app is read at each press.
    void AttachApp(const FrameworkElement& button)
    {
        const auto root = NewRoot(button);
        if (!root) return;
        auto taken = std::make_shared<bool>(false);
        root.PointerPressed([taken, weak = winrt::make_weak(button)](auto&&, const Input::PointerRoutedEventArgs& e)
        {
            *taken = false;
            try
            {
                const auto b = weak.get();
                if (!b || e.Pointer().PointerDeviceType() != winrt::Windows::Devices::Input::PointerDeviceType::Mouse
                    || !e.GetCurrentPoint(nullptr).Properties().IsRightButtonPressed() || GetKeyState(VK_SHIFT) < 0) return;
                if (ForwardApp(b, e)) { *taken = true; e.Handled(true); }
            }
            catch (...) { /* inside Explorer: never throw out of a handler; the press goes on to Windows' menu */ }
        });
        root.PointerReleased([taken](auto&&, const Input::PointerRoutedEventArgs& e) { if (*taken) e.Handled(true); });
        root.RightTapped([taken](auto&&, const Input::RightTappedRoutedEventArgs& e) { if (*taken) e.Handled(true); });
        root.ContextRequested([taken](auto&&, const Input::ContextRequestedEventArgs& e) { if (*taken) e.Handled(true); });
    }

    /// The parts on screen inside the clock's button, and those that hold the time.
    void ClockParts(const DependencyObject& element, int& parts, int& clocks, int depth = 0)
    {
        for (int i = 0, n = Media::VisualTreeHelper::GetChildrenCount(element); i < n && depth < 16; i++)
        {
            const auto child = Media::VisualTreeHelper::GetChild(element, i);
            if (!child) continue;
            const auto e = child.try_as<FrameworkElement>();
            if (e && e.Visibility() != Visibility::Visible) continue;
            const auto type = winrt::get_class_name(child);
            if (type == L"SystemTray.IconView" && e && e.ActualWidth() > 0) parts++;
            if (type == L"SystemTray.DateTimeIconContent") clocks++;
            ClockParts(child, parts, clocks, depth + 1);
        }
    }
    bool OnlyClock(const UIElement& root)
    {
        int parts = 0, clocks = 0;
        if (root) ClockParts(root, parts, clocks);
        return KosStart::ClockAlone(parts, clocks);
    }

    /// Handlers on the button's template root: routed pointer events reach it before the button's own handling, and a handled press
    /// never becomes a click. Released and Tapped of a taken press are handled too.
    /// outer: the clock's own button, whose parts say at each press whether it is the clock's alone.
    void AttachTo(const UIElement& root, const std::shared_ptr<bool>& taken, WPARAM which, const winrt::weak_ref<UIElement>& outer)
    {
        root.AddHandler(UIElement::PointerPressedEvent(), winrt::box_value(Input::PointerEventHandler([taken, which, outer](auto&&, const Input::PointerRoutedEventArgs& e)
        {
            *taken = false;
            try
            {
                if (e.Pointer().PointerDeviceType() == winrt::Windows::Devices::Input::PointerDeviceType::Mouse
                    && !e.GetCurrentPoint(nullptr).Properties().IsLeftButtonPressed()) return; // the right button keeps Windows' own menu
                if (which == 4 && !OnlyClock(outer.get())) { StartLog(L"more than the clock in its button: Windows' own"); return; }
                if (Forward(which)) { *taken = true; e.Handled(true); }
            }
            catch (...) { /* inside Explorer: never throw out of a handler; the press goes on to Windows' Start menu */ }
        })), false);
        root.AddHandler(UIElement::PointerReleasedEvent(), winrt::box_value(Input::PointerEventHandler([taken](auto&&, const Input::PointerRoutedEventArgs& e)
        {
            if (*taken) e.Handled(true);
        })), false);
        root.AddHandler(UIElement::TappedEvent(), winrt::box_value(Input::TappedEventHandler([taken](auto&&, const Input::TappedRoutedEventArgs& e)
        {
            if (*taken) { e.Handled(true); *taken = false; }
        })), false);
    }

#ifdef KOS_START_PROBE
    /// The parts inside a tray button, for the log: the type, the name, the automation id and the size of each.
    void LogTree(const DependencyObject& element, int depth = 0)
    {
        for (int i = 0, n = Media::VisualTreeHelper::GetChildrenCount(element); i < n && depth < 24; i++)
        {
            const auto child = Media::VisualTreeHelper::GetChild(element, i);
            if (const auto e = child.try_as<FrameworkElement>())
                StartLog(std::wstring(depth * 2 + 2, L' ') + std::wstring(winrt::get_class_name(e)) + L" '" + std::wstring(e.Name()) + L"' id '" + std::wstring(Automation::AutomationProperties::GetAutomationId(e)) + L"' "
                    + std::to_wstring(static_cast<int>(e.ActualWidth())) + L"x" + std::to_wstring(static_cast<int>(e.ActualHeight())) + (e.Visibility() == Visibility::Visible ? L"" : L" collapsed"));
            LogTree(child, depth + 1);
        }
    }
#endif

    /// The tray button's icons (network, volume, battery) are controls of their own that answer a click before the button around them
    /// hears of it: each one's template root gets the handlers too. They come and go: looked for again whenever the pointer comes in.
    void AttachInside(const DependencyObject& element, const std::shared_ptr<bool>& taken, WPARAM which, const winrt::weak_ref<UIElement>& outer, int depth = 0)
    {
        for (int i = 0, n = Media::VisualTreeHelper::GetChildrenCount(element); i < n && depth < 16; i++)
        {
            const auto child = Media::VisualTreeHelper::GetChild(element, i);
            if (const auto control = child.try_as<Controls::Control>())
                if (const auto root = NewRoot(control)) { AttachTo(root, taken, which, outer); StartLog(L"tray icon handlers on"); }
            AttachInside(child, taken, which, outer, depth + 1);
        }
    }

    void Attach(const FrameworkElement& button, WPARAM which)
    {
        const auto root = NewRoot(button);
        if (!root) return;
        const auto taken = std::make_shared<bool>(false);
        const auto outer = winrt::make_weak(root);
        AttachTo(root, taken, which, outer);
        StartLog(which == 4 ? L"clock handlers on" : which == 3 ? L"tray button handlers on" : L"Start button handlers on");
        if (which == 2) return;
        AttachInside(root, taken, which, outer);
        root.PointerEntered([taken, which, weak = outer](auto&&, auto&&)
        {
            try { if (const auto r = weak.get()) AttachInside(r, taken, which, weak); }
            catch (...) { /* inside Explorer: never throw out of a handler; an icon without handlers opens Windows' own */ }
        });
    }

    bool g_classicTaken = false; // the taskbar thread's last press was handed to KosStart.exe (only touched on that thread)

    /// A Win32 taskbar's Start button: class Start, its parent a taskbar.
    bool IsStartButton(HWND window)
    {
#ifdef KOS_START_TEST_UNKNOWN // VM failure build: a taskbar whose Start button isn't the one expected
        const wchar_t* start = L"Start-unknown";
#else
        const wchar_t* start = L"Start";
#endif
        wchar_t name[32];
        if (!window || !GetClassNameW(window, name, 32) || wcscmp(name, start) != 0) return false;
        const auto parent = GetParent(window);
        return parent && GetClassNameW(parent, name, 32) && (wcscmp(name, L"Shell_TrayWnd") == 0 || wcscmp(name, L"Shell_SecondaryTrayWnd") == 0);
    }

    /// Every message the taskbar's thread takes from its queue: a left press on the Start button (a double click is a press too) goes
    /// to KosStart.exe and, taken, becomes WM_NULL, like its release; anything else goes on untouched.
    LRESULT CALLBACK ClassicProc(int code, WPARAM w, LPARAM l)
    {
        if (code == HC_ACTION && w == PM_REMOVE)
        {
            auto& m = *reinterpret_cast<MSG*>(l);
#ifdef KOS_START_PROBE
            if ((m.message >= WM_MOUSEFIRST && m.message <= WM_MOUSELAST) || (m.message >= 0x0245 && m.message <= 0x0251)) // mouse, WM_POINTER*
                if (wchar_t id[16]; m.message != WM_MOUSEMOVE && IsStartButton(m.hwnd) && swprintf_s(id, L"0x%04X", m.message) > 0) StartLog(L"Start button message " + std::wstring(id));
#endif
            if (m.message == WM_LBUTTONDOWN || m.message == WM_LBUTTONDBLCLK)
            {
                g_classicTaken = IsStartButton(m.hwnd) && Forward();
                if (g_classicTaken) m.message = WM_NULL;
            }
            else if (m.message == WM_LBUTTONUP && g_classicTaken)
            {
                g_classicTaken = false;
                if (IsStartButton(m.hwnd)) m.message = WM_NULL;
            }
        }
        return CallNextHookEx(nullptr, code, w, l);
    }
}

bool KosStartClassic()
{
    // Kept for Explorer's life, like the module (pinned by Setup).
    const bool ok = SetWindowsHookExW(WH_GETMESSAGE, ClassicProc, nullptr, GetCurrentThreadId()) != nullptr;
    StartLog(ok ? L"Win32 Start button hook on" : L"Win32 Start button hook failed");
    return ok;
}

/// Called by the Tap for each Taskbar.TaskListButton (on that element's UI thread): the handlers go on now, or once its template is there.
void KosStartAppButton(const FrameworkElement& element)
{
#ifdef KOS_START_TEST_UNKNOWN // VM failure build: an unknown Explorer is left alone
    return;
#else
    if (Media::VisualTreeHelper::GetChildrenCount(element) > 0) { AttachApp(element); return; }
    auto token = std::make_shared<winrt::event_token>();
    *token = element.Loaded([token](const winrt::Windows::Foundation::IInspectable& sender, const RoutedEventArgs&)
    {
        try
        {
            const auto button = sender.as<FrameworkElement>();
            button.Loaded(*token);
            AttachApp(button);
        }
        catch (...) { /* inside Explorer: never throw out of a handler */ }
    });
#endif
}

/// Called by the Tap for the elements named LaunchListButton, ControlCenterButton and NotificationCenterButton (on that element's UI thread). Until the Start button is found nothing is
/// attached: an Explorer that doesn't have it is left alone.
void KosStartElement(const std::wstring& name, const std::wstring& type, const FrameworkElement& element)
{
#ifdef KOS_START_TEST_UNKNOWN // VM failure build: an Explorer whose Start button isn't the one expected
    if (name != L"LaunchListButton-unknown") return;
#endif
#ifdef KOS_START_PROBE
    if (name == L"NotificationCenterButton")
    {
        StartLog(L"clock button: " + type);
        element.PointerEntered([](const winrt::Windows::Foundation::IInspectable& sender, auto&&) { try { StartLog(L"clock button's parts:"); LogTree(sender.as<DependencyObject>()); } catch (...) { /* inside Explorer: never throw */ } });
    }
#endif
    const bool tray = KosStart::TrayGroupButton(type.c_str(), name.c_str()), clock = KosStart::TrayClockButton(type.c_str(), name.c_str());
    if (!tray && !clock && (name != L"LaunchListButton" || type != L"Taskbar.ExperienceToggleButton" || Automation::AutomationProperties::GetAutomationId(element) != L"StartButton")) return;
    const WPARAM which = tray ? 3 : clock ? 4 : 2;
    StartLog(tray ? L"tray button found" : clock ? L"clock found" : L"Start button found");
    if (Media::VisualTreeHelper::GetChildrenCount(element) > 0) { Attach(element, which); return; }
    // Its template isn't applied yet: once, when it is.
    auto token = std::make_shared<winrt::event_token>();
    *token = element.Loaded([token, which](const winrt::Windows::Foundation::IInspectable& sender, const RoutedEventArgs&)
    {
        try
        {
            const auto button = sender.as<FrameworkElement>();
            button.Loaded(*token);
            Attach(button, which);
        }
        catch (...) { /* inside Explorer: never throw out of a handler */ }
    });
}
