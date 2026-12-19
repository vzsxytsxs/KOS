using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's notices (phase 26d), from sample data: a Steam download or update that finished (appmanifest files), a game that
/// crashed (its exit code, or Windows Error Reporting's folder), a controller's battery that runs low (said once).
/// </summary>
public sealed class CouchNoticesTests : IDisposable
{
    readonly string _steam = Path.Combine(Path.GetTempPath(), "kos-couch-steam-" + Guid.NewGuid().ToString("N"));

    public CouchNoticesTests() => Directory.CreateDirectory(Path.Combine(_steam, "steamapps"));
    public void Dispose() => Directory.Delete(_steam, true);

    static string Manifest(int id, string name, int flags, string build) =>
        $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"StateFlags\"\t\t\"{flags}\"\n\t\"buildid\"\t\t\"{build}\"\n}}\n";

    void Write(int id, string name, int flags, string build, int second)
    {
        var path = Path.Combine(_steam, "steamapps", $"appmanifest_{id}.acf");
        File.WriteAllText(path, Manifest(id, name, flags, build));
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 19, 12, 0, second, DateTimeKind.Utc)); // a new time: read again
    }

    [Fact]
    public void ADownloadOrAnUpdateThatFinished_IsSaidOnce_AndAnythingElseIsNot()
    {
        var steam = new SteamDownloads();
        Write(10, "Downloading", 1026, "1", 0);  // downloading
        Write(20, "Updating", 6, "5", 0);        // installed, an update waits
        Write(30, "Installed", 4, "7", 0);       // nothing going on
        Assert.Empty(steam.Look(_steam));        // the first look only learns

        Write(10, "Downloading", 4, "1", 1);
        Write(20, "Updating", 4, "6", 1);
        Write(40, "New", 4, "1", 1);             // first seen finished: nothing said it was downloading
        Assert.Equal(["Downloading", "Updating"], steam.Look(_steam).Select(a => a.Name));
        Assert.Empty(steam.Look(_steam));        // once

        Write(30, "Installed", 4, "8", 2);       // updated between two looks
        Assert.Equal(["Installed"], steam.Look(_steam).Select(a => a.Name));
        Assert.Empty(new SteamDownloads().Look(null)); // no Steam
    }

    [Fact]
    public void AManifest_IsReadOnlyWhenItIsOne()
    {
        Assert.Equal(new SteamApp(5, "Game", 4, "9"), SteamDownloads.Read(Manifest(5, "Game", 4, "9")));
        Assert.Null(SteamDownloads.Read("\"AppState\" { \"appid\" \"0\" \"name\" \"x\" }"));
        Assert.Null(SteamDownloads.Read("not a manifest"));
        Assert.Null(SteamDownloads.Read(null));
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(1u, false)]          // a plain nonzero code: many games quit that way
    [InlineData(0xC0000005u, true)]  // access violation
    [InlineData(0xC0000409u, true)]  // stack buffer overrun / abort
    [InlineData(0xC000013Au, false)] // closed from outside (Ctrl+C, the console closed)
    [InlineData(0xBFFFFFFFu, false)]
    public void AnExitCode_IsACrashOnlyWhenItIsAnException(uint code, bool crashed) => Assert.Equal(crashed, CouchNotices.Crashed(code));

    [Theory]
    [InlineData(0xC0000005u, false, GameEnd.Crashed)]
    [InlineData(0xC0000005u, true, GameEnd.Nothing)]   // closed from couch mode, by force even: never a crash
    [InlineData(1u, true, GameEnd.Nothing)]
    [InlineData(1u, false, GameEnd.MaybeReported)]     // Windows may still record it
    [InlineData(0u, false, GameEnd.MaybeReported)]     // a hang the user ended exits with 0 and is recorded all the same
    [InlineData(259u, false, GameEnd.Nothing)]         // still running: it just isn't the game found now
    public void AGamesEnd_IsACrash_OneWindowsMayRecord_OrNothingWhenCouchModeClosedIt(uint code, bool closedByUs, GameEnd end) =>
        Assert.Equal(end, CouchNotices.Ended(code, closedByUs));

    [Fact]
    public void WindowsErrorReportingsFolder_ForThatGame_SinceItStarted()
    {
        var since = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var after = since.AddMinutes(5);
        Assert.True(CouchNotices.Reported([("AppCrash_Game.exe_8a7d6c5b4a_1f2e3d4c", after)], "Game.exe", since));
        Assert.True(CouchNotices.Reported([("AppHang_Game.exe_8a7d6c5b4a_1f2e3d4c", after)], "game.exe", since));
        Assert.True(CouchNotices.Reported([("AppCrash_AVeryLongGameNa_8a7d6c5b4a_1f2e3d4c", after)], "AVeryLongGameName.exe", since)); // cut by WER
        Assert.False(CouchNotices.Reported([("AppCrash_Game.exe_8a7d6c5b4a_1f2e3d4c", since.AddSeconds(-1))], "Game.exe", since)); // older
        Assert.False(CouchNotices.Reported([("AppCrash_Other.exe_8a7d_1f2e", after)], "Game.exe", since));
        Assert.False(CouchNotices.Reported([("Kernel_141_8a7d_1f2e", after), ("AppCrash_", after)], "Game.exe", since));
    }

    [Fact]
    public void ALowBattery_IsSaidOnce_UntilItRisesAgain()
    {
        var said = false;
        Assert.False(CouchNotices.BatteryLow(80, -1, ref said));
        Assert.True(CouchNotices.BatteryLow(15, -1, ref said));
        Assert.False(CouchNotices.BatteryLow(10, -1, ref said)); // once
        Assert.False(CouchNotices.BatteryLow(-1, -1, ref said)); // on a cable: unknown, neither says nor forgets
        Assert.False(CouchNotices.BatteryLow(5, -1, ref said));
        Assert.False(CouchNotices.BatteryLow(60, -1, ref said)); // charged
        Assert.True(CouchNotices.BatteryLow(-1, 1, ref said));   // XInput's low level
        Assert.False(CouchNotices.BatteryLow(-1, 0, ref said));
        Assert.False(CouchNotices.BatteryLow(-1, 3, ref said));
        Assert.True(CouchNotices.BatteryLow(-1, 0, ref said));
    }

    [Fact]
    public void TheLine_NamesTheKindAndWhat() =>
        Assert.Equal("notice\tdownload\tA game\t0", CouchNotices.Line(CouchNoticeKind.Download, "A\tgame"));
}
