using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The clock's calendar (shell\start\CalendarCore.h) through KosStartCore.dll, checked against .NET's own calendar.</summary>
public class KosStartCalendarTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartCalendarTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string Core = "KosStartCore.dll";
    [DllImport(Core)] static extern int KosCalendarDay(int y, int m, int d);
    [DllImport(Core)] static extern void KosCalendarDate(int number, int[] date);
    [DllImport(Core)] static extern int KosCalendarGrid(int y, int m, int first);
    [DllImport(Core)] static extern int KosCalendarDaysIn(int y, int m);
    [DllImport(Core)] static extern int KosCalendarWheel(int delta, ref int rest);
    [DllImport(Core)] static extern int KosCalendarView(int[] today, int[] steps, int count, int[] output);

    static readonly DateTime Epoch = new(1970, 1, 1);
    static int Day(DateTime d) => (d - Epoch).Days;

    // what a step of KosCalendarView does
    const int Go = 0, Pick = 1, Month = 2, Months = 3, Back = 4, NewDay = 5;

    /// <summary>The calendar opened on a day, after the steps (what, value; NewDay's and Pick's value is a date).</summary>
    static (DateTime Today, DateTime Chosen, int Y, int M, bool Months, int Away, bool AtToday) View(DateTime today, params (int What, object Value)[] steps)
    {
        var output = new int[11];
        var flat = steps.SelectMany(s => new[] { s.What, s.Value is DateTime d ? Day(d) : (int)s.Value }).ToArray();
        KosCalendarView([today.Year, today.Month, today.Day], flat, steps.Length, output);
        return (new(output[0], output[1], output[2]), new(output[3], output[4], output[5]), output[6], output[7], output[8] == 1, output[9], output[10] == 1);
    }

    [Fact]
    public void Days_AreCountedAsDotNetCountsThem_From1601To2400()
    {
        var date = new int[3];
        for (var d = new DateTime(1601, 1, 1); d.Year < 2401; d = d.AddDays(1))
        {
            var n = KosCalendarDay(d.Year, d.Month, d.Day);
            KosCalendarDate(n, date);
            if (n != Day(d) || date[0] != d.Year || date[1] != d.Month || date[2] != d.Day) Assert.Fail($"{d:yyyy-MM-dd}: {n}, {date[0]}-{date[1]}-{date[2]}");
        }
        Assert.Equal(Day(new(9999, 12, 31)), KosCalendarDay(9999, 12, 31));
    }

    [Theory]
    [InlineData(2024, 29)] [InlineData(2026, 28)] [InlineData(2000, 29)] [InlineData(1900, 28)] [InlineData(2100, 28)]
    public void February_KnowsTheLeapYears(int year, int days) => Assert.Equal(days, KosCalendarDaysIn(year, 2));

    [Fact]
    public void Grid_StartsOnTheFirstDayOfTheWeek_AndHoldsTheWholeMonth()
    {
        for (var first = 0; first < 7; first++)
            for (var m = new DateTime(2019, 1, 1); m.Year < 2031; m = m.AddMonths(1))
            {
                var start = Epoch.AddDays(KosCalendarGrid(m.Year, m.Month, first));
                Assert.Equal((DayOfWeek)((first + 1) % 7), start.DayOfWeek); // 0 is Monday, as Windows numbers it
                Assert.InRange((m - start).Days, 0, 6);
                Assert.True(start.AddDays(41) >= m.AddMonths(1).AddDays(-1));
            }
    }

    [Fact]
    public void Months_GoAcrossTheYear_BothWays()
    {
        var on = View(new(2026, 12, 27), (Go, 1));
        Assert.Equal((2027, 1), (on.Y, on.M));
        Assert.Equal(new(2026, 12, 27), on.Chosen); // the chosen day stays
        Assert.False(on.AtToday);
        var back = View(new(2027, 1, 3), (Go, -1));
        Assert.Equal((2026, 12), (back.Y, back.M));
        Assert.True(View(new(2027, 1, 3), (Go, -1), (Back, 0)).AtToday);
    }

    [Fact]
    public void Months_ShownForAYear_TheArrowsMoveTheYear_AndOneOpensItsDays()
    {
        var v = View(new(2026, 12, 27), (Months, 1), (Go, -2), (Month, 2));
        Assert.Equal((2024, 2, false), (v.Y, v.M, v.Months));
    }

    [Fact]
    public void Ends_OfWhatWindowsCanName_StopTheCalendar()
    {
        var low = View(new(1601, 1, 5), (Go, -1));
        Assert.Equal((1601, 1), (low.Y, low.M));
        var high = View(new(9999, 12, 5), (Go, 1), (Pick, KosCalendarDay(9999, 12, 31) + 1));
        Assert.Equal((9999, 12, 5), (high.Y, high.M, high.Chosen.Day));
        Assert.Equal((9999, 6), (View(new(9999, 6, 5), (Months, 1), (Go, 1)).Y, View(new(9999, 6, 5), (Months, 1), (Go, 1)).M));
    }

    [Theory]
    [InlineData("2026-12-27", "2026-12-28", 1)]
    [InlineData("2026-12-27", "2026-12-26", -1)]
    [InlineData("2026-12-27", "2027-01-01", 5)]
    [InlineData("2024-02-28", "2024-03-01", 2)]
    [InlineData("2018-11-03", "2018-11-04", 1)] // Brazil's daylight saving time began: a day of 23 hours, without a midnight
    [InlineData("2018-11-03", "2018-11-05", 2)]
    [InlineData("2026-10-24", "2026-10-26", 2)] // Europe's ended: a day of 25 hours
    public void Away_CountsCalendarDays(string today, string day, int away) => Assert.Equal(away, View(DateTime.Parse(today), (Pick, DateTime.Parse(day))).Away);

    [Fact]
    public void Picking_ADayOfAnotherMonth_ShowsThatMonth()
    {
        var v = View(new(2026, 12, 27), (Pick, new DateTime(2027, 1, 2)));
        Assert.Equal((2027, 1), (v.Y, v.M));
    }

    [Fact]
    public void Midnight_MovesToday_AndLeavesWhatTheUserWentTo()
    {
        var newYear = View(new(2026, 12, 31), (NewDay, new DateTime(2027, 1, 1)));
        Assert.Equal((new DateTime(2027, 1, 1), new DateTime(2027, 1, 1), 2027, 1, 0), (newYear.Today, newYear.Chosen, newYear.Y, newYear.M, newYear.Away));

        var chosen = View(new(2026, 12, 27), (Pick, new DateTime(2026, 12, 30)), (NewDay, new DateTime(2026, 12, 28)));
        Assert.Equal((new DateTime(2026, 12, 30), 2), (chosen.Chosen, chosen.Away));

        var month = View(new(2026, 12, 31), (Go, 3), (NewDay, new DateTime(2027, 1, 1)));
        Assert.Equal((2027, 3), (month.Y, month.M)); // the month in view stays
        Assert.Equal(new(2027, 1, 1), month.Chosen);
    }

    [DllImport(Core)] static extern void KosCalendarFocus(int y, int m, int d, int months, int focus, int dir, int[] output);
    const int Left = 0, Up = 1, Right = 2, Down = 3, OnlyKeep = -1;
    static (int Focus, int Y, int M) Walk(DateTime opened, int months, int focus, int dir)
    {
        var output = new int[4];
        KosCalendarFocus(opened.Year, opened.Month, opened.Day, months, focus, dir, output);
        return (output[0], output[1], output[2]);
    }

    [Theory]
    [InlineData(Left, "2026-12-26", 2026, 12)]
    [InlineData(Up, "2026-12-20", 2026, 12)]
    [InlineData(Right, "2026-12-28", 2026, 12)]
    [InlineData(Down, "2027-01-03", 2027, 1)] // the view follows to the next month
    public void Arrows_WalkTheDays(int dir, string to, int y, int m) => Assert.Equal((Day(DateTime.Parse(to)), y, m), Walk(new(2026, 12, 27), 0, Day(new(2026, 12, 27)), dir));

    [Theory]
    [InlineData(5, Down, 8, 2026)]
    [InlineData(1, Left, 12, 2025)]
    [InlineData(2, Up, 11, 2025)]
    [InlineData(12, Right, 1, 2027)]
    [InlineData(11, Down, 2, 2027)]
    public void Arrows_WalkTheMonths_AcrossTheYear(int from, int dir, int to, int year) => Assert.Equal((to, year), Walk(new(2026, 12, 27), 1, from, dir) is var w ? (w.Focus, w.Y) : default);

    [Fact]
    public void Arrows_StopAtTheEnds()
    {
        Assert.Equal((Day(new(9999, 12, 31)), 9999, 12), Walk(new(9999, 12, 31), 0, Day(new(9999, 12, 31)), Right));
        Assert.Equal((12, 9999), Walk(new(9999, 12, 31), 1, 12, Right) is var w ? (w.Focus, w.Y) : default);
    }

    [Fact]
    public void Focus_LeftBehindByTheWheel_GoesToTheMonthInView()
    {
        Assert.Equal((Day(new(2027, 1, 1)), 2027, 1), Walk(new(2026, 12, 27), -1, Day(new(2026, 12, 27)), OnlyKeep));
        Assert.Equal(Day(new(2027, 1, 9)), Walk(new(2026, 12, 27), -1, Day(new(2027, 1, 9)), OnlyKeep).Focus); // in view: it stays
    }

    [Fact]
    public void Wheel_CountsWholeNotches()
    {
        var rest = 0;
        Assert.Equal([0, 0, 1, -1], new[] { 40, 40, 40, -120 }.Select(d => KosCalendarWheel(d, ref rest)));
        Assert.Equal(0, rest);
    }
}
