#pragma once
// KOS Tasks' shortcut in all users' Start menu ("KOS Tasks.lnk"), the one thing it leaves outside its folder. KosTasks.exe --register and
// --unregister do it, so KOS Setup, the KOS image's first boot and /publish do the same thing, as with KOS Photos and KOS Video.
#include <windows.h>
#include <string>

namespace KosTasks
{
    /// programs: the folder for the shortcut. False when it couldn't be written (not an administrator).
    bool Register(const std::wstring& exe, const std::wstring& programs);
    /// True when the shortcut is gone (it is fine if it wasn't there).
    bool Unregister(const std::wstring& programs);
    /// When Windows' Task Manager leads to this exe (KOS Toolbox's option: Settings\TaskManagerSetting.cs), what was there before comes back, or Windows' own when that
    /// was nothing or its file is gone. A redirection to anything else is left alone. root: HKEY_LOCAL_MACHINE. False when it couldn't be written.
    bool RestoreTaskManager(HKEY root, const std::wstring& exe);
    /// Whether Windows started this in place of its Task Manager: it puts that exe's path first.
    bool InPlaceOfTaskManager(const wchar_t* commandLine);
    /// What a whole command line (GetCommandLineW) asks for: 1 = --register, 2 = --unregister, 0 = open the window. Read as arguments,
    /// because a .cmd line that ends in ">nul 2>&1" leaves a space after the argument.
    int Verb(const wchar_t* commandLine);
}
