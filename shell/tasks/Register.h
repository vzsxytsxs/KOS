#pragma once
// KOS Tasks' shortcut in all users' Start menu ("KOS Tasks.lnk"), the one thing it leaves outside its folder. KosTasks.exe --register and
// --unregister do it, so KOS Setup, the KOS image's first boot and /publish do the same thing, as with KOS Photos and KOS Video.
#include <string>

namespace KosTasks
{
    /// programs: the folder for the shortcut. False when it couldn't be written (not an administrator).
    bool Register(const std::wstring& exe, const std::wstring& programs);
    /// True when the shortcut is gone (it is fine if it wasn't there).
    bool Unregister(const std::wstring& programs);
    /// What a whole command line (GetCommandLineW) asks for: 1 = --register, 2 = --unregister, 0 = open the window. Read as arguments,
    /// because a .cmd line that ends in ">nul 2>&1" leaves a space after the argument.
    int Verb(const wchar_t* commandLine);
}
