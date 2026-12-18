using System.Diagnostics;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Settings;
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
        Assert.Equal(4, Entry.Specs.Count);
        foreach (var spec in Entry.Specs.Where(s => s.Setting is not CrossDeviceResumeExeSetting))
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
    public void TheShellPolicyIsSetUnderCurrentDevice()
    {
        // default\ alone (what the image set before) did not stop the shell on 26200: the current\device value is the one it reads.
        var v = KosExpected.Embedded.Registry.Single(e => e.Key == @"SOFTWARE\Microsoft\PolicyManager\current\device\Connectivity" && e.Name == "DisableCrossDeviceResume");
        Assert.Equal("HKLM", v.Root);
        Assert.Equal("1", v.Data.GetString());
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
    public void TheImageKeepsTheExe()
    {
        Assert.DoesNotContain(KosExpected.Embedded.Files, f => f.Path.Contains("CrossDeviceResume", StringComparison.OrdinalIgnoreCase));
        var prepare = File.ReadAllLines(Path.Combine(ImageImportTests.ImageRoot(), "building", "prepareiso.cmd"));
        Assert.DoesNotContain(prepare, l => !l.TrimStart().StartsWith("::") && l.Contains("CrossDeviceResume", StringComparison.OrdinalIgnoreCase));
    }
}
