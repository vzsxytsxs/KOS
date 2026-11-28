using System.Runtime.InteropServices;
using KosToolbox.Core.Firewall;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// A service SID is computed from the service name (what <c>sc showsid</c> prints), not looked up by the name "NT SERVICE\x": the lookup goes
/// through account names, which are the part that can differ on a Windows in another language.
/// </summary>
public class FirewallServiceSidTests
{
    // Read with `sc.exe showsid <name>` on the audit machine (English Windows 11). sc.exe computes it; nothing was looked up or changed.
    public static IEnumerable<object[]> Vectors() =>
    [
        ["Dnscache", "S-1-5-80-859482183-879914841-863379149-1145462774-2388618682"],
        ["TrustedInstaller", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"],
        ["EventLog", "S-1-5-80-880578595-1860270145-482643319-2788375705-1540778122"],
        ["W32Time", "S-1-5-80-4267341169-2882910712-659946508-2704364837-2204554466"],
        ["BITS", "S-1-5-80-864916184-135290571-3087830041-1716922880-4237303741"],
        ["wuauserv", "S-1-5-80-1014140700-3308905587-3330345912-272242898-93311788"],
        ["Winmgmt", "S-1-5-80-3750560858-172214265-3889451188-1914796615-4100997547"],
        ["WinDefend", "S-1-5-80-1913148863-3492339771-4165695881-2087618961-4109116736"],
        ["Spooler", "S-1-5-80-3951239711-1671533544-1416304335-3763227691-3930497994"],
    ];

    [Theory, MemberData(nameof(Vectors))]
    public void TheComputedSidIsTheOneScShowsidPrints(string service, string sid) => Assert.Equal(sid, FirewallIdentity.ComputeServiceSid(service));

    [Fact]
    public void TheNameIsUpperCasedFirstSoTheCaseOfTheNameDoesNotMatter()
    {
        Assert.Equal(FirewallIdentity.ComputeServiceSid("Dnscache"), FirewallIdentity.ComputeServiceSid("DNSCACHE"));
        Assert.Equal(FirewallIdentity.ComputeServiceSid("Dnscache"), FirewallIdentity.ComputeServiceSid("dnscache"));
    }

    [Fact]
    public void AServiceThatExistsGetsItsSidAndOtherNamesGetNone()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal("S-1-5-80-859482183-879914841-863379149-1145462774-2388618682", FirewallIdentity.ServiceSid("Dnscache"));
        Assert.Equal("S-1-5-80-859482183-879914841-863379149-1145462774-2388618682", FirewallIdentity.ServiceSid("dnscache"));
        Assert.Null(FirewallIdentity.ServiceSid("no-such-service-kos"));
        Assert.Null(FirewallIdentity.ServiceSid(""));
        Assert.Null(FirewallIdentity.ServiceSid("  "));
        Assert.Null(FirewallIdentity.ServiceSid(@"x\y"));
        Assert.Null(FirewallIdentity.ServiceSid("x/y"));
    }

    [Theory]
    [InlineData("Dnscach\u00E9")]
    [InlineData("Dnscache\u0131")] // dotless i: upper-cases differently by culture
    [InlineData("\u0414nscache")]
    [InlineData("Dnscache\u2018")]
    public void ANameWithALetterOutsideAsciiIsRefusedEvenForAnInstalledService(string name)
    {
        // exists: _ => true stands for "such a service is installed": the refusal must come from the name, not from the registry
        Assert.Null(FirewallIdentity.ServiceSid(name, _ => true));
        Assert.Equal(FirewallIdentity.ComputeServiceSid("Dnscache"), FirewallIdentity.ServiceSid("Dnscache", _ => true));
        Assert.Null(FirewallIdentity.ServiceSid("Dnscache", _ => false));
    }

    /// <summary>The way the SID used to be found: the account name lookup. Kept here only to compare on this machine.</summary>
    static string? LookedUp(string service)
    {
        int sidSize = 0, domainSize = 0;
        LookupAccountNameW(null, @"NT SERVICE\" + service, IntPtr.Zero, ref sidSize, null, ref domainSize, out _);
        if (sidSize == 0) return null;
        var sid = Marshal.AllocHGlobal(sidSize);
        try
        {
            var domain = new char[Math.Max(1, domainSize)];
            if (!LookupAccountNameW(null, @"NT SERVICE\" + service, sid, ref sidSize, domain, ref domainSize, out _)) return null;
            if (!ConvertSidToStringSidW(sid, out var text)) return null;
            try { return Marshal.PtrToStringUni(text); }
            finally { LocalFree(text); }
        }
        finally { Marshal.FreeHGlobal(sid); }
    }

    [Fact]
    public void TheComputedSidAgreesWithTheAccountLookupOnThisMachine()
    {
        if (!OperatingSystem.IsWindows()) return;
        var worked = 0;
        foreach (var vector in Vectors())
        {
            var looked = LookedUp((string)vector[0]);
            if (looked is null) continue; // the lookup can't answer here (not an English-name problem of the code under test)
            worked++;
            Assert.Equal(looked, FirewallIdentity.ServiceSid((string)vector[0]));
        }
        Assert.True(worked > 0, "the account lookup answered for none of the services: nothing was compared");
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LookupAccountNameW(string? system, string account, IntPtr sid, ref int sidSize, [Out] char[]? domain, ref int domainSize, out int use);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr text);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr mem);
}
