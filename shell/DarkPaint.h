// Dark mode's interception of Windows' drawing functions (DarkPaint.cpp), for KosDark.cpp.
#pragma once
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
    /// A window's sunken or raised border, which Windows draws in white and gray: redrawn in the line color.
    void Edge(HWND h);
    /// A page of the web page engine was made or painted (DarkPage.cpp).
    void PageShown(HWND h);
}
