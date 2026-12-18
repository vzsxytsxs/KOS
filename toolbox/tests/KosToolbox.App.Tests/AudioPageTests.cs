using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Audio page and a device's settings against a fake set of audio devices (no COM, no Windows audio endpoint is read or changed).
/// The volume's pause timer is never pumped: the tests call <c>OnVolumeRested</c>, which the timer's tick calls.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer, AppPaths for the log): one class at a time
public sealed class AudioPageTests : IDisposable
{
    static readonly AudioFormat F16 = new(44100, 16, 16, 2), F24 = new(48000, 24, 24, 2), F24Hi = new(96000, 24, 24, 2);

    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public AudioPageTests() => Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    public void Dispose() => Toasts.Observer = null;

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- fakes ----------

    sealed class FakeAudio : IAudioService
    {
        readonly object _gate = new();
        readonly List<string> _calls = new();
        public List<string> Calls { get { lock (_gate) return _calls.ToList(); } }
        void Log(string c) { lock (_gate) _calls.Add(c); }
        public void ForgetCalls() { lock (_gate) _calls.Clear(); }

        public List<AudioDevice> Devices { get; } = new()
        {
            new("play-a", "Speakers", AudioFlow.Playback, true, true, 0.5f, false, F24, true, true, false),
            new("play-b", "Headset", AudioFlow.Playback, false, false, 0.3f, false, F16, null, null, null),
            new("rec-a", "Microphone", AudioFlow.Recording, true, true, 0.8f, false, F16, true, false, false),
        };
        public List<AudioFormat> Supported { get; } = new() { F16, F24, F24Hi };
        public bool IgnoreWrites { get; set; }
        public Exception? WriteError { get; set; }
        public Exception? ReadError { get; set; }
        public Exception? ListError { get; set; }
        public Exception? FormatsError { get; set; }
        public ManualResetEventSlim? MuteGate { get; set; }
        public Action? BeforeMute { get; set; }
        public bool FormatsRead => Calls.Any(c => c.StartsWith("formats", StringComparison.Ordinal));

        public AudioDevice Get(string id) { lock (_gate) return Devices.First(d => d.Id == id); }
        void Change(string id, Func<AudioDevice, AudioDevice> f)
        {
            if (WriteError is not null) throw WriteError;
            if (IgnoreWrites) return;
            lock (_gate) { var i = Devices.FindIndex(d => d.Id == id); if (i >= 0) Devices[i] = f(Devices[i]); }
        }

        /// <summary>Set: the next list read takes what is there now, then waits for it (a slow read that ends after a newer one).</summary>
        public ManualResetEventSlim? ListGate { get; set; }

        public List<AudioDevice> List()
        {
            Log("list");
            if (ListError is not null) throw ListError;
            List<AudioDevice> seen;
            lock (_gate) seen = Devices.ToList();
            if (ListGate is { } wait) { ListGate = null; wait.Wait(TimeSpan.FromSeconds(10)); }
            return seen;
        }

        public AudioDevice? Read(string id)
        {
            Log("read " + id);
            if (ReadError is not null) throw ReadError;
            lock (_gate) return Devices.FirstOrDefault(d => d.Id == id);
        }

        public List<AudioFormat> SupportedFormats(string id)
        {
            Log("formats " + id);
            if (FormatsError is not null) throw FormatsError;
            return Supported.ToList();
        }

        public void SetDefault(string id, bool communications)
        {
            Log($"default {id} comms={communications}");
            Change(id, _ => _);
            if (WriteError is not null || IgnoreWrites) return;
            lock (_gate)
            {
                var flow = Devices.First(d => d.Id == id).Flow;
                for (var i = 0; i < Devices.Count; i++)
                    if (Devices[i].Flow == flow)
                        Devices[i] = communications ? Devices[i] with { DefaultCommunications = Devices[i].Id == id } : Devices[i] with { Default = Devices[i].Id == id };
            }
        }

        public void SetVolume(string id, float level) { Log(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"volume {id} {level:0.00}")); Change(id, d => d with { Volume = level }); }

        public void SetMute(string id, bool mute)
        {
            Log($"mute {id} {mute}");
            MuteGate?.Wait(TimeSpan.FromSeconds(10));
            BeforeMute?.Invoke();
            Change(id, d => d with { Muted = mute });
        }

        public void SetFormat(string id, AudioFormat format) { Log($"format {id} {format}"); Change(id, d => d with { Format = format }); }
        public void SetExclusive(string id, bool allow, bool priority) { Log($"exclusive {id} {allow} {priority}"); Change(id, d => d with { ExclusiveAllowed = allow, ExclusivePriority = allow && priority }); }
        public void SetEnhancementsOff(string id, bool off) { Log($"enhancements {id} {off}"); Change(id, d => d with { EnhancementsOff = off }); }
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

    /// <summary>Runs a command and waits until the device's write and read-back are done (the Applied event).</summary>
    static async Task Do(AudioDeviceSettingsViewModel vm, System.Windows.Input.ICommand command)
    {
        var done = false;
        vm.Applied += (_, _) => done = true;
        command.Execute(null);
        await WaitUntil(() => done);
    }

    static (FakeAudio Svc, AudioDeviceSettingsViewModel Vm) NewDevice(string id = "play-a")
    {
        var svc = new FakeAudio();
        return (svc, new AudioDeviceSettingsViewModel(svc.Get(id), svc));
    }

    // ---------- one device ----------

    [Fact]
    public void ANewDeviceShowsWhatItWasGivenAndReadsNothing()
    {
        var (svc, vm) = NewDevice();

        Assert.Empty(svc.Calls);
        Assert.Equal("play-a", vm.Id);
        Assert.Equal("Speakers", vm.Name);
        Assert.Equal(Txt.AudioPlaybackDevice, vm.FlowText);
        Assert.Equal(50, vm.Volume);
        Assert.Equal(Txt.AudioVolumeText(50), vm.VolumeText);
        Assert.True(vm.IsDefault);
        Assert.True(vm.IsCommunications);
        Assert.Equal(Txt.AudioDefaultLine(true, true), vm.DefaultText);
        Assert.True(vm.HasFormat);
        Assert.Equal(new[] { F24 }, vm.Formats); // only the current one until the device is read
        Assert.True(vm.FormatOnly);
        Assert.Equal(F24, vm.ChosenFormat);
        Assert.True(vm.HasExclusive && vm.ExclusiveAllowed && vm.ExclusivePriority);
        Assert.True(vm.HasEnhancements);
        Assert.False(vm.EnhancementsOff);
        Assert.False(vm.MakeDefaultCommand.CanExecute(null));        // already the default
        Assert.False(vm.MakeCommunicationsCommand.CanExecute(null));
        Assert.True(vm.ToggleMuteCommand.CanExecute(null));
        Assert.False(vm.ApplyFormatCommand.CanExecute(null));        // the format shown is the one it has
    }

    [Fact]
    public void ADeviceWithoutExclusiveOrEnhancementsOffersNeither()
    {
        var (_, vm) = NewDevice("play-b");

        Assert.False(vm.HasExclusive);
        Assert.False(vm.ExclusiveAllowed);
        Assert.False(vm.HasEnhancements);
        Assert.False(vm.ToggleExclusiveCommand.CanExecute(null));
        Assert.False(vm.TogglePriorityCommand.CanExecute(null));
        Assert.False(vm.ToggleEnhancementsCommand.CanExecute(null));
        Assert.True(vm.MakeDefaultCommand.CanExecute(null));
        Assert.True(vm.MakeCommunicationsCommand.CanExecute(null));
        Assert.Equal(Txt.AudioRecordingDevice, NewDevice("rec-a").Vm.FlowText);
    }

    [Fact]
    public async Task RefreshReadsTheDeviceAndTheFormatsItTakes()
    {
        var (svc, vm) = NewDevice();

        await vm.RefreshAsync();

        Assert.Equal(new[] { "read play-a", "formats play-a" }, svc.Calls);
        Assert.Equal(new[] { F16, F24, F24Hi }, vm.Formats); // ordered by bit depth then rate
        Assert.False(vm.FormatOnly);
        Assert.Equal(F24, vm.ChosenFormat);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task IfTheFormatsCannotBeReadTheCurrentFormatIsStillOfferedWithoutAnError()
    {
        var (svc, vm) = NewDevice();
        svc.FormatsError = new InvalidOperationException("no formats");

        await vm.RefreshAsync();

        Assert.Equal(new[] { F24 }, vm.Formats);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task ADeviceThatIsNoLongerThereIsMarkedGoneAndItsControlsAreOff()
    {
        var (svc, vm) = NewDevice();
        svc.Devices.RemoveAll(d => d.Id == "play-a");

        await vm.RefreshAsync();

        Assert.True(vm.IsGone);
        Assert.Equal(Txt.AudioGone, vm.Error);
        Assert.False(vm.ToggleMuteCommand.CanExecute(null));
        Assert.False(vm.ToggleEnhancementsCommand.CanExecute(null));
        Assert.False(vm.ToggleExclusiveCommand.CanExecute(null));
    }

    [Fact]
    public async Task AReadThatFailsShowsTheReasonAndOtherExceptionsAreNotSwallowed()
    {
        var (svc, vm) = NewDevice();
        svc.ReadError = new COMException("device invalidated");

        await vm.RefreshAsync();
        Assert.Equal(Txt.AudioReadFailed("device invalidated"), vm.Error);
        Assert.False(vm.IsGone);

        svc.ReadError = new IOException("unrelated");
        await Assert.ThrowsAsync<IOException>(() => vm.RefreshAsync());
    }

    [Fact]
    public async Task MakingTheDeviceTheDefaultWritesReadsBackAndSaysWhatTheDeviceHas()
    {
        var (svc, vm) = NewDevice("play-b");

        await Do(vm, vm.MakeDefaultCommand);

        Assert.Equal(new[] { "default play-b comms=False", "read play-b" }, svc.Calls);
        Assert.True(vm.IsDefault);
        Assert.False(vm.IsCommunications);
        var toast = Assert.Single(Toasted());
        Assert.Equal(Txt.AudioApplied("Headset", Txt.AudioDefaultState(true, false)), toast.Message);
        Assert.Equal(ToastKind.Success, toast.Kind);
        Assert.False(vm.MakeDefaultCommand.CanExecute(null));
        Assert.True(vm.MakeCommunicationsCommand.CanExecute(null));
    }

    [Fact]
    public async Task MakingTheDeviceTheCommunicationsDeviceUsesTheCommunicationsRole()
    {
        var (svc, vm) = NewDevice("play-b");

        await Do(vm, vm.MakeCommunicationsCommand);

        Assert.Contains("default play-b comms=True", svc.Calls);
        Assert.True(vm.IsCommunications);
        Assert.False(vm.IsDefault);
    }

    [Fact]
    public async Task AChangeThatDoesNotTakeIsAWarningNotASuccess()
    {
        var (svc, vm) = NewDevice("play-b");
        svc.IgnoreWrites = true;

        await Do(vm, vm.MakeDefaultCommand);

        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Warning, toast.Kind);
        Assert.Equal(Txt.AudioNotConfirmed("Headset", Txt.AudioMakeDefault, Txt.AudioDefaultState(false, false)), toast.Message);
        Assert.False(vm.IsDefault);
    }

    [Fact]
    public async Task AFailedWriteIsAnErrorToastTheDeviceIsReadAgainAndApplyIsStillRaised()
    {
        var (svc, vm) = NewDevice();
        svc.WriteError = new InvalidOperationException("access denied");

        await Do(vm, vm.ToggleMuteCommand);

        var toast = Assert.Single(Toasted());
        Assert.Equal(ToastKind.Error, toast.Kind);
        Assert.Equal(Txt.AudioFailed("Speakers", Txt.AudioMute, "access denied"), toast.Message);
        Assert.Equal("read play-a", svc.Calls[^1]); // the controls go back to what the device has
        Assert.False(vm.Muted);
    }

    [Fact]
    public async Task AWriteToADeviceThatVanishedMarksItGoneWithAnErrorToast()
    {
        var (svc, vm) = NewDevice();
        svc.Devices.RemoveAll(d => d.Id == "play-a");
        var raisedAll = false;
        vm.PropertyChanged += (_, e) => { if (string.IsNullOrEmpty(e.PropertyName)) raisedAll = true; };

        await Do(vm, vm.ToggleMuteCommand);

        Assert.True(vm.IsGone);
        Assert.True(raisedAll);
        Assert.Equal(Txt.AudioFailed("Speakers", Txt.AudioMute, Txt.AudioGone), Assert.Single(Toasted()).Message);
        Assert.Equal(ToastKind.Error, Toasted()[0].Kind);
    }

    [Fact]
    public async Task MuteTogglesAccordingToWhatTheDeviceHasNow()
    {
        var (svc, vm) = NewDevice();

        await Do(vm, vm.ToggleMuteCommand);
        Assert.True(vm.Muted);
        Assert.Equal(Txt.AudioApplied("Speakers", Txt.AudioMuteState(true)), Toasted()[0].Message);

        await Do(vm, vm.ToggleMuteCommand);
        Assert.False(vm.Muted);
        Assert.Equal(new[] { "mute play-a True", "read play-a", "mute play-a False", "read play-a" }, svc.Calls);
    }

    [Fact]
    public async Task AMuteTheDeviceDoesNotTakeAndTheOtherSettingsThatAreNotConfirmedAreWarnings()
    {
        var (svc, vm) = NewDevice();
        svc.IgnoreWrites = true;

        await Do(vm, vm.ToggleMuteCommand);
        await Do(vm, vm.ToggleEnhancementsCommand);
        await Do(vm, vm.ToggleExclusiveCommand);
        vm.Volume = 70;
        var applied = false;
        vm.Applied += (_, _) => applied = true;
        vm.OnVolumeRested();
        await WaitUntil(() => applied);

        Assert.Equal(4, Toasted().Count(t => t.Kind == ToastKind.Warning));
        Assert.DoesNotContain(Toasted(), t => t.Kind == ToastKind.Success);
        Assert.False(vm.Muted);
    }

    [Fact]
    public async Task AGoodReadAfterAFailedOneClearsTheError()
    {
        var (svc, vm) = NewDevice();
        svc.ReadError = new COMException("busy");
        await vm.RefreshAsync();
        Assert.NotNull(vm.Error);

        svc.ReadError = null;
        await vm.RefreshAsync();

        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task AfterAWriteEveryPropertyIsRaisedAgainSoTheSwitchesShowTheReadBack()
    {
        var (_, vm) = NewDevice();
        var all = false;
        vm.PropertyChanged += (_, e) => { if (string.IsNullOrEmpty(e.PropertyName)) all = true; };

        await Do(vm, vm.ToggleMuteCommand);

        Assert.True(all);
    }

    [Fact]
    public async Task TheSliderOnlyMovesTheNumberAndTheWriteComesWhenItRests()
    {
        var (svc, vm) = NewDevice();

        vm.Volume = 70.4;
        Assert.Equal(70, vm.Volume);
        Assert.Equal(Txt.AudioVolumeText(70), vm.VolumeText);
        Assert.Empty(svc.Calls); // nothing written while it moves

        var applied = false;
        vm.Applied += (_, _) => applied = true;
        vm.OnVolumeRested();
        await WaitUntil(() => applied);

        Assert.Equal(new[] { "volume play-a 0.70", "read play-a" }, svc.Calls);
        Assert.Equal(Txt.AudioApplied("Speakers", Txt.AudioVolumeState(70)), Assert.Single(Toasted()).Message);
        Assert.Equal(70, vm.Volume);
    }

    [Fact]
    public async Task TheSliderIsClampedAndAValueTheDeviceAlreadyHasIsNotWritten()
    {
        var (svc, vm) = NewDevice();

        vm.Volume = 250;
        Assert.Equal(100, vm.Volume);
        vm.Volume = -5;
        Assert.Equal(0, vm.Volume);
        vm.Volume = 50; // what the device has
        vm.OnVolumeRested();
        await Task.Delay(80);

        Assert.Empty(svc.Calls);
        Assert.Empty(Toasted());
    }

    [Fact]
    public async Task AReadWhileTheSliderWaitsKeepsTheValueWaitingToBeWritten()
    {
        var (svc, vm) = NewDevice();
        vm.Volume = 70;

        vm.Update(svc.Get("play-a") with { Volume = 0.9f }); // the list read the device meanwhile

        Assert.Equal(70, vm.Volume);
        var applied = false;
        vm.Applied += (_, _) => applied = true;
        vm.OnVolumeRested();
        await WaitUntil(() => applied); // (the toast of this write must not leak into the next test)
        Assert.Contains("volume play-a 0.70", svc.Calls);
    }

    [Fact]
    public void AReadWithNoPendingSliderValueFollowsTheDevice()
    {
        var (svc, vm) = NewDevice();

        vm.Update(svc.Get("play-a") with { Volume = 0.9f, Muted = true });

        Assert.Equal(90, vm.Volume);
        Assert.True(vm.Muted);
    }

    [Fact]
    public async Task TheFormatIsOnlyWrittenByApplyAndAPickedFormatSurvivesAReadOfTheDevice()
    {
        var (svc, vm) = NewDevice();
        await vm.RefreshAsync();
        svc.ForgetCalls();

        vm.ChosenFormat = null; // a list being swapped sets null: ignored
        Assert.Equal(F24, vm.ChosenFormat);
        vm.ChosenFormat = F24Hi;
        Assert.True(vm.ApplyFormatCommand.CanExecute(null));
        Assert.Empty(svc.Calls);
        vm.Update(svc.Get("play-a") with { Volume = 0.6f }); // another read: the pick stays
        Assert.Equal(F24Hi, vm.ChosenFormat);

        await Do(vm, vm.ApplyFormatCommand);

        Assert.Equal(new[] { $"format play-a {F24Hi}", "read play-a" }, svc.Calls);
        Assert.Equal(F24Hi, vm.ChosenFormat);
        Assert.False(vm.ApplyFormatCommand.CanExecute(null));
        Assert.Equal(Txt.AudioApplied("Speakers", Txt.AudioFormatText(F24Hi)), Assert.Single(Toasted()).Message);
    }

    [Fact]
    public async Task AFormatTheDeviceDoesNotTakeIsAWarningAndThePickStaysToTryAgain()
    {
        var (svc, vm) = NewDevice();
        await vm.RefreshAsync();
        svc.IgnoreWrites = true;
        vm.ChosenFormat = F16;

        await Do(vm, vm.ApplyFormatCommand);

        Assert.Equal(ToastKind.Warning, Assert.Single(Toasted()).Kind);
        Assert.Equal(F16, vm.ChosenFormat);                        // the pick stays in the list (the device did not take it)
        Assert.True(vm.ApplyFormatCommand.CanExecute(null));       // so it can be tried again
        Assert.Equal(F24, svc.Get("play-a").Format);               // the device still has 24 bit
    }

    [Fact]
    public async Task ExclusiveModeAndItsPriorityAreWrittenTogetherAndPriorityNeedsExclusive()
    {
        var (svc, vm) = NewDevice();

        await Do(vm, vm.TogglePriorityCommand); // allowed with priority: priority off
        Assert.Contains("exclusive play-a True False", svc.Calls);
        Assert.True(vm.ExclusiveAllowed);
        Assert.False(vm.ExclusivePriority);

        await Do(vm, vm.ToggleExclusiveCommand); // allowed: turn it off (priority is kept as it was, but stored off)
        Assert.Contains("exclusive play-a False False", svc.Calls);
        Assert.False(vm.ExclusiveAllowed);
        Assert.False(vm.TogglePriorityCommand.CanExecute(null)); // priority needs exclusive mode
        Assert.True(vm.ToggleExclusiveCommand.CanExecute(null));

        await Do(vm, vm.ToggleExclusiveCommand); // allow again: priority comes back as the device had it (off)
        Assert.Contains("exclusive play-a True False", svc.Calls.Skip(4));
        Assert.Equal(Txt.AudioApplied("Speakers", Txt.AudioExclusiveState(true, false)), Toasted()[^1].Message);
    }

    [Fact]
    public async Task EnhancementsAreTurnedOffAndOnAgainByTheSameSwitch()
    {
        var (svc, vm) = NewDevice();

        await Do(vm, vm.ToggleEnhancementsCommand);
        Assert.True(vm.EnhancementsOff);
        Assert.Contains("enhancements play-a True", svc.Calls);
        Assert.Equal(Txt.AudioApplied("Speakers", Txt.AudioEnhancementsState(true)), Toasted()[0].Message);

        await Do(vm, vm.ToggleEnhancementsCommand);
        Assert.False(vm.EnhancementsOff);
        Assert.Contains("enhancements play-a False", svc.Calls);
    }

    [Fact]
    public async Task ChangesRunOneAtATimeInTheOrderTheyCame()
    {
        var (svc, vm) = NewDevice();
        var gate = new ManualResetEventSlim();
        svc.MuteGate = gate;
        var applied = 0;
        vm.Applied += (_, _) => Interlocked.Increment(ref applied);

        vm.ToggleMuteCommand.Execute(null);
        await WaitUntil(() => svc.Calls.Contains("mute play-a True"));
        vm.ToggleEnhancementsCommand.Execute(null); // queued behind the mute
        await Task.Delay(100);
        Assert.DoesNotContain(svc.Calls, c => c.StartsWith("enhancements", StringComparison.Ordinal));

        gate.Set();
        await WaitUntil(() => Volatile.Read(ref applied) == 2);

        Assert.True(svc.Calls.IndexOf("mute play-a True") < svc.Calls.FindIndex(c => c.StartsWith("enhancements", StringComparison.Ordinal)));
        Assert.Equal("read play-a", svc.Calls[svc.Calls.IndexOf("mute play-a True") + 1]); // the read-back of the first comes first
    }

    // ---------- the page ----------

    [Fact]
    public void TheDefaultPageReadsNothingUntilRefreshed()
    {
        var page = new AudioPageViewModel();

        Assert.Equal("audio", page.Key);
        Assert.False(page.IsEmpty);
        Assert.Empty(page.Playback);
    }

    [Fact]
    public async Task TheEqualizerIsATabOfThisPageAndIsReadOnlyOnceItsTabIsOpen()
    {
        var (list, journal, status, load, admin) = (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin);
        var listed = 0;
        try
        {
            // not elevated: the tab reads nothing and offers the restart as administrator
            EqualizerPageViewModel.IsAdmin = () => false;
            EqualizerPageViewModel.ListDevices = () => { listed++; return [new FakeAudio().Devices[0]]; };
            var normal = new AudioPageViewModel(new FakeAudio());
            normal.ShowEqualizer();
            await normal.RefreshAsync();
            Assert.True(normal.Equalizer!.NeedsAdmin);
            Assert.Equal(0, listed);
            Assert.Empty(normal.Equalizer.Devices);

            EqualizerPageViewModel.IsAdmin = () => true;                      // as KOS Engine's tray starts it
            EqualizerPageViewModel.JournalEndpoints = () => [];
            EqualizerPageViewModel.ReadStatus = _ => new EqStatus(EqDeviceState.Off, null, false);
            EqualizerPageViewModel.LoadConfig = () => new EqConfig();
            var page = new AudioPageViewModel(new FakeAudio());
            Assert.Equal([Txt.AudioPlaybackTab, Txt.AudioRecordingTab, Txt.AudioEqualizerTab], page.Tabs.Select(t => t.Title));
            Assert.Same(page.Tabs[0], page.SelectedTab);                     // Playback first
            Assert.False(page.ShowsEqualizer);
            Assert.Null(page.Equalizer);
            await page.RefreshAsync();
            Assert.Equal(0, listed);                                          // a visit of Playback doesn't read the equalizer

            page.ShowEqualizer();                                             // "--equalizer" (KOS Engine's tray)
            Assert.True(page.ShowsEqualizer);
            Assert.Same(page.Tabs[2], page.SelectedTab);
            Assert.Equal(0, listed);                                          // read by the visit, not by the switch
            await page.RefreshAsync();
            Assert.Equal(1, listed);
            var eq = page.Equalizer!;
            Assert.Equal(["Speakers"], eq.PlaybackDevices.Select(d => d.Name));

            page.SelectedTab = page.Tabs[0];                                  // back to Devices: the equalizer stays, its edits too
            Assert.False(page.ShowsEqualizer);
            Assert.Same(eq, page.OpenedEqualizer);
            Assert.Same(eq, page.Equalizer);
        }
        finally { (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin) = (list, journal, status, load, admin); }
    }

    [Fact]
    public async Task EqualizerFromTheCommandLineSelectsTheAudioPageOrReadsItAgainWhenItIsShown()
    {
        var admin = EqualizerPageViewModel.IsAdmin;
        try
        {
            EqualizerPageViewModel.IsAdmin = () => false;                    // the tab then reads nothing
            var home = new CatalogPageViewModel("home", "Home", "", "", []);
            var audio = new AudioPageViewModel(new FakeAudio());
            PageViewModel? selected = null;
            Task? ran = null;

            Assert.False(MainViewModel.OpenEqualizer([home], home, p => selected = p, t => ran = t)); // no Audio page

            Assert.True(MainViewModel.OpenEqualizer([home, audio], home, p => selected = p, t => ran = t));
            Assert.Same(audio, selected);                                     // selected: its visit reads the tab
            Assert.Null(ran);
            Assert.True(audio.ShowsEqualizer);

            selected = null;
            audio.SelectedTab = audio.Tabs[0];
            Assert.True(MainViewModel.OpenEqualizer([home, audio], audio, p => selected = p, t => ran = t));
            Assert.Null(selected);                                            // already shown: read again here instead
            Assert.NotNull(ran);
            await ran!;
            Assert.True(audio.ShowsEqualizer);
            Assert.True(audio.Equalizer!.NeedsAdmin);
        }
        finally { EqualizerPageViewModel.IsAdmin = admin; }
    }

    [Fact]
    public void ASecondStartAsksTheRunningCopyForTheEqualizerTab_AndAnOlderCopyOnlyComesToTheFront()
    {
        var app = "KosTest" + Guid.NewGuid().ToString("N");
        using var show = new EventWaitHandle(false, EventResetMode.ManualReset, $@"Local\{app}.ShowUi");

        Views.SingleInstance.Ask(app, equalizer: true);                      // a copy without the tab's event (before Phase 17)
        Assert.True(show.WaitOne(0));

        show.Reset();
        using var tab = new EventWaitHandle(false, EventResetMode.ManualReset, $@"Local\{app}.ShowEqualizer");
        Views.SingleInstance.Ask(app, equalizer: false);
        Assert.True(show.WaitOne(0));
        Assert.False(tab.WaitOne(0));                                         // a plain second start doesn't change the page

        show.Reset();
        Views.SingleInstance.Ask(app, equalizer: true);
        Assert.True(tab.WaitOne(0));
        Assert.True(show.WaitOne(0));

        Assert.Throws<WaitHandleCannotBeOpenedException>(() => Views.SingleInstance.Ask("KosTest" + Guid.NewGuid().ToString("N"), true)); // none runs (it closed)
    }

    [Fact]
    public void TheFirstCopyListensForTheEqualizerTabOnlyOnAnEventItMadeItself()
    {
        var name = $@"Local\KosTest{Guid.NewGuid():N}.ShowEqualizer";
        using (var own = Views.SingleInstance.Own(name)) Assert.NotNull(own);

        using var squatter = new EventWaitHandle(false, EventResetMode.ManualReset, name); // made by another process first
        Assert.Null(Views.SingleInstance.Own(name));

        var mutexName = $@"Local\KosTest{Guid.NewGuid():N}.ShowEqualizer";
        using var other = new Mutex(false, mutexName);                     // another kind of object by that name: no crash at start
        Assert.Null(Views.SingleInstance.Own(mutexName));
    }

    [Fact]
    public async Task RefreshListsPlaybackAndRecordingSelectsTheDefaultPlaybackDeviceAndReadsItsFormats()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);

        await page.RefreshAsync();

        Assert.Equal(new[] { "Speakers", "Headset" }, page.Playback.Select(d => d.Name));
        Assert.Equal(new[] { "Microphone" }, page.Recording.Select(d => d.Name));
        Assert.True(page.HasPlayback && page.HasRecording);
        Assert.Equal("play-a", page.Selected?.Id);
        Assert.True(page.Selected!.IsSelected);
        Assert.All(page.Playback.Skip(1).Concat(page.Recording), d => Assert.False(d.IsSelected));
        Assert.Contains("formats play-a", svc.Calls);
        Assert.DoesNotContain("formats play-b", svc.Calls);
        Assert.False(page.IsEmpty);
        Assert.Null(page.LoadError);
    }

    [Fact]
    public async Task NoDevicesIsEmptyAndAListThatFailsIsALoadErrorNotEmpty()
    {
        var svc = new FakeAudio();
        svc.Devices.Clear();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        Assert.True(page.IsEmpty);
        Assert.Null(page.Selected);

        svc.ListError = new COMException("no audio service");
        await page.RefreshAsync();
        Assert.Equal(Txt.AudioReadFailed("no audio service"), page.LoadError);
        Assert.False(page.IsEmpty);

        svc.ListError = null;
        svc.Devices.Add(new("play-a", "Speakers", AudioFlow.Playback, true, true, 0.5f, false, F24, true, true, false));
        await page.RefreshAsync();
        Assert.Null(page.LoadError);
        Assert.False(page.IsEmpty);
    }

    [Fact]
    public async Task SelectingADeviceShowsItAndReadsItsFormatsAndSelectingTheSameOneReadsNothing()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        var headset = page.Playback.Single(d => d.Id == "play-b");
        svc.ForgetCalls();

        page.SelectCommand.Execute(headset);
        await WaitUntil(() => svc.Calls.Contains("formats play-b"));

        Assert.Same(headset, page.Selected);
        Assert.True(headset.IsSelected);
        Assert.False(page.Playback.Single(d => d.Id == "play-a").IsSelected);
        svc.ForgetCalls();
        page.SelectCommand.Execute(headset);
        page.SelectCommand.Execute("not a device");
        page.SelectCommand.Execute(null);
        await Task.Delay(80);
        Assert.Empty(svc.Calls);
        Assert.Same(headset, page.Selected);
    }

    [Fact]
    public async Task ListingAgainKeepsTheViewModelsOfDevicesThatAreStillThereAndDropsTheGoneOnes()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        var speakers = page.Selected!;
        var headset = page.Playback.Single(d => d.Id == "play-b");

        svc.Devices[0] = svc.Devices[0] with { Volume = 0.9f };
        svc.Devices.RemoveAll(d => d.Id == "play-b");
        svc.Devices.Add(new("play-c", "HDMI", AudioFlow.Playback, false, false, 1f, false, F24, null, null, null));
        await page.RefreshAsync();

        Assert.Same(speakers, page.Selected);
        Assert.Same(speakers, page.Playback.First());
        Assert.Equal(90, speakers.Volume);                                  // the existing view model was updated
        Assert.Equal(new[] { "Speakers", "HDMI" }, page.Playback.Select(d => d.Name));
        Assert.DoesNotContain(headset, page.Playback);
    }

    [Fact]
    public async Task IfTheSelectedDeviceDisappearsTheSelectionMovesToTheDefaultPlaybackDevice()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        page.SelectCommand.Execute(page.Recording.Single());
        await WaitUntil(() => page.Selected?.Id == "rec-a");
        svc.Devices.RemoveAll(d => d.Id == "rec-a");

        await page.RefreshAsync();

        Assert.Equal("play-a", page.Selected?.Id);
        Assert.False(page.HasRecording);
    }

    [Fact]
    public async Task AChangeOnTheSelectedDeviceListsTheDevicesAgainSoAnotherOneShowsItLostTheDefault()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        var speakers = page.Playback.Single(d => d.Id == "play-a");
        var headset = page.Playback.Single(d => d.Id == "play-b");
        page.SelectCommand.Execute(headset);
        await WaitUntil(() => svc.Calls.Contains("formats play-b"));
        svc.ForgetCalls();

        headset.MakeDefaultCommand.Execute(null);
        await WaitUntil(() => svc.Calls.Count(c => c == "list") >= 1 && !speakers.IsDefault);

        Assert.True(headset.IsDefault);
        Assert.False(speakers.IsDefault);
        Assert.Same(headset, page.Selected);
        Assert.DoesNotContain("formats play-b", svc.Calls); // that list read does not read the formats again
    }

    [Fact]
    public async Task IfTheSelectedDeviceVanishesDuringAChangeTheNewSelectionIsReadWithItsFormats()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        var headset = page.Playback.Single(d => d.Id == "play-b");
        page.SelectCommand.Execute(headset);
        await WaitUntil(() => svc.Calls.Contains("formats play-b"));
        svc.BeforeMute = () => svc.Devices.RemoveAll(d => d.Id == "play-b"); // unplugged while the change runs
        svc.ForgetCalls();

        headset.ToggleMuteCommand.Execute(null);
        await WaitUntil(() => page.Selected?.Id == "play-a" && svc.Calls.Contains("formats play-a"));

        Assert.True(headset.IsGone);
        Assert.Equal("play-a", page.Selected?.Id);
    }

    [Fact]
    // On one thread with a dispatcher, as in the app: a read the page fires without waiting ends between the test's steps, never during one.
    public void EachTabShowsItsOwnDevicesAndSelectsItsDefault_ATabWithoutDevicesIsEmpty_TheTabFollowsADeviceOfTheOtherKind() => OnStaAsync(async () =>
    {
            var svc = new FakeAudio();
            var page = new AudioPageViewModel(svc);
            await page.RefreshAsync();
            Assert.Equal(new[] { "Speakers", "Headset" }, page.Devices.Select(d => d.Name));   // Playback
            Assert.Same(page.Selected, page.SelectedDevice);
            Assert.Equal("Speakers", page.Selected!.ToString());                                // what UI Automation reads for the list's item

            page.SelectedTab = page.Tabs[1];                                                    // Recording: its devices, its default one
            Assert.Equal(new[] { "Microphone" }, page.Devices.Select(d => d.Name));
            Assert.Equal("rec-a", page.Selected?.Id);
            await WaitUntil(() => svc.Calls.Contains("formats rec-a"));
            Assert.False(page.IsEmpty);

            page.SelectedDevice = null;                                                         // the list letting go of its item is not a choice
            Assert.Equal("rec-a", page.Selected?.Id);

            page.SelectedTab = page.Tabs[0];
            Assert.Equal("play-a", page.Selected?.Id);
            page.SelectedDevice = page.Devices[1];                                              // a click on the list
            Assert.Equal("play-b", page.Selected?.Id);
            page.SelectCommand.Execute(page.Recording.Single());                                // a device of the other kind: the tab follows it
            Assert.Same(page.Tabs[1], page.SelectedTab);
            Assert.Equal(new[] { "Microphone" }, page.Devices.Select(d => d.Name));

            svc.Devices.RemoveAll(d => d.Flow == AudioFlow.Recording);                          // the tab's last device goes away: back to playback
            await page.RefreshAsync();
            Assert.Same(page.Tabs[0], page.SelectedTab);
            Assert.Equal("play-a", page.Selected?.Id);

            page.SelectedTab = page.Tabs[1];                                                    // opened without devices: empty, and it stays there
            await page.RefreshAsync();
            Assert.Same(page.Tabs[1], page.SelectedTab);
            Assert.Null(page.Selected);
            Assert.Empty(page.Devices);
            Assert.True(page.IsEmpty);
            page.SelectedTab = page.Tabs[0];
            Assert.False(page.IsEmpty);
    });

    [Fact]
    public async Task AnOlderReadOfTheDevicesNeverEndsOverANewerOne()
    {
        var svc = new FakeAudio();
        var page = new AudioPageViewModel(svc);
        await page.RefreshAsync();
        using var slow = new ManualResetEventSlim(false);
        svc.ForgetCalls();
        svc.ListGate = slow;
        page.SelectedTab = page.Tabs[1];                                  // the tab change reads the devices: this read sees the microphone, then waits
        await WaitUntil(() => svc.Calls.Contains("list"));
        svc.Devices.RemoveAll(d => d.Flow == AudioFlow.Recording);        // the microphone goes away meanwhile
        var newer = page.RefreshAsync();                                  // a newer read
        await Task.WhenAny(newer, Task.Delay(500));                       // free to, it would end first, before the older one
        slow.Set();
        await newer;
        await Task.Delay(300);                                            // time for the older read to end, if it ended last
        Assert.Empty(page.Recording);                                     // what the newest read saw, not the older one
        Assert.Same(page.Tabs[0], page.SelectedTab);                      // the tab's last device went away: back to playback
        Assert.Equal("play-a", page.Selected?.Id);
    }

    [Fact]
    public void TheAdvancedGroupsHeaderSaysHowExclusiveModeAndTheEnhancementsStand()
    {
        AudioDeviceSettingsViewModel Device(bool? exclusive, bool? enhancementsOff) =>
            new(new("d", "Device", AudioFlow.Playback, false, false, 0.5f, false, F24, exclusive, exclusive, enhancementsOff), new FakeAudio());
        Assert.Equal(Txt.AudioAdvancedSummary(true, false), Device(true, false).AdvancedSummary);
        Assert.Equal(Txt.AudioAdvancedSummary(false, true), Device(false, true).AdvancedSummary);
        Assert.NotEqual(Txt.AudioAdvancedSummary(true, true), Txt.AudioAdvancedSummary(true, false));
        Assert.NotEqual(Txt.AudioAdvancedSummary(true, true), Txt.AudioAdvancedSummary(false, true));
        Assert.Equal("", Device(null, null).AdvancedSummary);                               // a device that reports neither says nothing
        Assert.True(char.IsUpper(Txt.AudioAdvancedSummary(null, true)[0]));                 // a sentence, whichever part comes first
    }

    [Fact]
    public async Task TheListOnScreenShowsTheChosenDeviceAlsoWhenTheTabFollowedItToTheOtherDevices()
    {
        var page = new AudioPageViewModel(new FakeAudio());
        await page.RefreshAsync();
        LayoutSystemTests.OnSta(() =>
        {
            // The page's list as its template binds it.
            var list = new System.Windows.Controls.ListBox();
            list.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(nameof(page.Devices)) { Source = page });
            list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                new System.Windows.Data.Binding(nameof(page.SelectedDevice)) { Source = page, Mode = System.Windows.Data.BindingMode.TwoWay });
            Assert.Equal(0, list.SelectedIndex);                                            // Speakers

            page.SelectCommand.Execute(page.Recording.Single());                            // the list lets go of Speakers and takes the microphones
            Assert.Equal(1, list.Items.Count);
            Assert.Equal("rec-a", page.Selected?.Id);                                       // letting go was not a choice
            Assert.Equal(0, list.SelectedIndex);                                            // and the microphone shows as the chosen one
        });
    }

    /// <summary>An STA thread with a message loop, so a page's awaits come back to it as they do in the window.</summary>
    internal static void OnStaAsync(Func<Task> body) => LayoutSystemTests.OnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var frame = new System.Windows.Threading.DispatcherFrame();
        var task = body();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    });

    [Fact]
    public void KosMicsSwitchesAndSlidersGoToTheMicrophonesSettingsFile_TheMeterAsksTheEffectOnlyWhileTheGateShows()
    {
        var (list, journal, status, load, admin) = (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin);
        const string mic = "{0.0.1.00000000}.{cccc0000-0000-0000-0000-000000000001}";
        var meter = Path.Combine(EqSettingsFile.AudioDirectory, "meter.on");
        try
        {
            var devices = new FakeAudio().Devices;
            devices.Add(new(mic, "USB Mic", AudioFlow.Recording, false, true, 0.8f, false, F16, true, false, false));
            var config = new EqConfig();
            EqualizerPageViewModel.IsAdmin = () => true;
            EqualizerPageViewModel.ListDevices = () => devices.ToList();
            EqualizerPageViewModel.JournalEndpoints = () => [];
            EqualizerPageViewModel.ReadStatus = _ => new EqStatus(EqDeviceState.On, null, false);
            EqualizerPageViewModel.LoadConfig = () => EqualizerPageViewModel.Copy(config);
            EqSettingsFile.Write(mic, null); // KOS Equalizer is on for it: the file exists, flat
            File.Delete(meter);
            OnStaAsync(async () =>
            {
                var page = new EqualizerPageViewModel();
                await page.RefreshAsync();
                page.SelectedDevice = page.Devices.Single(d => d.Id == mic);
                var d = page.Selected!;
                Assert.True(d.IsRecording);
                Assert.Equal(Txt.Off, d.DenoiseSummary);
                Assert.False(d.ShowGateMeter);

                d.DenoiseOn = true;                                                      // a switch: saved and played now
                await page.SettleAsync();
                Assert.Equal(EqSettingsFile.FlatText + "denoise 90\r\n", EqSettingsFile.Read(mic));
                d.DenoiseStrength = 70.4;                                                 // a slider: whole percent, after the pause
                d.GateOn = true;
                Assert.True(d.ShowGateMeter);
                d.GateThreshold = -40.3;
                d.GateHold = 333;
                await page.SettleAsync();
                Assert.Equal(EqSettingsFile.FlatText + "denoise 70\r\ngate -40 5 330 150\r\n", EqSettingsFile.Read(mic));
                Assert.Equal($"{Txt.On} · 70 %", d.DenoiseSummary);
                Assert.Equal($"{Txt.On} · {Txt.EqDb(-40)}", d.GateSummary);

                await WaitUntil(() => File.Exists(meter));                                // the gate shows: the effect is asked for the level
                File.Delete(meter);
                d.GateOn = false;                                                         // hidden again: never asked
                await page.SettleAsync();
                Assert.False(d.ShowGateMeter);
                await Task.Delay(300);
                Assert.False(File.Exists(meter));
                Assert.Equal(EqSettingsFile.FlatText + "denoise 70\r\n", EqSettingsFile.Read(mic));

                var speakers = page.Devices[0];                                           // a playback device: no KOS Mic
                Assert.False(speakers.IsRecording);
            });
        }
        finally
        {
            (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin) = (list, journal, status, load, admin);
            File.Delete(EqConfig.FilePath);
            File.Delete(EqSettingsFile.PathFor(mic));
            File.Delete(meter);
        }
    }

    [Fact]
    public void TheEqualizersListOnScreenShowsTheChosenDeviceAfterEachRead_AlsoWhenItIsGone_ItsItemsSayTheirName_TheLevelersHeaderSaysHowItStands()
    {
        var (list, journal, status, load, admin) = (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin);
        try
        {
            var devices = new FakeAudio().Devices;                                        // Speakers (the default), Headset, Microphone
            var config = new EqConfig { Devices = [new EqDevice { EndpointId = "play-b", Name = "Headset", Leveler = true, LevelerTarget = -16 }] };
            EqualizerPageViewModel.IsAdmin = () => true;
            EqualizerPageViewModel.ListDevices = () => devices.ToList();
            EqualizerPageViewModel.JournalEndpoints = () => [];
            EqualizerPageViewModel.ReadStatus = _ => new EqStatus(EqDeviceState.Off, null, false);
            EqualizerPageViewModel.LoadConfig = () => EqualizerPageViewModel.Copy(config);
            OnStaAsync(async () =>
            {
                var page = new EqualizerPageViewModel();
                await page.RefreshAsync();
                // The page's list as its template binds it.
                var box = new System.Windows.Controls.ComboBox();
                box.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(nameof(page.Devices)) { Source = page });
                box.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                    new System.Windows.Data.Binding(nameof(page.SelectedDevice)) { Source = page, Mode = System.Windows.Data.BindingMode.TwoWay });
                Assert.Equal(["Speakers", "Headset", "Microphone"], box.Items.Cast<object>().Select(i => i.ToString())); // what UI Automation names them by
                Assert.Equal(0, box.SelectedIndex);                                       // the default device

                box.SelectedIndex = 1;                                                    // a choice on screen
                Assert.Equal("play-b", page.Selected?.Id);
                var headset = page.Selected!;
                Assert.Equal($"{Txt.On} · {Txt.EqLevelerLoud}", headset.LevelerSummary);
                Assert.Equal(Txt.Off, page.Devices[0].LevelerSummary);                    // no entry: off

                var raised = 0;                                                           // the switch: the header follows it
                headset.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(headset.LevelerSummary)) raised++; };
                headset.LevelerOn = false;
                Assert.Equal(1, raised);
                Assert.Equal(Txt.Off, headset.LevelerSummary);
                await page.SettleAsync();

                config.Devices[0].LevelerTarget = -24;                                    // another read: the list is a new one, the choice stays
                config.Devices[0].Leveler = true;
                await page.RefreshAsync();
                Assert.Same(headset, page.Selected);
                Assert.Equal(1, box.SelectedIndex);
                Assert.Equal($"{Txt.On} · {Txt.EqLevelerQuiet}", headset.LevelerSummary);
                Assert.True(raised > 1);                                                  // the header was told to read the new profiles

                devices.RemoveAt(1);                                                      // the headset is unplugged: the default device takes its place
                await page.RefreshAsync();
                Assert.Equal("play-a", page.Selected?.Id);
                Assert.Equal(2, box.Items.Count);
                Assert.Same(page.Selected, box.SelectedItem);
                Assert.Equal(0, box.SelectedIndex);
                await page.SettleAsync();
            });
        }
        finally
        {
            (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin) = (list, journal, status, load, admin);
            File.Delete(EqConfig.FilePath); // the switch saved it (under the tests' own TheKOS folder)
        }
    }
}
