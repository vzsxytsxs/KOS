using System.Diagnostics;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Cross Device Resume is off through the DisableCrossDeviceResume policy, not by removing its exe: with the exe missing the shell
/// shows "Windows cannot find ...CrossDeviceResume.exe" at every sign-in. The image, the post-setup list and the catalog agree.
/// </summary>
[Collection(nameof(TrustedInstallerSuperUserTests))] // sets TrustedInstaller.Exe
public class CrossDeviceResumeTests
{
    static Tweak Entry => KosCatalog.Find("cross-device-resume")!;

    [Fact]
    public void EveryOffValueOfTheCatalogIsWhatTheImageLeaves()
    {
        Assert.Equal(Tweak.Off, Entry.KosDefault);
        Assert.Equal(6, Entry.Specs.Count);
        foreach (var spec in Entry.Specs.Where(s => s.Setting is not CrossDeviceResumeExeSetting && !UserPolicy(s) && !s.Targets[Tweak.Off].Ignore)) // the user policy: next test
        {
            var reg = Assert.IsType<RegistrySetting>(spec.Setting);
            var root = reg.Hive == Hive.LocalMachine ? "HKLM" : "HKCU";
            var expected = KosExpected.Embedded.Registry.SingleOrDefault(e =>
                e.Root == root && string.Equals(e.Key, reg.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Name, reg.Name, StringComparison.OrdinalIgnoreCase));
            Assert.True(expected != null, $@"{root}\{reg.Path}|{reg.Name} is not in kos-expected.json: the image doesn't set it");
            Assert.Equal(spec.Targets[Tweak.Off].Value, expected!.Data.GetString());
        }
    }

    [Fact]
    public void TheShellPolicyIsSetForTheUserWithItsProviderMark()
    {
        // The policy's scope is the user: the shell ignored current\device and default\ (26200.9974), and a value without _ProviderSet.
        var policy = Entry.Specs.Where(UserPolicy).ToList();
        Assert.Equal(["DisableCrossDeviceResume", "DisableCrossDeviceResume_ProviderSet"], policy.Select(s => ((RegistrySetting)s.Setting).Name));
        var module = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), @"src\ProgramData\TheKOS\bin\2\RunOnce\64-searchhost.cmd"));
        foreach (var spec in policy)
        {
            var reg = (RegistrySetting)spec.Setting;
            Assert.Equal("1", spec.Targets[Tweak.Off].Value);
            Assert.Null(spec.Targets[Tweak.On].Value);
            Assert.Contains($"reg add \"HKLM\\{reg.Path.Replace(RegistrySetting.UserSid, "%%~S")}\" /v \"{reg.Name}\" /t REG_DWORD /d \"1\" /f", module);
        }
        Assert.DoesNotContain(KosExpected.Embedded.Registry, e => e.Key.Contains(@"PolicyManager\current\device\Connectivity", StringComparison.OrdinalIgnoreCase));
    }

    static bool UserPolicy(SettingSpec s) => s.Setting is RegistrySetting { Path: @"SOFTWARE\Microsoft\PolicyManager\current\{user-sid}\Connectivity" };

    [Fact]
    public void TheUserSidIsFilledInWhereTheValueIsReadAndWrittenButNotInTheKey()
    {
        var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        var parent = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        var setting = new RegistrySetting(Hive.CurrentUser, parent + @"\{user-sid}\x", "v", Microsoft.Win32.RegistryValueKind.DWord);
        try
        {
            setting.Write("1");
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{parent}\{sid}\x")) Assert.Equal(1, key?.GetValue("v"));
            Assert.Equal("1", setting.Read());
            Assert.Contains("{user-sid}", setting.Key);
            setting.Write(null);
            Assert.Null(setting.Read());
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(parent, false); }
    }

    /// <summary>A standard user who elevates with an administrator's password: the elevated process is the administrator's, the policy must be the user's.</summary>
    [Fact]
    public async Task ElevatedWithAnotherAccountTheUsersPolicyIsWrittenReadBackAndRemoved()
    {
        if (!Elevation.IsAdmin) return; // writes a test key in HKLM
        const string user = "S-1-5-21-1111111111-2222222222-3333333333-1001";
        var own = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        Assert.NotEqual(own, user);
        var parent = @"SOFTWARE\KosTest-" + Guid.NewGuid().ToString("N");
        var policy = new RegistrySetting(Hive.LocalMachine, parent + @"\{user-sid}\Connectivity", "Off", Microsoft.Win32.RegistryValueKind.DWord);
        var tweak = Tweak.Toggle("test-user-policy", "t", "d", "p").Add(policy, (Tweak.On, new Target(false, null)), (Tweak.Off, Target.Set("1")));
        var (find, sid) = (ElevatedJob.FindTweak, SignedInUser.Sid);
        using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
        object? Value(string who) { using var k = hklm.OpenSubKey($@"{parent}\{who}\Connectivity"); return k?.GetValue("Off"); }
        try
        {
            ElevatedJob.FindTweak = id => id == tweak.Id ? tweak : null;
            SignedInUser.Sid = () => user;
            using (var k = hklm.CreateSubKey($@"{parent}\{own}\Connectivity")) k.SetValue("Off", 7); // the administrator's own: never touched
            var off = new ElevatedJob { TweakId = tweak.Id, Option = Tweak.Off };
            off.Validate();
            Assert.Equal(ElevatedJob.ExitOk, await off.ExecuteAsync());
            Assert.Equal(1, Value(user));
            Assert.Equal("1", policy.Read()); // the unelevated side reads the same one back
            Assert.Equal(ElevatedJob.ExitOk, await new ElevatedJob { TweakId = tweak.Id, Option = Tweak.On }.ExecuteAsync());
            Assert.Null(Value(user));
            Assert.Null(policy.Read());
            Assert.Equal(7, Value(own));
        }
        finally
        {
            (ElevatedJob.FindTweak, SignedInUser.Sid) = (find, sid);
            hklm.DeleteSubKeyTree(parent, false);
        }
    }

    [Fact]
    public void TheUserIsTheSessionsNotTheProcesss()
    {
        const string admin = "S-1-5-21-1-2-3-500", user = "S-1-5-21-1-2-3-1001";
        string Never(string d, string u) => throw new Xunit.Sdk.XunitException("looked up");
        Assert.Equal(user, SignedInUser.Resolve("Ana", "PC", @"PC\Admin", admin, (d, u) => (d, u) == ("PC", "Ana") ? user : ""));
        Assert.Equal(admin, SignedInUser.Resolve("ADMIN", "pc", @"PC\Admin", admin, Never)); // the same account, no lookup
        Assert.Equal("S-1-5-18", SignedInUser.Resolve("", "", @"NT AUTHORITY\SYSTEM", "S-1-5-18", Never)); // session 0
        foreach (var bad in new[] { "S-1-5-18", "S-1-5-32-544", "S-1-1-0", @"S-1-5-21-1-2-3-1001\..\device", "device", "" })
            Assert.Throws<InvalidOperationException>(() => SignedInUser.Resolve("Ana", "PC", @"PC\Admin", admin, (_, _) => bad));
        Assert.Throws<InvalidOperationException>(() => SignedInUser.Resolve("Ana", "PC", @"PC\Admin", admin, (_, _) => throw new System.Security.Principal.IdentityNotMappedException()));
        Assert.True(SignedInUser.IsPerson("S-1-12-1-1-2-3-4"));
        Assert.Equal(System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value, SignedInUser.Sid()); // these tests run as whoever is signed in
    }

    /// <summary>The KOS state check covers the policy through this entry (its SID isn't in kos-expected.json, which is one list for every PC): lost, it is reported and offered back.</summary>
    [Fact]
    public void TheKosStateCheckReportsALostPolicyAndOffersItBack()
    {
        Assert.Contains(KosCatalog.Tweaks, t => t == Entry && t.DefaultFor(KosProfile.Basic) == Tweak.Off && t.DefaultFor(KosProfile.Advanced) == Tweak.Off);
        List<KosItem> items = [];
        int compared = 0, unreadable = 0;
        KosCheck.CheckTweaks([Entry], t => t.DefaultFor(KosProfile.Basic), new Dictionary<string, HistoryEntry>(), KosCatalog.Find, _ => new TweakState(TweakStatus.Partial, null, null), () => false,
            items, ref compared, ref unreadable, () => { }, default);
        var item = Assert.Single(items);
        Assert.Equal("tweak:cross-device-resume", item.Id);
        Assert.True(item.Machine);
        Assert.Null(item.NotFixable);
    }

    /// <summary>Older images left the policy under current\device, where nothing reads it: turning the feature on clears it, off leaves it.</summary>
    [Fact]
    public void TurningItOnClearsWhatOlderImagesLeft()
    {
        var old = Assert.Single(Entry.Specs, s => s.Setting is RegistrySetting { Path: @"SOFTWARE\Microsoft\PolicyManager\current\device\Connectivity" });
        Assert.True(old.Targets[Tweak.Off].Ignore);
        Assert.False(old.Targets[Tweak.On].Ignore);
        Assert.Null(old.Targets[Tweak.On].Value);
    }

    [Fact]
    public void BothOptionsNeedTheExeAndRestoreNeverRemovesIt()
    {
        var exe = Assert.Single(Entry.Specs, s => s.Setting is CrossDeviceResumeExeSetting);
        Assert.False(exe.Optional);
        Assert.Equal("present", exe.Targets[Tweak.On].Value);
        Assert.Equal("present", exe.Targets[Tweak.Off].Value);
        // a saved "missing" (the state before) is never written back: undo can't bring the sign-in error back
        Assert.False(((ISetting)exe.Setting).AcceptsSavedValue("missing"));
        Assert.Throws<NotSupportedException>(() => exe.Setting.Write("missing"));
        // nor is "missing" saved as the state from before: "restore original" puts the policy values back and leaves the exe
        Assert.True(exe.Setting.OnlyRepairs);
        var snap = TweakEngine.TakeSnapshot(Entry, new TweakState(TweakStatus.Partial, null, null));
        Assert.DoesNotContain(exe.Setting.Key, snap.Values.Keys);
        Assert.Contains(@"reg:HKLM\SOFTWARE\Microsoft\PolicyManager\current\{user-sid}\Connectivity\DisableCrossDeviceResume", snap.Values.Keys);
        // and the VM harness doesn't count the repair as a value the restore failed to put back
        Assert.DoesNotContain(exe.Setting.Key, TweakHarness.ReadRawFrom(Entry).Keys);
    }

    [Fact]
    public void AMissingExeComesBackFromTheWinSxSCopyOfTheDllsVersion()
    {
        var root = Directory.CreateTempSubdirectory("kos-cdr-").FullName;
        var (folder, winsxs) = (CrossDeviceResumeExeSetting.Folder, CrossDeviceResumeExeSetting.WinSxS);
        var tiExe = TrustedInstaller.Exe;
        try
        {
            // two real PE files with different versions stand in for two component versions
            var sys = Environment.SystemDirectory;
            var (match, other) = (Path.Combine(sys, "kernel32.dll"), Path.Combine(sys, "cmd.exe"));
            Assert.NotEqual(FileVersionInfo.GetVersionInfo(match).FileVersion, FileVersionInfo.GetVersionInfo(other).FileVersion);
            var app = Directory.CreateDirectory(Path.Combine(root, "CBS")).FullName;
            File.Copy(match, Path.Combine(app, "CrossDeviceResumeView.dll"));
            foreach (var (dir, file) in new[] { ("amd64_userexperience-desktop_a", other), ("amd64_userexperience-desktop_b", match) })
                File.Copy(file, Path.Combine(Directory.CreateDirectory(Path.Combine(root, "WinSxS", dir, "CBS")).FullName, "CrossDeviceResume.exe"));
            CrossDeviceResumeExeSetting.Folder = app;
            CrossDeviceResumeExeSetting.WinSxS = Path.Combine(root, "WinSxS");
            TrustedInstaller.Exe = Path.Combine(root, "no-superUser.exe"); // plain copy, no superUser

            var setting = new CrossDeviceResumeExeSetting();
            Assert.Equal("missing", setting.Read());
            Assert.Null(setting.Unavailable());
            setting.Write("present");
            Assert.Equal("present", setting.Read());
            Assert.Equal(File.ReadAllBytes(match), File.ReadAllBytes(Path.Combine(app, "CrossDeviceResume.exe")));

            File.Delete(Path.Combine(app, "CrossDeviceResume.exe"));
            Directory.Delete(Path.Combine(root, "WinSxS", "amd64_userexperience-desktop_b"), true);
            Assert.NotNull(setting.Unavailable()); // only another version is there: nothing to put back
        }
        finally
        {
            (CrossDeviceResumeExeSetting.Folder, CrossDeviceResumeExeSetting.WinSxS) = (folder, winsxs);
            TrustedInstaller.Exe = tiExe;
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void NothingIsCopiedThroughALinkOnTheAppsFolder()
    {
        var root = Directory.CreateTempSubdirectory("kos-cdr-").FullName;
        var (folder, winsxs) = (CrossDeviceResumeExeSetting.Folder, CrossDeviceResumeExeSetting.WinSxS);
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(root, "real", "CBS")).FullName;
            var dll = Path.Combine(Environment.SystemDirectory, "kernel32.dll");
            File.Copy(dll, Path.Combine(real, "CrossDeviceResumeView.dll"));
            File.Copy(dll, Path.Combine(Directory.CreateDirectory(Path.Combine(root, "WinSxS", "amd64_userexperience-desktop_a", "CBS")).FullName, "CrossDeviceResume.exe"));
            var link = Path.Combine(root, "link");
            var r = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c mklink /J \"{link}\" \"{Path.Combine(root, "real")}\"") { CreateNoWindow = true, UseShellExecute = false })!;
            r.WaitForExit();
            Assert.Equal(0, r.ExitCode);
            CrossDeviceResumeExeSetting.Folder = Path.Combine(link, "CBS");
            CrossDeviceResumeExeSetting.WinSxS = Path.Combine(root, "WinSxS");

            Assert.Throws<InvalidOperationException>(() => new CrossDeviceResumeExeSetting().Write("present"));
            Assert.False(File.Exists(Path.Combine(real, "CrossDeviceResume.exe")));

            // a WinSxS component that is a link is never a source
            CrossDeviceResumeExeSetting.Folder = real;
            var component = Path.Combine(root, "WinSxS", "amd64_userexperience-desktop_a");
            Directory.Move(component, Path.Combine(root, "elsewhere"));
            var j = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c mklink /J \"{component}\" \"{Path.Combine(root, "elsewhere")}\"") { CreateNoWindow = true, UseShellExecute = false })!;
            j.WaitForExit();
            Assert.Equal(0, j.ExitCode);
            Assert.NotNull(new CrossDeviceResumeExeSetting().Unavailable());
            Assert.Throws<FileNotFoundException>(() => new CrossDeviceResumeExeSetting().Write("present"));
            Directory.Delete(component); // the junction only
        }
        finally
        {
            (CrossDeviceResumeExeSetting.Folder, CrossDeviceResumeExeSetting.WinSxS) = (folder, winsxs);
            Directory.Delete(Path.Combine(root, "link")); // the junction only, never its target
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void CopyFileRefusesAnExistingTargetAndCmdCharactersBeforeRunningAnything()
    {
        var root = Directory.CreateTempSubdirectory("kos-cdr-").FullName;
        var (tiExe, runner) = (TrustedInstaller.Exe, TrustedInstaller.Runner);
        var ran = false;
        try
        {
            TrustedInstaller.Exe = Path.Combine(Environment.SystemDirectory, "cmd.exe"); // exists, so only the checks can stop it
            TrustedInstaller.Runner = (_, _, _) => { ran = true; return default!; };
            var source = Path.Combine(root, "a.exe");
            File.WriteAllText(source, "x");
            Assert.Throws<IOException>(() => TrustedInstaller.CopyFile(source, source));
            Assert.Throws<InvalidOperationException>(() => TrustedInstaller.CopyFile(source, Path.Combine(root, "b&calc.exe")));
            Assert.Throws<InvalidOperationException>(() => TrustedInstaller.CopyFile(Path.Combine(root, "%x%.exe"), Path.Combine(root, "c.exe")));
            Assert.False(ran);

            // the success path: copy /y with both paths quoted, then read back
            string? args = null;
            var target = Path.Combine(root, "d.exe");
            TrustedInstaller.Runner = (_, a, _) => { args = a; File.Copy(source, target); return new ProcessResult(0, "", false); };
            TrustedInstaller.CopyFile(source, target);
            Assert.EndsWith($"/d /c copy /y \"{source}\" \"{target}\"", args);
        }
        finally
        {
            (TrustedInstaller.Exe, TrustedInstaller.Runner) = (tiExe, runner);
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void TheImageKeepsTheExe()
    {
        Assert.DoesNotContain(KosExpected.Embedded.Files, f => f.Path.Contains("CrossDeviceResume", StringComparison.OrdinalIgnoreCase));
        var prepare = File.ReadAllLines(Path.Combine(ImageImportTests.ImageRoot(), "building", "prepareiso.cmd"));
        Assert.DoesNotContain(prepare, l => !l.TrimStart().StartsWith("::") && l.Contains("CrossDeviceResume", StringComparison.OrdinalIgnoreCase));
    }
}
