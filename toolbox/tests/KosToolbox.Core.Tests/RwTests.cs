using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The one decision "can RW's driver load": every combination of what Windows reports, against an independent statement of the rule.</summary>
public class RwDriverMatrixTests
{
    static readonly int?[] Blocklist = [null, 0, 1, 2];
    static readonly int?[] SmartAppControl = [null, 0, 1, 2];
    static readonly byte?[] Isolation = [null, 0, 1, 2, 3];

    public static IEnumerable<object?[]> Combinations() =>
        from b in Blocklist from s in SmartAppControl from i in Isolation select new object?[] { b, s, i };

    /// <summary>The rule as the product states it: only a DWORD 0 blocklist value, no Smart App Control, a readable and idle secure kernel.</summary>
    static string? Expected(int? blocklist, int? sac, byte? isolation) =>
        blocklist != 0 || sac is not (null or 0) ? Txt.RwBlocklistOn
        : isolation is null ? Txt.RwVbsRunning
        : (isolation & 2) != 0 ? Txt.RwHvciRunning
        : (isolation & 1) != 0 ? Txt.RwVbsRunning
        : null;

    [Theory]
    [MemberData(nameof(Combinations))]
    public void EveryCombinationOfBlocklistSmartAppControlVbsAndHvci(int? blocklist, int? sac, byte? isolation)
    {
        var want = Expected(blocklist, sac, isolation);
        Assert.Equal(want is null ? null : Txt.RwBlocked(want), RwDriver.Reason(blocklist, sac, isolation));
    }

    [Fact]
    public void OnlyOneCombinationLetsTheDriverLoad()
    {
        var open = Combinations().Where(c => RwDriver.Reason((int?)c[0], (int?)c[1], (byte?)c[2]) is null).ToList();
        Assert.Equal(2, open.Count); // blocklist off, SAC absent or 0, nothing isolated
        Assert.All(open, c => { Assert.Equal(0, c[0]); Assert.Equal((byte)0, c[2]); });
    }

    [Theory]
    [InlineData(0, null, (byte)0)]
    [InlineData(null, null, (byte)0)]
    [InlineData(0, 0, null)]
    public void WhenTheStateCouldNotBeReadNothingIsLoaded(int? blocklist, int? sac, byte? isolation) =>
        Assert.Equal(Txt.RwBlocked(Txt.RwUnreadable), RwDriver.Reason(blocklist, sac, isolation, readFailed: true));

    [Fact]
    public void AReadFailureBeatsEveryOtherInput() =>
        Assert.All(Combinations(), c => Assert.Equal(Txt.RwBlocked(Txt.RwUnreadable), RwDriver.Reason((int?)c[0], (int?)c[1], (byte?)c[2], readFailed: true)));

    [Fact]
    public void BlockedNeverThrowsOnThisMachine() => _ = RwDriver.Blocked();
}

/// <summary>The PowerShell script that runs at sign-in decides with its own copy of the rule: it must agree with <see cref="RwDriver.Reason"/> everywhere.</summary>
public class RwScriptParityTests
{
    static string Script() => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "3", "XHCI-IMOD-Interval.ps1");

    static string Code(string? reason) => reason switch
    {
        null => "ok",
        _ when reason.Contains(Txt.RwBlocklistOn) => "blocklist",
        _ when reason.Contains(Txt.RwHvciRunning) => "hvci",
        _ => "vbs-or-unreadable", // the script tells them apart; the toolbox words both as "VBS"
    };

    [Fact]
    public async Task TheScriptAndTheToolboxAgreeOnEveryCombination()
    {
        var combos = RwDriverMatrixTests.Combinations().ToList();
        static string V(object? o) => o is null ? "-" : Convert.ToInt32(o).ToString();
        var cases = string.Join(";", combos.Select(c => $"{V(c[0])},{V(c[1])},{V(c[2])}"));
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Script()}\" -Mode Reason -Cases \"{cases}\"")
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var p = Process.Start(psi)!;
        var errorRead = p.StandardError.ReadToEndAsync();
        var output = await p.StandardOutput.ReadToEndAsync();
        var error = await errorRead;
        Assert.True(p.WaitForExit(60_000), "the script did not finish");
        Assert.True(p.ExitCode == 0, $"exit {p.ExitCode}: {error}");

        var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(combos.Count, lines.Length);
        for (var i = 0; i < combos.Count; i++)
        {
            var key = $"{V(combos[i][0])},{V(combos[i][1])},{V(combos[i][2])}";
            Assert.StartsWith(key + "=", lines[i]);
            var script = lines[i][(key.Length + 1)..];
            var toolbox = Code(RwDriver.Reason((int?)combos[i][0], (int?)combos[i][1], (byte?)combos[i][2]));
            var scriptCode = script is "vbs" or "unreadable" ? "vbs-or-unreadable" : script;
            Assert.True(toolbox == scriptCode, $"{key}: toolbox says {toolbox}, script says {script}");
        }
    }

    [Fact]
    public void TheScriptWritesOnlyToXhciControllersAndOnlyAfterCheckingWhatItRead()
    {
        // Found in the VM: UHCI and EHCI controllers are listed too, and the old script went on writing to wrong physical addresses after a
        // failed read. (L3 shows the behaviour; this keeps the guards from being removed.)
        var script = File.ReadAllText(Script());
        Assert.Contains("-notmatch 'xHCI|eXtensible'", script);
        Assert.Contains("$HCSPARAMS_bitmask.Length -lt 16", script);
        Assert.Contains("nothing more was written for this controller", script);
        Assert.True(script.IndexOf("-notmatch 'xHCI|eXtensible'", StringComparison.Ordinal) < script.IndexOf("W32 $interrupter_address", StringComparison.Ordinal));
    }

    [Fact]
    public void TheScriptPinsTheSameRwExeAsTheToolbox() =>
        Assert.Contains($"$RWE_SHA256 = \"{RwPackage.Sha256}\"", File.ReadAllText(Script()));

    [Fact]
    public void TheManifestPinsTheSameRwExeAsTheToolbox()
    {
        var manifest = Path.Combine(ImageImportTests.ImageRoot(), "..", "manifests", "dependencies.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
        var rw = doc.RootElement.GetProperty("onDemand").EnumerateArray().Single(e => e.GetProperty("id").GetString() == "rw-everything");
        Assert.Equal(RwPackage.Sha256, rw.GetProperty("sha256").GetString());
        Assert.Equal(RwPackage.Size, rw.GetProperty("size").GetInt64());
        Assert.False(rw.GetProperty("inImage").GetBoolean());
        // ... and RW is no longer one of the files of the image.
        Assert.DoesNotContain(doc.RootElement.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("id").GetString() == "rw-everything");
    }

    [Fact]
    public void TheImageDoesNotCarryRwOrStartItAtLogon()
    {
        var theKos = Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS");
        Assert.False(Directory.Exists(Path.Combine(theKos, "bin", "3", "rw")));
        Assert.Empty(Directory.EnumerateFiles(ImageImportTests.ImageRoot(), "Rw.exe", SearchOption.AllDirectories));
        var startup = File.ReadAllText(Path.Combine(theKos, "bin", "3", "startuptweaks.cmd"));
        Assert.DoesNotContain("XHCI", startup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Rw.exe", startup, StringComparison.OrdinalIgnoreCase);
        // The only way it starts is the task the toolbox option creates, and the script does nothing unless the option wrote XhciImod = 1.
        var script = File.ReadAllText(Script());
        Assert.Contains("XhciImod -ne 1", script);
    }
}

[Collection("AppPaths.DataRoot")] // AppPaths.TheKosRoot is a static: one test class at a time
public class RwPackageTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "kos-rw-" + Guid.NewGuid().ToString("N"));
    readonly string _savedRoot = AppPaths.TheKosRoot;
    readonly byte[] _good = [1, 2, 3, 4, 5, 6, 7, 8];
    string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b));

    public RwPackageTests() { AppPaths.TheKosRoot = _root; }
    public void Dispose()
    {
        AppPaths.TheKosRoot = _savedRoot;
        try { Directory.Delete(_root, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    string? Run(byte[]? drop = null, Func<string?>? blocked = null, string url = "", Func<string, byte[]>? fetch = null)
    {
        if (drop is not null) { Directory.CreateDirectory(RwPackage.DropFolder); File.WriteAllBytes(RwPackage.DropPath, drop); }
        return RwPackage.Prepare(blocked ?? (() => null), url, fetch, Sha(_good), _good.Length, d => Directory.CreateDirectory(d));
    }

    [Fact]
    public void WithNoFileAndNoUrlItSaysWhereToPutTheFile()
    {
        var problem = Run();
        Assert.Equal(Txt.RwNotInstalled(RwPackage.DropPath), problem);
        Assert.False(File.Exists(RwPackage.InstalledPath));
    }

    [Fact]
    public void ThePinnedFileInTheDropFolderIsInstalled()
    {
        Assert.Null(Run(_good));
        Assert.Equal(_good, File.ReadAllBytes(RwPackage.InstalledPath));
        Assert.False(File.Exists(RwPackage.InstalledPath + ".tmp"));
        Assert.False(File.Exists(RwPackage.DropPath)); // one copy of the driver loader on disk, not two
    }

    [Fact]
    public void AFileWithTheRightSizeButAnotherHashIsNeverInstalled()
    {
        var other = _good.Select(b => (byte)(b + 1)).ToArray();
        var problem = Run(other);
        Assert.Equal(Txt.RwWrongFile("SHA-256 differs"), problem);
        Assert.False(File.Exists(RwPackage.InstalledPath));
    }

    [Fact]
    public void AFileOfAnotherSizeIsNeverRead()
    {
        var problem = Run(new byte[_good.Length + 1]);
        Assert.Equal(Txt.RwWrongFile($"{_good.Length + 1} bytes, expected {_good.Length}"), problem);
        Assert.False(File.Exists(RwPackage.InstalledPath));
    }

    [Fact]
    public void NothingIsInstalledWhileWindowsWouldRefuseTheDriver()
    {
        var problem = Run(_good, blocked: () => "blocked: memory integrity");
        Assert.Equal("blocked: memory integrity", problem);
        Assert.False(Directory.Exists(RwPackage.InstallFolder)); // not even the folders
    }

    [Fact]
    public void AnInstalledFileThatIsNotThePinnedOneIsReplacedOrRemoved()
    {
        Directory.CreateDirectory(RwPackage.InstallFolder);
        File.WriteAllBytes(RwPackage.InstalledPath, [9, 9, 9]);
        Assert.NotNull(Run()); // nothing valid to replace it with: it is removed
        Assert.False(File.Exists(RwPackage.InstalledPath));

        File.WriteAllBytes(RwPackage.InstalledPath, [9, 9, 9]);
        Assert.Null(Run(_good));
        Assert.Equal(_good, File.ReadAllBytes(RwPackage.InstalledPath));
    }

    [Fact]
    public void ADownloadIsHashedLikeADroppedFile()
    {
        Assert.Null(Run(url: "https://example.invalid/rw", fetch: _ => _good));
        Assert.Equal(_good, File.ReadAllBytes(RwPackage.InstalledPath));

        File.Delete(RwPackage.InstalledPath);
        Assert.Equal(Txt.RwWrongFile("SHA-256 differs"), Run(url: "https://example.invalid/rw", fetch: _ => _good.Select(b => (byte)(b ^ 1)).ToArray()));
        Assert.False(File.Exists(RwPackage.InstalledPath));

        Assert.Contains("download failed", Run(url: "https://example.invalid/rw", fetch: _ => throw new HttpRequestException("offline")));
    }

    [Fact]
    public void NoUrlIsPinnedYet() => Assert.Equal("", RwPackage.Url); // nothing is fetched from the network until a URL is verified
}

/// <summary>The catalog entry: off by default, High-risk, and the engine prepares before it applies.</summary>
[Collection("AppPaths.DataRoot")]
public class XhciImodCatalogTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-xhci-" + Guid.NewGuid().ToString("N"));
    public XhciImodCatalogTests() { AppPaths.DataRoot = _dir; }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    static Tweak Entry => KosCatalog.Find("xhci-imod")!;

    [Fact]
    public void ItIsOffByDefaultHighRiskAndOnlyTurningItOnAsks()
    {
        Assert.Equal(Tweak.Off, Entry.KosDefault);
        Assert.Equal(TweakRisk.High, Entry.Risk);
        Assert.Equal([Tweak.On], Entry.RiskyOptions);
        Assert.NotNull(Entry.ConfirmationFor(Tweak.On));
        Assert.Null(Entry.ConfirmationFor(Tweak.Off));
        Assert.Contains("vulnerable driver", Entry.RiskNote);
    }

    [Fact]
    public void AbsentMeansOffSoAFreshImageStartsOpted_Out()
    {
        var spec = Assert.Single(Entry.Specs);
        Assert.True(spec.Targets[Tweak.Off].Matches(spec.Setting, null));
        Assert.False(spec.Targets[Tweak.On].Matches(spec.Setting, null));
    }

    [Fact]
    public void TurningItOnAsksTheCentralCheckAndTurningItOffNever()
    {
        try
        {
            RwDriver.BlockedOverride = () => "blocked by test";
            Assert.Equal("blocked by test", Entry.Refuse!(Tweak.On));
            Assert.Equal("blocked by test", Entry.Prepare!(Tweak.On)); // nothing is installed while it is blocked
            Assert.Null(Entry.Refuse!(Tweak.Off));                    // turning it off is always possible

            RwDriver.BlockedOverride = () => null;
            Assert.Null(Entry.Refuse!(Tweak.On));
        }
        finally { RwDriver.BlockedOverride = null; }
    }

    [Fact]
    public async Task TheElevatedSideChecksTheScriptBeforeItInstallsAnything()
    {
        var asked = 0;
        try
        {
            RwDriver.BlockedOverride = () => { asked++; return "blocked by test"; };
            var job = new ElevatedJob { TweakId = "xhci-imod", Option = Tweak.On, Confirmed = true };
            // Where the pinned script isn't in place (as here) or has changed, the job stops on the script, before the preparation
            // could put Rw.exe on disk.
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(job.ExecuteAsync);
            Assert.DoesNotContain("blocked by test", ex.Message);
            Assert.Equal(0, asked);
            Assert.Throws<InvalidOperationException>(() => job.Validate()); // and validation refuses the same request up front while it is blocked
        }
        finally { RwDriver.BlockedOverride = null; }
    }

    static (Tweak, FakeSetting, List<string>) Machine(Func<string, string?> prepare)
    {
        var setting = new FakeSetting("rw-job", "0") { Machine = true };
        var t = Tweak.Toggle("rw-job-" + Guid.NewGuid().ToString("N"), "RW job", "d", "p").Add(setting, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        var prepared = new List<string>();
        t.Prepare = o => { prepared.Add(o); return prepare(o); };
        return (t, setting, prepared);
    }

    [Fact]
    public async Task TheElevatedProcessPreparesBeforeItWrites_AndAProblemStopsTheWrite()
    {
        var saved = ElevatedJob.FindTweak;
        try
        {
            var (t, setting, prepared) = Machine(_ => "Rw.exe is missing");
            ElevatedJob.FindTweak = id => id == t.Id ? t : null;
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(new ElevatedJob { TweakId = t.Id, Option = Tweak.On }.ExecuteAsync);
            Assert.Equal("Rw.exe is missing", ex.Message);
            Assert.Equal("0", setting.Value);
            Assert.Equal([Tweak.On], prepared);

            var (ok, okSetting, okPrepared) = Machine(_ => null);
            ElevatedJob.FindTweak = id => id == ok.Id ? ok : null;
            Assert.Equal(ElevatedJob.ExitOk, await new ElevatedJob { TweakId = ok.Id, Option = Tweak.On }.ExecuteAsync());
            Assert.Equal("1", okSetting.Value);
            Assert.Equal([Tweak.On], okPrepared);
        }
        finally { ElevatedJob.FindTweak = saved; }
    }

    [Fact]
    public void AnOldImageWithItsRwExeAndNoFlagReadsAsOn_SoTheOptionShowsWhatReallyHappens()
    {
        var savedRoot = AppPaths.TheKosRoot;
        var savedOwner = Settings.XhciImodSetting.OwnerCheck;
        var root = Path.Combine(Path.GetTempPath(), "kos-legacy-" + Guid.NewGuid().ToString("N"));
        try
        {
            AppPaths.TheKosRoot = root;
            Settings.XhciImodSetting.OwnerCheck = _ => null; // the file belongs to the system
            var setting = new Settings.XhciImodSetting();
            Assert.False(Settings.XhciImodSetting.LegacyRwPresent());
            var flag = new Settings.RegistrySetting(Settings.Hive.LocalMachine, @"SOFTWARE\TheKOS", "XhciImod", Microsoft.Win32.RegistryValueKind.DWord).Read();
            Assert.Equal(flag, setting.Read()); // no old Rw.exe: the flag is what it is

            Directory.CreateDirectory(Path.GetDirectoryName(Settings.XhciImodSetting.LegacyRwExe)!);
            File.WriteAllBytes(Settings.XhciImodSetting.LegacyRwExe, [1]);
            Assert.True(Settings.XhciImodSetting.LegacyRwPresent());
            Assert.Equal(flag ?? "1", setting.Read()); // an old image's missing flag means ON
            if (flag is null) Assert.Equal(Tweak.On, TweakEvaluator.Evaluate(Entry).Option);

            // A file of that name that a standard user dropped (not owned by the system) changes nothing.
            Settings.XhciImodSetting.OwnerCheck = _ => "owned by a standard user";
            Assert.False(Settings.XhciImodSetting.LegacyRwPresent());
            Assert.Equal(flag, setting.Read());
        }
        finally
        {
            AppPaths.TheKosRoot = savedRoot;
            Settings.XhciImodSetting.OwnerCheck = savedOwner;
            try { Directory.Delete(root, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
        }
    }

    [Fact]
    public void ARwExeLeftOnDiskWhileTheOptionIsNotOnReadsAsLeftover_SoTurningItOffCanCleanUp()
    {
        var savedRoot = AppPaths.TheKosRoot;
        var root = Path.Combine(Path.GetTempPath(), "kos-leftover-" + Guid.NewGuid().ToString("N"));
        try
        {
            AppPaths.TheKosRoot = root;
            var flag = new Settings.RegistrySetting(Settings.Hive.LocalMachine, @"SOFTWARE\TheKOS", "XhciImod", Microsoft.Win32.RegistryValueKind.DWord).Read();
            Directory.CreateDirectory(RwPackage.InstallFolder);
            File.WriteAllBytes(RwPackage.InstalledPath, [1]);

            var read = new Settings.XhciImodSetting().Read();
            Assert.Equal(flag == "1" ? "1" : Settings.XhciImodSetting.Leftover, read);
            if (flag != "1")
            {
                var state = TweakEvaluator.Evaluate(Entry);
                Assert.NotEqual(TweakStatus.Matched, state.Status); // neither On nor Off: "off" is not "already set", so it applies and cleans up
            }
        }
        finally
        {
            AppPaths.TheKosRoot = savedRoot;
            try { Directory.Delete(root, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
        }
    }

    [Fact]
    public void OnlyTurningItOnRunsTheScript_TurningItOffNeedsNoFileOnDisk()
    {
        Assert.Equal(Tweak.On, Assert.Single(Entry.Scripts).Key);
        Assert.Equal("-Mode Enable", Entry.Scripts[Tweak.On].Args);
        Assert.Equal(@"bin\3\XHCI-IMOD-Interval.ps1", Entry.Scripts[Tweak.On].RelativePath);
    }

    [Fact]
    public async Task APreparationProblemStopsTheApplyBeforeAnythingRuns()
    {
        var setting = new FakeSetting("rw-test", "0");
        var t = Tweak.Toggle("rw-prepare", "RW test", "d", "p").Add(setting, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        var prepared = new List<string>();
        t.Prepare = o => { prepared.Add(o); return "Rw.exe is missing"; };
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero, RunElevated = (_, _) => throw new InvalidOperationException("must not elevate") };

        var r = await engine.ApplyAsync(t, Tweak.On);

        Assert.False(r.Success);
        Assert.Equal("Rw.exe is missing", r.Message);
        Assert.Equal("0", setting.Value);
        Assert.Equal([Tweak.On], prepared);
    }

    [Fact]
    public async Task APreparationThatSucceedsLetsTheApplyGoOn()
    {
        var setting = new FakeSetting("rw-test2", "0");
        var t = Tweak.Toggle("rw-prepare2", "RW test", "d", "p").Add(setting, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.Prepare = _ => null;
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero };
        Assert.True((await engine.ApplyAsync(t, Tweak.On)).Success);
        Assert.Equal("1", setting.Value);
    }
}
