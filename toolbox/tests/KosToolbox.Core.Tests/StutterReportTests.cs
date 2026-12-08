using KosToolbox.Core.Latency;
using KosToolbox.Core.Privacy;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosToolbox.Core.Tests;

public class StutterReportTests
{
    // Made-up identities: the user, another user with a space and his 8.3 name, two computer names, a domain and hardware serials.
    static Redactor Fixture() => new(
        new[] { "tom", "Ana Maria", "ANAMAR~1" },
        new[] { @"C:\Users\tom", @"C:\Users\Ana Maria", @"C:\Users\ANAMAR~1", @"D:\Profiles\tom" },
        new[] { "DESKTOP-K7Q2X9", "gamer-rig" }, "CONTOSO",
        new[] { "S4EWNX0R123456", "PF2ABCD9", "To Be Filled By O.E.M.", "0", "Default string" });

    const string Text = """
        Hang: C:\Users\tom\AppData\Local\Discord\app-1.0.9\Discord.exe and c:/users/tom/Desktop/game.exe
        Other users: C:\Users\Ana Maria\Documents\a.txt, C:\Users\ANAMAR~1\AppData\x.exe, C:\Users\bob\Downloads\setup.exe, D:\Profiles\tom\save.dat
        Public stays: C:\Users\Public\Documents\shared.txt
        Signed in as CONTOSO\tom on DESKTOP-K7Q2X9 (gamer-rig.contoso.local); owner Ana Maria; tom said hi
        Mail tom.smith@example.com, Ana.Maria+kos@mail.example.co.uk
        Disk serial: S4EWNX0R123456 · SerialNumber=PF2ABCD9 · GPU Serial Number: 0324519012345 · Monitor S/N: 7MT0123ABC1 · board serial 'PF2ABCD9'
        IPv4 192.168.1.23, gateway 10.0.0.1, dns 8.8.8.8:53, 255.255.255.0
        IPv6 fe80::1c2b:3a4d:5e6f:7081%12, 2001:db8:85a3::8a2e:370:7334, ::ffff:192.168.1.5, ::1.
        MAC 00-1A-2B-3C-4D-5E, aa:bb:cc:dd:ee:ff, 001A2B3C4D5F
        """;

    // Useful content that looks a bit like the secrets and must stay.
    const string Useful = """
        Windows 10.0.26200.7462 (10.0.26200), driver 31.0.15.5222, nvlddmkm.sys 1,523 µs, dxgkrnl.sys, ndis.sys 12,345 DPCs
        Measured for 00:05:12 at 14:03:22, 2026-12-07 14:03, CPU 3 (62 %)
        Device {4d36e972-e325-11ce-bfc1-08002be10318}, address 0xFFFFF80012345678
        tomato atom hosts tom_cache Serial ports are off; serial number unknown
        Disk 0 (C:): 0.4 ms per request · Memory: 41 % committed
        """;

    [Fact]
    public void EverySecretIsRemoved()
    {
        var output = Fixture().Redact(Text);
        foreach (var secret in new[]
        {
            "tom", "Ana Maria", "ANAMAR~1", "bob", "DESKTOP-K7Q2X9", "gamer-rig", "CONTOSO", "example.com", "smith",
            "S4EWNX0R123456", "PF2ABCD9", "0324519012345", "7MT0123ABC1",
            "192.168", "10.0.0.1", "8.8.8.8", "255.255.255.0", "fe80", "2001:db8", "::ffff", "::1",
            "00-1A-2B", "aa:bb", "001A2B3C4D5F",
        })
            Assert.False(output.Contains(secret, StringComparison.OrdinalIgnoreCase), $"'{secret}' is still in:\n{output}");
    }

    [Fact]
    public void PlaceholdersKeepTheTextReadable()
    {
        var output = Fixture().Redact(Text);
        Assert.Contains(@"C:\Users\<user>\AppData\Local\Discord\app-1.0.9\Discord.exe", output);
        Assert.Contains("c:/users/<user>/Desktop/game.exe", output);
        Assert.Contains(@"C:\Users\<user>\Downloads\setup.exe", output); // another user's profile, never given
        Assert.Contains(@"D:\Profiles\<user>\save.dat", output);
        Assert.Contains(@"C:\Users\Public\Documents\shared.txt", output);
        Assert.Contains(@"Signed in as <domain>\<user> on <pc> (<pc>.<domain>.local); owner <user>; <user> said hi", output);
        Assert.Contains("Mail <email>, <email>", output);
        Assert.Contains("Disk serial: <serial> · SerialNumber=<serial> · GPU Serial Number: <serial> · Monitor S/N: <serial>", output);
        Assert.Contains("IPv4 <ip>, gateway <ip>, dns <ip>:53, <ip>", output);
        Assert.Contains("IPv6 <ip>, <ip>, <ip>, <ip>.", output);
        Assert.Contains("MAC <mac>, <mac>, <mac>", output);
    }

    [Theory]
    [InlineData(@"C:\Users\John Smith\AppData\x.exe", @"C:\Users\<user>\AppData\x.exe")]
    [InlineData(@"open c:/users/Mary  Ann Lee/Desktop/a.txt now", "open c:/users/<user>/Desktop/a.txt now")]
    [InlineData(@"C:\Users\John.Smith\AppData\x.exe", @"C:\Users\<user>\AppData\x.exe")]
    [InlineData(@"folder C:\Users\John Smith is gone", @"folder C:\Users\<user> Smith is gone")] // no separator after it: the name ends at the space
    public void AProfileNameNeverGiven_IsTakenWholeUpToTheNextSeparator(string text, string expected) =>
        Assert.Equal(expected, new Redactor([], [], [], null, []).Redact(text));

    [Fact]
    public void UsefulContentStays()
    {
        Assert.Equal(Useful, Fixture().Redact(Useful));
    }

    static LatencyReport Latency() => new(TimeSpan.FromMinutes(5), 300_000, 420, 35,
        new[]
        {
            new LatencyRow("nvlddmkm.sys", new RunTimes(10, 80, 0.5), new RunTimes(5000, 1523, 120)),
            new LatencyRow("storport.sys", new RunTimes(9000, 1100, 30), new RunTimes(100, 200, 2)),
            new LatencyRow("ndis.sys", new RunTimes(0, 0, 0), new RunTimes(12345, 310, 40)),
        },
        Array.Empty<LatencyRow>(), 1500, new[] { new FaultRow("game.exe", 1400), new FaultRow("svchost.exe", 100) });

    [Fact]
    public void ReportNamesSuspectsWithReasonsAndNoWindowTitles()
    {
        var slow = new SlowSample(new[] { new HungWindow("frozen.exe", "Letter to my bank - Word") },
            new[] { new DiskSample("Disk 0 (C:)", 0.4, 0.1, 2, 30) }, null, new MemorySample(41, 9000, 16000));
        var hangs = new[] { new HangGroup("chrome.exe", 4, new DateTime(2026, 12, 1), @"C:\Users\tom\chrome.exe"), new HangGroup("rare.exe", 1, new DateTime(2026, 12, 1), null) };
        var md = StutterReport.Build(Latency(), slow, null, hangs, new DateTime(2026, 12, 7, 14, 3, 0), "10.0.26200.0");

        Assert.Contains("- **nvlddmkm.sys**: a DPC ran for 1,523 µs", md);
        Assert.Contains("- **storport.sys**: an ISR ran for 1,100 µs", md);
        Assert.DoesNotContain("**ndis.sys**", md); // 310 µs: in the table, not a suspect
        Assert.Contains("| ndis.sys |", md);
        Assert.Contains("- **frozen.exe**: not responding", md);
        Assert.Contains("- **chrome.exe**: stopped responding 4 times", md);
        Assert.DoesNotContain("rare.exe", md);
        Assert.Contains("- **game.exe**: 1,400 hard pagefaults", md);
        Assert.Contains("Disk 0 (C:)", md);
        Assert.Contains("Windows 10.0.26200.0", md);
        Assert.DoesNotContain("Letter to my bank", md);
    }

    [Fact]
    public void ReportWithoutSampleOrSuspectsSaysSo()
    {
        var calm = new LatencyReport(TimeSpan.FromMinutes(2), 0, 0, 0, Array.Empty<LatencyRow>(), Array.Empty<LatencyRow>(), 0, Array.Empty<FaultRow>());
        var md = StutterReport.Build(calm, null, "access denied", Array.Empty<HangGroup>(), new DateTime(2026, 12, 7), "10.0.26200.0");
        Assert.Contains(KosToolbox.Core.Text.Txt.StutterNoSlowDriver, md);
        Assert.Contains(KosToolbox.Core.Text.Txt.StutterNoProcess, md);
        Assert.Contains("The sample couldn't be taken: access denied", md);
    }

    [Fact]
    public void RedactedReportKeepsDriverNamesAndNumbers()
    {
        var hangs = new[] { new HangGroup("chrome.exe", 4, new DateTime(2026, 12, 1), @"C:\Users\tom\chrome.exe") };
        var md = Fixture().Redact(StutterReport.Build(Latency(), null, null, hangs, new DateTime(2026, 12, 7, 14, 3, 0), "10.0.26200.0"));
        Assert.Contains("nvlddmkm.sys", md);
        Assert.Contains("1,523 µs", md);
        Assert.Contains("Windows 10.0.26200.0", md);
        Assert.Contains("measured for 00:05:00", md);
    }
}
