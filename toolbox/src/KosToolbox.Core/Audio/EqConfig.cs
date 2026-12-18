using System.Text.Json;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;

namespace KosToolbox.Core.Audio;

/// <summary>One device's profiles in KOS Equalizer.</summary>
public sealed class EqDevice
{
    public string EndpointId { get; set; } = "";
    public string Name { get; set; } = "";
    public List<EqProfile> Profiles { get; set; } = new();
    /// <summary>The profile it plays (by name); null = flat.</summary>
    public string? Active { get; set; }
    /// <summary>The profile it plays while gamemode is on; null = the active one stays.</summary>
    public string? Gamemode { get; set; }

    /// <summary>The volume leveler after the equalizer, whatever profile plays; off by default (and in configs saved before it existed).</summary>
    public bool Leveler { get; set; }
    /// <summary>The level the leveler brings the sound toward, dB RMS (<see cref="EqSettingsFile.LevelerMin"/> to <see cref="EqSettingsFile.LevelerMax"/>).</summary>
    public double LevelerTarget { get; set; } = DefaultLevelerTarget;
    public const double DefaultLevelerTarget = -20;

    /// <summary>The leveler's target as the settings file takes it; null = off.</summary>
    public double? LevelerOn() => Leveler ? Math.Clamp(LevelerTarget, EqSettingsFile.LevelerMin, EqSettingsFile.LevelerMax) : null;

    /// <summary>KOS Mic's noise suppression on a recording device, whatever profile plays; off by default. Strength: 1 to 100 %.</summary>
    public bool Denoise { get; set; }
    public double DenoiseStrength { get; set; } = 90;
    /// <summary>KOS Mic's noise gate on a recording device; off by default. Threshold dB, attack, hold and release ms.</summary>
    public bool Gate { get; set; }
    public double GateThreshold { get; set; } = -50;
    public double GateAttack { get; set; } = 5;
    public double GateHold { get; set; } = 200;
    public double GateRelease { get; set; } = 150;

    /// <summary>
    /// KOS Mic's lines for the settings file, clamped to what the DLL takes; "" on a playback device (its id starts "{0.0.0.", a
    /// recording one's "{0.0.1.") or with both off.
    /// </summary>
    public string MicOn() => !EndpointId.StartsWith("{0.0.1.", StringComparison.Ordinal) ? "" : EqSettingsFile.MicText(Denoise ? DenoiseStrength : null,
        Gate ? (GateThreshold, GateAttack, GateHold, GateRelease) : null);

    public EqProfile? Find(string? name) => name is null ? null : Profiles.FirstOrDefault(p => p.Name == name);

    /// <summary>
    /// What it plays now: during gamemode the game's profile (<paramref name="game"/>: the device's own by that name, else a built-in
    /// preset), else its gamemode profile (when it has one), else the active one; null = flat.
    /// </summary>
    public EqProfile? Playing(bool gamemode, string? game = null) =>
        (gamemode && game is not null ? Find(game) ?? EqPresets.Find(game) : null) ?? (gamemode ? Find(Gamemode) : null) ?? Find(Active);
}

/// <summary>
/// KOS Equalizer's profiles per device: %ProgramData%\TheKOS\Audio\equalizer.json (admin-only; written by KOS Equalizer, read by
/// KOS Engine, which switches each device to its gamemode profile and back).
/// </summary>
public sealed class EqConfig
{
    public List<EqDevice> Devices { get; set; } = new();

    public static string FilePath => Path.Combine(EqSettingsFile.AudioDirectory, "equalizer.json");
    /// <summary>Exists while KOS Engine has the gamemode profiles playing.</summary>
    static string GamemodeMarker => Path.Combine(EqSettingsFile.AudioDirectory, "gamemode.on");

    /// <summary>Whether the gamemode profiles are playing now (KOS Engine applied them and hasn't switched back).</summary>
    public static bool GamemodeOn => File.Exists(GamemodeMarker);

    /// <summary>The profile of the game that turned gamemode on (the marker's text; empty = none), so an edit in KOS Equalizer during the
    /// game keeps playing it. At most 60 characters are taken.</summary>
    public static string? GamemodeGame
    {
        get
        {
            try
            {
                using var f = new FileStream(GamemodeMarker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var buffer = new byte[240];
                var n = f.Read(buffer, 0, buffer.Length);
                var text = System.Text.Encoding.UTF8.GetString(buffer, 0, n).Trim();
                return text.Length is > 0 and <= 60 ? text : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Exists while KOS Equalizer's master switch is off: every device it's on for plays flat; the profiles stay.</summary>
    static string BypassMarker => Path.Combine(EqSettingsFile.AudioDirectory, "bypass.on");
    public static bool Bypassed => File.Exists(BypassMarker);

    /// <summary>
    /// The master switch. Off (<paramref name="bypass"/>): every device KOS Equalizer is on for is written flat at once (the effect
    /// reloads its file: no audio restart, the registration stays); on: each plays its profile again. The marker goes first, so a
    /// failure halfway leaves the next write (Play, Apply) doing the same. Returns the devices whose file doesn't hold what they
    /// should play (read back); empty when every one does. The gamemode marker is KOS Engine's: left as it is.
    /// </summary>
    public static List<string> SetBypass(bool bypass) => Locked(() =>
    {
        GpuTuner.PrepareDirectory(EqSettingsFile.AudioDirectory); // refuses a link or someone else's folder
        if (bypass) File.WriteAllText(BypassMarker, "");
        else File.Delete(BypassMarker);
        var gamemode = GamemodeOn;
        Switch(gamemode, gamemode ? GamemodeGame : null);
        return Load().Devices.Where(d => EqSettingsFile.Read(d.EndpointId) is { } now
                && now != (bypass ? EqSettingsFile.FlatText : EqSettingsFile.Text(d.Playing(gamemode, gamemode ? GamemodeGame : null), d.LevelerOn(), d.MicOn())))
            .Select(d => d.Name).ToList();
    });

    /// <summary>
    /// KOS Equalizer and KOS Engine both write the settings files and the markers: one at a time, with the markers read inside, so
    /// a gamemode switch can't land between reading them and writing. Any user can create a Global\ mutex, so one that can't be
    /// opened or is held past 10 s is gone around rather than waited on.
    /// </summary>
    static T Locked<T>(Func<T> work)
    {
        Mutex? mutex = null;
        var taken = false;
        try
        {
            mutex = new Mutex(false, @"Global\KosEqualizer.Switch");
            try { taken = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { taken = true; } // its holder died: ours now
            if (!taken) Log.Warn("Equalizer: another change held the lock for 10 s; going ahead without it.");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            Log.Warn($"Equalizer: the change lock can't be used ({ex.Message}); going ahead without it.");
        }
        try { return work(); }
        finally
        {
            if (taken) mutex!.ReleaseMutex();
            mutex?.Dispose();
        }
    }

    /// <summary>The config (empty when there's none); throws when it can't be trusted or read, so a save never replaces it with an empty one.</summary>
    public static EqConfig Load()
    {
        if (!File.Exists(FilePath)) return new EqConfig();
        if ((GpuTuner.FolderProblem(AppPaths.TheKosRoot, EqSettingsFile.AudioDirectory) ?? ToolDiscovery.OwnerProblem(FilePath)) is { } problem)
            throw new InvalidOperationException(problem);
        return JsonSerializer.Deserialize(File.ReadAllText(FilePath), KosJson.Default.EqConfig) ?? new EqConfig();
    }

    /// <summary>Saves it (administrator: the folder is admin-only).</summary>
    public void Save()
    {
        GpuTuner.PrepareDirectory(EqSettingsFile.AudioDirectory);
        File.Delete(FilePath + ".tmp"); // an old .tmp could be a hard link to another file
        JsonFile.Save(FilePath, this, KosJson.Default.EqConfig);
    }

    /// <summary>The device's entry, added when it has none; its name is kept current.</summary>
    public EqDevice Device(string endpointId, string name)
    {
        var d = Devices.FirstOrDefault(d => string.Equals(d.EndpointId, endpointId, StringComparison.OrdinalIgnoreCase));
        if (d is null) Devices.Add(d = new EqDevice { EndpointId = endpointId });
        d.Name = name;
        return d;
    }

    /// <summary>
    /// KOS Equalizer after a change to a device's profiles (save the config first): what the device should play now goes to its
    /// settings file, the gamemode profile while KOS Engine has gamemode on, flat while the master switch is off. Nothing when
    /// KOS Equalizer isn't on for the device. Throws when the profile can't be played (<see cref="EqSettingsFile.Problem"/>) or the
    /// file can't be written.
    /// </summary>
    public static void Play(EqDevice device) => Locked(() =>
    {
        if (EqSettingsFile.Read(device.EndpointId) is not null)
        {
            var bypassed = Bypassed;
            EqSettingsFile.Write(device.EndpointId, bypassed ? null : device.Playing(GamemodeOn, GamemodeGame), bypassed ? null : device.LevelerOn(),
                bypassed ? "" : device.MicOn());
        }
        return 0;
    });

    /// <summary>
    /// KOS Engine at a gamemode switch (and at its start, with off: a gamemode it didn't end): every device KOS Equalizer is on for
    /// (it has a settings file) gets what it should play now (flat while the master switch is off), then the gamemode marker.
    /// Returns the devices written; one that fails is logged and skipped. <paramref name="game"/>: the profile of the game that turned
    /// gamemode on (written into the marker, so KOS Equalizer keeps playing it), null = each device's gamemode profile.
    /// </summary>
    public static int Apply(bool gamemode, string? game = null) => Locked(() =>
    {
        var written = Switch(gamemode, gamemode ? game : null);
        if (!Directory.Exists(EqSettingsFile.AudioDirectory)) return written; // KOS Equalizer never ran: nothing to mark
        GpuTuner.PrepareDirectory(EqSettingsFile.AudioDirectory); // refuses a link or someone else's folder
        if (gamemode) File.WriteAllText(GamemodeMarker, game ?? "");
        else File.Delete(GamemodeMarker);
        return written;
    });

    /// <summary>Writes each device what it plays now; only a file whose text differs. Inside <see cref="Locked"/>.</summary>
    static int Switch(bool gamemode, string? game)
    {
        var written = 0;
        var bypassed = Bypassed;
        foreach (var d in Load().Devices)
        {
            if (EqSettingsFile.Read(d.EndpointId) is not { } now) continue; // not on for this device
            var profile = bypassed ? null : d.Playing(gamemode, game);
            var leveler = bypassed ? null : d.LevelerOn();
            var mic = bypassed ? "" : d.MicOn();
            if (now == EqSettingsFile.Text(profile, leveler, mic)) continue;
            try
            {
                EqSettingsFile.Write(d.EndpointId, profile, leveler, mic);
                written++;
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Equalizer: {d.Name} couldn't switch to {profile?.Name ?? "flat"}: {ex.Message}");
                // A profile that can't be played (saved past +24 dB, say): flat rather than the other profile staying on.
                if (profile is not null)
                    try { EqSettingsFile.Write(d.EndpointId, null, leveler, mic); written++; Log.Warn($"Equalizer: {d.Name} plays flat instead."); }
                    catch (Exception flat) when (flat is IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Warn($"Equalizer: {d.Name} couldn't go flat either: {flat.Message}"); }
            }
        }
        return written;
    }
}
