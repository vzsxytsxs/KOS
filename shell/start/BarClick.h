#pragma once
#include <cwchar>
// A right click on a taskbar app's button, handed by KosShell.dll (inside Explorer, KosStartHook.cpp) to KosStart.exe: sent as
// WM_COPYDATA to the KosStart.Claim window, which answers 1 when the menu will show KOS Start's own menu for that app.
namespace KosStart
{
    constexpr unsigned long long BarClickTag = 0x4B4F5342; // "KOSB"
    struct BarClick
    {
        long long At;       // QueryPerformanceCounter at the press (the click-to-menu time in KosStart.log)
        int X, Top, Bottom; // the button: its center, its top and bottom edges (screen pixels)
        wchar_t AppId[300]; // the taskbar's own id of the app (the button's AutomationId without its "Appid: "), null-terminated
    };

    // Pin to the taskbar (TaskbarPin.h runs in KosShell.dll). Only KosShell.dll sends data, and only to the KosStart.Claim window it
    // trusts (the KosStart.exe beside it): KosStart.exe just posts the registered message "KosShell.Pin" (no data) to Explorer's
    // message-only window of that class, and KosShell.dll then asks it (BarAskTag) what to do with the press it took itself.
    constexpr unsigned long long BarPinTag = 0x4B4F5350; // "KOSP": a BarPin, KosShell.dll's answer for a press
    constexpr unsigned long long BarAskTag = 0x4B4F5351; // "KOSQ": the press's At; KosStart.exe answers 1 pin it, 2 unpin it, 0 nothing
    struct BarPin
    {
        long long At; // the press (BarClick.At)
        int State;    // Explorer's handler offers: 1 "pin to taskbar", 2 "unpin from taskbar", 0 neither (no row)
        int Result;   // 0 only the state (after the press), 1 changed as asked, 2 not changed
    };

    /// The Windows 11 tray's clock button, by its XAML type and name. The bell, when Windows shows it, is a part of this same button, so
    /// this alone doesn't say which of the two was pressed: ClockAlone does.
    inline bool TrayClockButton(const wchar_t* type, const wchar_t* name)
    {
        return type && name && wcscmp(type, L"SystemTray.OmniButton") == 0 && wcscmp(name, L"NotificationCenterButton") == 0;
    }
    /// What is inside that button at the press: its parts on screen (SystemTray.IconView) and how many of them hold the time
    /// (SystemTray.DateTimeIconContent). Only the clock by itself is KOS's; with the bell beside it, or anything not known, the press
    /// stays Windows'.
    inline bool ClockAlone(int parts, int clocks) { return parts == 1 && clocks == 1; }

    /// The Windows 11 tray's network/volume/battery button, by its XAML type and name: the clock and the bell are the same type
    /// (NotificationCenterButton), so only both together are enough. A Windows that names it otherwise keeps its own quick settings.
    inline bool TrayGroupButton(const wchar_t* type, const wchar_t* name)
    {
        return type && name && wcscmp(type, L"SystemTray.OmniButton") == 0 && wcscmp(name, L"ControlCenterButton") == 0;
    }
}
