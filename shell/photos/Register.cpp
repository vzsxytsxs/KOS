// KOS Photos' registration with Windows (Register.h says what is written and what never is).
#include "Register.h"
#include "PhotosCore.h"
#include <shlobj.h>
#include <shobjidl.h>
#include <winrt/base.h>

namespace
{
    const wchar_t* const Name = L"KOS Photos";
    const std::wstring Classes = L"SOFTWARE\\Classes\\";
    const std::wstring ProgId = L"KOS.Photos.Image";
    const std::wstring AppKey = Classes + L"Applications\\KosPhotos.exe";
    const std::wstring OwnKey = L"SOFTWARE\\KOS\\Photos";
    const wchar_t* const Registered = L"SOFTWARE\\RegisteredApplications";

    /// A value; its key is made when it isn't there, and left as it is when it is (other values in it stay).
    bool Set(HKEY root, const std::wstring& key, const wchar_t* name, const std::wstring& value, DWORD type = REG_SZ)
    {
        return RegSetKeyValueW(root, key.c_str(), name, type, value.c_str(), static_cast<DWORD>((value.size() + 1) * sizeof(wchar_t))) == ERROR_SUCCESS;
    }

    bool Gone(LSTATUS status) { return status == ERROR_SUCCESS || status == ERROR_FILE_NOT_FOUND || status == ERROR_PATH_NOT_FOUND; }

    std::wstring Shortcut(const std::wstring& programs) { return programs + L"\\" + Name + L".lnk"; }

    bool WriteShortcut(const std::wstring& exe, const std::wstring& programs)
    {
        winrt::com_ptr<IShellLinkW> link;
        if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(link.put())))) return false;
        const auto file = link.try_as<IPersistFile>();
        return file && SUCCEEDED(link->SetPath(exe.c_str())) && SUCCEEDED(link->SetDescription(Name)) && SUCCEEDED(file->Save(Shortcut(programs).c_str(), TRUE));
    }
}

namespace KosPhotos
{
    bool Register(HKEY root, const std::wstring& exe, const std::wstring& programs)
    {
        const std::wstring command = L"\"" + exe + L"\" \"%1\"";
        bool ok = Set(root, Classes + ProgId + L"\\shell\\open\\command", nullptr, command) &&
                  // Windows' own picture file icon, not the app's: a file shows its own thumbnail where Windows has one (that comes
                  // from the type, not from here), and else looks like any picture, not like KOS
                  Set(root, Classes + ProgId + L"\\DefaultIcon", nullptr, L"%SystemRoot%\\System32\\imageres.dll,-72", REG_EXPAND_SZ) &&
                  Set(root, AppKey, L"FriendlyAppName", Name) &&
                  Set(root, AppKey + L"\\shell\\open\\command", nullptr, command) &&
                  Set(root, OwnKey + L"\\Capabilities", L"ApplicationName", Name) &&
                  Set(root, OwnKey + L"\\Capabilities", L"ApplicationDescription", L"Photo viewer: draw on a photo, remove its metadata") &&
                  Set(root, Registered, Name, OwnKey + L"\\Capabilities");
        for (const std::wstring& extension : Extensions())
            ok = ok && Set(root, AppKey + L"\\SupportedTypes", extension.c_str(), L"") &&
                 Set(root, OwnKey + L"\\Capabilities\\FileAssociations", extension.c_str(), ProgId) &&
                 // one more app in the type's "Open with" list: the type's default value and the user's choice aren't touched
                 RegSetKeyValueW(root, (Classes + extension + L"\\OpenWithProgids").c_str(), ProgId.c_str(), REG_NONE, nullptr, 0) == ERROR_SUCCESS;
        ok = ok && (programs.empty() || WriteShortcut(exe, programs));
        if (root == HKEY_LOCAL_MACHINE) SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
        return ok;
    }

    bool Unregister(HKEY root, const std::wstring& programs)
    {
        bool ok = Gone(RegDeleteTreeW(root, (Classes + ProgId).c_str()));
        ok = Gone(RegDeleteTreeW(root, AppKey.c_str())) && ok;
        ok = Gone(RegDeleteTreeW(root, OwnKey.c_str())) && ok;
        ok = Gone(RegDeleteKeyValueW(root, Registered, Name)) && ok;
        // only KOS Photos' value: the key holds the other apps' values, and stays even when it is left empty
        for (const std::wstring& extension : Extensions())
            ok = Gone(RegDeleteKeyValueW(root, (Classes + extension + L"\\OpenWithProgids").c_str(), ProgId.c_str())) && ok;
        if (!programs.empty()) ok = (DeleteFileW(Shortcut(programs).c_str()) || Gone(GetLastError())) && ok;
        if (root == HKEY_LOCAL_MACHINE) SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
        return ok;
    }
}

int KosPhotos::Verb(const wchar_t* commandLine)
{
    int count = 0, verb = 0;
    wchar_t** arguments = commandLine ? CommandLineToArgvW(commandLine, &count) : nullptr;
    if (!arguments) return 0;
    if (count == 2) verb = wcscmp(arguments[1], L"--register") == 0 ? 1 : wcscmp(arguments[1], L"--unregister") == 0 ? 2 : 0;
    LocalFree(arguments);
    return verb;
}

#ifdef KOS_PHOTOS_EXPORTS // the tests' functions: KosPhotosCore.dll only, never KosPhotos.exe (shell\build.cmd)
extern "C" int KosPhotosRegister(const wchar_t* testKey, const wchar_t* exe, const wchar_t* programs, int remove)
{
    if (!testKey || !*testKey || !exe || !programs) return 0;
    const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    HKEY root = nullptr;
    bool ok = false;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, testKey, 0, nullptr, 0, KEY_ALL_ACCESS, nullptr, &root, nullptr) == ERROR_SUCCESS)
    {
        ok = remove ? KosPhotos::Unregister(root, programs) : KosPhotos::Register(root, exe, programs);
        RegCloseKey(root);
    }
    if (SUCCEEDED(com)) CoUninitialize();
    return ok ? 1 : 0;
}

extern "C" int KosPhotosVerb(const wchar_t* commandLine) { return KosPhotos::Verb(commandLine); }
#endif
