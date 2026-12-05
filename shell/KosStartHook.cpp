// KOS Start's part inside Explorer, in KosShell.dll (loaded the same way, through XAML diagnostics). It takes only the Start button's
// click: once the Tap has found the taskbar's Start button (Taskbar.ExperienceToggleButton LaunchListButton with the AutomationId
// StartButton), a handler on the button's own template root sees the press before the button does, and marks it handled only when
// KosStart.exe's hook thread took it (its message-only window KosStart.Claim is there, belongs to the KosStart.exe next to this DLL and
// isn't hung; that thread then hands the press to the menu, or to Windows' Start menu when the menu doesn't claim it within 250 ms). In
// every other case the press goes on and Windows' own Start menu opens: it fails open by construction. (On Windows 11 the taskbar's pointer input
// doesn't pass through Explorer's message queues, so a message hook can't see it.) The Windows key is KosStart.exe's own (a low-level
// keyboard hook there). Nothing here draws, reads files or parses anything; messages only go out to KosStart.exe.
#include <windows.h>
#undef GetCurrentTime
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Devices.Input.h>
#include <winrt/Windows.UI.Input.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Input.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <string>
#include <memory>
#include <mutex>
#include <vector>
#include "KosStartHook.h"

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
    bool Forward()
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
        if (!PostMessageW(claim, g_toggle, 2, 0)) { StartLog(L"post failed: Windows' Start menu"); return false; }
        StartLog(L"click forwarded");
        return true;
#endif
    }

    /// Handlers on the button's template root: routed pointer events reach it before the button's own handling, and a handled press
    /// never becomes a click. Released and Tapped of a taken press are handled too.
    void Attach(const FrameworkElement& button)
    {
        if (Media::VisualTreeHelper::GetChildrenCount(button) == 0) return;
        const auto root = Media::VisualTreeHelper::GetChild(button, 0).try_as<UIElement>();
        if (!root) return;
        // Once per root: two sets of handlers would toggle twice per press (open and close at once).
        bool seen = false;
        std::lock_guard lock(g_attachedLock);
        std::erase_if(g_attached, [&](const winrt::weak_ref<UIElement>& w)
        {
            const auto alive = w.get();
            if (alive && alive == root) seen = true;
            return !alive;
        });
        if (seen) return;
        g_attached.push_back(winrt::make_weak(root));
        auto taken = std::make_shared<bool>(false);
        root.AddHandler(UIElement::PointerPressedEvent(), winrt::box_value(Input::PointerEventHandler([taken](auto&&, const Input::PointerRoutedEventArgs& e)
        {
            *taken = false;
            try
            {
                if (e.Pointer().PointerDeviceType() == winrt::Windows::Devices::Input::PointerDeviceType::Mouse
                    && !e.GetCurrentPoint(nullptr).Properties().IsLeftButtonPressed()) return; // the right button keeps Windows' own menu
                if (Forward()) { *taken = true; e.Handled(true); }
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
        StartLog(L"Start button handlers on");
    }
}

/// Called by the Tap for the elements named LaunchListButton (on that element's UI thread). Until the Start button is found nothing is
/// attached: an Explorer that doesn't have it is left alone.
void KosStartElement(const std::wstring& name, const std::wstring& type, const FrameworkElement& element)
{
#ifdef KOS_START_TEST_UNKNOWN // VM failure build: an Explorer whose Start button isn't the one expected
    if (name != L"LaunchListButton-unknown") return;
#endif
    if (name != L"LaunchListButton" || type != L"Taskbar.ExperienceToggleButton" || Automation::AutomationProperties::GetAutomationId(element) != L"StartButton") return;
    StartLog(L"Start button found");
    if (Media::VisualTreeHelper::GetChildrenCount(element) > 0) { Attach(element); return; }
    // Its template isn't applied yet: once, when it is.
    auto token = std::make_shared<winrt::event_token>();
    *token = element.Loaded([token](const winrt::Windows::Foundation::IInspectable& sender, const RoutedEventArgs&)
    {
        try
        {
            const auto button = sender.as<FrameworkElement>();
            button.Loaded(*token);
            Attach(button);
        }
        catch (...) { /* inside Explorer: never throw out of a handler */ }
    });
}
