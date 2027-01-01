using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.AttackShark;
using KosToolbox.Core.Peripherals.Corsair;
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
    readonly Func<HidDevice, IReadOnlyList<PeripheralDriver>> _oldChannels = PeripheralsPageViewModel.Channels;
    readonly string _oldAura = KosToolbox.Core.Peripherals.Asus.AuraDriver.LastSetPath;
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
        PeripheralsPageViewModel.Channels = _oldChannels;
        KosToolbox.Core.Peripherals.Asus.AuraDriver.LastSetPath = _oldAura;
        AppPaths.TheKosRoot = _oldRoot;
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    // ---------- fakes ----------

    static HidDevice Device(string key, ushort pid, string product, ushort page = 0xFF00, ushort usage = 0x0001) => new(key, new[]
    {
        new HidCollection($@"\\?\hid#vid_1234&pid_{pid:x4}&mi_00#{key}", 0x1234, pid, 0x0100, page, usage, 8, 8, 0, product, null, false),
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
        /// <summary>The kind the driver says (null: what the device's usage says).</summary>
        public PeripheralKind? As { get; set; }
        public override PeripheralKind Kind => As ?? base.Kind;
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
        var entry = row.GamemodeEntry(null);                                   // the Windows key alone is a profile of its own
        Assert.Equal((true, (int?)null, (int?)null), (entry.WinLock, entry.Dpi, entry.PollingHz));
        row.GmWinLockCommand.Execute("");
        Assert.Throws<InvalidOperationException>(() => row.GamemodeEntry(null)); // nothing chosen
        Assert.Equal("Windows key locked", Txt.PeripheralGamemodeValues(new GamemodePeripheralEntry { WinLock = true }, dock: false));
    }

    [Fact]
    public async Task ThisCardsGamemodeValuesKeepWhatEveryGameSetAndRemovingThemLeavesItAlone()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.Lock = false;
        var every = new GamemodePeripheralEntry { Dpi = 1600, PollingHz = 1000, Effect = LightingEffect.Static, Color = 0xFF0000, Brightness = null, DockBattery = null };
        Assert.False(row.CanGmLightBar);                                   // DPI, polling and light are Every game's: nothing to choose here for them
        Assert.True(row.HasGmExtras);                                      // the Windows key is still this card's
        row.GmWinLockCommand.Execute("on");
        var entry = row.GamemodeEntry(every);
        Assert.Equal(((int?)1600, (int?)1000, (LightingEffect?)LightingEffect.Static, (int?)0xFF0000, (bool?)true), (entry.Dpi, entry.PollingHz, entry.Effect, entry.Color, entry.WinLock));
        var left = row.EveryGameValues(entry);                             // "Remove" takes off this card's values only
        Assert.Equal(((int?)1600, (int?)1000, (bool?)null), (left.Dpi, left.PollingHz, left.WinLock));
        row.GmWinLockCommand.Execute("");
        Assert.Equal(1600, row.GamemodeEntry(every).Dpi);                  // Every game's values alone are still a profile
    }

    /// <summary>A DualSense Edge over Bluetooth: the colors its report 31 carries (R G B at [47..49] with the id), and its full input report.</summary>
    sealed class EdgeSim(HidCollection c, List<int> colors) : IHidTransport
    {
        public HidCollection Collection => c;
        public void SetFeature(byte id, ReadOnlySpan<byte> p) => throw new NotSupportedException();
        public void SetFeature(byte id, ReadOnlySpan<byte> p, int length) => throw new NotSupportedException();
        public byte[] GetFeature(byte id) => new byte[41];
        public byte[] GetFeature(byte id, int length) => new byte[length];
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) { if (p[3] == 0x04) lock (colors) colors.Add(p[46] << 16 | p[47] << 8 | p[48]); } // the colour report, not the setup
        public byte[]? Read(int t = 500) { var r = new byte[78]; (r[0], r[54]) = (0x31, 0x14); return r; }
        public byte[] GetInputReport(byte id) => throw new NotSupportedException();
        public void FlushQueue() { }
    }

    [Fact]
    public async Task APadsBrightnessIsSentOnceWhenLetGo_AndGamemodeKeepsItApartFromTheColor()
    {
        var opener = PeripheralDriver.Opener;
        var colors = new List<int>();
        PeripheralDriver.Opener = (c, _) => new EdgeSim(c, colors);
        try
        {
            var col = new HidCollection("edge-page-test", 0x054C, 0x0DF2, 0x0100, 0x01, 0x05, 78, 78, 64, "DualSense Edge Wireless Controller", null, true);
            var device = new HidDevice("edge-page-test", new[] { col });
            var row = new PeripheralRowViewModel(device, PeripheralRegistry.Claim(device));
            await row.ReadAsync();
            Assert.True(row.IsLightBar);
            Assert.True(row.CanBrightness && row.HasBrightness);               // the Lighting card's slider
            Assert.Null(row.LightBarNow);                                      // no color set since the start
            row.ColorText = "#0080FF";
            await Run(row.ApplyColorCommand);
            Assert.Equal(new[] { 0x0080FF }, colors);
            row.BrightnessSlider = 30; row.BrightnessSlider = 45; row.BrightnessSlider = 50; // dragged: nothing sent yet
            Assert.Single(colors);
            await Run(row.ApplyBrightnessCommand);                             // let go: sent once
            Assert.Equal(new[] { 0x0080FF, 0x004080 }, colors);
            Assert.Equal(("#0080FF", "50"), (row.ColorText, row.BrightnessText)); // the color stays as chosen
            Assert.Equal(0x004080, row.LightBarNow);                           // what gamemode puts back: as it shows

            row.GmLightCommand.Execute(nameof(LightingEffect.Static));
            Assert.Equal("100", row.GmBrightnessText);                         // the form starts from the first read (like its color)
            row.GmColorText = "#FF0000";
            row.GmBrightnessSlider = 30;
            var entry = row.GamemodeEntry(null);
            Assert.Equal(((int?)0xFF0000, (int?)30, (int?)0x004080), (entry.LightBar, entry.LightBarBrightness, entry.LightBarAfter));
            row.GmBrightnessText = "150";
            Assert.Throws<InvalidOperationException>(() => row.GamemodeEntry(null));
            row.GmLightCommand.Execute("off");
            Assert.Equal(((int?)0, (int?)null), (row.GamemodeEntry(null).LightBar, row.GamemodeEntry(null).LightBarBrightness));
            Assert.Equal(2, colors.Count);                                     // the gamemode form sends nothing
        }
        finally { PeripheralDriver.Opener = opener; }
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
        Assert.Equal(("good", Txt.PeripheralApplied(Txt.PeripheralDpi)), (row.ResultKind, row.Result)); // the line under the name says it
        Assert.Empty(Toasted());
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
        Assert.Equal("error", row.ResultKind);
        Assert.Contains("the device kept 1600", row.Result);
        Assert.Empty(Toasted());
        Assert.False(row.IsBusy);
    }

    [Fact]
    public async Task ADeviceErrorOnWriteIsAnErrorOnTheLine_AndTheControlGoesBackToWhatTheDeviceHas()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.WriteError = new PeripheralAsleepException();
        row.DpiText = "1600";

        await Run(row.ApplyDpiCommand);

        Assert.Equal(["SetDpi 1600,1600"], driver.Setters);
        Assert.Equal("800", row.DpiText);          // nothing was read back: the box shows the device's value again, not the one it refused
        Assert.Equal(800, row.Dpi!.X);
        Assert.False(row.IsBusy);
        Assert.Equal("error", row.ResultKind);
        Assert.Contains("asleep", row.Result);
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task ATextThatIsNotANumberSendsNothing()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.DpiText = "fast";
        row.SleepText = "";

        await Run(row.ApplyDpiCommand);
        Assert.Equal(("error", Txt.PeripheralWriteFailed(Txt.PeripheralEnterWholeNumber)), (row.ResultKind, row.Result));
        Assert.Equal("fast", row.DpiText);         // a wrong entry stays to be corrected
        await Run(row.HostModeCommand);            // a good write in between: the line is its confirmation...
        Assert.Equal("good", row.ResultKind);
        Assert.Equal("fast", row.DpiText);         // ...and its read-back leaves the wrong entry where it is
        await Run(row.ApplySleepCommand);
        Assert.Equal("error", row.ResultKind);     // ...until the next wrong entry

        Assert.Equal(["SetHostMode"], driver.Setters);
        Assert.Empty(Toasted());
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
        Assert.Equal("error", row.ResultKind);
        Assert.Contains(Txt.PeripheralColorInvalid, row.Result);
        Assert.Equal("red", row.ColorText);
    }

    [Fact]
    public async Task AnUntestedModelWarnsAfterAWrite()
    {
        var (row, driver) = NewRow(tested: false);
        await row.ReadAsync();

        await Run(row.HostModeCommand);

        Assert.Equal(["SetHostMode"], driver.Setters);
        Assert.Equal("warn", row.ResultKind);
        Assert.Equal($"{Txt.PeripheralApplied(Txt.PeripheralUseHostMode)} {Txt.PeripheralUntestedApplied(Txt.PeripheralUseHostMode)}", row.Result);
    }

    // Phase 18: the Apply buttons are gone and a control writes when it is let go, so a release while another write runs is no longer
    // dropped (the control would show a value the device doesn't have): it waits its turn. This test used to say the second write was lost.
    [Fact]
    public async Task AReleaseWhileAnotherIsBeingWrittenWaitsItsTurn_KeepsWhatItShows_AndIsWrittenAfterIt_ARefreshMeanwhileIsSkipped()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.Gate = new ManualResetEventSlim(false);
        row.DpiText = "1600";

        row.ApplyDpiCommand.Execute(null);
        await WaitUntil(() => driver.Setters.Count == 1); // the write is in the device now
        Assert.True(row.IsBusy);

        row.SleepText = "1";                        // another control, typed and let go while the device is busy
        row.ApplySleepCommand.Execute(null);
        await row.ReadAsync();                      // and a refresh
        Assert.Equal(["Read", "SetDpi 1600,1600"], driver.Calls); // neither reached the device: no two writes at once

        driver.Gate.Set();
        await WaitUntil(() => driver.Setters.Count == 2);
        await row.SettleAsync();

        Assert.Equal(["SetDpi 1600,1600", "SetSleep 60"], driver.Setters); // the DPI's read-back did not wipe the sleep box (the fake had no sleep value)
        Assert.Equal(("1600", "1"), (row.DpiText, row.SleepText));
        Assert.False(row.IsBusy);
        Assert.Equal(("good", Txt.PeripheralApplied(Txt.PeripheralSleep)), (row.ResultKind, row.Result));
    }

    [Fact]
    public async Task TwoQuickReleasesOfOneControlWriteItsLastValueOnce_OneAtATime()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        driver.Gate = new ManualResetEventSlim(false);

        row.DpiText = "1600";
        row.ApplyDpiCommand.Execute(null);
        await WaitUntil(() => driver.Setters.Count == 1);
        row.DpiText = "2400";                       // the slider moved on and was let go twice more while the first value was being written
        row.ApplyDpiCommand.Execute(null);
        row.DpiText = "3200";
        row.ApplyDpiCommand.Execute(null);
        Assert.Equal(["SetDpi 1600,1600"], driver.Setters);

        driver.Gate.Set();
        await WaitUntil(() => driver.Setters.Count == 2);
        await row.SettleAsync();

        Assert.Equal(["SetDpi 1600,1600", "SetDpi 3200,3200"], driver.Setters); // 2400 was never the last value shown: not written
        Assert.Equal("3200", row.DpiText);
        Assert.Equal(3200, row.Dpi!.X);
    }

    [Fact]
    public async Task LettingGoOfAControlThatShowsWhatTheDeviceHasWritesNothing_ASwatchIsAReleaseOfItsColor()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();

        foreach (var command in new[] { row.ApplyDpiCommand, row.ApplySleepCommand, row.ApplyLowCommand, row.ApplyBrightnessCommand, row.ApplyColorCommand, row.ApplySwitchesCommand })
            await Run(command);                     // Tab through the boxes: focus leaves each one
        row.Picker.PresetCommand.Execute("#00FF00"); // the color the light already has
        await WaitUntil(() => row.ApplyColorCommand.CanExecute(null));
        await row.SettleAsync();
        Assert.Empty(driver.Setters);
        Assert.Null(row.Result);                    // and nothing to say

        row.Picker.PresetCommand.Execute("#FF0000");
        await WaitUntil(() => driver.Setters.Count == 1);
        await row.SettleAsync();
        Assert.Equal([$"SetLighting Static,{0xFF0000}"], driver.Setters);
        Assert.Equal("#FF0000", row.ColorText);
    }

    [Fact]
    public async Task AReadWritesNothing_AndLeavesAlonesWhatIsBeingTyped_ItsReleaseThenWritesIt()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        row.DpiText = "1600";                       // typed, not let go yet

        await row.ReadAsync();                      // the page's refresh
        var info = row.Info.Rows;
        await row.ReadBatteryAsync();               // and the battery's own, every minute
        Assert.Same(info, row.Info.Rows);           // which builds nothing again (a vendor row being chosen in would lose its choice)
        Assert.Empty(driver.Setters);
        Assert.Equal("1600", row.DpiText);
        Assert.Equal(800, row.Dpi!.X);              // the device still has its own

        await Run(row.ApplyDpiCommand);
        Assert.Equal(["SetDpi 1600,1600"], driver.Setters);
    }

    /// <summary>An Attack Shark X11 on its receiver answered in memory with the bytes a real one gave (2026-11-22), through the real
    /// driver: a write is stored, acknowledged and read back.</summary>
    sealed class X11Sim : IHidTransport
    {
        static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));
        readonly Dictionary<byte, byte[]> _reports = new()
        {
            [0x0B] = Hex("0B 08 01 07 00 00 00 00"),
            [0x06] = Hex("06 09 01 01 FE 00 00 00 00"),
            [0x05] = Hex("05 0F 01 10 03 A8 CE 00 B9 01 03 02 46 00 00"),
            [0x04] = Hex("04 38 01 00 00 3F 20 20 12 1C 38 4B 75 81 00 00 00 00 00 00 00 01 00 00 01 FF 00 00 00 FF 00 00 00 FF FF FF 00 00 FF FF FF 00 FF FF 40 00 FF FF FF 02 0F 5D 00 00 00 00"),
            [0x08] = Hex("08 3B 01 02 00 00 03 00 00 04 00 00 01 00 00 01 00 00 0D 00 00 06 00 00 05 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 01 00 00 09 00 00 0A 00 00 00 3E"),
        };
        readonly Queue<byte[]> _events = new();
        byte? _requested;
        HidCollection _c = null!;
        public readonly List<byte> Written = new();

        public static HidDevice Device()
        {
            HidCollection C(string hw, ushort page, ushort usage, int input, int output, int feature) =>
                new($@"\\?\hid#vid_1d57&pid_fa60&{hw}#9&fa60{hw.Length:x2}&0&0000#{{4d1e55b2-f16f-11cf-88cb-001111000030}}", 0x1D57, 0xFA60, 0x1111,
                    page, usage, input, output, feature, "2.4G Wireless Device", new Guid("00001d57-fa60-0000-0000-000000000000"), false);
            return Assert.Single(HidDevices.Group(new[]
            {
                C("mi_00", 0x01, 0x06, 9, 2, 0), C("mi_01", 0x01, 0x02, 8, 0, 0), C("mi_02&col01", 0x01, 0x80, 2, 0, 0), C("mi_02&col02", 0x0C, 0x01, 3, 0, 0),
                C("mi_02&col03", 0x0A, 0x00, 5, 0, 0), C("mi_02&col04", 0x0B, 0x00, 0, 0, 134), C("mi_03", 0x01, 0x06, 15, 0, 0),
            }));
        }

        public IHidTransport Open(HidCollection c) { _c = c; return this; }
        public HidCollection Collection => _c;
        public void SetFeature(byte id, ReadOnlySpan<byte> p) => throw new NotSupportedException();
        public byte[] GetFeature(byte id) => throw new NotSupportedException();
        public void SetFeature(byte id, ReadOnlySpan<byte> p, int length)
        {
            lock (Written)
            {
                if (id == AttackSharkCodec.ReadRequest) { _requested = p[0]; return; }
                Written.Add(id);
                _reports[id] = HidBuffer.Build(id, p, length);
                _events.Enqueue(new byte[] { 0x03, 0x55, 0x50, 0x00, id });
            }
        }
        public byte[] GetFeature(byte id, int length)
        {
            lock (Written)
            {
                if (id == AttackSharkCodec.ReadRequest) return new byte[] { 0xA0, (byte)(_requested is null ? 0 : 1), 0, 0, 0, 0, 0, 0 };
                _requested = null;
                return _reports[id][..length];
            }
        }
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) => throw new NotSupportedException();
        public byte[]? Read(int t = 500) { lock (Written) return _events.TryDequeue(out var e) ? e : new byte[] { 0x03, 0x55, 0x40, 0x01, 0x46 }; }
        public byte[] GetInputReport(byte id) => throw new NotSupportedException();
        public void FlushQueue() { lock (Written) _events.Clear(); }
        public void Dispose() { }
    }

    [Fact]
    public async Task AStagesColorIsChosenByItsSwatch_ItsReleaseWritesThatStageAsShown_AWrongNumberGoesBackToTheStagesColor()
    {
        var (opener, delay) = (PeripheralDriver.Opener, PeripheralDriver.Delay);
        var x11 = new X11Sim();
        PeripheralDriver.Delay = _ => { };
        PeripheralDriver.Opener = (c, _) => x11.Open(c);
        try
        {
            var device = X11Sim.Device();
            var row = new PeripheralRowViewModel(device, PeripheralRegistry.Claim(device));
            await row.ReadAsync();
            var shark = Assert.IsType<AttackSharkDriver>(row.Driver);
            var read = shark.Extras!.StageColors.ToArray();
            var p = row.SharkPicker;
            Assert.True(row.SharkStages[0].IsPicked);                          // stage 1 until another is chosen
            Assert.Equal($"#{read[0]:X6}", p.HexText);

            row.SharkStageCommand.Execute(2);                                  // its swatch
            Assert.Equal((false, true), (row.SharkStages[0].IsPicked, row.SharkStages[1].IsPicked));
            Assert.Equal(($"#{read[1]:X6}", Txt.SharkStageColor(2)), (p.HexText, row.SharkStageColorLabel));
            p.ReleaseCommand.Execute(null);                                    // letting go of the color the stage has writes nothing
            await row.SettleAsync();
            Assert.Empty(x11.Written);

            p.ModeIndex = 0;
            p.Field1 = "18"; p.Field2 = "52"; p.Field3 = "86";                 // typed as numbers: #123456
            Assert.Equal("#123456", row.SharkStages[1].ColorText);
            Assert.Empty(x11.Written);                                         // nothing while typing
            p.ReleaseCommand.Execute(null);
            await WaitUntil(() => x11.Written.Count > 0);
            await row.SettleAsync();
            var after = shark.Extras!.StageColors;                             // read back from the mouse
            Assert.Equal(0x123456, after[1]);                                  // exactly the color shown
            Assert.Equal(read.Where((_, i) => i != 1), after.Where((_, i) => i != 1)); // the other stages as they were
            Assert.Same(p, row.SharkPicker);                                   // the read-back built the stage rows again, not the picker
            Assert.Equal(("#123456", true), (p.HexText, row.SharkStages[1].IsPicked));

            var writes = x11.Written.Count;
            p.HexText = "#00FF00";                                             // typed, not let go
            p.Field1 = "300";                                                  // red past 255
            p.ReleaseCommand.Execute(null);
            await row.SettleAsync();
            Assert.Equal(writes, x11.Written.Count);
            Assert.Contains(Txt.PeripheralColorNumberInvalid, p.Error);
            Assert.Equal(("#123456", "18"), (row.SharkStages[1].ColorText, p.Field1)); // back to the stage's color on the mouse, not the typed one

            row.SharkStageCommand.Execute(9);                                  // no such stage: nothing changes
            Assert.True(row.SharkStages[1].IsPicked);
        }
        finally { (PeripheralDriver.Opener, PeripheralDriver.Delay) = (opener, delay); }
    }

    [Fact]
    public async Task APickerOnAFormOnlyEditsItsBox_AWrongNumberGoesBackToTheBoxsColor_NothingIsWritten()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();
        foreach (var (picker, box) in new (ColorPicker, Func<string?>)[] { (row.PaintPicker, () => row.PaintText), (row.GmPicker, () => row.GmColorText) })
        {
            picker.ModeIndex = 0;
            picker.HexText = "#102030";
            Assert.Equal("#102030", box());
            picker.Field2 = "255";                                             // green, typed
            Assert.Equal("#10FF30", box());
            picker.ReleaseCommand.Execute(null);                               // the form writes on its own button
            Assert.Null(picker.Error);
            foreach (var keystroke in new[] { "9", "99", "999" }) picker.Field1 = keystroke; // typed key by key: 9 and 99 change the box first
            Assert.Equal("#63FF30", box());
            picker.ReleaseCommand.Execute(null);
            Assert.Contains(Txt.PeripheralColorNumberInvalid, picker.Error);
            Assert.Equal(("#10FF30", "16"), (box(), picker.Field1));           // the color the box had before the number, not 99's
            picker.ModeIndex = 1;
            foreach (var keystroke in new[] { "3", "36", "361" }) picker.Field1 = keystroke; // hue past 360, through 3 and 36
            picker.ReleaseCommand.Execute(null);
            Assert.Equal("#10FF30", box());
            picker.ModeIndex = 0;
            foreach (var keystroke in new[] { "2", "25" }) picker.Field1 = keystroke; // a right number let go is the box's color from then on
            picker.ReleaseCommand.Execute(null);
            picker.Field1 = "256";
            picker.ReleaseCommand.Execute(null);
            Assert.Equal("#19FF30", box());
            picker.PresetCommand.Execute("#0050FF");
            Assert.Equal("#0050FF", box());
            Assert.Null(picker.Error);
        }
        await row.SettleAsync();
        Assert.Empty(driver.Setters);
    }

    [Fact]
    public void ARowOfItsOwnKnowsWhetherItShowsWhatTheDeviceHas_AndGoesBackToIt()
    {
        var stage = new SharkStageViewModel(1, 800, 0xFF0000, _ => Task.CompletedTask);
        Assert.True(stage.Unchanged);                                        // as read: letting go of it writes nothing
        stage.ColorText = "#00FF00";
        Assert.False(stage.Unchanged);
        stage.Back();                                                        // a write the mouse refused
        Assert.Equal(("800", "#FF0000", true), (stage.DpiText, stage.ColorText, stage.Unchanged));

        var button = new SharkButtonViewModel(6, "Front", new ButtonAction(0x06, 0, 0), _ => Task.CompletedTask);
        var read = button.Function;
        Assert.True(button.Unchanged);
        button.Function = AttackSharkButtons.Functions.First(f => f != read);
        Assert.False(button.Unchanged);
        button.Function = AttackSharkButtons.KeyFunction;                    // "Key" with no key yet: nothing to write until its key is chosen
        Assert.Equal((true, (UsageOption?)null), (button.IsKey, button.Key));
        button.Back();
        Assert.Equal((read, true), (button.Function, button.Unchanged));

        var sabre = new SabreButtonViewModel(1, "Left button", SabreAction.Left, _ => Task.CompletedTask);
        Assert.True(sabre.Unchanged);
        sabre.Function = SabreButtons.Choices.First(f => f.Action == SabreAction.Middle);
        Assert.False(sabre.Unchanged);
        sabre.Back();
        Assert.Equal((SabreAction.Left, true), (sabre.Function!.Action, sabre.Unchanged));
    }

    // ---------- the row: the tabs over its cards ----------

    static System.Windows.Controls.ListBox ListOf(object source, string items, string selected)
    {
        var list = new System.Windows.Controls.ListBox { DataContext = source };
        list.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(items));
        list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new System.Windows.Data.Binding(selected) { Mode = System.Windows.Data.BindingMode.TwoWay });
        return list;
    }

    [Fact]
    public void TheTabsAreWhatTheDeviceHas_DetailsLast_ACardShowsOnItsTab_ATabThatLeavesFallsBackToTheFirst_ARealListShowsTheChosenTab() => AudioPageTests.OnStaAsync(async () =>
    {
        var (row, driver) = NewRow();
        var list = ListOf(row, nameof(row.Tabs), nameof(row.SelectedTab));
        Assert.Equal([Txt.Details], row.Tabs.Select(t => t.Title));         // before the first read: what the enumeration gave
        Assert.True(row.ShowsDetails);
        Assert.Same(row.SelectedTab, list.SelectedItem);

        await row.ReadAsync();
        Assert.Equal([Txt.PeripheralPerformance, Txt.PeripheralLighting, Txt.Details], row.Tabs.Select(t => t.Title));
        Assert.Equal(Txt.PeripheralPerformance, row.SelectedTab!.Title);    // no tab chosen yet: the first one
        Assert.Same(row.SelectedTab, list.SelectedItem);
        Assert.Equal((true, true, false, false, false), (row.ShowsPerformance, row.ShowsPower, row.ShowsLighting, row.ShowsDetails, row.ShowsTest));
        Assert.True(row.CanGamemode);
        Assert.True(row.ShowsGamemode);                                      // the gamemode profile is under a tab of settings

        list.SelectedItem = row.Tabs[1];                                     // Lighting, chosen on the list
        Assert.Equal((false, false, true, false, true), (row.ShowsPerformance, row.ShowsPower, row.ShowsLighting, row.ShowsDetails, row.ShowsGamemode));
        await row.ReadAsync();                                               // a new read keeps the tab
        Assert.Equal(Txt.PeripheralLighting, row.SelectedTab!.Title);
        Assert.Same(row.SelectedTab, list.SelectedItem);

        list.SelectedItem = row.Tabs[2];                                     // Details: no settings, so no gamemode profile under it
        Assert.Equal((true, false, false, false), (row.ShowsDetails, row.ShowsGamemode, row.ShowsPerformance, row.ShowsLighting));
        list.SelectedItem = row.Tabs[1];

        driver.Current = driver.Current with { Lighting = null, Brightness = null };   // the light is gone on the next read: so is its tab
        await row.ReadAsync();
        Assert.Equal([Txt.PeripheralPerformance, Txt.Details], row.Tabs.Select(t => t.Title));
        Assert.Equal(Txt.PeripheralPerformance, row.SelectedTab!.Title);
        Assert.Same(row.SelectedTab, list.SelectedItem);
        Assert.True(row.ShowsPerformance);

        driver.Current = new PeripheralState { Battery = new PeripheralBattery(55, false) };   // a battery and nothing else: the first tab is Battery
        await row.ReadAsync();
        Assert.Equal([Txt.PeripheralBatteryLabel, Txt.Details], row.Tabs.Select(t => t.Title));
        Assert.Equal((false, true), (row.ShowsPerformance, row.ShowsPower));
        Assert.Same(row.SelectedTab, list.SelectedItem);
    });

    [Fact]
    public async Task AKeyboardsLightComesFirst_AControllerHasATestTab_TheLinksOpenTheirPages_TheTileSaysTheBattery_TheStateIsOverTheCards()
    {
        var (keyboard, keys) = NewRow();
        keys.As = PeripheralKind.Keyboard;
        await keyboard.ReadAsync();
        Assert.Equal([Txt.PeripheralLighting, Txt.PeripheralPerformance, Txt.Details], keyboard.Tabs.Select(t => t.Title));
        Assert.True(keyboard.ShowsLighting);

        var pad = new PeripheralRowViewModel(Device("pad", 9, "Pad", page: 0x01, usage: 0x05), null);   // no driver: its test is Latency's all the same
        Assert.Equal([Txt.PeripheralTestTab, Txt.Details], pad.Tabs.Select(t => t.Title));
        Assert.Equal((true, false, false), (pad.ShowsTest, pad.ShowsDetails, pad.ShowsGamemode));
        Assert.False(pad.IsHeadset);

        var (audio, latency) = (PeripheralRowViewModel.OpenAudio, SlowPageViewModel.OpenLatency);
        var opened = new List<string>();
        try
        {
            PeripheralRowViewModel.OpenAudio = () => opened.Add("audio");
            SlowPageViewModel.OpenLatency = () => opened.Add("latency");
            pad.OpenLatencyCommand.Execute(null);
            keyboard.OpenAudioCommand.Execute(null);
            Assert.Equal(["latency", "audio"], opened);
        }
        finally { (PeripheralRowViewModel.OpenAudio, SlowPageViewModel.OpenLatency) = (audio, latency); }

        var (mouse, driver) = NewRow();
        Assert.Equal(Txt.HidIds(0x1234, 1), mouse.TileSub);                  // nothing read yet: VID:PID tells two alike apart
        await mouse.ReadAsync();
        Assert.Equal(mouse.BatteryText, mouse.TileSub);
        Assert.Null(mouse.HeadNote);
        driver.Current = driver.Current with { Battery = new PeripheralBattery(null, null, Asleep: true) };
        await mouse.ReadAsync();
        Assert.Equal(Txt.PeripheralAsleepNote, mouse.HeadNote);              // a state: said over the cards

        var untested = NewRow(tested: false).Row;
        Assert.Equal((Txt.PeripheralUntestedNote, null, true), (untested.Note, untested.HeadNote, untested.IsUntested));   // the picture's tag says it
        var other = new PeripheralRowViewModel(Device("x", 7, "Gadget"), null);
        Assert.Equal((Txt.PeripheralNotSupportedNote, null), (other.Note, other.HeadNote));                               // Details says it
        Assert.Equal("Gadget", other.ToString());                            // UI Automation names the tile with this
    }

    // ---------- the page: tiles on top, the devices without support once asked for ----------

    [Fact]
    public void TheTilesAreTheSupportedDevices_TheOthersOnceAskedFor_ARealListKeepsTheChosenTileShown_ANewReadKeepsTheDeviceAndItsTab() => AudioPageTests.OnStaAsync(async () =>
    {
        Install(new Bench().Add("u", 3, "Zeta gadget", supported: false).Add("b", 2, "Mouse B").Add("a", 1, "Mouse A"));
        var page = new PeripheralsPageViewModel();
        var list = ListOf(page, nameof(page.Tiles), nameof(page.SelectedDevice));

        await page.RefreshAsync();
        Assert.Equal(["Mouse A", "Mouse B"], page.Tiles.Select(r => r.Name));
        Assert.Equal((true, false, Txt.PeripheralsOthers(1)), (page.HasOthers, page.ShowOthers, page.OthersText));
        Assert.Same(page.Selected, list.SelectedItem);
        var tiles = page.Tiles;
        list.SelectedItem = page.Tiles[1];                                   // a choice on the list
        Assert.Equal("Mouse B", page.Selected!.Name);
        Assert.Same(tiles, page.Tiles);                                      // the same tiles stay the same list (the tile with the focus keeps it)

        page.Selected.SelectedTab = page.Selected.Tabs[1];                   // Lighting
        await page.RefreshAsync();                                           // new rows for the same devices: the same device, on the tab it was on
        Assert.NotSame(tiles, page.Tiles);
        Assert.Equal(("Mouse B", Txt.PeripheralLighting), (page.Selected!.Name, page.Selected.SelectedTab!.Title));
        Assert.Same(page.Selected, list.SelectedItem);

        page.OthersCommand.Execute(null);                                    // the others are tiles now
        Assert.Equal(["Mouse A", "Mouse B", "Zeta gadget"], page.Tiles.Select(r => r.Name));
        Assert.True(page.ShowOthers);
        Assert.Same(page.Selected, list.SelectedItem);                       // the list took new tiles and still shows the chosen one
        list.SelectedItem = page.Tiles[2];
        Assert.Equal("Zeta gadget", page.Selected!.Name);

        page.OthersCommand.Execute(null);                                    // hidden again: the chosen tile is leaving, so the first device is chosen
        Assert.Equal(["Mouse A", "Mouse B"], page.Tiles.Select(r => r.Name));
        Assert.Equal(("Mouse A", false), (page.Selected!.Name, page.ShowOthers));
        Assert.Same(page.Selected, list.SelectedItem);

        Assert.Null(page.Drawer);                                            // Lighting sync opens in the window's drawer, and closes
        page.SyncCommand.Execute(null);
        Assert.Same(page, Assert.IsType<PeripheralsSyncDrawer>(page.Drawer).Page);
        page.SyncCommand.Execute(null);
        Assert.Null(page.Drawer);

        Install(new Bench().Add("u", 3, "Zeta gadget", supported: false));   // nothing with support: the others are all there is
        await page.RefreshAsync();
        Assert.Equal((false, true), (page.HasOthers, page.ShowOthers));
        Assert.Equal(["Zeta gadget"], page.Tiles.Select(r => r.Name));
        Assert.Same(page.Selected, list.SelectedItem);
    });

    // ---------- the row: gamemode and the tray need administrator and write the engine's files ----------

    [Fact]
    public async Task WithoutAdministratorTheGamemodeProfileIsNotSavedAndNoFileIsWritten()
    {
        var (row, _) = NewRow();
        await row.ReadAsync();
        row.GmWinLockCommand.Execute("on");

        row.GamemodeCommand.Execute(null);
        row.GamemodeClearCommand.Execute(null);
        row.DockBatteryOnCommand.Execute(null);
        row.ShowInTray = false;
        row.ShowOnBar = false;

        // Each of the five actions refused on its own, with the reason, before anything was written.
        Assert.False(Directory.Exists(Path.Combine(AppPaths.TheKosRoot, "Governor")));
        Assert.Equal(5, Toasted().Count);
        Assert.All(Toasted(), t => { Assert.Equal(ToastKind.Error, t.Kind); Assert.Contains(Txt.GpuGamemodeNeedsAdmin, t.Message); });
    }

    [Fact]
    public async Task TheTrayAndKosBarSwitches_EachKeepTheirOwnList()
    {
        var (load, saveOptions) = (PeripheralRowViewModel.LoadOptions, PeripheralRowViewModel.SaveOptions);
        try
        {
            var options = new GamemodePeripheral();
            PeripheralRowViewModel.IsAdmin = () => true;
            PeripheralRowViewModel.LoadOptions = () => options;
            PeripheralRowViewModel.SaveOptions = c => options = c;
            var (row, _) = NewRow();
            await row.ReadAsync();
            Assert.True(row.ShowOnBar && row.ShowInTray);

            row.ShowOnBar = false;
            Assert.Equal((1, 0), (options.BarHidden.Count, options.TrayHidden.Count));
            row.ShowInTray = false;
            row.ShowOnBar = true;
            Assert.Equal((0, 1), (options.BarHidden.Count, options.TrayHidden.Count));
            Assert.Equal((true, false), (row.ShowOnBar, row.ShowInTray));
        }
        finally { (PeripheralRowViewModel.LoadOptions, PeripheralRowViewModel.SaveOptions) = (load, saveOptions); }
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
        page.SyncPicker.PresetCommand.Execute("#00E5FF");                // through the picker, which edits the box only
        Assert.Equal("#00E5FF", page.SyncColorText);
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
        Assert.All(page.SyncRows, r => Assert.Equal("good", r.ResultKind)); // a device's own error would be on its line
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
    // ---------- ASUS Aura: one controller, one row per channel of its table ----------

    [Fact]
    public void AnAuraControllerIsOneRowPerChannel_TheLightingIsTheLastKosSet_NeverClaimedAsRead() => AudioPageTests.OnStaAsync(async () =>
    {
        KosToolbox.Core.Peripherals.Asus.AuraDriver.LastSetPath = Path.Combine(_dir, "aura.json");
        var col = new HidCollection(@"\?\hid#vid_0b05&pid_18f3&mi_02#7&2&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x0B05, 0x18F3, 0x0100, 0xFF72, 0x00A1, 65, 65, 0, "AURA LED Controller", null, false);
        var board = new HidDevice("aura", new[] { col });
        var table = new byte[60];
        table[0x02] = 1; table[0x1B] = 5; table[0x1D] = 2;               // the friend's board: 1 ARGB header, 5 mainboard LEDs, 2 of them 12 V headers
        PeripheralsPageViewModel.Source = () => [board];
        PeripheralsPageViewModel.Claim = _ => null;
        PeripheralsPageViewModel.Channels = d => KosToolbox.Core.Peripherals.Asus.AuraDriver.Layout(d, col, "AULA3-6K75-0222", new KosToolbox.Core.Peripherals.Asus.AuraTable(table));
        var page = new PeripheralsPageViewModel();
        Assert.Contains(Txt.PeripheralsAuraScope, page.Subtitle);              // what isn't supported (SMBus, other hubs), with or without a controller
        await page.RefreshAsync();
        Assert.Equal(["ASUS Aura · ARGB header 1", "ASUS Aura · Motherboard"], page.Tiles.Select(r => r.Name));
        var row = page.Tiles[1];
        Assert.Equal((Txt.PeripheralAuraNote(true), Txt.PeripheralNotSetByKos), (row.HeadNote, row.LedText));
        Assert.Equal(Txt.PeripheralAuraNote(false), page.Tiles[0].HeadNote);  // the ARGB header says its own
        Assert.Equal(["Off", "Static", "Breathing", "Spectrum"], row.Effects.Select(e => e.Key));
        Assert.DoesNotContain(row.Effects, e => e.IsSelected);              // nothing read, nothing selected
        Assert.Equal(("", "", "", ""), (row.ColorText ?? "", row.Picker.Field1, row.Picker.Field2, row.Picker.Field3)); // no color: all empty, none 0
        Assert.Null(row.Picker.Swatch);
        await Run(row.ApplyColorCommand);                                   // a release on it writes and says nothing
        Assert.True(string.IsNullOrEmpty(row.Result));
        File.WriteAllText(KosToolbox.Core.Peripherals.Asus.AuraDriver.LastSetPath, """{ "AULA3-6K75-0222#0#0": { "Effect": 1, "Color": 16711680 } }""");
        await row.ReadAsync();
        Assert.Equal(Txt.PeripheralLastSetByKos("Static · #FF0000"), row.LedText);
        Assert.Equal(("#FF0000", "255", "0", "0"), (row.ColorText, row.Picker.Field1, row.Picker.Field2, row.Picker.Field3));

        PeripheralsPageViewModel.Channels = _ => [];                           // the controller didn't answer: listed without support, saying why
        await page.RefreshAsync();
        Assert.Equal(Txt.PeripheralAuraNotRead, Assert.Single(page.Unsupported).Note);
    });

    // ---------- AJAZZ AK820: the light goes out whole and can't be read back ----------

    sealed class Ak820Board(HidCollection c, List<byte[]> written) : IHidTransport
    {
        public HidCollection Collection { get; } = c;
        public byte[] GetFeature(byte reportId) => new byte[] { reportId, 1, 0x16, 0, 0, 0, 0, 0 };
        public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = 500) => written.Add(HidBuffer.Build(reportId, payload, Collection.OutputLength));
        public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => throw new NotSupportedException();
        public byte[]? Read(int timeoutMs = 500) => throw new NotSupportedException();
        public byte[] GetInputReport(byte reportId) => throw new NotSupportedException();
        public void FlushQueue() => throw new NotSupportedException();
    }

    [Fact]
    public async Task TheAk820LightNeedsAnEffectFirst_ThenEachControlSendsTheWholeLight_AndNeverSaysItWasReadBack()
    {
        var written = new List<byte[]>();
        var opener = PeripheralDriver.Opener;
        PeripheralDriver.Opener = (c, _) => new Ak820Board(c, written);
        try
        {
            var device = new HidDevice("ak820", [new HidCollection(@"\\?\hid#vid_1a2c&pid_6e81&mi_01&col07#7&2&0&0006#{4d1e55b2-f16f-11cf-88cb-001111000030}",
                0x1A2C, 0x6E81, 0x0008, 0xFF01, 0x0001, 0, 8, 8, "AK820", null, false)]);
            var row = new PeripheralRowViewModel(device, PeripheralRegistry.Claim(device));
            await row.ReadAsync();
            Assert.Equal([Txt.PeripheralLighting, Txt.Details], row.Tabs.Select(t => t.Title));
            Assert.Equal((true, -1, false, false), (row.AkNotSet, row.AkMode, row.CanAkBrightness, row.CanAkSpeed));
            Assert.Equal((Txt.Ak820Note, false), (row.HeadNote, row.CanGamemode));
            await Run(row.AkModeCommand);                                       // let go with nothing chosen
            await Run(row.AkBrightnessCommand, "2");                            // no effect known: a brightness alone would change it
            Assert.Empty(written);

            row.AkMode = 1;                                                     // Breathing (3)
            await Run(row.AkModeCommand);
            Assert.Equal(Txt.Ak820Sent(Txt.PeripheralEffect), row.Result);      // the whole line: nothing says it changed
            Assert.Equal("warn", row.ResultKind);
            Assert.Equal((false, 1, true, true), (row.AkNotSet, row.AkMode, row.CanAkBrightness, row.CanAkSpeed));
            await Run(row.AkModeCommand);                                       // the same effect let go again
            await Run(row.AkBrightnessCommand, "2");
            await Run(row.AkBrightnessCommand, "2");
            await Run(row.AkSpeedCommand, "5");
            row.AkMode = 0;                                                     // Static has no speed
            await Run(row.AkModeCommand);
            Assert.False(row.CanAkSpeed);
            Assert.Equal(["07FFFF0204020000", "07FFFF0202020000", "07FFFF0202040000", "07FFFF0002040000"], written.Select(Convert.ToHexString));
            Assert.Equal(["2"], row.AkBrightnesses.Where(o => o.IsSelected).Select(o => o.Key));
        }
        finally { PeripheralDriver.Opener = opener; }
    }

    [Fact]
    public async Task ThePickerFollowsTheColorBox_ItsMarksAndNumbersRewriteIt_OnlyAReleaseWritesTheRgbShown()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();                                              // the device's color: #00FF00
        var p = row.Picker;
        Assert.Equal((120d, 1d, 100d), (p.Hue, p.Saturation, p.Value));
        Assert.Equal(("0", "255", "0"), (p.Field1, p.Field2, p.Field3));
        Assert.Equal((Txt.PeripheralRed, Txt.PeripheralGreen, Txt.PeripheralBlue), (p.Label1, p.Label2, p.Label3));
        row.ColorText = "#123456";                                          // typed in the hex box (or a preset)
        Assert.Equal(("18", "52", "86"), (p.Field1, p.Field2, p.Field3));
        p.Hue = 0;                                                          // a drag on the square and the value bar
        p.Saturation = 1;
        p.Value = 100;
        Assert.Equal("#FF0000", row.ColorText);
        Assert.Equal(("255", "0", "0"), (p.Field1, p.Field2, p.Field3));
        p.Field2 = "128";                                                   // a number typed: the color follows at once
        p.Field3 = "64";
        Assert.Equal("#FF8040", row.ColorText);
        Assert.Equal(System.Windows.Media.Color.FromRgb(0xFF, 0x80, 0x40), ((System.Windows.Media.SolidColorBrush)p.Swatch).Color);
        Assert.Equal(System.Windows.Media.Color.FromRgb(0xFF, 0x80, 0x40), ((System.Windows.Media.SolidColorBrush)p.Full).Color); // at full value already
        Assert.Empty(driver.Setters);                                       // choosing writes nothing
        await Run(row.ApplyColorCommand);                                   // a release
        Assert.Equal(["SetLighting Static," + 0xFF8040], driver.Setters);   // exactly the RGB the swatch showed
    }

    [Fact]
    public async Task WithNoColorYetTheBoxNumbersAndSwatchAreAllEmpty_AReleaseWritesNothing_ANumberStartsAColor()
    {
        var (row, driver) = NewRow();                                       // nothing read yet: no color (as a board KOS hasn't set)
        var p = row.Picker;
        Assert.Equal(("", "", "", ""), (row.ColorText ?? "", p.Field1, p.Field2, p.Field3));
        Assert.Null(p.Swatch);
        Assert.False(p.Invalid);
        await Run(row.ApplyColorCommand);                                   // a release (Tab's key up, a click): nothing to write
        Assert.Empty(driver.Setters);
        p.ModeIndex = 1;
        Assert.Equal(("", "", ""), (p.Field1, p.Field2, p.Field3));
        p.ModeIndex = 0;
        p.Field1 = "255";                                                   // a number typed starts from black
        Assert.Equal("#FF0000", row.ColorText);
        Assert.Equal(("255", "0", "0"), (p.Field1, p.Field2, p.Field3));    // the other boxes fill in
        Assert.False(p.Invalid);
        p.Hue = 120;
        Assert.Equal(("#00FF00", "0", "255", "0"), (row.ColorText, p.Field1, p.Field2, p.Field3));
    }

    [Fact]
    public void HsvNumbersShowTheMarks_SwitchingTheModelNeverChangesTheColor_AGreyOrBlackKeepsItsHue()
    {
        var (row, _) = NewRow();
        row.ColorText = "#6699CC";
        var p = row.Picker;
        p.ModeIndex = 1;
        Assert.Equal((Txt.PeripheralHue, Txt.PeripheralSaturation, Txt.PeripheralValue), (p.Label1, p.Label2, p.Label3));
        Assert.Equal(("210", "50", "80"), (p.Field1, p.Field2, p.Field3));
        Assert.Equal("#6699CC", row.ColorText);                             // only the numbers changed
        p.Field2 = "0";                                                     // a grey
        Assert.Equal("#CCCCCC", row.ColorText);
        Assert.Equal(("210", "0", "80"), (p.Field1, p.Field2, p.Field3));
        p.Field2 = "50";
        Assert.Equal("#6699CC", row.ColorText);                             // its hue came back with it
        p.Value = 0;
        Assert.Equal(("#000000", "210", "50", "0"), (row.ColorText, p.Field1, p.Field2, p.Field3));
        p.Value = 80;
        Assert.Equal("#6699CC", row.ColorText);                             // black kept the hue and the saturation
        row.ColorText = "#808080";                                          // a grey typed: the hue mark stays put
        Assert.Equal((210d, 0d), (p.Hue, p.Saturation));
        p.ModeIndex = 0;
        Assert.Equal(("128", "128", "128", "#808080"), (p.Field1, p.Field2, p.Field3, row.ColorText));
    }

    [Fact]
    public async Task AWrongNumberIsSaidAndTakenBack_AWrongHexIsSaid_NeitherWrites()
    {
        var (row, driver) = NewRow();
        await row.ReadAsync();                                              // #00FF00
        var p = row.Picker;
        foreach (var wrong in new[] { "256", "-1", "1.5", "abc", "", " " })
        {
            p.Field1 = wrong;
            Assert.Equal("#00FF00", row.ColorText);                         // the color doesn't move
            p.ReleaseCommand.Execute(null);                                 // let go
            Assert.Empty(driver.Setters);
            Assert.Contains(Txt.PeripheralColorNumberInvalid, p.Error);     // the numbers' own ranges, not the hex box's format, said under the picker
            Assert.Equal("0", p.Field1);                                    // the box shows the color again
        }
        foreach (var keystroke in new[] { "9", "99", "999" }) p.Field1 = keystroke; // typed key by key: 9 and 99 move the color first
        Assert.Equal("#63FF00", row.ColorText);
        p.ReleaseCommand.Execute(null);
        Assert.Empty(driver.Setters);
        Assert.Equal(("#00FF00", "0", "255", "0"), (row.ColorText, p.Field1, p.Field2, p.Field3)); // back to the device's color, not 99's
        p.ModeIndex = 1;
        p.Field1 = "361";                                                   // hue past 360
        p.Field3 = "101";
        Assert.True(p.Invalid);
        p.Field1 = "360";
        p.Field3 = "100";
        Assert.False(p.Invalid);
        Assert.Equal("#FF0000", row.ColorText);                             // 360 is red again
        row.ColorText = "#12";                                              // half typed: the picker shows the device's color meanwhile
        Assert.Equal(("120", "100", "100"), (p.Field1, p.Field2, p.Field3));
        row.ColorText = "#12345G";
        await Run(row.ApplyColorCommand);
        Assert.Contains(Txt.PeripheralColorInvalid, row.Result);
        Assert.Empty(driver.Setters);
    }

    [Fact]
    public void ADeviceWhoseChannelsCantBeReadIsListedAsItself_TheOthersStay() => AudioPageTests.OnStaAsync(async () =>
    {
        var bad = Device("bad", 7, "Odd controller");
        var good = Device("good", 8, "Mouse G");
        PeripheralsPageViewModel.Source = () => [bad, good];
        PeripheralsPageViewModel.Channels = d => d == bad ? throw new InvalidOperationException("odd") : [];
        PeripheralsPageViewModel.Claim = d => d == good ? new FakeDriver(d, model: "Mouse G") : null;
        var page = new PeripheralsPageViewModel();
        await page.RefreshAsync();
        Assert.Null(page.LoadError);
        Assert.Equal(["Mouse G", "Odd controller"], page.Devices.Select(r => r.Name));
    });
}
