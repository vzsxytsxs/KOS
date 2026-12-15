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

    /// <summary>What decides whether the terminal can run without administrator rights: UAC, and the logged-in user's (Explorer's) token.</summary>
    /// <param name="UacOn">False only when EnableLUA is a DWORD 0; missing or anything else is on, as Windows reads it.</param>
    /// <param name="ConsentPromptAdmin">ConsentPromptBehaviorAdmin: 2 is "Always notify"; -1 when missing.</param>
    /// <param name="ElevationType">TokenElevationType of Explorer's token: 1 default (a standard user, or no UAC), 2 full, 3 limited (an administrator's filtered half).</param>
    public readonly record struct ShellAccount(bool UacOn, int ConsentPromptAdmin, bool Found, bool Elevated, int ElevationType);

    /// <summary>
    /// Null when the terminal may open; otherwise the phone's error code. The terminal is a security boundary only for a standard account.
    /// With UAC off the account is a full administrator's, so the terminal amounts to administrator access to the PC: it opens anyway (the
    /// user's decision, 2026-12-13; the toolbox warns, <see cref="OpensAsAdministrator"/>), but only once Explorer's token is unsplit
    /// (type 1): UAC turned off and the PC not restarted yet still has the split token, checked as UAC on. With UAC on, Explorer elevated is a full
    /// administrator's too ("term-uac-off", kept: not part of that decision); an administrator's filtered token still reaches the
    /// administrator half (a silent RunAs at "Never notify", auto-elevating programs at the default level), so only "Always notify" is taken
    /// ("term-admin-account"). No user signed in: "term-failed".
    /// </summary>
    public static string? AccountProblem(ShellAccount a) =>
        !a.Found ? "term-failed"
        : !a.UacOn && a.ElevationType == 1 ? null
        : a.Elevated || a.ElevationType == 2 ? "term-uac-off"
        : a.ElevationType == 3 && a.ConsentPromptAdmin != 2 ? "term-admin-account"
        : null;

    /// <summary>The terminal opens for a full administrator's account (UAC off): the toolbox's warning next to its switch.</summary>
    public static bool OpensAsAdministrator(ShellAccount a) => AccountProblem(a) is null && !a.UacOn && a.Elevated;
    /// <summary>The signed-in account is an administrator's: elevated, or a split token (UAC on, or off without a restart yet). A standard
    /// user's token is neither. Unread counts as one, so the question before turning the terminal on never understates it.</summary>
    public static bool AdministratorAccount(ShellAccount a) => !a.Found || a.Elevated || a.ElevationType != 1;

    /// <summary>EnableLUA as Windows reads it: only a DWORD 0 turns UAC off; missing, another type or another number is on.</summary>
    internal static bool UacOnFrom(object? enableLua) => enableLua is not int l || l != 0;

    /// <summary>Reads UAC's settings and the token of the shell's process (Explorer) as it is now.</summary>
    public static ShellAccount ReadAccount()
    {
        bool lua; int consent;
        using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
        {
            lua = UacOnFrom(key?.GetValue("EnableLUA"));
            consent = key?.GetValue("ConsentPromptBehaviorAdmin") is int c ? c : -1;
        }
        var shell = GetShellWindow();
        if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out var pid) == 0) return new(lua, consent, false, false, 0);
        var process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (process == IntPtr.Zero) return new(lua, consent, false, false, 0);
        try
        {
            if (!OpenProcessToken(process, 0x0008, out var token)) return new(lua, consent, false, false, 0); // TOKEN_QUERY
            try
            {
                if (!GetTokenInformation(token, 20, out var elevated, 4, out _) || !GetTokenInformation(token, 18, out var type, 4, out _)) // TokenElevation, TokenElevationType
                    return new(lua, consent, false, false, 0);
                return new(lua, consent, true, elevated != 0, type);
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [System.Runtime.InteropServices.DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [System.Runtime.InteropServices.DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int cls, out int value, int length, out int returned);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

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
