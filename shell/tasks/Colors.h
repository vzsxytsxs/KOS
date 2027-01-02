#pragma once
// KOS Tasks' two sets of colors, dark and light: Windows' choice for apps (Settings, Personalization, Colors) says which.
#include <windows.h>

namespace KosTasks
{
    struct Colors
    {
        COLORREF Win, Sheet, Control, Box, Hover, Press, Quiet; // the window, the lists, a tab that isn't chosen, the search box, under the mouse, the chosen row, and that without the keyboard
        COLORREF Line, Line2, Faint, Ink, Muted, HeadInk, Warn, Accent, GroupInk; // Faint: a process that ended, a button that is off. HeadInk: the columns' names
        COLORREF Heats[5], HeatGroup, HeatLine, Alert[2]; // Alert: a column's head when nearly all of it is in use, from its top to its foot
        COLORREF Graphs[5]; // processor, memory, disk, network, graphics card
        struct { COLORREF Fill, Edge; } Button, HotButton, OffButton;
        int Grid, Under, InUse, Modified, Parts; // percent of the chart's color over the sheet: its grid, what is below its line, the memory bar's first two parts, the lines between them
    };

    inline constexpr Colors DarkColors{
        RGB(0, 0, 0), RGB(0, 0, 0), RGB(24, 24, 24), RGB(24, 24, 24), RGB(26, 44, 62), RGB(14, 66, 106), RGB(60, 60, 60),
        RGB(62, 62, 62), RGB(104, 104, 104), RGB(104, 104, 104), RGB(255, 255, 255), RGB(168, 168, 168), RGB(168, 168, 168), RGB(252, 200, 96), RGB(102, 178, 255), RGB(120, 170, 255),
        { RGB(46, 39, 14), RGB(68, 57, 18), RGB(98, 75, 16), RGB(138, 92, 10), RGB(166, 100, 0) }, RGB(26, 22, 8), RGB(84, 70, 30), { RGB(48, 18, 10), RGB(116, 40, 20) },
        { RGB(30, 144, 212), RGB(178, 72, 214), RGB(98, 184, 36), RGB(214, 112, 24), RGB(30, 144, 212) },
        { RGB(51, 51, 51), RGB(112, 112, 112) }, { RGB(14, 66, 106), RGB(102, 178, 255) }, { RGB(30, 30, 30), RGB(62, 62, 62) },
        24, 17, 22, 38, 60 };

    /// Measured on pictures of Windows 10's Task Manager. Not seen there, so chosen to go with the rest: the three warmest heats, Alert, Warn, Faint, and a button under the mouse or off.
    inline constexpr Colors LightColors{
        RGB(255, 255, 255), RGB(255, 255, 255), RGB(240, 240, 240), RGB(255, 255, 255), RGB(229, 243, 255), RGB(205, 232, 255), RGB(217, 217, 217),
        RGB(217, 217, 217), RGB(160, 160, 160), RGB(118, 118, 118), RGB(0, 0, 0), RGB(112, 112, 112), RGB(76, 96, 122), RGB(157, 93, 0), RGB(0, 102, 204), RGB(40, 86, 203),
        { RGB(255, 244, 196), RGB(249, 236, 168), RGB(255, 225, 131), RGB(255, 196, 78), RGB(255, 166, 51) }, RGB(255, 249, 228), RGB(234, 213, 160), { RGB(255, 236, 226), RGB(255, 188, 160) },
        { RGB(17, 125, 187), RGB(139, 18, 174), RGB(77, 166, 12), RGB(167, 79, 1), RGB(17, 125, 187) },
        { RGB(226, 226, 226), RGB(174, 174, 174) }, { RGB(229, 243, 255), RGB(0, 120, 215) }, { RGB(240, 240, 240), RGB(217, 217, 217) },
        16, 6, 6, 12, 42 };

    constexpr const wchar_t* ThemeKey = L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";
    /// Windows' choice for apps, under this key of the user's. Light where it isn't there, as Windows is then.
    inline bool AppsAreLight(const wchar_t* key = ThemeKey)
    {
        DWORD light = 1, size = sizeof light;
        return RegGetValueW(HKEY_CURRENT_USER, key, L"AppsUseLightTheme", RRF_RT_REG_DWORD, nullptr, &light, &size) != ERROR_SUCCESS || light != 0;
    }
}
