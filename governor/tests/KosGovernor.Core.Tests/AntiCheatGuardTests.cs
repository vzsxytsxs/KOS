using System.Diagnostics;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Anti-cheat compatibility on Automatic: the search of a game's folder (real folders under %TEMP%), the decision for the games open now, and what the engine then
/// acts on. Nothing in Windows is changed or asked: paths, services and the search's thread are handed in.
/// </summary>
[Collection("ConfigStore.Root")] // the engine logs, and the log folder follows ConfigStore.Root
public sealed class AntiCheatGuardTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("kos-anticheat-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    string File_(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    // ---------- the folder ----------

    [Theory]
    [InlineData(@"game\EasyAntiCheat\readme.txt", "Easy Anti-Cheat")]
    [InlineData(@"game\bin\deep\er\EasyAntiCheat_EOS_Setup.exe", "Easy Anti-Cheat")]
    [InlineData(@"game\battleye\x", "BattlEye")]
    [InlineData(@"game\GameGuard.des", "nProtect GameGuard")]
    [InlineData(@"game\x3.xem", "XIGNCODE3")]
    [InlineData(@"game\__Installer\EAAntiCheat.Installer.exe", "EA Javelin")]
    [InlineData(@"game\randgrid.sys", "Ricochet")]
    [InlineData(@"game\AntiCheatExpert\a", "Anti-Cheat Expert")]
    [InlineData(@"game\pbsvc.exe", "PunkBuster")]
    public void AKnownNameAnywhereInTheFolderIsFound(string file, string name)
    {
        File_(@"game\game.exe");
        Assert.True(GameAntiCheats.Scan(Path.Combine(_root, "game")).Clean);
        File_(file);
        var scan = GameAntiCheats.Scan(Path.Combine(_root, "game"));
        Assert.Equal([name], scan.Found);
        Assert.False(scan.Clean);
    }

    [Fact]
    public void ANameThatOnlyLooksLikeOneIsNot()
    {
        File_(@"game\EasyAntiCheat.txt"); File_(@"game\my BattlEye notes\a"); File_(@"game\items.xemx"); File_(@"game\gameguard.desc");
        Assert.True(GameAntiCheats.Scan(Path.Combine(_root, "game")).Clean);
    }

    [Fact]
    public void AnAddedProgramIsAlsoLookedAtAboveItsOwnFolder()
    {
        File_(@"game\Game\Binaries\Win64\game.exe"); File_(@"game\EasyAntiCheat\a");
        var bin = Path.Combine(_root, @"game\Game\Binaries\Win64");
        Assert.True(GameAntiCheats.Scan(bin).Clean); // the launcher named the folder: nothing above it is the game's
        Assert.Equal(["Easy Anti-Cheat"], GameAntiCheats.Scan(bin, above: true).Found);
    }

    [Fact]
    public void WhatCannotBeCheckedWholeIsNotClean()
    {
        for (var i = 0; i < 5; i++) File_($@"game\{i}.txt");
        var game = Path.Combine(_root, "game");
        Assert.True(GameAntiCheats.Scan(game, max: 5).Clean);
        Assert.False(GameAntiCheats.Scan(game, max: 4).Clean);                       // more files than it reads
        Assert.False(GameAntiCheats.Scan(Path.Combine(_root, "gone")).Clean);         // no such folder
        Assert.False(GameAntiCheats.Scan(null).Clean);
        Assert.False(GameAntiCheats.Scan(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)).Clean); // not a game's own
        Assert.False(GameAntiCheats.Scan(@"C:\").Clean);
    }

    [Fact]
    public void AFolderThatLeadsElsewhereIsNotCleanAndNotFollowed()
    {
        File_(@"game\game.exe"); File_(@"other\EasyAntiCheat\a");
        using var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_root}\\game\\link\" \"{_root}\\other\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        mk.WaitForExit();
        var scan = GameAntiCheats.Scan(Path.Combine(_root, "game"));
        Directory.Delete(Path.Combine(_root, @"game\link")); // the link alone, before the folders go
        Assert.Equal(0, mk.ExitCode);
        Assert.Empty(scan.Found);
        Assert.False(scan.Clean);
    }

    [Fact]
    public void VanguardAndFaceitCountWhileNotStoppedOrWhenWindowsDoesNotSay()
    {
        Assert.Empty(GameAntiCheats.Loaded(_ => null));                                 // not installed
        Assert.Empty(GameAntiCheats.Loaded(_ => 1));                                    // installed, stopped
        Assert.Equal([AntiCheats.Vanguard], GameAntiCheats.Loaded(s => s == "vgk" ? 4u : null)); // the driver alone
        Assert.Equal([AntiCheats.Faceit], GameAntiCheats.Loaded(s => s == "FACEIT" ? 2u : 1u));  // starting
        Assert.Equal([AntiCheats.Vanguard], GameAntiCheats.Loaded(s => s == "vgc" ? throw new System.ComponentModel.Win32Exception(5) : null));
    }

    // ---------- the decision ----------

    static readonly int Session = Process.GetCurrentProcess().SessionId;
    static ProcessEntry P(int pid, string name, long create = 100, int? session = null) => new(pid, 1, name, create, 8, 0, session ?? Session, 0, Array.Empty<ThreadEntry>());
    const string Free = "kostestfree.exe", Guarded = "kostestguarded.exe";
    static readonly AntiCheatScan Nothing = new([], null), Eac = new(["Easy Anti-Cheat"], null), Unread = new([], "denied");

    /// <summary>A guard over made-up folders: each program runs from D:\G\(its name); the answers wait in <see cref="Pending"/> when <see cref="Slow"/>.</summary>
    sealed class World
    {
        public readonly Dictionary<string, AntiCheatScan> Folders = new();
        public readonly Dictionary<int, string?> Paths = new();
        public IReadOnlyList<string> Loaded = [];
        public readonly List<string> Scans = new();
        public readonly Queue<Action> Pending = new();
        public bool Slow;
        public readonly AntiCheatGuard Guard;
        public World() => Guard = new(pid => Paths.GetValueOrDefault(pid), (f, _) => { Scans.Add(f); return Folders.GetValueOrDefault(f, Nothing); }, () => Loaded, a => { if (Slow) Pending.Enqueue(a); else a(); });
        public ProcessEntry Run(int pid, string name, string? folder = null, long create = 100)
        {
            Paths[pid] = $@"{folder ?? @"D:\G\" + Path.GetFileNameWithoutExtension(name)}\{name}";
            return P(pid, name, create);
        }
    }

    static AutoGamemodeSettings Settings(params string[] marked) => new()
    {
        OffDelaySeconds = 0, Games = [new GameEntry("kostestfree", "Free", false), new GameEntry("kostestguarded", "Guarded", false)],
        PerGame = marked.Length == 0 ? null : marked.Select(m => new PerGameSettings { Name = m, NoAntiCheat = true }).ToList(),
    };
    static bool IsGame(string name) => name is Free or Guarded;
    static string? Reason(World w, AutoGamemodeSettings s, params ProcessEntry[] open) => w.Guard.Reason(open, Session, IsGame, s, []);

    [Theory]
    // marked, found, unreadable, on the PC -> free only when marked and nothing at all is against it
    [InlineData(true, false, false, false, true)]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, false, true, true, false)]
    public void AGameIsFreeOnlyWhenMarkedAndNothingWasFound(bool marked, bool found, bool unread, bool onPc, bool free)
    {
        var w = new World { Loaded = onPc ? [AntiCheats.Vanguard] : [] };
        w.Folders[@"D:\G\kostestfree"] = found ? Eac : unread ? Unread : Nothing;
        Assert.Equal(free, Reason(w, marked ? Settings("kostestfree") : Settings(), w.Run(10, Free)) is null);
    }

    [Fact]
    public void WithTwoGamesOpenTheStricterOneHolds()
    {
        var w = new World();
        w.Folders[@"D:\G\kostestguarded"] = Eac;
        var (a, b) = (w.Run(10, Free), w.Run(20, Guarded));
        Assert.Null(Reason(w, Settings("kostestfree", "kostestguarded"), a));
        Assert.Contains("Easy Anti-Cheat", Reason(w, Settings("kostestfree", "kostestguarded"), a, b));
        Assert.Contains("isn't marked", Reason(w, Settings("kostestfree"), a, b));
        Assert.Null(Reason(w, Settings("kostestfree", "kostestguarded"), a)); // it closed
    }

    [Fact]
    public void NoGameOpenAnUnknownPathAndAnotherSessionsGameAreNotFree()
    {
        var w = new World();
        Assert.NotNull(Reason(w, Settings("kostestfree")));
        Assert.NotNull(Reason(w, Settings("kostestfree"), P(10, Free, session: Session + 1)));
        w.Paths[11] = null;
        Assert.Contains("couldn't be read", Reason(w, Settings("kostestfree"), P(11, Free)));
    }

    [Fact]
    public void AnAntiCheatsProgramRunningOrOneThatCannotBeAskedAboutHoldsEveryGame()
    {
        var w = new World();
        var game = w.Run(10, Free);
        Assert.Contains("BEService", Reason(w, Settings("kostestfree"), game, P(99, "BEService.exe", session: 0)));
        var broken = new AntiCheatGuard(_ => @"D:\G\a\a.exe", (_, _) => Nothing, () => throw new InvalidOperationException("no SCM"), a => a());
        Assert.Contains("no SCM", broken.Reason([game], Session, IsGame, Settings("kostestfree"), []));
    }

    [Fact]
    public void TheSearchRunsOncePerOpeningAndTheGameWaitsInSafeMode()
    {
        var w = new World { Slow = true };
        var answered = 0;
        w.Guard.Answered += () => answered++;
        var game = w.Run(10, Free);
        for (var i = 0; i < 5; i++) Assert.Contains("still being looked", Reason(w, Settings("kostestfree"), game)); // nothing waits for it
        Assert.Single(w.Pending);
        w.Pending.Dequeue()();
        Assert.Equal(1, answered);
        for (var i = 0; i < 5; i++) Assert.Null(Reason(w, Settings("kostestfree"), game, w.Run(11, Free))); // a second process of it: the same opening
        Assert.Single(w.Scans);
        // It closes, updates (an anti-cheat came with it) and opens again: looked at again.
        Reason(w, Settings("kostestfree"));
        w.Folders[@"D:\G\kostestfree"] = Eac;
        var again = w.Run(12, Free, create: 200);
        Reason(w, Settings("kostestfree"), again);
        w.Pending.Dequeue()();
        Assert.Contains("Easy Anti-Cheat", Reason(w, Settings("kostestfree"), again));
        Assert.Equal(2, w.Scans.Count);
    }

    [Fact]
    public void ALibraryGameIsLookedThroughFromItsInstallFolderAndItsOtherProgramsShareTheMark()
    {
        var w = new World();
        var lib = new LibraryGame { Id = "steam:1", Launcher = "Steam", Name = "Free", Folder = @"D:\Lib\Free", Programs = ["kostestmain", "kostestfree"] };
        var other = w.Run(10, Free, @"D:\Lib\Free\bin");
        Assert.Null(w.Guard.Reason([other], Session, IsGame, Settings("kostestmain"), [lib]));
        Assert.Equal([@"D:\Lib\Free"], w.Scans);
    }

    [Fact]
    public void ALibraryGameThatDoesNotTurnGamemodeOnHoldsOnlyWhenOneIsFound()
    {
        var w = new World();
        var hidden = new LibraryGame { Id = "steam:2", Launcher = "Steam", Name = "Hidden", Folder = @"D:\Lib\Hidden", Programs = ["kosteshidden"] };
        var open = new[] { w.Run(10, Free), w.Run(20, "kostesthidden.exe", @"D:\Lib\Hidden") };
        Assert.Null(w.Guard.Reason(open, Session, IsGame, Settings("kostestfree"), [hidden])); // no mark asked: it isn't a game to gamemode
        var w2 = new World();
        w2.Folders[@"D:\Lib\Hidden"] = Eac;
        open = [w2.Run(10, Free), w2.Run(20, "kostesthidden.exe", @"D:\Lib\Hidden")];
        Assert.NotNull(w2.Guard.Reason(open, Session, IsGame, Settings("kostestfree"), [hidden]));
    }

    // ---------- the engine ----------

    static GovernorConfig Config(params string[] marked) => new()
    {
        Profiles = [new Profile { Name = "Everyday", System = AntiCheatPolicyTests.Everything() }], AutoGamemode = Settings(marked),
    };

    static Engine Engine(World w, GovernorConfig config, AntiCheatMode mode = AntiCheatMode.Auto)
    {
        var engine = new Engine { SystemEffects = false, Guard = w.Guard, CompatMode = () => mode };
        engine.Use(config);
        return engine;
    }

    static void Tick(Engine engine, params ProcessEntry[] open) { engine.SyncCompat(open); engine.Automatic(open.ToList()); }
    static bool Everything(Engine e) => e.Sys is { ThreadDirector: true, CleanMemory: true, RtssKeepRunning: true, RtssOsd: true, RtssFrameLimit: 144 } && e.Sys.RtssGameLimits.Count > 0;
    static bool Safe(Engine e) => e.Sys is { ThreadDirector: false, CleanMemory: false, RtssKeepRunning: false, RtssOsd: false, RtssFrameLimit: 0 } && e.Sys.RtssGameLimits.Count == 0;

    [Fact]
    public void SwitchingFromAFreeGameToAProtectedOneGoesBackToSafeModeWithGamemodeOn()
    {
        var w = new World();
        var engine = Engine(w, Config("kostestfree"));
        Assert.True(Safe(engine)); // no game yet
        var (free, guarded) = (w.Run(10, Free), w.Run(20, Guarded));
        Tick(engine, free);
        Assert.True(engine.Gamemode && Everything(engine));
        engine.SyncCompat([free, guarded]); // the first thing of the tick: safe before automatic gamemode looks
        Assert.True(engine.Gamemode && Safe(engine));
        Tick(engine, guarded);
        Assert.True(engine.Gamemode && Safe(engine));
        Tick(engine, free);
        Assert.True(Everything(engine));
    }

    [Fact]
    public void TakingTheMarkBackCountsAtTheReload()
    {
        var w = new World();
        var engine = Engine(w, Config("kostestfree"));
        Tick(engine, w.Run(10, Free));
        Assert.True(Everything(engine));
        engine.Use(Config());
        Assert.True(Safe(engine));
    }

    [Theory]
    [InlineData(AntiCheatMode.On, true)]
    [InlineData(AntiCheatMode.Off, false)]
    public void AlwaysOnAndOffStayTheSameForEveryGameAndLookThroughNothing(AntiCheatMode mode, bool safe)
    {
        var w = new World();
        var engine = Engine(w, Config("kostestfree"), mode);
        foreach (var open in new[] { new[] { w.Run(10, Free) }, [w.Run(20, Guarded)], [] })
        {
            Tick(engine, open);
            Assert.Equal((safe, !safe), (Safe(engine), Everything(engine)));
        }
        Assert.Empty(w.Scans);
    }

    [Fact]
    public void CouchModesPageAsksPerGame()
    {
        var (free, guarded) = (new LibraryGame { Programs = ["kostestfree"] }, new LibraryGame { Programs = ["kostestguarded"] });
        var auto = Engine(new World(), Config("kostestfree"));
        Assert.Equal((false, true), (auto.AntiCheatHolds(free), auto.AntiCheatHolds(guarded)));
        Assert.True(Engine(new World(), Config("kostestfree"), AntiCheatMode.On).AntiCheatHolds(free));
        Assert.False(Engine(new World(), Config(), AntiCheatMode.Off).AntiCheatHolds(guarded));
    }

    // ---------- the mark ----------

    [Fact]
    public void AFileFromSomeoneElseNeverLiftsSafeModeNorLosesWhatWasSaidHere()
    {
        var there = Config("kostestfree");
        there.AutoGamemode.PerGame![0].FpsLimit = 60;
        var (here, _) = ProfileTransfer.PlanGames(Config(), ProfileTransfer.ExportGames(there), []);
        Assert.Equal((60, null), (here.AutoGamemode.SettingsFor("kostestfree")!.FpsLimit, here.AutoGamemode.SettingsFor("kostestfree")!.NoAntiCheat));
        there.AutoGamemode.PerGame![0].NoAntiCheat = null;
        (here, _) = ProfileTransfer.PlanGames(Config("kostestfree"), ProfileTransfer.ExportGames(there), []);
        Assert.True(here.AutoGamemode.SettingsFor("kostestfree")!.NoAntiCheat);
        Assert.Empty(ProfileTransfer.ExportGames(Config("kostestfree"))); // nothing but the mark: nothing to share
    }
}
