#pragma once
// The other apps' notifications, read from Windows' own file while the list is open (docs/shell.md, "Notifications"): off until the toolbox's
// option is on. The file is only read; what it says is kept in memory only and never logged. Part of KosStart.cpp.
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.Notifications.h>
#include "NoticeCore.h"

namespace
{
    AppNoticesView& g_appsShared = *new AppNoticesView; // under g_noticeLock; never destroyed, as g_shared
    Worker& g_appsWorker = *new Worker;
    std::atomic<bool> g_appsWaiting;
    // The worker's only.
    AppNoticeFile& g_appsFile = *new AppNoticeFile;
    Dismissed& g_dismissed = *new Dismissed;
    AppsState g_appsLogged = AppsState::Off;
    const wchar_t* const StartKey = L"Software\\TheKOS\\Start", * const DismissedName = L"AppNoticesDismissed";

    void DismissedLoad()
    {
        std::vector<long long> numbers(1 + 2 * MaxAppNotices);
        DWORD size = static_cast<DWORD>(numbers.size() * sizeof(long long));
        if (RegGetValueW(HKEY_CURRENT_USER, StartKey, DismissedName, RRF_RT_REG_BINARY, nullptr, numbers.data(), &size) != ERROR_SUCCESS) size = 0;
        numbers.resize(size / sizeof(long long));
        g_dismissed.Load(numbers);
    }
    void DismissedSave()
    {
        const auto numbers = g_dismissed.Save();
        if (RegSetKeyValueW(HKEY_CURRENT_USER, StartKey, DismissedName, REG_BINARY, numbers.data(), static_cast<DWORD>(numbers.size() * sizeof(long long))) != ERROR_SUCCESS)
            Log(L"notifications: what was dismissed couldn't be saved");
    }

    struct AppFacts { std::wstring Name; bool Opens = false; };
    /// The app's name as the Start menu shows it (then it can be opened too), or as it registered itself; else the end of its id.
    const AppFacts& FactsOf(const std::wstring& app)
    {
        static auto& known = *new std::map<std::wstring, AppFacts>;
        if (const auto at = known.find(app); at != known.end()) return at->second;
        AppFacts f;
        if (AppIdOk(app))
        {
            com_ptr<IShellItem> item;
            wchar_t* name = nullptr;
            if (SUCCEEDED(SHCreateItemFromParsingName((L"shell:AppsFolder\\" + app).c_str(), nullptr, IID_PPV_ARGS(item.put()))) && SUCCEEDED(item->GetDisplayName(SIGDN_NORMALDISPLAY, &name))) f = { name, true };
            CoTaskMemFree(name);
            // A Windows component's is "@a DLL,-a text": loaded only as this PC's own registration says it, never as a user's does.
            for (const HKEY root : { HKEY_LOCAL_MACHINE, HKEY_CURRENT_USER })
            {
                wchar_t text[256];
                DWORD size = sizeof text;
                if (f.Opens || !f.Name.empty() || RegGetValueW(root, (L"SOFTWARE\\Classes\\AppUserModelId\\" + app).c_str(), L"DisplayName", RRF_RT_REG_SZ | RRF_RT_REG_EXPAND_SZ | RRF_NOEXPAND, nullptr, text, &size) != ERROR_SUCCESS) continue;
                if (text[0] == L'@' && (root != HKEY_LOCAL_MACHINE || FAILED(SHLoadIndirectString(std::wstring(text).c_str(), text, static_cast<UINT>(std::size(text)), nullptr)))) continue;
                f.Name = text;
            }
        }
        if (f.Name.empty()) f.Name = app.substr(app.find_last_of(L"\\.") + 1);
        return known[app] = f;
    }
    /// Settings › Notifications › the app › "Show notifications in notification center", turned off by the user.
    bool AppListed(const std::wstring& app)
    {
        return RegDword(HKEY_CURRENT_USER, (L"Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings\\" + app).c_str(), L"ShowInActionCenter", 1) != 0;
    }

    void AppsPublish(AppNoticesView view)
    {
        { std::lock_guard g(g_noticeLock); if (g_appsShared == view) return; g_appsShared = std::move(view); }
        PanelChanged();
    }
    void AppsRead()
    {
        AppNoticesView view;
        if (RegDword(HKEY_CURRENT_USER, StartKey, L"AppNotices", 0) != 1) { g_appsFile.Close(); AppsPublish(view); return; }
        view.State = AppsState::On;
        if (RegDword(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\PushNotifications", L"ToastEnabled", 1) == 0
            || RegDword(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Services\\WpnService", L"Start", 2) == 4) view.State = AppsState::WindowsOff;
        else
        {
            static const std::wstring& path = *new std::wstring([]
            {
                wchar_t* local = nullptr;
                std::wstring p;
                if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &local))) p = std::wstring(local) + L"\\Microsoft\\Windows\\Notifications\\wpndatabase.db";
                CoTaskMemFree(local);
                return p;
            }());
            static const bool loaded = [] { DismissedLoad(); return true; }();
            FILETIME now; GetSystemTimeAsFileTime(&now);
            const auto before = g_dismissed.Save();
            const auto got = g_appsFile.Read(path, static_cast<long long>(static_cast<ULONGLONG>(now.dwHighDateTime) << 32 | now.dwLowDateTime), g_dismissed, view.Items);
            if (got == AppNoticeFile::Got::Same || got == AppNoticeFile::Got::Busy) return;
            if (got == AppNoticeFile::Got::Failed) view.State = AppsState::Unreadable;
            else if (loaded && g_dismissed.Save() != before) DismissedSave();
            std::erase_if(view.Items, [](const AppNotice& n) { return !AppListed(n.App); });
            for (auto& n : view.Items) { const auto& f = FactsOf(n.App); n.Name = f.Name; n.Act = f.Opens || !n.Uri.empty(); }
        }
        if (view.State != AppsState::On) g_appsFile.Close();
        if (view.State != g_appsLogged && view.State == AppsState::Unreadable) Log(L"notifications: Windows' file of the other apps' can't be read");
        g_appsLogged = view.State;
        AppsPublish(std::move(view));
    }
    void AppsSoon() { PostOnce(g_appsWorker, g_appsWaiting, AppsRead); }
    /// The list is about to show: read before its first drawing, which waits for it a moment at most (the rest comes when it comes).
    void AppsNow()
    {
        if (RegDword(HKEY_CURRENT_USER, StartKey, L"AppNotices", 0) != 1) return;
        static const HANDLE read = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        if (!read) { AppsSoon(); return; }
        ResetEvent(read);
        g_appsWorker.Post([] { AppsRead(); SetEvent(read); });
        WaitForSingleObject(read, 60);
    }
    /// The list closed: the file isn't kept open, nor what it said in memory.
    void AppsEnd() { g_appsWorker.Post([] { g_appsFile.Close(); AppsPublish({}); }); }

    /// Gone from KOS's list for good, and from Windows' where it lets another program do that (by the app's own tag and group; not every app gives both).
    void AppsDismiss(std::vector<AppNotice> gone, bool all)
    {
        g_appsWorker.Post([gone = std::move(gone), all]
        {
            for (const auto& n : gone) if (!g_dismissed.Has(-n.Id, n.Arrived)) g_dismissed.Ones.push_back({ -n.Id, n.Arrived });
            if (all) { for (const auto& n : gone) g_dismissed.Until = (std::max)(g_dismissed.Until, n.Arrived); g_dismissed.Ones.clear(); }
            DismissedSave();
            AppNoticesView view;
            { std::lock_guard g(g_noticeLock); view = g_appsShared; }
            std::erase_if(view.Items, [](const AppNotice& n) { return g_dismissed.Has(-n.Id, n.Arrived); });
            AppsPublish(std::move(view));
            const auto history = winrt::Windows::UI::Notifications::ToastNotificationManager::History();
            std::set<std::wstring> cleared;
            for (const auto& n : gone)
            {
                try
                {
                    if (all) { if (cleared.insert(n.App).second) history.Clear(n.App); }
                    else if (!n.Tag.empty() && !n.Group.empty()) history.Remove(n.Tag, n.Group, n.App);
                }
                catch (const winrt::hresult_error&) {} // not that app's: only KOS's list lets it go
            }
        });
    }
    /// Its link, as Windows opens it from the notification (never a file), or its app.
    void AppsOpen(const AppNotice& n)
    {
        if (n.Uri.empty()) { if (AppIdOk(n.App)) OpenParsing(n.App, true); return; }
        g_appsWorker.Post([uri = n.Uri] { winrt::Windows::System::Launcher::LaunchUriAsync(winrt::Windows::Foundation::Uri(uri)); });
    }
}
