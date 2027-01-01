// Dark mode's interception of Windows' drawing functions (DarkPaint.cpp), for KosDark.cpp.
#pragma once
#include "DarkModern.h"
#include <windows.h>

namespace dark
{
    enum class Reach
    {
        Program,     // one of Windows' own programs: every module, and the export tables of Windows' drawing DLLs
        Dialogs,     // File Explorer: every module's import table; only windows inside a marked dialog are recolored
        FileDialogs, // another program: only the import tables of modules in the Windows folder, never the program's own
    };

    extern const wchar_t* const Mark; // the window property on every window dark mode has taken
    /// Patches this process. Once; false when a function is missing (nothing patched).
    bool StartPaint(Reach reach);
    /// Modules loaded since the last pass (a new top-level window calls it).
    void PatchNew();
    /// High contrast turned on or off while the program runs: with it on, everything is drawn as Windows does.
    void ReadContrast();
    bool On();
    /// The switch itself, while the program runs: off, everything is drawn as Windows does (ReadContrast next).
    void SetOff(bool off);
    /// A list's or a tree's check boxes again, after the style or the switch changed.
    void Restyle(HWND h);
    /// A window that's going: what was kept for it.
    void Forget(HWND h);
    /// The Modern style: its own buttons, boxes, fields and tabs in place of Windows' parts. Off: Classic.
    bool Modern();
    void SetModern(bool modern);
    void ReadAccent();
    /// Windows' accent color in the shade its own dark windows use.
    COLORREF Accent();
    inline double Scale(HDC dc) { return GetDeviceCaps(dc, LOGPIXELSX) / 96.0; }
    /// draw(modern::Picture) over what is at that place.
    template <typename Draw>
    void Put(HDC dc, const RECT& at, Draw draw)
    {
        const int w = at.right - at.left, h = at.bottom - at.top;
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return;
        BITMAPINFO info{ { sizeof(BITMAPINFOHEADER), w, -h, 1, 32, BI_RGB } };
        DWORD* pixels = nullptr; // zeros: nothing there
        const auto memory = CreateCompatibleDC(dc);
        if (const auto bitmap = memory ? CreateDIBSection(memory, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0) : nullptr)
        {
            draw(modern::Picture{ pixels, w, h });
            const auto old = SelectObject(memory, bitmap);
            GdiAlphaBlend(dc, at.left, at.top, w, h, memory, 0, 0, w, h, { AC_SRC_OVER, 0, 255, AC_SRC_ALPHA });
            SelectObject(memory, old);
            DeleteObject(bitmap);
        }
        if (memory) DeleteDC(memory);
    }
    /// The window whose message this thread is answering, for what it draws outside its painting. Returns the one before.
    HWND Inside(HWND h);
    /// A window's sunken or raised border, which Windows draws in white and gray: redrawn in the line color.
    void Edge(HWND h);
    /// A page of the web page engine was made or painted (DarkPage.cpp).
    void PageShown(HWND h);
}
