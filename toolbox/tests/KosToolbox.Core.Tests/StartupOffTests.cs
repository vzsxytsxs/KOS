using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Startup;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>What the user turned off in KOS and came back: a real Run entry made for the test (deleted at the end), the two files in a temp folder.</summary>
[Collection("AppPaths.DataRoot")]
public sealed class StartupOffTests : IDisposable
{
    const string RunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    readonly string _name = "KOS test " + Guid.NewGuid().ToString("N"), _root = Path.Combine(Path.GetTempPath(), "kos-startupoff-" + Guid.NewGuid().ToString("N"));
    readonly string _data = AppPaths.DataRoot, _kos = AppPaths.TheKosRoot;
    readonly ITestOutputHelper _out;
    string Id => $@"run|HKCU\{RunPath}|{_name}";

    public StartupOffTests(ITestOutputHelper output)
    {
        _out = output;
        (AppPaths.DataRoot, AppPaths.TheKosRoot) = (Path.Combine(_root, "data"), Path.Combine(_root, "TheKOS"));
        using var run = Registry.CurrentUser.CreateSubKey(RunPath);
        run.SetValue(_name, @"C:\nowhere\kostest.exe");
    }

    public void Dispose()
    {
        using (var run = Registry.CurrentUser.OpenSubKey(RunPath, true)) run?.DeleteValue(_name, false);
        Approved(null);
        StartupOff.IsAdmin = () => Elevation.IsAdmin;
        (AppPaths.DataRoot, AppPaths.TheKosRoot) = (_data, _kos);
        try { Directory.Delete(_root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temp cleanup: left to the OS */ }
    }

    /// <summary>What a program does when it turns itself on again: the flag as "on", or gone.</summary>
    void Approved(byte[]? flag)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartupApproved.Root + @"\Run");
        if (flag is null) key.DeleteValue(_name, false); else key.SetValue(_name, flag, RegistryValueKind.Binary);
    }

    StartupEntry Entry() => new RunKeyProvider().Collect(false).Single(e => e.Id == Id);
    static StartupEntry Machine(string id) => new() { Provider = new RunKeyProvider(), Id = id, Name = "All users", Location = "", Source = "", MachineWide = true };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEntryTurnedOffInKosThatComesBackIsSaidAndCanBeTurnedOffAgain(bool rewritten)
    {
        await StartupManager.SetEnabledAsync(Entry(), false);
        Assert.Empty(StartupOff.CameBack());
        Approved(rewritten ? [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] : null);
        var back = Assert.Single(StartupOff.CameBack());
        Assert.Equal((Id, _name), (back.Id, back.Name));
        Assert.True(Entry().Enabled); // KOS turned nothing off by itself
        await StartupManager.SetEnabledAsync(Entry(), false);
        Assert.False(Entry().Enabled);
        Assert.Empty(StartupOff.CameBack());
        Assert.Single(StartupOff.All()); // still watched, once
    }

    [Fact]
    public async Task TurnedOnInKosLeftOnOrNeverTurnedOffIsNotABack()
    {
        Assert.Empty(StartupOff.CameBack()); // on, never turned off here
        await StartupManager.SetEnabledAsync(Entry(), false);
        await StartupManager.SetEnabledAsync(Entry(), true);
        Assert.Empty(StartupOff.CameBack());
        await StartupManager.SetEnabledAsync(Entry(), false);
        Approved(null);
        StartupOff.Forget(Id); // "Leave it on"
        Assert.Empty(StartupOff.CameBack());
    }

    [Fact]
    public async Task GoneIsNotBackButStaysWatchedUnlessKosRemovedIt()
    {
        await StartupManager.SetEnabledAsync(Entry(), false);
        using (var run = Registry.CurrentUser.OpenSubKey(RunPath, true)!) run.DeleteValue(_name);
        Approved(null);
        Assert.Empty(StartupOff.CameBack());
        using (var run = Registry.CurrentUser.OpenSubKey(RunPath, true)!) run.SetValue(_name, @"C:\nowhere\kostest.exe"); // the update put it back
        Assert.Single(StartupOff.CameBack());

        var backup = await StartupRemoval.RemoveAsync(Entry());
        try
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunPath, true)!) run.SetValue(_name, @"C:\nowhere\kostest.exe");
            Assert.Empty(StartupOff.CameBack());
        }
        finally { Directory.Delete(backup, true); }
    }

    [Fact]
    public void AllUsersEntriesAreWithTheAdministratorsDataAndTheUsersFileWins()
    {
        if (!Elevation.IsAdmin) { _out.WriteLine("NOT RUN: needs an elevated shell."); return; }
        var admin = Path.Combine(AppPaths.TheKosRoot, "Toolbox", "startup-off.json");
        StartupOff.Remember(Machine("service|a"));
        Assert.True(File.Exists(admin));
        Assert.Equal("service|a", Assert.Single(StartupOff.All()).Id);
        StartupOff.IsAdmin = () => false; // a Toolbox without administrator rights can't change that file
        var before = File.ReadAllText(admin);
        StartupOff.Forget("SERVICE|A");
        Assert.Empty(StartupOff.All());
        Assert.Equal(before, File.ReadAllText(admin));
        StartupOff.Remember(Machine("service|a")); // off again: watched again
        Assert.Single(StartupOff.All());
        StartupOff.IsAdmin = () => true;
        StartupOff.Forget("service|a");
        Assert.Empty(StartupOff.All());
        Assert.DoesNotContain("service|a", File.ReadAllText(admin));
    }

    [Theory]
    [InlineData("""{"Items":null}""")]
    [InlineData("""{"Items":[null,{"Id":null}]}""")]
    [InlineData("not json")]
    public async Task ADamagedFileIsAnEmptyOne(string text)
    {
        Directory.CreateDirectory(AppPaths.DataRoot);
        File.WriteAllText(Path.Combine(AppPaths.DataRoot, "startup-off.json"), text);
        Assert.Empty(StartupOff.All());
        await StartupManager.SetEnabledAsync(Entry(), false);
        Assert.Equal(Id, Assert.Single(StartupOff.All()).Id);
    }

    [Theory]
    [InlineData("driver|disk", "disk (Driver)")]
    [InlineData("service|WinDefend", "WinDefend (Service)")]
    [InlineData(@"task|\A\Updater", "Updater (Scheduled task)")]
    [InlineData(@"folder|C:\x\App.lnk", "App")]
    [InlineData(@"run|HKCU\Run|My|App", "My|App")]
    public void TheNameIsTheIdsNeverTheFiles(string id, string name)
    {
        Directory.CreateDirectory(AppPaths.DataRoot);
        File.WriteAllText(Path.Combine(AppPaths.DataRoot, "startup-off.json"), System.Text.Json.JsonSerializer.Serialize(new { Items = new[] { new { Id = id, Name = "Discord" } } }));
        Assert.Equal(name, Assert.Single(StartupOff.All()).Name);
    }

    [Theory]
    [InlineData("<Settings><Enabled>false</Enabled></Settings>", false)]
    [InlineData("<Settings><Enabled>true</Enabled></Settings>", true)]
    [InlineData("<Settings />", true)]
    [InlineData("<Triggers><LogonTrigger><Enabled>false</Enabled></LogonTrigger></Triggers><Settings />", true)] // a trigger's own switch isn't the task's
    public void ATasksSwitchIsReadFromItsDefinition(string body, bool on) =>
        Assert.Equal(on, StartupOff.TaskIsOn(new StringReader($"""<?xml version="1.0" encoding="UTF-16"?><Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">{body}</Task>""")));

    [Theory]
    [InlineData("service|kos-no-such-service")]
    [InlineData(@"service|..\Control")]
    [InlineData(@"task|\..\config\SAM")]
    [InlineData(@"task|\kos no such task")]
    [InlineData(@"folder|C:\kos-nowhere\x.lnk")]
    [InlineData(@"folder|\\127.0.0.1\C$\Windows\win.ini")] // never a share, nor a file elsewhere
    [InlineData(@"folder|C:\Windows\win.ini")]
    [InlineData(@"task|\x/../../drivers/etc/hosts")]
    [InlineData("run|HKCU")]
    [InlineData(@"run|HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion|ProductName")] // there, but not a Run key
    [InlineData("something else")]
    [InlineData("")]
    public void WhatIsGoneOrOddIsUnknown(string id) => Assert.Null(StartupOff.IsOn(id));

    [Fact]
    public void ATaskIsOnlyReadInsideTheTasksFolder()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "task.xml");
        File.WriteAllText(file, "<Task><Settings /></Task>"); // read, it would be "on"
        var way = Path.GetRelativePath(Path.Combine(Environment.SystemDirectory, "Tasks"), file);
        if (Path.IsPathRooted(way)) { _out.WriteLine("NOT RUN: the temp folder is on another drive."); return; }
        Assert.True(File.Exists(Path.Combine(Environment.SystemDirectory, "Tasks") + "\\" + way));
        Assert.Null(StartupOff.IsOn("task|\\" + way));
        Assert.Null(StartupOff.IsOn("task|\\" + way.Replace('\\', '/')));
    }

    /// <summary>The same answer as the Startup page's own sources, for every entry of this PC that can be read; and what the check costs with all of them.</summary>
    [Fact]
    public void AgreesWithTheStartupPage()
    {
        var entries = new IStartupProvider[] { new RunKeyProvider(), new StartupFolderProvider(), new ScheduledTaskProvider(), new ServiceStartupProvider(drivers: false) }
            .SelectMany(p => p.Collect(true)).Where(e => e.CanToggle).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var read = entries.Select(e => (e.Id, e.Enabled, Mine: StartupOff.IsOn(e.Id))).ToList();
        _out.WriteLine($"{entries.Count} entries read in {watch.Elapsed.TotalMilliseconds:0} ms; {read.Count(r => r.Mine is null)} unknown.");
        Assert.All(read.Where(r => r.Mine is not null), r => Assert.True(r.Enabled == r.Mine, r.Id));
        Assert.Contains(read, r => r.Mine is not null && r.Id.StartsWith("service|", StringComparison.Ordinal));
        if (Elevation.IsAdmin) Assert.Contains(read, r => r.Mine is not null && r.Id.StartsWith("task|", StringComparison.Ordinal));
    }
}
