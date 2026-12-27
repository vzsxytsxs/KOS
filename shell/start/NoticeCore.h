#pragma once
// KOS's own notices without UI or system access: what KOS Engine's lines say and what is asked back (docs/shell.md, "Notifications").
// NoticeData.h talks to the engine, Notices.h draws. The parsing is in StartCore.cpp.
#include <algorithm>
#include <string>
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

    /// What the panel's window shows, one at a time. The clock opens the calendar and Win+N the notifications; together (the toolbox's
    /// choice), either opens both.
    enum class ClockView { Calendar = 1, Notices = 2, Both = 3 };
    inline ClockView ViewFor(bool clock, bool together) { return together ? ClockView::Both : clock ? ClockView::Calendar : ClockView::Notices; }
    /// The list's height over the calendar: what it asks for when there is room, less (and it scrolls) when there isn't. The calendar is
    /// never cut for it.
    inline float NoticesRoom(float asked, float room, float calendar, float gap) { return calendar <= 0 ? (std::min)(asked, room) : (std::min)(asked, (std::max)(120.0f, room - calendar - gap)); }
}
