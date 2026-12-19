using System.Net;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Phone page's iPhone card with fakes: hidden unless built for it, the switch, and pairing only after the read-back matches.</summary>
public sealed partial class PhonePageTests
{
    sealed class FakeWeb(FakeService svc) : IPhoneWebService
    {
        public bool EngineListens = true;
        public string? Expected = "0123456789ABCDEF0123";
        public readonly List<string> Calls = new();
        public void TurnOn(DateTime now) { Calls.Add("on"); svc.State.WebEnabled = true; }
        public void TurnOff() { Calls.Add("off"); svc.State.WebEnabled = false; }
        public (List<IPAddress> Hosts, bool Current) Hosts() => ([IPAddress.Parse("192.168.1.20")], true);
        public WebOffer Offer(DateTime now) { Calls.Add("offer"); svc.State.ProfilePath = "x.mobileconfig"; return new WebOffer("http://192.168.1.20:47915/x.mobileconfig", 47915, now + PhoneWeb.ProfileWindow); }
        public void EndOffer() { Calls.Add("end"); svc.State.ProfilePath = null; }
        public Task<bool> EngineListensAsync(int port, TimeSpan wait) => Task.FromResult(EngineListens);
        public WebPairing? ReadBack(string? typed, int certificates, DateTime now)
        {
            Calls.Add($"check {typed} {certificates}");
            return certificates == 1 && PhoneWeb.ReadBackMatches(typed, Expected + "FFFF") ? new WebPairing("ABCDE-FGHJK", "https://192.168.1.20:47914/", now + PhoneApi.PairCodeLifetime) : null;
        }
    }

    [Fact]
    public async Task The_iphone_card_s_switch_is_off_by_default()
    {
        var svc = new FakeService();
        var web = new FakeWeb(svc);
        var page = new PhonePageViewModel(svc, () => Now) { WebService = web };
        await page.RefreshAsync();
        Assert.False(page.WebOn);
        Assert.Equal(Txt.PhoneWebOffText, page.WebStatus);
        Assert.Empty(web.Calls); // nothing turned on, offered or ended
    }

    // On the UI thread as in the window: from the pool, a wait could see WebOffering already set while the same step still drew the QR code.
    [Fact]
    public void Pairing_an_iphone_gives_a_code_only_after_the_read_back_matches() => AudioPageTests.OnStaAsync(async () =>
    {
        var svc = new FakeService();
        var web = new FakeWeb(svc);
        var page = new PhonePageViewModel(svc, () => Now) { WebService = web };
        await page.RefreshAsync();
        Assert.False(page.WebOn);
        Assert.False(page.WebPairCommand.CanExecute(null)); // off: nothing to pair with

        page.WebToggleCommand.Execute(null);
        // each wait also waits for the command to end (CanExecute again): the fake records a call on the pool before the page has its answer
        await WaitUntil(() => page.WebToggleCommand.CanExecute(null) && page.WebOn && Toasted().Any(t => t.Message == Txt.PhoneWebTurnedOn));

        page.WebPairCommand.Execute(null);
        await WaitUntil(() => page.WebOffering);
        Assert.Equal("http://192.168.1.20:47915/x.mobileconfig", page.WebLink);
        Assert.NotNull(page.WebQrImage);
        Assert.Equal(Txt.PhoneWebNoDownload, page.WebDownloads);
        Assert.Equal("", page.WebCodeText); // no code yet

        // wrong characters, then the right ones with two certificates: no code
        (page.WebReadBack, page.WebCount) = ("0123456789ABCDEF0124", "1");
        page.WebCheckCommand.Execute(null);
        await WaitUntil(() => page.WebCheckCommand.CanExecute(null) && page.WebError is not null);
        Assert.Equal(Txt.PhoneWebMismatch, page.WebError);
        Assert.True(page.WebOffering);
        (page.WebReadBack, page.WebCount) = ("01 23 45 67 89 ab cd ef 01 23", "2");
        page.WebCheckCommand.Execute(null);
        await WaitUntil(() => page.WebCheckCommand.CanExecute(null) && web.Calls.Count(c => c.StartsWith("check", StringComparison.Ordinal)) == 2);
        Assert.False(page.WebPaired);
        Assert.Equal("", page.WebCodeText);

        page.WebCount = "1";
        page.WebCheckCommand.Execute(null);
        await WaitUntil(() => page.WebPaired);
        Assert.Contains("ABCDE-FGHJK", page.WebCodeText);
        Assert.Equal("https://192.168.1.20:47914/", page.WebLink);
        Assert.Null(page.WebError);
    });

    [Fact]
    public async Task Nothing_is_offered_when_another_program_holds_the_profiles_port()
    {
        var svc = new FakeService();
        svc.State.WebEnabled = true;
        var web = new FakeWeb(svc) { EngineListens = false };
        var page = new PhonePageViewModel(svc, () => Now) { WebService = web };
        await page.RefreshAsync();
        page.WebPairCommand.Execute(null);
        await WaitUntil(() => web.Calls.Contains("end"));
        Assert.False(page.WebOffering);
        Assert.Null(page.WebQrImage);
        Assert.Contains(Toasted(), t => t.Message == Txt.PhoneWebNotEngine && t.Kind == ToastKind.Error);
    }

    [Fact]
    public async Task An_offer_left_by_a_closed_toolbox_is_ended_when_the_page_opens()
    {
        var svc = new FakeService();
        svc.State.WebEnabled = true;
        svc.State.ProfilePath = "left.mobileconfig";
        var web = new FakeWeb(svc);
        var page = new PhonePageViewModel(svc, () => Now) { WebService = web };
        await page.RefreshAsync();
        Assert.Equal(["end"], web.Calls);
        Assert.False(page.WebOffering);

        var none = new FakeWeb(svc);
        var again = new PhonePageViewModel(svc, () => Now) { WebService = none };
        await again.RefreshAsync();
        Assert.Empty(none.Calls); // nothing left: nothing to end
    }

    [Fact]
    public async Task A_web_device_has_no_terminal_switch()
    {
        var svc = new FakeService();
        svc.State.Devices.Add(new PhoneDevice { Id = "w", Name = "iPhone", ExpiresUtc = Now.AddDays(30), Web = true });
        svc.State.Devices.Add(new PhoneDevice { Id = "a", Name = "Pixel", ExpiresUtc = Now.AddDays(30) });
        var page = new PhonePageViewModel(svc, () => Now);
        await page.RefreshAsync();
        Assert.False(page.Devices.Single(d => d.Id == "w").CanTerminal);
        Assert.Equal($"iPhone ({Txt.PhoneWebDevice})", page.Devices.Single(d => d.Id == "w").Name);
        Assert.True(page.Devices.Single(d => d.Id == "a").CanTerminal);
    }
}
