using KosToolbox.Core.Catalog;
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

    [Theory]
    [InlineData("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\notepad.exe")]
    [InlineData("HKCU", TaskManagerApp.RedirectKey)]
    public void KosStateLooksAwayFromNoOtherKey(string root, string key) => Assert.False(TaskManagerApp.Chose(root, key));
}
