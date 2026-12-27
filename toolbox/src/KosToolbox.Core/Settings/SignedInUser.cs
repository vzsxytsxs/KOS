using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace KosToolbox.Core.Settings;

/// <summary>
/// The account signed in to this Windows session: whose desktop this is. A process elevated with another account's password runs as that account in the
/// same session, so what belongs to the user (HKLM keys kept per SID) is found by the session, never by who the process runs as, and never from the request
/// that started it.
/// </summary>
static class SignedInUser
{
    static readonly Lazy<string> Mine = new(() =>
    {
        using var id = WindowsIdentity.GetCurrent();
        return Resolve(Session(SessionUserName), Session(SessionDomainName), id.Name, id.User!.Value,
            (domain, user) => ((SecurityIdentifier)new NTAccount(domain, user).Translate(typeof(SecurityIdentifier))).Value);
    }, LazyThreadSafetyMode.PublicationOnly); // a failed lookup (no domain controller) isn't kept: the next one asks again

    /// <summary>Its SID. Tests put another one in.</summary>
    internal static Func<string> Sid { get; set; } = () => Mine.Value;

    /// <summary>A session without a user (session 0: setup, services) is the process's own. Another account's name that gives no person's SID throws: nothing is written for the wrong one.</summary>
    internal static string Resolve(string? user, string? domain, string ownName, string ownSid, Func<string, string, string> lookup)
    {
        if (string.IsNullOrEmpty(user) || $@"{domain}\{user}".Equals(ownName, StringComparison.OrdinalIgnoreCase)) return ownSid;
        string sid;
        try { sid = lookup(domain ?? "", user); }
        catch (SystemException ex) { throw new InvalidOperationException($"{domain}\\{user} (signed in to this session) wasn't found: {ex.Message}", ex); }
        return IsPerson(sid) ? sid : throw new InvalidOperationException($"{domain}\\{user} (signed in to this session) isn't a user account: {sid}.");
    }

    /// <summary>A local or domain account (S-1-5-21-...) or a Microsoft Entra one (S-1-12-1-...).</summary>
    internal static bool IsPerson(string sid)
    {
        try { sid = new SecurityIdentifier(sid).Value; }
        catch (ArgumentException) { return false; }
        return sid.StartsWith("S-1-5-21-", StringComparison.Ordinal) && sid.Split('-').Length == 8 || sid.StartsWith("S-1-12-1-", StringComparison.Ordinal) && sid.Split('-').Length == 8;
    }

    const int SessionUserName = 5, SessionDomainName = 7; // WTS_INFO_CLASS

    static string? Session(int what)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, what, out var text, out _)) throw new InvalidOperationException("Windows didn't say who is signed in.", new Win32Exception()); // this server, this session
        try { return Marshal.PtrToStringUni(text); }
        finally { WTSFreeMemory(text); }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memory);
}
