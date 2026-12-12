using System.Text.Json;
using System.Text.Json.Serialization;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Peripherals;

/// <summary>One battery reading in the history: when (UTC, whole seconds; unix seconds in the file), the percent, and charging.</summary>
public readonly record struct BatteryPoint(
    [property: JsonPropertyName("t"), JsonConverter(typeof(UnixSeconds))] DateTime At,
    [property: JsonPropertyName("p")] int Percent,
    [property: JsonPropertyName("c")] bool Charging);

/// <summary>A device's readings, oldest first, by VID &lt;&lt; 16 | PID like <see cref="GamemodePeripheral.TrayHidden"/>.</summary>
/// <remarks>shortcut: two devices of the same model share one history; key by serial if the page ever lists them apart.</remarks>
public sealed class BatteryHistoryDevice
{
    public uint Id { get; set; }
    public List<BatteryPoint> Points { get; set; } = new();
}

/// <summary>
/// The device battery history: battery-history.json in the admin-only governor folder, written by KOS Engine only (read by the toolbox's
/// Peripherals page). Nothing leaves the PC. A point at most every <see cref="Step"/> per device, plus every switch between charging and
/// not; <see cref="Keep"/> days; at most <see cref="MaxPoints"/> per device (30 days of half hours, 1440, plus room for switches) and
/// <see cref="MaxDevices"/> devices (the one seen longest ago goes): a full file is under 400 KB, one device for a month about 40 KB.
/// Recording follows <see cref="GamemodePeripheral.KeepBatteryHistory"/>; <see cref="Clear"/> deletes it. The engine reads the file
/// before each point it adds, so a deleted history stays deleted.
/// </summary>
public sealed class BatteryHistory
{
    public List<BatteryHistoryDevice> Devices { get; set; } = new();

    public static readonly TimeSpan Step = TimeSpan.FromMinutes(30), Keep = TimeSpan.FromDays(30);
    /// <summary>Neighbours further apart than this are a hole: no reading in between (asleep, off, a failed read, the PC off). Readings
    /// come every 30 to 35 minutes while a device answers.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromHours(1);
    public static readonly TimeSpan Day = TimeSpan.FromDays(1), Week = TimeSpan.FromDays(7), Month = TimeSpan.FromDays(30);
    public const int MaxPoints = 1600, MaxDevices = 8;
    /// <summary>What "about N h left" needs: this many readings of the current discharge, over this long, down this many points.</summary>
    public const int EstimatePoints = 4, EstimateDrop = 3;
    public static readonly TimeSpan EstimateSpan = TimeSpan.FromHours(2);

    public static string FilePath => Path.Combine(GovernorFanCurve.Directory, "battery-history.json");

    public static BatteryHistory Load()
    {
        var h = File.Exists(FilePath) && GovernorFanCurve.Problem(FilePath) is null ? JsonFile.Load(FilePath, BatteryHistoryJson.Default.BatteryHistory) : new();
        h.Devices = h.Devices?.Where(d => d is { Points: not null }).ToList() ?? new(); // a damaged file: what is left of it
        return h;
    }

    /// <summary>Engine only (already elevated).</summary>
    public void Save()
    {
        GpuTuner.PrepareDirectory(GovernorFanCurve.Directory);
        File.Delete(FilePath + ".tmp"); // an old .tmp could be a hard link to another file
        JsonFile.Save(FilePath, this, BatteryHistoryJson.Default.BatteryHistory);
    }

    /// <summary>Deletes the history (as administrator).</summary>
    public static void Clear()
    {
        if (File.Exists(FilePath) && GovernorFanCurve.Problem(FilePath) is null) File.Delete(FilePath);
    }

    /// <summary>Whether a reading makes a point after <paramref name="last"/>: none yet, a charging switch, or <see cref="Step"/> since.</summary>
    public static bool Due(BatteryPoint? last, BatteryPoint now) => last is not { } l || l.Charging != now.Charging || now.At - l.At >= Step;

    /// <summary>Adds the reading when <see cref="Due"/>, then drops what is older than <see cref="Keep"/> and over the caps. True when anything changed.</summary>
    public bool Add(uint id, BatteryPoint point)
    {
        point = point with { At = new DateTime(point.At.Ticks - point.At.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc) };
        var device = Devices.FirstOrDefault(d => d.Id == id);
        if (device is null) Devices.Add(device = new() { Id = id });
        var added = Due(device.Points.Count > 0 ? device.Points[^1] : null, point);
        if (added) device.Points.Add(point);
        return Prune(point.At) | added;
    }

    // shortcut: points are kept in the order they came; a clock set back leaves older-looking points after newer ones until they age out
    bool Prune(DateTime now)
    {
        var changed = false;
        foreach (var d in Devices)
        {
            var old = d.Points.FindIndex(p => p.At >= now - Keep);
            var drop = Math.Max(old < 0 ? d.Points.Count : old, d.Points.Count - MaxPoints);
            if (drop > 0) { d.Points.RemoveRange(0, drop); changed = true; }
        }
        changed |= Devices.RemoveAll(d => d.Points.Count == 0) > 0;
        for (; Devices.Count > MaxDevices; changed = true) Devices.Remove(Devices.MinBy(d => d.Points[^1].At)!);
        return changed;
    }

    /// <summary>
    /// The chart's lines for the last <paramref name="range"/> (<see cref="Day"/>, <see cref="Week"/>, <see cref="Month"/>): the readings
    /// in it, a new line wherever two neighbours are more than <see cref="Gap"/> apart, so a time with no reading is a hole, never a line.
    /// A line can be a single reading (a dot).
    /// </summary>
    public static List<List<BatteryPoint>> Series(IReadOnlyList<BatteryPoint> points, TimeSpan range, DateTime now)
    {
        var lines = new List<List<BatteryPoint>>();
        BatteryPoint? last = null;
        foreach (var p in points)
        {
            if (p.At < now - range || p.At > now) continue;
            if (last is not { } l || p.At - l.At > Gap) lines.Add(new());
            lines[^1].Add(p);
            last = p;
        }
        return lines;
    }

    /// <summary>
    /// "About N h left", or null: from the current discharge only (the readings since the last charging one, back to the last hole), and
    /// only with at least <see cref="EstimatePoints"/> of them over <see cref="EstimateSpan"/> and down <see cref="EstimateDrop"/> points,
    /// the last one not charging and less than <see cref="Gap"/> old. Linear from the first to the last of them, counted from now.
    /// </summary>
    public static TimeSpan? Left(IReadOnlyList<BatteryPoint> points, DateTime now)
    {
        if (points.Count == 0 || points[^1].Charging || now - points[^1].At > Gap) return null;
        var first = points.Count - 1;
        while (first > 0 && !points[first - 1].Charging && points[first].At - points[first - 1].At <= Gap) first--;
        var (a, b) = (points[first], points[^1]);
        var (span, drop) = (b.At - a.At, a.Percent - b.Percent);
        if (points.Count - first < EstimatePoints || span < EstimateSpan || drop < EstimateDrop) return null;
        var left = TimeSpan.FromHours(b.Percent * span.TotalHours / drop) - (now - b.At);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}

/// <summary>A UTC time as whole unix seconds (10 digits instead of a 22-character date).</summary>
internal sealed class UnixSeconds : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => DateTime.UnixEpoch.AddSeconds(reader.GetInt64());
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) => writer.WriteNumberValue((value - DateTime.UnixEpoch).Ticks / TimeSpan.TicksPerSecond);
}

/// <summary>Source-generated (KOS Engine is Native AOT), compact: the file stays small.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(BatteryHistory))]
internal partial class BatteryHistoryJson : JsonSerializerContext;
