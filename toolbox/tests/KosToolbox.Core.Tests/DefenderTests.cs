using System.Text.RegularExpressions;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Microsoft Defender: the image's mode marker (Disabled = installed and off, Removed = gone for good), the Toolbox control that reads the real
/// state and says why it is unavailable, the High-risk confirmation, Tamper Protection, and the script that does the work.
/// </summary>
[Collection("AppPaths.DataRoot")] // DefenderMode's reads are statics replaced here
public class DefenderTests : IDisposable
{
    readonly Func<string?> _marker = DefenderMode.ReadMarker;
    readonly Func<bool> _service = DefenderMode.WinDefendServiceExists;
    readonly Func<bool> _engine = DefenderMode.EngineOnDisk;
    readonly Func<object?> _tamper = DefenderMode.ReadTamperProtection;

    public void Dispose()
    {
        DefenderMode.ReadMarker = _marker;
        DefenderMode.WinDefendServiceExists = _service;
        DefenderMode.EngineOnDisk = _engine;
        DefenderMode.ReadTamperProtection = _tamper;
    }

    static Tweak Entry => KosCatalog.Find("defender")!;
    static string ImageScripts() => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS");
    static string Script() => Path.Combine(ImageScripts(), "Setup", "3-Support", "Windows Features", "Defender Enable-Disable.cmd");
    static string RunOnce() => File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "src", "Windows", "RunOnce.cmd"));

    // ---------- the mode ----------

    [Theory]
    [InlineData("Disabled", true, true, DefenderModeKind.Disabled)]
    [InlineData("disabled", false, false, DefenderModeKind.Disabled)]   // the marker decides, whatever the case and the files
    [InlineData("Removed", true, true, DefenderModeKind.Removed)]       // ... and a marker of Removed is never overridden by a service or files that came back
    [InlineData("Removed", false, false, DefenderModeKind.Removed)]
    [InlineData(null, true, true, DefenderModeKind.Disabled)]           // no marker (an older image): the service key AND the engine are there
    [InlineData(null, true, false, DefenderModeKind.Removed)]           // ... a leftover key without the files is a removed Defender (the test VM's image)
    [InlineData(null, false, true, DefenderModeKind.Removed)]
    [InlineData(null, false, false, DefenderModeKind.Removed)]
    [InlineData("something else", true, false, DefenderModeKind.Removed)] // an unknown marker is no marker: it never makes a removed Defender look installed
    [InlineData("something else", true, true, DefenderModeKind.Disabled)]
    public void TheModeIsTheMarkerAndOtherwiseWhetherTheServiceAndTheEngineAreThere(string? marker, bool serviceExists, bool engineExists, DefenderModeKind expected)
    {
        DefenderMode.ReadMarker = () => marker;
        DefenderMode.WinDefendServiceExists = () => serviceExists;
        DefenderMode.EngineOnDisk = () => engineExists;
        Assert.Equal(expected, DefenderMode.Current());
    }

    [Fact]
    public void AModeThatCannotBeReadMeansNothingIsChanged()
    {
        DefenderMode.ReadMarker = () => throw new UnauthorizedAccessException("denied");
        Assert.Equal(DefenderModeKind.Removed, DefenderMode.Current());
        Assert.NotNull(DefenderMode.Unavailable());
    }

    [Theory]
    [InlineData(5, true)]     // on
    [InlineData(4, false)]    // explicitly off
    [InlineData(0, false)]    // explicitly off (the value the test VM's image has)
    [InlineData(null, true)]  // absent: unknown, so on
    [InlineData(1, true)]     // anything else: unknown, so on
    [InlineData(2, true)]
    [InlineData("4", true)]   // only a DWORD counts
    [InlineData(4L, true)]
    public void TamperProtectionIsOffOnlyWhenItsValueIsAnExplicitFourOrZero(object? raw, bool on)
    {
        DefenderMode.ReadTamperProtection = () => raw;
        Assert.Equal(on, DefenderMode.TamperProtectionOn());
    }

    [Fact]
    public void TamperProtectionThatCannotBeReadCountsAsOn()
    {
        DefenderMode.ReadTamperProtection = () => throw new UnauthorizedAccessException("denied");
        Assert.True(DefenderMode.TamperProtectionOn());
    }

    // ---------- the catalog entry ----------

    [Fact]
    public void TheEntryIsHighRiskOffByDefaultAndOnlyTurningItOffAsks()
    {
        Assert.Equal(TweakRisk.High, Entry.Risk);
        Assert.Equal([Tweak.Off], Entry.RiskyOptions);
        Assert.Equal(Tweak.Off, Entry.KosDefault);
        Assert.Equal(Tweak.On, Entry.WindowsDefault);
        Assert.Contains("real-time protection", Entry.ConfirmationFor(Tweak.Off));
        Assert.Null(Entry.ConfirmationFor(Tweak.On));
    }

    [Fact]
    public void AnImageThatRemovedDefenderMakesTheControlUnavailableAndSaysWhy()
    {
        DefenderMode.ReadMarker = () => "Removed";
        Assert.Equal(Txt.DefenderRemoved, Entry.Compatibility!());
        DefenderMode.ReadMarker = () => "Disabled";
        Assert.Null(Entry.Compatibility!());
    }

    [Fact]
    public void TamperProtectionRefusesTurningItOffButNeverTurningItOn()
    {
        DefenderMode.ReadTamperProtection = () => 5;
        Assert.Equal(Txt.DefenderTamperProtection, Entry.Refuse!(Tweak.Off));
        Assert.Null(Entry.Refuse!(Tweak.On));
        DefenderMode.ReadTamperProtection = () => null; // unknown counts as on
        Assert.Equal(Txt.DefenderTamperProtection, Entry.Refuse!(Tweak.Off));
        DefenderMode.ReadTamperProtection = () => 4;
        Assert.Null(Entry.Refuse!(Tweak.Off));
    }

    [Fact]
    public void TheElevatedSideRefusesAForgedJobOnAnImageWhereDefenderIsRemoved_AndTakesItWhenItIsAvailableAndConfirmed()
    {
        DefenderMode.ReadMarker = () => "Removed";
        DefenderMode.ReadTamperProtection = () => 4;
        var forged = new ElevatedJob { TweakId = "defender", Option = Tweak.Off, Confirmed = true };
        var ex = Assert.Throws<InvalidOperationException>(() => forged.Validate());
        Assert.Contains("unavailable", ex.Message);

        DefenderMode.ReadMarker = () => "Disabled";
        forged.Validate(); // available, Tamper Protection explicitly off, confirmed
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { TweakId = "defender", Option = Tweak.Off }.Validate()); // not confirmed
        DefenderMode.ReadTamperProtection = () => 5;
        Assert.Throws<InvalidOperationException>(() => forged.Validate()); // Tamper Protection on
    }

    [Fact]
    public void BothOptionsRunThePinnedScriptWithTheirOwnArgument()
    {
        Assert.Equal("on", Entry.Scripts[Tweak.On].Args);
        Assert.Equal("off", Entry.Scripts[Tweak.Off].Args);
        Assert.All(Entry.Scripts.Values, s => Assert.Equal(@"Setup\3-Support\Windows Features\Defender Enable-Disable.cmd", s.RelativePath));
        Assert.True(File.Exists(Script())); // and the pin matches the file: ImageImportTests checks every pinned script
    }

    // ---------- the KOS state check ----------

    [Fact]
    public void AnEntryThatIsUnavailableOwnsNothing_SoItsValuesAreStillCheckedAsPlainValues()
    {
        var key = Entry.Specs.Select(s => s.Setting).OfType<RegistrySetting>().Single(r => r.Name == "DisableAntiSpyware").Key;
        DefenderMode.ReadMarker = () => "Disabled";
        Assert.Contains(key, KosCheck.BuildOwned());       // available: its default (Off) owns its values
        DefenderMode.ReadMarker = () => "Removed";
        Assert.DoesNotContain(key, KosCheck.BuildOwned()); // unavailable: checked as plain values from the KOS list
    }

    [Fact]
    public void ARawItemOfAHighRiskSettingIsShownButNotOffered()
    {
        var defenderSetting = Entry.Specs.First().Setting;
        Assert.Equal(Txt.KosHighRiskOwnPage, KosCheck.HighRiskNotFixable(defenderSetting));
        var ordinary = KosCatalog.Tweaks.First(t => t.Risk == TweakRisk.Normal && t.Specs.Count > 0).Specs[0].Setting;
        Assert.Null(KosCheck.HighRiskNotFixable(ordinary));
        Assert.Null(KosCheck.HighRiskNotFixable(null));
    }

    // ---------- the script and the image ----------

    static string ScriptText() => File.ReadAllText(Script());

    /// <summary>The policy values the script's "off" writes: (key, name, data).</summary>
    static List<(string Key, string Name, string Data)> OffPolicies()
    {
        var text = ScriptText();
        var off = text[text.IndexOf("\n:off", StringComparison.Ordinal)..text.IndexOf("\n:on", StringComparison.Ordinal)];
        return Regex.Matches(off, @"reg add ""%POL%\\(?<key>[^""]+)"" /v (?<name>\w+) /t REG_DWORD /d (?<data>\d+)")
            .Select(m => (m.Groups["key"].Value, m.Groups["name"].Value, m.Groups["data"].Value)).ToList();
    }

    [Fact]
    public void TheCatalogsPolicyValuesAreExactlyWhatTheScriptWritesAndWhatRunOnceHasAlwaysWritten()
    {
        var script = OffPolicies();
        Assert.True(script.Count >= 9, "the script must write the Defender and SmartScreen policies");
        var runOnce = RunOnce();
        foreach (var spec in Entry.Specs.Select(s => s.Setting).OfType<RegistrySetting>().Where(r => r.Path.StartsWith(@"SOFTWARE\Policies\Microsoft", StringComparison.Ordinal)))
        {
            var key = spec.Path["SOFTWARE\\Policies\\Microsoft\\".Length..];
            var off = Entry.Specs.Single(s => s.Setting == spec).Targets[Tweak.Off].Value!;
            Assert.Contains((key, spec.Name, off), script);                                  // the script writes what the catalog reads as Off
            Assert.Matches($@"reg add ""HKLM\\SOFTWARE\\Policies\\Microsoft\\{Regex.Escape(key)}""\s+/v ""{spec.Name}"" /t REG_DWORD /d ""{off}""", runOnce); // ... as RunOnce does
            Assert.Null(Entry.Specs.Single(s => s.Setting == spec).Targets[Tweak.On].Value);    // On deletes it
            Assert.Contains($"reg delete \"%POL%\\{key}\" /v {spec.Name} /f", ScriptText());   // ... and so does the script
        }
    }

    [Fact]
    public void TheScriptDoesNothingWhenDefenderWasRemovedAndRefusesOffUnlessTamperProtectionIsExplicitlyOff()
    {
        var text = ScriptText();
        var firstWrite = text.IndexOf("reg add \"%POL%", StringComparison.Ordinal);
        Assert.Contains("exit /b 3", text);                                       // Removed: irreversible, nothing changed
        Assert.True(text.IndexOf("exit /b 3", StringComparison.Ordinal) < firstWrite, "the Removed exit comes before any write");
        Assert.Contains(@"if /i ""!tamper!""==""0x0"" set ""tamperOff=1""", text);  // only an explicit 0x0 or 0x4 lets it go on
        Assert.Contains(@"if /i ""!tamper!""==""0x4"" set ""tamperOff=1""", text);
        Assert.DoesNotContain(@"==""0x5""", text);                                 // no "refuse only when 5": unknown values stop too
        Assert.Contains("if not defined tamperOff (", text);
        Assert.Contains("exit /b 4", text);
        Assert.True(text.IndexOf("exit /b 4", StringComparison.Ordinal) < firstWrite, "the Tamper Protection exit comes before any write");
        Assert.Contains("DefenderOff", text);                                      // what "reapply" reads
    }

    [Fact]
    public void TheScriptNeverRaisesAnElevationPromptForReapplyAndReadsTheMarkerLikeTheToolbox()
    {
        var text = ScriptText();
        var reapplyGuard = text.IndexOf(@"if /i ""%~1""==""reapply"" exit /b 0", StringComparison.Ordinal);
        var relaunch = text.IndexOf("Start-Process", StringComparison.Ordinal);
        Assert.True(reapplyGuard > 0 && reapplyGuard < relaunch, "a non-elevated reapply exits before the UAC relaunch");
        // an unknown marker is no marker, and the files decide: the service key AND MsMpEng.exe (a leftover key alone is a removed Defender)
        Assert.Contains(@"if /i not ""!mode!""==""Disabled"" if /i not ""!mode!""==""Removed"" set ""mode=""", text);
        Assert.Contains("MsMpEng.exe", text);
        Assert.Contains(@"if /i ""%%A""==""REG_SZ"" set ""mode=%%B""", text);      // only a REG_SZ marker
    }

    [Fact]
    public void RunOnceRecordsThatThisImageRemovedDefender_AndTheSignInHookOnlyReappliesWhenElevated()
    {
        var runOnce = RunOnce();
        Assert.DoesNotContain("goto :kosDefenderKept", runOnce);                   // no conditional removal (a Disabled build is Phase 4: builder, this block and prepareiso.cmd together)
        var removal = runOnce.IndexOf("echo [K?] Deleting Windows Defender Services", StringComparison.Ordinal);
        var marker = runOnce.IndexOf(@"/v ""DefenderMode"" /t REG_SZ /d ""Removed""", StringComparison.Ordinal);
        Assert.True(removal > 0 && marker > removal, "the marker is written after the removal it describes");
        var startup = File.ReadAllText(Path.Combine(ImageScripts(), "bin", "3", "startuptweaks.cmd"));
        Assert.Contains(@"fltmc >nul 2>&1 && call ""%programdata%\TheKOS\Setup\3-Support\Windows Features\Defender Enable-Disable.cmd"" reapply", startup); // never a UAC prompt for a standard user
    }
}
