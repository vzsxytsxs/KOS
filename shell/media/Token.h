#pragma once
// "Open without administrator rights": an optional setting of KOS Photos and KOS Video, OFF by default (shell\media: the code the two
// apps share; Token.cpp).
//
// Why it exists: with UAC off (KOS's Advanced profile) every program the user starts has a full administrator token, these apps too,
// and they open files that came from anywhere. A flaw in a codec, reached by a hostile file, would then run as an administrator.
// With the setting on, the app starts itself again under a standard user's token (the administrator groups deny-only, no privileges
// but the one every program has, medium integrity) and the first process exits; the file is opened only by the second one. If that
// start fails, the first process removes its own privileges and opens the file anyway: the app never refuses to open.
//
// What it costs: one more process start each time the app opens (the docs have the measured numbers). What it is not: a sandbox.
// The second process is still the user: it reads and writes the user's files and registry like any program the user runs.
//
// The setting: HKEY_CURRENT_USER\Software\TheKOS\Media, DWORD OpenWithoutAdmin = 1 (absent or anything else: off). One value for
// both apps, written by the switch in each app's options.
//
// How an app uses it, first thing in wWinMain:
//     if (KosMedia::LeaveAdmin()) return 0;   // started again without administrator rights: that process opens the file
#include <windows.h>

namespace KosMedia
{
    /// The setting (Software\TheKOS\Media, OpenWithoutAdmin).
    bool OpenWithoutAdmin();
    /// False when it couldn't be written.
    bool SetOpenWithoutAdmin(bool on);

    /// Whether this process has administrator rights to lose: an elevated token (UAC off, or started "as administrator").
    bool IsElevated();

    /// Starts exe with commandLine (the whole line, the program first) under a standard user's copy of this process's token.
    /// The process's handle (the caller closes it), or null with GetLastError.
    HANDLE StartWithoutAdmin(const wchar_t* exe, const wchar_t* commandLine);

    /// Removes from this process's own token every privilege it can lose (the groups stay: Windows doesn't take them from a running
    /// process). What is left when starting again failed.
    void DropPrivileges();

    /// The whole thing, for wWinMain. True: the app was started again without administrator rights and this process must exit.
    /// False: go on in this process (the setting is off, there was nothing to lose, this already is the second process, or the
    /// start failed and the privileges were dropped instead).
    bool LeaveAdmin();
}

#ifdef KOS_MEDIA_EXPORTS // the tests' functions: KosMediaCore.dll only (Save.h)
extern "C"
{
    /// Test only: LeaveAdmin's decision with the setting read from HKEY_CURRENT_USER\<key> and another program started instead of
    /// this one. 0: it stays in this process. 1: it started one, and that process's id (the caller ends it). 2: it should have
    /// started one and couldn't (where LeaveAdmin drops the privileges; this never does: the caller is the tests' own process).
    __declspec(dllexport) int KosMediaLeaveAdmin(const wchar_t* key, const wchar_t* exe, const wchar_t* commandLine, unsigned long* processId);
    /// Test only, for rundll32: DropPrivileges in that process, which then waits a minute to be looked at.
    __declspec(dllexport) void CALLBACK KosMediaDropPrivilegesW(HWND, HINSTANCE, LPWSTR, int);
    /// Test only: the setting under HKEY_CURRENT_USER\<key> (set -1: read it; 0 or 1: write it, then read it).
    __declspec(dllexport) int KosMediaOpenWithoutAdmin(const wchar_t* key, int set);
    __declspec(dllexport) int KosMediaIsElevated();
}
#endif
