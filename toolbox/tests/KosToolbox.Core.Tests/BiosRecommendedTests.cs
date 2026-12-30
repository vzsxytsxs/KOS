using KosToolbox.Core.Bios;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosToolbox.Core.Tests;

public class BiosRecommendedTests
{
    static readonly CpuType Intel = CpuSamples.I5_9400F;
    static readonly CpuType Zen2 = new("AuthenticAMD", 0x17, 0x71), Zen3 = CpuSamples.R5800X, Zen4 = CpuSamples.R7700X, Zen5 = new("AuthenticAMD", 0x1A, 0x44);

    /// <summary>A script in the SCEWIN format with these questions; each one is a list of lines after "Setup Question".</summary>
    static NvramScript Script(params string[] questions)
    {
        var token = 0;
        var text = new List<string> { "// AMISCE Utility. Ver 5.05.01.0002", "HIICrc32= 1A2B3C4D", "" };
        foreach (var q in questions)
        {
            text.Add($"Setup Question\t= {q.Split('\n')[0]}");
            if (!q.Contains("Help String")) text.Add("Help String\t= ");
            text.Add($"Token\t={++token:X}\t// Do NOT change this line");
            text.Add("Offset\t=00");
            text.Add("Width\t=01");
            text.AddRange(q.Split('\n')[1..]);
            text.Add("");
        }
        return NvramScript.Parse(string.Join("\r\n", text));
    }

    /// <summary>List question; the first option line starts with "Options\t=", the others are indented.</summary>
    static string List(string name, params string[] options) =>
        name + "\nOptions\t=" + options[0] + "\t// Move \"*\" to the desired Option" + string.Concat(options.Skip(1).Select(o => "\n         " + o));

    static BiosRecommendation? Rec(NvramScript s, CpuType cpu, string name, bool antiCheatOn = false) =>
        BiosRecommended.For(s, cpu, antiCheatOn).GetValueOrDefault(s.Questions.First(q => q.Name == name).Key);

    [Fact]
    public void TableParsesWithoutRepeatedNames()
    {
        var repeated = BiosRecommended.DuplicateNames().ToList();
        Assert.True(repeated.Count == 0, string.Join(", ", repeated));
    }

    [Theory]
    [InlineData("Global C-States Control", "Global C-state Control")]
    [InlineData("Intel(R) Speed Shift Technology", "Intel Speed Shift Technology")]
    [InlineData("AMD Cool & Quiet", "AMD  COOL&QUIET")]
    [InlineData("ACPI _CST C1 Declaration", "ACPI_CST C1 Declaration")]
    [InlineData("PEG0 - ASPM", "PEG0 ASPM")]
    public void NamesMatchWithoutCasePunctuationAndPlurals(string a, string b) =>
        Assert.Equal(BiosRecommended.Normalize(a), BiosRecommended.Normalize(b));

    [Fact]
    public void NamesWithDifferentWordsStayApart()
    {
        Assert.NotEqual(BiosRecommended.Normalize("CPPC"), BiosRecommended.Normalize("CPPC Preferred Cores"));
        Assert.NotEqual(BiosRecommended.Normalize("PECI"), BiosRecommended.Normalize("PECI Reset"));
    }

    [Fact]
    public void FindsTheOptionByMeaningNotByNumber()
    {
        // The same setting on two BIOSes: Disabled is 00 on one and 02 on the other, and the board calls it by another name.
        var a = Script(List("EIST", "*[01]Enabled", "[00]Disabled"));
        var b = Script(List("CPU EIST Function", "[00]Auto", "*[01]Enabled", "[02]Disabled"));

        Assert.Equal("00", Rec(a, Intel, "EIST")!.Value);
        Assert.Equal("02", Rec(b, Intel, "CPU EIST Function")!.Value);
        Assert.Equal("Disabled", Rec(b, Intel, "CPU EIST Function")!.Label);
    }

    [Fact]
    public void RecommendedValuesWriteAndReadBack()
    {
        var s = Script(
            List("EIST", "*[01]Enabled", "[00]Disabled"),
            "BIOS Hot-Plug Support\nValue\t=1\t// Enabled = 1, Disabled = 0",
            List("Interrupt Redirection Mode Selection", "[00]Fixed Priority", "*[02]Hash Vector", "[01]Round robin"),
            List("PCI Latency Timer", "[20]32 PCI Bus Clocks", "*[40]64 PCI Bus Clocks", "[F8]248 PCI Bus Clocks"),
            List("PEG0 - Max Link Speed", "[00]Auto", "[01]Gen1", "*[02]Gen2", "[04]Gen4", "[03]Gen3"),
            List("PEP CPU", "*[01]Enabled", "[00]Disabled"),
            List("PEP SATA PORT0", "*[01]Enabled", "[00]Disabled"));

        var recs = BiosRecommended.For(s, Intel, false);
        var changes = recs.ToDictionary(r => r.Key, r => r.Value.Value);
        Assert.Equal(new[] { "00", "0", "01", "F8", "04", "00", "00" }, s.Questions.Select(q => changes[q.Key]));

        var back = NvramScript.Parse(s.ImportScript(changes));
        Assert.All(back.Questions, q => Assert.True(NvramScript.SameValue(q, q.Current, changes[q.Key])));
    }

    [Fact]
    public void NoRecommendationWhenTheBiosHasNoSuchOption()
    {
        var s = Script(
            List("Intel C-State", "*[02]Auto", "[01]Enabled"),
            List("Hardware Prefetcher", "*[00]Auto", "[01]Manual"));

        Assert.Empty(BiosRecommended.For(s, Intel, false));
    }

    [Fact]
    public void NumbersAndOptionalSettings()
    {
        var s = Script(
            "Package Power Limit\nHelp String\t= Package power limit in watts\nValue\t=<65>",
            "PPT Limit\nHelp String\t= Limit in milliwatts\nValue\t=<88000>",
            List("Promontory Presence", "*[00]Auto", "[01]Disabled"),
            List("SVM Mode", "*[01]Enabled", "[00]Disabled"));

        var power = Rec(s, Zen3, "Package Power Limit")!;
        Assert.Equal(("100", true), (power.Value, power.Optional));
        Assert.NotNull(power.Note);
        Assert.Null(Rec(s, Zen3, "PPT Limit")); // not watts, so no ★: 100 would be a tiny limit
        Assert.True(Rec(s, Zen3, "Promontory Presence")!.Optional);
        Assert.True(Rec(s, Zen3, "SVM Mode")!.Optional);
    }

    [Fact]
    public void ValuesOnlyTheRawScriptHasAreOptional()
    {
        // Three Strike Counter is 1 in the hidden-settings script, but a real board numbers Enabled as 00: the script's 1 isn't proof.
        var s = Script(
            List("Three Strike Counter", "[01]Disabled", "*[00]Enabled"),
            List("Hardware Prefetcher", "[00]Disabled", "*[01]Enabled")); // the readable list confirms this one

        Assert.True(Rec(s, Intel, "Three Strike Counter")!.Optional);
        Assert.False(Rec(s, Intel, "Hardware Prefetcher")!.Optional);
    }

    [Fact]
    public void EachVendorHasItsOwnList()
    {
        var s = Script(
            List("EIST", "*[01]Enabled", "[00]Disabled"),
            List("Global C-State Control", "[00]Disabled", "*[0F]Auto"),
            "Port 60/64 Emulation\nValue\t=1\t// Enabled = 1, Disabled = 0");

        Assert.Equal(new[] { "EIST", "Port 60/64 Emulation" }, BiosRecommended.For(s, Intel, false).Keys.Select(k => s.Find(k)!.Name));
        Assert.Equal(new[] { "Global C-State Control", "Port 60/64 Emulation" }, BiosRecommended.For(s, Zen3, false).Keys.Select(k => s.Find(k)!.Name));
        // Where the lists disagree the readable one wins: Intel keeps it on, AMD turns it off.
        Assert.Equal("1", Rec(s, Intel, "Port 60/64 Emulation")!.Value);
        Assert.Equal("0", Rec(s, Zen3, "Port 60/64 Emulation")!.Value);
        Assert.Empty(BiosRecommended.For(s, new CpuType("VMwareVMware", 6, 0), false));
    }

    [Fact]
    public void UsbKeyboardSettingsAreNeverInRecommended()
    {
        // Turned off, XHCI Hand-off and USB Phy Power Down left a board with "No keyboard detected" at boot: only optional, with the reason.
        var s = Script(
            List("XHCI Hand-off", "*[01]Enabled", "[00]Disabled"),
            List("USB Phy Power Down", "*[01]Enabled", "[00]Disabled"),
            List("Legacy USB Support", "*[01]Enabled", "[00]Disabled", "[02]Auto"));

        foreach (var cpu in new[] { Zen2, Zen3, Zen4, Zen5, Intel })
            foreach (var name in new[] { "XHCI Hand-off", "USB Phy Power Down", "Legacy USB Support" })
                if (Rec(s, cpu, name) is { } r) Assert.True(r.Optional && r.Note is not null, $"{name} on {cpu.Vendor}");
        foreach (var cpu in new[] { Zen2, Zen3, Zen4, Zen5 })   // on Ryzen they stay listed as optional (with the reason), not dropped
            foreach (var name in new[] { "XHCI Hand-off", "USB Phy Power Down" })
                Assert.NotNull(Rec(s, cpu, name));
        Assert.NotEqual("00", Rec(s, Zen3, "Legacy USB Support")?.Value); // never turned off
    }

    [Fact]
    public void MaxPayloadSizeIsLeftToTheFirmware()
    {
        // The firmware picks the largest size every device of the path supports; a fixed 4096 can be more than a card supports.
        var s = Script(
            List("Max Payload Size", "[00]128 Bytes", "[01]256 Bytes", "[05]4096 Bytes", "*[07]Auto"),
            List("Maximum Payload", "*[00]128 Bytes", "[01]256 Bytes", "[05]4096 Bytes"));

        Assert.Equal("07", Rec(s, Intel, "Max Payload Size")?.Value);
        Assert.Null(Rec(s, Intel, "Maximum Payload")); // no Auto: nothing recommended, never a fixed size
    }

    // ---------- by type of processor ----------

    static readonly string[] IntelNames = ["EIST", "CPU EIST Function", "Enhanced Intel SpeedStep Technology", "Intel(R) SpeedStep(TM)", "Intel C-State", "C-States", "CPU C-State",
        "Thermal Velocity Boost", "Enhanced Thermal Velocity Boost", "TVB Voltage Optimizations"];
    static readonly string[] AmdNames = ["Global C-state Control", "ACPI _CST C1 Declaration", "DF Cstates", "CC1", "Core Performance Boost", "AMD Core Performance Boost", "OPCache Control",
        "CPPC", "CPPC Preferred Cores", "AMD Cool&Quiet function", "AMD Cool'n'Quiet", "Cool'n'Quiet", "PSS Support"];

    [Theory]
    [InlineData(nameof(CpuSamples.I5_9400F), "Disabled")]
    [InlineData(nameof(CpuSamples.I7_8700K), "Disabled")]        // Hyper-Threading changes nothing here (the user's decision)
    [InlineData(nameof(CpuSamples.I7_13700K_ECoresOff), "Disabled")] // what is turned on counts, not the model
    [InlineData(nameof(CpuSamples.I7_13700K), "Auto")]
    [InlineData(nameof(CpuSamples.IntelUnreported), "Auto")]
    [InlineData(nameof(CpuSamples.R5800X), "Auto")]
    [InlineData(nameof(CpuSamples.R5800X3D), "Auto")]
    [InlineData(nameof(CpuSamples.R7700X), "Auto")]
    [InlineData(nameof(CpuSamples.R7950X), "Auto")]
    [InlineData(nameof(CpuSamples.R7950X3D), "Auto")]
    [InlineData(nameof(CpuSamples.AmdOld), "Auto")]
    public void PowerBoostAndCoreChoiceFollowTheTypeOfProcessor(string sample, string expected)
    {
        var cpu = CpuSamples.Get(sample);
        foreach (var name in cpu.IsIntel ? IntelNames : AmdNames)
        {
            // Disabled is never 00 here, and Enabled comes first: the option is found by its meaning.
            var r = Rec(Script(List(name, "*[01]Enabled", "[02]Disabled", "[0F]Auto")), cpu, name);
            Assert.True(r is { Optional: false, Why: not null } && r.Label == expected, $"{name} on {sample}: {r}");
            // A board without Auto: Enabled. A checkbox has no Auto either.
            Assert.Equal(expected == "Auto" ? "01" : "02", Rec(Script(List(name, "*[02]Disabled", "[01]Enabled")), cpu, name)?.Value);
            Assert.Equal(expected == "Auto" ? "1" : "0", Rec(Script(name + "\nValue\t=1\t// Enabled = 1, Disabled = 0"), cpu, name)?.Value);
        }
    }

    [Fact]
    public void TheOtherVendorsNamesGetNothing_AndAnotherVendorHasNoList()
    {
        Assert.Null(Rec(Script(List("CPPC", "*[01]Enabled", "[00]Disabled", "[0F]Auto")), Intel, "CPPC"));
        Assert.Null(Rec(Script(List("EIST", "*[01]Enabled", "[00]Disabled", "[0F]Auto")), Zen3, "EIST"));
        Assert.Null(Rec(Script(List("EIST", "*[01]Enabled", "[00]Disabled", "[0F]Auto")), new CpuType(null, 0, 0), "EIST"));
    }

    [Fact]
    public void TheRestOfTheListStaysTheSameOnEveryIntel()
    {
        var s = Script(List("Energy Efficient Turbo", "*[01]Enabled", "[00]Disabled", "[02]Auto"), List("INT3400 Device", "*[01]Enabled", "[00]Disabled"),
            List("Intel Trusted Execution Technology", "*[01]Enabled", "[00]Disabled"));
        foreach (var cpu in new[] { Intel, CpuSamples.I7_13700K })
            foreach (var q in s.Questions)
                Assert.Equal("00", Rec(s, cpu, q.Name, antiCheatOn: true)?.Value);
    }

    // ---------- VT-d and the IOMMU ----------

    static readonly string[] VtdNames = ["VT-d", "Intel VT-D Tech", "Intel(R) VT-d Technology", "Intel Virtualization Technology for Directed I/O", "VT for Directed I/O", "VT-d Support",
        "IGD VTD Enable", "IPU VTD Enable", "IOP VTD Enable"];

    [Fact]
    public void AntiCheatModeKeepsTheIommuOn_OffItIsTurnedOff()
    {
        foreach (var (cpu, names) in new[] { (Intel, VtdNames), (CpuSamples.I7_13700K, VtdNames), (Zen3, new[] { "IOMMU", "DMAr Support" }), (CpuSamples.R7950X3D, new[] { "IOMMU" }) })
            foreach (var name in names)
            {
                var full = Script(List(name, "*[01]Enabled", "[00]Disabled", "[0F]Auto"));
                var noAuto = Script(List(name, "[01]Enabled", "*[00]Disabled"));
                Assert.Equal("01", Rec(full, cpu, name, antiCheatOn: true)?.Value); // on already: it isn't moved to Auto, which can mean off
                Assert.Equal("0F", Rec(Script(List(name, "[01]Enabled", "*[00]Disabled", "[0F]Auto")), cpu, name, antiCheatOn: true)?.Value);
                Assert.Equal("0F", Rec(Script(List(name, "[01]Enabled", "[00]Disabled", "*[0F]Auto")), cpu, name, antiCheatOn: true)?.Value);
                Assert.Equal("01", Rec(noAuto, cpu, name, antiCheatOn: true)?.Value);
                Assert.Equal("00", Rec(full, cpu, name, antiCheatOn: false)?.Value);
                Assert.NotEqual(Rec(full, cpu, name, true)!.Why, Rec(full, cpu, name, false)!.Why);
            }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]   // automatic, per game (PR 142): counts as on
    [InlineData(0, false)]
    public void TheModeIsReadAsEveryKosProgramReadsIt(int stored, bool on)
    {
        var s = Script(List("VT-d", "[01]Enabled", "[00]Disabled", "*[0F]Auto"));
        Assert.Equal(on ? "0F" : "00", Rec(s, Intel, "VT-d", AntiCheatCompat.IsOn(() => stored, () => KosProfile.Advanced))?.Value);
    }

    [Theory]
    [InlineData("VT-d", "01", true)]
    [InlineData("VT-d", "0F", true)]          // Auto
    [InlineData("VT-d", "00", false)]         // off already
    [InlineData("AMD IOMMU", "01", true)]     // names the table doesn't have are asked about too
    [InlineData("AMD-Vi", "01", true)]
    [InlineData("VT_d", "01", true)]          // the table finds it whatever the punctuation
    [InlineData("DMAr Support", "01", true)]
    [InlineData("Pre-boot DMA Protection", "01", true)]
    [InlineData("DMA Control Opt-In Flag", "01", true)]
    [InlineData("BME DMA Mitigation", "01", false)]
    [InlineData("PVT DDR", "01", false)]
    [InlineData("SVM Mode", "01", false)]
    public void KnowsWhenAChangeTurnsTheIommuOff(string name, string current, bool asks)
    {
        var q = Script(List(name, (current == "01" ? "*" : "") + "[01]Enabled", (current == "00" ? "*" : "") + "[00]Disabled", (current == "0F" ? "*" : "") + "[0F]Auto")).Questions[0];
        Assert.Equal(current, q.Current);
        Assert.Equal(asks, BiosRecommended.TurnsIommuOff(q, "00"));
        Assert.Equal(asks, BiosRecommended.TurnsIommuOff(q, "0")); // the same number written another way
        Assert.False(BiosRecommended.TurnsIommuOff(q, "0F"));
        Assert.False(BiosRecommended.TurnsIommuOff(q, "01"));
    }

    [Fact]
    public void OffIsRecognizedHoweverTheBiosWritesIt()
    {
        var q = Script(List("Control Iommu Pre-boot Behavior", "[00]Disable IOMMU", "*[01]Enable IOMMU during boot")).Questions[0];
        Assert.True(BiosRecommended.TurnsIommuOff(q, "00"));
        Assert.False(BiosRecommended.TurnsIommuOff(q, "01"));
        foreach (var (on, off) in new[] { ("On", "Off"), ("Yes", "No") })
            Assert.True(BiosRecommended.TurnsIommuOff(Script(List("IOMMU", $"[00]{off}", $"*[01]{on}")).Questions[0], "00"), off);
        q = Script("IOMMU Mode\nValue\t=<2>").Questions[0];
        Assert.Equal(BiosKind.Numeric, q.Kind);
        Assert.True(BiosRecommended.TurnsIommuOff(q, "0"));
        Assert.False(BiosRecommended.TurnsIommuOff(q, "1"));
    }

    [Fact]
    public void TheElevatedSideRefusesToTurnTheIommuOffWithoutTheConfirmation()
    {
        var s = Script(List("VT-d", "[01]Enabled", "[00]Disabled", "*[0F]Auto"), "IOMMU\nValue\t=1\t// Enabled = 1, Disabled = 0", List("EIST", "*[01]Enabled", "[00]Disabled"));
        BiosJob Job(bool confirmed, params (int Question, string Value)[] changes) => new()
        {
            Mode = BiosJob.Apply, IommuOffConfirmed = confirmed, Changes = changes.Select(c => new BiosChange { Key = s.Questions[c.Question].Key, Value = c.Value }).ToList(),
        };

        Assert.Contains("VT-d", Assert.Throws<InvalidOperationException>(() => Scewin.CheckChanges(Job(false, (2, "00"), (0, "00")), s)).Message);
        Assert.Contains("IOMMU", Assert.Throws<InvalidOperationException>(() => Scewin.CheckChanges(Job(false, (1, "0")), s)).Message);
        Assert.Equal(3, Scewin.CheckChanges(Job(true, (0, "00"), (1, "0"), (2, "00")), s).Count);
        Assert.Equal(2, Scewin.CheckChanges(Job(false, (0, "01"), (2, "00")), s).Count); // nothing goes off: no confirmation needed
        // The confirmation crosses to the elevated process in the request file.
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<BiosJob>(System.Text.Json.JsonSerializer.Serialize(Job(true, (0, "00"))))!.IommuOffConfirmed);
    }
}
