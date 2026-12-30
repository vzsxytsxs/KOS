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
        Assert.False(GameAntiCheats.Scan(@"\\server\share\game").Clean);                 // not on this PC, and never asked for
        Assert.False(GameAntiCheats.Scan(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)).Clean); // not a game's own
        Assert.False(GameAntiCheats.Scan(@"C:\").Clean);
        Assert.False(GameAntiCheats.OnThisPc(@"Z:\Games", _ => DriveType.Network)); // a share with a letter
        Assert.True(GameAntiCheats.OnThisPc(@"D:\Games", _ => DriveType.Fixed) && GameAntiCheats.OnThisPc(@"E:\Games", _ => DriveType.Removable));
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
        using var mk2 = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{_root}\\whole\" \"{_root}\\game\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        mk2.WaitForExit();
        Assert.False(GameAntiCheats.Scan(Path.Combine(_root, "whole")).Clean); // the game's folder itself is a link
        Directory.Delete(Path.Combine(_root, "whole"));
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

    [Fact]
    public void AHiddenAntiCheatFolderIsFoundAndAFolderThatRefusesIsNotClean()
    {
        File_(@"game\game.exe"); File_(@"game\EasyAntiCheat\a"); File_(@"denied\game.exe"); File_(@"denied\sub\a.txt");
        new DirectoryInfo(Path.Combine(_root, @"game\EasyAntiCheat")).Attributes |= FileAttributes.Hidden | FileAttributes.System;
        Assert.Equal(["Easy Anti-Cheat"], GameAntiCheats.Scan(Path.Combine(_root, "game")).Found);

        // Refused: another program holds the folder (a denied one lists anyway for an elevated process, which has the backup privilege).
        Assert.True(GameAntiCheats.Scan(Path.Combine(_root, "denied")).Clean);
        using (var held = CreateFile(Path.Combine(_root, @"denied\sub"), 0x80000000 /* read */, FileShare.None, IntPtr.Zero, FileMode.Open, 0x02000000 /* a folder */, IntPtr.Zero))
        {
            Assert.False(held.IsInvalid);
            var scan = GameAntiCheats.Scan(Path.Combine(_root, "denied"));
            Assert.Empty(scan.Found);
            Assert.NotNull(scan.Problem);
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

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
        public World() => Guard = new(pid => Paths.GetValueOrDefault(pid), (f, _, _) => { Scans.Add(f); return Folders.GetValueOrDefault(f, Nothing); }, () => Loaded, a => { if (Slow) Pending.Enqueue(a); else a(); });
        /// <summary>The two games as the launcher lists them; the tests mark them by id.</summary>
        public static readonly IReadOnlyList<LibraryGame> Library =
        [
            new() { Id = "steam:1", Launcher = "Steam", Name = "Free", Folder = @"D:\G\kostestfree", Programs = ["kostestfree"] },
            new() { Id = "steam:2", Launcher = "Steam", Name = "Guarded", Folder = @"D:\G\kostestguarded", Programs = ["kostestguarded"] },
        ];
        public ProcessEntry Run(int pid, string name, string? folder = null, long create = 100)
        {
            Paths[pid] = $@"{folder ?? @"D:\G\" + Path.GetFileNameWithoutExtension(name)}\{name}";
            return P(pid, name, create);
        }
    }

    static AutoGamemodeSettings Settings(params string[] marked) => new()
    {
        OffDelaySeconds = 0, Games = [new GameEntry("kostestfree", "Free", false), new GameEntry("kostestguarded", "Guarded", false)],
        NoAntiCheat = marked.Length == 0 ? null : [.. marked],
    };
    static bool IsGame(string name) => name is Free or Guarded;
    static string? Reason(World w, AutoGamemodeSettings s, params ProcessEntry[] open) => w.Guard.Reason(open, Session, IsGame, s, World.Library);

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
        Assert.Equal(free, Reason(w, marked ? Settings("steam:1") : Settings(), w.Run(10, Free)) is null);
    }

    [Fact]
    public void WithTwoGamesOpenTheStricterOneHolds()
    {
        var w = new World();
        w.Folders[@"D:\G\kostestguarded"] = Eac;
        var (a, b) = (w.Run(10, Free), w.Run(20, Guarded));
        Assert.Null(Reason(w, Settings("steam:1", "steam:2"), a));
        Assert.Contains("Easy Anti-Cheat", Reason(w, Settings("steam:1", "steam:2"), a, b));
        Assert.Contains("isn't a game marked", Reason(w, Settings("steam:1"), a, b));
        Assert.Null(Reason(w, Settings("steam:1", "steam:2"), a)); // it closed
    }

    [Fact]
    public void NoGameOpenAnUnknownPathAndAnotherSessionsGameAreNotFree()
    {
        var w = new World();
        Assert.NotNull(Reason(w, Settings("steam:1")));
        Assert.NotNull(Reason(w, Settings("steam:1"), P(10, Free, session: Session + 1)));
        w.Paths[11] = null;
        Assert.Contains("couldn't be read", Reason(w, Settings("steam:1"), P(11, Free)));
    }

    [Fact]
    public void AnAntiCheatsProgramRunningOrOneThatCannotBeAskedAboutHoldsEveryGame()
    {
        var w = new World();
        var game = w.Run(10, Free);
        Assert.Contains("BEService", Reason(w, Settings("steam:1"), game, P(99, "BEService.exe", session: 0)));
        var broken = new AntiCheatGuard(_ => @"D:\G\kostestfree\a.exe", (_, _, _) => Nothing, () => throw new InvalidOperationException("no SCM"), a => a());
        Assert.Contains("no SCM", broken.Reason([game], Session, IsGame, Settings("steam:1"), World.Library));
    }

    [Fact]
    public void TheSearchRunsOncePerOpeningAndTheGameWaitsInSafeMode()
    {
        var w = new World { Slow = true };
        var answered = 0;
        w.Guard.Answered += () => answered++;
        var game = w.Run(10, Free);
        for (var i = 0; i < 5; i++) Assert.Contains("still being looked", Reason(w, Settings("steam:1"), game)); // nothing waits for it
        Assert.Single(w.Pending);
        w.Pending.Dequeue()();
        Assert.Equal(1, answered);
        for (var i = 0; i < 5; i++) Assert.Null(Reason(w, Settings("steam:1"), game, w.Run(11, Free))); // a second process of it: the same opening
        Assert.Single(w.Scans);
        // It closes, updates (an anti-cheat came with it) and opens again: looked at again.
        Reason(w, Settings("steam:1"));
        w.Folders[@"D:\G\kostestfree"] = Eac;
        var again = w.Run(12, Free, create: 200);
        Reason(w, Settings("steam:1"), again);
        w.Pending.Dequeue()();
        Assert.Contains("Easy Anti-Cheat", Reason(w, Settings("steam:1"), again));
        Assert.Equal(2, w.Scans.Count);
    }

    [Fact]
    public void TheMarkIsTheGamesNotItsProgramsName()
    {
        // Many games run as hl2.exe: marking one says nothing about another.
        LibraryGame[] library =
        [
            new() { Id = "steam:220", Launcher = "Steam", Name = "Half-Life 2", Folder = @"D:\Lib\Half-Life 2", Programs = ["kostestfree"] },
            new() { Id = "steam:440", Launcher = "Steam", Name = "Team Fortress 2", Folder = @"D:\Lib\Team Fortress 2", Programs = ["kostestfree"] },
        ];
        var w = new World();
        string? With(ProcessEntry p) => w.Guard.Reason([p], Session, IsGame, Settings("steam:220"), library);
        Assert.Null(With(w.Run(10, Free, @"D:\Lib\Half-Life 2\bin")));
        Assert.Equal([@"D:\Lib\Half-Life 2"], w.Scans); // from the install folder
        Assert.Contains("isn't a game marked", With(w.Run(11, Free, @"D:\Lib\Team Fortress 2")));
        Assert.Contains("isn't a game marked", With(w.Run(12, Free, @"D:\Elsewhere"))); // in no library: nothing it could be marked by
    }

    [Fact]
    public void AMarkOnAnAddedProgramIsForThatVeryProgram()
    {
        LibraryGame[] library = [new() { Id = @"added:d:\games\foo.exe", Launcher = "Added", Name = "Foo", Folder = @"D:\Games", Exe = @"D:\Games\kostestfree.exe", Programs = ["kostestfree", "kostestguarded"] }];
        var w = new World();
        string? With(params ProcessEntry[] open) => w.Guard.Reason(open, Session, IsGame, Settings(@"added:d:\games\foo.exe"), library);
        Assert.Null(With(w.Run(10, Free, @"D:\Games")));
        Assert.Contains("isn't a game marked", With(w.Run(11, Guarded, @"D:\Games\Other"))); // another game in a folder under it
        Assert.Contains("isn't a game marked", With(w.Run(12, Free, @"D:\Games\Other")));
    }

    [Theory]
    [InlineData("kostesthidden.exe", true, false, true)]        // taken out of automatic gamemode: no mark asked
    [InlineData("kostesthidden.exe", true, true, false)]        // but one found in its folder holds
    [InlineData("kostesthidden.exe", false, false, false)]      // a game the engine hasn't learned yet: like any unmarked one
    [InlineData("kostestupdatehidden.exe", false, false, true)] // a helper
    [InlineData("kostestupdatehidden.exe", false, true, false)]
    [InlineData("kostestnever.exe", false, false, true)]        // "never a game"
    public void ALibraryProgramThatIsNoGameToGamemodeHoldsOnlyForAReason(string name, bool off, bool found, bool free)
    {
        LibraryGame[] library = [.. World.Library, new LibraryGame { Id = "steam:3", Launcher = "Steam", Name = "Hidden", Folder = @"D:\Lib\Hidden", Programs = [] }];
        var w = new World();
        w.Folders[@"D:\Lib\Hidden"] = found ? Eac : Nothing;
        var settings = Settings("steam:1");
        settings.LibraryOff = off ? ["steam:3"] : null;
        var open = new[] { w.Run(10, Free), w.Run(20, name, @"D:\Lib\Hidden") };
        Assert.Equal(free, w.Guard.Reason(open, Session, IsGame, settings, library, n => n == "kostestnever.exe") is null);
    }

    [Fact]
    public void AGameThatReopensIsLookedAtAgainWhileItsLauncherStaysOpen()
    {
        var w = new World();
        var launcher = w.Run(5, "kostestlauncher.exe", @"D:\G\kostestfree");
        bool Game(string n) => IsGame(n) || n == "kostestlauncher.exe"; // its launcher, in the same folder: the same game
        string? Ask(IReadOnlyList<LibraryGame> library, params ProcessEntry[] open) => w.Guard.Reason(open, Session, Game, Settings("steam:1"), library);
        Assert.Null(Ask(World.Library, launcher, w.Run(10, Free)));
        Assert.Single(w.Scans); // opened together: one look
        w.Folders[@"D:\G\kostestfree"] = Eac; // the game closed and updated; the library is read again in the same tick
        Ask([.. World.Library], launcher);
        Assert.Contains("Easy Anti-Cheat", Ask([.. World.Library], launcher, w.Run(11, Free, create: DateTime.UtcNow.AddMinutes(1).ToFileTimeUtc()))); // opened after that look began
    }

    [Fact]
    public void ALookNobodyNeedsAnymoreIsNotStartedOrEndsEarly()
    {
        var w = new World { Slow = true };
        Reason(w, Settings("steam:1"), w.Run(10, Free));
        Reason(w, Settings("steam:1")); // closed before its turn
        w.Pending.Dequeue()();
        Assert.Empty(w.Scans);
        File_(@"game\game.exe");
        Assert.False(GameAntiCheats.Scan(Path.Combine(_root, "game"), stop: () => true).Clean);
    }

    [Fact]
    public void APathThatCouldNotBeReadIsAskedForAgain()
    {
        var w = new World();
        var game = w.Run(10, Free);
        var path = w.Paths[10];
        w.Paths[10] = null;
        Assert.NotNull(Reason(w, Settings("steam:1"), game));
        w.Paths[10] = path;
        Assert.Null(Reason(w, Settings("steam:1"), game));
    }

    // ---------- the engine ----------

    static GovernorConfig Config(params string[] marked) => new()
    {
        Profiles = [new Profile { Name = "Everyday", System = AntiCheatPolicyTests.Everything() }], AutoGamemode = Settings(marked),
    };

    static Engine Engine(World w, GovernorConfig config, AntiCheatMode mode = AntiCheatMode.Auto)
    {
        var library = new GameLibraryHost(() => new GovernorConfig(), save: _ => true);
        library.Use(new GameLibraryFile { Games = [.. World.Library] });
        var engine = new Engine { SystemEffects = false, Guard = w.Guard, CompatMode = () => mode, Library = library };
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
        var engine = Engine(w, Config("steam:1"));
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

    /// <summary>Writes down what the engine asked, in order; RTSS is made up.</summary>
    sealed class Asked : SafeModeEffects
    {
        public readonly List<string> Calls = new();
        public long Clock;
        public bool RtssStays, UndoFails;
        public override long NowMs => Clock;
        public override void StopDirector(ThreadDirector director, GamemodeSystemState state) => Calls.Add("director");
        public override void RestoreRtss(GamemodeSystemState state) { Calls.Add("rtss back"); if (!UndoFails) state.RtssLimitSet = null; }
        public override void ApplyRtss(GamemodeSystemState state, GamemodeSystemSettings settings) { Calls.Add("rtss " + settings.RtssFrameLimit); state.RtssLimitSet = (uint)settings.RtssFrameLimit; }
        public override GamemodeSystemState? ApplyAll(GamemodeSystemSettings settings) { Calls.Add("all " + settings.RtssFrameLimit); return new() { RtssLimitSet = (uint)settings.RtssFrameLimit }; }
        public override void Save(GamemodeSystemState state) => Calls.Add("save");
        public override string? StartRtss(out (int Pid, long Create)? started) { Calls.Add("start"); started = (77, 1); return null; }
        public override bool CloseRtss(int pid, long created) { Calls.Add($"close {pid}"); return !RtssStays; }
        public string[] Take() { var c = Calls.ToArray(); Calls.Clear(); return c; }
    }

    [Fact]
    public void WhatSafeModeDoesNotAllowIsUndoneInOrderDoneAgainAfterAndTriedAgainWhenItFails()
    {
        var (w, asked) = (new World(), new Asked());
        var library = new GameLibraryHost(() => new GovernorConfig(), save: _ => true);
        library.Use(new GameLibraryFile { Games = [.. World.Library] });
        var engine = new Engine { SystemEffects = false, Effects = asked, Guard = w.Guard, CompatMode = () => AntiCheatMode.Auto, Library = library };
        engine.Use(Config("steam:1"));
        Assert.Empty(asked.Take()); // nothing done yet, nothing to undo
        var (free, guarded) = (w.Run(10, Free), w.Run(20, Guarded));
        Tick(engine, guarded);                                        // gamemode on, in safe mode
        Assert.Empty(asked.Take());
        engine.SyncCompat([free]);
        Assert.Equal(["all 144", "start"], asked.Take());             // it ended: done now
        engine.SyncCompat([free, guarded]);
        Assert.Equal(["director", "rtss back", "save", "close 77"], asked.Take());
        engine.SyncCompat([free, guarded]);
        asked.Clock += 60_000;
        engine.SyncCompat([free, guarded]);
        Assert.Empty(asked.Take());                                   // all undone: not again
        engine.SyncCompat([free]);
        Assert.Equal(["rtss 144", "start"], asked.Take());

        (asked.UndoFails, asked.RtssStays) = (true, true);
        engine.SyncCompat([free, guarded]);
        Assert.Equal(["director", "rtss back", "save", "close 77"], asked.Take());
        asked.Clock += 4_000;
        engine.SyncCompat([free, guarded]);
        Assert.Empty(asked.Take());
        asked.Clock += 1_000;
        engine.SyncCompat([free, guarded]);
        Assert.Equal(["director", "rtss back", "save", "close 77"], asked.Take());
        asked.Clock += 9_999;
        engine.SyncCompat([free, guarded]);
        Assert.Empty(asked.Take());                                   // it failed again: now after 10 s
        asked.Clock += 1;
        (asked.UndoFails, asked.RtssStays) = (false, false);
        engine.SyncCompat([free, guarded]);
        Assert.Equal(["director", "rtss back", "save", "close 77"], asked.Take());
        asked.Clock += 60_000;
        engine.SyncCompat([free, guarded]);
        Assert.Empty(asked.Take());
    }

    [Fact]
    public void TheInterruptTraceRunsForTheNextGameButNotWithOneOpenOrAnAntiCheatOnThePc()
    {
        var w = new World();
        var engine = Engine(w, Config("steam:1"));
        engine.SyncCompat([]);
        Assert.True(Safe(engine) && engine.TraceWanted()); // safe mode, no game: the trace touches none
        engine.SyncCompat([w.Run(20, Guarded)]);
        Assert.False(engine.TraceWanted());
        w.Loaded = [AntiCheats.Vanguard];
        engine.SyncCompat([]);
        Assert.False(engine.TraceWanted());
        Assert.False(Engine(new World(), Config("steam:1"), AntiCheatMode.On).TraceWanted());
        Assert.True(Engine(new World(), Config(), AntiCheatMode.Off).TraceWanted());
        var off = Config("steam:1");
        off.Profiles[0].System.AvoidInterrupts = false;
        Assert.False(Engine(new World(), off).TraceWanted());
    }

    [Fact]
    public void TakingTheMarkBackCountsAtTheReload()
    {
        var w = new World();
        var engine = Engine(w, Config("steam:1"));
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
        var engine = Engine(w, Config("steam:1"), mode);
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
        var (free, guarded) = (World.Library[0], World.Library[1]);
        var auto = Engine(new World(), Config("steam:1"));
        Assert.Equal((false, true), (auto.AntiCheatHolds(free), auto.AntiCheatHolds(guarded)));
        Assert.True(Engine(new World { Loaded = [AntiCheats.Faceit] }, Config("steam:1")).AntiCheatHolds(free));
        Assert.True(Engine(new World(), Config("steam:1"), AntiCheatMode.On).AntiCheatHolds(free));
        Assert.False(Engine(new World(), Config(), AntiCheatMode.Off).AntiCheatHolds(guarded));
    }

    // ---------- the mark ----------

    [Fact]
    public void AFileFromSomeoneElseNeverCarriesTheMark()
    {
        var there = Config("steam:1");
        there.AutoGamemode.PerGame = [new PerGameSettings { Name = "kostestfree", FpsLimit = 60 }];
        var file = ProfileTransfer.ExportGames(there);
        Assert.DoesNotContain("steam:1", string.Join("", file));
        Assert.Null(ProfileTransfer.PlanGames(Config(), file, []).Result.AutoGamemode.NoAntiCheat);
        Assert.Equal(["steam:2"], ProfileTransfer.PlanGames(Config("steam:2"), file, []).Result.AutoGamemode.NoAntiCheat); // and what was said here stays
    }

    [Fact]
    public void TheMarkIsKeptOnceAndLeavesNothingBehind()
    {
        var a = new AutoGamemodeSettings();
        a.SetNoAntiCheat("steam:1", true);
        a.SetNoAntiCheat("steam:1", true);
        Assert.Equal(["steam:1"], a.NoAntiCheat);
        a.SetNoAntiCheat("steam:1", false);
        Assert.Null(a.NoAntiCheat);
    }

    // ---------- threads, RTSS ----------

    [Fact]
    public void SettingsReadWhileTheEngineRefreshesAreNeverTheOnesOfTheOtherState()
    {
        var raw = AntiCheatPolicyTests.Everything();
        var state = new AntiCheatState();
        using var stop = new CancellationTokenSource();
        var reader = Task.Run(() => { while (!stop.IsCancellationRequested) _ = state.Effective(raw); });
        for (var i = 0; i < 20_000; i++)
        {
            state.Refresh(() => false, raw, _ => { });
            state.Refresh(() => true, raw, _ => { });
            Assert.False(state.Effective(raw).ThreadDirector);
        }
        stop.Cancel();
        reader.Wait();
    }

    sealed class FakeRtss : IRtssProfiles
    {
        public readonly Dictionary<string, Rtss.FrameLimit> Limits = new() { [""] = new(75, 1) };
        public uint Mode = 1;
        public bool Broken;
        void Check() { if (Broken) throw new InvalidOperationException("RTSS's DLL is refused"); }
        public Rtss.FrameLimit ReadLimit(string profile) { Check(); return Limits[profile]; }
        public void WriteLimit(Rtss.FrameLimit limit, string profile) { Check(); Limits[profile] = limit; }
        public uint ReadMode() { Check(); return Mode; }
        public void WriteMode(uint mode) { Check(); Mode = mode; }
        public bool EnsureProfile(string exe) { Check(); return Limits.TryAdd(exe, Limits[""]); }
        public void DeleteProfile(string exe) { Check(); Limits.Remove(exe); }
    }

    static readonly GamemodeSystemSettings Limited = new() { RtssFrameLimit = 144, RtssLimiterMode = RtssLimiterMode.Reflex, RtssGameLimits = [new RtssGameLimit { Exe = "game.exe", Fps = 60 }] };

    [Fact]
    public void RtssGoesBackToWhatItHadAndLeavesTheJournal()
    {
        var (rtss, state) = (new FakeRtss(), new GamemodeSystemState());
        GamemodeSystem.ApplyRtss(state, Limited, rtss, _ => { });
        Assert.Equal((144u, 60u, 3u, true), (rtss.Limits[""].Limit, rtss.Limits["game.exe"].Limit, rtss.Mode, state.RtssHeld));
        GamemodeSystem.RestoreRtss(state, rtss);
        Assert.Equal((75u, 1u, false, false), (rtss.Limits[""].Limit, rtss.Mode, rtss.Limits.ContainsKey("game.exe"), state.RtssHeld));
        GamemodeSystem.ApplyRtss(state, Limited, rtss, _ => { }); // and again, as when the protected game closes
        rtss.Limits[""] = new(30, 1);                             // the user changed it meanwhile
        GamemodeSystem.RestoreRtss(state, rtss);
        Assert.Equal((30u, 1u, false), (rtss.Limits[""].Limit, rtss.Mode, state.RtssHeld));
    }

    [Fact]
    public void AnUndoThatFailsStaysInTheJournalWithTheValueFromBeforeGamemode()
    {
        var (rtss, state) = (new FakeRtss(), new GamemodeSystemState());
        GamemodeSystem.ApplyRtss(state, Limited, rtss, _ => { });
        rtss.Broken = true;
        GamemodeSystem.RestoreRtss(state, rtss);
        Assert.True(state is { RtssLimitSet: 144, RtssModeSet: 3, RtssGames.Count: 1 });
        rtss.Broken = false;
        var other = Limited.Copy();
        (other.RtssFrameLimit, other.RtssLimiterMode, other.RtssGameLimits) = (100, RtssLimiterMode.Async, [new RtssGameLimit { Exe = "game.exe", Fps = 50 }]);
        GamemodeSystem.ApplyRtss(state, other, rtss, _ => { }); // the limits changed before it could be undone
        Assert.Equal((75u, 1u), (state.RtssLimitBefore, state.RtssModeBefore));
        GamemodeSystem.RestoreRtss(state, rtss);
        Assert.Equal((75u, 1u, false, false), (rtss.Limits[""].Limit, rtss.Mode, rtss.Limits.ContainsKey("game.exe"), state.RtssHeld));
    }

    [Fact]
    public void OnlyTheVeryRtssThatWasStartedIsClosed()
    {
        using var p = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        var created = p.StartTime.ToUniversalTime().ToFileTimeUtc();
        var ended = new List<bool>();
        bool Loaders(bool end) { ended.Add(end); return ended.Count > 1; }
        Assert.False(Rtss.Close(p.Id, created - 1, Loaders)); // that one is gone (this is another process with its pid), but a loader stayed
        Assert.True(Rtss.Close(p.Id, created - 1, Loaders));
        Assert.False(p.HasExited);
        ended.Clear();
        Assert.False(Rtss.Close(p.Id, created, Loaders));     // it doesn't answer (no message queue): ended, and its loaders with it
        Assert.True(p.HasExited);
        Assert.Equal([true], ended);
    }
}
