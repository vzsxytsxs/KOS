using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Safety;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The boot safety net in the Toolbox: the last undo until this user dismisses it, what waits for a good start, the confirm time.</summary>
[Collection("AppPaths.DataRoot")]
public sealed class BootGuardViewModelTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-bootguard-vm-" + Guid.NewGuid().ToString("N"));
    readonly string _oldData = AppPaths.DataRoot;

    public BootGuardViewModelTests() { Directory.CreateDirectory(_dir); AppPaths.DataRoot = _dir; }

    public void Dispose()
    {
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }

    [Fact]
    public void TheLastUndoShowsUntilDismissedAndANewerOneShowsAgain()
    {
        var settings = new AppSettings();
        GuardUndone? undone = new("boots", new[] { new GuardChange("disable-dynamic-tick", "Yes", "unset") }, Array.Empty<GuardChange>(), new DateTime(2026, 12, 8, 10, 0, 0));
        var vm = new BootGuardViewModel(() => null, () => undone, settings);
        vm.Refresh();
        Assert.True(vm.ShowUndone);
        Assert.Contains("disabledynamictick (BCD)", vm.UndoneText); // the catalog's name, not the id
        Assert.Contains("twice", vm.UndoneText);
        var dismissed = 0;
        vm.Dismissed += () => dismissed++;
        vm.DismissCommand.Execute(null);
        Assert.False(vm.ShowUndone);
        Assert.Equal(1, dismissed);
        Assert.Equal(undone.At, settings.BootGuardSeenAt);
        Assert.Contains("BootGuardSeenAt", File.ReadAllText(AppPaths.Settings)); // saved for this user

        vm.Refresh();
        Assert.False(vm.ShowUndone); // the same undo stays dismissed
        undone = undone with { Reason = "recovery", At = undone.At.AddHours(1) };
        vm.Refresh();
        Assert.True(vm.ShowUndone);
        Assert.Contains("kos-undo", vm.UndoneText);

        // held by the boot task (its option before is the less secure one): said, and how to put it back by hand
        undone = undone with { Reason = "boots", Changes = Array.Empty<GuardChange>(), Held = new[] { new GuardChange("hvci", "on", "off") }, At = undone.At.AddHours(1) };
        vm.Refresh();
        Assert.True(vm.ShowUndone);
        Assert.Contains("Memory integrity", vm.UndoneText);
        Assert.Contains("less secure", vm.UndoneText);
        Assert.DoesNotContain("put back:", vm.UndoneText);

        undone = null;
        vm.Refresh();
        Assert.False(vm.ShowUndone);
    }

    [Fact]
    public void ItSaysWhatWaitsForAGoodStartAndSavesTheConfirmTime()
    {
        var settings = new AppSettings { BootGuardConfirmSeconds = 300 };
        GuardState? pending = null;
        var vm = new BootGuardViewModel(() => pending, () => null, settings);
        Assert.Equal(300, vm.Confirm.Value);
        vm.Refresh();
        Assert.Equal(Core.Text.Txt.BootGuardNothingPending, vm.Status);
        pending = new GuardState(1, 120, null, new[] { new GuardChange("hvci", "off", "on") });
        vm.Refresh();
        Assert.Contains("Memory integrity", vm.Status);
        Assert.Contains("1 start", vm.Status);

        vm.Confirm = vm.Choices.Single(c => c.Value == 60);
        Assert.Equal(60, settings.BootGuardConfirmSeconds);
        Assert.Equal(60, BootGuard.ConfirmSeconds()); // what the elevated side reads when it arms
        Assert.Equal(@"C:\ProgramData\TheKOS\BootGuard\kos-undo", vm.RecoveryCommand);

        // a value edited out of range in the file is shown clamped
        Assert.Equal(GuardState.MaxConfirm, new BootGuardViewModel(() => null, () => null, new AppSettings { BootGuardConfirmSeconds = 99_999 }).Confirm.Value);
    }
}
