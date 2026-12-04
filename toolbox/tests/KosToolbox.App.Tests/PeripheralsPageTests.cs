using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Peripherals page and its rows against a fake driver: nothing opens a real HID device, the clipboard or the system. The data and
/// log folders point at a temp folder, so the gamemode files and the log never touch ProgramData.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (AppPaths, the page's Source/Claim, the toasts' observer): one class at a time
public sealed class PeripheralsPageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-periph-" + Guid.NewGuid().ToString("N"));
    readonly string _oldRoot = AppPaths.TheKosRoot, _oldData = AppPaths.DataRoot;
    readonly Func<List<HidDevice>> _oldSource = PeripheralsPageViewModel.Source;
    readonly Func<HidDevice, PeripheralDriver?> _oldClaim = PeripheralsPageViewModel.Claim;
    readonly Func<bool> _oldAdmin = PeripheralRowViewModel.IsAdmin;
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public PeripheralsPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS"); // the gamemode file and the log live under it
        AppPaths.DataRoot = Path.Combine(_dir, "data");
        PeripheralRowViewModel.IsAdmin = () => false;
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        PeripheralRowViewModel.IsAdmin = _oldAdmin;
        PeripheralsPageViewModel.Source = _oldSource;
        PeripheralsPageViewModel.Claim = _oldClaim;
        AppPaths.TheKosRoot = _oldRoot;
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    // ---------- fakes ----------

    static HidDevice Device(string key, ushort pid, string product) => new(key, new[]
    {
        new HidCollection($@"\\?\hid#vid_1234&pid_{pid:x4}&mi_00#{key}", 0x1234, pid, 0x0100, 0xFF00, 0x0001, 8, 8, 0, product, null, false),
    });

    /// <summary>Records every call; a setter returns the state the "device" has after it (the read-back), unless told to fail.</summary>
    sealed class FakeDriver : PeripheralDriver
    {
        readonly List<string> _calls = new();
        readonly IReadOnlySet<PeripheralSetting> _writable;
        public FakeDriver(HidDevice device, bool tested = true, string model = "Fake Mouse", params PeripheralSetting[] writable) : base(device, "FakeFamily", model, tested)
        {
            _writable = new HashSet<PeripheralSetting>(writable);
        }

        public PeripheralState Current { get; set; } = new()
        {
            Dpi = new PeripheralDpi(800, 800, 100, 20000, 50),
            Polling = new PeripheralPolling(1000, new[] { 125, 500, 1000 }),
            Battery = new PeripheralBattery(80, false),
            Profile = 1, Profiles = 3,
            Lighting = new PeripheralLighting(LightingEffect.Static, 0x00FF00), Brightness = 100,
        };
        public Exception? ReadError { get; set; }
        public Exception? WriteError { get; set; }
        /// <summary>When set, a setter waits here (on the thread pool) until the test releases it.</summary>
        public ManualResetEventSlim? Gate { get; set; }
        public List<string> Calls { get { lock (_calls) return _calls.ToList(); } }
        public List<string> Setters => Calls.Where(c => c != "Read" && c != "ReadBattery").ToList();
        void Record(string call) { lock (_calls) _calls.Add(call); }

        public override IReadOnlySet<PeripheralSetting> Writable => _writable;
        /// <summary>A Windows key lock as read (null: the device has none).</summary>
        public bool? Lock { get; set; }
        public override bool? WinLock => Lock;

        public override PeripheralState Read()
        {
            Record("Read");
            if (ReadError is not null) throw ReadError;
            return Current;
        }

        public override PeripheralBattery? ReadBattery()
        {
            Record("ReadBattery");
            if (ReadError is not null) throw ReadError;
            return Current.Battery;
        }

        PeripheralState Set(string call, Func<PeripheralState, PeripheralState> change)
        {
            Record(call);
            Gate?.Wait();
            if (WriteError is not null) throw WriteError;
            return Current = change(Current);
        }

        public override PeripheralState SetDpi(int x, int y) => Set($"SetDpi {x},{y}", s => s with { Dpi = s.Dpi! with { X = x, Y = y } });
        public override PeripheralState SetProfile(int profile) => Set($"SetProfile {profile}", s => s with { Profile = profile });
        public override PeripheralState SetPollingRate(int hz) => Set($"SetPollingRate {hz}", s => s with { Polling = s.Polling! with { Hz = hz } });
        public override PeripheralState SetSleep(int seconds) => Set($"SetSleep {seconds}", s => s with { SleepSeconds = seconds });
        public override PeripheralState SetHostMode() => Set("SetHostMode", s => s);
        public override PeripheralState SetLighting(LightingEffect effect, int color) =>
            Set($"SetLighting {effect},{color}", s => s with { Lighting = new PeripheralLighting(effect, effect is LightingEffect.Static or LightingEffect.Breathing ? color : null) });
    }

    static readonly PeripheralSetting[] AllWritable =
        { PeripheralSetting.Dpi, PeripheralSetting.PollingRate, PeripheralSetting.Sleep, PeripheralSetting.Profile, PeripheralSetting.HostMode, PeripheralSetting.Lighting };

    static (PeripheralRowViewModel Row, FakeDriver Driver) NewRow(bool tested = true, string key = "dev1", ushort pid = 1)
    {
        var device = Device(key, pid, "Fake Mouse " + key);
        var driver = new FakeDriver(device, tested, "Fake Mouse", AllWritable);
        return (new PeripheralRowViewModel(device, driver), driver);
    }

    static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("The view model did not finish in 10 s.");
            await Task.Delay(5);
        }
    }

    /// <summary>Executes a command and waits until it is done (an AsyncCommand can't execute again while it runs).</summary>
    static async Task Run(ICommand command, object? parameter = null)
    {
        command.Execute(parameter);
        await WaitUntil(() => command.CanExecute(parameter));
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- gamemode: the Windows key lock and devices not tested on hardware ----------

    [Fact]
    public async Task AWindowsKeyLockIsOfferedInGamemodeOnlyWhereTheDriverReadOne_AndAnUntestedDeviceIsExperimental()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        Assert.False(row.CanGmWinLock);                                   // the fake mouse has none
        driver.Lock = false;
        Assert.True(row.CanGmWinLock);
        Assert.True(row.CanGamemode);
        Assert.Equal(new[] { "", "on", "off" }, row.GmWinLocks.Select(o => o.Key));
        Assert.Equal("", row.GmWinLocks.Single(o => o.IsSelected).Key);    // keep, until chosen
        row.GmWinLockCommand.Execute("on");
        Assert.Equal("on", row.GmWinLocks.Single(o => o.IsSelected).Key);
        Assert.Empty(driver.Setters);                                      // choosing writes nothing to the device
        var entry = row.GamemodeEntry();                                   // the Windows key alone is a profile of its own
        Assert.Equal((true, (int?)null, (int?)null), (entry.WinLock, entry.Dpi, entry.PollingHz));
        row.GmWinLockCommand.Execute("");
        Assert.Throws<InvalidOperationException>(() => row.GamemodeEntry()); // nothing chosen
        Assert.Equal("Windows key locked", Txt.PeripheralGamemodeValues(new GamemodePeripheralEntry { WinLock = true }, dock: false));
    }

    [Fact]
    public async Task TheGamemodePollingRowHasAtMostFourPerRow()
    {
        var (row, driver) = NewRow();
        Assert.Equal(1, row.GmRateColumns);                                // nothing read yet
        await row.ReadAsync();
        Assert.Equal(4, row.GmRateColumns);                                // Keep + 3 rates: one row
        driver.Current = driver.Current with { Polling = new PeripheralPolling(1000, new[] { 125, 250, 500, 1000, 2000, 4000, 8000 }) };
        await row.ReadAsync();
        Assert.Equal(4, row.GmRateColumns);                                // Keep + 7 rates: two rows of four
        driver.Current = driver.Current with { Polling = new PeripheralPolling(1000, new[] { 1000 }) };
        await row.ReadAsync();
        Assert.Equal(2, row.GmRateColumns);
    }

    [Fact]
    public void GamemodeIsExperimentalWhereTheDriverIsNotMarkedTestedOnHardware()
    {
        Assert.False(NewRow(tested: true).Row.GmExperimental);
        Assert.True(NewRow(tested: false).Row.GmExperimental);
    }

    // ---------- the row: reading ----------

    [Fact]
    public void ConstructingARowTalksToNoDevice()
    {
        var (row, driver) = NewRow();

        Assert.Empty(driver.Calls); // not even a read: the page reads on Refresh
        Assert.True(row.IsSupported);
        Assert.Equal("Fake Mouse", row.Name);
        Assert.False(row.IsBusy);
        Assert.Null(row.Dpi); // nothing is known until the first read
        Assert.True(row.CanDpi);
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task ReadingShowsTheDeviceAndWritesNothing()
    {
        var (row, driver) = NewRow();

        await row.ReadAsync();

        Assert.Equal(["Read"], driver.Calls);
        Assert.False(row.IsBusy);
        Assert.Null(row.Error);
        Assert.Equal("800", row.DpiText);
        Assert.True(row.HasPolling);
        Assert.True(row.HasProfile);
        Assert.Empty(Toasted()); // a read is silent
    }

    [Fact]
    public async Task AFailedReadShowsTheErrorAndALaterReadClearsIt()
    {
        var (row, driver) = NewRow();
        driver.ReadError = new PeripheralException("the device did not answer");

        await row.ReadAsync();

        Assert.False(row.IsBusy);
        Assert.Contains("the device did not answer", row.Error);
        Assert.Null(row.Dpi);

        driver.ReadError = null;
        await row.ReadAsync();

        Assert.Null(row.Error);
        Assert.NotNull(row.Dpi);
    }

    [Fact]
    public async Task ARowWithoutADriverIgnoresReadAndWriteCommands()
    {
        // There is no driver to record calls, so this only shows the commands end quietly: no error, no toast, never busy.
        var row = new PeripheralRowViewModel(Device("none", 9, "Unknown gadget"), null);

        await row.ReadAsync();
        await Run(row.HostModeCommand);

        Assert.False(row.IsSupported);
        Assert.Null(row.Dpi);
        Assert.Null(row.Error);
        Assert.False(row.IsBusy);
        Assert.Equal("Unknown gadget", row.Name);
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task TheBatteryRefreshReadsOnlyTheBattery_AndKeepsTheStateWhenItFails()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.Current = driver.Current with { Battery = new PeripheralBattery(55, true) };

        await row.ReadBatteryAsync();

        Assert.Equal(["Read", "ReadBattery"], driver.Calls);
        Assert.Contains("55", row.BatteryText);
        Assert.Equal("800", row.DpiText); // the rest of the state is the one read before

        driver.ReadError = new TimeoutException("slow");
        await row.ReadBatteryAsync();

        Assert.Contains("55", row.BatteryText); // the battery line keeps its last value
        Assert.Null(row.Error);
    }

    [Fact]
    public async Task TheBatteryRefreshDoesNothingBeforeTheFirstRead()
    {
        var (row, driver) = NewRow();

        await row.ReadBatteryAsync();

        Assert.Empty(driver.Calls);
    }

    // ---------- the row: writing ----------

    [Fact]
    public async Task ApplyingTheDpiWritesOnceAndShowsWhatTheDeviceReadsBack()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.DpiText = "1600";
        Assert.Equal(["Read"], driver.Calls); // typing changes the text only

        await Run(row.ApplyDpiCommand);

        Assert.Equal(["SetDpi 1600,1600"], driver.Setters);
        Assert.Equal("1600", row.DpiText);
        Assert.Equal(1600, row.Dpi!.X);
        Assert.False(row.IsBusy);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Success, toast.Kind);
        Assert.Equal(Txt.PeripheralApplied(Txt.PeripheralDpi), toast.Message);
    }

    [Fact]
    public async Task WhatTheDeviceReadsBackIsWhatTheRowShows_NotWhatWasTyped()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.DpiText = "1620"; // the device snaps to its step and reports 1600
        driver.Current = driver.Current with { Dpi = driver.Current.Dpi! with { X = 1600, Y = 1600 } };
        var snapped = driver.Current;
        driver.WriteError = new ReadBackException("the device kept 1600", snapped);

        await Run(row.ApplyDpiCommand);

        Assert.Equal("1600", row.DpiText);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Contains("the device kept 1600", toast.Message);
        Assert.False(row.IsBusy);
    }

    [Fact]
    public async Task ADeviceErrorOnWriteIsAnErrorToastAndTheRowKeepsItsState()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.WriteError = new PeripheralAsleepException();

        await Run(row.ApplyDpiCommand);

        Assert.Equal("800", row.DpiText);
        Assert.False(row.IsBusy);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Contains("asleep", toast.Message);
    }

    [Fact]
    public async Task ATextThatIsNotANumberSendsNothing()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.DpiText = "fast";
        row.SleepText = "";

        await Run(row.ApplyDpiCommand);
        await Run(row.ApplySleepCommand);

        Assert.Empty(driver.Setters);
        Assert.Equal(2, Toasted().Count(t => t.Kind == ToastKind.Error));
    }

    [Fact]
    public async Task TheSleepIsTypedInMinutesAndSentInSeconds()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.SleepText = "0,5"; // a comma works too

        await Run(row.ApplySleepCommand);

        Assert.Equal(["SetSleep 30"], driver.Setters);
    }

    [Fact]
    public async Task ChoosingTheProfileOrRateAlreadyActiveWritesNothing_AnotherOneWritesOnce()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync(); // profile 1, 1000 Hz

        await Run(row.ProfileCommand, "1");
        await Run(row.PollingCommand, "1000");
        Assert.Empty(driver.Setters);

        await Run(row.ProfileCommand, "2");
        await Run(row.PollingCommand, "500");

        Assert.Equal(["SetProfile 2", "SetPollingRate 500"], driver.Setters);
        Assert.Equal("2", row.Profiles.Single(p => p.IsSelected).Key); // the row shows the profile the device reports
    }

    [Fact]
    public async Task ALightingEffectKeepsTheColorOnTheScreen()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.ColorText = "#0050FF";

        await Run(row.EffectCommand, nameof(LightingEffect.Breathing));
        await Run(row.EffectCommand, nameof(LightingEffect.Breathing)); // already the active effect: nothing to write

        Assert.Equal([$"SetLighting Breathing,{0x0050FF}"], driver.Setters);
    }

    [Fact]
    public async Task AnInvalidColorSendsNothing()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.ColorText = "red";

        await Run(row.ApplyColorCommand);

        Assert.Empty(driver.Setters);
        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Contains(Txt.PeripheralColorInvalid, toast.Message);
    }

    [Fact]
    public async Task AnUntestedModelWarnsAfterAWrite()
    {
        var (row, driver) = NewRow(tested: false);
        await row.ReadAsync();

        await Run(row.HostModeCommand);

        Assert.Equal(["SetHostMode"], driver.Setters);
        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Warning && t.Message == Txt.PeripheralUntestedApplied(Txt.PeripheralUseHostMode));
    }

    [Fact]
    public async Task WhileAWriteRunsNothingElseIsWritten_AndTheButtonIsDisabled()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.Gate = new ManualResetEventSlim(false);
        row.DpiText = "1600";
        row.SleepText = "1";

        row.ApplyDpiCommand.Execute(null);
        await WaitUntil(() => driver.Setters.Count == 1); // the write is in the device now
        Assert.True(row.IsBusy);
        Assert.False(row.ApplyDpiCommand.CanExecute(null));

        row.ApplySleepCommand.Execute(null); // another button while the device is busy
        await row.ReadAsync(); // and a refresh
        Assert.Equal(["SetDpi 1600,1600"], driver.Setters);
        Assert.Equal(["Read", "SetDpi 1600,1600"], driver.Calls);

        driver.Gate.Set();
        await WaitUntil(() => !row.IsBusy);

        Assert.Equal(["SetDpi 1600,1600"], driver.Setters);
        Assert.True(row.ApplyDpiCommand.CanExecute(null));
    }

    // ---------- the row: gamemode and the tray need administrator and write the engine's files ----------

    [Fact]
    public async Task WithoutAdministratorTheGamemodeProfileIsNotSavedAndNoFileIsWritten()
    {
        var (row, _) = NewRow();
        await row.ReadAsync();
        row.GmDpiOn = true;

        row.GamemodeCommand.Execute(null);
        row.GamemodeClearCommand.Execute(null);
        row.DockBatteryOnCommand.Execute(null);
        row.ShowInTray = false;

        // Each of the four actions refused on its own, with the reason, before anything was written.
        Assert.False(Directory.Exists(Path.Combine(AppPaths.TheKosRoot, "Governor")));
        Assert.Equal(4, Toasted().Count);
        Assert.All(Toasted(), t => { Assert.Equal(ToastKind.Error, t.Kind); Assert.Contains(Txt.GpuGamemodeNeedsAdmin, t.Message); });
    }

    // ---------- the page ----------

    sealed class Bench
    {
        public Dictionary<string, FakeDriver> Drivers { get; } = new();
        public List<HidDevice> Devices { get; } = new();
        public int SourceCalls;
        public Bench Add(string key, ushort pid, string product, bool supported = true)
        {
            var device = Device(key, pid, product);
            Devices.Add(device);
            if (supported) Drivers[key] = new FakeDriver(device, true, product, AllWritable);
            return this;
        }
    }

    Bench Install(Bench bench)
    {
        PeripheralsPageViewModel.Source = () => { Interlocked.Increment(ref bench.SourceCalls); return bench.Devices.ToList(); };
        PeripheralsPageViewModel.Claim = d => bench.Drivers.GetValueOrDefault(d.Key);
        return bench;
    }

    [Fact]
    public void ConstructingThePageEnumeratesNothing()
    {
        var bench = Install(new Bench().Add("a", 1, "Mouse A"));

        var page = new PeripheralsPageViewModel();

        Assert.Equal(0, bench.SourceCalls);
        Assert.Empty(page.Devices);
        Assert.False(page.IsEmpty); // "no devices" is only said after a read
        Assert.False(page.IsLoading);
        Assert.Null(page.Selected);
    }

    [Fact]
    public async Task RefreshListsSupportedDevicesFirst_ReadsEachSupportedOnce_AndWritesNothing()
    {
        var bench = Install(new Bench().Add("u", 3, "Zeta gadget", supported: false).Add("b", 2, "Mouse B").Add("a", 1, "Mouse A"));
        var page = new PeripheralsPageViewModel();

        await page.RefreshAsync();

        Assert.Equal(1, bench.SourceCalls);
        Assert.Equal(["Mouse A", "Mouse B"], page.Supported.Select(r => r.Name)); // by name, supported first
        Assert.Equal(["Zeta gadget"], page.Unsupported.Select(r => r.Name));
        Assert.Equal(3, page.Devices.Count);
        Assert.True(page.Devices[2] is { IsSupported: false });
        Assert.Same(page.Devices[0], page.Selected);
        Assert.True(page.Selected!.IsSelected);
        Assert.False(page.IsLoading);
        Assert.Null(page.LoadError);
        Assert.All(bench.Drivers.Values, d => Assert.Equal(["Read"], d.Calls)); // getters only: nothing is applied by showing the page
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task ASecondRefreshKeepsTheSelectedDevice()
    {
        var bench = Install(new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Mouse B"));
        var page = new PeripheralsPageViewModel();
        await page.RefreshAsync();
        page.SelectCommand.Execute(page.Devices.Single(r => r.Name == "Mouse B"));
        Assert.Equal("Mouse B", page.Selected!.Name);

        await page.RefreshAsync();

        Assert.Equal("Mouse B", page.Selected!.Name);
        Assert.Single(page.Devices, r => r.IsSelected);
        Assert.Equal(2, bench.Drivers["b"].Calls.Count(c => c == "Read"));
    }

    [Fact]
    public async Task ARefreshWhileOneIsRunningIsIgnored()
    {
        var gate = new ManualResetEventSlim(false);
        var calls = 0;
        PeripheralsPageViewModel.Source = () => { Interlocked.Increment(ref calls); gate.Wait(); return new List<HidDevice>(); };
        var page = new PeripheralsPageViewModel();

        var first = page.RefreshAsync();
        try
        {
            await WaitUntil(() => calls == 1);
            Assert.True(page.IsLoading);
            await page.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(3)); // returns at once (a timeout here means it waited for the first)
        }
        finally { gate.Set(); }
        await first;

        Assert.Equal(1, calls);
        Assert.False(page.IsLoading);
        Assert.True(page.IsEmpty);
    }

    [Fact]
    public async Task NoDevicesIsEmpty_AndAFailedEnumerationIsAnErrorNotEmpty()
    {
        PeripheralsPageViewModel.Source = () => new List<HidDevice>();
        var page = new PeripheralsPageViewModel();
        await page.RefreshAsync();
        Assert.True(page.IsEmpty);
        Assert.Null(page.LoadError);

        PeripheralsPageViewModel.Source = () => throw new IOException("hid.dll said no");
        await page.RefreshAsync();

        Assert.False(page.IsEmpty);
        Assert.Contains("hid.dll said no", page.LoadError);
        Assert.Empty(page.Devices);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task ADeviceTheDriversRefuseToClaimIsListedAsUnsupported()
    {
        var bench = new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Odd gadget");
        PeripheralsPageViewModel.Source = () => bench.Devices.ToList();
        PeripheralsPageViewModel.Claim = d => d.Key == "b" ? throw new ArgumentException("bad collection") : bench.Drivers[d.Key];
        var page = new PeripheralsPageViewModel();

        await page.RefreshAsync();

        Assert.Null(page.LoadError);
        Assert.Equal(["Mouse A"], page.Supported.Select(r => r.Name));
        Assert.Equal(["Odd gadget"], page.Unsupported.Select(r => r.Name));
    }

    [Fact]
    public async Task OneDeviceThatFailsToReadDoesNotStopTheOthers()
    {
        var bench = Install(new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Mouse B"));
        bench.Drivers["a"].ReadError = new PeripheralException("no answer");
        var page = new PeripheralsPageViewModel();

        await page.RefreshAsync();

        Assert.Contains("no answer", page.Devices.Single(r => r.Name == "Mouse A").Error);
        Assert.Null(page.Devices.Single(r => r.Name == "Mouse B").Error);
        Assert.Null(page.LoadError);
    }

    // ---------- the page: lighting sync ----------

    static async Task<PeripheralsPageViewModel> TwoLights(PeripheralsPageTests t, Bench bench)
    {
        t.Install(bench);
        var page = new PeripheralsPageViewModel();
        await page.RefreshAsync();
        Assert.True(page.HasSync);
        return page;
    }

    [Fact]
    public async Task SyncAppliesToTheCheckedDevicesOnly_WithTheChosenColor()
    {
        var bench = new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Mouse B").Add("c", 3, "Mouse C");
        var page = await TwoLights(this, bench);
        page.SyncRows.Single(r => r.Name == "Mouse B").IsSynced = false;
        page.SyncColorText = "#00E5FF";
        page.SyncEffectCommand.Execute(nameof(LightingEffect.Static));
        Assert.All(bench.Drivers.Values, d => Assert.Equal(["Read"], d.Calls)); // choosing writes nothing

        await Run(page.SyncApplyCommand);

        Assert.Equal([$"SetLighting Static,{0x00E5FF}"], bench.Drivers["a"].Setters);
        Assert.Empty(bench.Drivers["b"].Setters);
        Assert.Equal([$"SetLighting Static,{0x00E5FF}"], bench.Drivers["c"].Setters);
    }

    [Fact]
    public async Task SyncOffSendsNoColor_AndAnEffectWithoutColorIgnoresTheColorBox()
    {
        var bench = new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Mouse B");
        var page = await TwoLights(this, bench);
        page.SyncColorText = "not a color"; // Off and Spectrum have no color: the box doesn't matter
        page.SyncEffectCommand.Execute(nameof(LightingEffect.Off));

        await Run(page.SyncApplyCommand);

        Assert.All(bench.Drivers.Values, d => Assert.Equal(["SetLighting Off,0"], d.Setters));
        Assert.DoesNotContain(Toasted(), t => t.Kind == ToastKind.Error);
    }

    [Fact]
    public async Task SyncWithAnInvalidColorOrNoDeviceCheckedWritesNothing()
    {
        var bench = new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Mouse B");
        var page = await TwoLights(this, bench);
        page.SyncColorText = "zzz";

        await Run(page.SyncApplyCommand);

        Assert.All(bench.Drivers.Values, d => Assert.Empty(d.Setters));
        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Error && t.Message.Contains(Txt.PeripheralColorInvalid));

        page.SyncColorText = "#FFFFFF";
        foreach (var row in page.SyncRows) row.IsSynced = false;
        await Run(page.SyncApplyCommand);

        Assert.All(bench.Drivers.Values, d => Assert.Empty(d.Setters));
        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Error && t.Message.Contains(Txt.PeripheralSyncNone));
    }

    [Fact]
    public async Task SavingTheSyncForGamemodeNeedsAdministrator_AndWritesNoFileWithout()
    {
        var bench = new Bench().Add("a", 1, "Mouse A").Add("b", 2, "Mouse B");
        var page = await TwoLights(this, bench);

        page.SyncGamemodeCommand.Execute(null);

        Assert.All(bench.Drivers.Values, d => Assert.Empty(d.Setters)); // saving a profile never touches the device
        Assert.False(Directory.Exists(Path.Combine(AppPaths.TheKosRoot, "Governor")));
        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Error && t.Message.Contains(Txt.GpuGamemodeNeedsAdmin));
    }
}
