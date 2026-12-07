using System.Text.Json;
using System.Text.Json.Serialization;

namespace KosGovernor.Core;

/// <summary>
/// One line from the phone (docs/phone-api.md). The closed list of what it may ask: "pair", "auth", "gamemode", "profile", "deck", "ping".
/// Every field is checked by <see cref="PhoneServer"/> as untrusted input; anything else is refused and the connection closed.
/// </summary>
public sealed class PhoneRequest
{
    public string? T { get; set; }
    /// <summary>Echoed in the answer, so the phone matches answers to its requests (and times them).</summary>
    public int? N { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Id { get; set; }
    public string? Token { get; set; }
    public bool? On { get; set; }
    public int? Index { get; set; }
    /// <summary>"deck": held, not tapped (ends the program instead of closing it politely).</summary>
    public bool? Hold { get; set; }
}

/// <summary>
/// One line to the phone: "paired", "hello", "state", "ok", "error", "pong". A "state" line holds only the values that changed since the
/// last one sent on that connection (null = unchanged: never sent); a value that isn't known is -1 (numbers) or "" (text).
/// </summary>
public sealed class PhoneMessage
{
    public string T { get; set; } = "";
    public int? N { get; set; }
    public int? V { get; set; }
    public string? Error { get; set; }
    public string? Id { get; set; }
    public string? Token { get; set; }
    public string? Pc { get; set; }
    public int? Cpu { get; set; }
    public int? CpuTemp { get; set; }
    public int? Gpu { get; set; }
    public int? GpuTemp { get; set; }
    public int? RamUsedMb { get; set; }
    public int? RamTotalMb { get; set; }
    public int? Fps { get; set; }
    public bool? Gamemode { get; set; }
    public int? Profile { get; set; }
    public string[]? Profiles { get; set; }
    public string? Game { get; set; }
    public bool? Hung { get; set; }
    /// <summary>"deck": the Stream Deck's buttons (id, name, icon; never the program or its arguments).</summary>
    public PhoneDeckItem[]? Deck { get; set; }
    /// <summary>The ids of the Stream Deck buttons whose program runs.</summary>
    public string[]? Running { get; set; }
}

public sealed class PhoneDeckItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Icon { get; set; }
}

/// <summary>What the engine reads for the phone once a second while a phone is connected.</summary>
public sealed record PhoneSnapshot(int Cpu, int CpuTemp, int Gpu, int GpuTemp, int RamUsedMb, int RamTotalMb, int Fps, bool Gamemode,
    int Profile, string[] Profiles, string Game, bool Hung, string[] Running)
{
    public static readonly PhoneSnapshot Empty = new(-1, -1, -1, -1, -1, -1, -1, false, -1, [], "", false, []);

    /// <summary>The "state" line from <paramref name="last"/> (null = everything) to this; null when nothing changed.</summary>
    public PhoneMessage? Delta(PhoneSnapshot? last)
    {
        var m = new PhoneMessage { T = "state" };
        var changed = false;
        T? D<T>(T now, T? before) where T : struct { if (last is not null && EqualityComparer<T>.Default.Equals(now, before!.Value)) return null; changed = true; return now; }
        m.Cpu = D(Cpu, last?.Cpu);
        m.CpuTemp = D(CpuTemp, last?.CpuTemp);
        m.Gpu = D(Gpu, last?.Gpu);
        m.GpuTemp = D(GpuTemp, last?.GpuTemp);
        m.RamUsedMb = D(RamUsedMb, last?.RamUsedMb);
        m.RamTotalMb = D(RamTotalMb, last?.RamTotalMb);
        m.Fps = D(Fps, last?.Fps);
        m.Gamemode = D(Gamemode, last?.Gamemode);
        m.Profile = D(Profile, last?.Profile);
        m.Hung = D(Hung, last?.Hung);
        if (last is null || !Profiles.SequenceEqual(last.Profiles)) { m.Profiles = Profiles; changed = true; }
        if (last is null || Game != last.Game) { m.Game = Game; changed = true; }
        if (last is null || !Running.SequenceEqual(last.Running)) { m.Running = Running; changed = true; }
        return changed ? m : null;
    }
}

/// <summary>Source-generated JSON for the phone API (no reflection: the Native AOT engine runs it). One object per line, null fields left out.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PhoneRequest))]
[JsonSerializable(typeof(PhoneMessage))]
public sealed partial class PhoneJson : JsonSerializerContext
{
    /// <summary>A line as a request; null when it isn't one (bad JSON, wrong types).</summary>
    public static PhoneRequest? Parse(string line)
    {
        try { return JsonSerializer.Deserialize(line, Default.PhoneRequest); }
        catch (JsonException) { return null; } // not JSON or wrong types: the caller refuses it
    }

    public static string Write(PhoneMessage message) => JsonSerializer.Serialize(message, Default.PhoneMessage);
}
