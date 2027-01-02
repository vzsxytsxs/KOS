using System.Runtime.InteropServices;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

// Pure logic only: no test loads NVML or touches the card.
// The live NVAPI tests share one session (a reset in one would close it under another): they run one at a time.
[Collection("NVAPI")]
public class GpuTests
{
    const string Bus = "00000000:04:00.0";

    [Theory]
    [InlineData("0000:04:00.0", true)]
    [InlineData("00000000:04:00.0", true)]
    [InlineData("0000000a:0F:1f.7", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("0000:04:00.8", false)]
    [InlineData("000:04:00.0", false)]
    [InlineData("000000000:04:00.0", false)]
    [InlineData("0000:04-00.0", false)]
    [InlineData("0000:g4:00.0", false)]
    [InlineData("00000000:04:00.0\n", false)]
    public void ValidatesPciBusIds(string? id, bool valid) => Assert.Equal(valid, GpuTuner.IsBusId(id));

    // The engine loads this path elevated: only a driver package folder directly under FileRepository is accepted.
    [Theory]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_cee48bd6d33f95ab\nvldumdx.dll", @"C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_cee48bd6d33f95ab\nvml.dll")]
    [InlineData(@"c:\windows\system32\driverstore\filerepository\nv_dispi.inf_amd64_x\nvldumdx.dll", @"c:\windows\system32\driverstore\filerepository\nv_dispi.inf_amd64_x\nvml.dll")]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\nvldumdx.dll", null)]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\pkg\sub\nvldumdx.dll", null)]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\pkg\..\..\..\..\Users\Public\x\nvldumdx.dll", null)]
    [InlineData(@"C:\Users\Public\FileRepository\pkg\nvldumdx.dll", null)]
    [InlineData(@"\\server\share\DriverStore\FileRepository\pkg\nvldumdx.dll", null)]
    [InlineData(@"\\?\C:\Windows\System32\DriverStore\FileRepository\pkg\nvldumdx.dll", null)]
    [InlineData(@"\\.\C:\Windows\System32\DriverStore\FileRepository\pkg\nvldumdx.dll", null)]
    [InlineData(@"DriverStore\FileRepository\pkg\nvldumdx.dll", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void AcceptsOnlyTheDriverStoresNvml(string? userModeDriver, string? expected) =>
        Assert.Equal(expected, Nvml.DriverStorePath(userModeDriver, @"C:\Windows\System32"));

    // Values read from this machine's GTX 1650 SUPER (driver 537.58), plus a fictitious offset range.
    static GpuState State(bool offsets = true) => new()
    {
        BusId = Bus,
        PowerLimitMw = 100000, PowerMinMw = 70000, PowerMaxMw = 100000, PowerDefaultMw = 100000,
        Core = offsets ? new GpuRange(0, -200, 300, false) : null,
        CoreProblem = offsets ? null : "not supported",
        Memory = offsets ? new GpuRange(0, -500, 1000, false) : null,
        MemoryProblem = offsets ? null : "not supported",
        FanCount = 1, FanMin = 40, FanMax = 100, FanAuto = true, FanTarget = 42,
    };

    [Fact]
    public void AcceptsValuesInsideTheDriverLimits()
    {
        Assert.Null(GpuTuner.Problem(new GpuTuning { PciBusId = Bus, PowerLimitMw = 70000, CoreOffsetMhz = -200, MemOffsetMhz = 1000, FanPercent = 40 }, State()));
        Assert.Null(GpuTuner.Problem(new GpuTuning { PciBusId = "00000000:04:00.0".ToLowerInvariant(), FanAuto = true }, State()));
    }

    [Theory]
    [InlineData(69999u, null, null, null, false)] // below the minimum
    [InlineData(100001u, null, null, null, false)] // above the maximum
    [InlineData(null, 301, null, null, false)]
    [InlineData(null, null, -501, null, false)]
    [InlineData(null, null, null, 39u, false)] // below the driver's minimum fan speed
    [InlineData(null, null, null, 101u, false)]
    [InlineData(null, null, null, 50u, true)] // automatic and fixed together
    [InlineData(null, null, null, null, false)] // nothing to apply
    public void RejectsValuesOutsideTheDriverLimits(uint? power, int? core, int? mem, uint? fan, bool auto) =>
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = Bus, PowerLimitMw = power, CoreOffsetMhz = core, MemOffsetMhz = mem, FanPercent = fan, FanAuto = auto }, State()));

    [Theory]
    [InlineData("")]
    [InlineData("04:00.0")]
    [InlineData("00000000:05:00.0")] // another card
    [InlineData("00000000:04:00.0;x")]
    public void RejectsOtherDevices(string bus) =>
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = bus, FanAuto = true }, State()));

    [Fact]
    public void RejectsOffsetsWhenTheDriverDoesNotSupportThem() =>
        Assert.Equal("not supported", GpuTuner.Problem(new GpuTuning { PciBusId = Bus, CoreOffsetMhz = 0 }, State(offsets: false)));

    [Fact]
    public void ReportsWhatTheCardDidNotKeep()
    {
        var t = new GpuTuning { PciBusId = Bus, PowerLimitMw = 90000, FanPercent = 60 };
        Assert.Equal(new[] { Txt.GpuPowerLimit, Txt.GpuFan }, GpuTuner.Unconfirmed(t, State()));
        var kept = State();
        Assert.Empty(GpuTuner.Unconfirmed(new GpuTuning { PciBusId = Bus, PowerLimitMw = 100000, FanAuto = true }, kept));
    }

    [Fact]
    public void ThermalAndVfChangesAreCheckedAgainstTheReadBackDriverState()
    {
        var state = State();
        state = new GpuState
        {
            BusId = state.BusId,
            Thermal = new GpuThermalLimit(83, 65, 87, 83),
            Curve = new GpuVfCurve(new[]
            {
                new GpuVfPoint(0, 450000, 420000, 0),
                new GpuVfPoint(1, 456250, 435000, 0),
            }, -1000000, 1000000),
            LockVoltageUv = 0,
        };
        var valid = new GpuTuning { PciBusId = Bus, TemperatureLimitC = 87,
            CurveChanges = new() { new GpuVfChange(1, 456250, 30000) }, LockVoltageUv = 456250 };
        Assert.Null(GpuTuner.Problem(valid, state));
        Assert.Equal(new[] { Txt.GpuThermalLimit, Txt.GpuVfCurve, Txt.GpuVfLock }, GpuTuner.Unconfirmed(valid, state));
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = Bus, TemperatureLimitC = 88 }, state));
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = Bus,
            CurveChanges = new() { new GpuVfChange(1, 456251, 15000) } }, state));
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = Bus,
            CurveChanges = new() { new GpuVfChange(1, 456250, 1000001) } }, state));
        Assert.NotNull(GpuTuner.Problem(new GpuTuning { PciBusId = Bus, LockVoltageUv = 456251 }, state));
    }

    [Fact]
    public void ThermalSlowdownNeedsTheDriverControlAndIsReadBack()
    {
        var off = new GpuTuning { PciBusId = Bus, ThermalSlowdown = false };
        Assert.Equal("not exported", GpuTuner.Problem(off, new GpuState { BusId = Bus, ThermalSlowdownProblem = "not exported" }));
        var on = new GpuState { BusId = Bus, ThermalSlowdown = true };
        Assert.Null(GpuTuner.Problem(off, on)); // the only value: not "nothing to apply"
        Assert.Equal(new[] { Txt.GpuThermalSlowdown }, GpuTuner.Unconfirmed(off, on));
        Assert.Empty(GpuTuner.Unconfirmed(off, new GpuState { BusId = Bus, ThermalSlowdown = false }));
    }

    [Theory]
    [InlineData("100", 100000u)]
    [InlineData(" 92.5 ", 92500u)]
    [InlineData("92,5", 92500u)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("abc", null)]
    public void ParsesWatts(string text, uint? mw) => Assert.Equal(mw, GpuTuner.ParseWatts(text));

    [Theory]
    [InlineData("+100", 100)]
    [InlineData("-50", -50)]
    [InlineData("1.5", null)]
    public void ParsesMhz(string text, int? mhz) => Assert.Equal(mhz, GpuTuner.ParseMhz(text));

    [Theory]
    [InlineData("60", 60u)]
    [InlineData("60 %", 60u)]
    [InlineData("-1", null)]
    public void ParsesPercent(string text, uint? pct) => Assert.Equal(pct, GpuTuner.ParsePercent(text));

    [Fact]
    public void StructLayoutsMatchNvmlHeader()
    {
        Assert.Equal(68, Marshal.SizeOf<Nvml.PciInfo>()); // 16 + 5 × 4 + 32
        Assert.Equal(24, Marshal.SizeOf<Nvml.ClockOffset>());
        Assert.Equal(0x01000018u, Nvml.ClockOffsetV1); // NVML_STRUCT_VERSION(ClockOffset, 1)
    }

    [Fact]
    public void ElevatedRequestRejectsMixedOrEmptyGpuJobs()
    {
        // Refused before any access to the card.
        Assert.ThrowsAny<Exception>(() => new ElevatedJob { Gpu = new GpuJob() }.Validate());
        Assert.ThrowsAny<Exception>(() => new ElevatedJob { Gpu = new GpuJob { Tuning = new GpuTuning { PciBusId = Bus, FanAuto = true }, SignIn = false } }.Validate());
        Assert.ThrowsAny<Exception>(() => new ElevatedJob { Gpu = new GpuJob { SignIn = false }, TweakId = "any-other-kind" }.Validate());
    }

    [Fact]
    public void GpuJobShapes()
    {
        var t = new GpuTuning { PciBusId = Bus, FanAuto = true };
        Assert.Null(GpuTuner.ShapeProblem(new GpuJob { Tuning = t }));
        Assert.Null(GpuTuner.ShapeProblem(new GpuJob { Saved = t, SignIn = true }));
        Assert.Null(GpuTuner.ShapeProblem(new GpuJob { Tuning = t, Saved = t, SignIn = true }));
        Assert.Null(GpuTuner.ShapeProblem(new GpuJob { SignIn = false }));
        Assert.NotNull(GpuTuner.ShapeProblem(new GpuJob { Tuning = t, Saved = t })); // save without creating the task
        Assert.NotNull(GpuTuner.ShapeProblem(new GpuJob { Tuning = t, SignIn = true })); // enable without the saved set
        Assert.NotNull(GpuTuner.ShapeProblem(new GpuJob { Saved = t, SignIn = false }));
        Assert.NotNull(GpuTuner.ShapeProblem(new GpuJob { Tuning = t, Saved = new GpuTuning { PciBusId = "00000000:05:00.0", FanAuto = true }, SignIn = true }));
    }

    [Fact]
    public void SignInFolderIsRefusedWhenLinkedOrNotOwnedByAdministrators()
    {
        var root = Path.Combine(Path.GetTempPath(), "kos-gpu-" + Guid.NewGuid().ToString("N"));
        var dir = Path.Combine(root, "Toolbox");
        Directory.CreateDirectory(root);
        try
        {
            Assert.Null(GpuTuner.FolderProblem(root, dir)); // doesn't exist yet: it will be created already protected
            // Junction: needs neither administrator nor developer mode.
            var target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{dir}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!)
                p.WaitForExit();
            Assert.Contains(dir, GpuTuner.FolderProblem(root, dir));
            Directory.Delete(dir);
            // Folder that a standard user created beforehand (owner = the user themselves): refused, the ACL is not rewritten.
            var made = Directory.CreateDirectory(dir);
            var acl = made.GetAccessControl();
            acl.SetOwner(System.Security.Principal.WindowsIdentity.GetCurrent().User!);
            made.SetAccessControl(acl);
            Assert.NotNull(GpuTuner.FolderProblem(root, dir));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void WhatTheCardHasIsAValidRequestToPutItBack()
    {
        var s = new GpuState
        {
            BusId = Bus, PowerLimitMw = 90000, PowerMinMw = 70000, PowerMaxMw = 100000,
            Core = new GpuRange(50, -200, 300, false), Memory = new GpuRange(0, -500, 1000, false),
            Curve = new GpuVfCurve(new[] { new GpuVfPoint(0, 0, 0, 0), new GpuVfPoint(1, 700000, 1500000, 50000), new GpuVfPoint(2, 750000, 1600000, 60000) }, -200000, 300000),
            LockVoltageUv = 0, ClockLockMhz = 0, FanCount = 1, FanMin = 40, FanMax = 100, FanAuto = false, FanTarget = 55,
        };
        var t = GamemodeGpu.Current(s, fan: true);
        Assert.Null(GpuTuner.Problem(t, s));
        Assert.Empty(GpuTuner.Unconfirmed(t, s));
        Assert.Equal(new[] { 1, 2 }, t.CurveChanges!.Select(c => c.Index));
        Assert.Equal(55u, t.FanPercent);
        // A fan curve drives the fan: it is left out (the curve comes back by itself).
        var noFan = GamemodeGpu.Current(s, fan: false);
        Assert.Null(noFan.FanPercent);
        Assert.False(noFan.FanAuto);
    }

    [Fact]
    public void AGameWithItsOwnGpuProfileGetsItAndEveryOtherGameTheOnProfile()
    {
        var config = new GamemodeGpu { On = new GamemodeGpuProfile { Name = "On" } };
        Assert.Equal("On", config.OnFor("cs2")!.Name);
        config.Games = new() { [GamemodeGpu.GameKey(" CS2.exe ")] = new GamemodeGpuProfile { Name = "Quiet" } };
        Assert.Equal("Quiet", config.OnFor("cs2")!.Name);
        Assert.Equal("Quiet", config.OnFor("Cs2.EXE")!.Name);
        Assert.Equal("On", config.OnFor("valorant")!.Name);
        Assert.Equal("On", config.OnFor(null)!.Name);
        config.On = null;
        Assert.Null(config.OnFor("valorant"));       // no "on" profile: only the game with its own touches the card
        Assert.Equal("Quiet", config.OnFor("cs2")!.Name);
        var back = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(config, KosToolbox.Core.Persistence.KosJson.Default.GamemodeGpu), KosToolbox.Core.Persistence.KosJson.Default.GamemodeGpu)!;
        Assert.Equal("Quiet", back.OnFor("cs2")!.Name);
    }

    [Fact]
    public void CouchModeGivesAGameOnlyACopyAlreadyBuilt_AndTakesItAway()
    {
        var config = new GamemodeGpu { On = new GamemodeGpuProfile { Name = "Quiet" }, Off = new GamemodeGpuProfile { Name = "Stock" } };
        config.Games = new() { ["cs2"] = new GamemodeGpuProfile { Name = "Cool" }, ["dota2"] = new GamemodeGpuProfile { Name = "Quiet" } };
        Assert.Equal(["Cool", "Quiet", "Stock"], config.Built()); // each name once, in order
        Assert.Empty(new GamemodeGpu().Built());
        Assert.True(config.SetGame("Valorant.exe", "Cool"));
        Assert.Equal("Cool", config.OnFor("valorant")!.Name);
        Assert.False(config.SetGame("valorant", "Never built")); // no copy by that name: nothing changes
        Assert.Equal("Cool", config.OnFor("valorant")!.Name);
        Assert.True(config.SetGame("valorant", null));           // none of its own: the "on" profile again
        Assert.Equal("Quiet", config.OnFor("valorant")!.Name);
        Assert.Equal(2, config.Games.Count);
        Assert.False(config.SetGame("valorant", null));          // it has none now: nothing changed, nothing to save
        Assert.False(new GamemodeGpu().SetGame("cs2", null));    // nor in a file with no game at all (one that couldn't be read is never written from this)
        var one = new GamemodeGpu { On = new GamemodeGpuProfile { Name = "Quiet" } };
        Assert.True(one.SetGame("cs2", "Quiet"));
        Assert.True(one.SetGame("cs2", null));
        Assert.Null(one.Games); // the last one taken away: no empty list is kept
    }

    [Fact]
    public void AGamemodeProfileCantPairItsFanCurveWithThermalSlowdownOff()
    {
        var curve = new GovernorFanCurve { Enabled = true, BusId = Bus, Points = { new(40, 40), new(80, 100) } };
        Assert.NotNull(GamemodeGpu.Problem(new GamemodeGpuProfile { Tuning = new GpuTuning { ThermalSlowdown = false }, Curve = curve }));
        Assert.Null(GamemodeGpu.Problem(new GamemodeGpuProfile { Tuning = new GpuTuning { ThermalSlowdown = true }, Curve = curve }));
        Assert.Null(GamemodeGpu.Problem(new GamemodeGpuProfile { Tuning = new GpuTuning { ThermalSlowdown = false, FanAuto = true } }));
    }

    [Fact]
    public void DisplayAdapterLuidsReadTheSameWhileNothingRestarts()
    {
        var first = DisplayAdapters.Luids();
        Assert.Matches("^[0-9A-F]+:[0-9A-F]+(,[0-9A-F]+:[0-9A-F]+)*$", first); // at least the basic render adapter
        Assert.Equal(first, DisplayAdapters.Luids());
    }

    [Fact]
    public void NvapiDecreaseReasonsMapToTheNvmlBitsTheSessionReportNames()
    {
        Assert.Equal(0UL, Nvapi.ReasonsAsNvml(0));
        Assert.Equal(0x20UL, Nvapi.ReasonsAsNvml(0x1)); // thermal protection: driver thermal limit
        Assert.Equal(0x4UL, Nvapi.ReasonsAsNvml(0x2)); // power control: power limit
        Assert.Equal(0x80UL, Nvapi.ReasonsAsNvml(0x10)); // insufficient power: power brake
        Assert.Equal(0x2UL, Nvapi.ReasonsAsNvml(0x8)); // API triggered: application clock setting
        Assert.Equal(0UL, Nvapi.ReasonsAsNvml(0x4)); // AC/battery: not reported
        Assert.Equal(0xA6UL, Nvapi.ReasonsAsNvml(0x1F));
    }

    [Fact]
    public void NvapiCardsUseTheBusIdFormThatOpensThem()
    {
        try
        {
            foreach (var g in Nvapi.List())
            {
                Assert.Matches(@"^00000000:[0-9A-F]{2}:[0-9A-F]{2}\.0$", g.BusId);
                Nvapi.ReadLight(g.BusId); // the same id opens it (Find)
            }
        }
        catch (NotSupportedException) { } // no NVIDIA driver here
    }

    /// <summary>
    /// The effective clock costs a driver call and shares the card's sample buffer: only the GPU page asks for it. ReadSensors leaves it off by
    /// default, and no other reader in the toolbox, its Core or the governor (KOS Engine) turns it on.
    /// </summary>
    [Fact]
    public void Only_the_GPU_page_reads_the_effective_clock()
    {
        var m = typeof(GpuTuner).GetMethod(nameof(GpuTuner.ReadSensors))!;
        Assert.Equal(false, m.GetParameters().Single(p => p.Name == "effective").DefaultValue);
        var repo = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
        var callers = new[] { "toolbox", "governor" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(repo, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}"))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"ReadSensors\([^;]*(effective:\s*true|,\s*\w+\s*,\s*true\s*\))"))
            .Select(Path.GetFileName).ToList();
        Assert.Equal(["GpuPage.cs"], callers);
    }

    /// <summary>
    /// The effective clock: the mean of the driver's clock samples newer than the last reading, 0 MHz (clock gated) included; nothing new
    /// gives null (the page then shows only the instant clock), and a value no clock can be is left out.
    /// </summary>
    [Fact]
    public void The_effective_clock_averages_only_the_new_samples()
    {
        var samples = new List<(ulong, uint)> { (100, 1900), (200, 1900), (300, 0), (400, 1800), (500, 1700), (600, uint.MaxValue) };
        Assert.Equal(1460u, GpuTuner.AverageMhz(samples, 0));      // (1900 + 1900 + 0 + 1800 + 1700) / 5, the impossible one left out
        Assert.Equal(1750u, GpuTuner.AverageMhz(samples, 300));    // only what came after the last reading
        Assert.Null(GpuTuner.AverageMhz(samples, 600));
        Assert.Null(GpuTuner.AverageMhz([], 0));
        // Back after minutes away: only the second before the newest sample, not everything since the last reading.
        var later = new List<(ulong, uint)> { (1_000_000, 300), (60_000_000, 300), (61_500_000, 1900), (62_000_000, 1700) };
        Assert.Equal(1800u, GpuTuner.AverageMhz(later, 500));
    }

    [Fact]
    public void XbarAndSysClocksAreReadOnlyWhenTheDriverReportsThem()
    {
        // A GetAllClocks reply as read on a GTX 1650 SUPER at idle (kHz): XBAR 540 (effective 292.5), SYS 585 (effective 585).
        var data = new byte[Nvapi.AllClocksSize];
        void Domain(int i, int khz, int flags, int effective)
        {
            BitConverter.GetBytes(khz).CopyTo(data, 4 + i * 8);
            BitConverter.GetBytes(flags).CopyTo(data, 8 + i * 8);
            BitConverter.GetBytes(effective).CopyTo(data, Nvapi.AllClocksEffectiveAt + i * 28);
        }
        Domain(0, 300_000, 1, 161_015); // graphics, beside them
        Domain(1, 540_000, 1, 292_539);
        Domain(2, 585_000, 1, 584_999);
        Domain(3, 147_272, 1, 147_272); // HUB
        Assert.Equal(new GpuAuxClock(540, 292), Nvapi.AuxClock(data, Nvapi.XbarDomain));
        Assert.Equal(new GpuAuxClock(585, 584), Nvapi.AuxClock(data, Nvapi.SysDomain));

        Domain(1, 540_000, 0, 292_539);  // not present
        Assert.Null(Nvapi.AuxClock(data, Nvapi.XbarDomain));
        Domain(1, 0, 1, 0);              // present but no clock
        Assert.Null(Nvapi.AuxClock(data, Nvapi.XbarDomain));
        Domain(1, -1, 1, 0);             // not a clock
        Assert.Null(Nvapi.AuxClock(data, Nvapi.XbarDomain));
        Domain(2, 585_000, 1, 0);        // no effective clock: the clock alone
        Assert.Equal(new GpuAuxClock(585, null), Nvapi.AuxClock(data, Nvapi.SysDomain));
    }

    // A real NvAPI_GPU_GetAllClocks reply (1156 bytes, version 2) from a GTX 1650 SUPER, driver 581.80, at idle; offsets checked by hand:
    // XBAR at bytes 12/16 (540 000 kHz, flags 0x19), its effective clock at byte 288 (252 946 kHz); SYS at 20/24 and 316.
    const string RealAllClocks =
        "hAQCAOCTBAARAAAAYD0IABkAAAAo7QgAGQAAAEg/AgAZAAAACC4GAAkAAABgPQgAGQAAABBcDAARAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABg" +
        "PQgAAQAAAGA9CAAZAAAA4KUBAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAQAAAAkAAAAgpgEAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEtwDAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACjtCAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAABIPwIABgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAb+ACACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAGA9CAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAQXAwAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAGA9CAAg" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAABgPQgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA4KUBACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AA==";
    [Fact]
    public void ARealGetAllClocksReplyGivesXbarAndSys()
    {
        var data = Convert.FromBase64String(RealAllClocks);
        Assert.Equal(1156, data.Length);
        Assert.Equal(0x0002_0484, BitConverter.ToInt32(data, 0));                  // the version word NVAPI accepted
        Assert.Equal(new GpuAuxClock(540, 252), Nvapi.AuxClock(data, 1));          // XBAR
        Assert.Equal(new GpuAuxClock(585, 585), Nvapi.AuxClock(data, 2));          // SYS
        Assert.Equal(new GpuAuxClock(300, 108), Nvapi.AuxClock(data, 0));          // graphics, as NVML reads it at idle
        Assert.Null(Nvapi.AuxClock(data, 7));                                      // a domain this card doesn't report
    }

    // The clock control replies this card (GTX 1650 SUPER, 581.80) gave for XBAR (mask bit 1) and SYS (bit 3), byte for byte:
    // 24996 bytes, zero except these dwords (offsets written out, not taken from Nvapi's constants).
    static byte[] RealClockControl(int control)
    {
        var b = new byte[24996];
        BitConverter.TryWriteBytes(b.AsSpan(0x000), 0x000261A4);          // version echoed
        BitConverter.TryWriteBytes(b.AsSpan(0x008), 1 << control);        // mask echoed
        BitConverter.TryWriteBytes(b.AsSpan(0x00C), 0x01010000);
        BitConverter.TryWriteBytes(b.AsSpan(control == 1 ? 0x428 : 0xA30), 9); // the entry's mode: 9 = offset
        return b;
    }

    [Theory]
    [InlineData(1, 0x534)] // XBAR: entry 0x428, offset dword 0x10C into it
    [InlineData(3, 0xB3C)] // SYS:  entry 0xA30
    public void TheClockControlOffsetIsReadAndWrittenAtOneDword(int control, int at)
    {
        var block = RealClockControl(control);
        Assert.Equal(0, Nvapi.ClockControlOffsetKhz(block, control));
        BitConverter.TryWriteBytes(block.AsSpan(at), -45000);
        Assert.Equal(-45000, Nvapi.ClockControlOffsetKhz(block, control));

        var request = Nvapi.ClockControlRequest(RealClockControl(control), control, 15000);
        Assert.Equal(15000, BitConverter.ToInt32(request, at));
        var changed = Enumerable.Range(0, request.Length).Where(i => request[i] != RealClockControl(control)[i]).ToArray();
        Assert.Equal(new[] { at }, changed.Select(i => i & ~3).Distinct()); // only that dword
    }

    [Fact]
    public void AClockControlReplyWithAnotherLayoutIsRefused()
    {
        static byte[] With(int control, int at, int value) { var b = RealClockControl(control); BitConverter.TryWriteBytes(b.AsSpan(at), value); return b; }
        Assert.Throws<NotSupportedException>(() => Nvapi.ClockControlOffsetKhz(With(1, 0, 0x00010964), 1));  // another version
        Assert.Throws<NotSupportedException>(() => Nvapi.ClockControlOffsetKhz(With(1, 8, 0b110), 1));       // mask not echoed
        Assert.Throws<NotSupportedException>(() => Nvapi.ClockControlOffsetKhz(With(1, 0x428, 1), 1));      // not in offset mode
        Assert.Throws<NotSupportedException>(() => Nvapi.ClockControlRequest(With(3, 0xA30, 0), 3, 15000));
        Assert.Throws<NotSupportedException>(() => Nvapi.ClockControlOffsetKhz(RealClockControl(1)[..0x61A3], 1)); // short
        Assert.Throws<NotSupportedException>(() => Nvapi.ClockControlOffsetKhz(RealClockControl(1), 3));    // XBAR's reply read as SYS
        Assert.Throws<ArgumentOutOfRangeException>(() => Nvapi.ClockControlOffsetKhz(RealClockControl(1), 2)); // not XBAR or SYS
    }

    [Theory]
    [InlineData(6u, true)]   // Turing (this card)
    [InlineData(7u, false)]  // Ampere: not measured (another offset mode in Druta's records)
    [InlineData(8u, false)]  // Ada: not measured
    [InlineData(10u, false)] // Blackwell: same version word, offset elsewhere
    [InlineData(4u, false)]  // Pascal: another block
    [InlineData(null, false)]
    public void XbarAndSysAreOfferedOnlyOnArchitecturesWithTheKnownLayout(uint? arch, bool known) =>
        Assert.Equal(known, GpuTuner.AuxLayoutKnown(arch));

    static GpuState AuxState(int? xbarKhz = 0, int? sysKhz = 0, string? problem = null) => new()
    {
        BusId = Bus,
        XbarOffsetKhz = xbarKhz, SysOffsetKhz = sysKhz, AuxOffsetProblem = problem,
    };

    [Theory]
    [InlineData(2147483, true)]  // 2 147 483 000 kHz still fits the driver's signed field
    [InlineData(-2147483, true)]
    [InlineData(2147484, false)] // overflows it
    [InlineData(-2147484, false)]
    [InlineData(int.MaxValue, false)]
    [InlineData(int.MinValue, false)]
    [InlineData(5000, true)]     // no KOS range: past ±300 the page only warns
    public void XbarAndSysHaveNoRangeButMustFitTheKhzField(int mhz, bool fits)
    {
        foreach (var t in new[] { new GpuTuning { PciBusId = Bus, XbarOffsetMhz = mhz }, new GpuTuning { PciBusId = Bus, SysOffsetMhz = mhz } })
            Assert.Equal(fits ? null : Txt.GpuAuxOffsetTooLarge(2147483), GpuTuner.Problem(t, AuxState()));
    }

    [Fact]
    public void XbarAndSysAreRefusedWhenTheCardDoesNotOfferThem()
    {
        Assert.Equal(Txt.GpuAuxOffsetUnavailable, GpuTuner.Problem(new GpuTuning { PciBusId = Bus, XbarOffsetMhz = 15 }, AuxState(null, null)));
        Assert.Equal("not in offset mode", GpuTuner.Problem(new GpuTuning { PciBusId = Bus, SysOffsetMhz = 15 }, AuxState(null, null, "not in offset mode")));
        Assert.Null(GpuTuner.Problem(new GpuTuning { PciBusId = Bus, XbarOffsetMhz = 15, SysOffsetMhz = 0 }, AuxState()));
    }

    [Fact]
    public void XbarAndSysAreConfirmedFromTheReadBackAndUnchangedOnesAreNotWritten()
    {
        var t = new GpuTuning { PciBusId = Bus, XbarOffsetMhz = 15, SysOffsetMhz = -30 };
        Assert.Equal(new[] { Txt.GpuXbarOffset, Txt.GpuSysOffset }, GpuTuner.Unconfirmed(t, AuxState()));
        Assert.Empty(GpuTuner.Unconfirmed(t, AuxState(15000, -30000)));
        Assert.Equal(new[] { Txt.GpuSysOffset }, GpuTuner.Unconfirmed(t, AuxState(15000, null)));
        Assert.False(GpuTuner.AuxDiffers(0, 0));       // gamemode's restore of an untouched card writes nothing
        Assert.True(GpuTuner.AuxDiffers(15, 0));
        Assert.True(GpuTuner.AuxDiffers(0, null));
    }

    [Fact]
    public void XbarAndSysSurviveTheTuningFileAndGamemodeTakesThemFromTheCard()
    {
        var saved = System.Text.Json.JsonSerializer.Serialize(new GpuTuning { PciBusId = Bus, XbarOffsetMhz = 15, SysOffsetMhz = -400 }, Persistence.KosJson.Default.GpuTuning);
        var back = System.Text.Json.JsonSerializer.Deserialize(saved, Persistence.KosJson.Default.GpuTuning)!;
        Assert.Equal((15, -400), (back.XbarOffsetMhz, back.SysOffsetMhz));
        var current = GamemodeGpu.Current(AuxState(15000, -30000), fan: false);
        Assert.Equal((15, -30), (current.XbarOffsetMhz, current.SysOffsetMhz));
        current = GamemodeGpu.Current(AuxState(null, null, "unavailable"), fan: false);
        Assert.Equal((null, null), (current.XbarOffsetMhz, current.SysOffsetMhz));
    }
}
