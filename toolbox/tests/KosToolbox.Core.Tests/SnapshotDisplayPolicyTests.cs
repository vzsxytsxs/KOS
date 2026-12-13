using KosToolbox.Core.Services;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>Snapshots of older KOS images keep the Display Policy Service disabled: a restore leaves it as it is and says so.</summary>
public class SnapshotDisplayPolicyTests
{
    static readonly Dictionary<string, int> NoOverride = new();

    [Theory]
    [InlineData("DispBrokerDesktopSvc", 4, true)]
    [InlineData("dispbrokerdesktopsvc", 4, true)]
    [InlineData("DispBrokerDesktopSvc", 2, false)]
    [InlineData("DispBrokerDesktopSvc", 3, false)]
    [InlineData("Spooler", 4, false)]
    public void OnlyDisablingTheDisplayPolicyServiceIsSkipped(string service, int start, bool skipped) =>
        Assert.Equal(skipped ? Txt.RestoreSkippedDisplayPolicy : null, ServiceSnapshots.RestoreSkipped(service, start));

    [Fact]
    public void VerifySaysSkipped_NotAMismatch()
    {
        // The elevated restore only returns an exit code: the page learns about the skip from Verify. Answered before the registry is read.
        var snap = new ServiceSnapshot("Custom.1", null, null, [new ServiceState("dispbrokerdesktopsvc", 4, null, NoOverride)]);
        var item = Assert.Single(ServiceSnapshots.Verify(snap, ["DispBrokerDesktopSvc"]));
        Assert.False(item.Ok);
        Assert.Equal(Txt.RestoreSkippedDisplayPolicy, item.Error);
    }

    [Fact]
    public void RestoreAsksBeforeItWrites()
    {
        // Restore itself writes HKLM (not run here: it would change this PC); the skip comes before both ways it writes.
        var core = Path.Combine(Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), "..")), "toolbox", "src", "KosToolbox.Core");
        var text = File.ReadAllText(Path.Combine(core, "Services", "ServiceSnapshots.cs"));
        var restore = text.IndexOf("public static RestoreResult Restore(", StringComparison.Ordinal);
        var ask = text.IndexOf("RestoreSkipped(n, item.Start)", restore, StringComparison.Ordinal);
        Assert.True(ask > restore && ask < text.IndexOf("RestoreDirect(root, n, item)", restore, StringComparison.Ordinal) && ask < text.IndexOf("RestoreViaSettings(n, item)", restore, StringComparison.Ordinal));
        Assert.Contains("continue;", text[ask..text.IndexOf("RestoreDirect(root, n, item)", restore, StringComparison.Ordinal)]);
    }
}
