using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// HyperV Enable-Disable.cmd "on" right after "off", before the restart: DISM fails with 14107 (the features already read Disabled; seen in KOS-test
/// on 2026-12-18). The script must find that before it changes a service, a device or the BCD, and stop with exit 3 and the reason.
/// </summary>
public class HyperVScriptTests
{
    [Fact]
    public void OnStopsAtTheRestartDismAsksFor_BeforeChangingAnything()
    {
        var lines = File.ReadAllLines(Path.Combine(ImageImportTests.ImageRoot(), @"src\ProgramData\TheKOS\Setup\3-Support\Windows Features\HyperV Enable-Disable.cmd"))
            .Select(l => l.Trim()).ToList();
        var on = lines.IndexOf(":on");
        var check = lines.FindIndex(on, l => l == "if %errorlevel%==14107 goto pending");
        Assert.True(on > 0 && check > on, "the 14107 check is in :on");
        Assert.StartsWith("dism.exe /online /enable-feature /featurename:VirtualMachinePlatform ", lines[check - 1]);
        // Nothing before the check changes the system: the first command of :on is that DISM call.
        Assert.All(lines.Skip(on + 1).Take(check - 1 - on - 1), l => Assert.StartsWith("::", l));
        var pending = lines.IndexOf(":pending");
        Assert.True(pending > check);
        Assert.Contains("restart your computer", lines[pending + 1]);
        Assert.Equal("exit /b 3", lines.Skip(pending).First(l => l.StartsWith("exit /b")));
    }
}
