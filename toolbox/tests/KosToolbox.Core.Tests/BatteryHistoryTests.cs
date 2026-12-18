using KosToolbox.Core.Peripherals;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The battery history (phase 19 item 8): what is kept, the caps, the chart's holes and the "about N h left" estimate.</summary>
public sealed class BatteryHistoryTests
{
    static readonly DateTime T0 = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    const uint Mouse = 0x1532_007E;

    static BatteryPoint P(double minutes, int percent, bool charging = false) => new(T0.AddMinutes(minutes), percent, charging);

    static List<BatteryPoint> Points(BatteryHistory h, uint id = Mouse) => h.Devices.Single(d => d.Id == id).Points;

    [Fact]
    public void At_most_one_point_every_30_minutes()
    {
        var h = new BatteryHistory();
        Assert.True(h.Add(Mouse, P(0, 80)));
        Assert.False(h.Add(Mouse, P(5, 79)));
        Assert.False(h.Add(Mouse, P(29.9, 78)));
        Assert.True(h.Add(Mouse, P(30, 78)));
        Assert.False(h.Add(Mouse, P(59, 77)));
        Assert.Equal([80, 78], Points(h).Select(p => p.Percent));
    }

    [Fact]
    public void Every_charging_switch_is_kept()
    {
        var h = new BatteryHistory();
        h.Add(Mouse, P(0, 20));
        Assert.True(h.Add(Mouse, P(2, 20, charging: true)));
        Assert.False(h.Add(Mouse, P(4, 22, charging: true)));
        Assert.True(h.Add(Mouse, P(6, 23)));
        Assert.Equal([false, true, false], Points(h).Select(p => p.Charging));
    }

    [Fact]
    public void Each_device_has_its_own_points_and_times_are_whole_seconds()
    {
        var h = new BatteryHistory();
        h.Add(Mouse, new BatteryPoint(T0.AddMilliseconds(1234), 80, false));
        Assert.True(h.Add(0x046D_C539, P(1, 50)));
        Assert.Equal(T0.AddSeconds(1), Points(h).Single().At);
        Assert.Equal(2, h.Devices.Count);
    }

    [Fact]
    public void Points_older_than_30_days_go()
    {
        var h = new BatteryHistory();
        h.Add(Mouse, P(0, 90));
        h.Add(Mouse, P(60, 80));
        Assert.True(h.Add(Mouse, P(60 + 30 * 24 * 60 - 1, 70))); // the first is now just over 30 days old
        Assert.Equal([80, 70], Points(h).Select(p => p.Percent));
        // a device not seen for 30 days goes with its last point
        h.Add(0x046D_C539, P(100, 50));
        h.Add(Mouse, P(100 + 30 * 24 * 60 + 1, 60));
        Assert.DoesNotContain(h.Devices, d => d.Id == 0x046D_C539);
    }

    [Fact]
    public void A_device_keeps_at_most_MaxPoints_the_newest()
    {
        var h = new BatteryHistory();
        for (var i = 0; i < BatteryHistory.MaxPoints + 50; i++) h.Add(Mouse, P(i, i % 100, charging: i % 2 == 1)); // every one a switch
        var points = Points(h);
        Assert.Equal(BatteryHistory.MaxPoints, points.Count);
        Assert.Equal(T0.AddMinutes(50), points[0].At);
    }

    [Fact]
    public void At_most_MaxDevices_the_one_seen_longest_ago_goes()
    {
        var h = new BatteryHistory();
        for (uint i = 0; i < BatteryHistory.MaxDevices; i++) h.Add(i + 1, P(i, 50));
        h.Add(1, P(100, 49, charging: true)); // device 1 seen again: device 2 is now the oldest
        h.Add(99, P(101, 50));
        Assert.Equal(BatteryHistory.MaxDevices, h.Devices.Count);
        Assert.DoesNotContain(h.Devices, d => d.Id == 2);
        Assert.Contains(h.Devices, d => d.Id == 1);
        Assert.Contains(h.Devices, d => d.Id == 99);
    }

    [Fact]
    public void A_full_file_stays_small_and_reads_back()
    {
        var h = new BatteryHistory();
        for (uint d = 1; d <= BatteryHistory.MaxDevices; d++)
            for (var i = 0; i < BatteryHistory.MaxPoints; i++) h.Add(d, P(i * 5 - 30 * 24 * 60 + 60, 100, charging: i % 2 == 1));
        Assert.All(h.Devices, d => Assert.Equal(BatteryHistory.MaxPoints, d.Points.Count));
        try
        {
            h.Save();
            Assert.True(new FileInfo(BatteryHistory.FilePath).Length < 400 * 1024, $"{new FileInfo(BatteryHistory.FilePath).Length} bytes");
            var back = BatteryHistory.Load();
            Assert.Equal(h.Devices.Select(d => (d.Id, d.Points.Count)), back.Devices.Select(d => (d.Id, d.Points.Count)));
            Assert.Equal(Points(h, 3), Points(back, 3));
            Assert.Equal(DateTimeKind.Utc, Points(back, 3)[0].At.Kind);
        }
        finally { BatteryHistory.Clear(); }
    }

    [Fact]
    public void A_deleted_history_stays_deleted()
    {
        // The engine's way: read the file, add, save, each time a point is due
        void Record(BatteryPoint p) { var h = BatteryHistory.Load(); if (h.Add(Mouse, p)) h.Save(); }
        try
        {
            Record(P(0, 90));
            Record(P(30, 89));
            Assert.Equal(2, Points(BatteryHistory.Load()).Count);
            BatteryHistory.Clear();
            Assert.False(File.Exists(BatteryHistory.FilePath));
            Assert.Empty(BatteryHistory.Load().Devices);
            Record(P(60, 88));
            Assert.Equal([88], Points(BatteryHistory.Load()).Select(p => p.Percent));
        }
        finally { BatteryHistory.Clear(); }
    }

    [Fact]
    public void A_damaged_file_loads_what_is_left_and_takes_new_points()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BatteryHistory.FilePath)!);
            File.WriteAllText(BatteryHistory.FilePath, """{"Devices":null}""");
            Assert.True(BatteryHistory.Load().Add(Mouse, P(0, 50)));
            File.WriteAllText(BatteryHistory.FilePath, """{"Devices":[null,{"Id":1,"Points":null},{"Id":2,"Points":[{"t":1797069600,"p":40}]}]}""");
            var h = BatteryHistory.Load();
            Assert.Equal(new BatteryPoint(T0, 40, false), Points(h, 2).Single());
            Assert.True(h.Add(1, P(1, 50)));
        }
        finally { BatteryHistory.Clear(); }
    }

    [Fact]
    public void The_chart_breaks_the_line_where_readings_are_more_than_an_hour_apart()
    {
        var points = new List<BatteryPoint> { P(0, 90), P(35, 89), P(95, 88), P(156, 87), P(186, 86) };
        var lines = BatteryHistory.Series(points, BatteryHistory.Day, T0.AddHours(4));
        // 35 → 95 is exactly an hour: one line; 95 → 156 is 61 minutes: a hole
        Assert.Equal([[90, 89, 88], [87, 86]], lines.Select(l => l.Select(p => p.Percent).ToArray()).ToArray());
    }

    [Fact]
    public void The_chart_shows_only_the_range_asked()
    {
        var points = new List<BatteryPoint> { P(0, 90), P(30, 89), P(60, 88) };
        var now = T0.AddDays(1).AddMinutes(30);
        Assert.Equal([89, 88], BatteryHistory.Series(points, BatteryHistory.Day, now).Single().Select(p => p.Percent));
        Assert.Equal(3, BatteryHistory.Series(points, BatteryHistory.Week, now).Single().Count);
        Assert.Empty(BatteryHistory.Series(points, BatteryHistory.Day, T0.AddDays(3)));
        Assert.Equal(3, BatteryHistory.Series(points, BatteryHistory.Month, T0.AddDays(29)).Single().Count);
    }

    static List<BatteryPoint> Discharge(int count, double everyMinutes, int from, int step, double start = 0) =>
        Enumerable.Range(0, count).Select(i => P(start + i * everyMinutes, from - i * step)).ToList();

    [Fact]
    public void Estimate_from_four_points_over_two_hours_and_a_drop_of_three()
    {
        // 80 → 77 % over 2 h: 1.5 points an hour, 77 left: about 51.3 h, as of the last reading
        var points = Discharge(4, 40, 80, 1);
        var left = BatteryHistory.Left(points, points[^1].At);
        Assert.NotNull(left);
        Assert.Equal(77 / 1.5, left!.Value.TotalHours, 3);
        // half an hour later, half an hour less
        Assert.Equal(77 / 1.5 - 0.5, BatteryHistory.Left(points, points[^1].At.AddMinutes(30))!.Value.TotalHours, 3);
    }

    [Fact]
    public void No_estimate_with_too_little_data()
    {
        Assert.Null(BatteryHistory.Left([], T0));
        var three = Discharge(3, 60, 80, 2); // three points, 2 h, 4 down
        Assert.Null(BatteryHistory.Left(three, three[^1].At));
        var short_ = Discharge(4, 39, 80, 1); // 1 h 57
        Assert.Null(BatteryHistory.Left(short_, short_[^1].At));
        var flat = Discharge(4, 40, 80, 0).Select((p, i) => i == 3 ? p with { Percent = 78 } : p).ToList(); // 2 down
        Assert.Null(BatteryHistory.Left(flat, flat[^1].At));
    }

    [Fact]
    public void No_estimate_while_charging_or_when_the_last_reading_is_old()
    {
        var points = Discharge(4, 40, 80, 1);
        Assert.Null(BatteryHistory.Left([.. points, P(125, 77, charging: true)], T0.AddMinutes(125)));
        Assert.Null(BatteryHistory.Left(points, points[^1].At.AddMinutes(61)));
    }

    [Fact]
    public void The_estimate_uses_only_the_discharge_since_the_last_charge_and_the_last_hole()
    {
        var fresh = Discharge(4, 40, 80, 1, start: 300);
        // the charging reading before them doesn't count, so the last three readings alone are too few
        var charged = Discharge(6, 40, 60, 5).Append(P(290, 81, charging: true)).Concat(fresh.Skip(1)).ToList();
        Assert.Null(BatteryHistory.Left(charged, charged[^1].At));
        Assert.NotNull(BatteryHistory.Left(Discharge(6, 40, 60, 5).Append(P(290, 81, charging: true)).Concat(fresh).ToList(), fresh[^1].At));
        // a hole (PC off overnight): the readings before it don't count
        var holed = Discharge(6, 40, 99, 1).Concat(fresh.Skip(1)).ToList(); // 200 → 340: a 140-minute hole
        Assert.Null(BatteryHistory.Left(holed, holed[^1].At));
    }
}
