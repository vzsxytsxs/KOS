using System.Text.RegularExpressions;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The vulnerable driver blocklist is ON by default now that RW is not in the image: the image, the list of what the image leaves behind,
/// and the catalog agree, turning it off asks first, and the RW refusal says how to turn it off.
/// </summary>
[Collection("AppPaths.DataRoot")] // RwDriver.BlockedOverride is a static that AntiCheatRwGateTests and RwTests read too: one test class at a time
public class BlocklistDefaultTests
{
    static Tweak Entry => KosCatalog.Find("driver-blocklist")!;

    static string RegFile() => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "2", "TheKOS_reg.reg");

    [Fact]
    public void TheImageTurnsTheBlocklistOn()
    {
        var text = File.ReadAllText(RegFile());
        // The name appears once in the whole file, whatever its case (a second, lower-case line later in the file would win in regedit)...
        Assert.Equal(1, Regex.Matches(text, "VulnerableDriverBlocklistEnable", RegexOptions.IgnoreCase).Count);
        // ... and it sits under the CI\Config key with the value 1.
        var section = Regex.Match(text, @"^\[HKEY_LOCAL_MACHINE\\SYSTEM\\ControlSet001\\Control\\CI\\Config\]\s*\r?\n(?<body>(?:(?!\[).*\r?\n?)*)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        Assert.True(section.Success, "the CI\\Config section is missing");
        var m = Regex.Matches(section.Groups["body"].Value, "\"VulnerableDriverBlocklistEnable\"=dword:([0-9a-fA-F]{8})", RegexOptions.IgnoreCase);
        Assert.Equal("00000001", Assert.Single(m).Groups[1].Value);
    }

    [Fact]
    public void TheImageValueThePostSetupListAndTheCatalogAgree()
    {
        var on = Entry.Specs.Single().Targets[Tweak.On].Value; // what the catalog writes for "on"
        Assert.Equal("1", on);
        var expected = KosExpected.Embedded.Registry.Single(e => e.Name == "VulnerableDriverBlocklistEnable");
        Assert.Equal(on, expected.Data.GetString()); // kos-expected.json is generated from the image's .reg: the toolbox's copy says the same
        Assert.Equal(Tweak.On, Entry.KosDefault);
        Assert.Equal(Tweak.On, Entry.WindowsDefault);
    }

    [Fact]
    public void TurningItOffIsHighRiskAndStatesTheConsequence()
    {
        Assert.Equal(TweakRisk.High, Entry.Risk);
        Assert.Equal([Tweak.Off], Entry.RiskyOptions);
        Assert.Contains("vulnerable or malicious", Entry.ConfirmationFor(Tweak.Off));
        Assert.Null(Entry.ConfirmationFor(Tweak.On));
    }

    [Fact]
    public void EveryRwRefusalNamesTheCatalogEntryThatTurnsItsReasonOff()
    {
        string Name(string id) => KosCatalog.Find(id)!.Name;
        Assert.Contains(Name("driver-blocklist"), Txt.RwBlocked(Txt.RwBlocklistOn));
        Assert.Contains(Name("hvci"), Txt.RwBlocked(Txt.RwHvciRunning));
        Assert.Contains(Name("vbs"), Txt.RwBlocked(Txt.RwVbsRunning));
        Assert.Contains("administrator", Txt.RwBlocked(Txt.RwUnreadable));
        // ... and what the refusal tells the user to turn off really is a High-risk entry that asks first.
        Assert.All(new[] { "driver-blocklist", "hvci", "vbs" }, id => Assert.Equal(TweakRisk.High, KosCatalog.Find(id)!.Risk));
    }

    [Fact]
    public void WithTheBlocklistOnTheRwOptionIsRefusedWithThatMessage()
    {
        var saved = Devices.RwDriver.BlockedOverride;
        try
        {
            // The real rule, fed the image's default: blocklist 1, no Smart App Control, nothing isolated.
            Devices.RwDriver.BlockedOverride = () => Devices.RwDriver.Reason(1, null, 0);
            var refusal = KosCatalog.Find("xhci-imod")!.Refuse!(Tweak.On);
            Assert.Equal(Txt.RwBlocked(Txt.RwBlocklistOn), refusal);
            Assert.Contains("Vulnerable driver blocklist", refusal);
        }
        finally { Devices.RwDriver.BlockedOverride = saved; }
    }
}
