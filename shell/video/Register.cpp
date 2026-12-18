// KOS Video's registration with Windows (Register.h says what is written and what never is).
#include "Register.h"
#include <shlobj.h>
#include <shobjidl.h>
#include <wrl/client.h>
#include <algorithm>

using Microsoft::WRL::ComPtr;

namespace
{
    const wchar_t* const Name = L"KOS Video";
    const std::wstring Classes = L"SOFTWARE\\Classes\\";
    const std::wstring ProgId = L"KOS.Video.File";
    const std::wstring AppKey = Classes + L"Applications\\KosVideo.exe";
    const std::wstring OwnKey = L"SOFTWARE\\KOS\\Video";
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
        ComPtr<IShellLinkW> link;
        ComPtr<IPersistFile> file;
        if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&link))) || FAILED(link.As(&file))) return false;
        return SUCCEEDED(link->SetPath(exe.c_str())) && SUCCEEDED(link->SetDescription(Name)) && SUCCEEDED(file->Save(Shortcut(programs).c_str(), TRUE));
    }
}

namespace KosVideo
{
    const std::vector<std::wstring>& Extensions()
    {
        static const std::vector<std::wstring> list{ L".mp4", L".m4v", L".mov", L".3gp", L".3g2", L".mkv", L".webm", L".avi", L".wmv", L".ts", L".m2ts", L".mts", L".mpg", L".mpeg" };
        return list;
    }

    bool ListedExtension(const std::wstring& name)
    {
        const size_t dot = name.find_last_of(L".\\/");
        if (dot == std::wstring::npos || name[dot] != L'.') return false;
        std::wstring extension = name.substr(dot);
        // ASCII only: the list is ASCII, and another letter that lowers to one of its letters is not that extension.
        for (wchar_t& c : extension) if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c - L'A' + L'a');
        const auto& list = Extensions();
        return std::find(list.begin(), list.end(), extension) != list.end();
    }

    bool Register(HKEY root, const std::wstring& exe, const std::wstring& programs)
    {
        const std::wstring command = L"\"" + exe + L"\" \"%1\"";
        bool ok = Set(root, Classes + ProgId + L"\\shell\\open\\command", nullptr, command) &&
                  // Windows' own video file icon, not the app's: a file shows its own thumbnail where Windows has one (that comes
                  // from the type, not from here), and else looks like any video, not like KOS
                  Set(root, Classes + ProgId + L"\\DefaultIcon", nullptr, L"%SystemRoot%\\System32\\imageres.dll,-23", REG_EXPAND_SZ) &&
                  Set(root, AppKey, L"FriendlyAppName", Name) &&
                  Set(root, AppKey + L"\\shell\\open\\command", nullptr, command) &&
                  Set(root, OwnKey + L"\\Capabilities", L"ApplicationName", Name) &&
                  Set(root, OwnKey + L"\\Capabilities", L"ApplicationDescription", L"Video player: cut a video, remove its sound, remove its metadata") &&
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
        // only KOS Video's value: the key holds the other apps' values, and stays even when it is left empty
        for (const std::wstring& extension : Extensions())
            ok = Gone(RegDeleteKeyValueW(root, (Classes + extension + L"\\OpenWithProgids").c_str(), ProgId.c_str())) && ok;
        if (!programs.empty()) ok = (DeleteFileW(Shortcut(programs).c_str()) || Gone(static_cast<LSTATUS>(GetLastError()))) && ok;
        if (root == HKEY_LOCAL_MACHINE) SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
        return ok;
    }

    int RegisterArgument(const wchar_t* commandLine)
    {
        std::wstring a = commandLine ? commandLine : L"";
        const size_t first = a.find_first_not_of(L" \t"), last = a.find_last_not_of(L" \t");
        a = first == std::wstring::npos ? L"" : a.substr(first, last - first + 1);
        if (a == L"--register") return 1;
        if (a == L"--unregister") return 2;
        return a.rfind(L"--", 0) == 0 ? -1 : 0;
    }
}

#ifdef KOS_VIDEO_EXPORTS
extern "C" int KosVideoRegister(const wchar_t* testKey, const wchar_t* exe, const wchar_t* programs, int remove)
{
    if (!testKey || !*testKey || !exe || !programs) return 0;
    const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    HKEY root = nullptr;
    bool ok = false;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, testKey, 0, nullptr, 0, KEY_ALL_ACCESS, nullptr, &root, nullptr) == ERROR_SUCCESS)
    {
        ok = remove ? KosVideo::Unregister(root, programs) : KosVideo::Register(root, exe, programs);
        RegCloseKey(root);
    }
    if (SUCCEEDED(com)) CoUninitialize();
    return ok ? 1 : 0;
}

extern "C" int KosVideoListed(const wchar_t* name) { return name && KosVideo::ListedExtension(name) ? 1 : 0; }

extern "C" int KosVideoRegisterArgument(const wchar_t* commandLine) { return KosVideo::RegisterArgument(commandLine); }
#endif
