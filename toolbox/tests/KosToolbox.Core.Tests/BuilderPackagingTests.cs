using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Builder is installed like the other KOS apps (KOS Setup's builder part, Program Files\KOS\builder, also in the image) and always runs as
/// administrator, but KOS Engine's tray doesn't open it (only the Toolbox sidebar does). Read from the checkout.
/// </summary>
public class BuilderPackagingTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Repo(), .. parts]));

    [Fact]
    public void KosBuilderRunsAsAdministrator_PublishesToItsOwnFolder_AndKosSetupInstallsItThere()
    {
        Assert.Contains(@"<requestedExecutionLevel level=""requireAdministrator""", Read("builder", "src", "KosBuilder", "app.manifest"));
        Assert.Contains(@"<PublishDir>..\..\..\builder\publish\win-x64\</PublishDir>", Read("builder", "src", "KosBuilder", "Properties", "PublishProfiles", "win-x64.pubxml"));
        var iss = Read("installer", "KOS-Setup.iss");
        Assert.Matches(@"(?m)^Name: ""builder""; Description: ""[^""]+""\r?$", iss); // a part of its own, not ticked by default (no "Types: default")
        Assert.Contains("'builder': Result := 'KosBuilder.exe';", iss);
        Assert.Contains("'builder': Result := 'KosBuilder.zip';", iss);
        Assert.Contains("Parts[6] := 'builder';", iss);              // the last part since KOS Equalizer's left (Phase 17)
        Assert.Contains("/IM KosBuilder.exe", iss);                   // the uninstaller closes it
        Assert.Contains(@"DelIf(Kos + '\builder');", iss);             // and removes its folder
        Assert.Contains(@"Key = 'builder'; Name = 'KOS Builder'; Src = Join-Path $root 'builder\publish\win-x64'; Zip = 'KosBuilder.zip'", Read("installer", "build-release.ps1"));
        Assert.Contains("builder = 'KosBuilder.exe'", Read("image", "tests", "verify-iso.ps1"));
    }

    [Fact]
    public void KosEngineTrayDoesNotOpenKosBuilder()
    {
        var host = Read("governor", "src", "KosGovernor.Core", "Engine", "EngineHost.cs");
        Assert.Contains("EngMenuOpen(\"KOS Equalizer\")", host); // the tray's app entries are here ("Open KOS Equalizer", a Txt pair)
        Assert.DoesNotMatch(new Regex(@"KosBuilder|""builder""|KOS Builder", RegexOptions.IgnoreCase), host);
    }
}
