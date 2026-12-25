using System.Diagnostics;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Phone page with a fake service: turning on shows a QR code, off hides it, each result is a toast; nothing is turned on.</summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed partial class PhonePageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();
    static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public PhonePageTests() => Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    public void Dispose() => Toasts.Observer = null;

    sealed class FakeService : IPhoneService
    {
        public PhoneApiState State = new();
        public bool Listening, Fail, Refuse;
        public readonly List<string> Calls = new();
        public int Loads;
        public PhoneApiState Load() { Interlocked.Increment(ref Loads); return State; }
        public PhonePairing TurnOn(DateTime now)
        {
            Calls.Add("on");
            if (Fail) throw new InvalidOperationException("no network");
            State.Enabled = true;
            State.PairCodeHash = "hash";
            Listening = true;
            return new PhonePairing("kos://pair?h=192.168.1.20&p=47913&f=AB&c=code", now + PhoneApi.PairCodeLifetime);
        }
        public void TurnOff() { Calls.Add("off"); State.Enabled = false; State.PairCodeHash = null; Listening = false; }
        public PhonePairing NewPairing(DateTime now) { Calls.Add("new"); State.PairCodeHash = "hash2"; return new PhonePairing("kos://pair?c=2", now + PhoneApi.PairCodeLifetime); }
        public bool Revoke(string id) { Calls.Add("revoke " + id); return State.Devices.RemoveAll(d => d.Id == id) > 0; }
        public Task<PhoneCheck> CheckAsync(int port, bool on, TimeSpan wait) => Task.FromResult(new PhoneCheck(Listening, Listening, Listening, true, true));
        public string? SaveDeck(DeckButton button) { Calls.Add("deck " + button.Name); return PhoneDeck.Save(State, button); }
        public void RemoveDeck(string id) { Calls.Add("remove " + id); PhoneDeck.Remove(State, id); }
        public void MoveDeck(string id, int by) { Calls.Add($"move {id} {by}"); PhoneDeck.Move(State, id, by); }
        void Change(string call) { Calls.Add(call); if (Refuse) throw new InvalidOperationException("refused"); }
        public bool FailAfterSave; // saved, then waking the engine fails
        public void SetTerminal(bool on) { Change("terminal " + on); State.TerminalEnabled = on; if (FailAfterSave) throw new System.IO.IOException("engine not woken"); }
        public string? SetTerminalPin(string pin) { Calls.Add("pin"); return PhoneTerminal.SetPin(State, pin); }
        public void AllowTerminal(string id, bool allow) { Change($"allow {id} {allow}"); State.Devices.Single(d => d.Id == id).Terminal = allow; }
        public List<PhoneTerminal.HistoryLine> Lines = new();
        public IReadOnlyList<PhoneTerminal.HistoryLine> TerminalHistory() => Lines;
        public string? Account;
        public string? TerminalAccountProblem() => Account;
        public bool Uac = true;
        public bool TerminalIsAdministrator() => !Uac;
        public bool Admin = true;
        public (bool UacOff, bool Administrator) TerminalRisk() => (!Uac, Admin);
        public void SetPower(bool on) { Change("power " + on); State.PowerEnabled = on; }
        public void SetShot(bool on) { Change("shot " + on); State.ShotEnabled = on; }
        public void SetClip(bool on) { Change("clip " + on); State.ClipEnabled = on; }
        public void SetPanel(bool on) { Change("panel " + on); State.PanelEnabled = on; }
        public bool KosStart = true;
        public bool KosStartChosen() => KosStart;
        public List<WakeStatus> Adapters = [new("nic-1", "Ethernet", false, true), new("nic-2", "Wi-Fi", null, false)];
        public bool WakeReboot;
        public IReadOnlyList<WakeStatus> Wake() => Adapters;
        public Task<bool> TurnWakeOnAsync(string instanceId)
        {
            Calls.Add("wake " + instanceId);
            Adapters = Adapters.Select(a => a.InstanceId == instanceId ? a with { On = true, OffByKos = false, Shutdown = a.Shutdown is null ? null : true, ShutdownOffByKos = false } : a).ToList();
            return Task.FromResult(WakeReboot);
        }
    }

    [Fact]
    public async Task The_terminal_is_turned_on_given_a_PIN_allowed_per_phone_and_its_history_shown_newest_first()
    {
        var svc = new FakeService();
        svc.State.Devices.Add(new PhoneDevice { Id = "dev1", Name = "Pixel", ExpiresUtc = Now.AddDays(30) });
        svc.Lines.Add(new(Now.AddMinutes(-2), "Pixel", "dev1", "terminal opened"));
        svc.Lines.Add(new(Now.AddMinutes(-1), "Pixel", "dev1", "dir"));
        var page = new PhonePageViewModel(svc, () => Now) { TerminalConfirmer = new Confirmer(true) };
        await page.RefreshAsync();
        Assert.False(page.TerminalOn); // off by default
        Assert.Equal(Txt.Off, page.TerminalState);
        Assert.EndsWith("dir", page.History[0]);

        page.TerminalToggleCommand.Execute(null);
        await WaitUntil(() => page.TerminalOn && Toasted().Count == 1); // the toast comes after the state
        Assert.Equal(Txt.TermStateBlocked, page.TerminalState); // what the closed group says at its right: on, and what is inside warns
        Assert.Contains("no PIN", page.TerminalStatus);

        page.SetPinCommand.Execute("12345"); // too short: refused before the service
        await WaitUntil(() => Toasted().Count > 0 && Toasted()[^1].Message == PhoneTerminal.PinProblem("12345"));
        Assert.Null(svc.State.TerminalPin);
        page.SetPinCommand.Execute("482916");
        await WaitUntil(() => svc.State.TerminalPin is not null && Toasted().Count == 3);
        Assert.DoesNotContain("482916", svc.State.TerminalPin);
        Assert.Equal(Txt.TermStateBlocked, page.TerminalState); // a PIN, but no phone is allowed yet

        page.Devices[0].TerminalCommand.Execute(null);
        await WaitUntil(() => page.Devices[0].Terminal);
        Assert.Equal("On for 1 phone.", page.TerminalStatus);
        Assert.Equal(Txt.On, page.TerminalState);
        var pin = svc.State.TerminalPin;
        svc.State.TerminalPin = null; // a phone is allowed, but the PIN is gone
        Assert.Equal(Txt.TermStateBlocked, page.TerminalState);
        svc.State.TerminalPin = pin;
        Assert.Equal(Txt.On, page.TerminalState);
        Assert.Equal(["terminal True", "pin", "allow dev1 True"], svc.Calls);
        svc.Account = "term-uac-off"; // Explorer elevated with UAC on: this account can't have a terminal without administrator rights
        Assert.Equal(Txt.TermElevatedShell, page.TerminalStatus);
        Assert.Equal(Txt.TermStateBlocked, page.TerminalState);
    }

    [Fact]
    public async Task A_deck_button_is_saved_with_the_program_s_own_icon_edited_and_removed()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.True(page.DeckIsEmpty);
        Assert.Equal(Txt.DeckCount(0, PhoneDeck.MaxButtons), page.DeckCount);
        page.EditName = "Notepad";
        page.EditPath = @"C:\Windows\notepad.exe";
        Assert.NotNull(page.EditIconImage); // no icon chosen: the program's own
        page.SaveDeckCommand.Execute(null);
        await WaitUntil(() => page.Deck.Count == 1);
        Assert.Equal(Txt.DeckCount(1, PhoneDeck.MaxButtons), page.DeckCount); // what the closed group says at its right
        var saved = svc.State.Deck[0];
        Assert.Equal(("Notepad", @"C:\Windows\notepad.exe"), (saved.Name, saved.Path));
        Assert.NotNull(PhoneDeck.IconBytes(saved.Icon!));
        Assert.Equal("", page.EditName); // the editor is cleared for the next one
        Assert.Equal(Txt.DeckSaved("Notepad"), Toasted()[^1].Message);

        page.Deck[0].EditCommand.Execute(null);
        Assert.True(page.IsEditing);
        page.EditName = "Notes";
        page.SaveDeckCommand.Execute(null);
        await WaitUntil(() => page.Deck is [{ Name: "Notes" }]);
        Assert.Single(svc.State.Deck);
        Assert.Equal(saved.Id, svc.State.Deck[0].Id);

        page.Deck[0].RemoveCommand.Execute(null);
        await WaitUntil(() => page.DeckIsEmpty);
        Assert.Empty(svc.State.Deck);
    }

    [Fact]
    public async Task A_deck_button_that_isn_t_valid_is_refused_with_a_warning()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        page.EditName = "Bad";
        page.EditPath = @"notepad.exe";
        Assert.Null(page.EditIconImage);
        page.SaveDeckCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 1);
        Assert.Equal(ToastKind.Warning, Toasted()[0].Kind);
        Assert.Empty(svc.State.Deck);
        Assert.Equal("Bad", page.EditName); // kept, to fix it
    }

    static async Task WaitUntil(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException(); await Task.Delay(10); }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    [Fact]
    public async Task Turning_on_shows_a_QR_code_and_turning_off_hides_it()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.False(page.IsOn);
        Assert.Equal(Txt.PhoneOffText, page.StatusText);

        page.ToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 1);
        Assert.True(page.IsOn);
        Assert.True(page.ShowsCode);
        Assert.NotNull(page.QrImage);
        Assert.Equal(Txt.PhoneTurnedOn(PhoneApi.DefaultPort, true, true), Toasted()[0].Message);
        Assert.Equal(ToastKind.Success, Toasted()[0].Kind);

        page.ToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 2);
        Assert.False(page.IsOn);
        Assert.False(page.ShowsCode);
        Assert.Null(page.QrImage);
        Assert.Equal(Txt.PhoneTurnedOff(true, true), Toasted()[1].Message);
        Assert.Equal(["on", "off"], svc.Calls);
    }

    [Fact]
    public async Task A_used_or_expired_code_is_hidden_and_a_new_one_can_be_made()
    {
        var svc = new FakeService();
        var now = Now;
        var page = new PhonePageViewModel(svc, () => now);
        page.ToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 1);
        Assert.True(page.ShowsCode);
        svc.State.PairCodeHash = null; // a phone paired
        await page.RefreshAsync();
        Assert.False(page.ShowsCode);
        Assert.True(page.ShowsNewCode);
        page.NewCodeCommand.Execute(null);
        await WaitUntil(() => page.ShowsCode);
        now += PhoneApi.PairCodeLifetime + TimeSpan.FromSeconds(1);
        await page.RefreshAsync();
        Assert.False(page.ShowsCode);
        Assert.Equal(Txt.PhoneCodeExpired, page.CodeText);
    }

    [Fact]
    public async Task A_failure_is_an_error_toast_and_nothing_is_on()
    {
        var svc = new FakeService { Fail = true };
        var page = new PhonePageViewModel(svc, () => Now);
        page.ToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 1);
        Assert.Equal((Txt.PhoneFailed("no network"), ToastKind.Error), Toasted()[0]);
        Assert.False(page.IsOn);
    }

    [Fact]
    public async Task A_paired_phone_is_listed_and_revoked()
    {
        var svc = new FakeService();
        svc.State.Devices.Add(new PhoneDevice { Id = "abc", Name = "Pixel 8", PairedUtc = Now, LastSeenUtc = Now, ExpiresUtc = Now.AddDays(30) });
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        var row = Assert.Single(page.Devices);
        Assert.Equal("Pixel 8", row.Name);
        row.RevokeCommand.Execute(null);
        await WaitUntil(() => page.Devices.Count == 0);
        Assert.Equal(["revoke abc"], svc.Calls);
        Assert.Equal(Txt.PhoneRevoked("Pixel 8"), Toasted().Single().Message);
    }

    [Fact]
    public void The_QR_image_has_a_light_quiet_zone_and_eight_pixels_a_module()
    {
        var qr = QrCode.Encode("kos://pair?c=x");
        var image = PhonePageViewModel.Render(qr);
        Assert.Equal((qr.Size + 8) * 8, image.PixelWidth);
        var pixels = new byte[image.PixelWidth * image.PixelHeight];
        image.CopyPixels(pixels, image.PixelWidth, 0);
        Assert.Equal(255, pixels[0]); // quiet zone
        Assert.Equal(0, pixels[(4 * 8) * image.PixelWidth + 4 * 8]); // the top-left finder's corner
    }

    [Fact]
    public async Task Without_administrator_the_page_reads_nothing_and_offers_a_restart()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now, admin: false);
        await page.RefreshAsync();
        Assert.True(page.NeedsAdmin);
        Assert.Equal(0, svc.Loads); // the state is admin-only
        Assert.False(page.ToggleCommand.CanExecute(null));
        Assert.NotNull(page.RestartAsAdminCommand);
        Assert.Null(page.Problem);
    }

    [Fact]
    public void The_copied_link_stays_out_of_the_clipboard_history_and_the_cloud_clipboard()
    {
        var data = PhonePageViewModel.PrivateText("kos://pair?c=x");
        Assert.Equal("kos://pair?c=x", data.GetText());
        foreach (var format in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
            Assert.Equal(new byte[4], ((System.IO.MemoryStream)data.GetData(format)).ToArray()); // a DWORD 0: "no"
        Assert.True(data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
    }

    [Fact]
    public async Task With_UAC_off_the_terminal_card_opens_and_warns_that_it_is_administrator_access()
    {
        var svc = new FakeService { Uac = false }; // the engine's check lets UAC off through (Account null)
        svc.State.TerminalEnabled = true;
        svc.State.Devices.Add(new PhoneDevice { Id = "dev1", Name = "Pixel", ExpiresUtc = Now.AddDays(30), Terminal = true });
        PhoneTerminal.SetPin(svc.State, "482916");
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.Equal("On for 1 phone.", page.TerminalStatus);
        Assert.Equal(Txt.On, page.TerminalState);
        Assert.Equal(Txt.TermUacOffWarning, page.TerminalUacWarning);
        Assert.Contains("administrator access", page.TerminalUacWarning);
        svc.Uac = true;
        Assert.Null(page.TerminalUacWarning); // UAC on: no warning line
    }

    /// <summary>Answers the High-risk question and keeps what it was asked (the real one is the toolbox's dialog).</summary>
    sealed class Confirmer(bool answer) : IRiskConfirmer
    {
        public readonly List<(string Title, string Message, string Apply)> Asked = new();
        public bool Confirm(string title, string consequence, string applyText) { lock (Asked) Asked.Add((title, consequence, applyText)); return answer; }
        public int Count { get { lock (Asked) return Asked.Count; } }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Turning_the_terminal_on_asks_once_first_a_no_leaves_it_off_and_turning_it_off_never_asks(bool uacOff, bool administrator)
    {
        var svc = new FakeService { Uac = !uacOff, Admin = administrator };
        var no = new Confirmer(false);
        var page = new PhonePageViewModel(svc, () => Now) { TerminalConfirmer = no };
        await page.RefreshAsync();
        var told = new List<string>();
        page.PropertyChanged += (_, e) => { lock (told) told.Add(e.PropertyName ?? ""); };
        bool Told(string name) { lock (told) return told.Contains(name); }

        // No: nothing is changed or toasted, and the switch (bound one way, already moved by the click) is told to go back.
        page.TerminalToggleCommand.Execute(null);
        await WaitUntil(() => Told(nameof(page.TerminalOn)));
        Assert.Equal(1, no.Count);
        Assert.False(page.TerminalOn);
        Assert.Empty(svc.Calls);
        Assert.Empty(Toasted());
        var (title, message, apply) = no.Asked[0];
        Assert.Equal(Txt.RiskTitle(Txt.TermRiskName), title);
        Assert.Equal(Txt.RiskMessage(Txt.TermRisk(uacOff, administrator)), message);
        Assert.Equal(Txt.TermRiskApply, apply);
        Assert.Contains("command prompt", message);
        // An administrator's account: with UAC off now, the card's own warning; with UAC on, a UAC prompt approved later and what turning UAC off
        // would make of it. A standard user's: the switch is for the whole PC, and an administrator signing in with UAC off gets administrator access.
        Assert.Equal(administrator && uacOff, message.Contains(Txt.TermUacOffWarning));
        Assert.Equal(administrator && !uacOff, message.Contains("a UAC prompt you approve later") && message.Contains("if UAC is turned off it amounts to administrator access to this PC"));
        Assert.Equal(!administrator, message.Contains("The switch is for the whole PC: when an administrator signs in with UAC off, the terminal is administrator access to this PC."));
        Assert.Contains("administrator access to this PC", message); // every account is told

        // Yes: turned on, once.
        var yes = new Confirmer(true);
        page.TerminalConfirmer = yes;
        page.TerminalToggleCommand.Execute(null);
        await WaitUntil(() => page.TerminalOn && Toasted().Count == 1); // the toast comes after the state: wait for it, or it lands in the next test
        Assert.Equal(Txt.TermTurnedOn, Toasted()[0].Message);
        Assert.Equal(1, yes.Count);
        Assert.Equal(["terminal True"], svc.Calls);

        // Off: no question.
        page.TerminalToggleCommand.Execute(null);
        await WaitUntil(() => !page.TerminalOn && Toasted().Count == 2);
        Assert.Equal(Txt.TermTurnedOff, Toasted()[1].Message);
        Assert.Equal(1, yes.Count);
        Assert.Equal(1, no.Count);
        Assert.Equal(["terminal True", "terminal False"], svc.Calls);
    }

    [Fact]
    public async Task A_change_saved_before_it_failed_is_shown_as_saved()
    {
        var svc = new FakeService { FailAfterSave = true };
        var page = new PhonePageViewModel(svc, () => Now) { TerminalConfirmer = new Confirmer(true) };
        await page.RefreshAsync();
        var loads = svc.Loads;
        page.TerminalToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Count == 1 && svc.Loads > loads);
        Assert.Equal((Txt.PhoneFailed("engine not woken"), ToastKind.Error), Toasted()[0]);
        await WaitUntil(() => page.TerminalOn); // read back after the failure: the file says on, so the card does too
        Assert.Equal(Txt.TermStateBlocked, page.TerminalState);
    }

    [Theory]
    [InlineData("term-admin-account")]
    [InlineData("term-failed")]
    public async Task The_terminal_card_says_why_the_account_can_t_have_a_terminal(string problem)
    {
        var svc = new FakeService { Account = problem };
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.Equal(problem == "term-admin-account" ? Txt.TermAdminAccount : Txt.TermNoUser, page.TerminalStatus);
    }

    [Fact]
    public async Task Power_from_the_phone_is_off_by_default_and_turned_on_and_off_with_a_toast()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.False(page.PowerOn);
        Assert.Equal(Txt.PhonePowerOffText, page.PowerStatus);
        page.PowerToggleCommand.Execute(null);
        await WaitUntil(() => page.PowerOn && Toasted().Count == 1); // the toast comes after the state
        Assert.Equal(Txt.PhonePowerOnText, page.PowerStatus);
        Assert.Contains((Txt.PhonePowerTurnedOn, ToastKind.Success), Toasted());
        page.PowerToggleCommand.Execute(null);
        await WaitUntil(() => !page.PowerOn && Toasted().Count == 2);
        Assert.Equal(["power True", "power False"], svc.Calls);
    }

    [Fact]
    public async Task Screenshots_from_the_phone_are_off_by_default_and_turned_on_and_off_with_a_toast()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.False(page.ShotOn);
        Assert.Equal(Txt.PhoneShotOffText, page.ShotStatus);
        Assert.Equal(Txt.PhoneShotTurnOn, page.ShotToggleText);
        page.ShotToggleCommand.Execute(null);
        await WaitUntil(() => page.ShotOn && Toasted().Count == 1); // the toast comes after the state
        Assert.Equal(Txt.PhoneShotOnText, page.ShotStatus);
        Assert.Contains((Txt.PhoneShotTurnedOn, ToastKind.Success), Toasted());
        page.ShotToggleCommand.Execute(null);
        await WaitUntil(() => !page.ShotOn && Toasted().Count == 2);
        Assert.Equal(["shot True", "shot False"], svc.Calls);
        Assert.False(page.PowerOn);
    }

    [Fact]
    public async Task Saving_clips_from_the_phone_is_off_by_default_and_turned_on_and_off_with_a_toast()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.False(page.ClipOn);
        Assert.Equal(Txt.PhoneClipOffText, page.ClipStatus);
        Assert.Equal(Txt.PhoneClipTurnOn, page.ClipToggleText);
        page.ClipToggleCommand.Execute(null);
        await WaitUntil(() => page.ClipOn && Toasted().Count == 1); // the toast comes after the state
        Assert.Equal(Txt.PhoneClipOnText, page.ClipStatus);
        Assert.Contains((Txt.PhoneClipTurnedOn, ToastKind.Success), Toasted());
        page.ClipToggleCommand.Execute(null);
        await WaitUntil(() => !page.ClipOn && Toasted().Count == 2);
        Assert.Equal(["clip True", "clip False"], svc.Calls);
        Assert.False(page.ShotOn); // a switch of its own
    }

    [Fact]
    public async Task The_phone_panel_is_off_by_default_and_says_what_is_missing_and_which_phone_is_connected()
    {
        var svc = new FakeService();
        svc.State.Devices.Add(new PhoneDevice { Id = "dev1", Name = "Pixel", ExpiresUtc = Now.AddDays(30) });
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.False(page.PanelOn);
        Assert.Equal(Txt.PhonePanelNoApi, page.PanelStatus);
        (svc.State.Enabled, svc.Listening, svc.KosStart) = (true, true, false);
        await page.RefreshAsync();
        Assert.Equal(Txt.PhonePanelNoStart, page.PanelStatus);
        svc.KosStart = true;
        Assert.Equal(Txt.PhonePanelOffText, page.PanelStatus);
        Assert.Equal(Txt.PhonePanelTurnOn, page.PanelToggleText);

        page.PanelToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Contains((Txt.PhonePanelTurnedOn, ToastKind.Success))); // the toast comes after the switch
        Assert.True(page.PanelOn);
        Assert.Equal(Txt.PhonePanelWaiting, page.PanelStatus);
        svc.State.PanelDevice = "dev1";
        await page.RefreshAsync();
        Assert.Equal(Txt.PhonePanelConnected("Pixel"), page.PanelStatus);
        svc.Listening = false; // the engine is gone: what it last wrote says nothing
        await page.RefreshAsync();
        Assert.Equal(Txt.PhonePanelWaiting, page.PanelStatus);

        page.PanelToggleCommand.Execute(null);
        await WaitUntil(() => Toasted().Contains((Txt.PhonePanelTurnedOff, ToastKind.Success)));
        Assert.False(page.PanelOn);
        Assert.Equal(["panel True", "panel False"], svc.Calls);
    }

    [Fact]
    public async Task Each_adapters_wake_on_lan_is_shown_and_turned_back_on_where_off()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.Equal(["Ethernet", "Wi-Fi"], page.Wake.Select(w => w.Name));
        Assert.Equal(Txt.PhoneWakeLine(false, true), page.Wake[0].Line);         // off, and says KOS's setup did it
        Assert.Equal(Txt.PhoneWakeLine(null, false), page.Wake[1].Line);
        Assert.Equal([true, false], page.Wake.Select(w => w.CanTurnOn));
        page.Wake[0].TurnOnCommand.Execute(null);
        await WaitUntil(() => page.Wake[0].Line == Txt.PhoneWakeLine(true, false));
        Assert.Equal(["wake nic-1"], svc.Calls);
        Assert.Contains((Txt.PhoneWakeTurnedOn("Ethernet"), ToastKind.Success), Toasted());
        Assert.False(page.Wake[0].CanTurnOn);
    }

    [Fact]
    public async Task Wake_from_shut_down_off_is_shown_and_turned_on_even_with_the_magic_packet_on()
    {
        var svc = new FakeService { Adapters = [new("nic-1", "Ethernet", true, false, false, true), new("nic-2", "Intel", true, false)] };
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.Equal(Txt.PhoneWakeLine(true, false), page.Wake[0].Line);
        Assert.Equal(Txt.PhoneWakeShutdownLine(false, true), page.Wake[0].ShutdownLine);
        Assert.Equal([true, false], page.Wake.Select(w => w.HasShutdownLine)); // a driver without the switch says nothing about it
        Assert.Equal([true, false], page.Wake.Select(w => w.CanTurnOn));
        page.Wake[0].TurnOnCommand.Execute(null);
        await WaitUntil(() => page.Wake[0].ShutdownLine == Txt.PhoneWakeShutdownLine(true, false));
        Assert.Equal(["wake nic-1"], svc.Calls);
        Assert.False(page.Wake[0].CanTurnOn);
    }

    [Fact]
    public async Task An_adapter_that_needs_a_restart_for_wake_on_lan_says_so()
    {
        var svc = new FakeService { WakeReboot = true };
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        page.Wake[0].TurnOnCommand.Execute(null);
        await WaitUntil(() => page.Wake[0].Line == Txt.PhoneWakeLine(true, false));
        Assert.Contains((Txt.PhoneWakeTurnedOnReboot("Ethernet"), ToastKind.Warning), Toasted());
        Assert.DoesNotContain((Txt.PhoneWakeTurnedOn("Ethernet"), ToastKind.Success), Toasted());
    }

    [Fact]
    public async Task A_switch_whose_change_was_refused_is_told_the_state_that_was_read_back()
    {
        var svc = new FakeService { Refuse = true, Fail = true };
        svc.State.Devices.Add(new PhoneDevice { Id = "dev1", Name = "Pixel", ExpiresUtc = Now.AddDays(30) });
        var page = new PhonePageViewModel(svc, () => Now) { TerminalConfirmer = new Confirmer(true) };
        await page.RefreshAsync();
        var told = new List<string>();
        page.PropertyChanged += (_, e) => { lock (told) told.Add(e.PropertyName ?? ""); };
        bool Told(string name) { lock (told) return told.Contains(name); }

        // The switch is bound one way and has already moved with the click: only a change notice puts it back.
        foreach (var (command, name, state) in new (System.Windows.Input.ICommand, string, Func<bool>)[]
                 {
                     (page.ToggleCommand, nameof(page.IsOn), () => page.IsOn),
                     (page.PowerToggleCommand, nameof(page.PowerOn), () => page.PowerOn),
                     (page.ShotToggleCommand, nameof(page.ShotOn), () => page.ShotOn),
                     (page.ClipToggleCommand, nameof(page.ClipOn), () => page.ClipOn),
                     (page.PanelToggleCommand, nameof(page.PanelOn), () => page.PanelOn),
                     (page.TerminalToggleCommand, nameof(page.TerminalOn), () => page.TerminalOn),
                 })
        {
            lock (told) told.Clear();
            var before = Toasted().Count;
            command.Execute(null);
            await WaitUntil(() => Toasted().Count > before && Told(name));
            Assert.Equal((Txt.PhoneFailed(name == nameof(page.IsOn) ? "no network" : "refused"), ToastKind.Error), Toasted()[^1]);
            Assert.False(state());
        }

        // A paired phone's terminal switch: its row is made again from what was read back.
        var row = page.Devices[0];
        var toasts = Toasted().Count;
        row.TerminalCommand.Execute(null);
        await WaitUntil(() => Toasted().Count > toasts && !ReferenceEquals(page.Devices[0], row));
        Assert.False(page.Devices[0].Terminal);
        Assert.Equal(["on", "power True", "shot True", "clip True", "panel True", "terminal True", "allow dev1 True"], svc.Calls);
    }

    [Fact]
    public async Task The_closed_groups_are_told_when_their_count_and_their_state_change()
    {
        var svc = new FakeService();
        var page = new PhonePageViewModel(svc, () => Now) { TerminalConfirmer = new Confirmer(true) };
        await page.RefreshAsync();
        var told = new List<string>();
        page.PropertyChanged += (_, e) => { lock (told) told.Add(e.PropertyName ?? ""); };
        bool Told(string name) { lock (told) return told.Contains(name); }

        page.EditName = "Notepad";
        page.EditPath = @"C:\Windows\notepad.exe";
        page.SaveDeckCommand.Execute(null);
        await WaitUntil(() => page.Deck.Count == 1 && Told(nameof(page.DeckCount))); // a header that only reads the getter once would stay at "0 of 24"

        lock (told) told.Clear();
        page.TerminalToggleCommand.Execute(null);
        await WaitUntil(() => page.TerminalOn && Told(nameof(page.TerminalState)));
    }

    [Fact]
    public void Every_switch_of_the_page_shows_what_was_read_and_runs_the_command_that_was_already_there()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PhoneTemplates.xaml");
        foreach (var (style, state, command) in new[]
                 {
                     ("HeroSwitch", "IsOn", "ToggleCommand"), ("Switch", "Terminal", "TerminalCommand"), ("Switch", "PowerOn", "PowerToggleCommand"),
                     ("Switch", "ShotOn", "ShotToggleCommand"), ("Switch", "ClipOn", "ClipToggleCommand"), ("Switch", "PanelOn", "PanelToggleCommand"), ("Switch", "TerminalOn", "TerminalToggleCommand"),
                     ("Switch", "WebOn", "WebToggleCommand"),
                 })
            Assert.Contains($"Style=\"{{StaticResource {style}}}\" IsChecked=\"{{Binding {state}, Mode=OneWay}}\" Command=\"{{Binding {command}}}\"", xaml);
        Assert.Equal(8, Count(xaml, "IsChecked="));
        Assert.Equal(8, Count(xaml, "Mode=OneWay}\" Command="));
        Assert.DoesNotContain("TwoWay", xaml);

        // Wake on LAN is only ever turned on from here: a button, never a switch.
        Assert.Contains("<Button DockPanel.Dock=\"Right\" Content=\"{x:Static t:Txt.PhoneWakeTurnOn}\" Command=\"{Binding TurnOnCommand}\"", xaml);

        // Without administrator rights the three groups are off, and the rows still say what they are.
        Assert.Equal(3, Count(xaml, "<StackPanel IsEnabled=\"{Binding NeedsAdmin, Converter={StaticResource InvertBool}}\">"));
        Assert.Equal(4, Count(xaml, "ToolTipService.ShowOnDisabled=\"True\""));
        Assert.Contains("Header=\"{x:Static t:Txt.DeckTitle}\" Tag=\"{Binding DeckCount}\"", xaml);
        Assert.Contains("Header=\"{x:Static t:Txt.TermTitle}\" Tag=\"{Binding TerminalState}\"", xaml);
    }

    [Fact]
    public void The_PIN_box_and_its_button_are_in_the_page_s_own_template()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "PhoneTemplates.xaml");
        var page = xaml[xaml.IndexOf("<DataTemplate DataType=\"{x:Type vm:PhonePageViewModel}\">", StringComparison.Ordinal)..];
        Assert.Equal(1, Count(xaml, "x:Name=\"TerminalPin\""));
        Assert.Equal(1, Count(xaml, "Command=\"{Binding SetPinCommand}\" CommandParameter=\"{Binding ElementName=TerminalPin}\""));
        // ElementName only finds the box from the same template: no row template may be open at the box or at the button.
        foreach (var mark in new[] { "x:Name=\"TerminalPin\"", "ElementName=TerminalPin" })
        {
            var upTo = page[..page.IndexOf(mark, StringComparison.Ordinal)];
            Assert.Equal(1, Count(upTo, "<DataTemplate") - Count(upTo, "</DataTemplate>"));
        }
    }

    static int Count(string text, string part) => text.Split(part).Length - 1;
}
