// KOS Start: the KOS Start menu (C++, no .NET). KOS Engine starts it with Explorer's own token at sign-in while KOS Start is the chosen
// menu; it runs with Explorer's token (never more: what it opens gets the same token).
// - A hidden window (class KosStart.Menu) exists from the start and is only shown: KosShell.dll's handler on the taskbar's Start button
//   posts KosStart.Toggle to the hook thread's message-only window (class KosStart.Claim), and the low-level keyboard hook below takes
//   the Windows key alone. Both go through the same claim: if this process is gone, hung or slow, Windows' own Start menu opens
//   when it is in place (decision 0023). Choosing KOS Start in the toolbox renames it away (user decision, 2026-12-06): then a late
//   press waits for this menu (ClaimStep) and a missing or hung KosStart.exe means no menu opens.
// - Three layouts (B5c, the default; B1; B3), the user's config in %LocalAppData%\KOS\Start\start.json (written by KOS Toolbox and by the
//   pin/unpin here). Search: the apps of the Apps folder, the games of KOS Engine's library cache (%ProgramData%\TheKOS\Governor\
//   games.json, read at the first search of an opening and again only when it changed; never a launcher's files), Windows settings
//   pages and indexed files (Windows Search's own index, on this PC only). A game is pinned as "game:<id>" and played through its
//   launcher as the user. No network, no telemetry, no timers while idle: everything is read when the menu opens.
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <winternl.h>
#include <d3dkmthk.h>
#include <dwmapi.h>
#include <d2d1.h>
#include <dwrite.h>
#include <wincodec.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shellapi.h>
#include <propkey.h>
#include <mmdeviceapi.h>
#include <endpointvolume.h>
#include <wlanapi.h>
#include <powrprof.h>
#include <searchapi.h>
#include <oledb.h>
#include <commctrl.h>
#include <sddl.h>
#include <psapi.h>
#include <wtsapi32.h>
#define SECURITY_WIN32
#include <security.h>
#include <shlwapi.h>
#include <wincrypt.h>
#pragma comment(lib, "crypt32.lib") // CryptStringToBinaryW (the phone's icons)
#pragma comment(lib, "shlwapi.lib") // SHLoadIndirectString and SHCreateMemStream (the jump lists' texts and tasks); here, so shell\build.cmd stays as it is
#include <inspectable.h>
#include <roapi.h> // both before C++/WinRT, which then takes plain Windows Runtime interfaces too
#undef GetCurrentTime
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Devices.Radios.h>
#include <winrt/Windows.Data.Json.h>
#include <string>
#include <vector>
#include <map>
#include <mutex>
#include <thread>
#include <atomic>
#include <memory>
#include <condition_variable>
#include <algorithm>
#include <functional>
#include "StartCore.h"
#include "BarClick.h"
#include "PanelCore.h"
#include "Text.h"

using namespace KosStart;
using winrt::com_ptr;

namespace
{
    // ---------- basics ----------
    const UINT g_toggle = RegisterWindowMessageW(L"KosStart.Toggle");
    const UINT WmShow = WM_APP + 1, WmFilesDone = WM_APP + 2, WmAppsDone = WM_APP + 3, WmStatesDone = WM_APP + 4, WmLog = WM_APP + 6, WmFolderPicked = WM_APP + 7, WmBarMenu = WM_APP + 8, WmBarIcons = WM_APP + 9, WmBarPin = WM_APP + 16, WmGhostFrame = WM_APP + 20, WmMenuFrame = WM_APP + 21;
    // Messages of the hook thread.
    const UINT HookMask = WM_APP + 10, HookMouseOn = WM_APP + 11, HookMouseOff = WM_APP + 12, HookReinstall = WM_APP + 13, HookOpen = WM_APP + 14, HookLogKey = WM_APP + 15, HookNoTap = WM_APP + 19;
    DWORD g_hookThread;
    // A Windows key press or a Start button click handed to the menu: the menu claims it (Pending to Taken) when it acts on it; the hook thread abandons it after
    // ClaimMs (Pending to Abandoned) and opens Windows' Start menu instead. Exactly one of them wins, so a menu that is slow, stuck or
    // can't draw never eats the press.
    enum Claim : int { Idle, Pending, Taken, Abandoned };
    std::atomic<int> g_claim{ Idle };
    const UINT ClaimMs = 250;
    // Windows' own Start menu app is in place (not renamed away, as choosing KOS Start in the toolbox does): only then is a late press
    // given to it. Read by the menu's thread at start and at each open, never by the hook thread.
    std::atomic<bool> g_windowsStart{ true };
    bool WindowsStartThere()
    {
        wchar_t windows[MAX_PATH];
        if (!GetWindowsDirectoryW(windows, MAX_PATH)) return true; // can't tell: as before, Windows' menu takes a late press
        const std::wstring exe = std::wstring(windows) + L"\\SystemApps\\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\\StartMenuExperienceHost.exe";
        return GetFileAttributesW(exe.c_str()) != INVALID_FILE_ATTRIBUTES;
    }
    // The same for Windows' quick settings (ShellHost.exe): renamed away, a press the quick panel is late for waits for it.
    std::atomic<bool> g_windowsQuick{ true };
    bool WindowsQuickThere()
    {
        wchar_t system[MAX_PATH];
        return !GetSystemDirectoryW(system, MAX_PATH) || GetFileAttributesW((std::wstring(system) + L"\\ShellHost.exe").c_str()) != INVALID_FILE_ATTRIBUTES;
    }
    // And for Windows' calendar (ShellExperienceHost.exe).
    std::atomic<bool> g_windowsCalendar{ true };
    bool WindowsCalendarThere()
    {
        wchar_t windows[MAX_PATH];
        return !GetWindowsDirectoryW(windows, MAX_PATH)
            || GetFileAttributesW((std::wstring(windows) + L"\\SystemApps\\ShellExperienceHost_cw5n1h2txyewy\\ShellExperienceHost.exe").c_str()) != INVALID_FILE_ATTRIBUTES;
    }
    HWND g_menu;
    bool g_perf;
#ifdef KOS_START_PROBE
    bool g_testStall; // VM failure test (build.cmd startprobe, --test-stall): the menu's thread stalls 1.5 s before it acts on a press
    bool g_testNoForeground; // --test-noforeground: the first SetForegroundWindow is skipped, as when Windows refuses it (the fallback runs)
    bool g_testNoHook; // --test-nohook: no low-level keyboard hook at all (a hook Windows dropped): the Windows key must still work
    bool g_testDropHook; // --test-drophook: the hook is removed behind KosStart's back once, right after it is installed (as Windows drops one)
    bool g_testBar; // --test-bar: a second KosStart beside the installed one, for the taskbar menu alone (no single-instance check, no keyboard hook or raw input)
#endif
    LARGE_INTEGER g_freq, g_keyAt;

    std::wstring Folder()
    {
        wchar_t* local = nullptr;
        std::wstring dir;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &local))) dir = std::wstring(local) + L"\\KOS\\Start";
        CoTaskMemFree(local);
        return dir;
    }
    std::wstring ConfigPath() { return Folder() + L"\\start.json"; }
    /// KOS Toolbox's preferences (read only, for its animations switch).
    std::wstring ToolboxSettingsPath() { const auto dir = Folder(); return dir.empty() ? dir : dir.substr(0, dir.size() - 5) + L"Toolbox\\settings.json"; }
    std::wstring StatePath() { return Folder() + L"\\kos-state.json"; }

    /// KosStart.log next to the config (only with --perf, or for a failure worth seeing); cut when it passes 256 KB.
    std::mutex g_logLock;
    std::vector<std::wstring> g_logQueue; // the hook thread's lines, for the menu's thread

    /// A finished log line (with its time) appended to KosStart.log.
    void WriteLogLine(const std::wstring& text)
    {
        const auto dir = Folder();
        if (dir.empty()) return;
        SHCreateDirectoryExW(nullptr, dir.c_str(), nullptr);
        const auto path = dir + L"\\KosStart.log";
        WIN32_FILE_ATTRIBUTE_DATA a{};
        const bool big = GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &a) && a.nFileSizeLow > 256 * 1024;
        auto f = CreateFileW(path.c_str(), big ? GENERIC_WRITE : FILE_APPEND_DATA, FILE_SHARE_READ, nullptr, big ? CREATE_ALWAYS : OPEN_ALWAYS, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE) return;
        const int n = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, nullptr, 0, nullptr, nullptr);
        std::string utf8(n, '\0');
        WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, utf8.data(), n, nullptr, nullptr);
        DWORD w; WriteFile(f, utf8.data(), n - 1, &w, nullptr);
        CloseHandle(f);
    }

    void Log(const std::wstring& line)
    {
        SYSTEMTIME t; GetLocalTime(&t); // the time it happened, also for a line the hook thread queues
        wchar_t stamp[32]; swprintf_s(stamp, L"%02d:%02d:%02d.%03d ", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
        const auto text = stamp + line + L"\r\n";
        // Never a file write on the hook thread: under the 1 ms hook timeout it would get the keyboard hook dropped. The menu's thread
        // writes the queued lines (WmLog carries nothing: another process could post it too).
        if (GetCurrentThreadId() == g_hookThread && g_menu)
        {
            { std::lock_guard g(g_logLock); g_logQueue.push_back(text); }
            PostMessageW(g_menu, WmLog, 0, 0);
            return;
        }
        WriteLogLine(text);
    }

    /// A UTF-8 file's text; empty when it is missing, unreadable or not under max bytes.
    std::wstring ReadText(const std::wstring& path, long long max = 1024 * 1024)
    {
        auto f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE) return {};
        LARGE_INTEGER size{};
        std::string bytes;
        if (GetFileSizeEx(f, &size) && size.QuadPart > 0 && size.QuadPart < max)
        {
            bytes.resize(static_cast<size_t>(size.QuadPart));
            DWORD read = 0;
            if (!ReadFile(f, bytes.data(), static_cast<DWORD>(bytes.size()), &read, nullptr)) read = 0;
            bytes.resize(read);
        }
        CloseHandle(f);
        if (bytes.size() >= 3 && static_cast<unsigned char>(bytes[0]) == 0xEF && static_cast<unsigned char>(bytes[1]) == 0xBB && static_cast<unsigned char>(bytes[2]) == 0xBF) bytes.erase(0, 3);
        const int n = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
        std::wstring text(n, L'\0');
        MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), text.data(), n);
        return text;
    }

    /// Written to a temp file next to it and moved over it: a reader never sees half a file.
    bool WriteText(const std::wstring& path, const std::wstring& text)
    {
        SHCreateDirectoryExW(nullptr, Folder().c_str(), nullptr);
        const auto temp = path + L".tmp";
        auto f = CreateFileW(temp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        if (f == INVALID_HANDLE_VALUE) return false;
        const int n = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, nullptr, 0, nullptr, nullptr);
        std::string utf8(n, '\0');
        WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, utf8.data(), n, nullptr, nullptr);
        DWORD w;
        const bool ok = WriteFile(f, utf8.data(), n - 1, &w, nullptr) && w == static_cast<DWORD>(n - 1);
        CloseHandle(f);
        return ok && MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING);
    }

    DWORD RegDword(HKEY root, const wchar_t* key, const wchar_t* name, DWORD fallback)
    {
        DWORD v = 0, size = sizeof v;
        return RegGetValueW(root, key, name, RRF_RT_REG_DWORD, nullptr, &v, &size) == ERROR_SUCCESS ? v : fallback;
    }

    /// KOS's language (UiLanguage): HKCU\Software\TheKOS, Language exactly "pt-BR" is Portuguese; absent, unreadable or anything else
    /// is English (never Windows' language). True when it changed since the last read.
    bool ReadLanguage()
    {
        wchar_t v[8] = L"";
        DWORD size = sizeof v;
        const bool pt = RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS", L"Language", RRF_RT_REG_SZ, nullptr, v, &size) == ERROR_SUCCESS && wcscmp(v, L"pt-BR") == 0;
        return Text::Portuguese.exchange(pt) != pt;
    }

    // ---------- config ----------
    Config g_config;
    FILETIME g_configTime{};

    /// Read again when the file changed since (the Toolbox writes it); a missing or broken file is the defaults.
    void LoadConfig()
    {
        WIN32_FILE_ATTRIBUTE_DATA a{};
        const bool exists = GetFileAttributesExW(ConfigPath().c_str(), GetFileExInfoStandard, &a);
        if (exists && CompareFileTime(&a.ftLastWriteTime, &g_configTime) == 0) return;
        g_configTime = exists ? a.ftLastWriteTime : FILETIME{};
        try { g_config = ParseConfig(exists ? ReadText(ConfigPath()) : L""); }
        catch (...) { g_config = ParseConfig(L""); }
#ifdef KOS_START_PROBE // --layout=B1 or B3: another look than the user's, whose file isn't touched
        if (const auto at = wcsstr(GetCommandLineW(), L"--layout=")) g_config.Layout = at[10] == L'1' ? LayoutKind::B1 : at[10] == L'3' ? LayoutKind::B3 : LayoutKind::B5c;
#endif
    }

    // ---------- apps ----------
    struct App { std::wstring Name, Id; }; // Id: the Apps folder parsing name
    std::mutex g_appsLock;
    std::shared_ptr<const std::vector<App>> g_apps = std::make_shared<std::vector<App>>();
    std::atomic<bool> g_appsLoading;
    ULONGLONG g_appsAt;

    void LoadAppsAsync()
    {
        if (g_appsLoading.exchange(true)) return;
        std::thread([]
        {
            auto list = std::make_shared<std::vector<App>>();
            if (SUCCEEDED(CoInitializeEx(nullptr, COINIT_MULTITHREADED)))
            {
                com_ptr<IShellItem> folder;
                com_ptr<IEnumShellItems> items;
                if (SUCCEEDED(SHGetKnownFolderItem(FOLDERID_AppsFolder, KF_FLAG_DEFAULT, nullptr, IID_PPV_ARGS(folder.put())))
                    && SUCCEEDED(folder->BindToHandler(nullptr, BHID_EnumItems, IID_PPV_ARGS(items.put()))))
                {
                    com_ptr<IShellItem> item;
                    while (items->Next(1, item.put(), nullptr) == S_OK)
                    {
                        wchar_t* name = nullptr, * id = nullptr;
                        if (SUCCEEDED(item->GetDisplayName(SIGDN_NORMALDISPLAY, &name)) && SUCCEEDED(item->GetDisplayName(SIGDN_PARENTRELATIVEPARSING, &id)))
                            list->push_back({ name, id });
                        CoTaskMemFree(name); CoTaskMemFree(id);
                        item = nullptr;
                    }
                }
                CoUninitialize();
            }
            std::sort(list->begin(), list->end(), [](const App& a, const App& b) { return CompareStringOrdinal(a.Name.c_str(), -1, b.Name.c_str(), -1, TRUE) == CSTR_LESS_THAN; });
            { std::lock_guard g(g_appsLock); g_apps = list; }
            g_appsLoading = false;
            PostMessageW(g_menu, WmAppsDone, 0, 0);
        }).detach();
    }

    std::shared_ptr<const std::vector<App>> Apps() { std::lock_guard g(g_appsLock); return g_apps; }

    /// The KOS apps by name, when the Apps folder has no shortcut for them (an image without Start menu shortcuts).
    /// (KOS Equalizer is KOS Toolbox's Audio › Equalizer tab since Phase 17: no app of its own.)
    std::wstring KosAppPath(const std::wstring& name)
    {
        static const std::pair<const wchar_t*, const wchar_t*> known[] = { { L"KOS Toolbox", L"toolbox\\KosToolbox.exe" }, { L"KOS Governor", L"governor\\KosGovernor.exe" },
            { L"KOS Firewall", L"firewall\\KosFirewall.exe" }, { L"KOS Builder", L"builder\\KosBuilder.exe" } };
        wchar_t* pf = nullptr;
        std::wstring result;
        for (auto& [n, rel] : known)
            if (CompareStringOrdinal(n, -1, name.c_str(), -1, TRUE) == CSTR_EQUAL && SUCCEEDED(SHGetKnownFolderPath(FOLDERID_ProgramFilesX64, 0, nullptr, &pf)))
            {
                const auto path = std::wstring(pf) + L"\\KOS\\" + rel;
                if (GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES) result = path;
            }
        CoTaskMemFree(pf);
        return result;
    }

    // ---------- games ----------
    // KOS Engine's game library cache (written by the engine as administrator, readable by the user): never a launcher's own files.
    // Read at the first search after the menu opens (and at an open when a game is pinned), again only when its time changed.
    std::vector<Game> g_games;
    FILETIME g_gamesTime{};
    bool g_gamesChecked; // its time was looked at since the menu opened
    std::map<std::wstring, com_ptr<ID2D1Bitmap>> g_icons; // by app id (or path); a null entry is "no icon"

    std::wstring GamesPath()
    {
        wchar_t* data = nullptr;
        std::wstring path;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_ProgramData, 0, nullptr, &data))) path = std::wstring(data) + L"\\TheKOS\\Governor\\games.json";
        CoTaskMemFree(data);
        return path;
    }

    void LoadGames()
    {
        if (g_gamesChecked) return;
        g_gamesChecked = true;
        const auto path = GamesPath();
        WIN32_FILE_ATTRIBUTE_DATA a{};
        const bool exists = !path.empty() && GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &a);
        const FILETIME time = exists ? a.ftLastWriteTime : FILETIME{};
        if (CompareFileTime(&time, &g_gamesTime) == 0) return;
        g_gamesTime = time;
        LARGE_INTEGER from; QueryPerformanceCounter(&from);
        // KOS Engine (elevated) writes it: a games.json another account owns is not read (as GameLibrary.Problem refuses it in C#)
        try { g_games = exists && AdminOwned(path) ? ParseGames(ReadText(path, static_cast<long long>(MaxGamesBytes))) : std::vector<Game>{}; }
        catch (...) { g_games.clear(); }
        for (auto it = g_icons.begin(); it != g_icons.end();) it = it->first.rfind(GamePrefix, 0) == 0 ? g_icons.erase(it) : std::next(it); // a cover may have changed
        if (g_perf)
        {
            LARGE_INTEGER now, freq; QueryPerformanceCounter(&now); QueryPerformanceFrequency(&freq);
            Log(L"perf: games.json read, " + std::to_wstring(g_games.size()) + L" games in " + std::to_wstring((now.QuadPart - from.QuadPart) * 1000 / freq.QuadPart) + L" ms");
        }
    }

    bool IsGamePin(const std::wstring& pin) { return pin.rfind(GamePrefix, 0) == 0; }

    /// The game a "game:<id>" pin (or result) names; null when the library hasn't it.
    const Game* FindGame(const std::wstring& pin)
    {
        if (!IsGamePin(pin)) return nullptr;
        const auto id = pin.c_str() + wcslen(GamePrefix);
        for (const auto& g : g_games) if (CompareStringOrdinal(g.Id.c_str(), -1, id, -1, TRUE) == CSTR_EQUAL) return &g;
        return nullptr;
    }

    /// A full local path (never a network path, so nothing the menu draws or checks waits on a network) to a file of one of the
    /// extensions, under max bytes.
    bool LocalFile(const std::wstring& path, std::initializer_list<const wchar_t*> extensions, unsigned long long max = ~0ull)
    {
        if (path.empty() || LocalPath(path) != path || GetDriveTypeW((path.substr(0, 2) + L"\\").c_str()) == DRIVE_REMOTE) return false;
        const auto dot = path.find_last_of(L'.');
        if (dot == std::wstring::npos || std::none_of(extensions.begin(), extensions.end(), [&](const wchar_t* e) { return _wcsicmp(path.c_str() + dot, e) == 0; })) return false;
        WIN32_FILE_ATTRIBUTE_DATA a{};
        return GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &a) && !(a.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)
            && (static_cast<unsigned long long>(a.nFileSizeHigh) << 32 | a.nFileSizeLow) < max;
    }

    /// GameLaunch's check that a program is there, on the worker that starts it.
    bool LocalProgram(const std::wstring& path) { return LocalFile(path, { L".exe" }); }

    /// A pin as shown: an app of the Apps folder by its id or its name, or a KOS app's exe, or a game of the library ("game:<id>",
    /// named by the library). Empty Id: not found (not shown).
    App ResolvePin(const std::wstring& pin, const std::vector<App>& apps)
    {
        if (IsGamePin(pin)) { const auto g = FindGame(pin); return g ? App{ g->Name, pin } : App{}; }
        for (auto& a : apps) if (CompareStringOrdinal(a.Id.c_str(), -1, pin.c_str(), -1, TRUE) == CSTR_EQUAL) return a;
        for (auto& a : apps) if (CompareStringOrdinal(a.Name.c_str(), -1, pin.c_str(), -1, TRUE) == CSTR_EQUAL) return a;
        if (auto path = KosAppPath(pin); !path.empty()) return { pin, path };
        return {};
    }

    // ---------- the things the menu opens ----------
    void OpenParsingNow(const std::wstring& parsing, bool appsFolder, bool admin = false)
    {
        com_ptr<IShellItem> item;
        const auto name = appsFolder && parsing.find(L':') != 1 ? L"shell:AppsFolder\\" + parsing : parsing; // a full path opens as itself
        if (FAILED(SHCreateItemFromParsingName(name.c_str(), nullptr, IID_PPV_ARGS(item.put())))) { Log(L"can't open " + name); return; }
        PIDLIST_ABSOLUTE pidl = nullptr;
        if (FAILED(SHGetIDListFromObject(item.get(), &pidl))) return;
        SHELLEXECUTEINFOW info{ sizeof info };
        info.fMask = SEE_MASK_IDLIST | SEE_MASK_FLAG_NO_UI | SEE_MASK_NOASYNC; // the worker ends right after: the shell must finish first
        info.lpIDList = pidl;
        info.lpVerb = admin ? L"runas" : nullptr;
        info.nShow = SW_SHOWNORMAL;
        if (!ShellExecuteExW(&info)) Log(L"open failed: " + name + L" (" + std::to_wstring(GetLastError()) + L")");
        CoTaskMemFree(pidl);
    }

    void OpenUriNow(const std::wstring& uri) { ShellExecuteW(nullptr, L"open", uri.c_str(), nullptr, nullptr, SW_SHOWNORMAL); }

    /// KOS Toolbox (installed in Program Files\KOS; it restarts as administrator itself when a change needs it). arguments: what to open (--page/--item).
    void OpenToolboxNow(const std::wstring& arguments)
    {
        const auto exe = KosAppPath(L"KOS Toolbox");
        if (!exe.empty()) ShellExecuteW(nullptr, L"open", exe.c_str(), arguments.c_str(), nullptr, SW_SHOWNORMAL);
    }

    /// What the menu opens is started on a worker of its own: the menu's thread never waits on the shell.
    void Launch(std::function<void()> work)
    {
        std::thread([work]
        {
            const bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE));
            try { work(); }
            catch (...) { Log(L"opening failed"); }
            if (com) CoUninitialize();
        }).detach();
    }
    void OpenParsing(const std::wstring& parsing, bool appsFolder, bool admin = false) { Launch([parsing, appsFolder, admin] { OpenParsingNow(parsing, appsFolder, admin); }); }

    // ---------- commands, as the Run box finds them ----------
    /// The folders commands are looked for in (StartCore's CommandDirs, without the network drives), listed when the menu opens: a
    /// search then never waits for a network.
    std::wstring g_commandDirs;
    void ListCommandDirs()
    {
        wchar_t system[MAX_PATH], windows[MAX_PATH];
        g_commandDirs.clear();
        if (!GetSystemDirectoryW(system, MAX_PATH) || !GetWindowsDirectoryW(windows, MAX_PATH)) return;
        std::wstring path;
        if (const DWORD n = GetEnvironmentVariableW(L"PATH", nullptr, 0)) { path.resize(n); path.resize(GetEnvironmentVariableW(L"PATH", path.data(), n)); }
        g_commandDirs = CommandDirs(system, windows, path, [](wchar_t drive)
        {
            const wchar_t root[] = { drive, L':', L'\\', 0 }; // "Z:/bin" too: the root is always "Z:\"
            return GetDriveTypeW(root) == DRIVE_REMOTE;
        });
    }

    /// The file a command's name stands for: looked for in System32, the Windows folder and PATH (g_commandDirs), then in App Paths
    /// (the user's, then the machine's), with each program extension in turn. Never the current folder or a network path. Empty when
    /// there is none.
    std::wstring ResolveCommand(const std::wstring& name)
    {
        const auto& dirs = g_commandDirs;
        if (dirs.empty()) return {};
        const auto found = FindCommand(dirs, name, [](const std::wstring& path)
        {
            const DWORD a = GetFileAttributesW(path.c_str());
            return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
        });
        if (!found.empty()) return found;
        for (const auto& file : CommandFiles(name))
            for (HKEY root : { HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE })
            {
                wchar_t value[MAX_PATH * 2]; DWORD size = sizeof value;
                const auto key = L"Software\\Microsoft\\Windows\\CurrentVersion\\App Paths\\" + file;
                if (RegGetValueW(root, key.c_str(), nullptr, RRF_RT_REG_SZ, nullptr, value, &size) != ERROR_SUCCESS) continue; // RRF_RT_REG_SZ also expands REG_EXPAND_SZ
                std::wstring path = value;
                if (path.size() > 1 && path.front() == L'"') path = path.substr(1, path.find(L'"', 1) - 1);
                if (!DrivePath(path) || GetDriveTypeW((path.substr(0, 2) + L"\\").c_str()) == DRIVE_REMOTE) continue;
                const DWORD a = GetFileAttributesW(path.c_str());
                if (a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY)) return path;
            }
        return {};
    }

    /// Starts a resolved command with its arguments in the user's folder, as the Run box does; admin: elevated ("runas"; a Control
    /// Panel file has no such verb, so control.exe is elevated with it).
    void RunCommand(std::wstring path, std::wstring arguments, bool admin)
    {
        Launch([path, arguments, admin]() mutable
        {
            if (admin && path.size() > 4 && _wcsicmp(path.c_str() + path.size() - 4, L".cpl") == 0)
            {
                wchar_t system[MAX_PATH];
                if (!GetSystemDirectoryW(system, MAX_PATH)) return;
                arguments = L"\"" + path + L"\"" + (arguments.empty() ? L"" : L" " + arguments);
                path = std::wstring(system) + L"\\control.exe";
            }
            wchar_t home[MAX_PATH];
            const bool hasHome = GetEnvironmentVariableW(L"USERPROFILE", home, MAX_PATH) != 0;
            SHELLEXECUTEINFOW info{ sizeof info };
            info.fMask = SEE_MASK_NOASYNC;
            info.lpVerb = admin ? L"runas" : nullptr;
            info.lpFile = path.c_str();
            info.lpParameters = arguments.empty() ? nullptr : arguments.c_str();
            info.lpDirectory = hasHome ? home : nullptr;
            info.nShow = SW_SHOWNORMAL;
            if (!ShellExecuteExW(&info) && GetLastError() != ERROR_CANCELLED) Log(L"command failed: " + path + L" (" + std::to_wstring(GetLastError()) + L")");
        });
    }
    void OpenUri(const std::wstring& uri) { Launch([uri] { OpenUriNow(uri); }); }
    void OpenToolbox(const std::wstring& arguments) { Launch([arguments] { OpenToolboxNow(arguments); }); }

    /// Play: as KOS Engine's GameLaunch, built again from the cached entry on the worker (where its files are checked): the
    /// launcher's link, or the program in its own folder, as the user (never elevated by KOS Start).
    void PlayGame(const std::wstring& pin)
    {
        const auto game = FindGame(pin);
        if (!game) return;
        Launch([g = *game]
        {
            GameStart start;
            if (!GameLaunch(g, start, LocalProgram)) { Log(L"can't play " + g.Id + L": its launcher or program wasn't found"); return; }
            if (start.Uri) { OpenUriNow(start.Program); return; }
            const auto folder = start.Program.substr(0, start.Program.find_last_of(L'\\'));
            SHELLEXECUTEINFOW info{ sizeof info };
            info.fMask = SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI;
            info.lpFile = start.Program.c_str();
            info.lpParameters = start.Arguments.empty() ? nullptr : start.Arguments.c_str();
            info.lpDirectory = folder.c_str();
            info.nShow = SW_SHOWNORMAL;
            if (!ShellExecuteExW(&info) && GetLastError() != ERROR_CANCELLED) Log(L"play failed: " + start.Program + L" (" + std::to_wstring(GetLastError()) + L")");
        });
    }

    // ---------- folders, recent files, file search ----------
    struct Place { std::wstring Name, Path; };
    /// B1's folders as the config names them: Windows' own (FolderNames: their display name and path, in the same order as the ids
    /// below) or a full path (named by its last part; no disk access, so a missing drive can't slow the menu). One that can't be
    /// resolved keeps its place, without a name or path, so the index stays the config's (the right-click menu removes by it).
    std::vector<Place> FolderPlaces(const std::vector<std::wstring>& folders)
    {
        static const KNOWNFOLDERID ids[] = { FOLDERID_Documents, FOLDERID_Downloads, FOLDERID_Pictures, FOLDERID_Videos, FOLDERID_Music, FOLDERID_Desktop };
        static_assert(std::size(ids) == std::size(FolderNames));
        std::vector<Place> r;
        for (const auto& f : folders)
        {
            const auto known = std::find_if(std::begin(FolderNames), std::end(FolderNames), [&](const wchar_t* n) { return f == n; });
            if (known == std::end(FolderNames))
            {
                std::wstring name = f;
                while (name.size() > 3 && (name.back() == L'\\' || name.back() == L'/')) name.pop_back();
                if (const auto cut = name.find_last_of(L"\\/"); cut != std::wstring::npos && cut + 1 < name.size()) name = name.substr(cut + 1);
                r.push_back({ name, f });
                continue;
            }
            Place place;
            com_ptr<IShellItem> item;
            wchar_t* name = nullptr, * path = nullptr;
            if (SUCCEEDED(SHGetKnownFolderItem(ids[known - std::begin(FolderNames)], KF_FLAG_DEFAULT, nullptr, IID_PPV_ARGS(item.put())))
                && SUCCEEDED(item->GetDisplayName(SIGDN_NORMALDISPLAY, &name)) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
                place = { name, path };
            CoTaskMemFree(name); CoTaskMemFree(path);
            r.push_back(place);
        }
        return r;
    }

    /// Windows' recent files are off (the user's switch, or a policy): B3's Recent section isn't shown then.
    bool RecentOff(bool& byPolicy)
    {
        byPolicy = RegDword(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", L"NoRecentDocsHistory", 0) == 1
            || RegDword(HKEY_LOCAL_MACHINE, L"Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", L"NoRecentDocsHistory", 0) == 1;
        return byPolicy || RegDword(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"Start_TrackDocs", 1) == 0;
    }

    std::vector<Place> RecentFiles(size_t max)
    {
        std::vector<std::pair<FILETIME, Place>> found;
        wchar_t* recent = nullptr;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Recent, 0, nullptr, &recent)))
        {
            WIN32_FIND_DATAW d;
            const std::wstring dir(recent);
            auto h = FindFirstFileW((dir + L"\\*.lnk").c_str(), &d);
            if (h != INVALID_HANDLE_VALUE)
            {
                do
                {
                    std::wstring name(d.cFileName);
                    name.resize(name.size() - 4);
                    found.push_back({ d.ftLastWriteTime, { name, dir + L"\\" + d.cFileName } });
                } while (FindNextFileW(h, &d));
                FindClose(h);
            }
        }
        CoTaskMemFree(recent);
        std::sort(found.begin(), found.end(), [](auto& a, auto& b) { return CompareFileTime(&a.first, &b.first) > 0; });
        std::vector<Place> r;
        for (auto& f : found) { if (r.size() >= max) break; r.push_back(f.second); }
        return r;
    }

    bool IndexingOn()
    {
        bool on = false;
        if (auto scm = OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT))
        {
            if (auto svc = OpenServiceW(scm, L"WSearch", SERVICE_QUERY_STATUS))
            {
                SERVICE_STATUS s{};
                on = QueryServiceStatus(svc, &s) && s.dwCurrentState == SERVICE_RUNNING;
                CloseServiceHandle(svc);
            }
            CloseServiceHandle(scm);
        }
        return on;
    }

    /// The user's indexed files whose name contains the text (Windows Search's own index, read through its OLE DB provider).
    std::vector<Place> SearchFiles(const std::wstring& text, size_t max)
    {
        std::wstring q;
        for (wchar_t c : text) if (c != L'\'' && c != L'%' && c != L'_' && c != L'[' && c != L']' && c >= 32 && q.size() < 64) q += c; // no SQL or LIKE syntax
        if (q.size() < 2) return {};
        wchar_t* profile = nullptr;
        std::wstring scope;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Profile, 0, nullptr, &profile))) scope = profile;
        CoTaskMemFree(profile);
        std::replace(scope.begin(), scope.end(), L'\'', L'_');
        const auto sql = L"SELECT TOP " + std::to_wstring(max) + L" System.ItemNameDisplay, System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:" + scope
            + L"' AND System.ItemNameDisplay LIKE '%" + q + L"%' ORDER BY System.DateModified DESC";
        std::vector<Place> r;
        com_ptr<IDBInitialize> init;
        CLSID collator{};
        if (FAILED(CLSIDFromProgID(L"Search.CollatorDSO", &collator))) return r;
        if (FAILED(CoCreateInstance(collator, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(init.put()))) || FAILED(init->Initialize())) return r;
        com_ptr<IDBCreateSession> sessions = init.try_as<IDBCreateSession>();
        com_ptr<IDBCreateCommand> commands;
        com_ptr<ICommandText> command;
        com_ptr<IRowset> rows;
        if (!sessions || FAILED(sessions->CreateSession(nullptr, IID_IDBCreateCommand, reinterpret_cast<IUnknown**>(commands.put())))
            || FAILED(commands->CreateCommand(nullptr, IID_ICommandText, reinterpret_cast<IUnknown**>(command.put())))
            || FAILED(command->SetCommandText(DBGUID_DEFAULT, sql.c_str()))
            || FAILED(command->Execute(nullptr, IID_IRowset, nullptr, nullptr, reinterpret_cast<IUnknown**>(rows.put()))) || !rows) return r;
        struct Row { DBSTATUS NameStatus; DBLENGTH NameLength; wchar_t Name[260]; DBSTATUS PathStatus; DBLENGTH PathLength; wchar_t Path[1024]; };
        DBBINDING bind[2]{};
        for (int i = 0; i < 2; i++)
        {
            bind[i].iOrdinal = i + 1;
            bind[i].dwPart = DBPART_VALUE | DBPART_LENGTH | DBPART_STATUS;
            bind[i].dwMemOwner = DBMEMOWNER_CLIENTOWNED;
            bind[i].wType = DBTYPE_WSTR;
        }
        bind[0].obStatus = offsetof(Row, NameStatus); bind[0].obLength = offsetof(Row, NameLength); bind[0].obValue = offsetof(Row, Name); bind[0].cbMaxLen = sizeof(Row::Name);
        bind[1].obStatus = offsetof(Row, PathStatus); bind[1].obLength = offsetof(Row, PathLength); bind[1].obValue = offsetof(Row, Path); bind[1].cbMaxLen = sizeof(Row::Path);
        com_ptr<IAccessor> accessor = rows.try_as<IAccessor>();
        HACCESSOR h = 0;
        if (!accessor || FAILED(accessor->CreateAccessor(DBACCESSOR_ROWDATA, 2, bind, sizeof(Row), &h, nullptr))) return r;
        HROW handles[16];
        HROW* p = handles;
        DBCOUNTITEM got = 0;
        while (r.size() < max && SUCCEEDED(rows->GetNextRows(DB_NULL_HCHAPTER, 0, 16, &got, &p)) && got > 0)
        {
            for (DBCOUNTITEM i = 0; i < got; i++)
            {
                Row row{};
                if (SUCCEEDED(rows->GetData(handles[i], h, &row)) && row.NameStatus == DBSTATUS_S_OK && row.PathStatus == DBSTATUS_S_OK && r.size() < max)
                    r.push_back({ row.Name, row.Path });
            }
            rows->ReleaseRows(got, handles, nullptr, nullptr, nullptr);
        }
        accessor->ReleaseAccessor(h, nullptr);
        return r;
    }

    // The search worker: the newest query only; the UI thread takes results for the query it still shows.
    std::mutex g_searchLock;
    std::condition_variable g_searchWake;
    std::wstring g_searchQuery;
    unsigned g_searchAsked, g_searchDone;
    std::vector<Place> g_searchFiles;

    void SearchThread()
    {
        if (FAILED(CoInitializeEx(nullptr, COINIT_MULTITHREADED))) return;
        unsigned seen = 0;
        for (;;)
        {
            std::wstring q;
            unsigned id;
            {
                std::unique_lock g(g_searchLock);
                g_searchWake.wait(g, [&] { return g_searchAsked != seen; });
                q = g_searchQuery; id = seen = g_searchAsked;
            }
            Sleep(120); // typing: wait for the next key before asking the index
            { std::lock_guard g(g_searchLock); if (g_searchAsked != id) continue; }
            std::vector<Place> files;
            try { files = SearchFiles(q, 5); }
            catch (...) { files.clear(); }
            { std::lock_guard g(g_searchLock); if (g_searchAsked != id) continue; g_searchFiles = files; g_searchDone = id; }
            PostMessageW(g_menu, WmFilesDone, id, 0);
        }
    }

    // ---------- quick buttons ----------
    struct QuickState { std::wstring Id, Label, Value, Tip; wchar_t Glyph; bool On = false, Locked = false, Available = true; };
    std::atomic<int> g_wifi{ -1 }, g_bluetooth{ -1 }; // -1 none, 0 off, 1 on (radios, read on a worker)
    std::wstring g_ssid;
    std::mutex g_radioLock;

    /// Wi-Fi and Bluetooth radios (and the connected network's name), on the calling worker thread.
    void ReadRadios()
    {
        try
        {
            using namespace winrt::Windows::Devices::Radios;
            int wifi = -1, bt = -1;
            for (const auto& radio : Radio::GetRadiosAsync().get())
            {
                const int on = radio.State() == RadioState::On ? 1 : 0;
                if (radio.Kind() == RadioKind::WiFi) wifi = std::max(wifi, on);
                if (radio.Kind() == RadioKind::Bluetooth) bt = std::max(bt, on);
            }
            g_wifi = wifi; g_bluetooth = bt;
            std::wstring ssid;
            HANDLE client = nullptr;
            DWORD version = 0;
            if (wifi == 1 && WlanOpenHandle(2, nullptr, &version, &client) == ERROR_SUCCESS)
            {
                PWLAN_INTERFACE_INFO_LIST list = nullptr;
                if (WlanEnumInterfaces(client, nullptr, &list) == ERROR_SUCCESS)
                {
                    for (DWORD i = 0; i < list->dwNumberOfItems && ssid.empty(); i++)
                    {
                        DWORD size = 0;
                        PWLAN_CONNECTION_ATTRIBUTES c = nullptr;
                        if (list->InterfaceInfo[i].isState == wlan_interface_state_connected
                            && WlanQueryInterface(client, &list->InterfaceInfo[i].InterfaceGuid, wlan_intf_opcode_current_connection, nullptr, &size, reinterpret_cast<void**>(&c), nullptr) == ERROR_SUCCESS)
                        {
                            const auto& n = c->wlanAssociationAttributes.dot11Ssid;
                            ssid.assign(n.ucSSID, n.ucSSID + std::min<ULONG>(n.uSSIDLength, 32));
                            WlanFreeMemory(c);
                        }
                    }
                    WlanFreeMemory(list);
                }
                WlanCloseHandle(client, nullptr);
            }
            std::lock_guard g(g_radioLock);
            g_ssid = ssid;
        }
        catch (...) { g_wifi = -1; g_bluetooth = -1; }
    }

    void ToggleRadioAsync(bool wifi)
    {
        std::thread([wifi]
        {
            try
            {
                winrt::init_apartment(winrt::apartment_type::multi_threaded);
                using namespace winrt::Windows::Devices::Radios;
                if (Radio::RequestAccessAsync().get() != RadioAccessStatus::Allowed) return;
                for (const auto& radio : Radio::GetRadiosAsync().get())
                    if (radio.Kind() == (wifi ? RadioKind::WiFi : RadioKind::Bluetooth))
                        radio.SetStateAsync(radio.State() == RadioState::On ? RadioState::Off : RadioState::On).get();
            }
            catch (...) { Log(L"radio switch failed"); }
            PostMessageW(g_menu, WmShow, 3, 0); // 3: read the states again (not a toggle)
        }).detach();
    }

    bool BluetoothServiceDisabled()
    {
        bool disabled = false;
        if (auto scm = OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT))
        {
            if (auto svc = OpenServiceW(scm, L"bthserv", SERVICE_QUERY_CONFIG))
            {
                BYTE buffer[8192];
                DWORD needed = 0;
                if (QueryServiceConfigW(svc, reinterpret_cast<QUERY_SERVICE_CONFIGW*>(buffer), sizeof buffer, &needed))
                    disabled = reinterpret_cast<QUERY_SERVICE_CONFIGW*>(buffer)->dwStartType == SERVICE_DISABLED;
                CloseServiceHandle(svc);
            }
            CloseServiceHandle(scm);
        }
        return disabled;
    }

    com_ptr<IAudioEndpointVolume> Speakers()
    {
        com_ptr<IMMDeviceEnumerator> devices;
        com_ptr<IMMDevice> device;
        com_ptr<IAudioEndpointVolume> volume;
        if (SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(devices.put())))
            && SUCCEEDED(devices->GetDefaultAudioEndpoint(eRender, eConsole, device.put())))
            device->Activate(__uuidof(IAudioEndpointVolume), CLSCTX_ALL, nullptr, volume.put_void());
        return volume;
    }

    std::wstring WindowsBuild()
    {
        wchar_t build[32]{}; DWORD size = sizeof build;
        RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", L"CurrentBuild", RRF_RT_REG_SZ, nullptr, build, &size);
        return std::wstring(build) + L"." + std::to_wstring(RegDword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", L"UBR", 0));
    }

    /// The last KOS state check, as KOS Toolbox writes it (kos-state.json: the Windows build it ran on and how many settings differed).
    std::wstring KosStateText(bool& warn)
    {
        int changed = 0;
        const auto line = KosStateLine(ReadText(StatePath()), WindowsBuild(), changed);
        warn = line == KosLine::WindowsChanged || line == KosLine::Changed;
        if (line == KosLine::AsSet) return Text::KosAsSet();
        if (line == KosLine::WindowsChanged) return Text::KosWindowsChanged();
        if (line == KosLine::NotChecked) return Text::KosNotChecked();
        wchar_t buffer[96];
        swprintf_s(buffer, Text::KosChangedFormat(), changed);
        return buffer;
    }

    QuickState Quick(const std::wstring& id, bool read = true)
    {
        QuickState q{ id };
        if (id == L"wifi")
        {
            q.Label = Text::Wifi(); q.Glyph = 0xE701;
            if (!read) return q;
            const int w = g_wifi;
            if (w < 0) { q.Available = false; q.Value = Text::NotAvailable(); }
            else { q.On = w == 1; std::lock_guard g(g_radioLock); q.Value = q.On ? (g_ssid.empty() ? Text::On() : g_ssid) : Text::Off(); }
        }
        else if (id == L"bluetooth")
        {
            q.Label = Text::Bluetooth(); q.Glyph = 0xE702;
            if (!read) return q;
            if (BluetoothServiceDisabled()) { q.Locked = true; q.Tip = Text::BluetoothOffInToolbox(); q.Value = Text::Off(); }
            else if (const int b = g_bluetooth; b < 0) { q.Available = false; q.Value = Text::NotAvailable(); }
            else { q.On = b == 1; q.Value = q.On ? Text::On() : Text::Off(); }
        }
        else if (id == L"volume")
        {
            q.Label = Text::Volume(); q.Glyph = 0xE767;
            if (!read) return q;
            float level = 0; BOOL muted = FALSE;
            if (auto v = Speakers(); v && SUCCEEDED(v->GetMasterVolumeLevelScalar(&level)) && SUCCEEDED(v->GetMute(&muted)))
            {
                q.On = !muted;
                q.Value = muted ? Text::Muted() : std::to_wstring(static_cast<int>(level * 100 + 0.5f)) + L"%";
                if (muted) q.Glyph = 0xE74F;
            }
            else { q.Available = false; q.Value = Text::NotAvailable(); }
        }
        else if (id == L"kos")
        {
            bool warn;
            q.Label = Text::KosState(); q.Glyph = 0xE73E;
            if (!read) return q;
            q.Value = KosStateText(warn);
            q.On = !warn;
        }
        else if (id == L"gamemode")
        {
            q.Label = Text::Gamemode(); q.Glyph = 0xE7FC;
            if (!read) return q;
            auto state = OpenEventW(SYNCHRONIZE, FALSE, L"Local\\KosGovernor.GamemodeOn");
            const DWORD error = state ? 0 : GetLastError();
            if (state) CloseHandle(state);
            q.On = state || error == ERROR_ACCESS_DENIED; // the engine creates it only while gamemode is on
            auto toggle = OpenEventW(EVENT_MODIFY_STATE, FALSE, L"Local\\KosGovernor.ToggleGamemode");
            if (toggle) CloseHandle(toggle); else { q.Locked = true; q.Tip = Text::GamemodeNeedsGovernor(); }
            q.Value = q.On ? Text::On() : Text::Off();
        }
        if (q.Tip.empty()) q.Tip = q.Label + L": " + q.Value;
        return q;
    }

    /// Everything that may take a while to read (radios, services, the audio device, the KOS state file), on a worker; the menu shows the
    /// last values at once and is drawn again when these arrive. One worker at a time; a newer request is read after it.
    struct States { std::vector<QuickState> Quick; bool IndexOn = true; std::wstring KosText; bool KosWarn = false; };
    std::mutex g_statesLock;
    std::unique_ptr<States> g_statesSlot; // the newest read, taken by the menu's thread on WmStatesDone
    std::atomic<bool> g_statesBusy, g_statesAgain;
    void ReadStatesAsync(std::vector<std::wstring> ids)
    {
        if (g_statesBusy.exchange(true)) { g_statesAgain = true; return; }
        std::thread([ids]
        {
            try
            {
                winrt::init_apartment(winrt::apartment_type::multi_threaded);
                do
                {
                    g_statesAgain = false;
                    auto st = std::make_unique<States>();
                    ReadRadios();
                    for (auto& id : ids) st->Quick.push_back(Quick(id));
                    st->IndexOn = IndexingOn();
                    st->KosText = KosStateText(st->KosWarn);
                    { std::lock_guard g(g_statesLock); g_statesSlot = std::move(st); }
                    PostMessageW(g_menu, WmStatesDone, 0, 0);
                } while (g_statesAgain);
                winrt::uninit_apartment();
            }
            catch (...) { Log(L"reading the quick buttons' states failed"); }
            g_statesBusy = false;
        }).detach();
    }

    void QuickClick(const std::wstring& id)
    {
        if (id == L"wifi" && g_wifi >= 0) ToggleRadioAsync(true);
        else if (id == L"bluetooth")
        {
            if (BluetoothServiceDisabled()) OpenToolbox(L"--item bluetooth");
            else if (g_bluetooth >= 0) ToggleRadioAsync(false);
        }
        else if (id == L"volume") { if (auto v = Speakers()) { BOOL m = FALSE; v->GetMute(&m); v->SetMute(!m, nullptr); } }
        else if (id == L"kos") OpenToolbox(L"--page kos-state");
        else if (id == L"gamemode")
        {
            if (auto toggle = OpenEventW(EVENT_MODIFY_STATE, FALSE, L"Local\\KosGovernor.ToggleGamemode")) { SetEvent(toggle); CloseHandle(toggle); }
        }
    }

    // ---------- power ----------
    /// 0 lock, 1 sign out, 2 sleep, 3 restart, 4 shut down.
    void Power(int what)
    {
        if (what == 0) { LockWorkStation(); return; }
        HANDLE token;
        if (OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token))
        {
            TOKEN_PRIVILEGES p{ 1 };
            LookupPrivilegeValueW(nullptr, SE_SHUTDOWN_NAME, &p.Privileges[0].Luid);
            p.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
            AdjustTokenPrivileges(token, FALSE, &p, 0, nullptr, nullptr);
            CloseHandle(token);
        }
        bool ok;
        if (what == 2) ok = SetSuspendState(FALSE, FALSE, FALSE);
        else ok = ExitWindowsEx(what == 1 ? EWX_LOGOFF : what == 3 ? EWX_REBOOT : EWX_SHUTDOWN | EWX_POWEROFF, SHTDN_REASON_MAJOR_OTHER | SHTDN_REASON_FLAG_PLANNED);
        if (!ok) Log(L"power action " + std::to_wstring(what) + L" failed: " + std::to_wstring(GetLastError()));
    }

    // ---------- drawing ----------
    // The design: two colors (dark, light) and three shades; Segoe UI Variable at 12, 14 and 18, Regular and Bold; no borders, dividers or animation.
    const UINT32 Dark = 0x0A0A0B, Light = 0xF2F2F2, S1 = 0x151517, S2 = 0x222226, S3 = 0x8C8C93;
    com_ptr<ID2D1Factory> g_d2d;
    com_ptr<IDWriteFactory> g_dw;
    com_ptr<IWICImagingFactory> g_wic;
    // The menu is a layered window with per-pixel alpha: drawn into a 32-bit DIB through a DC render target and shown with
    // UpdateLayeredWindow, so its rounded corners and shadow are real (no rectangle behind them, with or without DWM's own rounding).
    com_ptr<ID2D1DCRenderTarget> g_rt;
    com_ptr<ID2D1Layer> g_clip;
    HDC g_memDc;
    HBITMAP g_dib;
    SIZE g_dibSize{};
    POINT g_winPos{}; // the window, shadow margin included (pixels)
    SIZE g_winSize{};
    float g_menuHeight = 400;
    const float Margin = 16, Radius = 12; // the shadow around the menu, the menu's corners (DIPs)
    com_ptr<ID2D1SolidColorBrush> g_brush;
    com_ptr<IDWriteTextFormat> g_text[3][2], g_glyph16, g_glyph20;
    const wchar_t* g_iconFont = L"Segoe Fluent Icons";
    com_ptr<ID2D1Bitmap> g_avatar;
    bool g_avatarTried;

    enum class Size { Small, Normal, Big }; // 12, 14, 18

    com_ptr<IDWriteTextFormat> Format(const wchar_t* family, float size, DWRITE_FONT_WEIGHT weight)
    {
        com_ptr<IDWriteTextFormat> f;
        g_dw->CreateTextFormat(family, nullptr, weight, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"en-us", f.put());
        if (f)
        {
            f->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
            f->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            DWRITE_TRIMMING trim{ DWRITE_TRIMMING_GRANULARITY_CHARACTER };
            com_ptr<IDWriteInlineObject> ellipsis;
            g_dw->CreateEllipsisTrimmingSign(f.get(), ellipsis.put());
            f->SetTrimming(&trim, ellipsis.get());
        }
        return f;
    }

    void CreateFactories()
    {
        D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, g_d2d.put());
        DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(g_dw.put()));
        CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(g_wic.put()));
        const float sizes[] = { 12, 14, 18 };
        for (int s = 0; s < 3; s++)
            for (int b = 0; b < 2; b++) g_text[s][b] = Format(L"Segoe UI Variable Text", sizes[s], b ? DWRITE_FONT_WEIGHT_BOLD : DWRITE_FONT_WEIGHT_REGULAR);
        com_ptr<IDWriteFontCollection> fonts;
        UINT32 index; BOOL fluent = FALSE;
        if (SUCCEEDED(g_dw->GetSystemFontCollection(fonts.put()))) fonts->FindFamilyName(L"Segoe Fluent Icons", &index, &fluent);
        if (!fluent) g_iconFont = L"Segoe MDL2 Assets";
        g_glyph16 = Format(g_iconFont, 16, DWRITE_FONT_WEIGHT_REGULAR);
        g_glyph20 = Format(g_iconFont, 20, DWRITE_FONT_WEIGHT_REGULAR);
        for (auto f : { g_glyph16, g_glyph20 }) if (f) f->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
    }

    D2D1_COLOR_F Color(UINT32 rgb) { return D2D1::ColorF(rgb); }
    bool g_dry; // laying out only (the height before the window is sized): nothing is drawn or loaded
    void Fill(const D2D1_RECT_F& r, UINT32 color, float radius, float opacity = 1)
    {
        if (g_dry) return;
        g_brush->SetColor(Color(color));
        g_brush->SetOpacity(opacity);
        if (radius > 0) g_rt->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), g_brush.get());
        else g_rt->FillRectangle(r, g_brush.get());
        g_brush->SetOpacity(1);
    }
    float g_hoverT = 1; // how far the hover background has faded in (1: there; animated by MenuFrame)
    /// The hover (or keyboard focus) background: it fades in over what is drawn under it.
    void HoverFill(const D2D1_RECT_F& r, float radius, UINT32 color = 0x222226) { Fill(r, color, radius, g_hoverT); }
    void Write(const std::wstring& text, const D2D1_RECT_F& r, Size size, bool bold, UINT32 color, DWRITE_TEXT_ALIGNMENT align = DWRITE_TEXT_ALIGNMENT_LEADING)
    {
        auto& f = g_text[static_cast<int>(size)][bold ? 1 : 0];
        if (g_dry || !f || r.right <= r.left) return;
        f->SetTextAlignment(align);
        g_brush->SetColor(Color(color));
        g_rt->DrawText(text.c_str(), static_cast<UINT32>(text.size()), f.get(), r, g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP);
    }
    float Width(const std::wstring& text, Size size, bool bold)
    {
        com_ptr<IDWriteTextLayout> layout;
        DWRITE_TEXT_METRICS m{};
        if (SUCCEEDED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), g_text[static_cast<int>(size)][bold ? 1 : 0].get(), 2000, 50, layout.put()))) layout->GetMetrics(&m);
        return m.widthIncludingTrailingWhitespace;
    }
    void Glyph(wchar_t g, const D2D1_RECT_F& r, UINT32 color, bool big = false)
    {
        if (g_dry) return;
        g_brush->SetColor(Color(color));
        const wchar_t s[2] = { g, 0 };
        g_rt->DrawText(s, 1, (big ? g_glyph20 : g_glyph16).get(), r, g_brush.get());
    }

    com_ptr<ID2D1Bitmap> FromHbitmap(HBITMAP hbm)
    {
        com_ptr<IWICBitmap> wic;
        com_ptr<ID2D1Bitmap> bitmap;
        DIBSECTION dib{};
        const bool straight = GetObjectW(hbm, sizeof dib, &dib) == sizeof dib && dib.dsBm.bmBitsPixel == 32 && dib.dsBm.bmBits
            && StraightAlpha(static_cast<const unsigned char*>(dib.dsBm.bmBits), static_cast<size_t>(dib.dsBm.bmWidth) * std::abs(dib.dsBm.bmHeight));
        if (g_wic && SUCCEEDED(g_wic->CreateBitmapFromHBITMAP(hbm, nullptr, straight ? WICBitmapUseAlpha : WICBitmapUsePremultipliedAlpha, wic.put())))
        {
            com_ptr<IWICFormatConverter> converter;
            if (SUCCEEDED(g_wic->CreateFormatConverter(converter.put()))
                && SUCCEEDED(converter->Initialize(wic.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)))
                g_rt->CreateBitmapFromWicBitmap(converter.get(), nullptr, bitmap.put());
        }
        return bitmap;
    }

    /// The app's icon from the shell, made once per app (on this thread, when it is first drawn).
    ID2D1Bitmap* Icon(const std::wstring& id, int px)
    {
        const auto key = id + L"|" + std::to_wstring(px);
        if (auto it = g_icons.find(key); it != g_icons.end()) return it->second.get();
        com_ptr<IShellItemImageFactory> factory;
        const auto name = id.size() > 1 && id[1] == L':' ? id : L"shell:AppsFolder\\" + id;
        com_ptr<ID2D1Bitmap> bitmap;
        HBITMAP hbm = nullptr;
        if (SUCCEEDED(SHCreateItemFromParsingName(name.c_str(), nullptr, IID_PPV_ARGS(factory.put()))) && SUCCEEDED(factory->GetImage({ px, px }, SIIGBF_ICONONLY | SIIGBF_BIGGERSIZEOK, &hbm)))
        {
            bitmap = FromHbitmap(hbm);
            DeleteObject(hbm);
        }
        return (g_icons[key] = bitmap).get();
    }

    /// A game's cover, its middle square scaled to px (covers are portrait or wide; the icon slot is square).
    com_ptr<ID2D1Bitmap> CoverBitmap(const std::wstring& path, int px)
    {
        com_ptr<IWICBitmapDecoder> decoder;
        com_ptr<IWICBitmapFrameDecode> frame;
        com_ptr<IWICBitmapClipper> clipper;
        com_ptr<IWICBitmapScaler> scaler;
        com_ptr<IWICFormatConverter> converter;
        com_ptr<ID2D1Bitmap> bitmap;
        UINT w = 0, h = 0;
        if (!g_wic || px <= 0 || FAILED(g_wic->CreateDecoderFromFilename(path.c_str(), nullptr, GENERIC_READ, WICDecodeMetadataCacheOnDemand, decoder.put()))
            || FAILED(decoder->GetFrame(0, frame.put())) || FAILED(frame->GetSize(&w, &h)) || !w || !h || w > 8192 || h > 8192) return bitmap;
        const UINT side = (std::min)(w, h);
        const WICRect square{ static_cast<INT>((w - side) / 2), static_cast<INT>((h - side) / 2), static_cast<INT>(side), static_cast<INT>(side) };
        if (SUCCEEDED(g_wic->CreateBitmapClipper(clipper.put())) && SUCCEEDED(clipper->Initialize(frame.get(), &square))
            && SUCCEEDED(g_wic->CreateBitmapScaler(scaler.put())) && SUCCEEDED(scaler->Initialize(clipper.get(), px, px, WICBitmapInterpolationModeFant))
            && SUCCEEDED(g_wic->CreateFormatConverter(converter.put()))
            && SUCCEEDED(converter->Initialize(scaler.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)))
            g_rt->CreateBitmapFromWicBitmap(converter.get(), nullptr, bitmap.put());
        return bitmap;
    }

    /// A game's picture, made once: its cover, else its program's icon, else the launcher's .ico; only local files (no network) and a
    /// cover under the engine's 4 MB cap.
    ID2D1Bitmap* GameIcon(const std::wstring& pin, int px)
    {
        const auto key = pin + L"|" + std::to_wstring(px);
        if (auto it = g_icons.find(key); it != g_icons.end()) return it->second.get();
        com_ptr<ID2D1Bitmap> bitmap;
        if (const auto g = FindGame(pin))
        {
            if (LocalFile(g->Cover, { L".jpg", L".jpeg", L".png" }, 4 << 20)) bitmap = CoverBitmap(g->Cover, px);
            if (!bitmap && LocalFile(g->Exe, { L".exe" })) bitmap.copy_from(Icon(g->Exe, px));
            if (!bitmap && LocalFile(g->Icon, { L".ico" })) bitmap.copy_from(Icon(g->Icon, px));
        }
        return (g_icons[key] = bitmap).get();
    }

    void DrawIcon(const std::wstring& id, const D2D1_RECT_F& r, float scale)
    {
        if (g_dry) return;
        const int px = static_cast<int>((r.right - r.left) * scale + 0.5f);
        if (auto b = IsGamePin(id) ? GameIcon(id, px) : Icon(id, px)) g_rt->DrawBitmap(b, r);
        else Glyph(0xE71D, r, S3);
    }

    std::wstring UserName()
    {
        static std::wstring cached;
        if (!cached.empty()) return cached;
        wchar_t name[256]; ULONG size = 256;
        if (GetUserNameExW(NameDisplay, name, &size) && size > 1) return cached = name;
        DWORD n = 256;
        return cached = GetUserNameW(name, &n) ? name : L"";
    }
    std::wstring UserNameUncached()
    {
        wchar_t name[256]; ULONG size = 256;
        if (GetUserNameExW(NameDisplay, name, &size) && size > 1) return name;
        DWORD n = 256;
        return GetUserNameW(name, &n) ? name : L"";
    }

    /// The account picture Windows keeps for this user (its registry path), or nothing (the initial is drawn instead).
    ID2D1Bitmap* Avatar()
    {
        if (g_avatarTried) return g_avatar.get();
        g_avatarTried = true;
        HANDLE token; BYTE buffer[256]; DWORD size = 0;
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return nullptr;
        const bool ok = GetTokenInformation(token, TokenUser, buffer, sizeof buffer, &size);
        CloseHandle(token);
        wchar_t* sid = nullptr;
        if (!ok || !ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(buffer)->User.Sid, &sid)) return nullptr;
        const auto key = std::wstring(L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\AccountPicture\\Users\\") + sid;
        LocalFree(sid);
        wchar_t path[MAX_PATH]{}; DWORD bytes = sizeof path;
        if (RegGetValueW(HKEY_LOCAL_MACHINE, key.c_str(), L"Image64", RRF_RT_REG_SZ, nullptr, path, &bytes) != ERROR_SUCCESS) return nullptr;
        com_ptr<IWICBitmapDecoder> decoder;
        com_ptr<IWICBitmapFrameDecode> frame;
        com_ptr<IWICFormatConverter> converter;
        if (SUCCEEDED(g_wic->CreateDecoderFromFilename(path, nullptr, GENERIC_READ, WICDecodeMetadataCacheOnDemand, decoder.put())) && SUCCEEDED(decoder->GetFrame(0, frame.put()))
            && SUCCEEDED(g_wic->CreateFormatConverter(converter.put()))
            && SUCCEEDED(converter->Initialize(frame.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)))
            g_rt->CreateBitmapFromWicBitmap(converter.get(), nullptr, g_avatar.put());
        return g_avatar.get();
    }

    // ---------- the menu's state ----------
    enum class Act { None, Pin, Result, Folder, Recent, Quick, PowerMenu, PowerDo, AllApps, Back, AllApp, KosState, RecentOn, IndexOn, Clear, PopRow, Search, AddFolder };
    struct Hit { D2D1_RECT_F R; Act What; int Arg; std::wstring Tip; };
    struct Result { std::wstring Name, Detail, Target; Kind What; bool Best = false; std::wstring Arguments; };

    std::vector<Hit> g_hits;
    int g_hover = -1, g_selected = 0;
    /// A clickable part by what it is (kept across layouts, which rebuild g_hits while they draw): the one under the mouse and the one
    /// the arrow keys chose. Both get the same hover fill.
    struct Target { Act What = Act::None; int Arg = -1; bool operator==(const Target&) const = default; };
    Target g_hoverAt, g_focusAt;
    std::wstring g_query;
    bool g_queryAll; // the whole query selected (Ctrl+A)
    bool g_powerOpen, g_allApps;
    float g_scroll;
    std::vector<App> g_pins;
    std::vector<QuickState> g_quick;
    std::vector<Place> g_folders, g_recent;
    std::vector<std::wstring> g_foldersFor; // the config's list g_folders was resolved from
    bool g_recentOff, g_recentPolicy, g_indexOn = true, g_warm;
    std::wstring g_kosText;
    bool g_kosWarn;
    std::vector<Result> g_results;
    unsigned g_filesFor;
    std::vector<Place> g_files;
    std::atomic<ULONGLONG> g_hiddenAt; // also read by the hook thread
    HWND g_tip;

    void Refresh();
    void Rebuild();
    void Tip(int index);
    bool PopupOpen();
    void Invalidate();
    void RedrawNow();

    void AddHit(const D2D1_RECT_F& r, Act what, int arg = 0, const std::wstring& tip = L"") { g_hits.push_back({ r, what, arg, tip }); }
    bool Hovered(Act what, int arg) { const Target t{ what, arg }; return t == g_hoverAt || t == g_focusAt; }

    /// The search results for g_query: apps, settings and folders at once (in memory), the files when the index answers.
    void Rebuild()
    {
        g_results.clear();
        if (g_query.empty()) return;
        const auto apps = Apps();
        std::vector<Item> items;
        std::vector<Result> all;
        for (auto& a : *apps) { items.push_back({ a.Name, L"", Kind::App }); all.push_back({ a.Name, L"", a.Id, Kind::App }); }
        for (auto& g : g_games) { items.push_back({ g.Name, L"", Kind::Game }); all.push_back({ g.Name, Text::GameDetail() + g.Launcher, GamePrefix + g.Id, Kind::Game }); }
        for (auto& s : Text::SettingsPages) // found by either language's name and keywords, whatever the language shown
        {
            items.push_back({ s.Name(), std::wstring(s.Name.En) + L' ' + s.Name.Pt + L' ' + s.Keys.En + L' ' + s.Keys.Pt, Kind::Setting });
            all.push_back({ s.Name(), Text::Settings(), s.Uri, Kind::Setting });
        }
        for (auto& f : g_folders) if (!f.Path.empty()) { items.push_back({ f.Name, L"", Kind::Folder }); all.push_back({ f.Name, f.Path, f.Path, Kind::Folder }); }
        if (g_filesFor == g_searchAsked)
            for (auto& f : g_files) { items.push_back({ f.Name, L"", Kind::File }); all.push_back({ f.Name, f.Path, f.Path, Kind::File }); }
        // A command typed as in the Run box (cmd, regedit, services.msc): the Windows tool it resolves to, first.
        if (Command command; ParseCommand(g_query, command))
            if (const auto path = ResolveCommand(command.Name); !path.empty())
            {
                const auto file = path.substr(path.find_last_of(L'\\') + 1);
                items.push_back({ file, L"", Kind::Command });
                all.push_back({ file, path, path, Kind::Command, false, command.Arguments });
            }
        // A game whose Play can't be built from its id and data isn't offered (its files are checked only when it is played).
        GameStart start;
        for (int i : Rank(g_query, items, static_cast<int>(items.size())))
            if (g_results.size() < 8 && (all[i].What != Kind::Game || GameLaunch(*FindGame(all[i].Target), start, [](const std::wstring&) { return true; })))
                g_results.push_back(all[i]);
        if (!g_results.empty()) g_results[0].Best = true;
        g_selected = std::min(g_selected, std::max(0, static_cast<int>(g_results.size()) - 1));
    }

    const wchar_t* KindName(Kind kind)
    {
        return kind == Kind::App ? Text::Apps() : kind == Kind::Game ? Text::Games() : kind == Kind::Setting ? Text::Settings() : kind == Kind::Folder ? Text::FoldersGroup() : kind == Kind::Command ? Text::Commands() : Text::Files();
    }

    void AskFiles()
    {
        {
            std::lock_guard g(g_searchLock);
            g_searchQuery = g_indexOn ? g_query : L"";
            g_searchAsked++;
        }
        g_searchWake.notify_one();
    }

    // ---------- layout and paint ----------
    // Each paint lays the menu out from scratch (it's small) and records where each clickable part is.
    float g_scale = 1;
    const float Pad = 16;

    bool g_caretOn = true; // the blink's phase (a timer while the menu is shown; Windows' own blink time)
    const UINT_PTR CaretTimer = 1;
    void CaretRestart();

    // The power options: they come out of the power button sideways, along its own row, and the button turns into the arrow that takes
    // them back (120 ms; there at once with animations off). They take clicks from the first frame, where they will be.
    double Now() { LARGE_INTEGER t; QueryPerformanceCounter(&t); return t.QuadPart * 1000.0 / g_freq.QuadPart; }
    Glide g_powerGlide; // 0 closed, 1 open
    /// How much is left of what gives its place to the options: gone by the time they are half way, so the two never show together.
    float PowerLeaves() { return std::clamp(1 - 2 * GlideAt(g_powerGlide, Now()), 0.0f, 1.0f); }
    UINT32 MixColor(UINT32 a, UINT32 b, float t)
    {
        const auto part = [&](int shift) { const float from = static_cast<float>(a >> shift & 255), to = static_cast<float>(b >> shift & 255); return static_cast<UINT32>(std::lround(from + (to - from) * t)) << shift; };
        return part(16) | part(8) | part(0);
    }
    void GlyphTurned(wchar_t g, const D2D1_RECT_F& r, UINT32 color, float opacity, float degrees = 0)
    {
        if (g_dry || opacity <= 0.01f) return;
        D2D1_MATRIX_3X2_F was;
        g_rt->GetTransform(&was);
        g_rt->SetTransform(D2D1::Matrix3x2F::Rotation(degrees, { (r.left + r.right) / 2, (r.top + r.bottom) / 2 }) * *D2D1::Matrix3x2F::ReinterpretBaseType(&was));
        g_brush->SetOpacity(opacity);
        Glyph(g, r, color);
        g_brush->SetOpacity(1);
        g_rt->SetTransform(was);
    }
    /// toggle: the power button; the options stand to its left, first from the nearest one and step from one to the next.
    void DrawPower(const D2D1_RECT_F& toggle, float first, float step)
    {
        const float out = GlideAt(g_powerGlide, Now());
        const wchar_t glyphs[] = { 0xE72E, 0xF3B1, 0xE708, 0xE777, 0xE7E8 };
        const wchar_t* tips[] = { Text::Lock(), Text::SignOut(), Text::Sleep(), Text::Restart(), Text::ShutDown() };
        const auto left = [&](float by) { return D2D1_RECT_F{ toggle.left - by, toggle.top, toggle.right - by, toggle.bottom }; };
        for (int k = 0; k < 5; k++)
        {
            const float by = first + (4 - k) * step;
            if (g_powerOpen && Hovered(Act::PowerDo, k)) HoverFill(left(by * out), 8);
            GlyphTurned(glyphs[k], left(by * out), S3, std::clamp(2 * out - 1, 0.0f, 1.0f));
            if (g_powerOpen) AddHit(left(by), Act::PowerDo, k, tips[k]);
        }
        if (Hovered(Act::PowerMenu, 0)) HoverFill(toggle, 8);
        GlyphTurned(0xE7E8, toggle, S3, 1 - out, 90 * out);
        GlyphTurned(0xE76C, toggle, Light, out, -90 * (1 - out)); // the way they go back
        AddHit(toggle, Act::PowerMenu, 0, g_powerOpen ? Text::Back() : Text::Power());
    }

    /// The search box has the keyboard unless the arrows moved the focus to another part or the right-click menu is open (typing goes
    /// back to it): then its icon is Light and its caret blinks.
    float DrawSearch(float x, float y, float w, bool shortPlaceholder, bool quickInside)
    {
        const D2D1_RECT_F box{ x, y, x + w, y + 44 };
        const bool focused = !PopupOpen() && (g_focusAt.What == Act::None || g_focusAt.What == Act::Search);
        Fill(box, S1, 10);
        Glyph(0xE721, { x + 12, y, x + 32, y + 44 }, focused ? Light : S3);
        float right = box.right - 4;
        if (quickInside)
        {
            right -= 36;
            const D2D1_RECT_F p{ right, y + 4, right + 36, y + 40 };
            DrawPower(p, 36, 36);
            const float quick = PowerLeaves(), room = right - 5 * 36; // the quick buttons give their place to the options
            if (g_query.empty() && quick > 0)
                for (int i = static_cast<int>(g_quick.size()) - 1; i >= 0; i--)
                {
                    const auto& q = g_quick[i];
                    right -= 36;
                    const D2D1_RECT_F r{ right, y + 4, right + 36, y + 40 };
                    if (!g_powerOpen && Hovered(Act::Quick, i)) HoverFill(r, 8);
                    GlyphTurned(q.Locked ? 0xE72E : q.Glyph, r, q.On && !q.Locked ? Light : S3, quick);
                    if (!g_powerOpen) AddHit(r, Act::Quick, i, q.Tip);
                }
            if (g_powerOpen) right = room;
        }
        else if (!g_query.empty())
        {
            right -= 36;
            const D2D1_RECT_F c{ right, y + 4, right + 36, y + 40 };
            if (Hovered(Act::Clear, 0)) HoverFill(c, 8);
            Glyph(0xE711, c, S3);
            AddHit(c, Act::Clear);
        }
        const D2D1_RECT_F t{ x + 40, y, right - 4, y + 44 };
        AddHit(t, Act::Search); // first, so the buttons inside it win
        std::rotate(g_hits.begin(), g_hits.end() - 1, g_hits.end());
        const bool all = g_queryAll && !g_query.empty(); // Ctrl+A: drawn as Windows does, inverted
        if (g_query.empty()) Write(shortPlaceholder ? Text::SearchShort() : Text::SearchLong(), { t.left + 4, t.top, t.right, t.bottom }, Size::Normal, false, S3);
        else
        {
            if (all) Fill({ t.left - 2, y + 11, std::min(t.left + Width(g_query, Size::Normal, false) + 2, t.right), y + 33 }, Light, 4);
            Write(g_query, t, Size::Normal, false, all ? Dark : Light);
        }
        if (focused && g_caretOn && !all)
        {
            const float caret = std::min(t.left + (g_query.empty() ? 0 : Width(g_query, Size::Normal, false) + 1), t.right);
            Fill({ caret, y + 13, caret + 1.5f, y + 31 }, Light, 0);
        }
        return y + 44;
    }

    float DrawResults(float x, float y, float w)
    {
        if (g_results.empty())
        {
            Write(Text::NoResults(), { x + 10, y, x + w, y + 40 }, Size::Normal, false, S3);
            y += 40;
        }
        Kind last = Kind::App;
        for (int i = 0; i < static_cast<int>(g_results.size()); i++)
        {
            const auto& r = g_results[i];
            if (i > 0 && (i == 1 || r.What != last))
            {
                const wchar_t* group = KindName(r.What);
                Write(group, { x + 10, y + 6, x + w, y + 30 }, Size::Small, true, S3);
                y += 30;
            }
            last = r.What;
            const float h = r.Best ? 56.0f : 40.0f;
            const D2D1_RECT_F row{ x, y, x + w, y + h };
            if (i == g_selected) Fill(row, S2, 8); // the mouse moves the selection too: one highlight
            const float icon = r.Best ? 32.0f : 24.0f;
            const D2D1_RECT_F ir{ x + 10, y + (h - icon) / 2, x + 10 + icon, y + (h + icon) / 2 };
            if (r.What == Kind::App || r.What == Kind::Command || r.What == Kind::Game) DrawIcon(r.Target, ir, g_scale);
            else Glyph(r.What == Kind::Setting ? 0xE713 : r.What == Kind::Folder ? 0xE8B7 : 0xE8A5, ir, S3);
            const float nameW = std::min(Width(r.Name, Size::Normal, r.Best) + 4, w * 0.6f);
            Write(r.Name, { ir.right + 12, y, ir.right + 12 + nameW, y + h }, Size::Normal, r.Best, Light);
            const std::wstring detail = r.Best && r.What != Kind::Game ? KindName(r.What) : r.Detail; // a game always says its launcher
            Write(detail, { ir.right + 24 + nameW, y, row.right - 10, y + h }, Size::Small, false, S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
            AddHit(row, Act::Result, i);
            y += h;
        }
        if (!g_indexOn)
        {
            y += 6;
            Write(Text::FilesOff(), { x + 10, y, x + w - 10, y + 32 }, Size::Small, false, S3);
            y += 32;
            const float bw = Width(Text::FilesTurnOn(), Size::Small, true) + 28;
            const D2D1_RECT_F b{ x + 10, y, x + 10 + bw, y + 32 };
            Fill(b, S1, 8);
            if (Hovered(Act::IndexOn, 0)) HoverFill(b, 8);
            Write(Text::FilesTurnOn(), b, Size::Small, true, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
            AddHit(b, Act::IndexOn);
            y += 40;
        }
        return y;
    }

    float DrawPins(float x, float y, float w, int cols, bool labels, size_t max)
    {
        const size_t count = std::min(g_pins.size(), max);
        const float cw = w / cols, ch = labels ? 76.0f : 52.0f, icon = labels ? 32.0f : 28.0f;
        for (size_t i = 0; i < count; i++)
        {
            const float cx = x + (i % cols) * cw, cy = y + (i / cols) * ch;
            const D2D1_RECT_F cell{ cx + 1, cy, cx + cw - 1, cy + ch };
            if (Hovered(Act::Pin, static_cast<int>(i))) HoverFill(cell, 10);
            const D2D1_RECT_F ir{ cx + (cw - icon) / 2, cy + (labels ? 12 : (ch - icon) / 2), cx + (cw + icon) / 2, cy + (labels ? 12 : (ch - icon) / 2) + icon };
            DrawIcon(g_pins[i].Id, ir, g_scale);
            if (labels) Write(g_pins[i].Name, { cx + 4, cy + 50, cx + cw - 4, cy + 70 }, Size::Small, false, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
            AddHit(cell, Act::Pin, static_cast<int>(i), g_pins[i].Name);
        }
        return y + ((count + cols - 1) / cols) * ch;
    }

    float Header(const wchar_t* text, float x, float y, float w, const wchar_t* link = nullptr, Act linkAct = Act::None)
    {
        y += 20;
        Write(text, { x + 4, y, x + w, y + 20 }, Size::Small, true, S3);
        if (link)
        {
            const float lw = Width(link, Size::Small, false) + 8;
            const D2D1_RECT_F l{ x + w - lw - 4, y, x + w - 4, y + 20 };
            if (Hovered(linkAct, 0)) HoverFill({ l.left - 4, l.top - 4, l.right + 4, l.bottom + 4 }, 8);
            Write(link, l, Size::Small, false, Hovered(linkAct, 0) ? Light : S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
            AddHit(l, linkAct);
        }
        return y + 28;
    }

    float DrawQuickBlocks(float x, float y, float w)
    {
        const float cw = (w - 8) / 2;
        for (size_t i = 0; i < g_quick.size(); i++)
        {
            const auto& q = g_quick[i];
            const float cx = x + (i % 2) * (cw + 8), cy = y + (i / 2) * 56;
            const D2D1_RECT_F b{ cx, cy, cx + cw, cy + 48 };
            const bool on = q.On && !q.Locked && q.Available;
            const bool hovered = Hovered(Act::Quick, static_cast<int>(i));
            Fill(b, q.Locked ? Dark : on ? Light : S1, 10);
            if (hovered) HoverFill(b, 10, on ? S3 : S2);
            const UINT32 fg = q.Locked ? S3 : on ? Dark : Light;
            Glyph(q.Glyph, { cx + 10, cy, cx + 34, cy + 48 }, fg);
            Write(q.Label, { cx + 42, cy, cx + cw * 0.55f, cy + 48 }, Size::Normal, true, fg);
            if (q.Locked) Glyph(0xE72E, { cx + cw - 34, cy, cx + cw - 10, cy + 48 }, S3);
            else Write(q.Value, { cx + cw * 0.55f, cy, cx + cw - 12, cy + 48 }, Size::Small, false, on ? S2 : S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
            AddHit(b, Act::Quick, static_cast<int>(i), q.Tip);
        }
        return y + ((g_quick.size() + 1) / 2) * 56 - (g_quick.empty() ? 0 : 8);
    }

    float DrawQuickRound(float x, float y, float w)
    {
        if (g_quick.empty()) return y;
        const float step = std::min(76.0f, w / g_quick.size());
        float cx = x + (w - step * g_quick.size()) / 2;
        for (size_t i = 0; i < g_quick.size(); i++, cx += step)
        {
            const auto& q = g_quick[i];
            const bool on = q.On && !q.Locked && q.Available;
            const D2D1_RECT_F c{ cx + (step - 44) / 2, y, cx + (step + 44) / 2, y + 44 };
            const bool hovered = Hovered(Act::Quick, static_cast<int>(i));
            if (!g_dry) g_brush->SetColor(Color(q.Locked ? Dark : on ? Light : S1));
            if (!g_dry) g_rt->FillEllipse(D2D1::Ellipse({ (c.left + c.right) / 2, y + 22 }, 22, 22), g_brush.get());
            if (!g_dry && hovered)
            {
                g_brush->SetColor(Color(on ? S3 : S2)); g_brush->SetOpacity(g_hoverT);
                g_rt->FillEllipse(D2D1::Ellipse({ (c.left + c.right) / 2, y + 22 }, 22, 22), g_brush.get());
                g_brush->SetOpacity(1);
            }
            Glyph(q.Locked ? 0xE72E : q.Glyph, c, q.Locked ? S3 : on ? Dark : Light);
            Write(q.Label, { cx, y + 48, cx + step, y + 68 }, Size::Small, false, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
            AddHit({ cx, y, cx + step, y + 68 }, Act::Quick, static_cast<int>(i), q.Tip);
        }
        return y + 68;
    }

    float DrawFoot(float y, float w)
    {
        const D2D1_RECT_F foot{ 0, y, w, y + 56 };
        Fill(foot, S1, 0);
        const D2D1_RECT_F av{ Pad, y + 12, Pad + 32, y + 44 };
        if (g_dry) {}
        else if (auto a = Avatar())
        {
            com_ptr<ID2D1EllipseGeometry> circle;
            com_ptr<ID2D1Layer> layer;
            g_d2d->CreateEllipseGeometry(D2D1::Ellipse({ av.left + 16, av.top + 16 }, 16, 16), circle.put());
            g_rt->CreateLayer(nullptr, layer.put());
            g_rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), circle.get()), layer.get());
            g_rt->DrawBitmap(a, av);
            g_rt->PopLayer();
        }
        else
        {
            g_brush->SetColor(Color(S2));
            g_rt->FillEllipse(D2D1::Ellipse({ av.left + 16, av.top + 16 }, 16, 16), g_brush.get());
            const auto name = UserName();
            Write(name.empty() ? L"" : name.substr(0, 1), av, Size::Normal, true, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
        }
        Write(UserName(), { av.right + 12, y, av.right + 170, y + 56 }, Size::Normal, false, Light);
        float right = w - Pad + 4;
        const D2D1_RECT_F p{ right - 36, y + 10, right, y + 46 };
        DrawPower(p, 44, 40);
        right -= 44;
        const float state = PowerLeaves(); // the KOS state's line gives its place to the options
        if (state > 0.01f)
        {
            const bool hovered = !g_powerOpen && Hovered(Act::KosState, 0);
            const float kw = std::min(Width(g_kosText, Size::Normal, g_kosWarn) + 8, right - av.right - 180);
            const D2D1_RECT_F k{ right - kw, y, right, y + 56 };
            if (hovered) HoverFill({ k.left - 4, y + 10, k.right + 4, y + 46 }, 8);
            Write(g_kosText, k, Size::Normal, g_kosWarn, MixColor(S1, hovered || g_kosWarn ? Light : S3, state), DWRITE_TEXT_ALIGNMENT_TRAILING);
            if (!g_powerOpen) AddHit(k, Act::KosState);
        }
        return y + 56;
    }

    float DrawAllApps(float x, float y, float w, float height)
    {
        const auto apps = Apps();
        const float rowH = 40;
        const float total = apps->size() * rowH;
        g_scroll = std::clamp(g_scroll, 0.0f, std::max(0.0f, total - height));
        if (!g_dry) g_rt->PushAxisAlignedClip({ x, y, x + w, y + height }, D2D1_ANTIALIAS_MODE_ALIASED);
        for (size_t i = static_cast<size_t>(g_scroll / rowH); i < apps->size(); i++)
        {
            const float ry = y + i * rowH - g_scroll;
            if (ry > y + height) break;
            const D2D1_RECT_F row{ x, ry, x + w, ry + rowH };
            if (Hovered(Act::AllApp, static_cast<int>(i))) HoverFill(row, 8);
            DrawIcon((*apps)[i].Id, { x + 10, ry + 8, x + 34, ry + 32 }, g_scale);
            Write((*apps)[i].Name, { x + 46, ry, x + w - 10, ry + rowH }, Size::Normal, false, Light);
            AddHit({ x, std::max(ry, y), x + w, std::min(ry + rowH, y + height) }, Act::AllApp, static_cast<int>(i));
        }
        if (!g_dry) g_rt->PopAxisAlignedClip();
        return y + height;
    }

    /// Lays out and draws the chosen layout; returns its height. With draw false only the height counts (hits are kept anyway).
    float Layout(float w)
    {
        g_hits.clear();
        float y = 0;
        const bool searching = !g_query.empty();
        switch (g_config.Layout)
        {
        case LayoutKind::B5c:
        {
            y = 10;
            const float x = 10, iw = w - 20;
            if (searching) y = DrawResults(x, y, iw) + 8;
            else if (g_allApps) y = DrawAllApps(x, y, iw, 360) + 8;
            else y = DrawPins(x, y, iw, 8, false, 8) + 6;
            y = DrawSearch(x, y, iw, true, true) + 10;
            break;
        }
        case LayoutKind::B1:
        case LayoutKind::B3:
        {
            const bool b3 = g_config.Layout == LayoutKind::B3;
            const float x = Pad, iw = w - 2 * Pad;
            y = Pad;
            if (b3 && !searching && !g_allApps) y = DrawQuickRound(x, y, iw) + 12;
            y = DrawSearch(x, y, iw, false, false);
            if (searching) y = DrawResults(x, y + 10, iw) + Pad;
            else if (g_allApps)
            {
                y = Header(Text::AllApps(), x, y, iw, Text::Back(), Act::Back);
                y = DrawAllApps(x, y, iw, 380) + Pad;
            }
            else
            {
                y = Header(Text::Pinned(), x, y, iw, Text::AllApps(), Act::AllApps);
                y = DrawPins(x, y, iw, 6, true, 12);
                if (!b3)
                {
                    if (!g_quick.empty()) { y = Header(Text::Quick(), x, y, iw); y = DrawQuickBlocks(x, y, iw); }
                    y = Header(Text::Folders(), x, y, iw);
                    float fx = x + 4;
                    for (size_t i = 0; i < g_folders.size(); i++)
                    {
                        if (g_folders[i].Name.empty()) continue; // Windows didn't resolve it: kept in the list, not shown
                        const float fw = Width(g_folders[i].Name, Size::Normal, false) + 34;
                        if (fx + fw > x + iw) { fx = x + 4; y += 32; }
                        const D2D1_RECT_F f{ fx, y, fx + fw, y + 32 };
                        const UINT32 c = Hovered(Act::Folder, static_cast<int>(i)) ? Light : S3;
                        if (Hovered(Act::Folder, static_cast<int>(i))) HoverFill({ fx - 8, y, fx + fw + 8, y + 32 }, 8);
                        Glyph(0xE8B7, { fx, y, fx + 20, y + 32 }, c);
                        Write(g_folders[i].Name, { fx + 26, y, fx + fw, y + 32 }, Size::Normal, false, c);
                        AddHit(f, Act::Folder, static_cast<int>(i));
                        fx += fw + 18;
                    }
                    if (g_folders.empty()) // all removed: the way to add one stays (the right-click menu has it too)
                    {
                        const float fw = Width(Text::AddFolder(), Size::Normal, false) + 34;
                        const bool hovered = Hovered(Act::AddFolder, 0);
                        const UINT32 c = hovered ? Light : S3;
                        if (hovered) HoverFill({ fx - 8, y, fx + fw + 8, y + 32 }, 8);
                        Glyph(0xE710, { fx, y, fx + 20, y + 32 }, c);
                        Write(Text::AddFolder(), { fx + 26, y, fx + fw, y + 32 }, Size::Normal, false, c);
                        AddHit({ fx, y, fx + fw, y + 32 }, Act::AddFolder, 0);
                    }
                    y += 32 + Pad;
                }
                else if (g_recentOff)
                {
                    // The section is gone while Windows keeps no recent files; the switch to bring them back (not when a policy holds it).
                    y += 16;
                    Write(Text::RecentOff(), { x + 4, y, x + iw - 120, y + 32 }, Size::Small, false, S3);
                    if (!g_recentPolicy)
                    {
                        const D2D1_RECT_F b{ x + iw - 110, y, x + iw, y + 32 };
                        Fill(b, S1, 8);
                        if (Hovered(Act::RecentOn, 0)) HoverFill(b, 8);
                        Write(Text::RecentTurnOn(), b, Size::Small, true, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
                        AddHit(b, Act::RecentOn);
                    }
                    y += 32 + Pad;
                }
                else
                {
                    y = Header(Text::Recent(), x, y, iw);
                    for (size_t i = 0; i < g_recent.size(); i++)
                    {
                        const D2D1_RECT_F row{ x, y, x + iw, y + 40 };
                        if (Hovered(Act::Recent, static_cast<int>(i))) HoverFill(row, 8);
                        Glyph(0xE8A5, { x + 10, y + 8, x + 34, y + 32 }, S3);
                        Write(g_recent[i].Name, { x + 46, y, x + iw - 10, y + 40 }, Size::Normal, false, Light);
                        AddHit(row, Act::Recent, static_cast<int>(i));
                        y += 40;
                    }
                    y += Pad - 4;
                }
            }
            y = DrawFoot(y, w);
            break;
        }
        }
        return y;
    }

    float MenuWidth() { return g_config.Layout == LayoutKind::B5c ? 460.0f : 600.0f; }

    /// The user's choice to draw with the processor ("CpuDrawing" = 1; anything else is the GPU): Direct2D's software target, which loads no
    /// video driver. Changed while it runs: the engine starts KosStart again (StartHost).
    bool CpuDrawing()
    {
        DWORD value = 0, size = sizeof value;
        return RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS\\Start", L"CpuDrawing", RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS && value == 1;
    }

    bool EnsureTarget()
    {
        if (g_rt) return true;
        const auto props = D2D1::RenderTargetProperties(CpuDrawing() ? D2D1_RENDER_TARGET_TYPE_SOFTWARE : D2D1_RENDER_TARGET_TYPE_DEFAULT, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
        if (FAILED(g_d2d->CreateDCRenderTarget(&props, g_rt.put()))) return false;
        g_rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        g_rt->CreateSolidColorBrush(Color(Light), g_brush.put());
        g_rt->CreateLayer(nullptr, g_clip.put());
        g_icons.clear(); g_avatar = nullptr; g_avatarTried = false; // bitmaps belong to the old target
        if (!g_memDc) g_memDc = CreateCompatibleDC(nullptr);
        return g_memDc != nullptr;
    }

    /// The 32-bit top-down DIB the menu is drawn into, as large as the window.
    bool Surface(SIZE size)
    {
        if (g_dib && size.cx == g_dibSize.cx && size.cy == g_dibSize.cy) return true;
        BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), size.cx, -size.cy, 1, 32, BI_RGB } };
        void* bits = nullptr;
        const auto dib = CreateDIBSection(g_memDc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (!dib) return false;
        SelectObject(g_memDc, dib);
        if (g_dib) DeleteObject(g_dib);
        g_dib = dib; g_dibSize = size;
        return true;
    }

    /// A soft shadow under the menu: rounded rectangles growing outwards, each nearly clear.
    void Shadow(const D2D1_RECT_F& body)
    {
        for (int i = 8; i >= 1; i--)
        {
            const float e = i * 1.5f;
            g_brush->SetColor(D2D1::ColorF(0, 0, 0, 0.045f));
            g_rt->FillRoundedRectangle(D2D1::RoundedRect({ body.left - e, body.top - e + 2, body.right + e, body.bottom + e + 2 }, Radius + e, Radius + e), g_brush.get());
        }
    }

    // ---------- the right-click menu ----------
    // Drawn in the menu's own window (no second window that could be left behind), on top of the rest: its rows are the last hits,
    // so they win under the mouse. Where it doesn't fit inside the menu (B5c is a single row), the window grows past the menu's edge
    // (g_padTop, g_padBottom: transparent, clicks go through) and it is drawn there. Up and down, Enter and Esc work on it; a click
    // anywhere else closes it.
    // Icon: a glyph of the icon font, in the check mark's column; Image: what the shell gives an icon for there instead (an app's
    // id or a path; drawn once it is made, see WmBarIcons). Header: a list's name (grey, can't be chosen); Line: a separator.
    // Remove: the Delete key or a right click on the row (an item of a jump list).
    struct PopRow
    {
        std::wstring Label; bool Checked = false, Disabled = false; std::function<void()> Run; wchar_t Icon = 0;
        std::wstring Image; bool Header = false, Line = false; std::function<void()> Remove;
    };
    struct Popup { bool Open = false; float X = 0, Y = 0; std::vector<PopRow> Rows; int Focus = -1; };
    Popup g_pop;
    bool PopupOpen() { return g_pop.Open; }
    const float PopRowH = 36;
    const wchar_t PinIcon = 0xE718, UnpinIcon = 0xE77A;

    float g_padTop, g_padBottom; // room in the window above and below the menu for an open right-click menu (DIPs)
    bool g_bottomTaskbar = true; // the menu stands on a bottom taskbar: what doesn't fit goes above it (StartCore's PopupTop)

    // The taskbar apps' right-click menu (further down) is this same right-click menu shown alone (g_bar): the window is then only as
    // large as it and stands over the clicked button (g_barClick), and closing it hides the window.
    bool g_bar;
    bool g_barWhole; // the menu on screen is ShowBarMenu's (not an item's two rows or a line saying something failed)
    BarClick g_barClick{};
    void Hide();

    void ClosePopup() { if (g_bar) Hide(); else if (g_pop.Open) { g_pop = {}; RedrawNow(); } }

    float RowH(const PopRow& r) { return r.Line ? 9.0f : r.Header ? 30.0f : PopRowH; }

    D2D1_RECT_F PopRect()
    {
        float w = 180, h = 8;
        for (const auto& r : g_pop.Rows) { w = (std::max)(w, (std::min)(Width(r.Label, Size::Normal, false), 420.0f) + 64); h += RowH(r); } // a long file name is cut
        if (g_bar) return { 0, 0, w, h };
        const float x = std::clamp(g_pop.X, 8.0f, (std::max)(8.0f, MenuWidth() - w - 8));
        const float y = PopupTop(g_pop.Y, h, g_menuHeight, g_bottomTaskbar);
        return { x, y, x + w, y + h };
    }

    void DrawPopup()
    {
        if (!g_pop.Open || g_pop.Rows.empty()) return;
        const auto box = PopRect();
        if (!g_dry) Shadow(box);
        Fill(box, S1, 10);
        float y = box.top + 4;
        for (int i = 0; i < static_cast<int>(g_pop.Rows.size()); y += RowH(g_pop.Rows[i]), i++)
        {
            const auto& r = g_pop.Rows[i];
            const float h = RowH(r);
            const D2D1_RECT_F row{ box.left + 4, y, box.right - 4, y + h };
            if (r.Line) { Fill({ row.left + 8, y + 4, row.right - 8, y + 5 }, S2, 0); continue; }
            if (r.Header) { Write(r.Label, { row.left + 12, y + 4, row.right - 8, y + h }, Size::Small, true, S3); continue; }
            if (!r.Disabled && i == g_pop.Focus) Fill(row, S2, 8);
            else if (!r.Disabled && Hovered(Act::PopRow, i)) HoverFill(row, 8);
            const D2D1_RECT_F mark{ row.left + 6, y, row.left + 30, y + h };
            if (!r.Image.empty())
            {
                const int px = static_cast<int>(16 * g_scale + 0.5f);
                if (auto it = g_icons.find(r.Image + L"|" + std::to_wstring(px)); it != g_icons.end() && it->second && !g_dry)
                    g_rt->DrawBitmap(it->second.get(), { mark.left + 4, y + (h - 16) / 2, mark.left + 20, y + (h + 16) / 2 });
            }
            else if (r.Checked || r.Icon) Glyph(r.Checked ? 0xE73E : r.Icon, mark, r.Disabled ? S3 : Light);
            Write(r.Label, { row.left + 36, y, row.right - 8, y + h }, Size::Normal, false, r.Disabled ? S3 : Light);
            AddHit(row, Act::PopRow, i);
        }
    }

    /// Opens the right-click menu at (x, y) in the menu's own coordinates; from the keyboard its first row is focused.
    void OpenPopup(float x, float y, std::vector<PopRow> rows, bool keyboard)
    {
        g_pop = { true, x, y, std::move(rows), -1 };
        if (keyboard) for (int i = 0; i < static_cast<int>(g_pop.Rows.size()); i++) if (!g_pop.Rows[i].Disabled) { g_pop.Focus = i; break; }
        g_hoverAt = {};
        Tip(-1);
        RedrawNow();
    }

    void RunPopRow(int i)
    {
        if (i < 0 || i >= static_cast<int>(g_pop.Rows.size()) || g_pop.Rows[i].Disabled) return;
        const auto run = g_pop.Rows[i].Run;
        ClosePopup();
        if (run) run();
    }

    /// Up or down to the next row that can be chosen (round the ends).
    void PopFocus(int step)
    {
        std::vector<bool> disabled;
        for (const auto& r : g_pop.Rows) disabled.push_back(r.Disabled);
        g_pop.Focus = PopupNext(disabled, g_pop.Focus, step);
        Invalidate();
    }

    /// The drawn DIB on screen.
    // ---------- motion ----------
    // Short and never in the way: the window is shown, focused and takes keys and clicks from the first frame; what animates is only
    // how the finished picture is put on screen (its opacity and a few pixels of offset), by a timer on the menu's thread. Opening:
    // 120 ms. A change of view (pins, results, All apps): 100 ms. The hover background: 80 ms. Closing: the menu itself hides at once
    // (the focus goes on at once) and a click-through copy of its last picture fades for 90 ms.
    bool g_animate;        // StartCore's AnimationsOn, read each time the menu opens
    float g_alpha = 1, g_slide = 0; // the menu's opacity, and its offset towards the taskbar (DIPs)
    int g_motion;          // 0 none, 1 opening, 2 a change of view
    LARGE_INTEGER g_motionAt, g_hoverAt0, g_ghostAt;
    const UINT_PTR ThumbTimer = 5;
    HWND g_ghost; HDC g_ghostDc; HBITMAP g_ghostBmp; POINT g_ghostPos; SIZE g_ghostSize; float g_ghostScale; bool g_ghostDown;

    float Since(const LARGE_INTEGER& from)
    {
        LARGE_INTEGER now; QueryPerformanceCounter(&now);
        return (now.QuadPart - from.QuadPart) * 1000.0f / g_freq.QuadPart;
    }
    float EaseOut(float t) { t = std::clamp(t, 0.0f, 1.0f); return 1 - (1 - t) * (1 - t) * (1 - t); }

    void Present()
    {
        POINT src{}, pos = g_winPos;
        pos.y += static_cast<LONG>(g_slide * g_scale) * (g_bottomTaskbar ? 1 : -1);
        BLENDFUNCTION blend{ AC_SRC_OVER, 0, static_cast<BYTE>(std::clamp(g_alpha, 0.0f, 1.0f) * 255), AC_SRC_ALPHA };
        UpdateLayeredWindow(g_menu, nullptr, &pos, &g_winSize, g_memDc, &src, 0, &blend, ULW_ALPHA);
    }

    void MenuFrames();
    void MotionStart(int kind)
    {
        if (!g_animate) { g_motion = 0; g_alpha = 1; g_slide = 0; return; }
        g_motion = kind;
        QueryPerformanceCounter(&g_motionAt);
        g_alpha = kind == 1 ? 0.35f : 0.7f; // seen from the first frame
        g_slide = kind == 1 ? 10.0f : 0.0f;
        MenuFrames();
    }

#ifdef KOS_START_PROBE
    void FrameSeen(const wchar_t* what, bool more);
#endif
    /// Where the opening (or a change of view) is now.
    void MotionStep()
    {
        const float e = EaseOut(Since(g_motionAt) / (g_motion == 1 ? 120.0f : 100.0f));
        if (g_motion == 1) { g_alpha = 0.35f + 0.65f * e; g_slide = 10 * (1 - e); }
        else g_alpha = 0.7f + 0.3f * e;
        if (e >= 1) { g_motion = 0; g_alpha = 1; g_slide = 0; }
    }

    std::atomic<bool> g_sixty; // the config's Sixty, for the pacers' threads; read at each open
    /// A frame message for a window at each refresh of a monitor while something moves there (a timer gives about 64 a second whatever
    /// the monitor does). Its thread sleeps the rest of the time, and never has more than one message waiting.
    struct FramePacer
    {
        const UINT Message;
        std::atomic<HWND> Window{ nullptr };
        std::atomic<bool> On{ false }, Waiting{ false };
        HANDLE Wake = nullptr;
        std::mutex Lock; std::wstring Device; // the monitor's GDI name
        explicit FramePacer(UINT message) : Message(message) {}
        void Start(HWND window, HMONITOR monitor)
        {
            if (On) return;
            MONITORINFOEXW info{}; info.cbSize = sizeof info;
            { std::lock_guard g(Lock); Device = GetMonitorInfoW(monitor, &info) ? info.szDevice : L""; }
            Window = window; On = true;
            if (!Wake)
            {
                Wake = CreateEventW(nullptr, TRUE, FALSE, nullptr);
                std::thread([this] { Run(); }).detach();
            }
            SetEvent(Wake);
        }
        void Stop() { if (On) { On = false; ResetEvent(Wake); } }
        /// The window took the message.
        void Taken() { Waiting = false; }
        void Run()
        {
            SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_ABOVE_NORMAL);
            std::wstring opened;
            D3DKMT_WAITFORVERTICALBLANKEVENT blank{};
            double last = 0;
            for (;;)
            {
                WaitForSingleObject(Wake, INFINITE);
                std::wstring device;
                { std::lock_guard g(Lock); device = Device; }
                if (device != opened || !blank.hAdapter)
                {
                    if (blank.hAdapter) { D3DKMT_CLOSEADAPTER close{ blank.hAdapter }; D3DKMTCloseAdapter(&close); }
                    D3DKMT_OPENADAPTERFROMGDIDISPLAYNAME open{};
                    wcsncpy_s(open.DeviceName, device.c_str(), _TRUNCATE);
                    blank = {};
                    if (D3DKMTOpenAdapterFromGdiDisplayName(&open) >= 0) { blank.hAdapter = open.hAdapter; blank.VidPnSourceId = open.VidPnSourceId; }
                    opened = device;
                }
                if (!blank.hAdapter || D3DKMTWaitForVerticalBlankEvent(&blank) < 0) // the monitor went away: Windows' own composition
                {
                    if (blank.hAdapter) { D3DKMT_CLOSEADAPTER close{ blank.hAdapter }; D3DKMTCloseAdapter(&close); blank = {}; }
                    if (FAILED(DwmFlush())) Sleep(8);
                }
                if (!FrameDue(Now() - last, g_sixty)) continue;
                last = Now();
                if (On && !Waiting.exchange(true) && !PostMessageW(Window, Message, 0, 0)) Waiting = false;
            }
        }
    };
    FramePacer& g_ghostPacer = *new FramePacer(WmGhostFrame); // never destroyed: its thread outlives wWinMain

    FramePacer& g_menuPacer = *new FramePacer(WmMenuFrame);
    bool g_powerMoving; // until its last frame is drawn
    /// The menu's own frames, while its opening, a change of view, the hover background or the power options move.
    void MenuFrames() { g_menuPacer.Start(g_menu, MonitorFromWindow(g_menu, MONITOR_DEFAULTTONEAREST)); }
    void Paint();
    void MenuFrame()
    {
        const bool draw = g_powerMoving || g_hoverT < 1; // the opening alone only moves the picture
#ifdef KOS_START_PROBE
        const wchar_t* what = g_powerMoving ? L"power options" : g_hoverT < 1 ? L"menu hover" : g_motion == 1 ? L"menu open" : L"menu view";
#endif
        if (g_motion) MotionStep();
        if (g_hoverT < 1) g_hoverT = std::min(1.0f, Since(g_hoverAt0) / 80.0f);
        if (!GlideBusy(g_powerGlide, Now())) g_powerMoving = false;
        const bool more = g_motion || g_hoverT < 1 || g_powerMoving;
        if (!more) g_menuPacer.Stop();
        if (!IsWindowVisible(g_menu)) return;
        if (draw) Paint(); else Present();
#ifdef KOS_START_PROBE
        FrameSeen(what, more);
#endif
    }
    /// Opens or closes the power options, from where they are now.
    void PowerShow(bool open)
    {
        if (open == g_powerOpen) return;
        g_powerOpen = open;
        GlideTo(g_powerGlide, open ? 1.0f : 0.0f, Now(), g_animate ? 120.0f : 0.0f);
        if (!open && g_focusAt.What == Act::PowerDo) g_focusAt = { Act::PowerMenu, 0 };
        if (g_animate) { g_powerMoving = true; MenuFrames(); }
        Invalidate();
    }

    void GhostEnd()
    {
        g_ghostPacer.Stop();
        if (g_ghost) ShowWindow(g_ghost, SW_HIDE);
        if (g_ghostDc) DeleteDC(g_ghostDc);
        if (g_ghostBmp) DeleteObject(g_ghostBmp);
        g_ghostDc = nullptr; g_ghostBmp = nullptr;
    }

    void GhostPresent(float alpha, float slide)
    {
        POINT src{}, pos = g_ghostPos;
        pos.y += static_cast<LONG>(slide * g_ghostScale) * (g_ghostDown ? 1 : -1);
        BLENDFUNCTION blend{ AC_SRC_OVER, 0, static_cast<BYTE>(std::clamp(alpha, 0.0f, 1.0f) * 255), AC_SRC_ALPHA };
        UpdateLayeredWindow(g_ghost, nullptr, &pos, &g_ghostSize, g_ghostDc, &src, 0, &blend, ULW_ALPHA);
    }

    /// The closing fade: a copy of the menu's (or the quick panel's) picture, drawn in dc, in a window that takes no click, key or
    /// focus. down: the taskbar is below it.
    void GhostStart(HDC dc, POINT at, SIZE size, float scale, bool down, bool animate, float alpha = 1)
    {
        GhostEnd();
        if (!animate || !dc || size.cx <= 0) return;
        if (!g_ghost) g_ghost = CreateWindowExW(WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST, L"Static", nullptr, WS_POPUP, 0, 0, 0, 0, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
        if (!g_ghost) return;
        BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), size.cx, -size.cy, 1, 32, BI_RGB } };
        void* bits = nullptr;
        g_ghostDc = CreateCompatibleDC(nullptr);
        g_ghostBmp = g_ghostDc ? CreateDIBSection(g_ghostDc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
        if (!g_ghostBmp) { GhostEnd(); return; }
        SelectObject(g_ghostDc, g_ghostBmp);
        BitBlt(g_ghostDc, 0, 0, size.cx, size.cy, dc, 0, 0, SRCCOPY);
        g_ghostPos = at; g_ghostSize = size; g_ghostScale = scale; g_ghostDown = down;
        QueryPerformanceCounter(&g_ghostAt);
        GhostPresent(alpha, 0);
        ShowWindow(g_ghost, SW_SHOWNOACTIVATE);
        g_ghostPacer.Start(g_menu, MonitorFromPoint({ at.x + size.cx / 2, at.y + size.cy / 2 }, MONITOR_DEFAULTTONEAREST));
    }

    void GhostStep()
    {
        const float t = Since(g_ghostAt) / 90.0f;
#ifdef KOS_START_PROBE
        static int frames; frames++;
        if (t >= 1) { Log(L"closing fade done in " + std::to_wstring(static_cast<int>(Since(g_ghostAt))) + L" ms, frames " + std::to_wstring(frames)); frames = 0; }
#endif
        if (t >= 1 || !g_ghostDc) { GhostEnd(); return; }
        GhostPresent(1 - EaseOut(t), 6 * EaseOut(t));
    }

    /// The hover or keyboard focus went to another part: its background fades in.
    void HoverMoved()
    {
        if (!g_animate) { g_hoverT = 1; return; }
        g_hoverT = 0;
        QueryPerformanceCounter(&g_hoverAt0);
        MenuFrames();
    }

    void Paint()
    {
        if (!EnsureTarget() || g_winSize.cx <= 0 || !Surface(g_winSize)) return;
        const float dpi = static_cast<float>(GetDpiForWindow(g_menu));
        g_scale = dpi / 96.0f;
        RECT rc{ 0, 0, g_winSize.cx, g_winSize.cy };
        if (FAILED(g_rt->BindDC(g_memDc, &rc))) return;
        g_rt->SetDpi(dpi, dpi);
        g_rt->BeginDraw();
        g_rt->Clear(D2D1::ColorF(0, 0, 0, 0));
        if (g_bar) { g_hits.clear(); g_rt->SetTransform(D2D1::Matrix3x2F::Translation(Margin, Margin)); } // the right-click menu alone
        else
        {
            const D2D1_RECT_F body{ Margin, Margin + g_padTop, Margin + MenuWidth(), Margin + g_padTop + g_menuHeight };
            Shadow(body);
            com_ptr<ID2D1RoundedRectangleGeometry> shape;
            g_d2d->CreateRoundedRectangleGeometry(D2D1::RoundedRect(body, Radius, Radius), shape.put());
            g_brush->SetColor(Color(Dark));
            if (shape) g_rt->FillGeometry(shape.get(), g_brush.get());
            // Everything inside is clipped to the rounded shape (the foot's band, a hover at an edge).
            if (shape) g_rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), shape.get()), g_clip.get());
            g_rt->SetTransform(D2D1::Matrix3x2F::Translation(Margin, Margin + g_padTop));
            Layout(MenuWidth());
            if (shape) g_rt->PopLayer();
        }
        DrawPopup(); // not clipped to the menu's shape: it may reach past it
        g_rt->SetTransform(D2D1::Matrix3x2F::Identity());
        if (g_rt->EndDraw() == D2DERR_RECREATE_TARGET) { g_rt = nullptr; g_brush = nullptr; g_clip = nullptr; return; }
        Present();
    }

    bool g_paintPosted;
    const UINT WmPaintNow = WM_APP + 5;
    /// A paint soon (several changes in one message turn draw once).
    void Invalidate()
    {
        if (g_paintPosted) return;
        g_paintPosted = PostMessageW(g_menu, WmPaintNow, 0, 0) != FALSE;
    }

    /// Sizes the window to the layout and puts it next to the taskbar's Start button: on the taskbar's edge (bottom, top, left or
    /// right), centered along it when the Windows 11 taskbar centers its buttons (TaskbarAl), else at its start. The window is the menu
    /// plus its shadow margin.
    void PlaceMenu()
    {
        if (!EnsureTarget()) return;
        if (g_bar)
        {
            // The taskbar apps' menu: over the clicked button (StartCore's BarSpot). The window goes to the button's monitor first:
            // its scale is that monitor's.
            if (!IsWindowVisible(g_menu)) SetWindowPos(g_menu, nullptr, g_barClick.X, g_barClick.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            g_scale = GetDpiForWindow(g_menu) / 96.0f;
            g_padTop = g_padBottom = 0;
            const auto box = PopRect();
            MONITORINFO on{ sizeof on };
            GetMonitorInfoW(MonitorFromPoint({ g_barClick.X, g_barClick.Top }, MONITOR_DEFAULTTONEAREST), &on);
            const int bw = static_cast<int>(box.right * g_scale), bh = static_cast<int>(box.bottom * g_scale), edge = static_cast<int>(Margin * g_scale);
            const auto at = BarSpot(g_barClick.X, g_barClick.Top, g_barClick.Bottom, bw, bh, on.rcMonitor.left, on.rcMonitor.top, on.rcMonitor.right, static_cast<int>(8 * g_scale));
            g_bottomTaskbar = at.Y < g_barClick.Top; // above the button: it slides in from below
            g_winPos = { at.X - edge, at.Y - edge };
            g_winSize = { bw + 2 * edge, bh + 2 * edge };
            SetWindowPos(g_menu, HWND_TOPMOST, g_winPos.x, g_winPos.y, g_winSize.cx, g_winSize.cy, SWP_NOACTIVATE);
            return;
        }
        g_scale = GetDpiForWindow(g_menu) / 96.0f;
        g_dry = true;
        g_menuHeight = Layout(MenuWidth());
        g_dry = false;
        APPBARDATA bar{ sizeof bar };
        const UINT edge = SHAppBarMessage(ABM_GETTASKBARPOS, &bar) ? bar.uEdge : ABE_BOTTOM;
        g_bottomTaskbar = edge == ABE_BOTTOM;
        g_padTop = g_padBottom = 0;
        if (g_pop.Open)
        {
            const auto box = PopRect();
            g_padTop = (std::max)(0.0f, 8 - box.top);
            g_padBottom = (std::max)(0.0f, box.bottom + 8 - g_menuHeight);
        }
        POINT cursor; GetCursorPos(&cursor);
        HMONITOR monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTOPRIMARY);
        MONITORINFO mi{ sizeof mi }; GetMonitorInfoW(monitor, &mi);
        const int w = static_cast<int>(MenuWidth() * g_scale), height = static_cast<int>(g_menuHeight * g_scale), gap = static_cast<int>(12 * g_scale);
        const int margin = static_cast<int>(Margin * g_scale);
        const auto tray = FindWindowW(L"Shell_TrayWnd", nullptr);
        const bool xaml = tray && FindWindowExW(tray, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr);
        const bool centered = xaml && RegDword(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"TaskbarAl", 1) != 0;
        const auto& wa = mi.rcWork;
        const auto spot = MenuSpot(edge, wa.left, wa.top, wa.right, wa.bottom, w, height, centered, gap);
        const int padTop = static_cast<int>(g_padTop * g_scale), padBottom = static_cast<int>(g_padBottom * g_scale);
        g_winPos = { spot.X - margin, spot.Y - margin - padTop };
        g_winSize = { w + 2 * margin, height + 2 * margin + padTop + padBottom };
        SetWindowPos(g_menu, HWND_TOPMOST, g_winPos.x, g_winPos.y, g_winSize.cx, g_winSize.cy, SWP_NOACTIVATE);
    }

    int g_view; // what the menu shows (0 pins, 1 results, 2 All apps), to animate a change of it
    void Redraw()
    {
        const int view = !g_query.empty() ? 1 : g_allApps ? 2 : 0;
        if (view != g_view && IsWindowVisible(g_menu)) MotionStart(2);
        g_view = view;
        PlaceMenu(); Invalidate();
    }
    /// Placed and drawn in one go: the window's size changes with its picture (an open right-click menu), never before it.
    void RedrawNow() { PlaceMenu(); if (IsWindowVisible(g_menu)) Paint(); }

    void Hide()
    {
        if (!IsWindowVisible(g_menu)) return;
        g_pop = {};
        g_bar = false;
        GhostStart(g_memDc, g_winPos, g_winSize, g_scale, g_bottomTaskbar, g_animate, g_alpha);
        ShowWindow(g_menu, SW_HIDE);
        KillTimer(g_menu, CaretTimer); // nothing of the menu runs while it is closed (the closing fade ends itself)
        g_menuPacer.Stop(); g_powerMoving = false;
        KillTimer(g_menu, ThumbTimer);
        g_motion = 0; g_alpha = 1; g_slide = 0; g_hoverT = 1;
        g_hiddenAt = GetTickCount64();
        PostThreadMessageW(g_hookThread, HookReinstall, 0, 0);
        SendMessageW(g_tip, TTM_POP, 0, 0);
    }

    /// Everything the menu shows, read now (opening is the only time KOS Start reads the system).
    void Refresh()
    {
        if (ReadLanguage()) { g_quick.clear(); g_kosText.clear(); } // texts kept from the last open are in the other language
        LoadConfig();
        if (std::any_of(g_config.Pins.begin(), g_config.Pins.end(), IsGamePin)) LoadGames(); // a pinned game is shown by its library entry
        const auto apps = Apps();
        g_pins.clear();
        for (auto& p : g_config.Pins) if (auto a = ResolvePin(p, *apps); !a.Id.empty()) g_pins.push_back(a);
        // The buttons the config names, with the values read last time (the worker reads them again now).
        std::vector<QuickState> quick;
        for (auto& id : g_config.Quick)
        {
            const auto old = std::find_if(g_quick.begin(), g_quick.end(), [&](const QuickState& q) { return q.Id == id; });
            quick.push_back(old != g_quick.end() ? *old : Quick(id, false));
        }
        g_quick = quick;
        if (g_foldersFor != g_config.Folders) { g_folders = FolderPlaces(g_config.Folders); g_foldersFor = g_config.Folders; }
        g_recentOff = RecentOff(g_recentPolicy);
        g_recent = g_recentOff || g_config.Layout != LayoutKind::B3 ? std::vector<Place>{} : RecentFiles(5);
        if (GetTickCount64() - g_appsAt > 60000 || apps->empty()) { g_appsAt = GetTickCount64(); LoadAppsAsync(); } // new installs, at most once a minute
        ReadStatesAsync(g_config.Quick);
    }

    /// False when the menu can't be drawn (no render target): the caller opens Windows' Start menu then.
    /// The menu takes the foreground, so typing goes to its search. Windows allows it to the process that got the last input: the
    /// mask key (Windows key) and Explorer's AllowSetForegroundWindow (Start button) cover the usual cases. When that still fails (seen
    /// on a real PC, never in the VM), the menu's thread shares the input state of the window in front for one call, which Windows
    /// accepts; not with a hung window (its input can't be shared safely) or another desktop's.
    bool TakeForeground(WPARAM reason, HWND window = g_menu)
    {
#ifdef KOS_START_PROBE
        if (!g_testNoForeground && SetForegroundWindow(window)) return true;
#else
        if (SetForegroundWindow(window)) return true;
#endif
        const HWND front = GetForegroundWindow();
        DWORD pid = 0;
        const DWORD frontThread = front ? GetWindowThreadProcessId(front, &pid) : 0, me = GetCurrentThreadId();
        wchar_t cls[64] = L"";
        if (front) GetClassNameW(front, cls, 64);
        static int logged; // the quick panel often needs this way: said a few times only
        if (reason != 3 || logged++ < 3) Log(std::wstring(reason == 3 ? L"the quick panel" : L"the menu") + L" wasn't given the foreground (" + std::wstring(reason == 3 ? L"tray or Win+A" : reason == 2 ? L"Start button" : L"key") + L"; in front: " + cls + L", pid "
            + std::to_wstring(pid) + L"): taking it through the front window's input state");
        if (!front || !frontThread || frontThread == me || IsHungAppWindow(front)) return false;
        // The quick panel often comes this way: a window that just froze (not called hung yet) would hold this thread.
        DWORD_PTR answer;
        if (window != g_menu && !SendMessageTimeoutW(front, WM_NULL, 0, 0, SMTO_ABORTIFHUNG | SMTO_BLOCK, 50, &answer)) return false;
        if (!AttachThreadInput(me, frontThread, TRUE)) return false;
        const bool taken = SetForegroundWindow(window) != FALSE;
        if (taken) { BringWindowToTop(window); SetFocus(window); }
        AttachThreadInput(me, frontThread, FALSE);
        return taken && GetForegroundWindow() == window;
    }

    bool Open(WPARAM reason)
    {
        if (!EnsureTarget()) { Log(L"the menu can't be drawn: Windows' Start menu"); return false; }
        g_query.clear(); g_results.clear(); g_selected = 0; g_powerOpen = false; g_powerGlide = {}; g_allApps = false; g_scroll = 0; g_hover = -1; g_hoverAt = g_focusAt = {};
        g_gamesChecked = false;
        g_bar = false; g_pop = {};
        LARGE_INTEGER from; QueryPerformanceCounter(&from);
        const int queuedMs = reason == 1 && g_keyAt.QuadPart ? static_cast<int>(Since(g_keyAt)) : -1; // the key to this message
        Refresh();
        const int refreshMs = static_cast<int>(Since(from));
        PlaceMenu();
        const int placeMs = static_cast<int>(Since(from));
        CaretRestart();
        ListCommandDirs();
        g_windowsStart = WindowsStartThere();
        GhostEnd(); // opening again while the last close still fades
        g_animate = AnimationsOn(g_config, ReadText(ToolboxSettingsPath()));
        g_sixty = g_config.Sixty;
        g_view = 0;
        MotionStart(1);
        const int preparedMs = static_cast<int>(Since(from));
        Paint(); // the layered window shows what was presented last: drawn before it is shown
        const int paintedMs = static_cast<int>(Since(from));
        ShowWindow(g_menu, SW_SHOW);
        const int visibleMs = static_cast<int>(Since(from));
        if (!TakeForeground(reason)) Log(L"the menu didn't get the foreground: the keyboard stays with the window in front");
        if (g_perf)
        {
            Log(std::wstring(Since(from) > 40 ? L"perf: slow open" : L"perf: open") + L" (ms from the message): refresh " + std::to_wstring(refreshMs) + L", placed " + std::to_wstring(placeMs) + L", prepared " + std::to_wstring(preparedMs)
                    + L", painted " + std::to_wstring(paintedMs) + L", visible " + std::to_wstring(visibleMs) + L", foreground " + std::to_wstring(static_cast<int>(Since(from))));
            LARGE_INTEGER now; QueryPerformanceCounter(&now);
            if (reason == 1 && g_keyAt.QuadPart) Log(L"perf: key to menu drawn " + std::to_wstring((now.QuadPart - g_keyAt.QuadPart) * 1000 / g_freq.QuadPart) + L" ms (the menu's thread got it after " + std::to_wstring(queuedMs) + L" ms), animations " + (g_animate ? L"on" : L"off"));
            PROCESS_MEMORY_COUNTERS_EX m{ sizeof m };
            if (K32GetProcessMemoryInfo(GetCurrentProcess(), reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&m), sizeof m)) Log(L"perf: private " + std::to_wstring(m.PrivateUsage / 1024) + L" KB");
        }
        return true;
    }

    /// A Win tap of our own (tagged, so KOS Start lets it through): Windows' own Start menu opens.
    void WindowsStart()
    {
        INPUT in[2]{};
        in[0].type = in[1].type = INPUT_KEYBOARD;
        in[0].ki.dwExtraInfo = in[1].ki.dwExtraInfo = OwnInput;
        in[0].ki.wVk = in[1].ki.wVk = VK_LWIN;
        in[0].ki.dwFlags = KEYEVENTF_EXTENDEDKEY;
        in[1].ki.dwFlags = KEYEVENTF_KEYUP | KEYEVENTF_EXTENDEDKEY;
        if (SendInput(2, in, sizeof(INPUT)) != 2) Log(L"Windows' Start menu: the Win tap was refused (" + std::to_wstring(GetLastError()) + L")");
    }

}
#include "Panel.h"
namespace
{
    /// "Add a folder": Windows' folder picker, on a worker (the menu's thread never waits on a dialog: a Windows key pressed meanwhile
    /// still reaches the menu), with the menu hidden. The folder comes back as WmFolderPicked; the menu then opens again showing it.
    std::mutex g_pickedLock;
    std::wstring g_picked; // the folder the picker's thread chose, for WmFolderPicked

    void PickFolder()
    {
        Hide();
        std::thread([]
        {
            const bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE));
            {
                com_ptr<IFileOpenDialog> dialog;
                if (SUCCEEDED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(dialog.put()))))
                {
                    FILEOPENDIALOGOPTIONS options = 0;
                    dialog->GetOptions(&options);
                    dialog->SetOptions(options | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
                    dialog->SetTitle(Text::PickFolder());
                    com_ptr<IShellItem> item;
                    wchar_t* path = nullptr;
                    if (SUCCEEDED(dialog->Show(nullptr)) && SUCCEEDED(dialog->GetResult(item.put())) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)))
                    {
                        { std::lock_guard lock(g_pickedLock); g_picked = path; }
                        PostMessageW(g_menu, WmFolderPicked, 0, 0);
                    }
                    CoTaskMemFree(path);
                }
            }
            if (com) CoUninitialize();
        }).detach();
    }

    void SaveConfig()
    {
        if (WriteText(ConfigPath(), WriteConfig(g_config))) { WIN32_FILE_ATTRIBUTE_DATA a{}; if (GetFileAttributesExW(ConfigPath().c_str(), GetFileExInfoStandard, &a)) g_configTime = a.ftLastWriteTime; }
        Refresh();
        Redraw();
    }

    /// A right click (or the menu key) on hit index: the right-click menu at at (the menu's coordinates; the part's corner when null).
    void ContextMenu(int index, const D2D1_POINT_2F* at)
    {
        if (index < 0 || index >= static_cast<int>(g_hits.size())) return;
        const Hit h = g_hits[index];
        const D2D1_POINT_2F p = at ? *at : D2D1::Point2F(h.R.left + 8, h.R.bottom);
        std::vector<PopRow> rows;
        if (h.What == Act::Folder || h.What == Act::AddFolder) // B1's folders: add one, or take this one off
        {
            rows.push_back({ Text::AddFolder(), false, g_config.Folders.size() >= MaxFolders, [] { PickFolder(); } });
            if (h.What == Act::Folder)
            {
                const size_t i = static_cast<size_t>(h.Arg);
                rows.push_back({ Text::RemoveFolder(), false, false, [i] { if (RemoveFolder(g_config, i)) SaveConfig(); } });
            }
            OpenPopup(p.x, p.y, std::move(rows), at == nullptr);
            return;
        }
        if (h.What != Act::Pin && h.What != Act::Result && h.What != Act::AllApp) // anywhere else: the quick buttons
        {
            // Which quick buttons the menu shows (at most 4, in KOS Start's order), written to the config like a pin.
            const auto& chosen = g_config.Quick;
            for (const auto* q : QuickIds)
            {
                const std::wstring id = q;
                const bool on = std::find(chosen.begin(), chosen.end(), id) != chosen.end();
                rows.push_back({ Quick(id, false).Label, on, !on && chosen.size() >= 4, [id]
                {
                    auto& chosen = g_config.Quick;
                    if (auto it = std::find(chosen.begin(), chosen.end(), id); it != chosen.end()) chosen.erase(it);
                    else if (chosen.size() < 4)
                    {
                        std::vector<std::wstring> ordered; // KOS Start's order, not the order of the clicks
                        for (auto q : QuickIds) if (q == id || std::find(chosen.begin(), chosen.end(), q) != chosen.end()) ordered.push_back(q);
                        chosen = ordered;
                    }
                    SaveConfig();
                } });
            }
        }
        else
        {
            // Pin or unpin: an app (pinned, in the results or in All apps) by its Apps folder id, a game by "game:<id>".
            std::wstring id, name;
            const auto apps = Apps();
            if (h.What == Act::Pin) { id = g_pins[h.Arg].Id; name = g_pins[h.Arg].Name; }
            else if (h.What == Act::Result && (g_results[h.Arg].What == Kind::App || g_results[h.Arg].What == Kind::Game)) { id = g_results[h.Arg].Target; name = g_results[h.Arg].Name; }
            else if (h.What == Act::AllApp && h.Arg < static_cast<int>(apps->size())) { id = (*apps)[h.Arg].Id; name = (*apps)[h.Arg].Name; }
            if (h.What == Act::Result && g_results[h.Arg].What == Kind::Command)
            {
                const auto r = g_results[h.Arg];
                rows.push_back({ Text::RunAdmin(), false, false, [r] { Hide(); RunCommand(r.Target, r.Arguments, true); }, 0xE7EF });
                OpenPopup(p.x, p.y, std::move(rows), at == nullptr);
                return;
            }
            if (id.empty()) return;
            // A game is played as the user through its launcher (no Run as administrator) and matches a pin by its id only: a game
            // named like a pinned app ("Settings") never unpins the app.
            const bool game = IsGamePin(id);
            if (!game && id.find(L'!') == std::wstring::npos) // a packaged app (its id has a '!') can't be started as administrator
                rows.push_back({ Text::RunAdmin(), false, false, [id] { Hide(); OpenParsing(id, true, true); }, 0xE7EF });
            // StartCore's PinFor and TogglePin, as the taskbar apps' menu.
            const PinRow pin = PinFor(g_config, id, name, true);
            rows.push_back({ pin == PinRow::Unpin ? Text::Unpin() : Text::Pin(), false, pin == PinRow::Full, [id, name] { TogglePin(g_config, id, name); SaveConfig(); }, pin == PinRow::Unpin ? UnpinIcon : PinIcon });
        }
        OpenPopup(p.x, p.y, std::move(rows), at == nullptr);
    }

    // ---------- the taskbar apps' right-click menu ----------
    // A right click on an app's button of the Windows 11 taskbar: KosShell.dll (KosStartHook.cpp) sends the button's app id and place
    // to the hook thread's window (a BarClick), and this thread shows the right-click menu alone over the button (g_bar). The app's
    // windows are the ones the shell itself gives that same id (IApplicationResolver, what the taskbar groups its buttons by: a
    // window's own id, its process's, its package's or its program's path, whichever applies), so a button is never matched to
    // another app's windows. Without that interface (another Windows) the click isn't taken and Windows' own menu opens.
    MIDL_INTERFACE("DE25675A-72DE-44b4-9373-05170450C140") // undocumented; Windows 8 and later
    IApplicationResolver : public IUnknown
    {
        virtual HRESULT STDMETHODCALLTYPE GetAppIDForShortcut(IShellItem*, LPWSTR*) = 0;
        virtual HRESULT STDMETHODCALLTYPE GetAppIDForShortcutObject(IShellLinkW*, IShellItem*, LPWSTR*) = 0;
        virtual HRESULT STDMETHODCALLTYPE GetAppIDForWindow(HWND, LPWSTR*, BOOL*, BOOL*, BOOL*) = 0;
    };
    const CLSID CLSID_StartMenuCacheAndAppResolver{ 0x660b90c8, 0x73a9, 0x4b58, { 0x8c, 0xae, 0x35, 0x5b, 0x7f, 0x55, 0x34, 0x1b } };
    com_ptr<IApplicationResolver> g_resolver; // the menu's thread only
    std::atomic<bool> g_barReady;             // the resolver is there: the hook thread takes a taskbar click
    std::mutex g_barLock;
    BarClick g_barSlot{};                     // the last click the hook thread took, for WmBarMenu
    BarPin g_pinSlot{};                       // KosShell.dll's last pin answer, for WmBarPin
    struct PinAsk { long long At; int Change; } g_pinAsk{}; // the pin row clicked, until KosShell.dll asks for it (BarAskTag)

    std::wstring WindowAppId(HWND window)
    {
        wchar_t* id = nullptr;
        BOOL a = FALSE, b = FALSE, c = FALSE;
        std::wstring result;
        if (g_resolver && SUCCEEDED(g_resolver->GetAppIDForWindow(window, &id, &a, &b, &c)) && id) result = id;
        CoTaskMemFree(id);
        return result;
    }

    /// The app's windows among the ones the taskbar shows (StartCore's OnTaskbar and AppWindows); the shell is asked only about those.
    std::vector<HWND> BarAppWindows(const std::wstring& appId)
    {
        std::vector<HWND> all, shown, mine;
        EnumWindows([](HWND w, LPARAM l) -> BOOL { reinterpret_cast<std::vector<HWND>*>(l)->push_back(w); return TRUE; }, reinterpret_cast<LPARAM>(&all));
        std::vector<BarWindow> infos;
        for (HWND w : all)
        {
            const auto ex = GetWindowLongPtrW(w, GWL_EXSTYLE);
            int cloaked = 0;
            DwmGetWindowAttribute(w, DWMWA_CLOAKED, &cloaked, sizeof cloaked);
            BarWindow info{ L"", IsWindowVisible(w) != FALSE, (ex & WS_EX_TOOLWINDOW) != 0, (ex & WS_EX_APPWINDOW) != 0, GetWindow(w, GW_OWNER) != nullptr, cloaked != 0 };
            if (!OnTaskbar(info)) continue;
            info.AppId = WindowAppId(w);
            shown.push_back(w); infos.push_back(std::move(info));
        }
        for (int i : AppWindows(appId, infos)) mine.push_back(shown[i]);
        return mine;
    }

    /// "Close window" / "Close all windows": each window is asked to close, as its own close button does (the app may ask to save).
    /// Never a window that isn't the app's any more (closed since the menu opened, its handle now another window's).
    void BarClose(const std::wstring& appId, const std::vector<HWND>& windows)
    {
        for (HWND w : windows)
            if (!IsWindow(w) || CompareStringOrdinal(WindowAppId(w).c_str(), -1, appId.c_str(), -1, TRUE) != CSTR_EQUAL) Log(L"taskbar menu: a window of " + appId + L" is gone: not closed");
            else if (!PostMessageW(w, WM_SYSCOMMAND, SC_CLOSE, 0)) Log(L"taskbar menu: a window of " + appId + L" refused the close (" + std::to_wstring(GetLastError()) + L")");
    }

    /// The process "End task" ends for a window: the window's own, except a packaged app's frame, which is ApplicationFrameHost's (one
    /// process for all of them): there the app is the process of the window inside (0 when it has none now: nothing is ended).
    DWORD WindowPid(HWND window)
    {
        wchar_t name[64];
        if (GetClassNameW(window, name, 64) && wcscmp(name, L"ApplicationFrameWindow") == 0) window = FindWindowExW(window, nullptr, L"Windows.UI.Core.CoreWindow", nullptr);
        DWORD pid = 0;
        if (window) GetWindowThreadProcessId(window, &pid);
        return pid;
    }

    /// The folder KOS is installed in (Program Files\KOS): "End task" never ends a program of it.
    std::wstring KosFolder()
    {
        static std::wstring folder;
        wchar_t* pf = nullptr;
        if (folder.empty() && SUCCEEDED(SHGetKnownFolderPath(FOLDERID_ProgramFilesX64, 0, nullptr, &pf))) folder = std::wstring(pf) + L"\\KOS";
        CoTaskMemFree(pf);
        return folder;
    }

    /// StartCore's EndCheck for the process as it is now, and with `end` its end when nothing refuses it: checked and ended through
    /// one handle, so what is ended is what was checked. created 0: the first look (its start time is written there).
    EndRefusal EndProcess(DWORD pid, unsigned long long& created, bool end)
    {
        HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE, FALSE, pid);
        const bool opened = process != nullptr;
        if (!process) process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
        if (!process) return GetLastError() == ERROR_ACCESS_DENIED ? EndRefusal::Denied : EndRefusal::Gone;
        FILETIME c{}, e, k, u;
        const unsigned long long now = GetProcessTimes(process, &c, &e, &k, &u) ? (static_cast<unsigned long long>(c.dwHighDateTime) << 32) | c.dwLowDateTime : 0;
        if (!created) created = now;
        BOOL critical = TRUE; // unreadable: as if it were
        if (!IsProcessCritical(process, &critical)) critical = TRUE;
        wchar_t image[1024], windows[MAX_PATH];
        DWORD size = 1024;
        if (!QueryFullProcessImageNameW(process, 0, image, &size)) image[0] = 0;
        if (!GetWindowsDirectoryW(windows, MAX_PATH)) windows[0] = 0;
        auto refusal = pid == GetCurrentProcessId() ? EndRefusal::Kos : EndCheck(opened, created, now, critical != FALSE, image, windows, KosFolder());
        if (refusal == EndRefusal::None && end && !TerminateProcess(process, 1)) refusal = EndRefusal::Denied;
        CloseHandle(process);
        return refusal;
    }

    void BarShow(const BarClick& click, std::vector<PopRow> rows);

    struct EndTarget { DWORD Pid; unsigned long long Created; };
    /// "End task": each process is checked again and ended. One that Windows refuses now brings the menu back with the line saying so.
    void BarEnd(const BarClick& click, const std::vector<EndTarget>& targets)
    {
        bool denied = false;
        for (auto t : targets)
        {
            const auto refusal = EndProcess(t.Pid, t.Created, true);
            if (refusal != EndRefusal::None) Log(L"taskbar menu: process " + std::to_wstring(t.Pid) + L" of " + click.AppId + L" not ended (" + std::to_wstring(static_cast<int>(refusal)) + L")");
            denied |= refusal == EndRefusal::Denied;
        }
        if (denied) { BarShow(click, { { Text::BarEndDenied(), false, true, nullptr } }); TakeForeground(2); }
    }

    /// Hides Windows' window preview (the one a taskbar button shows on hover): its window is in a band above every topmost window, so
    /// it would cover the menu. Called when the menu shows and on ThumbTimer while it stays (the preview may come after the click).
    // shortcut: Explorer isn't told its preview was hidden (it may skip the next one once), upgrade to closing it from KosShell.dll if that is seen.
    void HideThumbnail()
    {
        DWORD shell = 0;
        GetWindowThreadProcessId(FindWindowW(L"Shell_TrayWnd", nullptr), &shell);
        for (HWND h = nullptr; shell && (h = FindWindowExW(nullptr, h, L"XamlExplorerHostIslandWindow", nullptr)) != nullptr;)
        {
            DWORD pid = 0;
            GetWindowThreadProcessId(h, &pid);
            if (pid == shell && IsWindowVisible(h)) ShowWindowAsync(h, SW_HIDE);
        }
    }

    /// The menu alone over the clicked button, with these rows.
    void BarShow(const BarClick& click, std::vector<PopRow> rows)
    {
        HideThumbnail();
        SetTimer(g_menu, ThumbTimer, 30, nullptr);
        g_bar = true;
        g_barWhole = false;
        g_barClick = click;
        g_pop = { true, 0, 0, std::move(rows), -1 };
        g_hover = -1; g_hoverAt = g_focusAt = {};
        PlaceMenu();
        MotionStart(1);
        Paint(); // the layered window shows what was presented last: drawn before it is shown
        ShowWindow(g_menu, SW_SHOW);
    }

    // ---------- the app's jump list (StartCore reads Windows' files for it; this part finds them, keeps them and acts) ----------
    struct JumpFiles
    {
        FILETIME AutoTime{}, CustomTime{}; unsigned long long AutoSize = ~0ull, CustomSize = ~0ull; size_t Max = 0; bool Recent = true;
        JumpMenu Menu; std::shared_ptr<const std::vector<unsigned char>> Custom; // the tasks run from these bytes
    };
    std::map<std::wstring, JumpFiles> g_jumps; // by app id, the menu's thread only: read again only when a file changed

    /// How many items a list shows (Windows' own setting, 10 when it isn't set), and whether Windows keeps recent items at all.
    size_t JumpMax()
    {
        DWORD value = 10, size = sizeof value;
        if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"JumpListItems_Maximum", RRF_RT_REG_DWORD, nullptr, &value, &size) != ERROR_SUCCESS) value = 10;
        return (std::min)(static_cast<size_t>(value), size_t{ 60 });
    }
    bool RecentOn()
    {
        DWORD value = 1, size = sizeof value;
        return RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", L"Start_TrackDocs", RRF_RT_REG_DWORD, nullptr, &value, &size) != ERROR_SUCCESS || value != 0;
    }

    /// A list file (at most 4 MB; a bigger one is no list), its time and size.
    bool ReadJumpFile(const std::wstring& path, std::vector<unsigned char>& data)
    {
        data.clear();
        HANDLE f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (f == INVALID_HANDLE_VALUE) return false;
        LARGE_INTEGER size{};
        if (GetFileSizeEx(f, &size) && size.QuadPart > 0 && size.QuadPart <= 4 * 1024 * 1024)
        {
            data.resize(static_cast<size_t>(size.QuadPart));
            DWORD read = 0;
            if (!ReadFile(f, data.data(), static_cast<DWORD>(data.size()), &read, nullptr)) read = 0;
            data.resize(read);
        }
        CloseHandle(f);
        return true;
    }

    /// The app's jump list as the menu shows it: read when its files changed (time or size), else kept.
    const JumpFiles& JumpsFor(const std::wstring& appId)
    {
        static std::wstring folder;
        if (folder.empty())
        {
            wchar_t* recent = nullptr;
            if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Recent, 0, nullptr, &recent))) folder = recent;
            CoTaskMemFree(recent);
        }
        wchar_t hash[17];
        swprintf_s(hash, L"%llx", JumpListHash(appId));
        const auto autoPath = folder + L"\\AutomaticDestinations\\" + hash + L".automaticDestinations-ms";
        const auto customPath = folder + L"\\CustomDestinations\\" + hash + L".customDestinations-ms";
        WIN32_FILE_ATTRIBUTE_DATA a{}, c{};
        const bool hasAuto = GetFileAttributesExW(autoPath.c_str(), GetFileExInfoStandard, &a), hasCustom = GetFileAttributesExW(customPath.c_str(), GetFileExInfoStandard, &c);
        const auto size = [](const WIN32_FILE_ATTRIBUTE_DATA& d, bool there) { return there ? (static_cast<unsigned long long>(d.nFileSizeHigh) << 32 | d.nFileSizeLow) : ~0ull; };
        const size_t max = JumpMax();
        const bool recent = RecentOn();
        auto& j = g_jumps[appId];
        if (j.Max == max && j.Recent == recent && j.AutoSize == size(a, hasAuto) && j.CustomSize == size(c, hasCustom)
            && CompareFileTime(&j.AutoTime, &a.ftLastWriteTime) == 0 && CompareFileTime(&j.CustomTime, &c.ftLastWriteTime) == 0) return j;
        std::vector<unsigned char> autoData, customData;
        if (hasAuto) ReadJumpFile(autoPath, autoData);
        if (hasCustom) ReadJumpFile(customPath, customData);
        auto entries = ParseAutomaticDestinations(autoData.data(), autoData.size());
        if (!recent) std::erase_if(entries, [](const JumpEntry& e) { return e.Pin < 0; }); // Windows keeps no recent items: only the pinned ones show
        j = { a.ftLastWriteTime, c.ftLastWriteTime, size(a, hasAuto), size(c, hasCustom), max, recent,
            JumpListMenu(entries, ParseCustomDestinations(customData.data(), customData.size()), max, CompareStringOrdinal(appId.c_str(), -1, L"Microsoft.Windows.Explorer", -1, TRUE) == CSTR_EQUAL),
            std::make_shared<const std::vector<unsigned char>>(std::move(customData)) };
        return j;
    }

    /// A recorded item's file system path ("knownfolder:{id}" items are a known folder's); empty for one the menu doesn't open.
    std::wstring JumpPath(const std::wstring& path)
    {
        if (path.rfind(L"knownfolder:", 0) == 0)
        {
            GUID id{};
            wchar_t* folder = nullptr;
            std::wstring result;
            if (SUCCEEDED(CLSIDFromString(path.c_str() + 12, &id)) && SUCCEEDED(SHGetKnownFolderPath(id, 0, nullptr, &folder))) result = folder;
            CoTaskMemFree(folder);
            return result;
        }
        const bool drive = path.size() > 2 && path[1] == L':' && path[2] == L'\\', share = path.rfind(L"\\\\", 0) == 0 && path.size() > 2;
        return drive || share ? path : L"";
    }

    /// What the menu shows for a path: its last part (a drive's root as itself).
    std::wstring Leaf(const std::wstring& path)
    {
        auto end = path.size();
        while (end > 3 && path[end - 1] == L'\\') end--;
        const auto slash = path.find_last_of(L'\\', end - 1);
        return slash == std::wstring::npos || end <= 3 ? path.substr(0, end) : path.substr(slash + 1, end - slash - 1);
    }

    /// The icon key of a path's file type ("type:.txt", "type:\" a folder): never read from the disk (a network path never waits).
    std::wstring TypeKey(const std::wstring& path)
    {
        const auto leaf = Leaf(path);
        const auto dot = leaf.find_last_of(L'.');
        return dot == std::wstring::npos || leaf.size() == 3 ? L"type:\\" : L"type:" + leaf.substr(dot);
    }

    /// A text the app wrote as "@resource" (a DLL's or a package's string): Windows' own string for it.
    std::wstring Resolve(const std::wstring& text)
    {
        if (text.empty() || text[0] != L'@') return text;
        if (!ResourceTitleAllowed(text)) return L""; // never fetched from a network path
        wchar_t out[JumpMaxText + 1] = {};
        return SUCCEEDED(SHLoadIndirectString(text.c_str(), out, JumpMaxText, nullptr)) ? out : L"";
    }

    /// The clicked app as the menu acts on it. Exe: its program (empty: packaged, or not found), from the id when it is a path (with
    /// a known folder for its start: "{guid}\Notepad.exe"), else from one of its windows' process, else from its Start shortcut.
    struct BarApp { std::wstring Id, Exe, Name; bool Packaged = false, Explorer = false, Known = false; };
    std::wstring AppExe(const std::wstring& id, const std::vector<HWND>& windows)
    {
        if (id.find(L'!') != std::wstring::npos) return L"";
        std::wstring exe;
        if (id.size() > 2 && id[1] == L':' && id[2] == L'\\') exe = id;
        else if (id.size() > 39 && id[0] == L'{' && id[37] == L'}' && id[38] == L'\\')
        {
            GUID folder{};
            wchar_t* base = nullptr;
            if (SUCCEEDED(CLSIDFromString(id.substr(0, 38).c_str(), &folder)) && SUCCEEDED(SHGetKnownFolderPath(folder, 0, nullptr, &base))) exe = base + id.substr(38);
            CoTaskMemFree(base);
        }
        else if (!windows.empty())
        {
            if (HANDLE p = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, WindowPid(windows[0])))
            {
                wchar_t image[1024];
                DWORD size = 1024;
                if (QueryFullProcessImageNameW(p, 0, image, &size)) exe = image;
                CloseHandle(p);
            }
        }
        else
        {
            com_ptr<IShellItem2> item;
            wchar_t* target = nullptr;
            if (SUCCEEDED(SHCreateItemFromParsingName((L"shell:AppsFolder\\" + id).c_str(), nullptr, IID_PPV_ARGS(item.put()))) && SUCCEEDED(item->GetString(PKEY_Link_TargetParsingPath, &target))) exe = target;
            CoTaskMemFree(target);
        }
        return exe.size() > 4 && _wcsicmp(exe.c_str() + exe.size() - 4, L".exe") == 0 ? exe : L"";
    }

    /// A recorded item opened with the clicked app, as Windows does (never with whatever else the file type opens with): a packaged
    /// app is activated for the file, a program is started with the file as its argument, File Explorer opens its folders.
    /// Windows' activation manager for packaged apps, allowed to bring the app to the front (as Microsoft's sample does): started from
    /// a worker after the menu closed, a new window would otherwise open behind the one in front.
    HRESULT NewActivator(com_ptr<IApplicationActivationManager>& manager)
    {
        const HRESULT hr = CoCreateInstance(CLSID_ApplicationActivationManager, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(manager.put()));
        if (SUCCEEDED(hr)) CoAllowSetForegroundWindow(manager.get(), nullptr);
        return hr;
    }

    void OpenJumpItem(const BarApp& app, const std::wstring& path)
    {
        // Quoted on a command line, a trailing '\' would escape the closing quote: "C:\dir\." names the same folder.
        const std::wstring quoted = L"\"" + path + (!path.empty() && path.back() == L'\\' ? L"." : L"") + L"\"";
        Launch([app, path, quoted]
        {
            if (app.Explorer) // File Explorer's list is folders: a file there would open with whatever its type opens with
            {
                wchar_t explorer[MAX_PATH];
                const UINT n = GetWindowsDirectoryW(explorer, MAX_PATH);
                if (n && n < MAX_PATH - 14 && wcscat_s(explorer, L"\\explorer.exe") == 0 && PathIsDirectoryW(path.c_str()))
                    ShellExecuteW(nullptr, L"open", explorer, quoted.c_str(), nullptr, SW_SHOWNORMAL);
                else Log(L"taskbar menu: File Explorer's item isn't a folder: not opened");
                return;
            }
            if (app.Packaged)
            {
                com_ptr<IApplicationActivationManager> manager;
                com_ptr<IShellItem> item;
                com_ptr<IShellItemArray> items;
                DWORD pid = 0;
                if (SUCCEEDED(NewActivator(manager))
                    && SUCCEEDED(SHCreateItemFromParsingName(path.c_str(), nullptr, IID_PPV_ARGS(item.put()))) && SUCCEEDED(SHCreateShellItemArrayFromShellItem(item.get(), IID_PPV_ARGS(items.put()))))
                    if (FAILED(manager->ActivateForFile(app.Id.c_str(), items.get(), L"open", &pid))) Log(L"taskbar menu: " + app.Id + L" didn't open the item");
                return;
            }
            if (!app.Exe.empty()) ShellExecuteW(nullptr, L"open", app.Exe.c_str(), quoted.c_str(), nullptr, SW_SHOWNORMAL);
        });
    }

    /// A task (or an item of the app's own category): the shell link the app registered, loaded from the file's bytes as Windows
    /// loads it, and started with its own target, arguments and folder.
    void RunJumpLink(std::shared_ptr<const std::vector<unsigned char>> file, JumpLink link, std::wstring appId)
    {
        Launch([file, link, appId]
        {
            if (!file || link.Offset > file->size() || link.Size > file->size() - link.Offset || link.Size > UINT_MAX) return;
            com_ptr<IShellLinkW> shortcut;
            com_ptr<IStream> stream;
            stream.attach(SHCreateMemStream(file->data() + link.Offset, static_cast<UINT>(link.Size)));
            if (!stream || FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(shortcut.put()))) || FAILED(shortcut.as<IPersistStream>()->Load(stream.get()))) { Log(L"taskbar menu: a task didn't load"); return; }
            // A packaged app's task (its JumpList API) names no program: the link has the app's id and the arguments it is activated
            // with, and Windows activates the app with them. Only the clicked app itself is activated this way.
            // System.AppUserModel.ActivationContext (documented; this SDK's propkey.h doesn't declare it).
            static const PROPERTYKEY activationContext{ { 0x9F4C2855, 0x9F79, 0x4B39, { 0xA8, 0xD0, 0xE1, 0xD4, 0x2D, 0xE1, 0xD5, 0xF3 } }, 20 };
            if (const auto store = shortcut.try_as<IPropertyStore>())
            {
                PROPVARIANT id, context;
                PropVariantInit(&id); PropVariantInit(&context);
                store->GetValue(PKEY_AppUserModel_ID, &id);
                store->GetValue(activationContext, &context);
                const bool packaged = id.vt == VT_LPWSTR && id.pwszVal && wcschr(id.pwszVal, L'!');
                const bool same = packaged && CompareStringOrdinal(id.pwszVal, -1, appId.c_str(), -1, TRUE) == CSTR_EQUAL;
                const std::wstring arguments = context.vt == VT_LPWSTR && context.pwszVal ? context.pwszVal : L"";
                PropVariantClear(&id); PropVariantClear(&context);
                if (packaged)
                {
                    com_ptr<IApplicationActivationManager> manager;
                    DWORD pid = 0;
                    if (!same) Log(L"taskbar menu: a task of " + appId + L" names another app: not started");
                    else if (FAILED(NewActivator(manager))
                        || FAILED(manager->ActivateApplication(appId.c_str(), arguments.empty() ? nullptr : arguments.c_str(), AO_NONE, &pid))) Log(L"taskbar menu: a task of " + appId + L" didn't start");
                    return;
                }
            }
            PIDLIST_ABSOLUTE target = nullptr;
            wchar_t arguments[INFOTIPSIZE] = {}, folder[MAX_PATH] = {};
            int show = SW_SHOWNORMAL;
            if (FAILED(shortcut->GetIDList(&target)) || !target) { Log(L"taskbar menu: a task has no target"); return; }
            shortcut->GetArguments(arguments, INFOTIPSIZE);
            shortcut->GetWorkingDirectory(folder, MAX_PATH);
            shortcut->GetShowCmd(&show);
            SHELLEXECUTEINFOW info{ sizeof info };
            info.fMask = SEE_MASK_IDLIST | SEE_MASK_FLAG_NO_UI | SEE_MASK_NOASYNC;
            info.lpIDList = target;
            info.lpParameters = arguments[0] ? arguments : nullptr;
            info.lpDirectory = folder[0] ? folder : nullptr;
            info.nShow = show ? show : SW_SHOWNORMAL;
            if (!ShellExecuteExW(&info)) Log(L"taskbar menu: a task didn't start (" + std::to_wstring(GetLastError()) + L")");
            CoTaskMemFree(target);
        });
    }

    void ShowBarMenu(const BarClick& click, bool again = false);

    /// "Pin to taskbar" / "Unpin from taskbar": asks KosShell.dll in Explorer (BarClick.h); only Explorer may change its pins.
    void TaskbarPinChange(const BarClick& click, bool pin);

    /// "Remove from this list": Windows' own (documented) removal for the app's id; the item leaves the menu at once.
    void RemoveJumpItem(const BarClick& click, const std::wstring& path)
    {
        const std::wstring id = click.AppId;
        com_ptr<IApplicationDestinations> destinations;
        com_ptr<IShellItem> item;
        HRESULT hr = CoCreateInstance(CLSID_ApplicationDestinations, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(destinations.put()));
        if (SUCCEEDED(hr)) hr = destinations->SetAppID(id.c_str());
        if (SUCCEEDED(hr) && FAILED(SHCreateItemFromParsingName(path.c_str(), nullptr, IID_PPV_ARGS(item.put())))) // a file that is gone: by its path alone
            if (PIDLIST_ABSOLUTE pidl = SHSimpleIDListFromPath(path.c_str())) { SHCreateItemFromIDList(pidl, IID_PPV_ARGS(item.put())); CoTaskMemFree(pidl); }
        if (SUCCEEDED(hr)) hr = item ? destinations->RemoveDestination(item.get()) : E_FAIL;
        Log(L"taskbar menu: removed an item from " + id + L"'s list: 0x" + [&] { wchar_t h[12]; swprintf_s(h, L"%08lx", static_cast<unsigned long>(hr)); return std::wstring(h); }());
        if (auto it = g_jumps.find(id); it != g_jumps.end())
            std::erase_if(it->second.Menu.Listed, [&](const JumpEntry& e) { return JumpPath(e.Path) == path; });
        ShowBarMenu(click);
    }

    /// A right click (or the menu key) on a row of the taskbar menu: an item of a list gets its own two rows.
    void ItemMenu(int i)
    {
        if (!g_bar || i < 0 || i >= static_cast<int>(g_pop.Rows.size()) || !g_pop.Rows[i].Remove) return;
        const auto row = g_pop.Rows[i];
        BarShow(g_barClick, { { Text::JumpOpen(), false, false, row.Run, 0, row.Image }, { Text::JumpRemove(), false, false, row.Remove, 0xE738 } });
        g_pop.Focus = 0;
        TakeForeground(2);
    }

    /// WmBarIcons: the rows' icons that aren't made yet (file types, apps, tasks), after the menu is on screen.
    void MakeBarIcons()
    {
        if (!g_bar || !g_pop.Open) return;
        const int px = static_cast<int>(16 * g_scale + 0.5f);
        bool made = false;
        for (const auto& r : g_pop.Rows)
        {
            if (r.Image.empty() || g_icons.count(r.Image + L"|" + std::to_wstring(px))) continue;
            made = true;
            if (r.Image.rfind(L"type:", 0) != 0) { Icon(r.Image, px); continue; }
            SHFILEINFOW info{};
            const bool folder = r.Image == L"type:\\";
            com_ptr<ID2D1Bitmap> bitmap;
            if (SHGetFileInfoW(folder ? L"folder" : (L"file" + r.Image.substr(5)).c_str(), folder ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL, &info, sizeof info, SHGFI_USEFILEATTRIBUTES | SHGFI_ICON | SHGFI_SMALLICON) && info.hIcon)
            {
                com_ptr<IWICBitmap> wic;
                com_ptr<IWICFormatConverter> converter;
                if (g_wic && SUCCEEDED(g_wic->CreateBitmapFromHICON(info.hIcon, wic.put())) && SUCCEEDED(g_wic->CreateFormatConverter(converter.put()))
                    && SUCCEEDED(converter->Initialize(wic.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeMedianCut)))
                    g_rt->CreateBitmapFromWicBitmap(converter.get(), nullptr, bitmap.put());
                DestroyIcon(info.hIcon);
            }
            g_icons[r.Image + L"|" + std::to_wstring(px)] = bitmap;
        }
        if (made) RedrawNow();
    }

    /// WmBarMenu: the menu for the click in the slot, shown over its button.
    void OpenBar()
    {
        BarClick click;
        { std::lock_guard g(g_barLock); click = g_barSlot; g_barSlot = {}; }
        if (click.AppId[0]) ShowBarMenu(click);
    }

    std::map<std::wstring, int> g_taskbarPins; // by app id: BarPin.State as KosShell.dll last said (the row until its answer for a press)

    void TaskbarPinChange(const BarClick& click, bool pin)
    {
        { std::lock_guard g(g_barLock); g_pinAsk = { click.At, pin ? 1 : 2 }; }
        // Explorer's window of KosShell.dll's pin thread (Explorer's process, the taskbar's): it then asks the hook thread what to do.
        static const UINT ask = RegisterWindowMessageW(L"KosShell.Pin");
        DWORD shell = 0, pid = 0;
        GetWindowThreadProcessId(FindWindowW(L"Shell_TrayWnd", nullptr), &shell);
        const HWND pins = FindWindowExW(HWND_MESSAGE, nullptr, L"KosShell.Pin", nullptr);
        if (shell && pins && GetWindowThreadProcessId(pins, &pid) && pid == shell && PostMessageW(pins, ask, 0, 0)) return;
        Log(std::wstring(L"taskbar menu: no KosShell.dll to change the taskbar's pins for ") + click.AppId);
        BarShow(click, { { Text::TaskbarFailed(), false, true, nullptr } });
        TakeForeground(2);
    }

    /// WmBarPin: KosShell.dll's answer for the press of the menu on screen (another press's is dropped). After the press, the row
    /// changes in place if it isn't what the menu showed; after a change, a pin that didn't change brings the menu back saying so.
    void BarPinDone()
    {
        BarPin pin;
        { std::lock_guard g(g_barLock); pin = g_pinSlot; g_pinSlot = {}; }
        if (!pin.At || pin.At != g_barClick.At || pin.State < 0 || pin.State > 2) return;
        const std::wstring id = g_barClick.AppId;
        const auto known = g_taskbarPins.find(id);
        const int shown = known == g_taskbarPins.end() ? 0 : known->second;
        g_taskbarPins[id] = pin.State;
        if (pin.Result == 2)
        {
            Log(L"taskbar menu: the taskbar's pins didn't change for " + id);
            BarShow(g_barClick, { { Text::TaskbarFailed(), false, true, nullptr } });
            TakeForeground(2);
        }
        else if (pin.Result == 0 && pin.State != shown && g_barWhole && IsWindowVisible(g_menu)) ShowBarMenu(g_barClick, true);
    }

    /// again: the same menu, its rows made again in place (no animation, no new foreground, no time logged).
    void ShowBarMenu(const BarClick& click, bool again)
    {
        if (!EnsureTarget()) { Log(L"taskbar menu: it can't be drawn"); return; }
        if (!again && IsWindowVisible(g_menu)) Hide(); // the Start menu, or this menu for another button
        ReadLanguage();
        LARGE_INTEGER from; QueryPerformanceCounter(&from);
        const std::wstring id = click.AppId;
        const auto windows = BarAppWindows(id);
        const float windowsMs = Since(from);
        // The windows' processes, each once, as "End task" sees them now.
        std::vector<EndTarget> targets;
        std::vector<EndRefusal> refusals;
        for (HWND w : windows)
        {
            const DWORD pid = WindowPid(w);
            if (!pid || std::any_of(targets.begin(), targets.end(), [pid](const EndTarget& t) { return t.Pid == pid; })) continue;
            unsigned long long created = 0;
            refusals.push_back(EndProcess(pid, created, false));
            targets.push_back({ pid, created });
        }
        // Pinning to KOS Start: the app as the Apps list has it (the taskbar's id is the list's own id of the app); one that isn't
        // there couldn't be shown as a pin, so it gets no row.
        LoadConfig();
        BarApp app{ id };
        const auto apps = Apps();
        for (const auto& a : *apps)
            if (CompareStringOrdinal(a.Id.c_str(), -1, id.c_str(), -1, TRUE) == CSTR_EQUAL) { app.Name = a.Name; app.Known = true; break; }
        app.Packaged = id.find(L'!') != std::wstring::npos;
        app.Explorer = CompareStringOrdinal(id.c_str(), -1, L"Microsoft.Windows.Explorer", -1, TRUE) == CSTR_EQUAL;
        app.Exe = AppExe(id, windows);
        if (app.Name.empty() && !app.Exe.empty()) // not in the Apps list: its program's description, else its file name
        {
            com_ptr<IShellItem2> item;
            wchar_t* description = nullptr;
            if (SUCCEEDED(SHCreateItemFromParsingName(app.Exe.c_str(), nullptr, IID_PPV_ARGS(item.put()))) && SUCCEEDED(item->GetString(PKEY_FileDescription, &description)) && description && *description) app.Name = description;
            CoTaskMemFree(description);
            if (app.Name.empty()) app.Name = Leaf(app.Exe).substr(0, Leaf(app.Exe).size() - 4);
        }
        const bool canOpen = app.Packaged || app.Explorer || !app.Exe.empty(); // an item opens only with this app: unknown, no lists

        std::vector<PopRow> rows;
        LARGE_INTEGER listsFrom; QueryPerformanceCounter(&listsFrom);
        const auto& jumps = JumpsFor(id);
        const float listsMs = Since(listsFrom);
        const auto item = [&](const JumpEntry& e, bool removable)
        {
            const auto path = JumpPath(e.Path);
            if (path.empty()) return;
            PopRow r{ Leaf(path), false, false, [app, path] { OpenJumpItem(app, path); }, 0, TypeKey(path) };
            if (removable) r.Remove = [click, path] { RemoveJumpItem(click, path); };
            rows.push_back(std::move(r));
        };
        const auto header = [&](const std::wstring& label) { PopRow h{ label, false, true }; h.Header = true; rows.push_back(std::move(h)); };
        const auto link = [&](const JumpLink& l)
        {
            if (l.Separator) { PopRow line{ L"", false, true }; line.Line = true; rows.push_back(std::move(line)); return; }
            const auto title = Resolve(l.Title);
            if (title.empty()) return;
            rows.push_back({ title, false, false, [file = jumps.Custom, l, id] { RunJumpLink(file, l, id); }, 0, !l.Icon.empty() ? l.Icon : l.Target });
        };
        if (canOpen && !jumps.Menu.Pinned.empty()) { header(Text::JumpPinned()); for (const auto& e : jumps.Menu.Pinned) item(e, false); }
        for (const auto& c : jumps.Menu.Custom) { header(Resolve(c.Name)); for (const auto& l : c.Links) link(l); }
        if (canOpen && !jumps.Menu.Listed.empty()) { header(jumps.Menu.Frequent ? Text::JumpFrequent() : Text::JumpRecent()); for (const auto& e : jumps.Menu.Listed) item(e, true); }
        if (!jumps.Menu.Tasks.empty()) { header(Text::JumpTasks()); for (const auto& t : jumps.Menu.Tasks) link(t); }
        while (!rows.empty() && rows.back().Header) rows.pop_back(); // a list whose items couldn't be shown

        const auto togglePin = [id, name = app.Name] { TogglePin(g_config, id, name); SaveConfig(); };
        const auto taskbar = g_taskbarPins.find(id);
        for (const int row : BarMenuRows(canOpen && !app.Name.empty(), !app.Explorer && RunAsAdminFor(id, app.Exe, KosFolder()), PinFor(g_config, id, app.Name, app.Known), taskbar == g_taskbarPins.end() ? 0 : taskbar->second, windows.size(), refusals))
            switch (row)
            {
            case static_cast<int>(BarHead::AppName):
                rows.push_back({ app.Name, false, false, [app]
                {
                    Launch([app]
                    {
                        if (app.Packaged)
                        {
                            com_ptr<IApplicationActivationManager> manager;
                            DWORD pid = 0;
                            if (FAILED(NewActivator(manager)) || FAILED(manager->ActivateApplication(app.Id.c_str(), nullptr, AO_NONE, &pid)))
                                Log(L"taskbar menu: " + app.Id + L" didn't start");
                        }
                        else if (app.Known) OpenParsingNow(app.Id, true);
                        else ShellExecuteW(nullptr, L"open", app.Exe.c_str(), nullptr, nullptr, SW_SHOWNORMAL);
                    });
                }, 0, app.Known || app.Packaged ? id : app.Exe });
                break;
            case static_cast<int>(BarHead::RunAdmin):
                rows.push_back({ Text::RunAdmin(), false, false, [app] { if (app.Known) OpenParsing(app.Id, true, true); else Launch([exe = app.Exe] { ShellExecuteW(nullptr, L"runas", exe.c_str(), nullptr, nullptr, SW_SHOWNORMAL); }); }, 0xE7EF });
                break;
            case static_cast<int>(BarRow::Pin): rows.push_back({ Text::Pin(), false, false, togglePin, PinIcon }); break;
            case static_cast<int>(BarRow::PinFull): rows.push_back({ Text::Pin(), false, true, nullptr, PinIcon }); break;
            case static_cast<int>(BarRow::Unpin): rows.push_back({ Text::Unpin(), false, false, togglePin, UnpinIcon }); break;
            case static_cast<int>(BarHead::TaskbarPin): rows.push_back({ Text::TaskbarPin(), false, false, [click] { TaskbarPinChange(click, true); }, PinIcon }); break;
            case static_cast<int>(BarHead::TaskbarUnpin): rows.push_back({ Text::TaskbarUnpin(), false, false, [click] { TaskbarPinChange(click, false); }, UnpinIcon }); break;
            case static_cast<int>(BarRow::Close): rows.push_back({ Text::BarClose(), false, false, [id, windows] { BarClose(id, windows); }, 0xE711 }); break;
            case static_cast<int>(BarRow::CloseAll):
            {
                wchar_t label[96];
                swprintf_s(label, Text::BarCloseAllFormat(), static_cast<int>(windows.size()));
                rows.push_back({ label, false, false, [id, windows] { BarClose(id, windows); }, 0xE711 });
                break;
            }
            case static_cast<int>(BarRow::EndTask):
            {
                std::vector<EndTarget> allowed; // the ones nothing refused: the others are left alone
                for (size_t i = 0; i < targets.size(); i++) if (refusals[i] == EndRefusal::None) allowed.push_back(targets[i]);
                rows.push_back({ Text::BarEndTask(), false, false, [click, allowed] { BarEnd(click, allowed); }, 0xE733 });
                break;
            }
            case static_cast<int>(BarRow::EndDenied): rows.push_back({ Text::BarEndDenied(), false, true, nullptr }); break;
            }
        if (rows.empty()) { Log(L"taskbar menu: nothing to show for " + id); return; }
        if (again)
        {
            g_pop.Rows = std::move(rows);
            g_pop.Focus = -1;
            g_hover = -1;
            PlaceMenu();
            Paint();
            PostMessageW(g_menu, WmBarIcons, 0, 0);
            return;
        }
        BarShow(click, std::move(rows));
        g_barWhole = true;
        LARGE_INTEGER now; QueryPerformanceCounter(&now);
        if (!TakeForeground(2)) Log(L"taskbar menu: it didn't get the foreground");
        PostMessageW(g_menu, WmBarIcons, 0, 0); // the icons after the menu is on screen
        // Always logged (one line per right click): the click in Explorer to the menu on screen.
        wchar_t line[200];
        swprintf_s(line, L": %.1f ms from the click to the menu shown (%d windows, found in %.1f ms; lists in %.1f ms, %d rows)", (now.QuadPart - click.At) * 1000.0 / g_freq.QuadPart,
            static_cast<int>(windows.size()), windowsMs, listsMs, static_cast<int>(g_pop.Rows.size()));
        Log(L"perf: taskbar menu for " + id + line);
    }

    /// admin (Ctrl+Shift+Enter): an app or a command is started as administrator.
    void Activate(int index, bool right, bool admin = false)
    {
        if (index < 0 || index >= static_cast<int>(g_hits.size())) return;
        const Hit h = g_hits[index];
        if (right) { ContextMenu(index, nullptr); return; }
        switch (h.What)
        {
        case Act::Pin: Hide(); if (IsGamePin(g_pins[h.Arg].Id)) PlayGame(g_pins[h.Arg].Id); else OpenParsing(g_pins[h.Arg].Id, true, admin); break;
        case Act::AllApp: { const auto apps = Apps(); if (h.Arg < static_cast<int>(apps->size())) { Hide(); OpenParsing((*apps)[h.Arg].Id, true, admin); } break; }
        case Act::Result:
        {
            const auto r = g_results[h.Arg];
            Hide();
            if (r.What == Kind::App) OpenParsing(r.Target, true, admin);
            else if (r.What == Kind::Command) RunCommand(r.Target, r.Arguments, admin);
            else if (r.What == Kind::Game) PlayGame(r.Target); // never elevated, even with Ctrl+Shift+Enter
            else if (r.What == Kind::Setting) OpenUri(r.Target);
            else OpenParsing(r.Target, false);
            break;
        }
        case Act::Folder: if (!g_folders[h.Arg].Path.empty()) { Hide(); OpenParsing(g_folders[h.Arg].Path, false); } break;
        case Act::AddFolder: PickFolder(); break;
        case Act::Recent: Hide(); OpenParsing(g_recent[h.Arg].Path, false); break;
        case Act::Quick: QuickClick(g_quick[h.Arg].Id); if (g_quick[h.Arg].Id == L"kos" || g_quick[h.Arg].Locked) Hide(); else { g_quick[h.Arg] = Quick(g_quick[h.Arg].Id); Redraw(); } break;
        case Act::PowerMenu: PowerShow(!g_powerOpen); break;
        case Act::PowerDo: Hide(); Power(h.Arg); break;
        case Act::AllApps: g_allApps = true; g_scroll = 0; Redraw(); break;
        case Act::Back: g_allApps = false; Redraw(); break;
        case Act::KosState: Hide(); OpenToolbox(L"--page kos-state"); break;
        case Act::RecentOn: Hide(); OpenToolbox(L"--item recent-files"); break;
        case Act::IndexOn: Hide(); OpenToolbox(L"--item windows-search"); break;
        case Act::Clear: g_query.clear(); Rebuild(); Redraw(); break;
        case Act::Search: g_focusAt = {}; CaretRestart(); Invalidate(); break;
        default: break;
        }
    }

    int HitAt(POINT p)
    {
        const float x = p.x / g_scale - Margin, y = p.y / g_scale - Margin - g_padTop;
        for (int i = static_cast<int>(g_hits.size()) - 1; i >= 0; i--)
            if (x >= g_hits[i].R.left && x < g_hits[i].R.right && y >= g_hits[i].R.top && y < g_hits[i].R.bottom) return i;
        return -1;
    }

    void Tip(int index)
    {
        static int shown = -2;
        if (index == shown) return;
        shown = index;
        TOOLINFOW ti{ sizeof ti, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_menu, reinterpret_cast<UINT_PTR>(g_menu) };
        if (index < 0 || g_hits[index].Tip.empty()) { SendMessageW(g_tip, TTM_TRACKACTIVATE, FALSE, reinterpret_cast<LPARAM>(&ti)); return; }
        ti.lpszText = const_cast<wchar_t*>(g_hits[index].Tip.c_str());
        SendMessageW(g_tip, TTM_UPDATETIPTEXTW, 0, reinterpret_cast<LPARAM>(&ti));
        POINT pt{ static_cast<LONG>((g_hits[index].R.left + Margin) * g_scale), static_cast<LONG>((g_hits[index].R.top + Margin + g_padTop) * g_scale) - 28 };
        ClientToScreen(g_menu, &pt);
        SendMessageW(g_tip, TTM_TRACKPOSITION, 0, MAKELPARAM(pt.x, pt.y));
        SendMessageW(g_tip, TTM_TRACKACTIVATE, TRUE, reinterpret_cast<LPARAM>(&ti));
    }

    /// The arrow keys without a search: focus to the nearest part that way (StartCore's NextFocus); the first time, the first pin (in
    /// All apps, the first row shown). In
    /// All apps, up and down walk the whole list and scroll it.
    void MoveFocus(int dir)
    {
        if (g_allApps && g_focusAt.What == Act::AllApp && (dir == 1 || dir == 3))
        {
            const int i = g_focusAt.Arg + (dir == 3 ? 1 : -1);
            if (i >= 0 && i < static_cast<int>(Apps()->size()))
            {
                const float rowH = 40, height = g_config.Layout == LayoutKind::B5c ? 360.0f : 380.0f; // DrawAllApps' rows and Layout's heights
                g_focusAt.Arg = i;
                g_scroll = std::clamp(g_scroll, (i + 1) * rowH - height, i * rowH);
                Invalidate();
                return;
            }
        }
        std::vector<Box> parts;
        int from = -1, first = -1;
        for (int i = 0; i < static_cast<int>(g_hits.size()); i++)
        {
            const auto& r = g_hits[i].R;
            parts.push_back({ r.left, r.top, r.right, r.bottom });
            if (Target{ g_hits[i].What, g_hits[i].Arg } == g_focusAt) from = i;
            if (first < 0 && (g_hits[i].What == Act::Pin || g_hits[i].What == Act::AllApp)) first = i;
        }
        const int next = from < 0 && first >= 0 ? first : NextFocus(parts, from, dir);
        if (next < 0) return;
        if (!(g_focusAt == Target{ g_hits[next].What, g_hits[next].Arg })) HoverMoved();
        g_focusAt = { g_hits[next].What, g_hits[next].Arg };
        g_hoverAt = {};
        Invalidate();
    }

    /// The caret shows at once after a key or a click, then blinks at Windows' rate (not at all when the user turned blinking off).
    void CaretRestart()
    {
        g_caretOn = true;
        const UINT blink = GetCaretBlinkTime();
        if (blink && blink != INFINITE) SetTimer(g_menu, CaretTimer, blink, nullptr); else KillTimer(g_menu, CaretTimer);
    }

    void Typed()
    {
        CaretRestart();
        g_selected = 0; g_allApps = false; g_focusAt = {}; g_pop = {};
        PowerShow(false); // the search gets its place back
        AskFiles();
        LoadGames(); // once per opening: the file's time, and the file only when it changed
        Rebuild();
        Redraw();
    }

    LRESULT CALLBACK MenuProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l)
    {
        switch (msg)
        {
        case WmShow:
            if (w == 3) { if (IsWindowVisible(hwnd)) ReadStatesAsync(g_config.Quick); return 0; }
#ifdef KOS_START_PROBE
            if (g_testStall && w != 3) { Log(L"test: stalling 1500 ms"); Sleep(1500); }
#endif
            if (w != 1 && w != 2 && w != 4 && w != 5 && w != 6 && w != 7) return 0; // 1: the Windows key, 2: the Start button, 4: the tray's button, 5: Win+A, 6: the clock, 7: Win+N (all through the hook thread's claim)
            {
                int pending = Pending;
                if (!g_claim.compare_exchange_strong(pending, Taken)) return 0; // too late: the hook thread opened Windows' menu
            }
            if (w > 5) { CalendarToggle(w == 7, static_cast<LONGLONG>(l)); return 0; }
            if (w > 2) { PanelToggle(w == 5, static_cast<LONGLONG>(l)); return 0; } // l: when it was pressed (the log's time only)
            if (IsWindowVisible(hwnd)) { Hide(); return 0; }
            if (w == 2 && GetTickCount64() - g_hiddenAt <= 300) return 0; // the click that closed it by taking the focus away isn't a reopen
            if (!Open(w)) WindowsStart();
            return 0;
        case WmMenuFrame:
            g_menuPacer.Taken();
            if (g_menuPacer.On) MenuFrame();
            return 0;
        case WmGhostFrame: g_ghostPacer.Taken(); if (g_ghostPacer.On) GhostStep(); return 0;
        case WmBarMenu: OpenBar(); return 0; // carries nothing: the click is in the hook thread's slot
        case WmBarIcons: MakeBarIcons(); return 0;
        case WmBarPin: BarPinDone(); return 0; // carries nothing: the answer is in the hook thread's slot
        case WmFilesDone:
            if (static_cast<unsigned>(w) == g_searchAsked && IsWindowVisible(hwnd))
            {
                { std::lock_guard g(g_searchLock); g_files = g_searchFiles; g_filesFor = g_searchDone; }
                Rebuild(); Redraw();
            }
            return 0;
        case WmAppsDone:
            if (!IsWindowVisible(hwnd) && !g_warm)
            {
                // Once, before the first press: everything an open needs (the pins' icons, the fonts, the states) is loaded, drawn hidden.
                g_warm = true;
                g_panelScale = GetDpiForWindow(g_panel) / 96.0f;
                if (EnsureTarget()) KosIcon(); // read now, not at a click
                LARGE_INTEGER from; QueryPerformanceCounter(&from);
                Refresh();
                PlaceMenu();
                Paint();
                if (g_perf) Log(L"perf: apps listed, hidden draw with the pins' icons " + std::to_wstring(static_cast<int>(Since(from))) + L" ms");
                return 0;
            }
            if (IsWindowVisible(hwnd))
            {
                const auto apps = Apps();
                g_pins.clear();
                for (auto& p : g_config.Pins) if (auto a = ResolvePin(p, *apps); !a.Id.empty()) g_pins.push_back(a);
                Rebuild();
                Redraw();
            }
            return 0;
        case WmStatesDone:
        {
            std::unique_ptr<States> st;
            { std::lock_guard g(g_statesLock); st = std::move(g_statesSlot); }
            if (!st) return 0;
            if (st->Quick.size() == g_quick.size()) g_quick = st->Quick; // else the config changed meanwhile: the next read brings them
            g_indexOn = st->IndexOn;
            g_kosText = st->KosText; g_kosWarn = st->KosWarn;
            if (IsWindowVisible(hwnd)) { if (!g_query.empty()) Rebuild(); Redraw(); }
            return 0;
        }
        case WM_WTSSESSION_CHANGE:
            if (w == WTS_SESSION_UNLOCK || w == WTS_SESSION_LOGON) PostThreadMessageW(g_hookThread, HookReinstall, 1, 0); // 1: forget a Win held across the lock
            return 0;
        case WM_ACTIVATE:
            if (LOWORD(w) == WA_INACTIVE) Hide();
            return 0;
        case WmPaintNow:
            g_paintPosted = false;
            if (!IsWindowVisible(hwnd)) return 0;
            Paint();
            if (g_focusAt.What == Act::None) // a scroll or another view moved the parts: hover what is under the mouse now
            {
                POINT p;
                int hit = GetCursorPos(&p) && WindowFromPoint(p) == hwnd && ScreenToClient(hwnd, &p) ? HitAt(p) : -1;
                if (g_pop.Open && hit >= 0 && g_hits[hit].What != Act::PopRow) hit = -1;
                const Target t = hit >= 0 ? Target{ g_hits[hit].What, g_hits[hit].Arg } : Target{};
                if (!(t == g_hoverAt)) { g_hover = hit; g_hoverAt = t; Tip(hit); if (hit >= 0) HoverMoved(); Invalidate(); }
            }
            return 0;
        case WmFolderPicked:
        {
            // The message carries nothing (another program can post it too): the folder comes from the picker's own slot, taken once.
            std::wstring picked;
            { std::lock_guard lock(g_pickedLock); picked.swap(g_picked); }
            if (picked.empty()) return 0;
            if (!AddFolder(g_config, picked)) { Log(L"folder not added (already there, not on a local drive, or 12 already): " + picked); return 0; }
            SaveConfig();
            if (!IsWindowVisible(hwnd)) Open(0);
            return 0;
        }
        case WmLog:
        {
            std::vector<std::wstring> lines;
            { std::lock_guard g(g_logLock); lines.swap(g_logQueue); }
            for (const auto& line : lines) WriteLogLine(line);
            return 0;
        }
        case WM_PAINT:
        {
            PAINTSTRUCT ps;
            BeginPaint(hwnd, &ps);
            Paint();
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_MOUSEMOVE:
        {
            int hit = HitAt({ GET_X_LPARAM(l), GET_Y_LPARAM(l) });
            if (g_pop.Open && hit >= 0 && g_hits[hit].What != Act::PopRow) hit = -1; // only the open right-click menu answers the mouse
            if (hit != g_hover)
            {
                g_hover = hit;
                g_hoverAt = hit >= 0 ? Target{ g_hits[hit].What, g_hits[hit].Arg } : Target{};
                if (hit >= 0) g_focusAt = {}; // the mouse took over: one highlight at a time
                if (hit >= 0 && g_hits[hit].What == Act::Result) g_selected = g_hits[hit].Arg;
                if (hit >= 0) HoverMoved();
                Invalidate(); Tip(hit);
            }
            TRACKMOUSEEVENT t{ sizeof t, TME_LEAVE, hwnd };
            TrackMouseEvent(&t);
            return 0;
        }
        case WM_MOUSELEAVE:
            g_hover = -1; g_hoverAt = {}; Tip(-1); Invalidate(); return 0;
        case WM_LBUTTONUP: case WM_RBUTTONUP:
        {
            const int hit = HitAt({ GET_X_LPARAM(l), GET_Y_LPARAM(l) });
            if (g_pop.Open) // a row runs; a click anywhere else only closes the right-click menu
            {
                if (hit >= 0 && g_hits[hit].What == Act::PopRow) { if (msg == WM_LBUTTONUP) RunPopRow(g_hits[hit].Arg); else ItemMenu(g_hits[hit].Arg); }
                else ClosePopup();
                return 0;
            }
            if (msg == WM_RBUTTONUP && hit >= 0)
            {
                const D2D1_POINT_2F at{ GET_X_LPARAM(l) / g_scale - Margin, GET_Y_LPARAM(l) / g_scale - Margin - g_padTop };
                ContextMenu(hit, &at);
            }
            else Activate(hit, false);
            return 0;
        }
        case WM_MOUSEWHEEL:
        {
            POINT p{ GET_X_LPARAM(l), GET_Y_LPARAM(l) };
            ScreenToClient(hwnd, &p);
            const int hit = HitAt(p);
            ClosePopup();
            if (g_allApps) { g_scroll -= GET_WHEEL_DELTA_WPARAM(w) / 120.0f * 80; Invalidate(); }
            else if (hit >= 0 && g_hits[hit].What == Act::Quick && g_quick[g_hits[hit].Arg].Id == L"volume")
                if (auto v = Speakers()) { float level = 0; v->GetMasterVolumeLevelScalar(&level); v->SetMasterVolumeLevelScalar(std::clamp(level + GET_WHEEL_DELTA_WPARAM(w) / 120.0f * 0.02f, 0.0f, 1.0f), nullptr); g_quick[g_hits[hit].Arg] = Quick(L"volume"); Invalidate(); }
            return 0;
        }
        case WM_TIMER:
            if (w == CaretTimer) { g_caretOn = !g_caretOn; if (!g_pop.Open && (g_focusAt.What == Act::None || g_focusAt.What == Act::Search)) Invalidate(); }
            else if (w == ThumbTimer) { if (g_bar && GetForegroundWindow() == hwnd) HideThumbnail(); } // only while the menu is in front: never Alt+Tab's window
            return 0;
        case WM_CHAR:
            if (g_pop.Open) return 0; // its keys were handled at WM_KEYDOWN
            if (SearchEdit(g_query, g_queryAll, w == 1 ? SearchKey::SelectAll : SearchKey::Char, static_cast<wchar_t>(w))) Typed(); // 1: Ctrl+A
            else if (w == 1) Invalidate();
            return 0;
        case WM_SYSKEYDOWN: // F10 comes as a system key
            if (w != VK_F10) break;
            [[fallthrough]];
        case WM_KEYDOWN:
            if (g_pop.Open)
            {
                if (w == VK_ESCAPE) ClosePopup();
                else if (w == VK_UP || w == VK_DOWN) PopFocus(w == VK_UP ? -1 : 1);
                else if (w == VK_RETURN || w == VK_SPACE) RunPopRow(g_pop.Focus);
                else if (w == VK_DELETE && g_pop.Focus >= 0 && g_pop.Focus < static_cast<int>(g_pop.Rows.size()) && g_pop.Rows[g_pop.Focus].Remove)
                {
                    const auto remove = g_pop.Rows[g_pop.Focus].Remove;
                    remove();
                }
                else if (w == VK_APPS || (w == VK_F10 && GetKeyState(VK_SHIFT) < 0)) ItemMenu(g_pop.Focus);
                return 0; // any other key does nothing while it is open
            }
            if (w == VK_APPS || (w == VK_F10 && GetKeyState(VK_SHIFT) < 0)) // the menu key: the right-click menu of the focused part
            {
                const Target t = !g_query.empty() ? Target{ Act::Result, g_selected } : g_focusAt;
                for (int i = 0; i < static_cast<int>(g_hits.size()); i++) if (g_hits[i].What == t.What && g_hits[i].Arg == t.Arg) { ContextMenu(i, nullptr); break; }
                return 0;
            }
            switch (w)
            {
            case VK_ESCAPE:
                if (g_powerOpen) PowerShow(false);
                else if (!g_query.empty()) { g_query.clear(); Typed(); }
                else if (g_allApps) { g_allApps = false; Redraw(); }
                else Hide();
                return 0;
            case VK_BACK: case VK_DELETE:
                if (SearchEdit(g_query, g_queryAll, w == VK_DELETE ? SearchKey::Delete : GetKeyState(VK_CONTROL) & 0x8000 ? SearchKey::WordBack : SearchKey::Back)) Typed();
                return 0;
            case VK_LEFT: case VK_UP: case VK_RIGHT: case VK_DOWN:
                SearchEdit(g_query, g_queryAll, SearchKey::Other);
                if (!g_query.empty()) // searching: up and down go through the results (the selected one is what Enter opens)
                {
                    if (w == VK_DOWN && !g_results.empty()) g_selected = std::min(g_selected + 1, static_cast<int>(g_results.size()) - 1);
                    if (w == VK_UP && !g_results.empty()) g_selected = std::max(g_selected - 1, 0);
                    Invalidate();
                }
                else MoveFocus(w == VK_LEFT ? 0 : w == VK_UP ? 1 : w == VK_RIGHT ? 2 : 3);
                return 0;
            case VK_RETURN:
            {
                const Target t = !g_query.empty() ? Target{ Act::Result, g_selected } : g_focusAt;
                for (int i = 0; i < static_cast<int>(g_hits.size()); i++) if (g_hits[i].What == t.What && g_hits[i].Arg == t.Arg) { Activate(i, false, GetKeyState(VK_CONTROL) < 0 && GetKeyState(VK_SHIFT) < 0); break; }
                return 0;
            }
            }
            break;
        case WM_DPICHANGED: if (IsWindowVisible(hwnd)) Redraw(); return 0;
        case WM_DESTROY: PostQuitMessage(0); return 0; // KOS Engine closes it (WM_CLOSE) when another Start menu is chosen
        case WM_SETTINGCHANGE: if (IsWindowVisible(hwnd)) Redraw(); return 0;
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    // ---------- the Windows key and Ctrl+Esc ----------
    // StartCore's WinKeyStep decides. The Windows key comes from raw input (RIDEV_INPUTSINK on the hook thread's window): KOS sets
    // LowLevelHooksTimeout to 1 ms and Windows silently drops a low-level hook that misses it (seen in the VM even right after
    // installing one again), while raw input has no timeout and nothing to drop. It is never swallowed: at Win down (with the menu
    // there) the hook thread sends a mask key, so Windows won't open its own menu on the up; a Win up with nothing in between is handed
    // to the menu, which must claim it within ClaimMs, or the hook thread opens Windows' Start menu (a Win tap). Only Ctrl+Esc needs a
    // low-level keyboard hook (its Esc must be swallowed, which raw input can't do); that hook only posts to its own thread, and when
    // raw input sees a key and the hook wasn't called (StartCore's HookWatch), the hook is installed again (a Ctrl+Esc it missed went
    // to Windows' Start: it fails open). Closing the menu and an unlock install it again as well. Windows doesn't call the hook while
    // the menu (this process) is in front, so there Ctrl+Esc is Windows' own, and a Win+ shortcut pressed there closes the menu.
    WinKeys g_keys;    // the Windows key, from raw input (the hook thread's only)
    WinKeys g_escKeys; // Ctrl+Esc, from the hook (the hook thread's only)
    HookWatch g_watch; // the hook thread's only
    std::atomic<bool> g_maskSent;
    const WORD MaskKey = 0xE8; // unassigned
    HHOOK g_keyboard, g_mouse;

    // Win+A is a hotkey of KosStart.exe's own (RegisterHotKey): Windows' ShellHost.exe, which shows Windows' quick settings, takes it
    // when it starts, and a hotkey has one owner. So when it is taken, that process is ended once (Windows starts it again at once) and
    // KosStart.exe takes it first; Win+A then never reaches Windows', whatever window is in front and whatever happens to a hook.
    const int PanelHotkey = 1;
    /// Ends this session's ShellHost.exe (the one in System32); Windows starts it again by itself.
    bool EndShellHost()
    {
        wchar_t system[MAX_PATH];
        if (!GetSystemDirectoryW(system, MAX_PATH)) return false;
        const auto wanted = std::wstring(system) + L"\\ShellHost.exe";
        DWORD pids[4096], bytes = 0, mine = 0;
        ProcessIdToSessionId(GetCurrentProcessId(), &mine);
        if (!K32EnumProcesses(pids, sizeof pids, &bytes)) return false;
        bool ended = false;
        for (DWORD i = 0; i < bytes / sizeof(DWORD); i++)
        {
            DWORD session = 0;
            const auto process = pids[i] && ProcessIdToSessionId(pids[i], &session) && session == mine ? OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE, FALSE, pids[i]) : nullptr;
            if (!process) continue;
            wchar_t path[MAX_PATH]; DWORD size = MAX_PATH;
            if (QueryFullProcessImageNameW(process, 0, path, &size) && _wcsicmp(path, wanted.c_str()) == 0) ended |= TerminateProcess(process, 0) != FALSE;
            CloseHandle(process);
        }
        return ended;
    }
    /// The hook thread's. Without the hotkey Win+A opens Windows' quick settings, and the panel takes their place (ForegroundChanged).
    std::atomic<bool> g_panelHotkey; // it is ours
    void TakePanelHotkey(HWND window)
    {
        const auto take = [window] { return g_panelHotkey = RegisterHotKey(window, PanelHotkey, MOD_WIN | MOD_NOREPEAT, 'A') != FALSE; };
        if (take()) return;
        const bool ended = EndShellHost();
        for (int i = 0; ended && i < 100; i++, Sleep(5)) if (take()) return;
        Log(L"Win+A stays Windows' (" + std::to_wstring(GetLastError()) + (ended ? L")" : L"; no ShellHost.exe to end)"));
    }

    bool g_notesHeld; // Win+N's N is down (the hook thread's); its release isn't seen once the list is in front
    bool MenuThere() { return g_menu && !IsHungAppWindow(g_menu); }

    /// Acts on WinKeyStep's answer (from the hook or raw input); true: the key is swallowed (only a taken Ctrl+Esc's Esc).
    bool KeyStepDone(KeyAction action, bool wasDown)
    {
        switch (action)
        {
        case KeyAction::SendMask: g_maskSent = false; PostThreadMessageW(g_hookThread, HookMask, 0, 0); break;
        // Ctrl+Esc: an injected key of our own first, so the menu may take the foreground (as the mask does for the Windows key).
        case KeyAction::OpenSwallow: PostThreadMessageW(g_hookThread, HookMask, 1, 0); [[fallthrough]];
        case KeyAction::Open: QueryPerformanceCounter(&g_keyAt); PostThreadMessageW(g_hookThread, HookOpen, 0, 0); break;
        default: break;
        }
        if (g_keys.Down && !wasDown) g_winDownAt = GetTickCount64();
        if (g_keys.Down != wasDown) g_notesHeld = false; // Win again: another press, whatever became of the last N's release
        if (g_keys.Down != wasDown) PostThreadMessageW(g_hookThread, g_keys.Down ? HookMouseOn : HookMouseOff, 0, 0);
        return action == KeyAction::OpenSwallow || action == KeyAction::Swallow;
    }

    /// Win+N opens KOS's notifications: Explorer holds it as a hotkey of its own, so it is taken here, before Windows sees it. A hook Windows
    /// dropped, or a menu's thread that is hung: Windows' own open. True: swallowed.
    bool NotesKey(bool down, bool own)
    {
        if (!down) { g_notesHeld = false; return false; }
        if (own || !g_keys.Down || GetAsyncKeyState(VK_CONTROL) < 0 || GetAsyncKeyState(VK_SHIFT) < 0 || GetAsyncKeyState(VK_MENU) < 0 || !MenuThere()) return false;
        if (!g_notesHeld) // not again while it repeats
        {
            LARGE_INTEGER now; QueryPerformanceCounter(&now);
            PostThreadMessageW(g_hookThread, HookOpen, 7, static_cast<LPARAM>(now.QuadPart));
        }
        return g_notesHeld = true;
    }

    /// Esc for Ctrl+Esc; Win+N (above); any other key only marks a held Windows key as a shortcut (Windows takes the keys of its Win+ shortcuts, such as
    /// Win+E, before raw input sees them) and goes straight on.
    LRESULT CALLBACK KeyHook(int code, WPARAM w, LPARAM l)
    {
        if (code == HC_ACTION) HookSaw(g_watch, GetTickCount64());
        if (code == HC_ACTION && reinterpret_cast<KBDLLHOOKSTRUCT*>(l)->vkCode != VK_ESCAPE)
        {
            const auto k = reinterpret_cast<KBDLLHOOKSTRUCT*>(l);
            if (g_keys.Down && (w == WM_KEYDOWN || w == WM_SYSKEYDOWN) && !OwnKey((k->flags & LLKHF_INJECTED) != 0, k->dwExtraInfo) && k->vkCode != VK_LWIN && k->vkCode != VK_RWIN)
                g_keys.Other = true;
            if (k->vkCode == 'N' && NotesKey(w == WM_KEYDOWN || w == WM_SYSKEYDOWN, OwnKey((k->flags & LLKHF_INJECTED) != 0, k->dwExtraInfo))) return 1;
        }
        else if (code == HC_ACTION)
        {
            const auto k = reinterpret_cast<KBDLLHOOKSTRUCT*>(l);
            const bool down = w == WM_KEYDOWN || w == WM_SYSKEYDOWN, injected = OwnKey((k->flags & LLKHF_INJECTED) != 0, k->dwExtraInfo);
            // The modifiers as the system has them: tracking them from events would keep a Ctrl whose up went to the secure desktop or
            // an elevated window, and a plain Esc would then open the menu. Win held (from raw input): a shortcut, not Ctrl+Esc.
            const unsigned held = down && !injected
                ? (GetAsyncKeyState(VK_CONTROL) < 0 ? 1u : 0u) | (GetAsyncKeyState(VK_SHIFT) < 0 ? 2u : 0u) | (GetAsyncKeyState(VK_MENU) < 0 ? 4u : 0u) : 0u;
            g_escKeys.Down = g_keys.Down;
            const auto action = WinKeyStep(g_escKeys, VK_ESCAPE, down, injected, down && MenuThere(), g_maskSent, held);
#ifdef KOS_START_PROBE
            PostThreadMessageW(g_hookThread, HookLogKey, VK_ESCAPE | (down ? 0x10000 : 0) | (injected ? 0x20000 : 0), static_cast<LPARAM>(action));
#endif
            if (KeyStepDone(action, g_keys.Down)) return 1; // swallowed: raw input never sees it
        }
        return CallNextHookEx(nullptr, code, w, l);
    }

    /// Installed only while the Windows key is held (a click then makes it a shortcut): no mouse hook the rest of the time.
    LRESULT CALLBACK MouseHook(int code, WPARAM w, LPARAM l)
    {
        if (code == HC_ACTION && (w == WM_LBUTTONDOWN || w == WM_RBUTTONDOWN || w == WM_MBUTTONDOWN || w == WM_XBUTTONDOWN || w == WM_MOUSEWHEEL))
            WinKeyStep(g_keys, 0, true, false, false, false);
        return CallNextHookEx(nullptr, code, w, l);
    }

    void Unhook(HHOOK& hook) { if (hook) UnhookWindowsHookEx(hook); hook = nullptr; }

    void InstallKeyHook()
    {
        Unhook(g_keyboard);
#ifdef KOS_START_PROBE
        if (g_testNoHook || g_testBar) return;
#endif
        g_keyboard = SetWindowsHookExW(WH_KEYBOARD_LL, KeyHook, GetModuleHandleW(nullptr), 0);
        if (!g_keyboard) Log(L"keyboard hook failed: " + std::to_wstring(GetLastError()));
#ifdef KOS_START_PROBE
        if (g_testDropHook && g_keyboard) { g_testDropHook = false; UnhookWindowsHookEx(g_keyboard); Log(L"test: the hook was removed behind KosStart's back"); }
#endif
    }

    /// The hook thread's message-only window: KosShell.dll posts the Start button's click here (KosStart.Toggle), never to the menu's
    /// thread, so a click gets the same claim as the Windows key (a menu that doesn't take it in time hands over to Windows' Start).
    LRESULT CALLBACK ClaimProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l)
    {
#ifdef KOS_START_PROBE
        if (msg == g_toggle && w == 5) { PostThreadMessageW(g_hookThread, HookOpen, 7, 0); return 1; } // the test copy has no keyboard: Win+N
#endif
        if (msg == g_toggle) { PostThreadMessageW(g_hookThread, HookOpen, w == 3 ? 4 : w == 4 ? 6 : 2, w == 3 || w == 4 ? l : 0); return 1; } // 3: the tray's network/volume/battery button, 4: the clock
        if (msg == WM_HOTKEY && w == PanelHotkey)
        {
            if (g_keys.Down) g_keys.Other = true; // its Win isn't a tap (Windows shows a hotkey's key to nobody else)
            LARGE_INTEGER now; QueryPerformanceCounter(&now);
            PostThreadMessageW(g_hookThread, HookOpen, 5, static_cast<LPARAM>(now.QuadPart));
            return 0;
        }
        if (msg == WM_COPYDATA)
        {
            if (const auto offer = reinterpret_cast<const COPYDATASTRUCT*>(l); offer && (offer->dwData == PhonePipeTag || offer->dwData == NoticePipeTag)) return (offer->dwData == PhonePipeTag ? PhoneOffered(*offer) : NoticesOffered(*offer)) ? 1 : 0;
            // A right click on a taskbar app's button, from KosShell.dll: Explorer waits for this answer, so the click is only copied
            // for the menu's thread. 0 (Windows' own menu opens) when it isn't one, or the menu can't show it.
            const auto data = reinterpret_cast<const COPYDATASTRUCT*>(l);
            // KosShell.dll's pin thread (BarClick.h): what the pin row of its press is to do (once), and its answers.
            if (data && data->dwData == BarAskTag && data->cbData == sizeof(long long) && data->lpData)
            {
                long long at;
                memcpy(&at, data->lpData, sizeof at);
                std::lock_guard g(g_barLock);
                const int change = at && g_pinAsk.At == at ? g_pinAsk.Change : 0;
                g_pinAsk = {};
                return change;
            }
            if (data && data->dwData == BarPinTag && data->cbData == sizeof(BarPin) && data->lpData)
            {
                { std::lock_guard g(g_barLock); memcpy(&g_pinSlot, data->lpData, sizeof g_pinSlot); }
                return PostMessageW(g_menu, WmBarPin, 0, 0) ? 1 : 0;
            }
            if (!data || data->dwData != BarClickTag || data->cbData != sizeof(BarClick) || !data->lpData || !g_barReady || !MenuThere()) return 0;
            BarClick click;
            memcpy(&click, data->lpData, sizeof click);
            click.AppId[std::size(click.AppId) - 1] = 0;
            if (!click.AppId[0]) return 0;
            { std::lock_guard g(g_barLock); g_barSlot = click; }
            return PostMessageW(g_menu, WmBarMenu, 0, 0) ? 1 : 0;
        }
        if (msg == WM_INPUT) // every key, physical or injected by another program (hDevice 0): the Windows key's steps, and the hook's watchdog
        {
            RAWINPUT r{};
            UINT size = sizeof r;
            if (GetRawInputData(reinterpret_cast<HRAWINPUT>(l), RID_INPUT, &r, &size, sizeof(RAWINPUTHEADER)) != static_cast<UINT>(-1)
                && r.header.dwType == RIM_TYPEKEYBOARD && r.data.keyboard.VKey != 0 && r.data.keyboard.VKey != 0xFF) // 0xFF: part of an escaped sequence
            {
                const unsigned vk = r.data.keyboard.VKey;
                const bool down = !(r.data.keyboard.Flags & RI_KEY_BREAK), win = vk == VK_LWIN || vk == VK_RWIN, wasDown = g_keys.Down;
                const bool own = OwnKey(!r.header.hDevice, r.data.keyboard.ExtraInformation); // our mask key or Win tap: passes
                const auto action = WinKeyStep(g_keys, vk, down, own, win && down && MenuThere(), g_maskSent); // Ctrl+Esc never from here
#ifdef KOS_START_PROBE
                if (win || wasDown) Log(L"raw key " + std::to_wstring(vk) + (down ? L" down" : L" up") + L" action " + std::to_wstring(static_cast<int>(action)) + L" mask sent " + std::to_wstring(g_maskSent.load()));
#endif
                KeyStepDone(action, wasDown);
                // Windows doesn't call this process's low-level hook while the menu (this process) is in front (or was, when this key
                // closed it): only otherwise does a key the hook wasn't called for mean the hook is gone.
                const ULONGLONG now = GetTickCount64();
                if (const HWND front = GetForegroundWindow(); front == g_menu || front == g_panel || now - g_hiddenAt < 500 || now - g_panelHiddenAt < 500) HookSaw(g_watch, now);
                else if (g_keyboard && RawMissed(g_watch, now))
                {
                    // Logged a few times only: with an elevated window in front (UAC on) it can happen at every pause in typing.
                    static int logged;
                    if (logged++ < 5) Log(L"the keyboard hook wasn't called for a key (Windows dropped it): installed again");
                    InstallKeyHook();
                }
            }
            return DefWindowProcW(hwnd, msg, w, l);
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    DWORD WINAPI HookThread(void*)
    {
        SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_TIME_CRITICAL); // wakes only for keys; must answer within 1 ms
        MSG m;
        PeekMessageW(&m, nullptr, WM_USER, WM_USER, PM_NOREMOVE); // the queue exists before the first post
        WNDCLASSW claimClass{ 0, ClaimProc, 0, 0, GetModuleHandleW(nullptr), nullptr, nullptr, nullptr, nullptr, L"KosStart.Claim" };
#ifdef KOS_START_PROBE
        if (g_testBar) claimClass.lpszClassName = L"KosStart.Claim.Test"; // Explorer's clicks stay with the installed KosStart
#endif
        RegisterClassW(&claimClass);
        const HWND claim = CreateWindowExW(0, claimClass.lpszClassName, nullptr, 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, claimClass.hInstance, nullptr);
        if (!claim) Log(L"no click window: the Start button opens Windows' Start menu (" + std::to_wstring(GetLastError()) + L")");
        const RAWINPUTDEVICE keyboards{ 0x01, 0x06, RIDEV_INPUTSINK, claim }; // generic desktop, keyboard
#ifdef KOS_START_PROBE
        if (g_testBar) Log(L"test: no keyboard input (--test-bar)"); else
#endif
        {
            if (!claim || !RegisterRawInputDevices(&keyboards, 1, sizeof keyboards)) Log(L"no raw input (" + std::to_wstring(GetLastError()) + L"): the Windows key opens Windows' Start menu");
            if (claim) TakePanelHotkey(claim); // may wait half a second: before the hook, whose every call must be answered at once
        }
        InstallKeyHook();
        UINT_PTR claimTimer = 0;
        int claimFor = 0; // what the press that waits opens: 0 the menu, 1 the quick panel, 2 the calendar; a late one goes to Windows' own when it is there
        const auto windowsHas = [](int what) { return what == 2 ? g_windowsCalendar.load() : what == 1 ? g_windowsQuick.load() : g_windowsStart.load(); };
        const auto windowsOwn = [](int what) { if (what == 2) WindowsCalendar(); else if (what == 1) WindowsPanel(); else WindowsStart(); };
        while (GetMessageW(&m, nullptr, 0, 0) > 0)
        {
            // The thread's own messages are thread messages (no window): one posted to the KosStart.Claim window is just a window message.
            if (m.hwnd) DispatchMessageW(&m);
            else if (m.message == HookMask)
            {
                INPUT in[2]{};
                in[0].type = in[1].type = INPUT_KEYBOARD;
                in[0].ki.wVk = in[1].ki.wVk = MaskKey;
                in[0].ki.dwExtraInfo = in[1].ki.dwExtraInfo = OwnInput;
                in[1].ki.dwFlags = KEYEVENTF_KEYUP;
                const UINT sent = SendInput(2, in, sizeof(INPUT));
                if (m.wParam == 1) continue; // Ctrl+Esc's: nothing waits for it
                g_maskSent = sent == 2; // refused (an elevated window or the secure desktop in front): Windows' menu opens on this press
                if (sent != 2) Log(L"the mask key was refused (" + std::to_wstring(GetLastError()) + L"): Windows' Start menu for this press");
            }
            else if (m.message == HookOpen)
            {
                const int what = m.wParam == 6 || m.wParam == 7 ? 2 : m.wParam == 4 || m.wParam == 5 ? 1 : 0;
                if (ClaimStep(false, g_claim, g_windowsStart) == ClaimNext::Wait)
                {
                    if (what && !claimFor && windowsHas(what)) { windowsOwn(what); continue; } // the menu's thread is stuck on a Start press
                    Log(L"a press while the last one still waits for the menu: dropped (it opens once)");
                    continue;
                }
                claimFor = what;
                g_claim = Pending;
                if (!PostMessageW(g_menu, WmShow, what || m.wParam == 2 ? m.wParam : 1, what ? m.lParam : 0)) { g_claim = Idle; windowsOwn(what); }
                else claimTimer = SetTimer(nullptr, claimTimer, ClaimMs, nullptr);
            }
            else if (m.message == WM_TIMER && claimTimer && m.wParam == claimTimer)
            {
                KillTimer(nullptr, claimTimer);
                claimTimer = 0;
                int pending = Pending;
                const ClaimNext next = ClaimStep(true, g_claim, windowsHas(claimFor));
                if (next == ClaimNext::Abandon && g_claim.compare_exchange_strong(pending, Abandoned) && claimFor) { Log(std::wstring(claimFor == 2 ? L"the calendar" : L"the quick panel") + L" didn't take the press in time: Windows' own"); windowsOwn(claimFor); }
                else if (next == ClaimNext::Abandon && g_claim == Abandoned && !claimFor) { Log(L"the menu didn't take the press in time: Windows' Start menu"); WindowsStart(); }
                else if (g_claim == Pending) Log(L"the menu is late and Windows' own is off: it opens when the menu takes the press");
                else if (g_perf) Log(L"perf: claimed in time");
            }
#ifdef KOS_START_PROBE
            else if (m.message == HookLogKey)
                Log(L"hook key " + std::to_wstring(m.wParam & 0xFFFF) + (m.wParam & 0x10000 ? L" down" : L" up") + (m.wParam & 0x20000 ? L" injected" : L"") + L" action " + std::to_wstring(m.lParam)
                    + L" menu there " + std::to_wstring(MenuThere()) + L" mask sent " + std::to_wstring(g_maskSent.load()));
#endif
            else if (m.message == HookNoTap) { if (g_keys.Down) g_keys.Other = true; } // Windows' own quick settings came with that Win: not a tap
            else if (m.message == HookMouseOn) { if (!g_mouse) g_mouse = SetWindowsHookExW(WH_MOUSE_LL, MouseHook, GetModuleHandleW(nullptr), 0); }
            else if (m.message == HookMouseOff) Unhook(g_mouse);
            else if (m.message == HookReinstall)
            {
                // The menu closed, or the session was unlocked: a fresh hook (Windows may have dropped this one without a word). A
                // Windows key still held at a close stays held (1, the unlock: forgotten, its up went to the lock screen).
                if (m.wParam == 1 || !g_keys.Down) { g_keys = {}; Unhook(g_mouse); }
                else g_keys.Other = true; // closed while Win is held: a Win+ shortcut took the foreground (its key never got here), not a tap
                g_escKeys = {};
                InstallKeyHook();
            }
            else DispatchMessageW(&m);
        }
        return 0;
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR commandLine, int)
{
    // One per user session.
    bool second = false;
#ifdef KOS_START_PROBE
    second = g_testBar = commandLine && wcsstr(commandLine, L"--test-bar");
#endif
    const auto mutex = second ? nullptr : CreateMutexW(nullptr, TRUE, L"Local\\KosStart");
    if (!second && (!mutex || GetLastError() == ERROR_ALREADY_EXISTS)) return 0;
    g_perf = commandLine && wcsstr(commandLine, L"--perf");
#ifdef KOS_START_PROBE
    g_perf = true; // probe builds always log their timings (the first use after logon has no command line of ours)
#endif
#ifdef KOS_START_PROBE
    g_testStall = commandLine && wcsstr(commandLine, L"--test-stall");
    g_testNoForeground = commandLine && wcsstr(commandLine, L"--test-noforeground");
    g_testNoHook = commandLine && wcsstr(commandLine, L"--test-nohook");
    g_testDropHook = commandLine && wcsstr(commandLine, L"--test-drophook");
#endif
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 1;
    QueryPerformanceFrequency(&g_freq);
    CreateFactories();
    WNDCLASSW wc{ 0, MenuProc, 0, 0, instance, nullptr, LoadCursorW(nullptr, IDC_ARROW), nullptr, nullptr, L"KosStart.Menu" };
    RegisterClassW(&wc);
    g_menu = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_LAYERED, wc.lpszClassName, L"KOS Start", WS_POPUP, 0, 0, 460, 400, nullptr, nullptr, instance, nullptr);
    if (!g_menu) return 1;
    const DWM_WINDOW_CORNER_PREFERENCE square = DWMWCP_DONOTROUND; // the shape is the window's own alpha (DWM would cut the shadow)
    DwmSetWindowAttribute(g_menu, DWMWA_WINDOW_CORNER_PREFERENCE, &square, sizeof square);
    const BOOL dark = TRUE;
    DwmSetWindowAttribute(g_menu, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
    g_tip = CreateWindowExW(WS_EX_TOPMOST, TOOLTIPS_CLASSW, nullptr, TTS_NOPREFIX | TTS_ALWAYSTIP, 0, 0, 0, 0, g_menu, nullptr, instance, nullptr);
    TOOLINFOW ti{ sizeof ti, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_menu, reinterpret_cast<UINT_PTR>(g_menu) };
    ti.lpszText = const_cast<wchar_t*>(L"");
    SendMessageW(g_tip, TTM_ADDTOOLW, 0, reinterpret_cast<LPARAM>(&ti));
    // Ready before the first press: the config, the apps (on a worker), the render target, fonts and the pinned icons.
    LoadConfig();
    g_appsAt = GetTickCount64();
    LoadAppsAsync();
    PlaceMenu();
    std::thread(SearchThread).detach();
    g_windowsStart = WindowsStartThere();
    g_windowsQuick = WindowsQuickThere();
    g_windowsCalendar = WindowsCalendarThere();
    if (!g_windowsQuick) Log(L"Windows' quick settings are off (no ShellHost.exe): only the quick panel opens");
    Log(g_windowsStart ? L"Windows' Start menu is in place: it takes a press the menu is late for" : L"Windows' Start menu is off: a late press waits for this menu");
    if (auto t = CreateThread(nullptr, 0, HookThread, nullptr, 0, &g_hookThread)) CloseHandle(t);
    if (CreatePanel(instance)
#ifdef KOS_START_PROBE
        && !g_testBar
#endif
        ) SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, nullptr, ForegroundChanged, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS); // for the process's life
    WTSRegisterSessionNotification(g_menu, NOTIFY_FOR_THIS_SESSION);
    {
        // Drawn once, hidden, right away: a first press that comes before the apps are listed still finds the render target, the
        // fonts and the glyphs ready (WmAppsDone draws it again with the pins' icons).
        LARGE_INTEGER from; QueryPerformanceCounter(&from);
        Refresh();
        PlaceMenu();
        Paint();
        if (g_perf) Log(L"perf: started, first hidden draw " + std::to_wstring(static_cast<int>(Since(from))) + L" ms");
    }
    // The taskbar apps' menu: the shell's app ids, asked once for every window now so a first right click doesn't pay for it.
    g_animate = AnimationsOn(g_config, ReadText(ToolboxSettingsPath()));
    if (SUCCEEDED(CoCreateInstance(CLSID_StartMenuCacheAndAppResolver, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(g_resolver.put()))))
    {
        BarAppWindows(L"");
        g_barReady = true;
    }
    else Log(L"taskbar menu: no app id resolver on this Windows: the taskbar keeps Windows' own menu");
    MSG m;
    while (GetMessageW(&m, nullptr, 0, 0) > 0) { TranslateMessage(&m); DispatchMessageW(&m); }
    // Another Start menu was chosen: Win+A goes back to Windows, whose ShellHost.exe takes it when it starts again.
    if (g_hookThread)
        if (const auto thread = OpenThread(SYNCHRONIZE, FALSE, g_hookThread))
        {
            PostThreadMessageW(g_hookThread, WM_QUIT, 0, 0);
            if (WaitForSingleObject(thread, 1000) == WAIT_OBJECT_0 && g_panelHotkey) EndShellHost();
            CloseHandle(thread);
        }
    return 0;
}
