using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Phase 17: KOS Equalizer is KOS Toolbox's Audio › Equalizer tab, with its audio effect (KosEqApo.dll) beside KosToolbox.exe. KOS Setup
/// has no equalizer part any more, moves the effect's registration from the old folder before removing it, and turns the equalizer off
/// everywhere before KOS Toolbox goes. Read from the checkout.
/// </summary>
public class EqualizerPackagingTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Repo(), .. parts]));

    [Fact]
    public void TheEffectIsPublishedBesideKosToolboxAndNoEqualizerAppIsBuilt()
    {
        var csproj = Read("toolbox", "src", "KosToolbox", "KosToolbox.csproj");
        Assert.Matches(@"<None Include=""..\\..\\apo\\bin\\KosEqApo.dll""[^>]*Link=""KosEqApo.dll""[^>]*ExcludeFromSingleFile=""true""", csproj.Replace("\r\n", " ").Replace("\n", " "));
        Assert.False(Directory.Exists(Path.Combine(Repo(), "toolbox", "src", "KosEqualizer")));
        Assert.DoesNotContain("KosEqualizer", Read("toolbox", "KosToolbox.sln"));
        Assert.DoesNotContain("KosEqualizer", Read(".github", "workflows", "release.yml"));
        Assert.Contains(@"toolbox\publish\win-x64\KosEqApo.dll", Read("scripts", "check-release-build.ps1"));
        Assert.DoesNotContain("'equalizer'", Read("installer", "build-release.ps1"));
        Assert.DoesNotContain("equalizer", Read("image", "building", "kos-apps.ps1"));
    }

    [Fact]
    public void KosSetupMovesTheOldEqualizerIntoKosToolboxAndNeverRemovesAnEffectStillPlaying()
    {
        var iss = Read("installer", "KOS-Setup.iss");
        Assert.DoesNotMatch(new Regex(@"(?m)^Name: ""equalizer"""), iss);                     // no part of its own
        Assert.DoesNotContain("'equalizer': Result", iss);
        Assert.Contains("'--equalizer-move'", iss);                                            // the registration moves first...
        Assert.Matches(new Regex(@"'--equalizer-move'\) <> 0 then begin\s+Log\([^;]+;\s+Exit;", RegexOptions.Singleline), iss); // ...or the old folder stays
        // without KOS Toolbox to carry it, the old always-administrator app isn't left behind un-updated: turned off everywhere, then removed (or kept if that fails)
        Assert.Matches(new Regex(@"FileExists\(Toolbox \+ 'KosEqApo.dll'\)\) then begin\s+//[^\n]*\n\s+if not EqualizerOffEverywhere then begin\s+Log\([^;]+;\s+Exit;", RegexOptions.Singleline), iss);
        Assert.Matches(new Regex(@"ClearAppDir\(Old\);.*RegDeleteValue\(HKLM64, InstallerKey, 'equalizer'\)", RegexOptions.Singleline), iss);
        Assert.True(iss.IndexOf("  RetireOldEqualizer;", StringComparison.Ordinal) > iss.IndexOf("for I := 0 to PartCount - 1 do begin\n    Part := Parts[I];".Replace("\n", iss.Contains("\r\n") ? "\r\n" : "\n"), StringComparison.Ordinal)); // after the new KOS Toolbox is in place
        Assert.Contains("(Part = 'toolbox') and not EqualizerOffEverywhere", iss);            // removing KOS Toolbox: the equalizer off first, or it stays
        Assert.Contains("'--equalizer-uninstall'", iss);
        Assert.Contains("FileExists(Toolbox + 'KosEqApo.dll')", iss);                          // only a KOS Toolbox that carries the effect knows the switch
        Assert.Contains("KeepEqualizer := not EqualizerOffEverywhere;", iss);                 // the uninstaller too
        Assert.Contains("/IM KosEqualizer.exe", iss);                                          // the old app is still closed
    }

    [Fact]
    public void KosEngineTrayAndKosStartOpenKosToolboxInsteadOfTheOldApp()
    {
        var host = Read("governor", "src", "KosGovernor.Core", "EngineHost.cs");
        Assert.Contains(@"case CmdEqualizer: Open(EngineHost.ToolboxPath, ""--equalizer"");", host);
        Assert.DoesNotContain("KosEqualizer.exe", host);
        Assert.DoesNotContain("KosEqualizer", Read("shell", "start", "KosStart.cpp"));
        Assert.DoesNotContain("KOS Equalizer", Read("shell", "start", "StartCore.cpp"));        // not a default pin: no app of its own
    }
}
