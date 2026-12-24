using System.Security.Cryptography;
using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Open-Shell left the image (Phase 10): KOS Start is the Start menu, and the toolbox's Open-Shell option installs the pinned setup on demand
/// (size and SHA-256 checked before anything is written or run; fakes stand in for the network, the setup and the protected folder).
/// </summary>
public class OpenShellOnDemandTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-openshell-" + Guid.NewGuid().ToString("N"));
    string Exe => Path.Combine(_dir, "Open-Shell", "StartMenu.exe");
    string Folder => Path.Combine(_dir, "Toolbox", "OpenShell");
    static readonly byte[] Setup = [1, 2, 3, 4, 5];
    static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    readonly List<string> _prepared = [];

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (DirectoryNotFoundException) { } // nothing was created
    }

    string? Install(Func<string, byte[]> fetch, Func<string, string, int> run) =>
        OpenShellPackage.Install(Exe, fetch, run, d => { _prepared.Add(d); Directory.CreateDirectory(d); }, Folder, Sha(Setup), Setup.Length);

    int Installs(string setup)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Exe)!);
        File.WriteAllBytes(Exe, [0]);
        return 0;
    }

    [Fact]
    public void AlreadyInstalled_NothingIsFetchedOrRun()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Exe)!);
        File.WriteAllBytes(Exe, [0]);
        Assert.Null(Install(_ => throw new InvalidOperationException("fetched"), (_, _) => throw new InvalidOperationException("run")));
        Assert.Empty(_prepared);
    }

    [Fact]
    public void ThePinnedSetup_IsWrittenToTheProtectedFolder_RunSilently_ThenDeleted()
    {
        string? asked = null, ran = null, args = null;
        byte[]? ranBytes = null;
        var result = Install(url => { asked = url; return Setup; }, (setup, a) => { ran = setup; args = a; ranBytes = File.ReadAllBytes(setup); return Installs(setup); });
        Assert.Null(result);
        Assert.Equal(OpenShellPackage.Url, asked);
        Assert.Equal([Path.GetDirectoryName(Folder)!, Folder], _prepared); // the Toolbox folder is made safe before the folder inside it
        Assert.Equal(Folder, Path.GetDirectoryName(ran));
        Assert.Equal(Setup, ranBytes);
        Assert.Equal("/qn ADDLOCAL=StartMenu", args);
        Assert.False(File.Exists(ran), "the setup is deleted after it ran");
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3, 4, 6 })] // the right size, another SHA-256
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6 })] // another size
    public void AnyOtherFile_IsNeitherWrittenNorRun(byte[] offered)
    {
        var ran = false;
        var result = Install(_ => offered, (_, _) => { ran = true; return 0; });
        Assert.StartsWith(Txt.OpenShellWrongFile("").Split('(')[0], result);
        Assert.False(ran);
        Assert.Empty(_prepared);
        Assert.False(Directory.Exists(Folder));
    }

    [Theory]
    [InlineData(5L, 5, false)]    // the pinned size, announced
    [InlineData(null, 5, false)]  // nothing announced, the pinned size sent
    [InlineData(6L, 5, true)]     // another size announced: nothing is read
    [InlineData(null, 6, true)]   // more than the pinned size sent
    [InlineData(5L, 6, true)]     // announced right, sent more
    [InlineData(null, 300_000, true)] // much more than the pinned size sent
    public void TheDownload_NeverReadsPastThePinnedSize(long? announced, int sent, bool refused)
    {
        var stream = new MemoryStream(new byte[sent]);
        if (refused)
        {
            Assert.Throws<InvalidOperationException>(() => OpenShellPackage.ReadCapped(stream, announced, 5));
            if (announced is not null && announced != 5) Assert.Equal(0, stream.Position); // refused from the header: nothing read
            Assert.True(stream.Position <= 5 + 81920, $"read {stream.Position} bytes: reading stops at the first chunk past the size");
        }
        else Assert.Equal(sent, OpenShellPackage.ReadCapped(stream, announced, 5).Length);
    }

    [Fact]
    public void AFailedDownload_SaysSo_AndRunsNothing()
    {
        var ran = false;
        Assert.Equal(Txt.OpenShellDownloadFailed("offline"), Install(_ => throw new HttpRequestException("offline"), (_, _) => { ran = true; return 0; }));
        Assert.False(ran);
    }

    [Fact]
    public void ASetupThatInstallsNothing_IsReported_AndStillDeleted()
    {
        string? ran = null;
        Assert.Equal(Txt.OpenShellInstallFailed(1603), Install(_ => Setup, (setup, _) => { ran = setup; return 1603; }));
        Assert.False(File.Exists(ran));
    }

    [Fact]
    public async Task ChoosingOpenShellAsksFirst_AndWithoutConfirmingNothingIsPrepared_WhichIsWhereItDownloads()
    {
        var was = OpenShellPackage.Installed;
        try
        {
            OpenShellPackage.Installed = () => false;
            var real = KosCatalog.Find("start-menu")!;
            Assert.NotNull(real.ConfirmationFor("openshell"));
            Assert.Null(real.ConfirmationFor("windows"));
            Assert.Null(real.ConfirmationFor("kosstart"));
            var prepared = new List<string>();
            var fake = Tweak.Choice("fake-start", "Fake", "d", "windows", null, null, ("openshell", "Open-Shell"), ("windows", "Windows"));
            fake.Ask = real.Ask;
            fake.Prepare = o => { prepared.Add(o); return "stop here"; };
            var result = await TweakEngine.Instance.ApplyAsync(fake, "openshell");
            Assert.False(result.Success);
            Assert.Empty(prepared);
            Assert.Throws<InvalidOperationException>(() => new ElevatedJob { TweakId = "start-menu", Option = "openshell" }.Validate());

            OpenShellPackage.Installed = () => true;
            Assert.Null(real.ConfirmationFor("openshell")); // already installed: no question
        }
        finally { OpenShellPackage.Installed = was; }
    }

    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));

    [Fact]
    public void ThePinIsTheManifestsOnDemandEntry_AndOpenShellIsNoLongerAnImageFile()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo(), "manifests", "dependencies.json")));
        var entry = doc.RootElement.GetProperty("onDemand").EnumerateArray().Single(e => e.GetProperty("id").GetString() == "openshell");
        Assert.Equal(OpenShellPackage.Sha256, entry.GetProperty("sha256").GetString());
        Assert.Equal(OpenShellPackage.Size, entry.GetProperty("size").GetInt64());
        Assert.Equal(OpenShellPackage.Url, entry.GetProperty("url").GetString());
        Assert.False(entry.GetProperty("inImage").GetBoolean());
        Assert.DoesNotContain(doc.RootElement.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("id").GetString() == "openshell");
        // A versioned https link (a moving "latest" link could serve another file; the hash would refuse it, but the pin must be exact).
        Assert.StartsWith("https://github.com/Open-Shell/Open-Shell-Menu/releases/download/v4.4.198/", OpenShellPackage.Url);
    }

    [Fact]
    public void TheImageNoLongerInstallsOpenShell_TurnsWindowsStartOff_AndMakesKosStartTheMenu()
    {
        var image = ImageImportTests.ImageRoot();
        var bin2 = Path.Combine(image, "src", "ProgramData", "TheKOS", "bin", "2");
        var installers = Path.Combine(bin2, "RunOnce", "20-installers.cmd");
        var runOnce = Directory.EnumerateFiles(Path.Combine(bin2, "RunOnce"), "*.cmd").Append(Path.Combine(image, "src", "Windows", "RunOnce.cmd")).ToList();
        foreach (var file in runOnce)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("OpenShellSetup", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("StartMenu.exe", text, StringComparison.OrdinalIgnoreCase);
            // Windows' own menu is renamed away only where KOS Start is made the menu (user decision, 2026-12-06: it never opens in its place).
            if (file != installers) Assert.DoesNotContain("StartMenuExperienceHost", text, StringComparison.OrdinalIgnoreCase);
        }
        var kosStart = File.ReadAllText(installers);
        var enabled = kosStart.IndexOf("Reg.exe add \"HKCU\\Software\\TheKOS\\Start\" /v \"Enabled\" /t REG_DWORD /d \"1\" /f", StringComparison.Ordinal);
        var renamed = kosStart.IndexOf("-NewName \"StartMenuExperienceHost.old\"", StringComparison.Ordinal);
        Assert.True(enabled >= 0 && renamed > enabled, "20-installers makes KOS Start the menu, then renames Windows' menu away");
        Assert.Contains(@"%SystemRoot%\superUser64.exe /ws ""%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules'; Rename-Item", kosStart);
        // Every later user gets it through the default profile: kos-expected.json's HKCU values are written there by the build.
        Assert.Contains("{\"root\":\"HKCU\",\"key\":\"Software\\\\TheKOS\\\\Start\",\"name\":\"Enabled\",\"type\":\"dword\",\"data\":\"1\"", File.ReadAllText(Path.Combine(bin2, "kos-expected.json")));
        Assert.DoesNotContain("Open-Shell", File.ReadAllText(Path.Combine(Repo(), "data", "image", "registry.json")), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("openshell", File.ReadAllText(Path.Combine(image, "building", "steps", "install", "02-image-components.ps1")), StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(bin2, "config.xml")), "Open-Shell's settings file left with it");
        var verify = File.ReadAllText(Path.Combine(image, "tests", "verify-iso.ps1"));
        Assert.Contains("no Open-Shell (it left the image)", verify);
        Assert.Contains("KOS Start is the Start menu", verify);
        Assert.Contains("Windows' Start menu off (StartMenuExperienceHost.exe renamed to .old)", verify);
    }
}
