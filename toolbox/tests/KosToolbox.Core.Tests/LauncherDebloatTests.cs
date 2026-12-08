using KosToolbox.Core.Debloat;
using KosToolbox.Core.Startup;
using Xunit;

namespace KosToolbox.Core.Tests;

public class LauncherDebloatTests
{
    sealed class FakeSource(StartupGroup group) : IStartupProvider
    {
        public string Name => "fake";
        public StartupGroup Group => group;
        public bool AdvancedOnly => false;
        public IEnumerable<StartupEntry> Collect(bool advanced) => Array.Empty<StartupEntry>();
        public Task SetEnabledAsync(StartupEntry entry, bool enable, CancellationToken ct) => Task.CompletedTask;
    }

    static readonly IStartupProvider Run = new FakeSource(StartupGroup.Logon), Tasks = new FakeSource(StartupGroup.ScheduledTasks), Services = new FakeSource(StartupGroup.Services);

    static StartupEntry Entry(string id, string image, bool? enabled, IStartupProvider? source = null, string? readOnly = null) => new()
    {
        Provider = source ?? Run, Id = id, Name = id, Location = "HKCU\\Run", Source = "Run", Command = $"\"{image}\" -silent", ImagePath = image, Enabled = enabled, ReadOnlyReason = readOnly,
    };

    static readonly Launcher Riot = new("riot", "Riot Client", "riot", () => @"F:\Riot Games\Riot Client\RiotClientServices.exe",
        () => new[] { @"F:\Riot Games\Riot Client" }, new[] { "RiotClientServices" });

    [Fact]
    public void OnlyTheLaunchersOwnSwitchableEntriesCountAndNeverAnAnticheat()
    {
        Assert.True(LauncherDebloat.Owns(Riot, Entry("RiotClient", @"F:\Riot Games\Riot Client\RiotClientServices.exe", true)));
        Assert.True(LauncherDebloat.Owns(Riot, Entry("task", "F:/Riot Games/Riot Client/RiotClientServices.exe", true, Tasks)));   // forward slashes too
        Assert.False(LauncherDebloat.Owns(Riot, Entry("vgtray", @"C:\Program Files\Riot Vanguard\vgtray.exe", true)));             // Vanguard's tray: another folder and an anticheat
        Assert.False(LauncherDebloat.Owns(Riot, Entry("vgtray-inside", @"F:\Riot Games\Riot Client\vgtray.exe", true)));           // an anticheat inside the launcher's folder
        Assert.False(LauncherDebloat.Owns(Riot, Entry("eac", @"F:\Riot Games\Riot Client\EasyAntiCheat\EasyAntiCheat_EOS.exe", true)));
        Assert.False(LauncherDebloat.Owns(Riot, Entry("sibling", @"F:\Riot Games\Riot Client Extra\x.exe", true)));               // a folder whose name only starts the same
        Assert.False(LauncherDebloat.Owns(Riot, Entry("svc", @"F:\Riot Games\Riot Client\RiotClientServices.exe", true, Services))); // services are never this option's
        Assert.False(LauncherDebloat.Owns(Riot, Entry("noimage", "", true)));
        foreach (var anticheat in new[] { @"C:\Program Files\EA\AC\EAAntiCheat.GameService.exe", @"C:\Program Files (x86)\Common Files\BattlEye\BEService.exe",
                     @"C:\Program Files\FACEIT AC\faceit.exe", @"D:\x\BEService_x64.exe", @"C:\Program Files\Riot Vanguard\vgc.exe" })
            Assert.True(LauncherDebloat.IsAnticheat(anticheat), anticheat);
        Assert.False(LauncherDebloat.IsAnticheat(@"C:\Program Files (x86)\Steam\steam.exe"));
        // by folder alone: a program with another name inside an anticheat's folder
        foreach (var inFolder in new[] { @"C:\Program Files\EA\AC\helper.exe", @"C:\Program Files (x86)\Common Files\BattlEye\launcher.exe",
                     @"C:\Program Files\Riot Vanguard\installer.exe", @"C:\Program Files (x86)\EasyAntiCheat_EOS\updater.exe", @"C:\Program Files\FACEIT AC\x.exe" })
            Assert.True(LauncherDebloat.IsAnticheat(inFolder), inFolder);
    }

    [Fact]
    public void TheStateFollowsWhatWindowsWouldStart()
    {
        Assert.Equal(DebloatState.Applied, LauncherDebloat.State(Array.Empty<StartupEntry>()));   // no entry: nothing starts with Windows
        Assert.Equal(DebloatState.NotApplied, LauncherDebloat.State(new[] { Entry("a", @"F:\a.exe", true), Entry("b", @"F:\b.exe", true) }));
        Assert.Equal(DebloatState.Partial, LauncherDebloat.State(new[] { Entry("a", @"F:\a.exe", true), Entry("b", @"F:\b.exe", false) }));
        Assert.Equal(DebloatState.Applied, LauncherDebloat.State(new[] { Entry("a", @"F:\a.exe", false), Entry("once", @"F:\b.exe", true, readOnly: "RunOnce") }));
    }

    [Fact]
    public async Task ApplySwitchesOffOnlyTheLaunchersEntriesAndUndoBringsThemBack()
    {
        // "riot-off" was already switched off by the user: Apply leaves it alone and Undo doesn't turn it on
        var state = new Dictionary<string, bool> { ["RiotClient"] = true, ["riot-task"] = true, ["riot-off"] = false, ["vgtray"] = true, ["Spotify"] = true };
        var images = new Dictionary<string, string>
        {
            ["RiotClient"] = @"F:\Riot Games\Riot Client\RiotClientServices.exe", ["riot-task"] = @"F:\Riot Games\Riot Client\RiotClientServices.exe",
            ["riot-off"] = @"F:\Riot Games\Riot Client\RiotClientUx.exe",
            ["vgtray"] = @"C:\Program Files\Riot Vanguard\vgtray.exe", ["Spotify"] = @"C:\Users\u\AppData\Roaming\Spotify\Spotify.exe",
        };
        var memory = Path.Combine(Path.GetTempPath(), "kos-launchers-" + Guid.NewGuid().ToString("N") + ".json");
        var switched = new List<(string, bool)>();
        IReadOnlyList<StartupEntry> Entries() => state.Select(kv => Entry(kv.Key, images[kv.Key], kv.Value, kv.Key == "riot-task" ? Tasks : Run)).ToList();
        Task Set(StartupEntry e, bool enable, CancellationToken _)
        {
            Assert.False(LauncherDebloat.IsAnticheat(e.ImagePath)); // the writer never reaches an anticheat
            switched.Add((e.Id, enable));
            state[e.Id] = enable;
            return Task.CompletedTask;
        }
        var app = LauncherDebloat.App(Riot, Entries, Set, () => memory);
        var option = Assert.Single(app.Options);
        Assert.True(option.NeedsAdmin);
        Assert.False(app.ForceClose);
        try
        {
            Assert.Equal(DebloatState.Partial, option.Read());

            await option.Apply(CancellationToken.None);
            Assert.Equal(new[] { ("RiotClient", false), ("riot-task", false) }, switched); // never one already in the asked state
            Assert.Equal(DebloatState.Applied, option.Read());
            Assert.True(state["vgtray"]);
            Assert.True(state["Spotify"]);

            switched.Clear();
            await option.Undo!(CancellationToken.None);
            Assert.Equal(new[] { ("RiotClient", true), ("riot-task", true) }, switched);
            Assert.False(state["riot-off"]);
            Assert.Equal(DebloatState.Partial, option.Read());

            // nothing remembered (switched off outside KOS): Undo turns every one on, as asked
            state["RiotClient"] = state["riot-task"] = false;
            switched.Clear();
            await option.Undo!(CancellationToken.None);
            Assert.Equal(new[] { ("RiotClient", true), ("riot-task", true), ("riot-off", true) }, switched);
            Assert.Equal(DebloatState.NotApplied, option.Read());
        }
        finally { File.Delete(memory); }
    }

    [Fact]
    public void AFolderFromAUserWritableSourceMustBeTheLaunchersOwn()
    {
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(new[] { Path.Combine(pf86, "Steam") }, LauncherDebloat.SafeFolder(Path.Combine(pf86, "Steam", "steam.exe"), "steam.exe"));
        Assert.Equal(new[] { @"F:\Riot Games\Riot Client" }, LauncherDebloat.SafeFolder(@"F:\Riot Games\Riot Client\RiotClientServices.exe", "RiotClientServices.exe"));
        // a planted SteamExe or rc_default: another program's name, Windows' own folders, a drive's root, a top folder
        Assert.Empty(LauncherDebloat.SafeFolder(Path.Combine(windows, "System32", "SecurityHealthSystray.exe"), "steam.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(Path.Combine(windows, "System32", "steam.exe"), "steam.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(Path.Combine(windows, "steam.exe"), "steam.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(@"C:\steam.exe", "steam.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(Path.Combine(pf86, "steam.exe"), "steam.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RiotClientServices.exe"), "RiotClientServices.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(null, "steam.exe"));
        Assert.Empty(LauncherDebloat.SafeFolder(@"F:\Games\Steam\desktop.ini", "steam.exe")); // another file in an ordinary folder

        // and only the launcher's own programs in that folder: a planted steam.exe's folder owns nothing else
        var steam = new Launcher("steam", "Steam", "steam", () => null, () => new[] { @"F:\Games" }, new[] { "steam" }, new[] { "steam.exe" });
        Assert.True(LauncherDebloat.Owns(steam, Entry("Steam", @"F:\Games\steam.exe", true)));
        Assert.False(LauncherDebloat.Owns(steam, Entry("Other", @"F:\Games\Backup\agent.exe", true)));

        // never a share: checking it would send this account's credentials to the server
        Assert.False(LauncherDebloat.IsLocal(@"\\server\share\steam.exe"));
        Assert.False(LauncherDebloat.IsLocal(@"\\?\UNC\server\share\steam.exe"));
        Assert.False(LauncherDebloat.IsLocal(@"\\.\C:\steam.exe"));
        Assert.False(LauncherDebloat.IsLocal(@"steam.exe"));
        Assert.False(LauncherDebloat.IsLocal(null));
        Assert.True(LauncherDebloat.IsLocal(Path.Combine(windows, "notepad.exe")));
        Assert.Null(LauncherDebloat.RiotClientExe("{\"rc_default\": \"//server/share/RiotClientServices.exe\"}"));
        var device = @"\\?\" + Path.Combine(windows, "notepad.exe"); // a file that exists, through a prefix the check refuses: the refusal comes before File.Exists
        Assert.True(File.Exists(device));
        Assert.Null(LauncherDebloat.RiotClientExe($"{{\"rc_default\": \"{device.Replace('\\', '/')}\"}}"));
    }

    [Fact]
    public void TheRiotClientPathComesFromItsInstallsFile()
    {
        var exe = Path.Combine(Path.GetTempPath(), "kos-riot-" + Guid.NewGuid().ToString("N"), "RiotClientServices.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe, "");
        try
        {
            Assert.Equal(exe, LauncherDebloat.RiotClientExe($"{{\"rc_default\": \"{exe.Replace('\\', '/')}\", \"rc_live\": \"x\"}}"));
            Assert.Null(LauncherDebloat.RiotClientExe("{\"rc_default\": \"Z:/nowhere/RiotClientServices.exe\"}"));
            Assert.Null(LauncherDebloat.RiotClientExe("not json"));
            Assert.Null(LauncherDebloat.RiotClientExe(null));
        }
        finally { Directory.Delete(Path.GetDirectoryName(exe)!, true); }
    }

    [Fact]
    public void EveryLauncherIsInTheCatalogAndRunsElevatedOnlyByItsIds()
    {
        var ids = new[] { "steam", "epic", "riot", "ea", "battlenet", "nvidia-app", "amd-software" };
        Assert.Equal(ids, LauncherDebloat.All.Select(l => l.Id));
        foreach (var id in ids)
        {
            var app = DebloatCatalog.Apps.Single(a => a.Id == id);
            Assert.Equal("autostart", Assert.Single(app.Options).Id);
            var (a, o) = DebloatCatalog.Validate(new DebloatJob { App = id, Option = "autostart", Undo = true });
            Assert.Same(app, a);
            Assert.NotNull(o.Undo);
        }
        Assert.Throws<InvalidOperationException>(() => DebloatCatalog.Validate(new DebloatJob { App = "riot", Option = "vgc" }));
        // no launcher's folder is an anticheat's
        Assert.All(LauncherDebloat.All.SelectMany(l => l.Roots()), r => Assert.False(LauncherDebloat.IsAnticheat(r + "\\x.exe"), r));
    }
}
