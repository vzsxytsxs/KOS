// KOS Tasks' Start menu shortcut (Register.h).
#include "Register.h"
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <wrl/client.h>
#include <cwchar>
#include "TasksCore.h"

using Microsoft::WRL::ComPtr;

namespace
{
    const wchar_t* const Name = L"KOS Tasks";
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

extern "C" int KosTasksVerb(const wchar_t* commandLine) { return KosTasks::Verb(commandLine); }
#endif
