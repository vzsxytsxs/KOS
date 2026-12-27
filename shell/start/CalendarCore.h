#pragma once
// The clock's calendar: its days, without UI or system access (Calendar.h draws it and asks Windows for the names). Header only, as
// PanelCore.h; StartCore.cpp exports it for the xUnit tests (KosStartCalendarTests).
#include <algorithm>

namespace KosStart
{
    struct Date { int Y = 2000, M = 1, D = 1; bool operator==(const Date&) const = default; };
    // What Windows can name (SYSTEMTIME starts in 1601).
    const int FirstYear = 1601, LastYear = 9999;

    inline bool LeapYear(int y) { return y % 4 == 0 && (y % 100 != 0 || y % 400 == 0); }
    inline int DaysIn(int y, int m)
    {
        static const int days[] = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };
        return m == 2 && LeapYear(y) ? 29 : days[m - 1];
    }
    /// Days since 1970-01-01. Counted on the calendar alone, never in hours: a day that daylight saving time made 23 or 25 hours long is
    /// one day.
    inline int DayNumber(const Date& d)
    {
        const int y = d.M <= 2 ? d.Y - 1 : d.Y, era = y / 400, yoe = y - era * 400;
        const int doy = (153 * (d.M + (d.M > 2 ? -3 : 9)) + 2) / 5 + d.D - 1;
        return era * 146097 + yoe * 365 + yoe / 4 - yoe / 100 + doy - 719468;
    }
    inline Date DateOf(int number)
    {
        const int z = number + 719468, era = z / 146097, doe = z - era * 146097;
        const int yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365, doy = doe - (365 * yoe + yoe / 4 - yoe / 100), mp = (5 * doy + 2) / 153;
        const int m = mp < 10 ? mp + 3 : mp - 9;
        return { yoe + era * 400 + (m <= 2 ? 1 : 0), m, doy - (153 * mp + 2) / 5 + 1 };
    }
    /// 0 Monday to 6 Sunday, as Windows numbers the first day of the week (LOCALE_IFIRSTDAYOFWEEK).
    inline int WeekDay(int number) { return ((number + 3) % 7 + 7) % 7; }
    /// The first of the 42 days shown for a month: the last `first` day of the week that isn't after its 1st.
    inline int GridStart(int y, int m, int first)
    {
        const int day = DayNumber({ y, m, 1 });
        return day - (WeekDay(day) - first + 7) % 7;
    }

    /// What the calendar shows: today, the chosen day, the month in view, and whether the year's months are shown instead of its days.
    struct CalendarView
    {
        Date Today, Day;
        int Y = 2000, M = 1;
        bool Months = false;

        void Open(const Date& today) { Today = Day = today; Y = today.Y; M = today.M; Months = false; }
        /// "Today": back to today's month.
        void Back() { Open(Today); }
        /// That day's month in view, the chosen day as it was. Out of Windows' range: false, and nothing changes.
        bool Show(int number)
        {
            if (number < DayNumber({ FirstYear, 1, 1 }) || number > DayNumber({ LastYear, 12, 31 })) return false;
            const Date d = DateOf(number);
            Y = d.Y; M = d.M;
            return true;
        }
        /// Another day chosen, its month in view.
        void Pick(int number) { if (Show(number)) Day = DateOf(number); }
        /// The next (or the previous) months; years, while the months are shown. Stops at the ends.
        void Go(int steps)
        {
            const int at = std::clamp(Y * 12 + M - 1 + steps * (Months ? 12 : 1), FirstYear * 12, LastYear * 12 + 11);
            if (Months && at / 12 == Y) return;
            Y = at / 12; M = at % 12 + 1;
        }
        void Month(int m) { M = std::clamp(m, 1, 12); Months = false; }
        bool AtToday() const { return Day == Today && Y == Today.Y && M == Today.M; }
        /// How far the chosen day is: above 0 still to come, below 0 gone.
        int Away() const { return DayNumber(Day) - DayNumber(Today); }
        /// Midnight, or the PC's date changed, with the calendar open: today moves on. The chosen day goes along when it was today, and so
        /// does the month in view when it was today's; a day or a month the user went to stays. True when something changed.
        bool NewDay(const Date& today)
        {
            if (today == Today) return false;
            const bool there = Y == Today.Y && M == Today.M;
            if (Day == Today)
            {
                Day = today;
                if (there) { Y = today.Y; M = today.M; }
            }
            Today = today;
            return true;
        }
    };

    /// The arrows on the days: how many days to move. Any other key: 0. dir: 0 left, 1 up, 2 right, 3 down, as NextFocus.
    inline int DayStep(int dir) { return dir == 0 ? -1 : dir == 1 ? -7 : dir == 2 ? 1 : dir == 3 ? 7 : 0; }
    /// Whole notches of the wheel (120 each); what a fine wheel sends in smaller pieces is kept in rest.
    inline int WheelNotches(int delta, int& rest)
    {
        rest += delta;
        const int n = rest / 120;
        rest -= n * 120;
        return n;
    }
}
