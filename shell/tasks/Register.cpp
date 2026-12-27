// KOS Tasks' Start menu shortcut (Register.h).
#include "Register.h"
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <wrl/client.h>
#include <cwchar>
#include "Details.h"

using Microsoft::WRL::ComPtr;

namespace
{
    const wchar_t* const Name = L"KOS Tasks";
    const wchar_t* const Redirected = L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\taskmgr.exe";
    const wchar_t* const Before = L"SOFTWARE\\TheKOS\\TaskManager";
    bool IsFile(const std::wstring& path) { const DWORD a = GetFileAttributesW(path.c_str()); return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY); }
    std::wstring Text(HKEY root, const wchar_t* key, const wchar_t* value)
    {
        wchar_t text[2048] = L"";
        DWORD size = sizeof text;
        return RegGetValueW(root, key, value, RRF_RT_REG_SZ | RRF_SUBKEY_WOW6464KEY, nullptr, text, &size) == ERROR_SUCCESS ? text : L"";
    }
    std::wstring Shortcut(const std::wstring& programs) { return programs + L"\\" + Name + L".lnk"; }
}

bool KosTasks::Register(const std::wstring& exe, const std::wstring& programs)
{
    ComPtr<IShellLinkW> link;
    ComPtr<IPersistFile> file;
    if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&link))) || FAILED(link.As(&file))) return false;
    return SUCCEEDED(link->SetPath(exe.c_str())) && SUCCEEDED(link->SetDescription(Name)) && SUCCEEDED(file->Save(Shortcut(programs).c_str(), TRUE));
}

bool KosTasks::Unregister(const std::wstring& programs)
{
    if (DeleteFileW(Shortcut(programs).c_str())) return true;
    const DWORD error = GetLastError();
    return error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND;
}

bool KosTasks::RestoreTaskManager(HKEY root, const std::wstring& exe)
{
    wchar_t windows[MAX_PATH] = L"";
    GetWindowsDirectoryW(windows, ARRAYSIZE(windows));
    const auto leads = [&](const std::wstring& command) { return _wcsicmp(ProgramOf(command, windows, IsFile).c_str(), exe.c_str()) == 0; };
    LONG error = ERROR_SUCCESS;
    if (leads(Text(root, Redirected, L"Debugger")))
    {
        const std::wstring before = Text(root, Before, L"Previous"), program = ProgramOf(before, windows, IsFile);
        HKEY key = nullptr;
        error = RegOpenKeyExW(root, Redirected, 0, KEY_SET_VALUE | KEY_WOW64_64KEY, &key);
        if (error) return false;
        error = !before.empty() && !leads(before) && IsFile(program) ? RegSetValueExW(key, L"Debugger", 0, REG_SZ, reinterpret_cast<const BYTE*>(before.c_str()), static_cast<DWORD>((before.size() + 1) * sizeof(wchar_t))) : RegDeleteValueW(key, L"Debugger");
        RegCloseKey(key);
        DWORD keys = 1, values = 1; // a key that was made for it goes too
        if (!error && RegOpenKeyExW(root, Redirected, 0, KEY_QUERY_VALUE | KEY_WOW64_64KEY, &key) == ERROR_SUCCESS)
        {
            RegQueryInfoKeyW(key, nullptr, nullptr, nullptr, &keys, nullptr, nullptr, &values, nullptr, nullptr, nullptr, nullptr);
            RegCloseKey(key);
            if (!keys && !values) RegDeleteKeyExW(root, Redirected, KEY_WOW64_64KEY, 0);
        }
    }
    if (!error) RegDeleteKeyExW(root, Before, KEY_WOW64_64KEY, 0);
    return error == ERROR_SUCCESS;
}

bool KosTasks::InPlaceOfTaskManager(const wchar_t* commandLine)
{
    int count = 0;
    wchar_t** arguments = commandLine ? CommandLineToArgvW(commandLine, &count) : nullptr;
    if (!arguments) return false;
    const wchar_t* name = count > 1 ? wcsrchr(arguments[1], L'\\') : nullptr;
    const bool in = count > 1 && _wcsicmp(name ? name + 1 : arguments[1], L"taskmgr.exe") == 0;
    LocalFree(arguments);
    return in;
}

int KosTasks::Verb(const wchar_t* commandLine)
{
    int count = 0, verb = 0;
    wchar_t** arguments = commandLine ? CommandLineToArgvW(commandLine, &count) : nullptr;
    if (!arguments) return 0;
    if (count == 2) verb = wcscmp(arguments[1], L"--register") == 0 ? 1 : wcscmp(arguments[1], L"--unregister") == 0 ? 2 : 0;
    LocalFree(arguments);
    return verb;
}

#ifdef KOS_TASKS_EXPORTS
extern "C" int KosTasksRegister(const wchar_t* exe, const wchar_t* programs, int remove)
{
    const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool ok = remove ? KosTasks::Unregister(programs) : KosTasks::Register(exe, programs);
    if (SUCCEEDED(com)) CoUninitialize();
    return ok ? 1 : 0;
}

extern "C" int KosTasksRestoreTaskManager(const wchar_t* root, const wchar_t* exe)
{
    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, root, 0, KEY_ALL_ACCESS, &key) != ERROR_SUCCESS) return -1;
    const bool ok = KosTasks::RestoreTaskManager(key, exe);
    RegCloseKey(key);
    return ok ? 1 : 0;
}

extern "C" int KosTasksInPlace(const wchar_t* commandLine) { return KosTasks::InPlaceOfTaskManager(commandLine) ? 1 : 0; }

extern "C" int KosTasksVerb(const wchar_t* commandLine) { return KosTasks::Verb(commandLine); }
#endif
