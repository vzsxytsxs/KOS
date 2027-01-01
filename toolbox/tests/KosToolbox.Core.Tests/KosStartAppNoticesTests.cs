using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The other apps' notifications (shell\start\NoticeCore.h) through KosStartCore.dll: what a toast shows, and Windows' file read while
/// another connection writes it (a file of the same tables, made here with Windows' own SQLite).
/// </summary>
public sealed class KosStartAppNoticesTests : IDisposable
{
    static KosStartAppNoticesTests()
    {
        var dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");
        Assert.True(File.Exists(dll), $"{dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(dll);
    }

    const string Core = "KosStartCore.dll", Lite = "winsqlite3.dll";
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosToast(string xml, char[] output, int length);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosAppIdOk(string app);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosAppListed(string settings, string app);
    [DllImport(Core)] static extern nint KosAppNoticesOpen();
    [DllImport(Core)] static extern void KosAppNoticesClose(nint reader);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosAppNotices(nint reader, string path, long now, long[] dismissed, ref int count, char[] output, int length);
    [DllImport(Lite)] static extern int sqlite3_open(byte[] file, out nint db);
    [DllImport(Lite)] static extern int sqlite3_close(nint db);
    [DllImport(Lite)] static extern int sqlite3_exec(nint db, byte[] sql, nint callback, nint context, nint error);

    const int Failed = 0, Busy = 1, Same = 2, New = 3;
    const long Epoch = 116444736000000000, Now = 134428330767604915, Hour = 36_000_000_000;

    readonly string _file = Path.Combine(Path.GetTempPath(), $"kos-notices-{Guid.NewGuid():N}.db");
    readonly nint _db, _reader = KosAppNoticesOpen();
    long[] _dismissed = [0];

    public KosStartAppNoticesTests()
    {
        Assert.Equal(0, sqlite3_open(Encoding.UTF8.GetBytes(_file + "\0"), out _db));
        Do("pragma journal_mode=wal");
        // As Windows 26300 makes them.
        Do("CREATE TABLE [NotificationHandler] ([RecordId] INTEGER PRIMARY KEY, [PrimaryId] TEXT NOT NULL COLLATE NOCASE, [HandlerType] TEXT)");
        Do("CREATE TABLE [Notification]([Order] INTEGER NOT NULL PRIMARY KEY, [Id] INTEGER NOT NULL, [HandlerId] INTEGER, [ActivityId] GUID, [Type] TEXT NOT NULL, [Payload] BLOB, [Tag] TEXT, [Group] TEXT, [ExpiryTime] INT64, [ArrivalTime] INT64, [DataVersion] INT64 DEFAULT '0', [PayloadType] TEXT NOT NULL, UNIQUE([Id]) ON CONFLICT REPLACE)");
        Do("insert into NotificationHandler values (1,'Mail_x!App','app:desktop'),(2,'{1AC1}\\Tool\\tool.exe','app:desktop')");
    }

    public void Dispose()
    {
        KosAppNoticesClose(_reader);
        sqlite3_close(_db);
        foreach (var f in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(f);
    }

    void Do(string sql) => Assert.Equal(0, sqlite3_exec(_db, Encoding.UTF8.GetBytes(sql + "\0"), 0, 0, 0));
    static string Toast(string title, string text = "") => $"<toast><visual><binding template=\"ToastGeneric\"><text>{title}</text><text>{text}</text></binding></visual></toast>";
    void Add(int id, int app, long at, string? xml = null, string type = "toast", long expires = 0, string kind = "Xml") =>
        Do($"insert into Notification([Id],[HandlerId],[Type],[Payload],[Tag],[Group],[ExpiryTime],[ArrivalTime],[PayloadType]) values ({id},{app},'{type}',cast('{xml ?? Toast("n" + id)}' as blob),'t{id}','g',{expires},{at},'{kind}')");

    (int Got, string[] Titles, string[] Lines) Read(long now = Now)
    {
        var numbers = new long[400];
        _dismissed.CopyTo(numbers, 0);
        var count = _dismissed.Length;
        var output = new char[600_000];
        var got = KosAppNotices(_reader, _file, now, numbers, ref count, output, output.Length);
        _dismissed = numbers[..count];
        var lines = new string(output, 0, Array.IndexOf(output, '\0')).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return (got, lines.Select(l => l.Split('|')[2]).ToArray(), lines);
    }

    static string Parse(string xml)
    {
        var output = new char[10_000];
        var ok = KosToast(xml, output, output.Length);
        var text = new string(output, 0, Array.IndexOf(output, '\0'));
        Assert.Equal(ok == 1, text.Length > 0);
        return text;
    }

    [Fact]
    public void NewestFirst_EachAppsTogether_WithWhatIdentifiesThem()
    {
        Add(1, 1, Now - 3 * Hour, Toast("Ana", "Olá, tudo bem?"));
        Add(2, 2, Now - 2 * Hour);
        Add(3, 1, Now - Hour);
        var (got, titles, lines) = Read();
        Assert.Equal(New, got);
        Assert.Equal(["n3", "Ana", "n2"], titles);
        Assert.Equal($"-1|Mail_x!App|Ana|Olá, tudo bem?|{(Now - 3 * Hour - Epoch) / 10000}|t1|g", lines[1]);
    }

    [Fact]
    public void NotRead_TilesExpiredBrokenAndHuge()
    {
        Add(1, 1, Now - 1, type: "tile");
        Add(2, 1, Now - 1, expires: Now - 1);
        Add(3, 1, Now - 1, "<toast><visual>");
        Add(4, 1, Now - 1, Toast(new string('x', 70_000)));
        Add(5, 1, Now - 1, kind: "Raw");
        Add(6, 1, Now - 1, expires: Now + 1);
        Add(7, 9, Now - 1); // no such app
        Assert.Equal(["n6"], Read().Titles);
    }

    [Fact]
    public void WhileWindowsWrites_OnlyAChangeIsReadAgain()
    {
        Add(1, 1, Now - 2);
        Assert.Equal(New, Read().Got);
        Assert.Equal(Same, Read().Got);
        Do("begin immediate");
        Add(2, 1, Now - 1);
        Assert.Equal(Same, Read().Got); // not there yet, and nobody waits
        Do("commit");
        var (got, titles, _) = Read();
        Assert.Equal((New, 2), (got, titles.Length));
        Do("delete from Notification where Id = 1");
        Assert.Equal(["n2"], Read().Titles);
    }

    [Fact]
    public void Reading_LeavesTheFileAsItWas()
    {
        Add(1, 1, Now - 1);
        byte[] Bytes(string f) { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var b = new byte[s.Length]; s.ReadExactly(b); return b; }
        var before = (Bytes(_file), Bytes(_file + "-wal"));
        Assert.Equal(New, Read().Got);
        Assert.Equal(before.Item1, Bytes(_file));
        Assert.Equal(before.Item2, Bytes(_file + "-wal"));
    }

    [Fact]
    public void Dismissed_StaysGone_ButNotANewOneWithItsId()
    {
        Add(1, 1, Now - 20);
        Add(2, 1, Now - 10);
        _dismissed = [0, 2, Now - 10, 77, 5];
        Assert.Equal(["n1"], Read().Titles);
        Assert.Equal([0, 2, Now - 10], _dismissed); // 77: Windows let it go
        Add(2, 1, Now - 5);
        Assert.Equal(["n2", "n1"], Read().Titles);
        Assert.Equal([0], _dismissed);
    }

    [Fact]
    public void Cleared_WhatComesAfterShows_AlsoWithTheClockSetBack()
    {
        Add(1, 1, Now - 20);
        Add(2, 1, Now - 10);
        _dismissed = [Now - 20];
        Assert.Equal(["n2"], Read().Titles);
        _dismissed = [Now + 100 * Hour];
        Add(3, 1, Now + 5);
        Assert.Equal(["n3"], Read(Now).Titles);
        Assert.Equal([Now], _dismissed);
    }

    [Fact]
    public void AtMost100()
    {
        for (var i = 1; i <= 120; i++) Add(i, 1, Now - 1000 + i);
        var titles = Read().Titles;
        Assert.Equal((100, "n120", "n21"), (titles.Length, titles[0], titles[^1]));
    }

    [Theory]
    [InlineData("alter table Notification rename column Payload to Body")]
    [InlineData("drop table NotificationHandler")]
    public void AnotherFormat_IsSaidNotGuessed(string change)
    {
        Add(1, 1, Now - 1);
        Assert.Equal(New, Read().Got);
        Do(change);
        Assert.Equal(Failed, Read().Got);
    }

    [Fact]
    public void NoFile_OrNotOne_Fails()
    {
        var other = Path.GetTempFileName();
        try
        {
            File.WriteAllText(other, new string('x', 5000));
            var numbers = new long[400];
            var count = 1;
            Assert.Equal(Failed, KosAppNotices(_reader, other, Now, numbers, ref count, new char[10], 10));
            Assert.Equal(Failed, KosAppNotices(_reader, other + ".none", Now, numbers, ref count, new char[10], 10));
            Assert.False(File.Exists(other + ".none"));
        }
        finally { File.Delete(other); }
    }

    /// <summary>What a notification says goes to no log and no file; what is kept of a dismissed one is numbers.</summary>
    [Fact]
    public void Content_StaysInMemory()
    {
        var folder = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "start");
        var code = File.ReadAllText(Path.Combine(folder, "AppNotices.h"));
        foreach (System.Text.RegularExpressions.Match log in System.Text.RegularExpressions.Regex.Matches(code, @"\bLog\((.*?)\);")) Assert.Matches("^L\"[^\"]*\"$", log.Groups[1].Value);
        Assert.DoesNotMatch(@"\bWriteText\(|WriteLogLine|OutputDebugString|ofstream|_wfopen|CreateFile", code);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(code, "RegSet"));
        Assert.Contains("DismissedName, REG_BINARY, numbers.data()", code);
        Assert.Contains("&db, SQLITE_OPEN_READONLY, nullptr)", File.ReadAllText(Path.Combine(folder, "StartCore.cpp")));
    }

    [Fact]
    public void AnAppSettingsKeepsOut_IsntListed()
    {
        const string hidden = "{1AC1}\\Tool\\tool.exe"; // its id's backslashes are keys, as Settings writes them
        var settings = $"Software\\KosTests-{Guid.NewGuid():N}";
        try
        {
            using (var off = Microsoft.Win32.Registry.CurrentUser.CreateSubKey($"{settings}\\{hidden}")) off.SetValue("ShowInActionCenter", 0);
            using (var on = Microsoft.Win32.Registry.CurrentUser.CreateSubKey($"{settings}\\On_x!App")) on.SetValue("ShowInActionCenter", 1);
            using (Microsoft.Win32.Registry.CurrentUser.CreateSubKey($"{settings}\\Unset_x!App")) { }
            Assert.Equal([0, 1, 1, 1], new[] { hidden, "On_x!App", "Unset_x!App", "Never_x!App" }.Select(app => KosAppListed(settings, app)));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(settings, throwOnMissingSubKey: false); }
        // The list goes through it, with Settings' own key.
        Assert.Contains(@"OnlyListed(view.Items, L""Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings"");",
            File.ReadAllText(Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "start", "AppNotices.h")));
    }

    static string Visual(string inside, string attributes = "") => $"<toast {attributes}><visual><binding template='ToastGeneric'>{inside}</binding></visual></toast>";

    [Fact]
    public void Toast_FirstTextIsTheTitle_TheOthersTheText()
    {
        Assert.Equal("A|b\nc|", Parse(Visual("<image src='https://example.invalid/x.png'/><text> A </text><text></text><group><subgroup><text>b</text></subgroup><subgroup><text>c</text></subgroup></group><text placement='attribution'>via X</text>")));
        Assert.Equal("Old|style|", Parse("<toast><visual><binding template='ToastText02'><text id='1'>Old</text><text id='2'>style</text></binding></visual></toast>"));
        Assert.Equal("a & <b>||", Parse(Visual("<text>a &amp; &lt;b></text>")));
    }

    [Fact]
    public void Toast_TooLong_IsCut_NeverInTheMiddleOfAPair()
    {
        var parts = Parse(Visual($"<text>{new string('t', 199)}\U0001F600</text><text>{new string('x', 900)}</text><text>{new string('y', 900)}</text>")).Split('|');
        Assert.Equal((new string('t', 199), 1000), (parts[0], parts[1].Length));
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("<tile><visual><binding><text>a</text></binding></visual></tile>")]
    [InlineData("<toast><visual><binding><text> </text></binding></visual></toast>")]
    [InlineData("<toast/>")]
    [InlineData("<!DOCTYPE toast [<!ENTITY a \"b\">]><toast><visual><binding><text>&a;</text></binding></visual></toast>")]
    public void NotAToast_IsRefused(string xml) => Assert.Equal("", Parse(xml));

    [Fact]
    public void NestedTooDeep_IsRefused() =>
        Assert.Equal("", Parse(Visual(string.Concat(Enumerable.Repeat("<group>", 5000)) + "<text>a</text>" + string.Concat(Enumerable.Repeat("</group>", 5000)))));

    [Theory]
    [InlineData("protocol", "https://example.invalid/a?b=1", "https://example.invalid/a?b=1")]
    [InlineData("protocol", "ms-settings:windowsupdate", "ms-settings:windowsupdate")]
    [InlineData("foreground", "https://example.invalid/", "")]
    [InlineData("protocol", "C:\\Windows\\notepad.exe", "")]
    [InlineData("protocol", "\\\\server\\share\\a.exe", "")]
    [InlineData("protocol", "FILE:///C:/Windows/notepad.exe", "")]
    [InlineData("protocol", "notepad.exe", "")]
    [InlineData("protocol", "a b:c", "")]
    [InlineData("protocol", "", "")]
    public void OnlyALinkOpens(string activation, string launch, string uri) =>
        Assert.Equal("T||" + uri, Parse(Visual("<text>T</text>", $"activationType='{activation}' launch='{launch}'")));

    [Fact]
    public void ALinkMeantForOneApp_IsntHandedToAnother() =>
        Assert.Equal("T||", Parse(Visual("<text>T</text>", "activationType='protocol' launch='myapp:token=1' protocolActivationTargetApplicationPfn='Maker.App_x'")));

    [Theory]
    [InlineData("Microsoft.WindowsStore_8wekyb3d8bbwe!App", 1)]
    [InlineData("{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\\WindowsPowerShell\\v1.0\\powershell.exe", 1)]
    [InlineData("C:\\Windows\\notepad.exe", 0)]
    [InlineData("\\\\server\\share\\a.exe", 0)]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0)]
    [InlineData("a\\..\\..\\b.exe", 0)]
    [InlineData("", 0)]
    public void AnAppsId_IsNeverAPath(string app, int ok) => Assert.Equal(ok, KosAppIdOk(app));
}
