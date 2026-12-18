#pragma once
// How Windows learns that KOS Video opens videos: "Open with", Settings > Apps > Default apps, and a Start menu shortcut.
// One place for it (KosVideo.exe --register and --unregister), so KOS Setup, the KOS image's first boot and /publish do the same thing
// from the same list of extensions (Extensions() below). The same pattern as KOS Photos' (shell\photos\Register.h).
//
// What it never does: choose KOS Video as the app that opens anything. It writes only things with its own name:
//   SOFTWARE\Classes\KOS.Video.File                        the "open" command, and Windows' own video icon (imageres.dll)
//   SOFTWARE\Classes\Applications\KosVideo.exe             its name and the types it opens ("Open with")
//   SOFTWARE\Classes\<.ext>\OpenWithProgids                one value, KOS.Video.File, beside the other apps' values
//   SOFTWARE\KOS\Video\Capabilities, and its value in SOFTWARE\RegisteredApplications   (Settings > Default apps)
//   <all users' Start menu>\Programs\KOS Video.lnk
// A type's default value and the user's choice (UserChoice) are never written, and Unregister removes exactly the list above:
// a type's key and its OpenWithProgids key stay, with whatever other apps put there.
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <string>
#include <vector>

namespace KosVideo
{
    /// The extensions KOS Video registers for "Open with" and lists when it walks a folder, each with its dot, lower case:
    /// what Windows' own readers open (no FLV: Windows has no reader for it).
    const std::vector<std::wstring>& Extensions();
    /// Whether a file name's extension is one of them.
    bool ListedExtension(const std::wstring& name);

    /// root: HKEY_LOCAL_MACHINE (the tests pass a key of their own). programs: the folder for the shortcut. False when a write failed
    /// (not an administrator): what was written before it stays, and Unregister takes it out.
    bool Register(HKEY root, const std::wstring& exe, const std::wstring& programs);
    /// True when nothing of the list above is left (it is fine if it wasn't there).
    bool Unregister(HKEY root, const std::wstring& programs);
    /// What the app's command line asks: 1 "--register", 2 "--unregister", -1 another "--" option (never a file to open: no
    /// window may open under a script), 0 anything else. Spaces around it don't count: cmd leaves the one before a redirection
    /// in the command line ("KosVideo.exe --register >nul" arrives as "--register ").
    int RegisterArgument(const wchar_t* commandLine);
}

// The test exports live in KosVideoCore.dll only (shell\build.cmd defines KOS_VIDEO_EXPORTS on its line): KosVideo.exe exports nothing.
#ifdef KOS_VIDEO_EXPORTS
extern "C"
{
    /// Test only: registers (remove 0) or unregisters (1) under HKEY_CURRENT_USER\<testKey>. Returns 1 when it worked.
    __declspec(dllexport) int KosVideoRegister(const wchar_t* testKey, const wchar_t* exe, const wchar_t* programs, int remove);
    /// Test only: 1 when the name's extension is one KOS Video lists.
    __declspec(dllexport) int KosVideoListed(const wchar_t* name);
    /// Test only: RegisterArgument.
    __declspec(dllexport) int KosVideoRegisterArgument(const wchar_t* commandLine);
}
#endif
