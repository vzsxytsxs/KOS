#pragma once
// The notifications' list without UI: what KOS Engine's lines say and what is asked back, and the other apps' as Windows keeps them
// (docs/shell.md, "Notifications"). NoticeData.h talks to the engine, AppNotices.h to Windows, Notices.h draws. The parsing is in StartCore.cpp.
#include <algorithm>
#include <string>
#include <utility>
#include <vector>

namespace KosStart
{
    struct NoticeItem { int Id = 0; std::wstring Title, Text; long long When = 0; bool Warning = false, Act = false; bool operator==(const NoticeItem&) const = default; };
    /// There: KOS Engine is connected. ByGame: Do Not Disturb is on only because gamemode is.
    struct NoticesView { bool There = false, Quiet = false, ByGame = false; std::vector<NoticeItem> Items; bool operator==(const NoticesView&) const = default; };
    constexpr size_t MaxNotices = 50, MaxNoticeTitle = 200, MaxNoticeText = 1000;
    /// A line of the engine, the whole list each time. False: not one, a missing field or a wrong type; view stays as it was.
    bool ParseNotices(const std::wstring& json, NoticesView& view);
    /// A request to the engine, one line: "look", "clear", "dismiss" and "open" (id), "quiet" (on).
    std::wstring NoticeAskLine(const std::wstring& what, int id, bool on);

    /// Another app's. Its Id is Windows' own, negative, so it is never one of the engine's.
    struct AppNotice : NoticeItem { std::wstring App, Name, Uri, Tag, Group; long long Arrived = 0; bool operator==(const AppNotice&) const = default; };
    /// Off: the toolbox's option (the default). WindowsOff: Windows' notifications are off, so there are none. Unreadable: not as KOS knows it.
    enum class AppsState { Off, On, WindowsOff, Unreadable };
    struct AppNoticesView { AppsState State = AppsState::Off; std::vector<AppNotice> Items; bool operator==(const AppNoticesView&) const = default; };
    constexpr size_t MaxAppNotices = 100, MaxToast = 65536;
    /// An app's id that only names an app: never a path, which would open as itself.
    bool AppIdOk(const std::wstring& app);
    /// What a toast's XML shows: its first text is the title, the others the text (cut to the list's sizes), and the link it opens, if it
    /// opens one. False: not a toast, nothing to read in it, or nested too deep.
    bool ParseToast(const std::wstring& xml, AppNotice& notice);
    /// Each app's together, in the order of its newest; within one, as they came.
    void GroupByApp(std::vector<AppNotice>& notices);
    /// Without the apps that Settings (its key under HKCU) keeps out of the notification center: "Show notifications in notification center", off.
    void OnlyListed(std::vector<AppNotice>& notices, const std::wstring& settings);

    /// What the user dismissed here, for Windows doesn't always let it go too: everything up to a time (Clear), and single ones. Numbers only.
    struct Dismissed
    {
        long long Until = 0; // FILETIME, as Windows' ArrivalTime
        std::vector<std::pair<long long, long long>> Ones; // id, arrival: Windows starts the ids again with a new file
        bool Has(long long id, long long arrived) const { return arrived <= Until || std::find(Ones.begin(), Ones.end(), std::pair{ id, arrived }) != Ones.end(); }
        std::vector<long long> Save() const;
        void Load(const std::vector<long long>& numbers);
    };

    /// Windows' own file of notifications (wpndatabase.db: not documented), only ever read.
    class AppNoticeFile
    {
    public:
        enum class Got { Failed, Busy, Same, New };
        AppNoticeFile() = default;
        AppNoticeFile(const AppNoticeFile&) = delete;
        AppNoticeFile& operator=(const AppNoticeFile&) = delete;
        ~AppNoticeFile() { Close(); }
        /// The newest that still hold and weren't dismissed (now: FILETIME). Opens the file when it isn't; Same: nothing changed since the last
        /// read. dismissed forgets the ones Windows let go of.
        Got Read(const std::wstring& path, long long now, Dismissed& dismissed, std::vector<AppNotice>& notices);
        void Close();
    private:
        void* _db = nullptr;
        int _version = -1;
    };

    /// What the panel's window shows, one at a time. The clock opens the calendar and Win+N the notifications; together (the toolbox's
    /// choice), either opens both.
    enum class ClockView { Calendar = 1, Notices = 2, Both = 3 };
    inline ClockView ViewFor(bool clock, bool together) { return together ? ClockView::Both : clock ? ClockView::Calendar : ClockView::Notices; }
    /// The list's height over the calendar: what it asks for when there is room, less (and it scrolls) when there isn't. The calendar is
    /// never cut for it.
    inline float NoticesRoom(float asked, float room, float calendar, float gap) { return calendar <= 0 ? (std::min)(asked, room) : (std::min)(asked, (std::max)(120.0f, room - calendar - gap)); }
}
