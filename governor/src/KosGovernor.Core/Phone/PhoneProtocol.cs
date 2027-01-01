using System.Text.Json;
using System.Text.Json.Serialization;

namespace KosGovernor.Core;

/// <summary>
/// One line from the phone (docs/phone-api.md). The closed list of what it may ask: "pair", "auth", "gamemode", "profile", "deck", "option", "devices", "device", "term-open", "term-in", "term-close", "ping";
/// version 2 adds "games", "cover", "play", "power", "audio", "volume", "mute", "output", "media", "shot"; version 3 adds "type"; version 4 adds "auth" with "link" (the background connection, whose own list is <see cref="PhoneLinkLine"/>).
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
    /// <summary>"option": one of <see cref="PhoneOptions"/>'s names and its new value.</summary>
    public string? Key { get; set; }
    public int? Value { get; set; }
    /// <summary>"device" lighting: the colour, 0xRRGGBB.</summary>
    public int? Color { get; set; }
    /// <summary>"term-open": the terminal PIN set on the PC.</summary>
    public string? Pin { get; set; }
    /// <summary>"term-in": one line for the terminal.</summary>
    public string? Text { get; set; }
    /// <summary>"power": shutdown, restart, sleep or lock.</summary>
    public string? Action { get; set; }
    /// <summary>"volume"/"mute": a program's audio id (null = the default output).</summary>
    public string? App { get; set; }
    /// <summary>"type": the phone confirmed its field (Enter).</summary>
    public bool? Enter { get; set; }
    /// <summary>"auth": this is the app's background connection, for the phone's panel.</summary>
    public bool? Link { get; set; }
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
    /// <summary>The game's last frame time from RTSS, in µs.</summary>
    public int? FrameTimeUs { get; set; }
    public int? VramUsedMb { get; set; }
    public int? VramTotalMb { get; set; }
    public int? GpuClockMhz { get; set; }
    public bool? Gamemode { get; set; }
    public int? Profile { get; set; }
    public string[]? Profiles { get; set; }
    public string? Game { get; set; }
    /// <summary>The profile of the game that turned gamemode on with settings of its own ("" = the active profile).</summary>
    public string? GameProfile { get; set; }
    public bool? Hung { get; set; }
    /// <summary>"deck": the Stream Deck's buttons (id, name, icon; never the program or its arguments).</summary>
    public PhoneDeckItem[]? Deck { get; set; }
    /// <summary>The ids of the Stream Deck buttons whose program runs.</summary>
    public string[]? Running { get; set; }
    /// <summary>What the thread director does now (gamemode with a game it directs; inactive otherwise).</summary>
    public PhoneDirector? Director { get; set; }
    /// <summary>The gamemode and thread director options of the active profile (<see cref="PhoneOptions"/>): name → 0/1 or the number.</summary>
    public Dictionary<string, int>? Options { get; set; }
    /// <summary>The options on in the profile that the engine holds off now (anti-cheat compatibility).</summary>
    public string[]? Held { get; set; }
    /// <summary>"hello": each option's group, name and explanation as KOS Governor's Gamemode page shows them (Txt), so the two never differ.</summary>
    public PhoneOptionText[]? OptionTexts { get; set; }
    /// <summary>"devices" (all, the answer to "devices") or "device" (one, after a change): the supported peripherals.</summary>
    public PhonePeripheral[]? Devices { get; set; }
    /// <summary>"term-out": the terminal's output.</summary>
    public string? Text { get; set; }

    // ---------- version 2 ----------
    /// <summary>"hello": the MAC address of the adapter the phone connected through (Wake-on-LAN), "" unknown; whether power from the
    /// phone is on; whether screenshots from the phone are on.</summary>
    public string? Mac { get; set; }
    public bool? Power { get; set; }
    public bool? Shot { get; set; }
    /// <summary>"hello": whether saving a clip from the phone is on.</summary>
    public bool? Clip { get; set; }
    /// <summary>"state": the library id of the game that turned gamemode on ("" none).</summary>
    public string? GameId { get; set; }
    /// <summary>"state": whether KOS Engine's instant replay is recording now (the phone's "Save clip" button).</summary>
    public bool? Replay { get; set; }
    /// <summary>"state", version 3: couch mode has a text field open and waits for text, and what it is for ("" closed).</summary>
    public bool? Typing { get; set; }
    public string? TypingLabel { get; set; }
    /// <summary>"games": the library.</summary>
    public PhoneGame[]? Games { get; set; }
    /// <summary>"cover"/"shot": a JPEG, base64; "shot": its size and the saved file's name.</summary>
    public string? Image { get; set; }
    public int? W { get; set; }
    public int? H { get; set; }
    public string? File { get; set; }
    /// <summary>"audio": the default output's volume (0-100) and mute, the outputs, the programs playing sound.</summary>
    public int? Volume { get; set; }
    public bool? Muted { get; set; }
    public PhoneAudioOutput[]? Outputs { get; set; }
    public PhoneAudioApp[]? Apps { get; set; }
    /// <summary>"session": minutes, average FPS and 1 % low (-1 unknown) and the report's one line; game, cpuTemp, gpuTemp above.</summary>
    public int? Minutes { get; set; }
    public int? Low1 { get; set; }
    public string? Summary { get; set; }

    // ---------- version 4: the phone's panel ----------
    /// <summary>"hello", "panel": whether the toolbox's phone panel is on.</summary>
    public bool? Panel { get; set; }
    /// <summary>"l-ring", "l-dnd": on or off; "l-media": playpause or next.</summary>
    public bool? On { get; set; }
    public string? Key { get; set; }

    // ---------- version 5 ----------
    /// <summary>"l-file": the file that comes; "l-got": the picture's bytes the PC has.</summary>
    public string? Name { get; set; }
    public long? Size { get; set; }
    /// <summary>"l-data": the file's next bytes, base64.</summary>
    public string? Data { get; set; }
}

/// <summary>A library game for the phone: its id (an added game's as a hash, never its path), name, launcher, last played (Unix seconds, 0
/// unknown) and its own Governor profile ("" = the active one).</summary>
public sealed class PhoneGame
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Launcher { get; set; } = "";
    public long LastPlayed { get; set; }
    public string Profile { get; set; } = "";
}

public sealed class PhoneAudioOutput
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Default { get; set; }
}

public sealed class PhoneAudioApp
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Volume { get; set; }
    public bool Muted { get; set; }
}

/// <summary>A screenshot for the phone: the JPEG, its size and the name of the file saved as usual.</summary>
public sealed record PhoneShot(byte[] Jpeg, int Width, int Height, string File);

/// <summary>The thread director for the phone: the game, its cores, its busiest threads and where they run, and what it moved.</summary>
public sealed class PhoneDirector
{
    public const int MaxThreads = 8, MaxMoved = 12, MaxHistory = 5, MaxCores = 128;
    public bool Active { get; set; }
    public string Game { get; set; } = "";
    /// <summary>The game's cores (CPU list text) and whether it is widened to the others now.</summary>
    public string Cores { get; set; } = "";
    public bool Widened { get; set; }
    /// <summary>The game's load on its cores, in %.</summary>
    public int Load { get; set; }
    /// <summary>It widens to every core at <see cref="WidenAt"/> % for <see cref="WidenSeconds"/> s; <see cref="HotSeconds"/> counted so far.</summary>
    public int WidenAt { get; set; }
    public int WidenSeconds { get; set; }
    public int HotSeconds { get; set; }
    /// <summary>Each logical processor as KOS Governor's Director page shows it (Game, Own, Free, Avoided, Other).</summary>
    public PhoneDirectorCore[] Grid { get; set; } = [];
    public PhoneDirectorThread[] Threads { get; set; } = [];
    /// <summary>Programs moved off the game's cores, and programs whose realtime priority was lowered.</summary>
    public string[] Moved { get; set; } = [];
    public string[] Lowered { get; set; } = [];
    public string[] History { get; set; } = [];

    /// <summary>The phone's view of the engine's snapshot (null or inactive: an inactive director).</summary>
    public static PhoneDirector From(DirectorSnapshot? s)
    {
        if (s is not { Active: true }) return new PhoneDirector();
        var own = s.Cores.Where(c => c.Role == "Own" && c.Tid is not null).ToDictionary(c => c.Tid!.Value, c => c.Cpu);
        return new PhoneDirector
        {
            Active = true, Game = s.Game, Cores = s.GameCores, Widened = s.Widened, Load = (int)Math.Round(Math.Clamp(s.Load, 0, 1) * 100),
            WidenAt = (int)Math.Round(Math.Clamp(s.WidenAt, 0, 1) * 100), WidenSeconds = (int)Math.Round(Math.Max(0, s.WidenSeconds)),
            HotSeconds = (int)Math.Round(Math.Clamp(s.HotSeconds, 0, Math.Max(0, s.WidenSeconds))),
            Grid = s.Cores.OrderBy(c => c.Cpu).Take(MaxCores)
                .Select(c => new PhoneDirectorCore { Cpu = c.Cpu, Role = c.Role, Busy = (int)Math.Round(Math.Clamp(c.Busy, 0, 1) * 100), Thread = c.Thread ?? "" })
                .ToArray(),
            Threads = s.Threads.OrderByDescending(t => t.Busy).Take(MaxThreads)
                .Select(t => new PhoneDirectorThread { Tid = t.Tid, Name = t.Name ?? "", Busy = (int)Math.Round(Math.Clamp(t.Busy, 0, 1) * 100), Cpu = own.TryGetValue(t.Tid, out var cpu) ? cpu : -1, Decision = t.Decision })
                .ToArray(),
            Moved = s.Moved.Take(MaxMoved).ToArray(),
            Lowered = s.Lowered.Take(MaxMoved).ToArray(),
            History = s.History.TakeLast(MaxHistory).Select(e => $"{e.Time.ToLocalTime():HH:mm:ss} {e.Text}").ToArray(),
        };
    }
}

/// <summary>One of the game's busiest threads: its share of a core (%), the core of its own (-1: none) and what the director decided.</summary>
public sealed class PhoneDirectorThread
{
    public int Tid { get; set; }
    public string Name { get; set; } = "";
    public int Busy { get; set; }
    public int Cpu { get; set; } = -1;
    public string Decision { get; set; } = "";
}

/// <summary>One logical processor of the director's grid: its role, its load (%) and, for a core of its own, the thread's name.</summary>
public sealed class PhoneDirectorCore
{
    public int Cpu { get; set; }
    public string Role { get; set; } = "";
    public int Busy { get; set; }
    public string Thread { get; set; } = "";
}

public sealed class PhoneOptionText
{
    public string Key { get; set; } = "";
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public string Help { get; set; } = "";
}

public sealed class PhoneDeckItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Icon { get; set; }
}

/// <summary>What the engine reads for the phone once a second while a phone is connected.</summary>
public sealed record PhoneSnapshot(int Cpu, int CpuTemp, int Gpu, int GpuTemp, int RamUsedMb, int RamTotalMb, int Fps, bool Gamemode,
    int Profile, string[] Profiles, string Game, bool Hung, string[] Running, PhoneDirector Director, Dictionary<string, int> Options, string[] Held,
    int FrameTimeUs = -1, int VramUsedMb = -1, int VramTotalMb = -1, int GpuClockMhz = -1, string GameProfile = "", string GameId = "", bool Replay = false,
    bool Typing = false, string TypingLabel = "")
{
    public static readonly PhoneSnapshot Empty = new(-1, -1, -1, -1, -1, -1, -1, false, -1, [], "", false, [], new PhoneDirector(), new(), []);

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
        m.FrameTimeUs = D(FrameTimeUs, last?.FrameTimeUs);
        m.VramUsedMb = D(VramUsedMb, last?.VramUsedMb);
        m.VramTotalMb = D(VramTotalMb, last?.VramTotalMb);
        m.GpuClockMhz = D(GpuClockMhz, last?.GpuClockMhz);
        m.Gamemode = D(Gamemode, last?.Gamemode);
        m.Profile = D(Profile, last?.Profile);
        m.Hung = D(Hung, last?.Hung);
        m.Replay = D(Replay, last?.Replay);
        m.Typing = D(Typing, last?.Typing);
        if (last is null || TypingLabel != last.TypingLabel) { m.TypingLabel = TypingLabel; changed = true; }
        if (last is null || !Profiles.SequenceEqual(last.Profiles)) { m.Profiles = Profiles; changed = true; }
        if (last is null || Game != last.Game) { m.Game = Game; changed = true; }
        if (last is null || GameProfile != last.GameProfile) { m.GameProfile = GameProfile; changed = true; }
        if (last is null || GameId != last.GameId) { m.GameId = GameId; changed = true; }
        if (last is null || !Running.SequenceEqual(last.Running)) { m.Running = Running; changed = true; }
        if (last is null || PhoneJson.Write(Director) != PhoneJson.Write(last.Director)) { m.Director = Director; changed = true; }
        if (last is null || !Options.OrderBy(o => o.Key).SequenceEqual(last.Options.OrderBy(o => o.Key))) { m.Options = Options; changed = true; }
        if (last is null || !Held.SequenceEqual(last.Held)) { m.Held = Held; changed = true; }
        return changed ? m : null;
    }
}

/// <summary>Source-generated JSON for the phone API (no reflection: the Native AOT engine runs it). One object per line, null fields left out.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PhoneRequest))]
[JsonSerializable(typeof(PhoneMessage))]
[JsonSerializable(typeof(PhoneDirector))]
[JsonSerializable(typeof(PhoneLinkLine))]
[JsonSerializable(typeof(PanelLine))]
[JsonSerializable(typeof(PanelAsk))]
[JsonSerializable(typeof(NoticesLine))]
public sealed partial class PhoneJson : JsonSerializerContext
{
    /// <summary>A line as a request; null when it isn't one (bad JSON, wrong types).</summary>
    public static PhoneRequest? Parse(string line)
    {
        try { return JsonSerializer.Deserialize(line, Default.PhoneRequest); }
        catch (JsonException) { return null; } // not JSON or wrong types: the caller refuses it
    }

    public static string Write(PhoneMessage message) => JsonSerializer.Serialize(message, Default.PhoneMessage);
    public static PhoneLinkLine? ParseLink(string line)
    {
        try { return JsonSerializer.Deserialize(line, Default.PhoneLinkLine); }
        catch (JsonException) { return null; } // as Parse
    }

    public static PanelAsk? ParseAsk(string line)
    {
        try { return JsonSerializer.Deserialize(line, Default.PanelAsk); }
        catch (JsonException) { return null; } // as Parse
    }

    public static string Write(NoticesLine line) => JsonSerializer.Serialize(line, Default.NoticesLine);
    public static string Write(PanelLine line) => JsonSerializer.Serialize(line, Default.PanelLine);
    public static string Write(PhoneDirector director) => JsonSerializer.Serialize(director, Default.PhoneDirector);
}
