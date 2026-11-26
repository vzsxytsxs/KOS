using System.Text.RegularExpressions;
using KosToolbox.Core.Catalog;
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
    readonly Func<object?> _tamper = DefenderMode.ReadTamperProtection;

    public void Dispose()
    {
        DefenderMode.ReadMarker = _marker;
        DefenderMode.WinDefendServiceExists = _service;
        DefenderMode.ReadTamperProtection = _tamper;
    }

    static Tweak Entry => KosCatalog.Find("defender")!;
    static string ImageScripts() => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS");
    static string Script() => Path.Combine(ImageScripts(), "Setup", "3-Support", "Windows Features", "Defender Enable-Disable.cmd");

    // ---------- the mode ----------

    [Theory]
    [InlineData("Disabled", true, DefenderModeKind.Disabled)]
    [InlineData("disabled", false, DefenderModeKind.Disabled)]   // the marker decides, whatever the case
    [InlineData("Removed", true, DefenderModeKind.Removed)]      // ... and a marker of Removed is never overridden by a service that came back
    [InlineData("Removed", false, DefenderModeKind.Removed)]
    [InlineData(null, true, DefenderModeKind.Disabled)]           // no marker (an older image): the service is there
    [InlineData(null, false, DefenderModeKind.Removed)]           // ... or it is gone
    [InlineData("something else", false, DefenderModeKind.Removed)] // an unknown marker never makes a removed Defender look installed
    [InlineData("something else", true, DefenderModeKind.Disabled)]
    public void TheModeIsTheMarkerAndOtherwiseWhetherTheServiceIsThere(string? marker, bool serviceExists, DefenderModeKind expected)
    {
        DefenderMode.ReadMarker = () => marker;
        DefenderMode.WinDefendServiceExists = () => serviceExists;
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
    [InlineData(4, false)]    // off
    [InlineData(0, false)]
    [InlineData(null, false)] // not there: nothing protects the settings
    [InlineData("5", false)]  // only a DWORD 5
    public void TamperProtectionIsOnOnlyWhenItsValueIsFive(object? raw, bool expected)
    {
        DefenderMode.ReadTamperProtection = () => raw;
        Assert.Equal(expected, DefenderMode.TamperProtectionOn());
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
        DefenderMode.ReadTamperProtection = () => 4;
        Assert.Null(Entry.Refuse!(Tweak.Off));
    }

    [Fact]
    public void BothOptionsRunThePinnedScriptWithTheirOwnArgument()
    {
        Assert.Equal("on", Entry.Scripts[Tweak.On].Args);
        Assert.Equal("off", Entry.Scripts[Tweak.Off].Args);
        Assert.All(Entry.Scripts.Values, s => Assert.Equal(@"Setup\3-Support\Windows Features\Defender Enable-Disable.cmd", s.RelativePath));
        Assert.True(File.Exists(Script())); // and the pin matches the file: ImageImportTests checks every pinned script
    }

    // ---------- the script ----------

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
        var runOnce = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "src", "Windows", "RunOnce.cmd"));
        foreach (var spec in Entry.Specs.Select(s => s.Setting).OfType<RegistrySetting>().Where(r => r.Path.StartsWith(@"SOFTWARE\Policies\Microsoft", StringComparison.Ordinal)))
        {
            var key = spec.Path["SOFTWARE\\Policies\\Microsoft\\".Length..];
            var off = Entry.Specs.Single(s => s.Setting == spec).Targets[Tweak.Off].Value;
            Assert.Contains((key, spec.Name, off), script);                                  // the script writes what the catalog reads as Off
            Assert.Matches($@"reg add ""HKLM\\SOFTWARE\\Policies\\Microsoft\\{Regex.Escape(key)}""\s+/v ""{spec.Name}"" /t REG_DWORD /d ""{off}""", runOnce); // ... as RunOnce does
            Assert.Null(Entry.Specs.Single(s => s.Setting == spec).Targets[Tweak.On].Value);    // On deletes it
            Assert.Contains($"reg delete \"%POL%\\{key}\" /v {spec.Name} /f", ScriptText());   // ... and so does the script
        }
    }

    [Fact]
    public void TheScriptDoesNothingWhenDefenderWasRemovedAndRefusesOffWhileTamperProtectionIsOn()
    {
        var text = ScriptText();
        Assert.Contains("exit /b 3", text);                                       // Removed: irreversible, nothing changed
        Assert.True(text.IndexOf("exit /b 3", StringComparison.Ordinal) < text.IndexOf("reg add \"%POL%", StringComparison.Ordinal)); // ... before any write
        Assert.Contains("TamperProtection", text);
        Assert.Contains("0x5", text);
        Assert.Contains("exit /b 4", text);
        Assert.True(text.IndexOf("exit /b 4", StringComparison.Ordinal) < text.IndexOf("reg add \"%POL%", StringComparison.Ordinal));
        Assert.Contains("DefenderOff", text);                                      // what "reapply" reads
    }

    [Fact]
    public void RunOnceRecordsTheModeAndSkipsTheRemovalOnlyWhenTheBuildKeptDefender_AndEverySignInReapplies()
    {
        var runOnce = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "src", "Windows", "RunOnce.cmd"));
        Assert.Contains(@"set ""defMode=Removed""", runOnce);                      // the default is the removal the image has always done
        Assert.Contains(@"if /i ""!defMode!""==""Disabled"" goto :kosDefenderKept", runOnce);
        var removal = runOnce.IndexOf("for %%z in (\r\n    Sense", StringComparison.Ordinal);
        var skip = runOnce.IndexOf("goto :kosDefenderKept", StringComparison.Ordinal);
        var label = runOnce.IndexOf("\r\n:kosDefenderKept\r\n", StringComparison.Ordinal);
        Assert.True(skip > 0 && skip < removal && removal < label, "the skip comes before the removal and its label after it");
        Assert.Contains(@"/v ""DefenderMode"" /t REG_SZ /d ""!defMode!""", runOnce);
        var startup = File.ReadAllText(Path.Combine(ImageScripts(), "bin", "3", "startuptweaks.cmd"));
        Assert.Contains(@"Defender Enable-Disable.cmd"" reapply", startup);
    }
}
