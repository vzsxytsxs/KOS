#pragma once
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
}
