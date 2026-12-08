using System.Diagnostics;
using System.Text;

namespace KosGovernor.Core;

/// <summary>What "KosReplay.exe --probe" found: the GPU's hardware encoders, the microphones and the programs playing sound now.</summary>
public sealed record ReplayProbe(IReadOnlyList<(string Codec, string Name)> Encoders, IReadOnlyList<(string Id, string Name)> Mics, IReadOnlyList<string> Apps, string? Error)
{
    /// <summary>Why the replay can't run here, or null: no hardware encoder means no replay (never a CPU encoder).</summary>
    public string? Unavailable => Encoders.Count > 0 ? null
        : Error ?? "This PC's GPU has no hardware video encoder that KOS can use, and the instant replay never encodes on the CPU.";

    /// <summary>The probe's lines (pure: the tests give their own). Unknown lines and bad values are skipped.</summary>
    public static ReplayProbe Parse(IEnumerable<string> lines)
    {
        var encoders = new List<(string, string)>();
        var mics = new List<(string, string)>();
        var apps = new List<string>();
        string? error = null;
        foreach (var line in lines)
        {
            var (kind, code, text) = ReplayHost.ParseLine(line);
            switch (kind)
            {
                case "encoder" when Array.IndexOf(ReplaySettings.Codecs, code) >= 0 && encoders.All(e => e.Item1 != code): encoders.Add((code, text)); break;
                case "mic" when ReplaySettings.MicProblem(code) is null && code != "default": mics.Add((code, text.Length > 0 ? text : "Microphone")); break;
                case "app" when ReplaySettings.AppProblem(code) is null && !apps.Contains(code, StringComparer.OrdinalIgnoreCase): apps.Add(code); break;
                case "error" or "unavailable": error ??= text.Length > 0 ? text : code; break;
            }
        }
        return new(encoders, mics, apps, error);
    }

    /// <summary>Runs the probe (KOS Governor's Replay page; a few hundred ms). A missing or untrusted program is an error, not a throw.</summary>
    public static ReplayProbe Run(string? exe)
    {
        if (exe is null || !File.Exists(exe)) return new([], [], [], "KosReplay.exe isn't installed with KOS Engine.");
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } owner) return new([], [], [], owner);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "--probe")
            {
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8,
            })!;
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(15_000)) { p.Kill(); return new([], [], [], "KosReplay.exe didn't answer."); }
            return Parse(output.Result.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return new([], [], [], $"KosReplay.exe couldn't run: {ex.Message}");
        }
    }
}
