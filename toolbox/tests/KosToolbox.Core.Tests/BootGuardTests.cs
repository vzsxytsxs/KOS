using KosToolbox.Core.Catalog;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Safety;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The boot safety net (Phase 15 item 5): the pending state's format, the boot state machine, the Engine's confirmation, the undo at
/// boot and the recovery script. Fakes and temp folders only: nothing here writes the BCD, the registry or a scheduled task.
/// </summary>
[Collection("AppPaths.DataRoot")]
public sealed class BootGuardTests : IDisposable
{
    const string Entry = "{d7efe375-e884-11f1-83eb-ce508b4280a6}";
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-bootguard-" + Guid.NewGuid().ToString("N"));
    readonly string _oldData = AppPaths.DataRoot, _oldRoot = AppPaths.TheKosRoot;

    public BootGuardTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS"); // undone.txt and the pending state: never the real ProgramData
    }

    public void Dispose()
    {
        AppPaths.DataRoot = _oldData;
        AppPaths.TheKosRoot = _oldRoot;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }

    static GuardState State(int boots, params GuardChange[] changes) => new(boots, 120, Entry, changes);

    [Fact]
    public void ThePendingFileIsReadBackExactlyAndAnythingElseIsRefused()
    {
        var s = State(1, new GuardChange("disable-dynamic-tick", "Yes", "unset"), new GuardChange("hvci", "on", "off"));
        var back = GuardState.Parse(s.Format())!;
        Assert.Equal(s.Boots, back.Boots);
        Assert.Equal(s.ConfirmSeconds, back.ConfirmSeconds);
        Assert.Equal(s.Entry, back.Entry);
        Assert.Equal(s.Changes, back.Changes);

        foreach (var bad in new[]
        {
            "boots=1\r\nconfirm=120\r\n",                                             // no change
            "confirm=120\r\nchange=hvci on off\r\n",                                   // no boots
            "boots=1\r\nconfirm=5\r\nchange=hvci on off\r\n",                          // confirm under the minimum
            "boots=1\r\nconfirm=120\r\nchange=hvci on off\r\nrun=cmd.exe\r\n",          // a key it doesn't know
            "boots=1\r\nconfirm=120\r\nchange=hvci on off & calc\r\n",                  // more than three words
            "boots=1\r\nconfirm=120\r\nchange=hvci on C:\\x.cmd\r\n",                   // a path for an option
            "boots=1\r\nconfirm=120\r\nchange=hvci on \"off\"\r\n",
            "boots=1\r\nboots=0\r\nconfirm=120\r\nchange=hvci on off\r\n",              // twice
            "boots=1\r\nconfirm=120\r\nentry={not-a-guid}\r\nchange=hvci on off\r\n",
            "boots=-1\r\nconfirm=120\r\nchange=hvci on off\r\n",
            "garbage",
        })
            Assert.Null(GuardState.Parse(bad));
        Assert.Null(GuardState.Parse(null));
        Assert.Null(GuardState.Parse(new string('x', 20_000)));
    }

    [Fact]
    public void AddingKeepsTheFirstBeforeAndASetBackRemovesTheChange()
    {
        var s = GuardState.Add(null, new GuardChange("hvci", "on", "off"), 5, Entry)!;
        Assert.Equal(GuardState.MinConfirm, s.ConfirmSeconds); // clamped
        Assert.Equal(Entry, s.Entry);
        s = s with { Boots = 1 };
        s = GuardState.Add(s, new GuardChange("dep", "off", "on"), 99_999, "{00000000-0000-0000-0000-000000000000}")!;
        Assert.Equal(0, s.Boots);                          // a new change counts from zero
        Assert.Equal(GuardState.MaxConfirm, s.ConfirmSeconds);
        Assert.Equal(Entry, s.Entry);                      // the first entry stays
        s = GuardState.Add(s, new GuardChange("hvci", "auto", "on"), 120, Entry)!; // changed again: the first "before" wins
        Assert.Equal(new GuardChange("hvci", "auto", "off"), s.Changes[0]);
        s = GuardState.Add(s, new GuardChange("hvci", "off", "auto"), 120, Entry)!; // back to the first before: nothing to undo
        Assert.Equal(new[] { "dep" }, s.Changes.Select(c => c.Tweak));
        Assert.Null(GuardState.Add(s, new GuardChange("dep", "on", "off"), 120, Entry));
        Assert.Null(GuardState.Add(null, new GuardChange("dep", "on", "on"), 120, Entry)); // no change at all
    }

    [Fact]
    public void TheThirdBootWithoutAConfirmationUndoes()
    {
        Assert.Equal(BootStep.Nothing, GuardState.OnBoot(null).Step);
        var s = State(0, new GuardChange("hvci", "on", "off"));
        var (step1, s1) = GuardState.OnBoot(s);
        Assert.Equal((BootStep.Count, 1), (step1, s1!.Boots));
        var (step2, s2) = GuardState.OnBoot(s1);
        Assert.Equal((BootStep.Count, 2), (step2, s2!.Boots));
        var (step3, s3) = GuardState.OnBoot(s2);
        Assert.Equal((BootStep.Undo, 3), (step3, s3!.Boots));
        Assert.Equal(2, GuardState.Limit);
    }

    [Fact]
    public void TheEngineConfirmsOnlyInALaterBootAndAfterRunningLongEnough()
    {
        var s = State(0, new GuardChange("hvci", "on", "off"));
        Assert.False(GuardState.CanConfirm(s, TimeSpan.FromHours(1)));          // the boot the change was made in
        Assert.False(GuardState.CanConfirm(s with { Boots = 1 }, TimeSpan.FromSeconds(119)));
        Assert.True(GuardState.CanConfirm(s with { Boots = 1 }, TimeSpan.FromSeconds(120)));
        Assert.True(GuardState.CanConfirm(s with { Boots = 2 }, TimeSpan.FromSeconds(500)));
        Assert.False(GuardState.CanConfirm(null, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void AtBootItCountsThenUndoesNewestFirstAndRestartsOnlyWhenEveryUndoWorked()
    {
        GuardState? saved = State(0, new GuardChange("hvci", "on", "off"), new GuardChange("dep", "off", "on"));
        var undone = new List<string>();
        var restarts = 0;
        var fail = "";
        int Boot() => BootGuard.RunAtBoot(() => saved, s => saved = s, c => { undone.Add(c.Tweak); return c.Tweak != fail; }, _ => false, () => restarts++);

        Assert.Equal(0, Boot());
        Assert.Equal(1, saved!.Boots);
        Assert.Equal(0, Boot());
        Assert.Equal(2, saved!.Boots);
        Assert.Empty(undone);
        Assert.Equal(0, Boot());
        Assert.Equal(new[] { "dep", "hvci" }, undone); // newest first
        Assert.Null(saved);                           // the pending state goes
        Assert.Equal(1, restarts);
        Assert.Equal(0, Boot());                      // nothing pending: nothing more, no second restart
        Assert.Equal(1, restarts);

        // a failed undo: the pending state still goes (never an undo loop) and Windows isn't restarted
        saved = State(2, new GuardChange("hvci", "on", "off"));
        fail = "hvci";
        Assert.Equal(1, Boot());
        Assert.Null(saved);
        Assert.Equal(1, restarts);

        // an undo that throws counts as failed
        saved = State(2, new GuardChange("hvci", "on", "off"));
        Assert.Equal(1, BootGuard.RunAtBoot(() => saved, s => saved = s, _ => throw new InvalidOperationException("bcdedit"), _ => false, () => restarts++));
        Assert.Equal(1, restarts);
    }

    [Fact]
    public void ALessSecureOptionBeforeIsHeldNotPutBackByTheBootTask()
    {
        Assert.True(BootGuard.LowersSecurity(new GuardChange("hvci", "on", "off")));   // memory integrity off asks to confirm: never from power cycles
        Assert.False(BootGuard.LowersSecurity(new GuardChange("hvci", "off", "on")));
        Assert.False(BootGuard.LowersSecurity(new GuardChange("disable-dynamic-tick", "Yes", "unset")));
        Assert.True(BootGuard.LowersSecurity(new GuardChange("no-such-tweak", "on", "off"))); // unknown: never automatic
        // every protected tweak: the boot task never lands on its less secure option, High risk or not (LSA protection, SEHOP, UAC…)
        foreach (var t in KosCatalog.Tweaks.Where(BootGuard.Guarded))
            foreach (var o in t.Options.Where(o => o.Key == t.LessSecureOption))
                Assert.True(BootGuard.LowersSecurity(new GuardChange(t.Id, t.Options.First(x => x.Key != o.Key).Key, o.Key)), t.Id);
        Assert.Contains(KosCatalog.Tweaks.Where(BootGuard.Guarded), t => t.LessSecureOption is not null && t.Risk != TweakRisk.High);

        GuardState? saved = State(2, new GuardChange("disable-dynamic-tick", "Yes", "unset"), new GuardChange("hvci", "on", "off"));
        var undone = new List<string>();
        var restarts = 0;
        int Boot() => BootGuard.RunAtBoot(() => saved, s => saved = s, c => { undone.Add(c.Tweak); return true; }, c => c.Tweak == "hvci", () => restarts++);
        Assert.Equal(0, Boot());
        Assert.Equal(new[] { "disable-dynamic-tick" }, undone); // hvci stays as it is
        Assert.Null(saved);
        Assert.Equal(1, restarts);
        var u = BootGuard.ParseUndone(File.ReadAllText(GuardFiles.Undone), DateTime.Now)!;
        Assert.Equal(new[] { "disable-dynamic-tick" }, u.Changes.Select(c => c.Tweak));
        Assert.Equal(new[] { "hvci" }, u.Held.Select(c => c.Tweak));

        // only held changes: nothing written, no restart, and Home still has something to say
        saved = State(2, new GuardChange("hvci", "on", "off"));
        undone.Clear();
        Assert.Equal(0, Boot());
        Assert.Empty(undone);
        Assert.Equal(1, restarts);
        u = BootGuard.ParseUndone(File.ReadAllText(GuardFiles.Undone), DateTime.Now)!;
        Assert.Empty(u.Changes);
        Assert.Equal("hvci", u.Held.Single().Tweak);
    }

    [Fact]
    public void ArmingWritesNothingWhenTheBootTaskCantBeRegistered()
    {
        var steps = new List<string>();
        var state = State(0, new GuardChange("hvci", "on", "off"));
        Assert.Throws<InvalidOperationException>(() => BootGuard.Commit(state, "script", () => throw new InvalidOperationException("schtasks"), _ => steps.Add("script"), _ => steps.Add("save")));
        Assert.Empty(steps);
        BootGuard.Commit(state, "script", () => steps.Add("task"), _ => steps.Add("script"), _ => steps.Add("save"));
        Assert.Equal(new[] { "task", "script", "save" }, steps);
        steps.Clear();
        BootGuard.Commit(null, null, () => steps.Add("task"), _ => steps.Add("script"), _ => steps.Add("save")); // nothing left pending: no task needed
        Assert.Equal(new[] { "script", "save" }, steps);
    }

    [Fact]
    public void ThePendingStateHoldsAtMostMaxChanges()
    {
        var many = Enumerable.Range(0, GuardState.MaxChanges).Select(i => new GuardChange($"t{i}", "on", "off")).ToArray();
        Assert.NotNull(GuardState.Parse(State(0, many).Format()));
        Assert.Null(GuardState.Parse(State(0, many.Append(new GuardChange("one-more", "on", "off")).ToArray()).Format()));
    }

    [Fact]
    public void TheRestartChangesOfTheCatalogAreProtectedAndScriptsOrUserSettingsAreNot()
    {
        foreach (var id in new[] { "disable-dynamic-tick", "use-platform-clock", "hypervisor", "dep", "hvci", "vbs" })
            Assert.True(BootGuard.Guarded(KosCatalog.Find(id)!), id);
        Assert.False(BootGuard.Guarded(KosCatalog.Find("login-screen-command-prompt")!)); // a script
        Assert.All(KosCatalog.Tweaks.Where(BootGuard.Guarded), t => Assert.True(t.RequiresReboot && t.Scripts.Count == 0, t.Id));

        var user = Tweak.Toggle("t-user", "u", "u", "windows").Reg(Hive.CurrentUser, @"Software\x", "v", RegistryValueKind.DWord, "1", "0");
        user.RequiresReboot = true;
        Assert.False(BootGuard.Guarded(user));
        var hardware = Tweak.Toggle("t-hw", "h", "h", "windows").Reg(Hive.LocalMachine, @"HARDWARE\x", "v", RegistryValueKind.DWord, "1", "0");
        hardware.RequiresReboot = true;
        Assert.False(BootGuard.Guarded(hardware));      // only SYSTEM\CurrentControlSet and SOFTWARE have an offline hive here
        var quoted = Tweak.Toggle("t-q", "q", "q", "windows").Reg(Hive.LocalMachine, @"SOFTWARE\x", "v", RegistryValueKind.String, "a\"&calc", "b");
        quoted.RequiresReboot = true;
        Assert.False(BootGuard.Guarded(quoted));        // a string value: only DWORDs (plain digits) go into the script
        var name = Tweak.Toggle("t-name", "n", "n", "windows").Reg(Hive.LocalMachine, @"SOFTWARE\x", "v\"&calc", RegistryValueKind.DWord, "1", "0");
        name.RequiresReboot = true;
        Assert.False(BootGuard.Guarded(name));          // a value name the prompt would read as a command
        var percent = Tweak.Toggle("t-p", "p", "p", "windows").Reg(Hive.LocalMachine, @"SOFTWARE\%x%", "v", RegistryValueKind.DWord, "1", "0");
        percent.RequiresReboot = true;
        Assert.False(BootGuard.Guarded(percent));
        var noReboot = Tweak.Toggle("t-n", "n", "n", "windows").Reg(Hive.LocalMachine, @"SOFTWARE\x", "v", RegistryValueKind.DWord, "1", "0");
        Assert.False(BootGuard.Guarded(noReboot));
    }

    [Fact]
    public void TheRecoveryScriptPutsBackTheCatalogsValuesOnTheBootedEntryAndOfflineHives()
    {
        var script = BootGuard.Script(State(1, new GuardChange("disable-dynamic-tick", "Yes", "unset"), new GuardChange("hvci", "on", "off")))!;
        var lines = script.Split("\r\n");
        Assert.Contains($"bcdedit /deletevalue {Entry} disabledynamictick >nul 2>&1", lines);
        Assert.Contains("reg add \"%SYS%\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity\" /v \"Enabled\" /t REG_DWORD /d \"0\" /f >nul || set FAIL=1", lines);
        Assert.Contains("reg delete \"%SOFT%\\Policies\\Microsoft\\Windows\\DeviceGuard\" /v \"HypervisorEnforcedCodeIntegrity\" /f >nul 2>&1", lines);
        Assert.Contains("reg load HKLM\\KOS_SYS \"%D%\\Windows\\System32\\config\\SYSTEM\" >nul || (echo Could not open the Windows on %D%. & exit /b 2)", lines);
        Assert.Contains("set \"N=00%CS%\"", lines);
        Assert.Contains("set \"SYS=HKLM\\KOS_SYS\\ControlSet%N:~-3%\"", lines); // ControlSet001, and ControlSet010 past 9
        Assert.Contains("set \"SYS=HKLM\\SYSTEM\\CurrentControlSet\"", lines); // from Windows itself: the live hive
        // newest first, then the pending state goes and undone.txt says what
        Assert.True(Array.FindIndex(lines, l => l.Contains("HypervisorEnforcedCodeIntegrity")) < Array.FindIndex(lines, l => l.Contains("disabledynamictick")));
        var fail = Array.IndexOf(lines, "if \"%FAIL%\"==\"1\" (echo Some steps failed: nothing was marked as undone. & exit /b 1)");
        Assert.True(fail > 0 && fail < Array.IndexOf(lines, "del \"%G%pending.txt\" >nul 2>&1"));
        Assert.Contains(">> \"%G%undone.txt\" echo change=hvci on off", lines);
        Assert.DoesNotContain(lines, l => l.Contains("{current}")); // in WinRE {current} is the recovery entry
        var set = BootGuard.Script(State(1, new GuardChange("hypervisor", "off", "on")))!.Split("\r\n");
        Assert.Contains($"bcdedit /set {Entry} hypervisorlaunchtype Auto || set FAIL=1", set);

        Assert.Null(BootGuard.Script(new GuardState(1, 120, null, new[] { new GuardChange("hvci", "on", "off") })));         // no entry
        Assert.Null(BootGuard.Script(State(1, new GuardChange("login-screen-command-prompt", "on", "off"))));              // not protectable
        Assert.Null(BootGuard.Script(State(1, new GuardChange("no-such-tweak", "on", "off"))));
    }

    [Fact]
    public void TheUndoAtBootRefusesAnythingButAProtectedTweaksOwnOption()
    {
        Assert.False(BootGuard.UndoOne(new GuardChange("no-such-tweak", "on", "off")));
        Assert.False(BootGuard.UndoOne(new GuardChange("login-screen-command-prompt", "off", "on"))); // a script: never from the boot task
        Assert.False(BootGuard.UndoOne(new GuardChange("hvci", "on", "maybe")));                        // not one of its options
    }

    [Fact]
    public void ArmingNeedsAKnownStateBeforeAndTheInstalledToolbox()
    {
        var hvci = KosCatalog.Find("hvci")!;
        Assert.Contains("none of its options", BootGuard.Arm(hvci, "on", new TweakState(TweakStatus.Unknown, null, null))); // matched no option: no undo id
        Assert.Contains("none of its options", BootGuard.Arm(hvci, "on", new TweakState(TweakStatus.Matched, "maybe", null)));
        Assert.Contains("Program Files", BootGuard.Arm(hvci, "on", new TweakState(TweakStatus.Matched, "off", null))); // the test host isn't the installed Toolbox
        Assert.Null(BootGuard.Arm(hvci, "off", new TweakState(TweakStatus.Matched, "off", null)));      // nothing changes
        Assert.Null(BootGuard.Arm(KosCatalog.Find("login-screen-command-prompt")!, "on", new TweakState(TweakStatus.Matched, "off", null))); // not protected: nothing to do
    }

    [Fact]
    public void TheConfirmTimeComesFromTheSettingsClamped()
    {
        Assert.Equal(GuardState.DefaultConfirm, BootGuard.ConfirmSeconds()); // no settings file
        File.WriteAllText(AppPaths.Settings, "{\"BootGuardConfirmSeconds\": 5}");
        Assert.Equal(GuardState.MinConfirm, BootGuard.ConfirmSeconds());
        File.WriteAllText(AppPaths.Settings, "{\"BootGuardConfirmSeconds\": 600}");
        Assert.Equal(600, BootGuard.ConfirmSeconds());
        File.WriteAllText(AppPaths.Settings, "{\"BootGuardConfirmSeconds\": 99999}");
        Assert.Equal(GuardState.MaxConfirm, BootGuard.ConfirmSeconds());
        File.WriteAllText(AppPaths.Settings, "not json");
        Assert.Equal(GuardState.DefaultConfirm, BootGuard.ConfirmSeconds());
    }

    [Fact]
    public void TheToolboxReadsWhatWasUndoneAndWhy()
    {
        var at = new DateTime(2026, 12, 8, 10, 0, 0);
        var u = BootGuard.ParseUndone("reason=boots\r\nchange=hvci on off\r\nchange=dep off on\r\n", at)!;
        Assert.Equal("boots", u.Reason);
        Assert.Equal(new[] { "hvci", "dep" }, u.Changes.Select(c => c.Tweak));
        Assert.Equal("recovery", BootGuard.ParseUndone("reason=recovery \r\nchange=hvci on off\r\n", at)!.Reason); // cmd's echo leaves a space
        Assert.Null(BootGuard.ParseUndone("reason=whatever\r\nchange=hvci on off\r\n", at));
        Assert.Null(BootGuard.ParseUndone("reason=boots\r\n", at));
        var held = BootGuard.ParseUndone("reason=boots\r\nheld=hvci on off\r\n", at)!;
        Assert.Empty(held.Changes);
        Assert.Equal("hvci", held.Held.Single().Tweak);
        Assert.Null(BootGuard.ParseUndone("reason=boots\r\nkept=hvci on off\r\n", at));
        Assert.DoesNotContain(BootGuard.ParseUndone("reason=boots\r\nchange=hvci on off\r\nchange=x y C:\\z\r\n", at)!.Changes, c => c.Tweak == "x");
    }
}
