// What starts with Windows (Startup.h).
#include "Startup.h"
#include <appmodel.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <wrl/client.h>
#include <ctime>
#include "Details.h"

using Microsoft::WRL::ComPtr;

namespace KosTasks
{
    namespace
    {
        using From = StartupItem::From;
        const wchar_t* const Approved = L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\";
        const wchar_t* const StoreApps = L"Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\";

        struct RegKey
        {
            HKEY It = nullptr;
            RegKey(HKEY root, const std::wstring& path, REGSAM rights = KEY_READ) { if (RegOpenKeyExW(root, path.c_str(), 0, rights | KEY_WOW64_64KEY, &It) != ERROR_SUCCESS) It = nullptr; }
            RegKey(const RegKey&) = delete;
            RegKey& operator=(const RegKey&) = delete;
            ~RegKey() { if (It) RegCloseKey(It); }
        };

        bool IsFile(const std::wstring& path) { const DWORD a = GetFileAttributesW(path.c_str()); return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY); }
        std::wstring Expanded(const std::wstring& text)
        {
            const DWORD size = ExpandEnvironmentStringsW(text.c_str(), nullptr, 0);
            std::wstring out(size, L'\0');
            if (!size || !ExpandEnvironmentStringsW(text.c_str(), out.data(), size)) return text;
            out.resize(size - 1);
            return out;
        }

        HKEY RootOf(From where) { return where == From::User || where == From::UserFolder || where == From::Store ? HKEY_CURRENT_USER : HKEY_LOCAL_MACHINE; }
        std::wstring MarkKey(From where) { return std::wstring(Approved) + (where == From::Machine32 ? L"Run32" : where == From::UserFolder || where == From::MachineFolder ? L"StartupFolder" : L"Run"); }
        std::wstring TaskKey(const StartupItem& i) { return std::wstring(StoreApps) + L"SystemAppData\\" + i.Package + L"\\" + i.Value; }

        /// Reads whether it is on; false when Windows' mark isn't one this understands.
        bool ReadMark(const StartupItem& item, bool& on)
        {
            if (item.Where == From::Store)
            {
                DWORD state = 0, size = sizeof state;
                if (RegGetValueW(HKEY_CURRENT_USER, TaskKey(item).c_str(), L"State", RRF_RT_REG_DWORD, nullptr, &state, &size) != ERROR_SUCCESS || state > 4) return false;
                on = state == 2 || state == 4; // on, or on by policy
                return true;
            }
            const RegKey key(RootOf(item.Where), MarkKey(item.Where));
            std::vector<uint8_t> mark(64);
            DWORD size = static_cast<DWORD>(mark.size()), type = 0;
            const LONG error = key.It ? RegQueryValueExW(key.It, item.Value.c_str(), nullptr, &type, mark.data(), &size) : ERROR_FILE_NOT_FOUND;
            if (error == ERROR_FILE_NOT_FOUND) { on = true; return true; }
            if (error != ERROR_SUCCESS || type != REG_BINARY || size == 0) return false;
            mark.resize(size);
            on = StartsWithWindows(mark);
            return true;
        }

        void Add(std::vector<StartupItem>& to, StartupItem item)
        {
            item.Known = ReadMark(item, item.On);
            item.Name = Shown(item.Name);
            to.push_back(std::move(item));
        }

        void ReadRun(std::vector<StartupItem>& to, From where, const std::wstring& windows)
        {
            const RegKey key(RootOf(where), where == From::Machine32 ? L"Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run" : L"Software\\Microsoft\\Windows\\CurrentVersion\\Run");
            if (!key.It) return;
            std::vector<wchar_t> name(16384), data(16384);
            for (DWORD i = 0;; i++)
            {
                DWORD nameSize = static_cast<DWORD>(name.size()), size = static_cast<DWORD>((data.size() - 1) * sizeof(wchar_t)), type = 0;
                const LONG error = RegEnumValueW(key.It, i, name.data(), &nameSize, nullptr, &type, reinterpret_cast<BYTE*>(data.data()), &size);
                if (error == ERROR_MORE_DATA) continue; // no command line is that long
                if (error != ERROR_SUCCESS) break;
                if (nameSize == 0 || (type != REG_SZ && type != REG_EXPAND_SZ)) continue;
                data[size / sizeof(wchar_t)] = 0;
                StartupItem item;
                item.Where = where;
                item.Value = item.Name = std::wstring(name.data(), nameSize);
                item.Command = data.data();
                item.Path = ProgramOf(Expanded(item.Command), windows, IsFile);
                Add(to, std::move(item));
            }
        }

        void ReadFolder(std::vector<StartupItem>& to, From where)
        {
            PWSTR folder = nullptr;
            if (FAILED(SHGetKnownFolderPath(where == From::UserFolder ? FOLDERID_Startup : FOLDERID_CommonStartup, 0, nullptr, &folder))) { CoTaskMemFree(folder); return; }
            const std::wstring path = folder;
            CoTaskMemFree(folder);
            WIN32_FIND_DATAW found;
            const HANDLE find = FindFirstFileW((path + L"\\*").c_str(), &found);
            if (find == INVALID_HANDLE_VALUE) return;
            do
            {
                if ((found.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) || _wcsicmp(found.cFileName, L"desktop.ini") == 0) continue;
                StartupItem item;
                item.Where = where;
                item.Value = item.Name = found.cFileName;
                item.Command = item.Path = path + L"\\" + found.cFileName;
                if (const size_t dot = item.Name.rfind(L'.'); dot != std::wstring::npos && dot) item.Name.resize(dot);
                ComPtr<IShellLinkW> link;
                ComPtr<IPersistFile> file;
                wchar_t target[MAX_PATH] = L"";
                // where a shortcut leads, as it is written: Windows isn't asked to look for a program that moved
                if (_wcsicmp(PathFindExtensionW(found.cFileName), L".lnk") == 0 && SUCCEEDED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&link))) && SUCCEEDED(link.As(&file)) &&
                    SUCCEEDED(file->Load(item.Path.c_str(), STGM_READ)) && link->GetPath(target, ARRAYSIZE(target), nullptr, SLGP_RAWPATH) == S_OK && *target)
                {
                    wchar_t arguments[2048] = L"";
                    item.Command = item.Path = Expanded(target);
                    if (SUCCEEDED(link->GetArguments(arguments, ARRAYSIZE(arguments))) && *arguments) item.Command = L"\"" + item.Path + L"\" " + arguments;
                }
                Add(to, std::move(item));
            } while (FindNextFileW(find, &found));
            FindClose(find);
        }

        /// A Store app's name and folder; the family's name when Windows gives none.
        void ReadPackage(StartupItem& item)
        {
            item.Name = item.Package.substr(0, item.Package.rfind(L'_'));
            UINT32 count = 0, length = 0;
            if (GetPackagesByPackageFamily(item.Package.c_str(), &count, nullptr, &length, nullptr) != ERROR_INSUFFICIENT_BUFFER || !count) return;
            std::vector<PWSTR> names(count);
            std::vector<wchar_t> buffer(length);
            if (GetPackagesByPackageFamily(item.Package.c_str(), &count, names.data(), &length, buffer.data()) != ERROR_SUCCESS || !count) return;
            const std::wstring key = std::wstring(StoreApps) + L"Repository\\Packages\\" + names[0];
            wchar_t text[1024] = L"", name[256] = L"";
            DWORD size = sizeof text;
            if (RegGetValueW(HKEY_CURRENT_USER, key.c_str(), L"DisplayName", RRF_RT_REG_SZ, nullptr, text, &size) == ERROR_SUCCESS && _wcsnicmp(text, (std::wstring(L"@{") + names[0]).c_str(), wcslen(names[0]) + 2) == 0 && SUCCEEDED(SHLoadIndirectString(text, name, ARRAYSIZE(name), nullptr)) && *name) item.Name = name;
            size = sizeof text;
            if (RegGetValueW(HKEY_CURRENT_USER, key.c_str(), L"PackageRootFolder", RRF_RT_REG_SZ, nullptr, text, &size) == ERROR_SUCCESS) item.Path = text;
        }

        void ReadStore(std::vector<StartupItem>& to)
        {
            const std::wstring root = std::wstring(StoreApps) + L"SystemAppData";
            const RegKey apps(HKEY_CURRENT_USER, root);
            wchar_t family[256], task[256];
            for (DWORD i = 0, size = ARRAYSIZE(family); apps.It && RegEnumKeyExW(apps.It, i, family, &size, nullptr, nullptr, nullptr, nullptr) == ERROR_SUCCESS; i++, size = ARRAYSIZE(family))
            {
                const RegKey app(HKEY_CURRENT_USER, root + L"\\" + family);
                for (DWORD j = 0, length = ARRAYSIZE(task); app.It && RegEnumKeyExW(app.It, j, task, &length, nullptr, nullptr, nullptr, nullptr) == ERROR_SUCCESS; j++, length = ARRAYSIZE(task))
                {
                    StartupItem item;
                    item.Where = From::Store; item.Package = family; item.Value = item.Command = task;
                    DWORD state = 0, bytes = sizeof state;
                    if (RegGetValueW(app.It, task, L"State", RRF_RT_REG_DWORD, nullptr, &state, &bytes) != ERROR_SUCCESS) continue; // not a startup task
                    item.Policy = state == 3 || state == 4;
                    ReadPackage(item);
                    Add(to, std::move(item));
                }
            }
        }
    }

    std::vector<StartupItem> ReadStartup()
    {
        wchar_t windows[MAX_PATH] = L"";
        GetWindowsDirectoryW(windows, ARRAYSIZE(windows));
        std::vector<StartupItem> items;
        for (const From where : { From::User, From::Machine, From::Machine32 }) ReadRun(items, where, windows);
        for (const From where : { From::UserFolder, From::MachineFolder }) ReadFolder(items, where);
        ReadStore(items);
        return items;
    }

    LONG SetStartup(const StartupItem& item, bool on)
    {
        if (!item.Known || item.Policy) return ERROR_NOT_SUPPORTED;
        LONG error;
        if (item.Where == From::Store)
        {
            const DWORD state = on ? 2 : 1, when = static_cast<DWORD>(time(nullptr)); // 1: off, by the user
            const RegKey key(HKEY_CURRENT_USER, TaskKey(item), KEY_SET_VALUE);
            if (!key.It) return ERROR_FILE_NOT_FOUND;
            error = RegSetValueExW(key.It, L"State", 0, REG_DWORD, reinterpret_cast<const BYTE*>(&state), sizeof state);
            if (!error && !on) RegSetValueExW(key.It, L"LastDisabledTime", 0, REG_DWORD, reinterpret_cast<const BYTE*>(&when), sizeof when);
        }
        else
        {
            struct { DWORD Flag; FILETIME When; } mark{ on ? 2ul : 3ul, {} }; // 12 bytes, as Windows' own list writes them
            static_assert(sizeof mark == 12);
            if (!on) GetSystemTimeAsFileTime(&mark.When);
            HKEY key = nullptr;
            error = RegCreateKeyExW(RootOf(item.Where), MarkKey(item.Where).c_str(), 0, nullptr, 0, KEY_SET_VALUE | KEY_WOW64_64KEY, nullptr, &key, nullptr);
            if (error) return error;
            error = RegSetValueExW(key, item.Value.c_str(), 0, REG_BINARY, reinterpret_cast<const BYTE*>(&mark), sizeof mark);
            RegCloseKey(key);
        }
        if (error) return error;
        bool now = !on;
        return ReadMark(item, now) && now == on ? ERROR_SUCCESS : ERROR_INVALID_DATA;
    }
}
