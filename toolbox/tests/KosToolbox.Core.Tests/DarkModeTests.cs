using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KOS Shell's dark mode in the toolbox: one switch where there were five, and the one for other programs' Open and Save windows.</summary>
public class DarkModeTests
{
    [Theory]
    [InlineData("DarkRegedit")]
    [InlineData("DarkConsoles")]
    [InlineData("DarkNotepad")]
    [InlineData("DarkDialogs")]
    [InlineData("DarkTools")]
    public void AnyOlderSwitchOnTurnsTheNewOneOn(string older) => WithKey((root, path) =>
    {
        using (var key = root.CreateSubKey(path)) { key.SetValue(older, 1, RegistryValueKind.DWord); key.SetValue("MenuIcons", 1, RegistryValueKind.DWord); }
        Assert.True(DarkMode.CarryOver(root, path));
        using var after = root.OpenSubKey(path)!;
        Assert.Equal(1, after.GetValue("DarkWindows"));
        Assert.Equal(["DarkWindows", "MenuIcons"], after.GetValueNames().Order());
        Assert.False(DarkMode.CarryOver(root, path)); // once
    });

    [Fact]
    public void NoneOnLeavesItOff_AndAChoiceAlreadyMadeStays() => WithKey((root, path) =>
    {
        Assert.False(DarkMode.CarryOver(root, path)); // no key at all: none is made
        Assert.Null(root.OpenSubKey(path));
        using var key = root.CreateSubKey(path);
        key.SetValue("DarkRegedit", 0, RegistryValueKind.DWord);
        key.SetValue("DarkTools", "1"); // not a number: never was on
        Assert.False(DarkMode.CarryOver(root, path));
        Assert.Empty(key.GetValueNames());
        key.SetValue("DarkWindows", 0, RegistryValueKind.DWord);
        key.SetValue("DarkDialogs", 1, RegistryValueKind.DWord);
        Assert.False(DarkMode.CarryOver(root, path));
        Assert.Equal(0, key.GetValue("DarkWindows"));
    });

    static void WithKey(Action<RegistryKey, string> test)
    {
        var path = $@"Software\KosTest-{Guid.NewGuid():N}";
        try { test(Registry.CurrentUser, path); } finally { Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false); }
    }

    [Fact]
    public void BothAreOffByDefault_AndTheOlderEntriesAreGone()
    {
        foreach (var id in new[] { "dark-windows", "dark-file-dialogs" })
            Assert.Equal((Tweak.Off, Tweak.Off), (KosCatalog.Find(id)!.KosDefault, KosCatalog.Find(id)!.WindowsDefault));
        foreach (var id in new[] { "dark-regedit", "dark-consoles", "dark-notepad", "dark-dialogs", "dark-tools" }) Assert.Null(KosCatalog.Find(id));
    }

    [Fact]
    public void OtherProgramsDialogsNeedDarkModeItself()
    {
        Assert.Equal(Txt.DarkFileDialogsNeedsWindows, DarkMode.Refusal(Tweak.On, _ => null));
        Assert.Equal(Txt.DarkFileDialogsNeedsWindows, DarkMode.Refusal(Tweak.On, _ => 0));
        Assert.Null(DarkMode.Refusal(Tweak.On, n => n == "DarkWindows" ? 1 : null));
        Assert.Null(DarkMode.Refusal(Tweak.Off, _ => null)); // it can always be turned off
        Assert.NotNull(KosCatalog.Find("dark-file-dialogs")!.Refuse);
    }

    [Fact]
    public void TurningDarkModeOnAgainAsksToo_WhenTheSecondSwitchWasLeftOn()
    {
        object? Left(string name) => name == "DarkFileDialogs" ? 1 : null;
        Assert.Equal(Txt.DarkWindowsAsk, DarkMode.MainQuestion(Tweak.On, true, Left));
        Assert.Equal(Txt.DarkWindowsAsk, DarkMode.MainQuestion("modern", true, Left));
        Assert.Null(DarkMode.MainQuestion(Tweak.On, false, Left));
        Assert.Null(DarkMode.MainQuestion(Tweak.Off, true, Left));
        Assert.Null(DarkMode.MainQuestion(Tweak.On, true, _ => null)); // never into other programs: nothing to ask
        Assert.NotNull(KosCatalog.Find("dark-windows")!.Ask);
    }

    /// <summary>The old switches are carried over where the programs start; nothing else would notice the call missing.</summary>
    [Theory]
    [InlineData(@"toolbox\src\KosToolbox\App.xaml.cs")]
    [InlineData(@"governor\src\KosGovernor.Core\Engine\EngineHost.cs")]
    public void TheOldSwitchesAreCarriedOverAtStart(string file) =>
        Assert.Contains("DarkMode.CarryOver()", File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", file)));

    [Fact]
    public void TurningThemOnWithAntiCheatCompatibilityOnAsksFirst()
    {
        var was = AntiCheatCompat.OnOverride;
        try
        {
            var tweak = KosCatalog.Find("dark-file-dialogs")!;
            AntiCheatCompat.OnOverride = () => true;
            Assert.Equal(Txt.DarkFileDialogsAsk, tweak.ConfirmationFor(Tweak.On));
            Assert.Equal(Txt.DarkFileDialogsAsk, tweak.ConfirmationForSaved(Tweak.On)); // undo and restore too
            Assert.Null(tweak.ConfirmationFor(Tweak.Off));
            Assert.Equal((Txt.DarkFileDialogsAskTitle, Txt.DarkFileDialogsAskApply), tweak.AskTexts);
            AntiCheatCompat.OnOverride = () => false;
            Assert.Null(tweak.ConfirmationFor(Tweak.On));
        }
        finally { AntiCheatCompat.OnOverride = was; }
    }
}
