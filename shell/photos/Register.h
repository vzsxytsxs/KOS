#pragma once
// How Windows learns that KOS Photos opens pictures: "Open with", Settings > Apps > Default apps, and a Start menu shortcut.
// One place for it (KosPhotos.exe --register and --unregister), so KOS Setup, the KOS image's first boot and /publish do the same thing
// from the same list of extensions (Extensions() in PhotosCore.h).
//
// What it never does: choose KOS Photos as the app that opens anything. It writes only things with its own name:
//   SOFTWARE\Classes\KOS.Photos.Image                      the "open" command, and Windows' own picture icon (imageres.dll)
//   SOFTWARE\Classes\Applications\KosPhotos.exe            its name and the types it opens ("Open with")
//   SOFTWARE\Classes\<.ext>\OpenWithProgids                one value, KOS.Photos.Image, beside the other apps' values
//   SOFTWARE\KOS\Photos\Capabilities, and its value in SOFTWARE\RegisteredApplications   (Settings > Default apps)
//   <all users' Start menu>\Programs\KOS Photos.lnk
// A type's default value and the user's choice (UserChoice) are never written, and Unregister removes exactly the list above:
// a type's key and its OpenWithProgids key stay, with whatever other apps put there.
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <string>

namespace KosPhotos
{
    /// root: HKEY_LOCAL_MACHINE (the tests pass a key of their own). programs: the folder for the shortcut. False when a write failed
    /// (not an administrator): what was written before it stays, and Unregister takes it out.
    bool Register(HKEY root, const std::wstring& exe, const std::wstring& programs);
    /// True when nothing of the list above is left (it is fine if it wasn't there).
    bool Unregister(HKEY root, const std::wstring& programs);
    /// What a whole command line (GetCommandLineW) asks for: 1 = --register, 2 = --unregister, 0 = neither (open the file, if any).
    /// Read as arguments, not as text: a .cmd line that ends in ">nul 2>&1" and Start-Process leave a space after the argument, and
    /// compared as text that space made the app open a window for a file called "--register" (the image's first boot would wait on it).
    int Verb(const wchar_t* commandLine);
}

#ifdef KOS_PHOTOS_EXPORTS // the tests' functions: KosPhotosCore.dll only, never KosPhotos.exe (shell\build.cmd)
extern "C"
{
    /// Test only: registers (remove 0) or unregisters (1) under HKEY_CURRENT_USER\<testKey>. Returns 1 when it worked.
    __declspec(dllexport) int KosPhotosRegister(const wchar_t* testKey, const wchar_t* exe, const wchar_t* programs, int remove);
    /// Verb, for the tests.
    __declspec(dllexport) int KosPhotosVerb(const wchar_t* commandLine);
}
#endif
