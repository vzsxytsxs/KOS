using KosToolbox.Core.Phone;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The terminal's gate: its own switch, phones allowed one by one, a PIN kept only as a salted hash, wrong PINs counted and locked out.</summary>
public sealed class PhoneTerminalTests
{
    static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    static PhoneApiState State(bool on = true, bool allowed = true, string? pin = "482916")
    {
        var s = new PhoneApiState { TerminalEnabled = on, Devices = [new PhoneDevice { Id = "dev1", Name = "Pixel", Terminal = allowed }, new PhoneDevice { Id = "dev2", Name = "Other" }] };
        if (pin is not null) Assert.Null(PhoneTerminal.SetPin(s, pin));
        return s;
    }

    [Theory]
    [InlineData("12345")]          // too short
    [InlineData("1234567890123")]  // too long
    [InlineData("12345a")]
    [InlineData("１２３４５６")]      // full-width digits aren't ASCII digits
    [InlineData("")]
    [InlineData(null)]
    public void A_PIN_is_6_to_12_ASCII_digits(string? pin) => Assert.NotNull(PhoneTerminal.SetPin(new PhoneApiState(), pin));

    [Fact]
    public void Only_a_salted_hash_of_the_PIN_is_kept()
    {
        var a = State();
        var b = State();
        Assert.DoesNotContain("482916", a.TerminalPin);
        Assert.StartsWith($"pbkdf2-sha256${PhoneTerminal.Iterations}$", a.TerminalPin);
        Assert.NotEqual(a.TerminalPin, b.TerminalPin); // a new salt each time
    }

    [Fact]
    public void The_terminal_opens_only_when_on_for_an_allowed_phone_with_a_PIN_set()
    {
        Assert.Equal(PinResult.Ok, PhoneTerminal.CheckPin(State(), "dev1", "482916", Now));
        Assert.Equal(PinResult.Off, PhoneTerminal.CheckPin(State(on: false), "dev1", "482916", Now));
        Assert.Equal(PinResult.NotAllowed, PhoneTerminal.CheckPin(State(), "dev2", "482916", Now)); // paired, not allowed
        Assert.Equal(PinResult.NotAllowed, PhoneTerminal.CheckPin(State(), "nope", "482916", Now));
        Assert.Equal(PinResult.NoPin, PhoneTerminal.CheckPin(State(pin: null), "dev1", "", Now));
        Assert.Equal(PinResult.Wrong, PhoneTerminal.CheckPin(State(), "dev1", "482917", Now));
        Assert.Equal(PinResult.Wrong, PhoneTerminal.CheckPin(State(), "dev1", null, Now));
    }

    [Fact]
    public void Wrong_PINs_are_counted_and_lock_the_phone_out_even_with_the_right_one()
    {
        var s = State();
        for (var i = 0; i < PhoneTerminal.MaxPinFailures - 1; i++) Assert.Equal(PinResult.Wrong, PhoneTerminal.CheckPin(s, "dev1", "000000", Now));
        Assert.Equal(PhoneTerminal.MaxPinFailures - 1, s.Devices[0].PinFailures); // kept in the state: a reconnection doesn't reset it
        Assert.Equal(PinResult.Wrong, PhoneTerminal.CheckPin(s, "dev1", "000000", Now));
        Assert.Equal(PinResult.Locked, PhoneTerminal.CheckPin(s, "dev1", "482916", Now));
        Assert.Equal(PinResult.Locked, PhoneTerminal.CheckPin(s, "dev1", "482916", Now + PhoneTerminal.LockTime - TimeSpan.FromSeconds(1)));
        Assert.Equal(PinResult.Ok, PhoneTerminal.CheckPin(s, "dev1", "482916", Now + PhoneTerminal.LockTime));
    }

    [Fact]
    public void A_right_PIN_clears_the_count_and_a_new_PIN_clears_every_lock()
    {
        var s = State();
        PhoneTerminal.CheckPin(s, "dev1", "000000", Now);
        Assert.Equal(PinResult.Ok, PhoneTerminal.CheckPin(s, "dev1", "482916", Now));
        Assert.Equal(0, s.Devices[0].PinFailures);
        for (var i = 0; i < PhoneTerminal.MaxPinFailures; i++) PhoneTerminal.CheckPin(s, "dev1", "000000", Now);
        Assert.Equal(PinResult.Locked, PhoneTerminal.CheckPin(s, "dev1", "482916", Now));
        Assert.Null(PhoneTerminal.SetPin(s, "7777777"));
        Assert.Equal(PinResult.Ok, PhoneTerminal.CheckPin(s, "dev1", "7777777", Now));
    }

    [Fact]
    public void A_session_stays_only_while_on_and_allowed_and_revoking_the_phone_ends_it()
    {
        var s = State();
        Assert.True(PhoneTerminal.StillAllowed(s, "dev1"));
        s.Devices[0].Terminal = false;
        Assert.False(PhoneTerminal.StillAllowed(s, "dev1"));
        s = State();
        s.TerminalEnabled = false;
        Assert.False(PhoneTerminal.StillAllowed(s, "dev1"));
        s = State();
        PhoneApi.Revoke(s, "dev1");
        Assert.False(PhoneTerminal.StillAllowed(s, "dev1"));
    }

    [Theory]
    [InlineData("dir", true)]
    [InlineData("echo\thi", true)]
    [InlineData("", true)]                  // Enter
    [InlineData("dir\r\ndel *", false)]     // one line only
    [InlineData("a\u001b[2J", false)]
    [InlineData("a\0b", false)]
    public void A_terminal_line_is_one_line_without_control_characters(string text, bool ok) => Assert.Equal(ok, PhoneTerminal.CleanCommand(text) is not null);

    [Fact]
    public void A_terminal_line_is_bounded() => Assert.Null(PhoneTerminal.CleanCommand(new string('a', PhoneTerminal.MaxCommand + 1)));

    [Fact]
    public void History_lines_are_read_back_with_their_fields()
    {
        var line = PhoneTerminal.Parse("2026-12-06T12:00:00Z\tPixel\tdev1\tdir C:\\");
        Assert.Equal(new PhoneTerminal.HistoryLine(Now, "Pixel", "dev1", "dir C:\\"), line);
        Assert.Null(PhoneTerminal.Parse("not a line"));
    }

    [Fact]
    public void The_history_keeps_ten_files_and_is_read_while_it_is_written()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "h.log");
            for (var i = 0; i < 40; i++) PhoneTerminal.Append(path, "Pixel", "dev1", $"line {i}\twith a tab", Now, fileBytes: 100);
            Assert.Equal(PhoneTerminal.HistoryFiles, Directory.GetFiles(dir).Length); // h.log and h.log.1 to .9
            using (new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) // the engine writing it
                Assert.Equal("line 39\twith a tab", PhoneTerminal.ReadLast(path, 1).Single().What);
            var kept = Enumerable.Range(1, PhoneTerminal.HistoryFiles - 1).Reverse().SelectMany(n => PhoneTerminal.ReadLast($"{path}.{n}", 100))
                .Concat(PhoneTerminal.ReadLast(path, 100)).Select(l => l.What).ToList();
            Assert.Equal(kept.Distinct().Count(), kept.Count);            // nothing written twice
            Assert.Equal("line 39\twith a tab", kept[^1]);                  // in order, oldest file first
            Assert.True(kept.Count >= PhoneTerminal.HistoryFiles);          // ten files' worth kept
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(false, 0, true, true, 1, null)]                  // UAC off (this PC's own reading): opens, as a full administrator's account (user's decision 2026-12-13)
    [InlineData(false, 5, true, true, 1, null)]                  // ... whatever ConsentPromptBehaviorAdmin was left at
    [InlineData(false, 5, false, false, 0, "term-failed")]       // ... but nobody signed in
    [InlineData(false, 0, true, false, 3, "term-admin-account")] // UAC turned off, not restarted yet: the split token, elevating silently
    [InlineData(false, 0, true, true, 2, "term-uac-off")]        // ... with Explorer elevated
    [InlineData(false, 5, true, false, 1, null)]                 // a standard account with UAC off: opens, not as an administrator
    [InlineData(true, 5, true, true, 2, "term-uac-off")]        // UAC on, Explorer elevated (built-in Administrator, unfiltered): still refused
    [InlineData(true, 5, true, false, 3, "term-admin-account")] // an administrator at UAC's default
    [InlineData(true, 0, true, false, 3, "term-admin-account")] // ... at "Never notify": RunAs elevates silently
    [InlineData(true, -1, true, false, 3, "term-admin-account")]
    [InlineData(true, 2, true, false, 3, null)]                  // ... at "Always notify"
    [InlineData(true, 5, true, false, 1, null)]                  // a standard account
    [InlineData(true, 5, false, false, 0, "term-failed")]        // nobody signed in
    public void The_terminal_opens_for_a_standard_account_an_administrator_at_Always_notify_or_with_UAC_off(bool uac, int consent, bool found, bool elevated, int type, string? problem) =>
        Assert.Equal(problem, PhoneTerminal.AccountProblem(new(uac, consent, found, elevated, type)));

    [Theory]
    [InlineData(false, 0, true, true, 1, true)]    // UAC off, an administrator (this PC): the warning
    [InlineData(false, 5, true, false, 1, false)]  // UAC off, a standard account
    [InlineData(false, 0, true, false, 3, false)]  // UAC off, not restarted yet: refused, so no warning
    [InlineData(true, 2, true, false, 3, false)]   // UAC on at "Always notify"
    [InlineData(false, 0, false, false, 0, false)] // nobody signed in
    public void The_toolbox_warns_only_when_the_terminal_opens_for_a_full_administrator(bool uac, int consent, bool found, bool elevated, int type, bool warn) =>
        Assert.Equal(warn, PhoneTerminal.OpensAsAdministrator(new(uac, consent, found, elevated, type)));

    [Theory]
    [InlineData(false, 0, true, true, 1, true)]    // UAC off, an administrator (this PC)
    [InlineData(false, 0, true, false, 3, true)]   // UAC off, not restarted yet: still the split token
    [InlineData(true, 5, true, false, 3, true)]    // UAC on, an administrator's filtered token
    [InlineData(true, 5, true, true, 2, true)]     // UAC on, Explorer elevated
    [InlineData(false, 0, false, false, 0, true)]  // nobody signed in: not read, so counted as one
    [InlineData(false, 5, true, false, 1, false)]  // UAC off, a standard account
    [InlineData(true, 5, true, false, 1, false)]   // UAC on, a standard account
    public void An_account_is_an_administrator_s_when_elevated_or_split(bool uac, int consent, bool found, bool elevated, int type, bool admin) =>
        Assert.Equal(admin, PhoneTerminal.AdministratorAccount(new(uac, consent, found, elevated, type)));

    [Fact]
    public void Only_a_DWORD_0_in_EnableLUA_is_UAC_off()
    {
        Assert.False(PhoneTerminal.UacOnFrom(0));
        Assert.True(PhoneTerminal.UacOnFrom(1));
        Assert.True(PhoneTerminal.UacOnFrom(null));  // missing
        Assert.True(PhoneTerminal.UacOnFrom("0"));   // a string, not a DWORD
        Assert.True(PhoneTerminal.UacOnFrom(0L));    // a QWORD
    }

    [Fact]
    public void This_PC_s_account_is_read() => Assert.True(PhoneTerminal.ReadAccount().Found || Environment.GetEnvironmentVariable("CI") is not null);
}