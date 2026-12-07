using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Phone;

public enum PinResult { Ok, Off, NotAllowed, NoPin, Locked, Wrong }

/// <summary>
/// The phone's terminal rules (docs/phone-api.md): off by default with its own switch, only for phones allowed in the toolbox, a PIN set on
/// the PC (kept as PBKDF2-SHA256 with a salt, compared in constant time), wrong PINs counted per phone and saved (a reconnection doesn't
/// reset them) with a lock after <see cref="MaxPinFailures"/>, and a history of everything run, written before it runs.
/// </summary>
public static class PhoneTerminal
{
    public const int MinPin = 6, MaxPin = 12, MaxPinFailures = 5, Iterations = 210_000, MaxCommand = 900;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15), IdleTime = TimeSpan.FromMinutes(5);

    public static string HistoryPath => Path.Combine(PhoneApi.Directory, "terminal-history.log");

    /// <summary>Null when <paramref name="pin"/> can be the PIN (6 to 12 digits).</summary>
    public static string? PinProblem(string? pin) =>
        pin is { Length: >= MinPin and <= MaxPin } && pin.All(char.IsAsciiDigit) ? null : Text.Txt.TermPinProblem(MinPin, MaxPin);

    /// <summary>Sets the PIN (only its salted hash is kept) and clears every phone's wrong attempts; returns why not, or null.</summary>
    public static string? SetPin(PhoneApiState state, string? pin)
    {
        if (PinProblem(pin) is { } problem) return problem;
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin!), salt, Iterations, HashAlgorithmName.SHA256, 32);
        state.TerminalPin = $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
        foreach (var d in state.Devices) (d.PinFailures, d.PinLockedUntilUtc) = (0, default);
        return null;
    }

    /// <summary>
    /// A phone opens the terminal with <paramref name="pin"/>: the terminal must be on, the phone allowed, a PIN set and the phone not
    /// locked. A wrong PIN is counted; the <see cref="MaxPinFailures"/>th locks the phone for <see cref="LockTime"/>. A right one clears the count.
    /// </summary>
    public static PinResult CheckPin(PhoneApiState state, string deviceId, string? pin, DateTime now)
    {
        if (!state.TerminalEnabled) return PinResult.Off;
        var device = state.Devices.FirstOrDefault(d => d.Id == deviceId);
        if (device is not { Terminal: true }) return PinResult.NotAllowed;
        if (state.TerminalPin is not { } saved) return PinResult.NoPin;
        if (now < device.PinLockedUntilUtc) return PinResult.Locked;
        if (Matches(saved, pin))
        {
            device.PinFailures = 0;
            return PinResult.Ok;
        }
        if (++device.PinFailures >= MaxPinFailures) (device.PinFailures, device.PinLockedUntilUtc) = (0, now + LockTime);
        return PinResult.Wrong;
    }

    /// <summary>Whether the terminal may stay open for that phone (on, and the phone still allowed): checked again whenever the state changes.</summary>
    public static bool StillAllowed(PhoneApiState state, string deviceId) => state.TerminalEnabled && state.Devices.Any(d => d.Id == deviceId && d.Terminal);

    static bool Matches(string saved, string? pin)
    {
        var parts = saved.Split('$');
        if (pin is not { Length: > 0 and <= 64 } || parts is not ["pbkdf2-sha256", var iterations, var salt, var hash] || !int.TryParse(iterations, out var n) || n < 1) return false;
        try
        {
            var expected = Convert.FromBase64String(hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), Convert.FromBase64String(salt), n, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }

    /// <summary>A line the phone sends to the terminal: at most <see cref="MaxCommand"/> characters, no control characters but tabs; null otherwise.</summary>
    public static string? CleanCommand(string? text) =>
        text is { Length: <= MaxCommand } && !text.Any(c => char.IsControl(c) && c != '\t') ? text : null;

    // ---------- history ----------

    public const int HistoryFileBytes = 1024 * 1024, HistoryFiles = 10;

    /// <summary>
    /// Appends one line (UTC time, phone, what; tabs kept, other control characters as '?') to the history before what it describes runs.
    /// The file is created readable by SYSTEM and Administrators only; past 1 MB it moves to .1, .1 to .2 and so on, up to
    /// <see cref="HistoryFiles"/> files (10 MB): only the oldest beyond that is dropped, and that is logged.
    /// </summary>
    public static void Record(string deviceName, string deviceId, string what, DateTime now) => Append(HistoryPath, deviceName, deviceId, what, now);

    internal static void Append(string path, string deviceName, string deviceId, string what, DateTime now, int fileBytes = HistoryFileBytes)
    {
        var text = new string(what.Select(c => char.IsControl(c) && c != '\t' ? '?' : c).ToArray());
        var line = $"{now:yyyy-MM-ddTHH:mm:ssZ}\t{deviceName}\t{deviceId}\t{text}\r\n";
        if (File.Exists(path) && new FileInfo(path).Length > fileBytes) Rotate(path);
        using var file = new FileInfo(path).Create(FileMode.Append, FileSystemRights.AppendData | FileSystemRights.Synchronize, FileShare.ReadWrite, 4096, FileOptions.WriteThrough, Private());
        file.Write(Encoding.UTF8.GetBytes(line));
    }

    static void Rotate(string path)
    {
        var oldest = $"{path}.{HistoryFiles - 1}";
        if (File.Exists(oldest)) Log.Warn($"Phone API: the terminal history's oldest file ({HistoryFiles - 1} MB back) was dropped to make room.");
        for (var i = HistoryFiles - 1; i > 1; i--)
            if (File.Exists($"{path}.{i - 1}")) File.Move($"{path}.{i - 1}", $"{path}.{i}", overwrite: true);
        File.Move(path, path + ".1", overwrite: true);
    }

    /// <summary>The last <paramref name="count"/> history lines, newest last; none when there is no history yet. Read while the engine may write it.</summary>
    public static IReadOnlyList<HistoryLine> History(int count = 200)
    {
        if (!File.Exists(HistoryPath)) return [];
        if (PhoneApi.Problem() is { } problem) throw new InvalidOperationException(problem);
        return ReadLast(HistoryPath, count);
    }

    internal static List<HistoryLine> ReadLast(string path, int count)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
        var lines = new Queue<string>();
        while (reader.ReadLine() is { } l) { lines.Enqueue(l); if (lines.Count > count) lines.Dequeue(); }
        return lines.Select(Parse).OfType<HistoryLine>().ToList();
    }

    /// <summary>
    /// Whether UAC is on (EnableLUA 1). Off, the logged-in user's account is a full administrator's, so the terminal can't run without
    /// administrator rights and KOS Engine refuses to open it (the toolbox says why).
    /// </summary>
    public static bool UacOn()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
        return key?.GetValue("EnableLUA") is int lua && lua != 0;
    }

    public sealed record HistoryLine(DateTime Utc, string Device, string DeviceId, string What);

    internal static HistoryLine? Parse(string line)
    {
        var p = line.Split('\t', 4);
        return p.Length == 4 && DateTime.TryParse(p[0], null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t)
            ? new HistoryLine(t, p[1], p[2], p[3]) : null;
    }

    static FileSecurity Private()
    {
        var security = new FileSecurity();
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        security.SetOwner(admins);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
