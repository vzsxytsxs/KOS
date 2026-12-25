using System.IO;
using System.Text.Json;
using System.Windows.Media;
using KosGovernor.Core;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Games page with a fake host: search and sort, a game's page and Every game (the same tabs; a game keeps only what differs),
/// each value inherited, own or put back, the counts on the tabs and the grid, Every game writing each file it edits, a game's values per
/// device and the old one-for-every-device values converted, RivaTuner's state, and the reasons an option is unavailable. Nothing on the system.</summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed class GamesPageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public GamesPageTests() => Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    public void Dispose() => Toasts.Observer = null;

    static readonly GameDevice Mouse = new(0x1532, 0x00B6, "Mouse A", "Mouse", 100, 30000, [500, 1000, 2000], [LightingEffect.Static, LightingEffect.Spectrum], true, false);
    static readonly GameDevice Mouse2 = new(0x046D, 0xC547, "Mouse B", "Mouse", 100, 25600, [1000, 2000], [], false, false);

    static string PeripheralFile(params GamemodePeripheralEntry[] devices) => JsonSerializer.Serialize(new GamemodePeripheral { Devices = [.. devices] }, KosJson.Default.GamemodePeripheral);
    static GamemodePeripheralEntry Entry(GameDevice d) => new() { VendorId = d.VendorId, ProductId = d.ProductId, Name = d.Name };

    sealed class FakeHost : IGamesHost
    {
        public GameLibraryFile? File = new()
        {
            Games =
            [
                new LibraryGame { Id = "steam:730", Launcher = "Steam", Name = "Counter-Strike 2", Folder = @"C:\nowhere\cs2", Programs = ["cs2"], LastPlayed = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) },
                new LibraryGame { Id = "riot:valorant.live", Launcher = "Riot", Name = "VALORANT", Folder = @"C:\nowhere\valorant", LastPlayed = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc) },
                new LibraryGame { Id = "epic:abc", Launcher = "Epic", Name = "Alan Wake 2", Folder = @"C:\nowhere\aw2", Programs = ["alanwake2"] },
            ],
        };
        public string Config = JsonSerializer.Serialize(new GovernorConfig(), GovernorJson.Default.GovernorConfig);
        public List<string> Calls = [];
        public string? Vibrance, Hdr, GpuWhy;
        public bool FailSave, NoProfiles, Admin = true;
        public GameLibraryFile? Library() => File;
        public GovernorConfig LoadGovernor() => JsonSerializer.Deserialize(Config, GovernorJson.Default.GovernorConfig)!;
        public void SaveGovernor(GovernorConfig config)
        {
            if (FailSave) throw new IOException("disk full");
            if (Validation.GameSettingsProblems(config).FirstOrDefault() is { } problem) throw new InvalidOperationException(problem);
            Config = JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig);
            Calls.Add("save");
        }
        public GovernorConfig Saved => LoadGovernor();
        public (IReadOnlyList<string> Names, string? Unavailable) GpuProfiles() => (GpuWhy is null && !NoProfiles ? ["Quiet", "Fast"] : [], GpuWhy);
        public void SetGameGpu(string program, string? profile) => Calls.Add($"gpu {program} {profile ?? "-"}");
        public string? VibranceUnavailable() => Vibrance;
        public string? HdrUnavailable() => Hdr;
        public IReadOnlyList<string> EqualizerProfiles() => ["Footsteps"];
        public IReadOnlyList<DisplayModeSetting> DisplayModes() => [new() { Width = 1280, Height = 960, RefreshHz = 144 }];
        public string? Start(LaunchCommand command) { Calls.Add($"start {command.Program} {command.Arguments}"); return null; }
        public void OpenFolder(string folder) => Calls.Add("open " + folder);
        public void WakeEngine() => Calls.Add("wake");
        public List<string> Images = [];
        public Task<ImageSource?> Image(LibraryGame game) { lock (Images) Images.Add(game.Id); return Task.FromResult<ImageSource?>(null); }
        public string? PickedImage, ImageWhy;
        public HashSet<string> OwnImages = [];
        public string? PickImage() => PickedImage;
        public string? SetOwnImage(LibraryGame game, string? path)
        {
            Calls.Add($"set image {game.Id} {path ?? "-"}");
            if (ImageWhy is not null) return ImageWhy;
            if (path is null) OwnImages.Remove(game.Id); else OwnImages.Add(game.Id);
            return null;
        }
        public bool HasOwnImage(LibraryGame game) => OwnImages.Contains(game.Id);
        public string? Picked;
        public string? PickProgram(string? folder) => Picked;
        public GameHistoryFile HistoryFile = new();
        public GameHistoryFile History() => HistoryFile;
        // Every game's files
        public (string? On, string? Off) Gpu;
        public (string? On, string? Off) GamemodeGpu() => Gpu;
        public void SetGamemodeGpu(string? on, string? off) { Gpu = (on, off); Calls.Add($"gamemode gpu {on ?? "-"} {off ?? "-"}"); }
        public List<GameDevice> Connected = [Mouse];
        public IReadOnlyList<GameDevice> Devices() => Connected;
        public string? Peripherals; // gamemode-peripheral.json as written
        public GamemodePeripheral? PeripheralConfig() => Peripherals is null ? null : JsonSerializer.Deserialize(Peripherals, KosJson.Default.GamemodePeripheral);
        public void SavePeripheralConfig(GamemodePeripheral config) { Peripherals = JsonSerializer.Serialize(config, KosJson.Default.GamemodePeripheral); Calls.Add("peripherals"); }
        public GamemodePeripheral? SavedPeripherals => PeripheralConfig();
        public List<EqOutput> Outputs = [new("{out-1}", "Headphones", ["Flat", "Footsteps"], null)];
        public IReadOnlyList<EqOutput> EqOutputs() => Outputs;
        public void SetEqGamemode(IReadOnlyDictionary<string, string?> byEndpoint)
        {
            foreach (var (id, profile) in byEndpoint) Calls.Add($"eq {id} {profile ?? "-"}");
            Outputs = Outputs.Select(o => byEndpoint.TryGetValue(o.EndpointId, out var p) ? o with { Gamemode = p } : o).ToList();
        }
        public (bool Installed, bool Running) RtssState = (true, true);
        public (bool Installed, bool Running) Rtss() => RtssState;
        public string? RtssWhy;
        public string? StartRtss() { Calls.Add("start rtss"); return RtssWhy; }
        public bool IsAdmin => Admin;
        public void OpenGovernor() => Calls.Add("governor");
        public LowLatency? Latency = Core.Gpu.LowLatency.Default;
        public string? LatencyWhy;
        public LowLatency[] Offers = [Core.Gpu.LowLatency.Default, Core.Gpu.LowLatency.On, Core.Gpu.LowLatency.Ultra];
        public (LowLatency Now, IReadOnlyList<LowLatency> Offers)? LowLatency(string program) => Latency is { } now ? (now, Offers) : null;
        public void SetLowLatency(string program, LowLatency mode)
        {
            Calls.Add($"latency {program} {mode}");
            if (LatencyWhy is not null) throw new InvalidOperationException(LatencyWhy);
            Latency = mode;
        }
        public GameAntiCheatState AntiCheatNow = new(KosToolbox.Core.SystemInfo.AntiCheatMode.Auto, new([], null), []);
        public GameAntiCheatState AntiCheat(LibraryGame game) => AntiCheatNow;
    }

    static async Task<(GamesPageViewModel Page, FakeHost Host)> Open(FakeHost? host = null)
    {
        host ??= new FakeHost();
        var page = new GamesPageViewModel(host);
        await page.RefreshAsync();
        return (page, host);
    }

    static async Task<GameSettingsPage> Game(GamesPageViewModel page, string name)
    {
        await page.OpenAsync(page.Tiles.Single(t => t.Name == name));
        return page.Detail!;
    }

    static async Task<GameSettingsPage> Every(GamesPageViewModel page)
    {
        await page.OpenEveryGameAsync();
        return page.Detail!;
    }

    static GameTab Tab(GameSettingsPage p, string key) => p.Tabs.Single(t => t.Key == key);
    static T Field<T>(GameSettingsPage p, string key, string label, int card = 0) where T : GameField =>
        Tab(p, key).Groups[card].Fields.OfType<T>().Single(f => f.Label == label);
    static void Pick(ChoiceField f, object value) => f.Selected = f.Choices.Single(c => ChoiceField.Same(c.Value, value));
    static string[] Names(GamesPageViewModel page) => page.Tiles.Select(t => t.Name).ToArray();
    static void Configure(FakeHost host, Action<GovernorConfig> change)
    {
        var c = host.LoadGovernor();
        change(c);
        host.Config = JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig);
    }

    // ---------- NVIDIA low latency ----------

    [Fact]
    public async Task LowLatencyIsWrittenToTheDriverOnlyWhenItChangedAndNeverToTheConfig()
    {
        var (page, host) = await Open();
        var p = await Game(page, "Counter-Strike 2");
        p.Save();
        Assert.DoesNotContain(host.Calls, c => c.StartsWith("latency"));
        var f = Field<ChoiceField>(p, "performance", Txt.GameLowLatencyLabel);
        Assert.Contains("DirectX 9 and 11", Tab(p, "performance").Note);
        Assert.DoesNotContain("Control Panel", Tab(p, "performance").Note);
        Pick(f, LowLatency.Ultra);
        Assert.Equal(1, p.PendingCount);
        Assert.Equal(0, p.OwnCount);
        p.Save();
        await p.Driving;
        Assert.Contains("latency cs2 Ultra", host.Calls);
        Assert.Null(host.Saved.AutoGamemode.PerGame);
        f.Reset();
        p.Save();
        await p.Driving;
        Assert.Contains("latency cs2 Default", host.Calls);

        f = Field<ChoiceField>(p, "performance", Txt.GameLowLatencyLabel); // read again: Default can put back a mode set before
        Pick(f, LowLatency.On);
        p.Save();
        await p.Driving;
        host.Calls.Clear();
        p.ResetAllCommand.Execute(null); // "Put everything back to default" is this one too
        await p.Driving;
        Assert.Contains("latency cs2 Default", host.Calls);
        host.Calls.Clear();
        p.ResetAllCommand.Execute(null); // nothing to put back: the driver isn't asked
        await p.Driving;
        Assert.DoesNotContain(host.Calls, c => c.StartsWith("latency"));
    }

    [Fact]
    public async Task WithoutAnNvidiaCardThereIsNoLineAndARefusalIsShown()
    {
        var (page, host) = await Open();
        host.Latency = null;
        var p = await Game(page, "Counter-Strike 2");
        Assert.DoesNotContain(Tab(p, "performance").Fields, f => f.Label == Txt.GameLowLatencyLabel);
        host.Latency = LowLatency.On;
        p = await Game(page, "Counter-Strike 2");
        var f = Field<ChoiceField>(p, "performance", Txt.GameLowLatencyLabel);
        Assert.Equal(LowLatency.On, f.Value); // what the driver has, whoever set it
        host.Offers = [LowLatency.Default, LowLatency.On]; // a driver that takes no Ultra from KOS
        p = await Game(page, "Counter-Strike 2");
        Assert.Equal([null, LowLatency.On], Field<ChoiceField>(p, "performance", Txt.GameLowLatencyLabel).Choices.Select(c => c.Value));
        Assert.Contains("Control Panel", Tab(p, "performance").Note);
        host.Latency = LowLatency.Ultra; // set there: shown
        p = await Game(page, "Counter-Strike 2");
        f = Field<ChoiceField>(p, "performance", Txt.GameLowLatencyLabel);
        Assert.Equal(LowLatency.Ultra, f.Value);
        Assert.Contains(LowLatency.Ultra, f.Choices.Select(c => c.Value));
        host.LatencyWhy = "refused";
        Pick(f, LowLatency.On);
        p.Save();
        await p.Driving;
        lock (_toasts) Assert.Contains(("refused", ToastKind.Error), _toasts);
    }

    // ---------- the game has no anti-cheat ----------

    [Fact]
    public async Task TheMarkIsSavedAtOnceSurvivesASaveOfTheFieldsAndCanBeTakenBack()
    {
        var (page, host) = await Open();
        var p = await Game(page, "Counter-Strike 2");
        await p.AntiCheatRead;
        Assert.False(p.NoAntiCheat);
        Assert.True(p.CanSayNoAntiCheat);
        Assert.Equal(Txt.GameAntiCheatNoneSafe, p.AntiCheatText);
        p.NoAntiCheat = true;
        Assert.Equal(["steam:730"], host.Saved.AutoGamemode.NoAntiCheat);
        Assert.Equal(Txt.GameAntiCheatNoneFree, p.AntiCheatText);
        Field<NumberField>(p, "performance", Txt.GameFpsLabel).Text = "240";
        p.Save();
        Assert.Equal(240, host.Saved.AutoGamemode.SettingsFor("cs2")!.FpsLimit);
        Assert.Equal(["steam:730"], host.Saved.AutoGamemode.NoAntiCheat);
        p.NoAntiCheat = false;
        Assert.Null(host.Saved.AutoGamemode.NoAntiCheat);
    }

    [Fact]
    public async Task AMarkThatCannotBeSavedGoesBack()
    {
        var (page, host) = await Open();
        var p = await Game(page, "Counter-Strike 2");
        host.FailSave = true;
        p.NoAntiCheat = true;
        Assert.False(p.NoAntiCheat);
        Assert.Null(host.Saved.AutoGamemode.NoAntiCheat);
    }

    [Fact]
    public async Task ThePageSaysWhatHoldsTheStrongestReasonFirst()
    {
        var (page, host) = await Open();
        var auto = KosToolbox.Core.SystemInfo.AntiCheatMode.Auto;
        async Task<GameSettingsPage> With(GameAntiCheatState s) { host.AntiCheatNow = s; var g = await Game(page, "Counter-Strike 2"); await g.AntiCheatRead; return g; }
        var found = await With(new(auto, new(["Easy Anti-Cheat"], null), ["Riot Vanguard"]));
        Assert.Equal(Txt.GameAntiCheatFound(["Easy Anti-Cheat"]), found.AntiCheatText);
        Assert.False(found.CanSayNoAntiCheat); // saying otherwise would change nothing
        var unread = await With(new(auto, new([], "denied"), []));
        Assert.Equal(Txt.GameAntiCheatUnread("denied"), unread.AntiCheatText);
        Assert.False(unread.CanSayNoAntiCheat);
        Assert.Equal(Txt.GameAntiCheatLoaded(["FACEIT"]), (await With(new(auto, new([], null), ["FACEIT"]))).AntiCheatText);
        Assert.Equal(Txt.GameAntiCheatAlwaysOn, (await With(new(KosToolbox.Core.SystemInfo.AntiCheatMode.On, new([], null), []))).AntiCheatText);
        Assert.Equal(Txt.GameAntiCheatOff, (await With(new(KosToolbox.Core.SystemInfo.AntiCheatMode.Off, new([], null), []))).AntiCheatText);
    }

    [Fact]
    public async Task GamesAreSortedSearchedAndCounted()
    {
        var (page, _) = await Open();
        Assert.Equal(["VALORANT", "Counter-Strike 2", "Alan Wake 2"], Names(page)); // last played first, never played last
        page.SortIndex = 1;
        Assert.Equal(["Alan Wake 2", "Counter-Strike 2", "VALORANT"], Names(page));
        page.SortIndex = 2;
        Assert.Equal(["Alan Wake 2", "VALORANT", "Counter-Strike 2"], Names(page)); // Epic, Riot, Steam
        page.SearchText = "steam";
        Assert.Equal(["Counter-Strike 2"], Names(page));
        page.SearchText = "wake 2";
        Assert.Equal(["Alan Wake 2"], Names(page));
        Assert.Equal(Txt.GameCount(1, 3), page.CountText);
        Assert.Null(page.Status);
    }

    [Fact]
    public async Task NoCacheAndNoGamesSayWhy()
    {
        var (page, _) = await Open(new FakeHost { File = null });
        Assert.Equal(Txt.GamesNoEngine, page.Status);
        (page, _) = await Open(new FakeHost { File = new() });
        Assert.Equal(Txt.GamesEmpty, page.Status);
    }

    [Fact]
    public async Task AGamesPageHasEveryGamesTabsPlusOverviewAndEveryGameHasNoOverview()
    {
        var (page, _) = await Open();
        Assert.Equal(["overview", "performance", "display", "peripherals", "audio"], (await Game(page, "Counter-Strike 2")).Tabs.Select(t => t.Key));
        Assert.Equal(["performance", "display", "peripherals", "audio"], (await Every(page)).Tabs.Select(t => t.Key));
        page.Detail!.BackCommand.Execute(null);
        Assert.True(page.ShowsGrid);
    }

    [Fact]
    public async Task AnEmptyFieldShowsEveryGamesValueAsDefaultAndAChangedOneIsThisGamesUntilPutBack()
    {
        var mouse = Entry(Mouse);
        mouse.Dpi = 1600;
        var host = new FakeHost { Gpu = ("Fast", null), Peripherals = PeripheralFile(mouse) };
        Configure(host, c => c.EveryGame = new EveryGameSettings { Vibrance = 60, Hdr = true });
        var (page, _) = await Open(host);
        var game = await Game(page, "Counter-Strike 2");

        var vibrance = Field<SliderField>(game, "display", Txt.GameVibranceLabel);
        var hdr = Field<ChoiceField>(game, "display", Txt.GameHdrLabel);
        var gpu = Field<ChoiceField>(game, "performance", Txt.GameGpuLabel);
        var dpi = Field<NumberField>(game, "peripherals", Txt.GameDpiField);
        Assert.Equal(("60 %", 60, Txt.GameHdrOn, "Fast", "1600"), (vibrance.ValueText, vibrance.Position, hdr.Choices[0].Text, gpu.Choices[0].Text, dpi.Placeholder));
        Assert.All(new GameField[] { vibrance, hdr, gpu, dpi }, f => Assert.Equal((false, true, Txt.FieldDefault, false), (f.IsOwn, f.IsInherited, f.Tag, f.ShowReset)));
        Assert.Equal(0, game.OwnCount);

        dpi.Text = "800";
        Assert.Equal((true, Txt.FieldThisGame, true), (dpi.IsOwn, dpi.Tag, dpi.ShowReset));
        Assert.Equal((1, "1"), (Tab(game, "peripherals").OwnCount, Tab(game, "peripherals").CountText));
        Assert.Equal(1, game.OwnCount);
        dpi.ResetCommand.Execute(null);
        Assert.Equal(("", false, Txt.FieldDefault), (dpi.Text, dpi.IsOwn, dpi.Tag));
        Assert.False(Tab(game, "peripherals").HasCount);
    }

    [Fact]
    public async Task AGamesOwnValuesAreSavedReadBackCountedOnTheTabsAndTheGridAndPutBack()
    {
        var (page, host) = await Open();
        var game = await Game(page, "Counter-Strike 2");
        Pick(Field<ChoiceField>(game, "performance", Txt.GameGpuLabel), "Quiet");
        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "237";
        Field<SliderField>(game, "display", Txt.GameVibranceLabel).Position = 80;
        Pick(Field<ChoiceField>(game, "display", Txt.GameHdrLabel), true);
        Pick(Field<ChoiceField>(game, "display", Txt.GameModeLabel), new DisplayModeSetting { Width = 1280, Height = 960, RefreshHz = 144 });
        Field<NumberField>(game, "peripherals", Txt.GameDpiField).Text = "800";
        Pick(Field<ChoiceField>(game, "peripherals", Txt.GamePollingLabel), 2000);
        var light = Field<LightingField>(game, "peripherals", Txt.GameLightingLabel);
        Pick(light, LightingEffect.Static);
        light.Picker.ModeIndex = 0;
        light.Picker.Field2 = "0"; light.Picker.Field3 = "0";            // white to red, typed in the picker's numbers
        Assert.Equal("#FF0000", light.Color);
        Pick(Field<ChoiceField>(game, "audio", Txt.EqProfileField), "Footsteps");
        Assert.Equal([0, 2, 3, 3, 1], game.Tabs.Select(t => t.OwnCount));
        game.SaveCommand.Execute(null);

        var g = Assert.Single(host.Saved.AutoGamemode.PerGame!);
        Assert.Equal(("cs2", "Quiet", (int?)237, (int?)80, (bool?)true, 1280, "Footsteps"), (g.Name, g.GpuProfile, g.FpsLimit, g.Vibrance, g.Hdr, g.DisplayMode!.Width, g.Equalizer));
        var d = Assert.Single(g.Devices!);
        Assert.Equal((Mouse.VendorId, Mouse.ProductId, (int?)800, (int?)2000, (LightingEffect?)LightingEffect.Static, (int?)0xFF0000), (d.VendorId, d.ProductId, d.Dpi, d.PollingHz, d.Lighting, d.Color));
        Assert.Null(g.Dpi);                                              // never the old one-for-every-device field
        Assert.Equal(["save", "wake", "gpu cs2 Quiet"], host.Calls);
        Assert.Contains((Txt.GamePanelSaved("Counter-Strike 2"), ToastKind.Success), _toasts);
        var tile = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        Assert.Equal((9, Txt.GameOwnCount(9)), (tile.OwnCount, tile.OwnText)); // the grid's badge: the same number as the page

        game = await Game(page, "Counter-Strike 2");                     // opened again: what was saved, as this game's own
        Assert.Equal(9, game.OwnCount);
        var vibrance = Field<SliderField>(game, "display", Txt.GameVibranceLabel);
        Assert.Equal(("800", 80, Txt.FieldThisGame), (Field<NumberField>(game, "peripherals", Txt.GameDpiField).Text, vibrance.Position, vibrance.Tag));

        host.Calls.Clear();
        game.ResetAllCommand.Execute(null);
        Assert.Null(host.Saved.AutoGamemode.PerGame);
        Assert.Equal(["save", "wake", "gpu cs2 -"], host.Calls);
        Assert.Equal(0, tile.OwnCount);
    }

    [Fact]
    public async Task MovingTheVibranceSliderMakesItThisGamesValueAndTellsTheScreen()
    {
        var (page, host) = await Open();
        var vibrance = Field<SliderField>(await Game(page, "Counter-Strike 2"), "display", Txt.GameVibranceLabel);
        var raised = new List<string?>();
        vibrance.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vibrance.Position = 80;                                           // the slider is bound to it: without the notices it would not follow
        Assert.Contains(nameof(SliderField.Position), raised);
        Assert.Contains(nameof(SliderField.ValueText), raised);           // the "N %" beside the slider
        Assert.Contains(nameof(GameField.IsOwn), raised);
        Assert.Equal(("80 %", (int?)80), (vibrance.ValueText, vibrance.Value));
        page.Detail!.SaveCommand.Execute(null);
        Assert.Equal(80, Assert.Single(host.Saved.AutoGamemode.PerGame!).Vibrance);
    }

    [Fact]
    public async Task TheGovernorsOwnFieldsAndOtherGamesAreKept()
    {
        var host = new FakeHost();
        Configure(host, c => c.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Equalizer = "Footsteps" }, new PerGameSettings { Name = "valorant", FpsLimit = 400 }]);
        var (page, _) = await Open(host);
        var game = await Game(page, "Counter-Strike 2");
        Assert.Equal("Footsteps", Field<ChoiceField>(game, "audio", Txt.EqProfileField).Value);
        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "144";
        game.SaveCommand.Execute(null);
        var saved = host.Saved.AutoGamemode.PerGame!;
        Assert.Equal(("Footsteps", (int?)144), (saved.Single(g => g.Name == "cs2").Equalizer, saved.Single(g => g.Name == "cs2").FpsLimit));
        Assert.Equal(400, saved.Single(g => g.Name == "valorant").FpsLimit);
    }

    [Fact]
    public async Task AnOldOneForEveryDeviceValueShowsOnEachDeviceItReachedAndIsSavedPerDevice()
    {
        var (a, b) = (Entry(Mouse), Entry(Mouse2));
        a.Dpi = 1600;
        (b.Dpi, b.PollingHz) = (1200, 1000);
        var host = new FakeHost { Connected = [Mouse, Mouse2], Peripherals = PeripheralFile(a, b) };
        Configure(host, c => c.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Dpi = 800, PollingHz = 2000 }]);
        var (page, _) = await Open(host);
        Assert.Equal(3, page.Tiles.Single(t => t.Name == "Counter-Strike 2").OwnCount); // counted as the page shows it: DPI on both, polling on one
        var game = await Game(page, "Counter-Strike 2");
        Assert.Equal(("800", "800"), (Field<NumberField>(game, "peripherals", Txt.GameDpiField, 0).Text, Field<NumberField>(game, "peripherals", Txt.GameDpiField, 1).Text));
        Assert.Equal(((object?)null, (object?)2000), (Field<ChoiceField>(game, "peripherals", Txt.GamePollingLabel, 0).Value, Field<ChoiceField>(game, "peripherals", Txt.GamePollingLabel, 1).Value));
        Assert.Equal(3, game.OwnCount);
        game.SaveCommand.Execute(null);

        var g = Assert.Single(host.Saved.AutoGamemode.PerGame!);
        Assert.Equal(((int?)null, (int?)null), (g.Dpi, g.PollingHz));
        Assert.Equal([(Mouse.ProductId, (int?)800, (int?)null), (Mouse2.ProductId, (int?)800, (int?)2000)], g.Devices!.Select(d => (d.ProductId, d.Dpi, d.PollingHz)).OrderBy(x => x.ProductId == Mouse2.ProductId));
    }

    [Fact]
    public async Task AnOldValueStaysAsItIsWhenGamemodesDevicesCantBeRead()
    {
        var host = new FakeHost { Peripherals = null };
        Configure(host, c => c.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Dpi = 800 }]);
        var (page, _) = await Open(host);
        var game = await Game(page, "Counter-Strike 2");
        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "144";
        game.SaveCommand.Execute(null);
        var g = Assert.Single(host.Saved.AutoGamemode.PerGame!);
        Assert.Equal(((int?)800, (int?)144), (g.Dpi, g.FpsLimit));        // nothing lost
    }

    [Fact]
    public async Task ADeviceThatIsntConnectedIsShownDimmedAndKeptAsItIs()
    {
        var host = new FakeHost { Connected = [] };
        Configure(host, c => c.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Devices = [new() { VendorId = Mouse2.VendorId, ProductId = Mouse2.ProductId, Name = Mouse2.Name, Dpi = 900 }] }]);
        var (page, _) = await Open(host);
        var game = await Game(page, "Counter-Strike 2");
        var card = Assert.Single(Tab(game, "peripherals").Groups);
        Assert.Equal((true, Mouse2.Name, Txt.PeriDeviceOff(Txt.PeriKindOther)), (card.IsOff, card.Title, card.Subtitle));
        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "144";
        game.SaveCommand.Execute(null);
        Assert.Equal(900, Assert.Single(Assert.Single(host.Saved.AutoGamemode.PerGame!).Devices!).Dpi);
    }

    [Fact]
    public async Task EveryGameWritesEachFileItEditsAndOnlyWhereSomethingChanged()
    {
        var mouse = Entry(Mouse);
        mouse.RapidTrigger = true;                                        // the Peripherals page's own gamemode value
        var host = new FakeHost { Peripherals = PeripheralFile(mouse) };
        var paused = host.PeripheralConfig()!;
        paused.Suspended = true;
        host.SavePeripheralConfig(paused);
        host.Calls.Clear();
        var (page, _) = await Open(host);
        var every = await Every(page);
        Assert.All(every.Tabs.SelectMany(t => t.Fields), f => Assert.Null(f.Tag)); // no "Default" here: empty is "Don't change"
        Assert.Equal(Txt.DontChange, Field<ChoiceField>(every, "display", Txt.GameHdrLabel).Choices[0].Text);
        Pick(Field<ChoiceField>(every, "performance", Txt.EveryGpuOn), "Fast");
        Pick(Field<ChoiceField>(every, "performance", Txt.EveryGpuOff), "Quiet");
        Field<SliderField>(every, "display", Txt.GameVibranceLabel).Position = 70;
        Field<NumberField>(every, "peripherals", Txt.GameDpiField).Text = "1600";
        Pick(Field<LightingField>(every, "peripherals", Txt.GameLightingLabel), LightingEffect.Off);
        Pick(Field<ChoiceField>(every, "audio", Txt.EqProfileField), "Footsteps");
        every.SaveCommand.Execute(null);

        Assert.Equal(70, host.Saved.EveryGame!.Vibrance);
        Assert.Equal(("Fast", "Quiet"), host.Gpu);
        var e = Assert.Single(host.SavedPeripherals!.Devices);
        Assert.Equal(((int?)1600, (int?)0, (bool?)true), (e.Dpi, e.Brightness, e.RapidTrigger)); // the Peripherals page's own value stays
        Assert.False(host.SavedPeripherals.Suspended);                    // choosing again lifts a pause
        Assert.Contains("eq {out-1} Footsteps", host.Calls);
        Assert.Contains((Txt.EveryGameSaved, ToastKind.Success), _toasts);
        Assert.Contains("GPU Fast", page.EveryGameText);

        host.Calls.Clear();
        every = await Every(page);
        every.SaveCommand.Execute(null);                                  // nothing changed: the device and equalizer files aren't written
        Assert.DoesNotContain("peripherals", host.Calls);
        Assert.DoesNotContain(host.Calls, c => c.StartsWith("eq "));
    }

    [Fact]
    public async Task EveryGameNeedsAdministratorAndWritesNothingWithout()
    {
        var (page, host) = await Open(new FakeHost { Admin = false });
        var every = await Every(page);
        Field<SliderField>(every, "display", Txt.GameVibranceLabel).Position = 70;
        every.SaveCommand.Execute(null);
        Assert.Contains((Txt.GpuGamemodeNeedsAdmin, ToastKind.Error), _toasts);
        Assert.Null(host.Saved.EveryGame);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task TheFpsLimitSaysWhenRivaTunerIsntRunningOrInstalledAndCanStartIt()
    {
        var (page, host) = await Open();
        Assert.Null(Field<NumberField>(await Game(page, "Counter-Strike 2"), "performance", Txt.GameFpsLabel).Note);

        host.RtssState = (false, false);
        var fps = Field<NumberField>(await Game(page, "Counter-Strike 2"), "performance", Txt.GameFpsLabel);
        Assert.Equal((Txt.RtssNotInstalled, (string?)null), (fps.Note, fps.NoteAction)); // KOS never installs it: nothing to click

        host.RtssState = (true, false);
        fps = Field<NumberField>(await Game(page, "Counter-Strike 2"), "performance", Txt.GameFpsLabel);
        Assert.Equal((Txt.RtssNotRunning, Txt.RtssStart), (fps.Note, fps.NoteAction));
        host.RtssWhy = "access denied";
        fps.NoteCommand!.Execute(null);
        Assert.Contains((Txt.RtssNotStarted("access denied"), ToastKind.Error), _toasts);
        Assert.NotNull(fps.Note);
        host.RtssWhy = null;
        fps.NoteCommand.Execute(null);
        Assert.Equal(["start rtss", "start rtss"], host.Calls);
        Assert.Null(fps.Note);
    }

    [Fact]
    public async Task ABadNumberOrAFailedSaveIsAToastAndNothingIsWritten()
    {
        var (page, host) = await Open();
        var game = await Game(page, "Counter-Strike 2");
        var dpi = Field<NumberField>(game, "peripherals", Txt.GameDpiField);
        dpi.Text = "16oo";
        game.SaveCommand.Execute(null);
        Assert.Contains((Txt.GameBadNumber(Txt.GameDpiField), ToastKind.Warning), _toasts);
        dpi.Text = "5";                                                   // under what the device can do
        game.SaveCommand.Execute(null);
        Assert.Contains((Txt.GameNumberRange(Txt.GameDpiField, Mouse.DpiMin, Mouse.DpiMax), ToastKind.Warning), _toasts);
        dpi.Text = "800";
        host.FailSave = true;
        game.SaveCommand.Execute(null);
        Assert.Contains(("disk full", ToastKind.Error), _toasts);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task AGameCanBeLeftOutOfAutomaticGamemodeAndPutBack()
    {
        var (page, host) = await Open();
        var game = await Game(page, "VALORANT");
        Assert.True(game.AutoGamemode);
        game.AutoGamemode = false;
        Assert.Equal(["riot:valorant.live"], host.Saved.AutoGamemode.LibraryOff!);
        Assert.Contains((Txt.GameAutoOff("VALORANT"), ToastKind.Success), _toasts);
        game = await Game(page, "VALORANT");
        Assert.False(game.AutoGamemode);                                  // read back from the config
        game.AutoGamemode = true;
        Assert.Null(host.Saved.AutoGamemode.LibraryOff);
    }

    [Fact]
    public async Task AGameWithoutAKnownProgramCantSaveUntilOneIsChosen()
    {
        var (page, host) = await Open();
        var game = await Game(page, "VALORANT");
        Assert.False(game.ProgramKnown);
        Assert.False(game.SaveCommand.CanExecute(null));
        host.Picked = @"C:\nowhere\valorant\UnrealCEFSubProcess_crashreport.exe";
        game.ChooseProgramCommand.Execute(null);                          // a helper: refused
        Assert.False(game.ProgramKnown);
        host.Picked = @"C:\nowhere\valorant\VALORANT-Win64-Shipping.exe";
        game.ChooseProgramCommand.Execute(null);
        Assert.Equal("VALORANT-Win64-Shipping", game.Program);
        Assert.Contains(host.Saved.AutoGamemode.Games, e => e.Name == "VALORANT-Win64-Shipping" && e.DisplayName == "VALORANT" && !e.IsBlacklisted);
        Assert.True(game.SaveCommand.CanExecute(null));

        (page, _) = await Open(host);                                     // the next time: the chosen program is found by the game's name
        Assert.Equal("VALORANT-Win64-Shipping", page.Tiles.Single(t => t.Name == "VALORANT").Program);
    }

    [Fact]
    public async Task WhatThisPcCantDoIsShownWithItsReasonAndNeverSaved()
    {
        var (page, host) = await Open(new FakeHost { Vibrance = Txt.GameVibranceNone, Hdr = Txt.GameHdrNone, GpuWhy = Txt.GameGpuNoCard });
        var game = await Game(page, "Counter-Strike 2");
        var vibrance = Field<SliderField>(game, "display", Txt.GameVibranceLabel);
        var hdr = Field<ChoiceField>(game, "display", Txt.GameHdrLabel);
        var gpu = Field<ChoiceField>(game, "performance", Txt.GameGpuLabel);
        Assert.Equal((Txt.GameVibranceNone, Txt.GameHdrNone, Txt.GameGpuNoCard), (vibrance.Unavailable, hdr.Unavailable, gpu.Unavailable));
        Assert.False(vibrance.Available || hdr.Available || gpu.Available);
        vibrance.Position = 90;
        Pick(hdr, true);
        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "144";
        game.SaveCommand.Execute(null);
        var g = Assert.Single(host.Saved.AutoGamemode.PerGame!);
        Assert.Equal(((int?)null, (bool?)null, (string?)null, (int?)144), (g.Vibrance, g.Hdr, g.GpuProfile, g.FpsLimit));
    }

    [Fact]
    public async Task ACardWithoutSavedProfilesSaysWhereToMakeOne()
    {
        var (page, _) = await Open(new FakeHost { NoProfiles = true });
        Assert.Equal(Txt.GameGpuNoProfiles, Field<ChoiceField>(await Game(page, "Counter-Strike 2"), "performance", Txt.GameGpuLabel).Unavailable);
    }

    [Fact]
    public async Task AGamesPageOpensByItsProgramOnANamedTab()
    {
        var (page, _) = await Open();
        Assert.True(await page.OpenGameAsync("cs2.exe", "audio"));
        Assert.Equal(("Counter-Strike 2", "audio"), (page.Detail!.Title, page.Detail.SelectedTab!.Key));
        Assert.True(await page.OpenGameAsync("riot:valorant.live"));
        Assert.Equal(("VALORANT", "overview"), (page.Detail!.Title, page.Detail.SelectedTab!.Key));
        Assert.False(await page.OpenGameAsync("notagame"));
        await page.OpenEveryGameAsync("peripherals");
        Assert.Equal((Txt.EveryGame, "peripherals"), (page.Detail!.Title, page.Detail.SelectedTab!.Key));

        await MainViewModel.GamesTarget(page, ["--every-game", "audio"])!;   // the equalizer's link
        Assert.Equal((Txt.EveryGame, "audio"), (page.Detail!.Title, page.Detail.SelectedTab!.Key));
        await MainViewModel.GamesTarget(page, ["--game", "cs2"])!;           // KOS Governor's link
        Assert.Equal(("Counter-Strike 2", "overview"), (page.Detail!.Title, page.Detail.SelectedTab!.Key));
        await MainViewModel.GamesTarget(page, ["--every-game", "nonsense"])!;
        Assert.Equal("performance", page.Detail!.SelectedTab!.Key);           // a tab no page has: the first one
        Assert.Null(MainViewModel.GamesTarget(page, ["--page", "games"]));
        Assert.Null(MainViewModel.GamesTarget(page, ["--game"]));
    }

    [Fact]
    public async Task ChooseImageKeepsTheGamesOwnImageAndRemoveImageGoesBackToTheLaunchers()
    {
        var (page, host) = await Open();
        var game = await Game(page, "VALORANT");
        var tile = page.Tiles.Single(t => t.Name == "VALORANT");
        Assert.False(tile.IsCover);                                       // no launcher cover: the icon
        Assert.False(game.RemoveImageCommand.CanExecute(null));
        await game.SetImage(pick: true);                                  // cancelled: nothing
        Assert.DoesNotContain(host.Calls, c => c.StartsWith("set image"));

        host.PickedImage = @"C:\pictures\valorant.png";
        lock (host.Images) host.Images.Clear();
        await game.SetImage(pick: true);
        Assert.Equal(["set image riot:valorant.live C:\\pictures\\valorant.png", "wake"], host.Calls); // the engine names it in games.json
        Assert.Equal(["riot:valorant.live"], host.Images);                // the tile reads its image again
        Assert.True(tile.IsCover);                                        // the user's image fills the tile like a cover
        Assert.True(game.RemoveImageCommand.CanExecute(null));
        Assert.Contains((Txt.GameImageSet("VALORANT"), ToastKind.Success), _toasts);

        host.ImageWhy = Txt.GameImageNotImage;                            // refused: the reason, nothing changes
        host.Calls.Clear();
        await game.SetImage(pick: true);
        Assert.Contains((Txt.GameImageNotSaved(Txt.GameImageNotImage), ToastKind.Error), _toasts);
        Assert.DoesNotContain("wake", host.Calls);
        Assert.True(tile.IsCover);

        host.ImageWhy = null;
        await game.SetImage(pick: false);
        Assert.Equal(["set image riot:valorant.live C:\\pictures\\valorant.png", "set image riot:valorant.live -", "wake"], host.Calls);
        Assert.False(tile.IsCover);
        Assert.Contains((Txt.GameImageRemoved("VALORANT"), ToastKind.Success), _toasts);
    }

    [Fact]
    public void A_chosen_image_is_only_png_jpeg_bmp_or_gif_under_20_MB_and_10000_px_and_is_saved_again_reduced_as_a_png()
    {
        var dir = Directory.CreateTempSubdirectory("kos-own-images-").FullName;
        try
        {
            string Save(string name, System.Windows.Media.Imaging.BitmapEncoder encoder, int w, int h)
            {
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
                    System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, new byte[w * h * 4], w * 4)));
                var path = Path.Combine(dir, name);
                using (var f = File.Create(path)) encoder.Save(f);
                return path;
            }
            var target = Path.Combine(dir, "out", "cover.png");
            (int, int) Saved()
            {
                var bytes = File.ReadAllBytes(target);
                Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);       // always a PNG, whatever came in
                var frame = new System.Windows.Media.Imaging.PngBitmapDecoder(new MemoryStream(bytes), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                return (frame.PixelWidth, frame.PixelHeight);
            }
            Assert.Null(GamesHost.SaveOwnImage(Save("wide.png", new System.Windows.Media.Imaging.PngBitmapEncoder(), 2000, 1000), target));
            Assert.Equal((600, 300), Saved());                                          // reduced to fit 600 × 900, its shape kept
            Assert.Null(GamesHost.SaveOwnImage(Save("tall.jpg", new System.Windows.Media.Imaging.JpegBitmapEncoder(), 300, 1800), target));
            Assert.Equal((150, 900), Saved());
            Assert.Null(GamesHost.SaveOwnImage(Save("small.bmp", new System.Windows.Media.Imaging.BmpBitmapEncoder(), 100, 150), target));
            Assert.Equal((100, 150), Saved());                                          // never enlarged
            Assert.Null(GamesHost.SaveOwnImage(Save("a.gif", new System.Windows.Media.Imaging.GifBitmapEncoder(), 40, 60), target));
            Assert.Equal((40, 60), Saved());

            File.Delete(target);
            Assert.Equal(Txt.GameImageNotImage, GamesHost.SaveOwnImage(Save("b.tif", new System.Windows.Media.Imaging.TiffBitmapEncoder(), 40, 60), target)); // a format not taken
            var text = Path.Combine(dir, "notes.png");
            File.WriteAllText(text, "this is not a picture at all");
            Assert.Equal(Txt.GameImageNotImage, GamesHost.SaveOwnImage(text, target));
            var broken = Path.Combine(dir, "broken.jpg");
            File.WriteAllBytes(broken, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8]);                 // starts like a JPEG, isn't one
            Assert.Equal(Txt.GameImageNotImage, GamesHost.SaveOwnImage(broken, target));
            Assert.Equal(25_000_000, GamesHost.OwnImageMaxPixels);
            Assert.Equal(Txt.GameImageTooManyPixels(25), GamesHost.SaveOwnImage(Save("over.png", new System.Windows.Media.Imaging.PngBitmapEncoder(), 101, 100), target, maxPixels: 10_000));
            Assert.False(File.Exists(target));                                          // over the pixel cap: refused before decoding
            Assert.Null(GamesHost.SaveOwnImage(Save("at.png", new System.Windows.Media.Imaging.PngBitmapEncoder(), 100, 100), target, maxPixels: 10_000));
            File.Delete(target);
            var big = Path.Combine(dir, "big.png");
            using (var f = File.Create(big)) { f.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]); f.SetLength(GamesHost.OwnImageMaxBytes + 1L); }
            Assert.Equal(Txt.GameImageTooBig(20), GamesHost.SaveOwnImage(big, target));
            Assert.False(File.Exists(target));                                          // nothing written for a refused file
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(target)!, "*.tmp"));

            var a = GameCovers.NewPath(GameCovers.Folder, "steam:730");                 // by a hash of the id and a stamp, inside KOS's data folder
            Assert.StartsWith(GameCovers.Key("steam:730") + "-", Path.GetFileName(a));
            Assert.NotEqual(GameCovers.Key("steam:730"), GameCovers.Key("steam:731"));
            Assert.Equal(Path.Combine(AppPaths.DataRoot, "Covers"), Path.GetDirectoryName(a));
            Assert.Matches("^[0-9a-f]{32}-[0-9a-f]+\\.png$", Path.GetFileName(a));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_removed_own_image_still_named_by_the_library_is_not_drawn_as_a_cover()
    {
        var own = Path.Combine(GameCovers.Folder, GameCovers.Key("steam:730") + "-1.png");      // games.json before the engine read again
        Assert.False(new GameTile(new LibraryGame { Id = "steam:730", Name = "CS2", Cover = own }, null).IsCover); // the icon stays its own size
        Assert.True(new GameTile(new LibraryGame { Id = "steam:730", Name = "CS2", Cover = own }, null) { OwnImage = true }.IsCover);
        Assert.True(new GameTile(new LibraryGame { Id = "steam:730", Name = "CS2", Cover = @"C:\Steam\appcache\librarycache\730.jpg" }, null).IsCover);
    }

    [Fact]
    public async Task The_cover_download_switch_is_off_by_default_saves_the_option_and_wakes_the_engine()
    {
        var (page, host) = await Open();
        Assert.False(page.DownloadCovers);                                // off by default
        host.Calls.Clear();
        page.DownloadCoversCommand.Execute(null);
        Assert.True(page.DownloadCovers);
        Assert.True(host.Saved.AutoGamemode.DownloadCovers);
        Assert.Equal(["save", "wake"], host.Calls);                       // the engine reads the library again, then asks the store
        Assert.Contains((Txt.GamesDownloadCoversOn, ToastKind.Success), _toasts);

        await page.RefreshAsync();
        Assert.True(page.DownloadCovers);                                 // read back from the config

        host.FailSave = true;                                             // not saved: the switch stays as saved, the reason shown
        page.DownloadCoversCommand.Execute(null);
        Assert.True(page.DownloadCovers);
        Assert.Contains(("disk full", ToastKind.Error), _toasts);

        host.FailSave = false;
        page.DownloadCoversCommand.Execute(null);
        Assert.False(page.DownloadCovers);
        Assert.False(host.Saved.AutoGamemode.DownloadCovers);
        Assert.Contains((Txt.GamesDownloadCoversOff, ToastKind.Success), _toasts);
    }

    [Fact]
    public void A_new_image_gets_a_new_file_the_old_ones_go_and_the_default_cover_removes_them_all()
    {
        var before = AppPaths.DataRoot;
        var dir = Directory.CreateTempSubdirectory("kos-own-covers-").FullName;
        AppPaths.DataRoot = dir;
        try
        {
            string Png(string name)
            {
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(4, 6, 96, 96, PixelFormats.Bgra32, null, new byte[4 * 6 * 4], 16)));
                var path = Path.Combine(dir, name);
                using (var f = File.Create(path)) encoder.Save(f);
                return path;
            }
            var game = new LibraryGame { Id = "steam:730", Launcher = "Steam", Name = "Counter-Strike 2" };
            var other = new LibraryGame { Id = "steam:620", Launcher = "Steam", Name = "Portal 2" };
            var host = new GamesHost { Elevated = () => false };
            Directory.CreateDirectory(GameCovers.Folder);
            var phase17 = Path.Combine(GameCovers.Folder, GameCovers.Key(game.Id) + ".png");      // an image saved before stamps
            File.Copy(Png("a.png"), phase17);
            Assert.Null(host.SetOwnImage(other, Png("b.png")));

            Assert.Null(host.SetOwnImage(game, Png("c.png")));
            var first = GameCovers.Own(GameCovers.Folder, game.Id)!;
            Assert.NotEqual(phase17, first);
            Assert.False(File.Exists(phase17));                                                   // replaced: the old file is gone
            Thread.Sleep(2);
            Assert.Null(host.SetOwnImage(game, Png("d.png")));
            var second = GameCovers.Own(GameCovers.Folder, game.Id)!;
            Assert.NotEqual(first, second);                                                       // a new name: KOS Start and couch mode load it again
            Assert.Equal([second], GameCovers.Others(GameCovers.Folder, game.Id, null));

            Assert.NotNull(host.SetOwnImage(game, Path.Combine(dir, "missing.png")));             // the file can't be read: why, nothing removed
            Assert.True(File.Exists(second));                                                     // a refused or failed image keeps the one there

            Assert.Null(host.SetOwnImage(game, null));
            Assert.Empty(GameCovers.Others(GameCovers.Folder, game.Id, null));
            Assert.False(host.HasOwnImage(game));
            Assert.True(host.HasOwnImage(other));                                                 // another game's image stays
        }
        finally { AppPaths.DataRoot = before; Directory.Delete(dir, true); }
    }

    [Fact]
    public void AsAdministratorAGamesImageIsNeitherWrittenNorRemoved()
    {
        var game = new LibraryGame { Id = "kos-test:not-a-real-game-" + Guid.NewGuid(), Launcher = "Steam", Name = "Nothing" };
        bool Saved() => GameCovers.Others(GameCovers.Folder, game.Id, null).Any();
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "kos-not-an-image.txt"), "x");
        var admin = new GamesHost { Elevated = () => true };
        Assert.Equal(Txt.GameImageNotAsAdmin, admin.SetOwnImage(game, Path.Combine(Path.GetTempPath(), "kos-not-an-image.txt")));
        Assert.Equal(Txt.GameImageNotAsAdmin, admin.SetOwnImage(game, null));
        Assert.False(Saved());
        // not elevated, the same file reaches the decoder (and is refused as no image): the refusal above came from the administrator check
        Assert.Equal(Txt.GameImageNotImage, new GamesHost { Elevated = () => false }.SetOwnImage(game, Path.Combine(Path.GetTempPath(), "kos-not-an-image.txt")));
        Assert.False(Saved());
    }

    [Fact]
    public async Task PlayStartsTheLaunchersCommand()
    {
        var (page, host) = await Open();
        (await Game(page, "Counter-Strike 2")).PlayCommand.Execute(null);
        host.Calls.RemoveAll(c => c.StartsWith("image "));
        Assert.Equal([$"start {Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")} steam://rungameid/730"], host.Calls);
        Assert.Contains((Txt.GameStarted("Counter-Strike 2"), ToastKind.Success), _toasts);
    }

    [Fact]
    public async Task AnAddedGameIsSavedAndCanBeRemoved()
    {
        var exe = Path.Combine(Path.GetTempPath(), "kos-games-test", "MyGame.exe");
        var (page, host) = await Open();
        host.Picked = exe;
        page.AddCommand.Execute(null);
        var added = Assert.Single(host.Saved.AutoGamemode.AddedGames!);
        Assert.Equal(("MyGame", exe), (added.Name, added.Path));
        page.AddCommand.Execute(null);                                    // twice: once
        Assert.Single(host.Saved.AutoGamemode.AddedGames!);

        host.File!.Games.Add(new LibraryGame { Id = GameLibrary.AddedId(exe), Launcher = "Added", Name = "MyGame", Folder = Path.GetDirectoryName(exe)!, Exe = exe, Programs = ["mygame"] });
        await page.RefreshAsync();
        (await Game(page, "MyGame")).RemoveCommand.Execute(null);
        Assert.Null(host.Saved.AutoGamemode.AddedGames);
        Assert.Null(page.Detail);
    }

    [Fact]
    public async Task TheOverviewShowsTheGamesHistoryWithItsTrendAndADriverDrop()
    {
        var host = new FakeHost();
        var start = new DateTime(2026, 11, 1, 20, 0, 0, DateTimeKind.Utc);
        GameSessionSummary S(int day, double? fps, string driver) => new() { Start = start.AddDays(day), Minutes = 40, Fps = fps, Low1 = fps / 2, Driver = driver, GpuTemp = 70 };
        host.HistoryFile.Games["cs2"] = [S(4, 100, "581.80"), S(3, 98, "581.80"), S(2, null, "566.36"), S(1, 150, "566.36"), S(0, 146, "566.36")];
        host.HistoryFile.Games["valorant"] = [S(5, 300, "581.80")];
        var (page, _) = await Open(host);
        var game = await Game(page, "Counter-Strike 2");
        Assert.True(game.HasHistory);
        Assert.Equal(5, game.HistoryLines.Count);                         // only this game's sessions, newest first
        Assert.Equal(Txt.GameHistoryLine(start.AddDays(4), 40, 100, 50, null, 70), game.HistoryLines[0]);
        Assert.Equal([Txt.GameHistoryDrop(Txt.GameHistoryDriver, "581.80", 148, 99)], game.HistoryMarks);
        Assert.Equal(new[] { 146.0 / 150 * 48, 48, 98.0 / 150 * 48, 100.0 / 150 * 48 }.Select(h => Math.Round(h, 6)), game.Trend.Select(b => Math.Round(b.Height, 6))); // oldest first, sessions without FPS left out
        Assert.Equal([false, false, true, false], game.Trend.Select(b => b.Marked)); // the first session after the change
        Assert.False((await Game(page, "Alan Wake 2")).HasHistory);
    }

    [Fact]
    public void A_cover_is_read_only_as_a_jpeg_or_png_and_drawn_at_most_240_wide()
    {
        var dir = Directory.CreateTempSubdirectory("kos-covers-").FullName;
        try
        {
            string Save(string name, System.Windows.Media.Imaging.BitmapEncoder encoder, int w, int h)
            {
                var pixels = new byte[w * h * 4];
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
                    System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4)));
                var path = Path.Combine(dir, name);
                using (var f = File.Create(path)) encoder.Save(f);
                return path;
            }
            var png = GamesHost.Cover(Save("a.png", new System.Windows.Media.Imaging.PngBitmapEncoder(), 800, 400)) as System.Windows.Media.Imaging.BitmapSource;
            Assert.Equal((240, 120), (png!.PixelWidth, png.PixelHeight));                  // scaled down, keeping its shape
            var jpg = GamesHost.Cover(Save("b.jpg", new System.Windows.Media.Imaging.JpegBitmapEncoder(), 100, 150)) as System.Windows.Media.Imaging.BitmapSource;
            Assert.Equal((100, 150), (jpg!.PixelWidth, jpg.PixelHeight));                  // never enlarged
            Assert.Null(GamesHost.Cover(Save("c.jpg", new System.Windows.Media.Imaging.BmpBitmapEncoder(), 50, 50)));   // a BMP named .jpg
            Assert.Null(GamesHost.Cover(Save("d.png", new System.Windows.Media.Imaging.GifBitmapEncoder(), 50, 50)));   // a GIF named .png
            var garbage = Path.Combine(dir, "e.jpg");
            File.WriteAllBytes(garbage, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8]);                            // starts like a JPEG, isn't one
            Assert.Null(GamesHost.Cover(garbage));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_launchers_icon_is_read_only_as_an_icon_under_4_MB_with_no_frame_over_1024_px()
    {
        var dir = Directory.CreateTempSubdirectory("kos-icons-").FullName;
        try
        {
            static byte[] Png(int w, int h)
            {
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
                    System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, new byte[w * h * 4], w * 4)));
                using var m = new MemoryStream();
                encoder.Save(m);
                return m.ToArray();
            }
            // an .ico with one PNG frame: ICONDIR, one ICONDIRENTRY (0 = 256 or more), the PNG
            string Ico(string name, int w, int h, int padTo = 0)
            {
                var png = Png(w, h);
                using var m = new MemoryStream();
                var b = new BinaryWriter(m);
                b.Write((short)0); b.Write((short)1); b.Write((short)1);
                b.Write((byte)(w >= 256 ? 0 : w)); b.Write((byte)(h >= 256 ? 0 : h)); b.Write((byte)0); b.Write((byte)0);
                b.Write((short)1); b.Write((short)32); b.Write(png.Length); b.Write(22);
                b.Write(png);
                if (m.Length < padTo) b.Write(new byte[padTo - m.Length]);
                var path = Path.Combine(dir, name);
                File.WriteAllBytes(path, m.ToArray());
                return path;
            }
            var icon = GamesHost.LauncherIcon(Ico("a.ico", 48, 48)) as System.Windows.Media.Imaging.BitmapSource;
            Assert.Equal(48, icon!.PixelWidth);
            Assert.Null(GamesHost.LauncherIcon(Ico("big.ico", 48, 48, padTo: 4 * 1024 * 1024 + 1)));   // over 4 MB
            Assert.Null(GamesHost.LauncherIcon(Ico("huge.ico", 1500, 1500)));                           // a frame claiming 1500 px
            var png = Path.Combine(dir, "b.ico");
            File.WriteAllBytes(png, Png(32, 32));
            Assert.Null(GamesHost.LauncherIcon(png));                                                    // a PNG named .ico
            var garbage = Path.Combine(dir, "c.ico");
            File.WriteAllBytes(garbage, [0, 0, 1, 0, 1, 0, 9, 9, 9]);                                    // starts like an icon, isn't one
            Assert.Null(GamesHost.LauncherIcon(garbage));
        }
        finally { Directory.Delete(dir, true); }
    }

    static async Task WaitUntil(Func<bool> done)
    {
        for (var i = 0; i < 2000 && !done(); i++) await Task.Delay(5);
        Assert.True(done(), "The page did not finish in 10 s.");
    }

    [Fact]
    public async Task WhatAGameChangesWaitsOnThePendingBar_ApplySavesIt_DiscardReadsThePageAgain()
    {
        var (page, host) = await Open();
        Assert.False(page.PendingBar!.IsVisible);                              // the grid: nothing waits
        var game = await Game(page, "Counter-Strike 2");
        Assert.False(page.PendingBar.IsVisible);
        var fps = Field<NumberField>(game, "performance", Txt.GameFpsLabel);
        fps.Text = "237";
        Field<SliderField>(game, "display", Txt.GameVibranceLabel).Position = 80;
        Assert.Equal((2, true), (page.PendingBar.Count, page.PendingBar.IsVisible));
        fps.Text = " ";                                                        // as it was read: it waits no more
        Assert.Equal(1, page.PendingBar.Count);
        fps.Text = "240";
        var light = Field<LightingField>(game, "peripherals", Txt.GameLightingLabel);
        Pick(light, LightingEffect.Static);
        light.Color = "#ff0000";                                               // an effect and its color are one line
        Assert.Equal(3, page.PendingBar.Count);
        Assert.DoesNotContain("save", host.Calls);                             // nothing is written before Apply

        page.PendingBar.DiscardCommand.Execute(null);
        await WaitUntil(() => page.PendingBar.Count == 0);
        Assert.Equal("", Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text);
        Assert.DoesNotContain("save", host.Calls);

        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "144";
        Assert.Equal(1, page.PendingBar.Count);
        page.PendingBar.ApplyCommand.Execute(null);
        Assert.Equal(144, Assert.Single(host.Saved.AutoGamemode.PerGame!).FpsLimit);
        Assert.False(page.PendingBar.IsVisible);                               // what was saved is what the page compares with now
        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "";
        Assert.Equal(1, page.PendingBar.Count);                                // taking a saved value out is a change too

        Field<NumberField>(game, "performance", Txt.GameFpsLabel).Text = "abc";
        page.PendingBar.ApplyCommand.Execute(null);                            // a wrong entry: not saved, still waiting
        Assert.Equal(144, Assert.Single(host.Saved.AutoGamemode.PerGame!).FpsLimit);
        Assert.Equal(1, page.PendingBar.Count);
        page.CloseCommand.Execute(null);
        Assert.False(page.PendingBar.IsVisible);                               // back on the grid
    }

    [Fact]
    public async Task EveryGameIsOneListOfGroups_TheSubjectAskedForIsTheOneOpen_AndItsChangesWaitOnTheBar()
    {
        var (page, host) = await Open();
        var every = await Every(page);
        Assert.Equal(every.Tabs.SelectMany(t => t.Groups), every.Groups);
        Assert.Equal([Txt.TabPerformance, Txt.TabDisplay, "Mouse A"], every.Groups.Take(3).Select(g => g.Heading));   // a subject's single group takes its name
        Assert.Equal([true, false, false], every.Groups.Take(3).Select(g => g.IsOpen));                              // the first subject is open
        await page.OpenEveryGameAsync("peripherals");
        every = page.Detail!;
        Assert.All(every.Groups, g => Assert.Equal(g.Heading == "Mouse A", g.IsOpen));

        var display = Tab(every, "display").Groups[0];
        Assert.Equal(Txt.FieldsSet(0, 3), display.SetText);
        Field<SliderField>(every, "display", Txt.GameVibranceLabel).Position = 70;
        Assert.Equal((Txt.FieldsSet(1, 3), 1), (display.SetText, page.PendingBar!.Count));
        display.IsOpen = true;
        page.PendingBar.ApplyCommand.Execute(null);
        Assert.Equal(70, host.Saved.EveryGame!.Vibrance);
        await WaitUntil(() => page.PendingBar.Count == 0 && page.Detail!.Groups[1] != display && page.Detail.Groups[1].IsOpen);   // saved: the page is read again
        Assert.Equal([false, true, true], page.Detail!.Groups.Take(3).Select(g => g.IsOpen));      // and the groups stay as the user had them
        Assert.Equal(Txt.FieldsSet(1, 3), page.Detail.Groups[1].SetText);
    }

    [Fact]
    public async Task HomeGetsTheGamesPlayedLastAndTheLastGamemodeSession_WithoutFillingTheGrid()
    {
        var host = new FakeHost();
        var page = new GamesPageViewModel(host);
        var (recent, last) = await page.HomeAsync();
        Assert.Equal(["VALORANT", "Counter-Strike 2"], recent.Select(t => t.Name));       // newest first; a game never played isn't one to keep playing
        Assert.Null(last);                                                                // no session recorded yet
        Assert.Empty(page.Tiles);                                                         // Home's read is not the grid's
        Assert.DoesNotContain("save", host.Calls);

        var older = new GameSessionSummary { Start = new DateTime(2026, 12, 1, 20, 0, 0), Minutes = 30, Fps = 200 };
        var newest = new GameSessionSummary { Start = new DateTime(2026, 12, 6, 21, 0, 0), Minutes = 72, Fps = 312, Low1 = 221 };
        host.HistoryFile.Games["alanwake2"] = [older];
        host.HistoryFile.Games["cs2"] = [newest];
        host.HistoryFile.Games["notinthelibrary"] = [new GameSessionSummary { Start = new DateTime(2026, 11, 1), Minutes = 10 }];
        (recent, last) = await page.HomeAsync(1);
        Assert.Equal("VALORANT", Assert.Single(recent).Name);
        Assert.Equal(Txt.HomeLastSession("Counter-Strike 2", Txt.GameHistoryLine(newest.Start, 72, 312, 221, null, null)), last);   // the library's name for the program

        host.HistoryFile.Games["notinthelibrary"].Insert(0, new GameSessionSummary { Start = new DateTime(2026, 12, 8), Minutes = 5 });
        Assert.StartsWith(Txt.HomeLastSession("notinthelibrary", ""), (await page.HomeAsync()).LastSession);                        // a program the library doesn't have: its own name
        host.File = null;                                                                 // KOS Engine hasn't written the library yet
        Assert.Empty((await page.HomeAsync()).Recent);
    }

    [Fact]
    public void HomesSentenceCountsTheLinesThatNeedALook()
    {
        HomeSystemRow Row(string key, HomeLevel level, bool visible = true) => new(key, key, null!) { Level = level, IsVisible = visible };
        Assert.True(Row("post", HomeLevel.Warning).NeedsALook);
        Assert.True(Row("post", HomeLevel.Error).NeedsALook);
        Assert.False(Row("post", HomeLevel.Error, visible: false).NeedsALook);            // a hidden line has nothing to say
        Assert.False(Row("anticheat", HomeLevel.Normal).NeedsALook);                      // all is well: shown, not counted
        Assert.True(Row("pending", HomeLevel.Normal).NeedsALook);                         // a restart that waits
        Assert.True(Row("update", HomeLevel.Normal).NeedsALook);                          // a KOS update
        Assert.NotEqual(Txt.HomeLook(0), Txt.HomeLook(1));
        Assert.Contains("2", Txt.HomeLook(2));
    }

    [Fact]
    public async Task ASearchThatHidesEveryGameSaysSo_AnEmptyLibraryKeepsItsOwnWords()
    {
        Assert.False(new GamesPageViewModel(new FakeHost()).NoMatches);   // no game read yet: not "nothing matches"
        var (page, _) = await Open();
        Assert.False(page.NoMatches);
        var raised = new List<string?>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        page.SearchText = "no such game";
        Assert.Empty(page.Tiles);
        Assert.True(page.NoMatches);
        Assert.Contains(nameof(GamesPageViewModel.NoMatches), raised);
        page.SearchText = "";
        Assert.False(page.NoMatches);
    }
}
