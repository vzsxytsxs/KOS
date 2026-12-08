using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Setup's own checks on kos-release.ini (expiry, no older release) live in installer\release-checks.iss and are run on their cases by
/// installer\tests\Test-ReleaseChecks.ps1 (needs Inno Setup, not in CI). This keeps KOS-Setup.iss wired to them: InitializeSetup refuses on what
/// ReleaseProblem says, with the manifest's own version and expiry, the release value KOS Setup itself writes, and today's date.
/// </summary>
public class InstallerReleaseCheckTests
{
    [Fact]
    public void KosSetupChecksTheSignedManifestAgainstTheReleaseItWrites()
    {
        Assert.Contains("#include \"release-checks.iss\"", IssPowershell.Iss());
        var init = IssPowershell.Procedure("InitializeSetup");
        var call = Regex.Match(init, @"Problem := ReleaseProblem\((.*?)\);\s*Result := Problem = '';\s*if not Result then begin");
        Assert.True(call.Success, "InitializeSetup doesn't refuse on ReleaseProblem");
        Assert.Equal("Info('release', 'version'), Info('release', 'expires'), InstalledRelease, TodayText", call.Groups[1].Value);
        // The check runs after the manifest was fetched (and its signature verified), on its result.
        Assert.True(init.IndexOf("until not Retry;", StringComparison.Ordinal) < call.Index);

        var read = Regex.Match(IssPowershell.Procedure("InstalledRelease"), @"RegQueryStringValue\(HKLM64, InstallerKey, '(\w+)', Result\)");
        var write = Regex.Match(IssPowershell.Iss(), @"RegWriteStringValue\(HKLM64, InstallerKey, '(\w+)', Info\('release', 'version'\)\)");
        Assert.True(read.Success && write.Success);
        Assert.Equal(write.Groups[1].Value, read.Groups[1].Value);
    }
}
