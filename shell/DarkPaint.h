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
#ifdef KOS_SHELL_PROBE
    bool Skip(int part); // KOS_DARK_SKIP in the environment turns parts off, to find which one does something
    void Note(const char* line); // the test build's log (KosDark.cpp)
#else
    constexpr bool Skip(int) { return false; }
#endif
}
