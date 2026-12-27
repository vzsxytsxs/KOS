using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Settings;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KOS Tasks as the Task Manager (TaskManagerSetting): what was there before always comes back. On a key and files of the test's own.</summary>
public sealed class TaskManagerTests
{
    /// <summary>A registry of its own, with a KosTasks.exe and another program that exist.</summary>
    internal sealed class Place : IDisposable
    {
        public readonly string Path = @"Software\KosTest-" + Guid.NewGuid().ToString("N"), Folder = Directory.CreateTempSubdirectory("kos tasks ").FullName;
        public readonly RegistryKey Root;
        public string Exe => System.IO.Path.Combine(Folder, "KosTasks.exe");
        public string Other => System.IO.Path.Combine(Folder, "Other Manager.exe");

        public Place()
        {
            Root = Registry.CurrentUser.CreateSubKey(Path, writable: true);
            File.WriteAllText(Exe, "");
            File.WriteAllText(Other, "");
        }

        public string? Redirect
        {
            get => TaskManagerApp.ReadRedirect(Root);
            set { using var key = Root.CreateSubKey(TaskManagerApp.RedirectKey); key.SetValue(TaskManagerApp.Redirect, value!); }
        }

        public void Dispose()
        {
            Root.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
            Directory.Delete(Folder, recursive: true);
        }
    }

    /// <summary>What was there, whether its file is gone by the time it is turned off, and what must be there then.</summary>
    public static TheoryData<string?, bool, string?> Backs => new()
    {
        { null, false, null },                               // Windows' own
        { "\"<other>\"", false, "\"<other>\"" },             // another one, exactly as it was
        { "\"<other>\" /x", false, "\"<other>\" /x" },
        { "<other>", false, "<other>" },                     // without quotes, with spaces
        { "\"<other>\"", true, null },                       // its file is gone: Windows' own opens, never nothing
    };

    [Theory]
    [MemberData(nameof(Backs))]
    public void OffGivesBackWhatWasThere(string? before, bool gone, string? after)
    {
        using var t = new Place();
        if (before is not null) t.Redirect = before.Replace("<other>", t.Other);
        TaskManagerApp.TurnOn(t.Root, t.Exe);
        Assert.Equal($"\"{t.Exe}\"", t.Redirect);
        TaskManagerApp.TurnOn(t.Root, t.Exe); // twice: what was before isn't lost
        if (gone) File.Delete(t.Other);
        TaskManagerApp.TurnOff(t.Root, t.Exe, File.Exists);
        Assert.Equal(after?.Replace("<other>", t.Other), t.Redirect);
        Assert.Null(t.Root.OpenSubKey(TaskManagerApp.SavedKey));
        Assert.Equal(after is null, t.Root.OpenSubKey(TaskManagerApp.RedirectKey) is null); // no empty key is left
        Assert.True(File.Exists(t.Exe));
        Assert.Equal(!gone, File.Exists(t.Other)); // no file is ever touched
    }

    [Fact]
    public void AnotherProgramsRedirectionMadeMeanwhileStays_AndIsWhatComesBackNextTime()
    {
        using var t = new Place();
        TaskManagerApp.TurnOn(t.Root, t.Exe);                    // before it: Windows' own
        t.Redirect = $"\"{t.Other}\"";                           // the image's script, say
        TaskManagerApp.TurnOff(t.Root, t.Exe, File.Exists);
        Assert.Equal($"\"{t.Other}\"", t.Redirect);
        TaskManagerApp.TurnOn(t.Root, t.Exe);
        TaskManagerApp.TurnOff(t.Root, t.Exe, File.Exists);
        Assert.Equal($"\"{t.Other}\"", t.Redirect);
    }

    /// <summary>KOS Engine: only when the file stays gone for a minute, so an update that replaces it loses nothing.</summary>
    [Fact]
    public void AMissingKosTasksGivesTheTaskManagerBack_AfterAMinute()
    {
        using var t = new Place();
        t.Redirect = $"\"{t.Other}\"";
        long? gone = null;
        TaskManagerApp.TurnOn(t.Root, t.Exe);
        Assert.False(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 0, ref gone));
        File.Delete(t.Exe);
        Assert.False(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 1_000, ref gone));
        File.WriteAllText(t.Exe, ""); // the update put it back
        Assert.False(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 30_000, ref gone));
        File.Delete(t.Exe);
        Assert.False(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 70_000, ref gone));
        Assert.False(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 129_000, ref gone));
        Assert.Equal($"\"{t.Exe}\"", t.Redirect);
        Assert.True(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 131_000, ref gone));
        Assert.Equal($"\"{t.Other}\"", t.Redirect);
        Assert.False(TaskManagerApp.Heal(t.Root, t.Exe, File.Exists, 300_000, ref gone)); // another program's: not its business
    }

    /// <summary>The entry has no KOS default: "Apply KOS defaults", the image and a new install leave the task manager as it is.</summary>
    [Fact]
    public void TheEntryIsAChoiceOnly()
    {
        var entry = KosCatalog.Find("task-manager")!;
        Assert.IsType<TaskManagerSetting>(Assert.Single(entry.Specs).Setting);
        Assert.Null(entry.KosDefault);
        Assert.Null(entry.ProfileDefaults);
        Assert.True(entry.NeedsAdmin);
        Assert.Equal(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"KOS\tasks\KosTasks.exe"), TaskManagerApp.Exe);
    }

    /// <summary>Only the redirection is the user's choice: anything else in that key is still reported, and is still there after "off".</summary>
    [Fact]
    public void AnythingElseInTheKeyIsNotHiddenNorLost()
    {
        using var t = new Place();
        TaskManagerApp.TurnOn(t.Root, t.Exe);
        Assert.True(TaskManagerApp.Chose(t.Root, t.Exe, wholeKey: true));
        using (var key = t.Root.CreateSubKey(TaskManagerApp.RedirectKey)) key.SetValue("GlobalFlag", 256);
        Assert.False(TaskManagerApp.Chose(t.Root, t.Exe, wholeKey: true));
        Assert.True(TaskManagerApp.Chose(t.Root, t.Exe, wholeKey: false));
        TaskManagerApp.TurnOff(t.Root, t.Exe, File.Exists);
        using (var key = t.Root.OpenSubKey(TaskManagerApp.RedirectKey)) Assert.Equal(["GlobalFlag"], key!.GetValueNames());
        Assert.False(TaskManagerApp.Chose(t.Root, t.Exe, wholeKey: false));
    }

    /// <summary>KOS state doesn't report the user's choice, and still reports another program's redirection, another key and another value.</summary>
    [Fact]
    public void KosStateLeavesOutTheChoiceAlone()
    {
        using var t = new Place();
        TaskManagerApp.Elsewhere.Value = (t.Path, t.Exe);
        const string another = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\notepad.exe";
        static bool Back(string root, string key) => KosCheck.IsBack(new KosKey { Root = root, Key = key }, (_, _) => true);
        static string[] Changed(string root, string key) => KosCheck.OtherDifferences(new KosExpected(), new KosKey { Root = root, Key = key }, new KosSnapshotKey { Root = root, Key = key, Exists = true, Values = [] },
            new KosSnapshotKey { Root = root, Key = key, Exists = true, Values = [Value("Debugger"), Value("GlobalFlag")] }).Select(d => d.Name).ToArray();
        static KosSnapshotValue Value(string name) => new() { Name = name, Type = "sz", Data = JsonSerializer.SerializeToElement("x") };

        t.Redirect = $"\"{t.Other}\"";
        Assert.True(Back("HKLM", TaskManagerApp.RedirectKey)); // another program's
        Assert.Equal(["Debugger", "GlobalFlag"], Changed("HKLM", TaskManagerApp.RedirectKey));
        TaskManagerApp.TurnOn(t.Root, t.Exe);
        Assert.False(Back("HKLM", TaskManagerApp.RedirectKey));
        Assert.Equal(["GlobalFlag"], Changed("HKLM", TaskManagerApp.RedirectKey));
        Assert.True(Back("HKLM", another));
        Assert.True(Back("HKCU", TaskManagerApp.RedirectKey));
        Assert.Equal(["Debugger", "GlobalFlag"], Changed("HKLM", another));
    }

    /// <summary>The setting as the Toolbox uses it: a file that others can change (here, the user's temp folder) is refused, and nothing is written.</summary>
    [Fact]
    public void AFileOthersCanChangeIsRefused_AndNothingIsWritten()
    {
        using var t = new Place();
        TaskManagerApp.Elsewhere.Value = (t.Path, t.Exe);
        t.Redirect = $"\"{t.Other}\"";
        var setting = new TaskManagerSetting();
        Assert.Throws<InvalidOperationException>(() => setting.Write("on"));
        Assert.Equal($"\"{t.Other}\"", t.Redirect);
        Assert.Null(t.Root.OpenSubKey(TaskManagerApp.SavedKey));
        Assert.Equal("off", setting.Read());
        TaskManagerApp.TurnOn(t.Root, t.Exe); // and "off" works whatever the file is
        Assert.Equal("on", setting.Read());
        setting.Write("off");
        Assert.Equal($"\"{t.Other}\"", t.Redirect);
    }
}
