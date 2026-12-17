using KosToolbox.Core.Text;
using System.Globalization;
using System.Text;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Audio;

/// <summary>
/// The file KOS Equalizer's audio processing object (toolbox/apo) reads for one endpoint:
/// %ProgramData%\TheKOS\Audio\Eq\&lt;endpoint guid&gt;.eq, one line each: "preamp -3.5" and "peak 1000 6 1.41" (type, Hz, dB, Q).
/// The folders are created admin-only (users and the audio engine's account read them); the DLL refuses a file or folder that's
/// a link or that SYSTEM/Administrators don't own, and a curve that boosts more than <see cref="MaxBoost"/> dB.
/// </summary>
public static class EqSettingsFile
{
    /// <summary>The highest boost the DLL accepts (the curve's peak, preamp included); the same number is in KosEqApo.cpp.</summary>
    public const double MaxBoost = 24;

    /// <summary>A flat file: the effect passes the sound through unchanged.</summary>
    public const string FlatText = "# KOS Equalizer: flat\r\n";

    /// <summary>The volume leveler's targets (dB RMS) the DLL takes ("leveler -20"); the same numbers are in toolbox/apo/Leveler.h.</summary>
    public const double LevelerMin = -40, LevelerMax = -6;

    public static string AudioDirectory => Path.Combine(AppPaths.TheKosRoot, "Audio");
    public static string Directory => Path.Combine(AudioDirectory, "Eq");

    /// <summary>
    /// The endpoint's GUID as the DLL names its file (its ConfigPath): what follows the id's last '.', hex digits and '-' only,
    /// lower case. "{0.0.0.00000000}.{3718CD90-...}" → "3718cd90-...".
    /// </summary>
    public static string FileName(string endpointId)
    {
        var dot = endpointId.LastIndexOf('.');
        var guid = dot < 0 ? endpointId : endpointId[(dot + 1)..];
        var name = new StringBuilder();
        foreach (var c in guid)
            if (name.Length < 60 && (char.IsAsciiHexDigit(c) || c == '-')) name.Append(char.ToLowerInvariant(c));
        return name.ToString();
    }

    public static string PathFor(string endpointId) => Path.Combine(Directory, FileName(endpointId) + ".eq");

    static string TypeName(EqFilterType t) => t switch
    {
        EqFilterType.LowShelf => "lowshelf", EqFilterType.HighShelf => "highshelf", EqFilterType.LowPass => "lowpass",
        EqFilterType.HighPass => "highpass", EqFilterType.Notch => "notch", EqFilterType.BandPass => "bandpass", _ => "peak",
    };

    /// <summary>The file's text for a profile: the preamp, then each enabled band; invariant numbers, CRLF.</summary>
    public static string Format(EqProfile p)
    {
        var text = new StringBuilder();
        // The name only as a comment, printable ASCII: a line break in it can't add a line of its own.
        text.Append(CultureInfo.InvariantCulture, $"# KOS Equalizer: {new string(p.Name.Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray())}\r\n");
        text.Append(CultureInfo.InvariantCulture, $"preamp {p.Preamp:0.###}\r\n");
        foreach (var b in p.Bands.Where(b => b.Enabled))
            text.Append(CultureInfo.InvariantCulture, $"{TypeName(b.Type)} {b.Frequency:0.###} {b.Gain:0.###} {b.Q:0.####}\r\n");
        return text.ToString();
    }

    /// <summary>
    /// The whole file: the profile (null: flat), then the volume leveler's line when it's on (<paramref name="leveler"/>: its target
    /// in dB RMS). Without that line (every file written before the leveler existed) the leveler is off.
    /// </summary>
    public static string Text(EqProfile? profile, double? leveler, string mic = "") =>
        (profile is null ? FlatText : Format(profile)) + (leveler is { } target ? string.Create(CultureInfo.InvariantCulture, $"leveler {target:0.#}\r\n") : "") + mic;

    /// <summary>KOS Mic's ranges as the DLL takes them (toolbox/apo/KosEqApo.cpp ParseLine and Mic.h).</summary>
    public const double DenoiseMin = 1, DenoiseMax = 100, GateThresholdMin = -80, GateThresholdMax = 0, GateAttackMin = 0.1, GateAttackMax = 100,
        GateHoldMax = 2000, GateReleaseMin = 1, GateReleaseMax = 3000;

    /// <summary>
    /// KOS Mic's lines ("denoise 90", "gate -50 5 200 150"), each value clamped to what the DLL takes; null leaves that one off.
    /// The DLL reads them on a recording device only.
    /// </summary>
    public static string MicText(double? denoise, (double Threshold, double Attack, double Hold, double Release)? gate)
    {
        var text = new StringBuilder();
        if (denoise is { } d) text.Append(CultureInfo.InvariantCulture, $"denoise {Math.Clamp(d, DenoiseMin, DenoiseMax):0}\r\n");
        if (gate is { } g)
            text.Append(CultureInfo.InvariantCulture, $"gate {Math.Clamp(g.Threshold, GateThresholdMin, GateThresholdMax):0.#} {Math.Clamp(g.Attack, GateAttackMin, GateAttackMax):0.#} {Math.Clamp(g.Hold, 0, GateHoldMax):0} {Math.Clamp(g.Release, GateReleaseMin, GateReleaseMax):0}\r\n");
        return text.ToString();
    }

    /// <summary>Null when the DLL would take the profile; otherwise why not (invalid values or a boost above <see cref="MaxBoost"/>).</summary>
    public static string? Problem(EqProfile p) =>
        Equalizer.Problem(p) ?? (Peak(p) > MaxBoost ? Txt.EqBoostTooHigh($"{MaxBoost:0}") : null);

    /// <summary>
    /// The curve's highest point in dB, preamp included, as the DLL checks it: 1024 log-spaced points from 20 Hz up to where a band
    /// can sit (0.49 × the rate), plus each enabled band's own frequency, so a narrow band between two points isn't missed.
    /// </summary>
    public static double Peak(EqProfile p, double sampleRate = 48000)
    {
        var enabled = Enabled(p);
        var top = 0.49 * sampleRate;
        return Enumerable.Range(0, 1024).Select(i => 20 * Math.Pow(top / 20, i / 1023.0))
            .Concat(enabled.Bands.Select(b => Math.Clamp(b.Frequency, 1, top)))
            .Max(f => Equalizer.Response(enabled, f, sampleRate));
    }

    static EqProfile Enabled(EqProfile p) => new() { Name = p.Name, Preamp = p.Preamp, GraphicBands = p.GraphicBands, Bands = p.Bands.Where(b => b.Enabled).ToList() };

    /// <summary>
    /// Writes the endpoint's file (null: flat, an empty file; <paramref name="leveler"/>: the volume leveler's target, null = off)
    /// through a temporary file, and reads it back. Needs administrator: the folders are created admin-only, an existing folder
    /// that's a link or someone else's is refused.
    /// </summary>
    public static void Write(string endpointId, EqProfile? profile, double? leveler = null, string mic = "")
    {
        if (profile is not null && Problem(profile) is { } problem) throw new InvalidOperationException(problem);
        if (leveler is { } target && !(target is >= LevelerMin and <= LevelerMax))
            throw new ArgumentOutOfRangeException(nameof(leveler), $"The leveler's target is {LevelerMin:0} to {LevelerMax:0} dB.");
        if (FileName(endpointId).Length == 0) throw new ArgumentException("Not an audio endpoint id.", nameof(endpointId));
        GpuTuner.PrepareDirectory(AudioDirectory);
        GpuTuner.PrepareDirectory(Directory);
        var path = PathFor(endpointId);
        var text = Text(profile, leveler, mic);
        var tmp = $"{path}.{Environment.ProcessId}.tmp"; // KOS Equalizer and KOS Engine may write at once: each its own temporary file
        File.Delete(tmp); // an old .tmp could be a hard link to another file
        File.WriteAllText(tmp, text, Encoding.ASCII);
        File.Move(tmp, path, overwrite: true);
        if (File.ReadAllText(path, Encoding.ASCII) != text) throw new IOException($"{path} doesn't hold what was written.");
    }

    /// <summary>The endpoint's file as written, or null when there's none.</summary>
    public static string? Read(string endpointId) => File.Exists(PathFor(endpointId)) ? File.ReadAllText(PathFor(endpointId), Encoding.ASCII) : null;
}
