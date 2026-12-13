using KosToolbox.Core.Services;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>Snapshots of older KOS images keep the Display Policy Service disabled: a restore leaves it as it is and says so.</summary>
public class SnapshotDisplayPolicyTests
{
    static readonly Dictionary<string, int> NoOverride = new();

    static ServiceState State(string name, int start, int? overrideStart = null) =>
        new(name, start, null, overrideStart is { } o ? new Dictionary<string, int> { ["0"] = o } : NoOverride);

    [Theory]
    [InlineData("DispBrokerDesktopSvc", 4, null, true)]
    [InlineData("dispbrokerdesktopsvc", 4, null, true)]
    [InlineData("DispBrokerDesktopSvc", 2, 4, true)]    // disabled by a StartOverride
    [InlineData("DispBrokerDesktopSvc", 2, null, false)]
    [InlineData("DispBrokerDesktopSvc", 3, 3, false)]
    [InlineData("Spooler", 4, null, false)]
    public void OnlyDisablingTheDisplayPolicyServiceIsSkipped(string service, int start, int? overrideStart, bool skipped) =>
        Assert.Equal(skipped ? Txt.RestoreSkippedDisplayPolicy : null, ServiceSnapshots.RestoreSkipped(service, State(service, start, overrideStart)));

    [Fact]
    public void RestoreWritesTheOthers_NeverTheDisabledDisplayPolicyService()
    {
        var written = new List<string>();
        void Write(string n, ServiceState s) => written.Add($"{n}={s.Start}");
        var skipped = ServiceSnapshots.RestoreOne("DispBrokerDesktopSvc", State("dispbrokerdesktopsvc", 4), Write);
        var overridden = ServiceSnapshots.RestoreOne("DispBrokerDesktopSvc", State("DispBrokerDesktopSvc", 2, 4), Write);
        var other = ServiceSnapshots.RestoreOne("Spooler", State("Spooler", 4), Write);
        var on = ServiceSnapshots.RestoreOne("DispBrokerDesktopSvc", State("DispBrokerDesktopSvc", 2), Write);
        // The service being restored decides, not the name inside the saved state.
        var named = ServiceSnapshots.RestoreOne("DispBrokerDesktopSvc", State("Other", 4), Write);
        Assert.Equal(["Spooler=4", "DispBrokerDesktopSvc=2"], written);
        Assert.False(named.Ok);
        Assert.Equal(new ServiceRestoreItem("DispBrokerDesktopSvc", false, Txt.RestoreSkippedDisplayPolicy), skipped);
        Assert.Equal(new ServiceRestoreItem("DispBrokerDesktopSvc", false, Txt.RestoreSkippedDisplayPolicy), overridden);
        Assert.Equal(new ServiceRestoreItem("Spooler", true, null), other);
        Assert.Equal(new ServiceRestoreItem("DispBrokerDesktopSvc", true, null), on);
    }

    [Fact]
    public void VerifySaysSkipped_NotAMismatch()
    {
        // The elevated restore only returns an exit code: the page learns about the skip from Verify. Answered before the registry is read.
        var snap = new ServiceSnapshot("Custom.1", null, null, [State("dispbrokerdesktopsvc", 4)]);
        var item = Assert.Single(ServiceSnapshots.Verify(snap, ["DispBrokerDesktopSvc"]));
        Assert.False(item.Ok);
        Assert.Equal(Txt.RestoreSkippedDisplayPolicy, item.Error);
    }
}
