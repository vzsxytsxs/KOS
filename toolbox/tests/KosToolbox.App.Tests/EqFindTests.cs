using System.Net;
using System.IO;
using System.Net.Http;
using System.Text;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// Equalizer › Find my headphones on a device (EqualizerPage.cs), with a fake handler in place of the network: nothing is asked before
/// the click, the list once per run, the search on the PC, the model's file on Add, a profile named after the model; a refused answer
/// adds nothing and says why. Import a correction file goes through the same checks.
/// </summary>
public sealed class EqFindTests
{
    const string List =
        "- [Sennheiser HD 600](./oratory1990/over-ear/Sennheiser%20HD%20600) by oratory1990\n" +
        "- [Sennheiser HD 650](./oratory1990/over-ear/Sennheiser%20HD%20650) by oratory1990\n";
    const string Correction = "Preamp: -6.3 dB\nFilter 1: ON LSC Fc 105 Hz Gain 6.5 dB Q 0.70\nFilter 2: ON PK Fc 125 Hz Gain -2.7 dB Q 0.55\n";

    sealed class Fake(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<Uri> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            lock (Asked) Asked.Add(request.RequestUri!);
            return Task.FromResult(answer(request.RequestUri!));
        }
    }

    static HttpResponseMessage Text(string body) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) { Headers = { ContentType = new("text/plain") } } };

    static readonly AudioFormat F16 = new(44100, 16, 16, 2);
    const string Play = "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}", Mic = "{0.0.1.00000000}.{11111111-2222-3333-4444-666666666666}";

    [Fact]
    public void NothingIsAskedBeforeTheClick_TheListOnce_TheModelsFileOnAdd_ItBecomesAProfileNamedAfterTheModel()
    {
        var (list, journal, status, load, admin, handler) = (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus,
            EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin, EqDeviceViewModel.Handler);
        var file = Correction;
        var fileAnswer = (Func<HttpResponseMessage>)(() => Text(file));
        var fake = new Fake(u => u == HeadphoneCorrections.ListUrl ? Text(List) : fileAnswer());
        try
        {
            EqDeviceViewModel.ForgetModels();
            EqualizerPageViewModel.IsAdmin = () => true;
            EqualizerPageViewModel.ListDevices = () =>
            [
                new(Play, "Headphones", AudioFlow.Playback, true, true, 0.5f, false, F16, true, true, false),
                new(Mic, "Microphone", AudioFlow.Recording, true, true, 0.8f, false, F16, true, false, false),
            ];
            EqualizerPageViewModel.JournalEndpoints = () => [];
            EqualizerPageViewModel.ReadStatus = _ => new EqStatus(EqDeviceState.Off, null, false);
            EqualizerPageViewModel.LoadConfig = () => new EqConfig();
            EqDeviceViewModel.Handler = () => fake;
            EqDeviceViewModel.ListHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(List))); // the fake list is the pinned one
            AudioPageTests.OnStaAsync(async () =>
            {
                var page = new EqualizerPageViewModel();
                await page.RefreshAsync();
                var d = page.Devices.Single(x => x.Id == Play);
                Assert.True(d.CanFind);
                Assert.False(page.Devices.Single(x => x.Id == Mic).CanFind); // a microphone has no headphones to correct
                Assert.Empty(fake.Asked);                                     // opening the page asks nothing

                await d.FindAsync();
                Assert.Equal([HeadphoneCorrections.ListUrl], fake.Asked);    // the click: the list, and nothing else
                Assert.True(d.IsFinding);
                Assert.Equal(Txt.EqFindTypeModel(2), d.FindStatus);
                d.FindQuery = "hd 650";                                       // the search runs here
                Assert.Equal(["Sennheiser HD 650"], d.FindResults.Select(m => m.Name));
                Assert.Equal("Sennheiser HD 650", d.FindPick?.Name);         // the only match is the choice
                Assert.Single(fake.Asked);
                d.FindQuery = "zzz";
                Assert.Equal(Txt.EqFindNone, d.FindStatus);
                Assert.Null(d.FindPick);
                await d.FindAsync();
                Assert.Single(fake.Asked);                                    // the list is asked once per run

                d.FindQuery = "650";
                await d.AddCorrectionAsync();
                Assert.Equal(2, fake.Asked.Count);
                Assert.Equal(HeadphoneCorrections.FileUrl(d.FindPick!), fake.Asked[1]); // the chosen model's file, on the fixed host
                var saved = page.Config!.Devices.Single(x => x.EndpointId == Play);
                var profile = saved.Profiles.Single();
                Assert.Equal(("Sennheiser HD 650", "Sennheiser HD 650", -6.3, 2), (profile.Name, saved.Active, profile.Preamp, profile.Bands.Count));
                Assert.False(d.IsFinding);                                    // added: the search closes

                // refused answers add nothing and say why, in the search
                await d.FindAsync();
                file = "Filter 1: ON PK Fc 1000 Hz Gain 40 dB Q 1";          // out of the limits
                await d.AddCorrectionAsync();
                Assert.StartsWith("Not imported:", d.FindStatus);
                file = "Filter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1";           // within the limits, but louder: a download may only lower
                await d.AddCorrectionAsync();
                Assert.Contains("louder", d.FindStatus);
                fileAnswer = () => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/x") } };
                await d.AddCorrectionAsync();
                Assert.Contains("evil.example", d.FindStatus);
                Assert.Single(saved.Profiles);
                Assert.True(d.IsFinding);
                await page.SettleAsync();
            });
        }
        finally
        {
            (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin, EqDeviceViewModel.Handler) =
                (list, journal, status, load, admin, handler);
            EqDeviceViewModel.ForgetModels();
            EqDeviceViewModel.ListHash = HeadphoneCorrections.ListSha256;
            File.Delete(EqConfig.FilePath);
        }
    }

    [Fact]
    public void AListThatFailsSaysWhy_AddsNothing_AndTheNextClickAsksAgain()
    {
        var (list, journal, status, load, admin, handler) = (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus,
            EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin, EqDeviceViewModel.Handler);
        var answer = (Func<HttpResponseMessage>)(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var fake = new Fake(_ => answer());
        try
        {
            EqDeviceViewModel.ForgetModels();
            EqualizerPageViewModel.IsAdmin = () => true;
            EqualizerPageViewModel.ListDevices = () => [new(Play, "Headphones", AudioFlow.Playback, true, true, 0.5f, false, F16, true, true, false)];
            EqualizerPageViewModel.JournalEndpoints = () => [];
            EqualizerPageViewModel.ReadStatus = _ => new EqStatus(EqDeviceState.Off, null, false);
            EqualizerPageViewModel.LoadConfig = () => new EqConfig();
            EqDeviceViewModel.Handler = () => fake;
            AudioPageTests.OnStaAsync(async () =>
            {
                var page = new EqualizerPageViewModel();
                await page.RefreshAsync();
                var d = page.Devices.Single();
                await d.FindAsync();                                          // the server fails
                Assert.Contains("503", d.FindStatus);
                Assert.False(d.IsFetching);                                   // the buttons are back
                Assert.Empty(d.FindResults);
                answer = () => Text("- [Not the pinned list](./a/b/c)\n");   // an answer that isn't the pinned list
                await d.FindAsync();
                Assert.Contains("isn't the one", d.FindStatus);
                Assert.Equal(2, fake.Asked.Count);                            // nothing kept from a refused answer: the next click asks again
                Assert.Empty(page.Config!.Devices.SelectMany(x => x.Profiles));
                await page.SettleAsync();
            });
        }
        finally
        {
            (EqualizerPageViewModel.ListDevices, EqualizerPageViewModel.JournalEndpoints, EqualizerPageViewModel.ReadStatus, EqualizerPageViewModel.LoadConfig, EqualizerPageViewModel.IsAdmin, EqDeviceViewModel.Handler) =
                (list, journal, status, load, admin, handler);
            EqDeviceViewModel.ForgetModels();
            File.Delete(EqConfig.FilePath);
        }
    }

    [Fact]
    public void TheHeadphonesRowSaysWhatLeavesThePcBeforeTheClick_AndImportACorrectionFileIsTheSameImport()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "EqualizerTemplates.xaml");
        var card = xaml[xaml.IndexOf("Text=\"{x:Static t:Txt.EqFindTitle}\"", StringComparison.Ordinal)..];
        card = card[..card.IndexOf("</Border>", StringComparison.Ordinal)];
        Assert.Contains("Text=\"{x:Static t:Txt.EqFindNote}\"", card);                // in sight, not behind the click
        Assert.Contains("Command=\"{Binding ImportFileCommand}\" ToolTip=\"{x:Static t:Txt.EqImportCorrectionTip}\"", xaml);
        foreach (var said in new[] { "raw.githubusercontent.com", "HTTPS", "AutoEq", "only when you click" })
            Assert.Contains(said, Txt.EqFindNote, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Text=\"{x:Static t:Txt.AboutHeadphones}\"", AntiCheatViewModelTests.Source("Views", "Templates.xaml")); // the credit, in Settings › About
        var model = AntiCheatViewModelTests.Source("ViewModels", "EqualizerPage.cs");
        Assert.Contains("Import(EqImport.Accept(bytes, MaxImportBytes), name, pasted: false);", model);
        Assert.Contains("Import(EqImport.Accept(_pasteText), Txt.EqImportedName, pasted: true)", model);
        Assert.Contains("var read = EqImport.Accept(bytes, HeadphoneCorrections.MaxFileBytes);", model);
    }
}
