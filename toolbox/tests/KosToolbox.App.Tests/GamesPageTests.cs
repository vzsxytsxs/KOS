using System.IO;
using System.Text.Json;
using System.Windows.Media;
using KosGovernor.Core;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The Games page with a fake host: search and sort, a game's panel reading and saving the same per-game settings KOS Governor
/// edits, its GPU profile, leaving a game out of automatic gamemode, and the reasons an option is unavailable. Nothing on the system.</summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed class GamesPageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public GamesPageTests() => Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    public void Dispose() => Toasts.Observer = null;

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
        public bool FailSave, NoProfiles;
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
        public Task<ImageSource?> Image(LibraryGame game) => Task.FromResult<ImageSource?>(null);
        public string? Picked;
        public string? PickProgram(string? folder) => Picked;
        public GameHistoryFile HistoryFile = new();
        public GameHistoryFile History() => HistoryFile;
    }

    static async Task<(GamesPageViewModel Page, FakeHost Host)> Open(FakeHost? host = null)
    {
        host ??= new FakeHost();
        var page = new GamesPageViewModel(host);
        await page.RefreshAsync();
        return (page, host);
    }

    static string[] Names(GamesPageViewModel page) => page.Tiles.Select(t => t.Name).ToArray();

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
    public async Task SavedSettingsAreTheGovernorsPerGameEntryAndTheGpuProfileGoesToTheCard()
    {
        var (page, host) = await Open();
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        var panel = page.Panel!;
        Assert.True(panel.ProgramKnown);
        panel.Dpi = "800";
        panel.Polling = panel.PollingChoices.Single(c => Equals(c.Value, 2000));
        panel.GpuProfile = panel.GpuProfiles.Single(c => Equals(c.Value, "Quiet"));
        panel.VibranceOn = true;
        panel.Vibrance = 80;
        panel.Hdr = panel.HdrChoices.Single(c => Equals(c.Value, true));
        panel.Lighting = panel.LightingChoices.Single(c => Equals(c.Value, LightingEffect.Static));
        panel.Color = "#ff0000";
        panel.Fps = "237";
        panel.Mode = panel.Modes[1];
        panel.Equalizer = panel.EqChoices[1];
        panel.SaveCommand.Execute(null);

        var g = Assert.Single(host.Saved.AutoGamemode.PerGame!);
        Assert.Equal(("cs2", 800, 2000, "Quiet", 80, (bool?)true, LightingEffect.Static, 0xFF0000, 237, "Footsteps", 1280),
            (g.Name, g.Dpi, g.PollingHz, g.GpuProfile, g.Vibrance, g.Hdr, g.Lighting, g.Color, g.FpsLimit, g.Equalizer, g.DisplayMode!.Width));
        Assert.Equal(["save", "wake", "gpu cs2 Quiet"], host.Calls);
        Assert.Contains((Txt.GamePanelSaved("Counter-Strike 2"), ToastKind.Success), _toasts);

        page.Selected = null;                                        // opened again: the panel shows what was saved
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        panel = page.Panel!;
        Assert.Equal(("800", 2000, "Quiet", true, 80, "FF0000", "237"), (panel.Dpi, panel.Polling!.Value, panel.GpuProfile!.Value, panel.VibranceOn, panel.Vibrance, panel.Color, panel.Fps));

        host.Calls.Clear();
        panel.ResetCommand.Execute(null);
        Assert.Null(host.Saved.AutoGamemode.PerGame);
        Assert.Equal(["save", "wake", "gpu cs2 -"], host.Calls);
        Assert.Equal("", panel.Dpi);
    }

    [Fact]
    public async Task TheGovernorsOwnFieldsAndOtherGamesAreKept()
    {
        var host = new FakeHost();
        var c = host.LoadGovernor();
        c.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Equalizer = "Footsteps" }, new PerGameSettings { Name = "valorant", Dpi = 400 }];
        host.Config = JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig);
        var (page, _) = await Open(host);
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        Assert.Equal("Footsteps", page.Panel!.Equalizer!.Value); // the dialog's value shows in the panel
        page.Panel.Fps = "144";
        page.Panel.SaveCommand.Execute(null);
        var saved = host.Saved.AutoGamemode.PerGame!;
        Assert.Equal(("Footsteps", 144), (saved.Single(g => g.Name == "cs2").Equalizer, saved.Single(g => g.Name == "cs2").FpsLimit));
        Assert.Equal(400, saved.Single(g => g.Name == "valorant").Dpi);
    }

    [Fact]
    public async Task ABadNumberOrAFailedSaveIsAToastAndNothingIsWritten()
    {
        var (page, host) = await Open();
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        page.Panel!.Dpi = "16oo";
        page.Panel.SaveCommand.Execute(null);
        Assert.Contains((Txt.GameBadNumber(Txt.GameDpiLabel), ToastKind.Warning), _toasts);
        page.Panel.Dpi = "5";                                         // a number out of range: the Governor's own check refuses it
        page.Panel.SaveCommand.Execute(null);
        Assert.Contains(_toasts, t => t.Kind == ToastKind.Error && t.Message.Contains("DPI"));
        page.Panel.Dpi = "800";
        host.FailSave = true;
        page.Panel.SaveCommand.Execute(null);
        Assert.Contains(("disk full", ToastKind.Error), _toasts);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task AGameCanBeLeftOutOfAutomaticGamemodeAndPutBack()
    {
        var (page, host) = await Open();
        page.Selected = page.Tiles.Single(t => t.Name == "VALORANT");
        Assert.True(page.Panel!.AutoGamemode);
        page.Panel.AutoGamemode = false;
        Assert.Equal(["riot:valorant.live"], host.Saved.AutoGamemode.LibraryOff!);
        Assert.Contains((Txt.GameAutoOff("VALORANT"), ToastKind.Success), _toasts);
        page.Selected = null;
        page.Selected = page.Tiles.Single(t => t.Name == "VALORANT");
        Assert.False(page.Panel!.AutoGamemode);                     // read back from the config
        page.Panel.AutoGamemode = true;
        Assert.Null(host.Saved.AutoGamemode.LibraryOff);
    }

    [Fact]
    public async Task AGameWithoutAKnownProgramCantSaveUntilOneIsChosen()
    {
        var (page, host) = await Open();
        page.Selected = page.Tiles.Single(t => t.Name == "VALORANT");
        var panel = page.Panel!;
        Assert.False(panel.ProgramKnown);
        Assert.False(panel.SaveCommand.CanExecute(null));
        host.Picked = @"C:\nowhere\valorant\UnrealCEFSubProcess_crashreport.exe";
        panel.ChooseProgramCommand.Execute(null);                     // a helper: refused
        Assert.False(panel.ProgramKnown);
        host.Picked = @"C:\nowhere\valorant\VALORANT-Win64-Shipping.exe";
        panel.ChooseProgramCommand.Execute(null);
        Assert.Equal("VALORANT-Win64-Shipping", panel.Program);
        Assert.Contains(host.Saved.AutoGamemode.Games, e => e.Name == "VALORANT-Win64-Shipping" && e.DisplayName == "VALORANT" && !e.IsBlacklisted);
        Assert.True(panel.SaveCommand.CanExecute(null));

        (page, _) = await Open(host);                                 // the next time: the chosen program is found by the game's name
        Assert.Equal("VALORANT-Win64-Shipping", page.Tiles.Single(t => t.Name == "VALORANT").Program);
    }

    [Fact]
    public async Task WhatThisPcCantDoIsShownWithItsReasonAndNeverSaved()
    {
        var (page, host) = await Open(new FakeHost { Vibrance = Txt.GameVibranceNone, Hdr = Txt.GameHdrNone, GpuWhy = Txt.GameGpuNoCard });
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        var panel = page.Panel!;
        Assert.Equal((Txt.GameVibranceNone, Txt.GameHdrNone, Txt.GameGpuNoCard), (panel.VibranceUnavailable, panel.HdrUnavailable, panel.GpuUnavailable));
        Assert.False(panel.VibranceAvailable || panel.HdrAvailable || panel.GpuAvailable);
        panel.VibranceOn = true;
        panel.Hdr = panel.HdrChoices[1];
        panel.Fps = "144";
        panel.SaveCommand.Execute(null);
        var g = Assert.Single(host.Saved.AutoGamemode.PerGame!);
        Assert.Equal(((int?)null, (bool?)null, (string?)null, 144), (g.Vibrance, g.Hdr, g.GpuProfile, g.FpsLimit));
    }

    [Fact]
    public async Task TurningVibranceOnTellsTheSliderItCanMove()
    {
        var (page, _) = await Open();
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        var panel = page.Panel!;
        var raised = new List<string?>();
        panel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        panel.VibranceOn = true;                                     // the slider's IsEnabled is bound to it: without the notice it stays disabled
        Assert.Contains(nameof(GamePanel.VibranceOn), raised);
        panel.Vibrance = 80;                                         // the "N %" beside the slider follows it
        Assert.Contains(nameof(GamePanel.Vibrance), raised);
    }

    [Fact]
    public async Task ACardWithoutSavedProfilesSaysWhereToMakeOne()
    {
        var (page, _) = await Open(new FakeHost { NoProfiles = true });
        page.Selected = page.Tiles[0];
        Assert.Equal(Txt.GameGpuNoProfiles, page.Panel!.GpuUnavailable);
    }

    [Fact]
    public async Task PlayStartsTheLaunchersCommand()
    {
        var (page, host) = await Open();
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        page.Panel!.PlayCommand.Execute(null);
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
        page.AddCommand.Execute(null);                                // twice: once
        Assert.Single(host.Saved.AutoGamemode.AddedGames!);

        host.File!.Games.Add(new LibraryGame { Id = GameLibrary.AddedId(exe), Launcher = "Added", Name = "MyGame", Folder = Path.GetDirectoryName(exe)!, Exe = exe, Programs = ["mygame"] });
        await page.RefreshAsync();
        page.Selected = page.Tiles.Single(t => t.Name == "MyGame");
        page.Panel!.RemoveCommand.Execute(null);
        Assert.Null(host.Saved.AutoGamemode.AddedGames);
        Assert.Null(page.Panel);
    }

    [Fact]
    public async Task ThePanelShowsTheGamesHistoryWithItsTrendAndADriverDrop()
    {
        var host = new FakeHost();
        var start = new DateTime(2026, 11, 1, 20, 0, 0, DateTimeKind.Utc);
        GameSessionSummary S(int day, double? fps, string driver) => new() { Start = start.AddDays(day), Minutes = 40, Fps = fps, Low1 = fps / 2, Driver = driver, GpuTemp = 70 };
        host.HistoryFile.Games["cs2"] = [S(4, 100, "581.80"), S(3, 98, "581.80"), S(2, null, "566.36"), S(1, 150, "566.36"), S(0, 146, "566.36")];
        host.HistoryFile.Games["valorant"] = [S(5, 300, "581.80")];
        var (page, _) = await Open(host);
        page.Selected = page.Tiles.Single(t => t.Name == "Counter-Strike 2");
        var panel = page.Panel!;
        Assert.True(panel.HasHistory);
        Assert.Equal(5, panel.HistoryLines.Count);                     // only this game's sessions, newest first
        Assert.Equal(Txt.GameHistoryLine(start.AddDays(4), 40, 100, 50, null, 70), panel.HistoryLines[0]);
        Assert.Equal([Txt.GameHistoryDrop(Txt.GameHistoryDriver, "581.80", 148, 99)], panel.HistoryMarks);
        Assert.Equal(new[] { 146.0 / 150 * 48, 48, 98.0 / 150 * 48, 100.0 / 150 * 48 }.Select(h => Math.Round(h, 6)), panel.Trend.Select(b => Math.Round(b.Height, 6))); // oldest first, sessions without FPS left out
        Assert.Equal([false, false, true, false], panel.Trend.Select(b => b.Marked)); // the first session after the change
        page.Selected = page.Tiles.Single(t => t.Name == "Alan Wake 2");
        Assert.False(page.Panel!.HasHistory);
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
}
