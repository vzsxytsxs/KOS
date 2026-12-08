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

    const int MaxLines = 512;

    /// <summary>
    /// Runs the probe (KOS Governor's Replay page; a few hundred ms) as the engine runs KosReplay.exe: as the logged-in user without
    /// administrator rights, in a job that ends it, answering over a pipe only that user may open (<see cref="PhoneTerminalProcess"/>),
    /// at most <see cref="MaxLines"/> lines of at most <see cref="ReplayHost.MaxLine"/> bytes, 15 s. A missing or untrusted program is an
    /// error, not a throw.
    /// </summary>
    public static ReplayProbe Run(string? exe)
    {
        if (exe is null || !File.Exists(exe)) return new([], [], [], "KosReplay.exe isn't installed with KOS Engine.");
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(exe) is { } owner) return new([], [], [], owner);
        try
        {
            var name = "KOS-replay-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            using var output = PhoneTerminalProcess.Pipe(name, System.IO.Pipes.PipeDirection.In, System.Security.Principal.WindowsIdentity.GetCurrent().User!);
            var (job, pid) = PhoneTerminalProcess.StartInJob(exe, $"\"{exe}\" --probe --pipe-out {name}", Path.GetDirectoryName(exe)!, "KOS Replay's probe");
            using (job) // closed: the probe ends with it, answered or not
            {
                PhoneTerminalProcess.Accept(output, pid);
                var lines = new List<string>();
                var read = ReplayHost.OwnThread(() => ReplayHost.ReadLines(output, l => { if (lines.Count < MaxLines) lines.Add(l); }));
                if (!read.Wait(15_000)) return new([], [], [], "KosReplay.exe didn't answer.");
                return Parse(lines);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new([], [], [], $"KosReplay.exe couldn't run: {ex.Message}");
        }
        catch (AggregateException ex) when (ex.InnerException is IOException or ObjectDisposedException)
        {
            return new([], [], [], $"KosReplay.exe couldn't run: {ex.InnerException.Message}");
        }
    }
}
