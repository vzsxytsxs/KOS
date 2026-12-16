using System.IO;
using System.Net;
using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>What the Phone page's iPhone card reads and changes (fakes in the view-model tests).</summary>
public interface IPhoneWebService
{
    /// <summary><see cref="PhoneWeb.Built"/>: false in every published build until the iPhone checks pass; the card isn't shown then.</summary>
    bool Built { get; }
    void TurnOn(DateTime now);
    void TurnOff();
    (List<IPAddress> Hosts, bool Current) Hosts();
    WebOffer Offer(DateTime now);
    void EndOffer();
    /// <summary>Waits up to <paramref name="wait"/> for the port to listen; then whether KOS Engine is who listens.</summary>
    Task<bool> EngineListensAsync(int port, TimeSpan wait);
    WebPairing? ReadBack(string? typed, int certificates, DateTime now);
}

sealed class RealPhoneWebService : IPhoneWebService
{
    public bool Built => PhoneWeb.Built;
    public void TurnOn(DateTime now) => PhoneWebControl.TurnOn(now);
    public void TurnOff() => PhoneWebControl.TurnOff();
    public (List<IPAddress> Hosts, bool Current) Hosts() => PhoneWebControl.Hosts();
    public WebOffer Offer(DateTime now) => PhoneWebControl.Offer(now);
    public void EndOffer() => PhoneWebControl.EndOffer();
    public WebPairing? ReadBack(string? typed, int certificates, DateTime now) => PhoneWebControl.ReadBack(typed, certificates, now);

    public async Task<bool> EngineListensAsync(int port, TimeSpan wait)
    {
        var until = DateTime.UtcNow + wait;
        while (!PhoneControl.Listening(port) && DateTime.UtcNow < until) await Task.Delay(200);
        return PhoneWebControl.ListenerIsEngine(port);
    }
}

/// <summary>
/// The iPhone card (docs/phone-api.md, Web page): the web page's own switch, then "Pair iPhone": (1) the profile's QR code while the engine
/// offers it, with who downloaded it; (2) the read-back of the authority's SHA-256 and the number of certificates, typed from the iPhone;
/// (3) only when both match, the pairing code and the page's QR code. Shown only in a build made for it.
/// </summary>
public sealed partial class PhonePageViewModel
{
    public enum WebStep { None, Offer, Paired }

    IPhoneWebService _web = new RealPhoneWebService();
    WebStep _webStep;
    WebOffer? _offer;
    WebPairing? _webPairing;
    ImageSource? _webQr;
    string? _readBack, _count, _webError;
    (List<IPAddress> Hosts, bool Current) _webHosts = ([], true);

    /// <summary>The tests' fake; set right after construction.</summary>
    internal IPhoneWebService WebService { set => _web = value; }

    ICommand? _webToggle, _webRenew, _webPair, _webCancel, _webCheck;
    public ICommand WebToggleCommand => _webToggle ??= new AsyncCommand(() => WebSwitchAsync(!WebOn), () => !_busy && !NeedsAdmin);
    public ICommand WebRenewCommand => _webRenew ??= new AsyncCommand(() => WebSwitchAsync(true), () => !_busy && WebOn);
    public ICommand WebPairCommand => _webPair ??= new AsyncCommand(OfferAsync, () => !_busy && WebOn && _webStep == WebStep.None);
    public ICommand WebCancelCommand => _webCancel ??= new AsyncCommand(CancelOfferAsync, () => !_busy && _webStep != WebStep.None);
    public ICommand WebCheckCommand => _webCheck ??= new AsyncCommand(CheckAsync, () => !_busy && _webStep == WebStep.Offer);

    public bool WebBuilt => _web.Built;
    public bool WebOn => _state.WebEnabled;
    public string WebToggleText => WebOn ? Txt.PhoneWebTurnOff : Txt.PhoneWebTurnOn;
    public string WebStatus => !WebOn ? Txt.PhoneWebOffText
        : Txt.PhoneWebOnText(_state.WebPort, _webListening, string.Join(", ", _webHosts.Hosts));
    public bool WebHostsChanged => WebOn && !_webHosts.Current;
    public bool WebOffering => _webStep == WebStep.Offer;
    public bool WebPaired => _webStep == WebStep.Paired;
    public ImageSource? WebQrImage { get => _webQr; private set => Set(ref _webQr, value); }
    public string? WebLink => _webStep == WebStep.Offer ? _offer?.Link : _webPairing?.Link;
    public string WebOfferHelp => _offer is { } o ? Txt.PhoneWebStep1Help(o.UntilUtc.ToLocalTime()) : "";
    public string WebDownloads => _state.ProfileDownloads.Count == 0 ? Txt.PhoneWebNoDownload : Txt.PhoneWebDownloads(_state.ProfileDownloads);
    public string? WebReadBack { get => _readBack; set => Set(ref _readBack, value); }
    public string? WebCount { get => _count; set => Set(ref _count, value); }
    public string? WebError { get => _webError; private set => Set(ref _webError, value); }
    public string WebCodeText => _webPairing is { } p ? Txt.PhoneWebCode(p.Code, p.ExpiresUtc.ToLocalTime()) : "";
    bool _webListening, _leftOverEnded;

    /// <summary>The card's read-back after each refresh (the 3 s timer too: the downloads list follows the engine).</summary>
    async Task RefreshWebAsync()
    {
        if (!WebBuilt) return;
        if (!_leftOverEnded && _webStep == WebStep.None && _state.ProfilePath is not null)
        {
            _leftOverEnded = true; // an offer of a toolbox that closed or crashed meanwhile: its rule would stay open
            await CancelOfferAsync(force: true);
        }
        _webHosts = WebOn ? await Task.Run(_web.Hosts) : ([], true);
        _webListening = WebOn && PhoneControl.Listening(_state.WebPort);
        if (_webStep == WebStep.Offer && _offer is { } o && o.UntilUtc <= _now()) await CancelOfferAsync(); // the window ended
        ShowWeb();
    }

    void ShowWeb()
    {
        foreach (var name in new[] { nameof(WebOn), nameof(WebToggleText), nameof(WebStatus), nameof(WebHostsChanged), nameof(WebOffering), nameof(WebPaired), nameof(WebLink), nameof(WebOfferHelp), nameof(WebDownloads), nameof(WebCodeText) })
            Raise(name);
        CommandManager.InvalidateRequerySuggested();
    }

    async Task WebSwitchAsync(bool on)
    {
        _busy = true;
        try
        {
            if (on) await Task.Run(() => _web.TurnOn(_now()));
            else await Task.Run(_web.TurnOff);
            SetWebStep(WebStep.None);
            _state = await Task.Run(_svc.Load);
            Toasts.Show(on ? Txt.PhoneWebTurnedOn : Txt.PhoneWebTurnedOff, ToastKind.Success);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException or System.Security.Cryptography.CryptographicException)
        {
            Log.Error("Phone web page: turning it on or off failed", ex);
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        finally
        {
            _busy = false;
            await RefreshWebAsync();
        }
    }

    async Task OfferAsync()
    {
        _busy = true;
        try
        {
            var offer = await Task.Run(() => _web.Offer(_now()));
            // the QR code points at the port only once KOS Engine is the one listening there (a program of the user could take it first)
            if (!await _web.EngineListensAsync(offer.Port, TimeSpan.FromSeconds(5)))
            {
                await Task.Run(_web.EndOffer);
                Toasts.Show(Txt.PhoneWebNotEngine, ToastKind.Error);
                return;
            }
            _offer = offer;
            (WebReadBack, WebCount, WebError) = (null, null, null);
            _state = await Task.Run(_svc.Load);
            SetWebStep(WebStep.Offer);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        finally
        {
            _busy = false;
            ShowWeb();
        }
    }

    async Task CheckAsync()
    {
        _busy = true;
        try
        {
            var count = int.TryParse(WebCount?.Trim(), out var n) ? n : -1;
            var pairing = await Task.Run(() => _web.ReadBack(WebReadBack, count, _now()));
            if (pairing is null) { WebError = Txt.PhoneWebMismatch; return; }
            (_webPairing, WebError) = (pairing, null);
            _state = await Task.Run(_svc.Load);
            SetWebStep(WebStep.Paired);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        finally
        {
            _busy = false;
            ShowWeb();
        }
    }

    async Task CancelOfferAsync() => await CancelOfferAsync(force: false);

    async Task CancelOfferAsync(bool force)
    {
        try { if (force || _webStep == WebStep.Offer) await Task.Run(_web.EndOffer); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            Toasts.Show(Txt.PhoneFailed(ex.Message), ToastKind.Error);
        }
        SetWebStep(WebStep.None);
        ShowWeb();
    }

    void SetWebStep(WebStep step)
    {
        _webStep = step;
        if (step == WebStep.None) (_offer, _webPairing, WebReadBack, WebCount, WebError) = (null, null, null, null, null);
        WebQrImage = WebLink is { } link ? Render(QrCode.Encode(link)) : null;
    }
}
