using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>These tests change the process's language: they run alone, so no other test reads a text while it is Portuguese.</summary>
[CollectionDefinition(nameof(ProcessLanguage), DisableParallelization = true)]
public sealed class ProcessLanguage;

[Collection(nameof(ProcessLanguage))]
public class EngineLanguageTests
{
    /// <summary>
    /// KOS Engine is never reopened: it calls <see cref="UiLanguage.Reload()"/> before it builds a window, menu or notice, so a language
    /// chosen while it runs shows from the next one. The texts are KOS Engine's own (its notices and its quick panel).
    /// </summary>
    [Fact]
    public void AChoiceMadeWhileTheEngineRunsShowsAfterReload()
    {
        var key = $@"Software\KosTest-{Guid.NewGuid():N}";
        try
        {
            UiLanguage.Reload(key); // nothing saved: English
            Assert.Equal("F9 doesn't work", Txt.EngHotkeyBusyTitle("F9"));
            Assert.Equal("Gamemode on", Txt.GvGamemodeOn);

            UiLanguage.Save(true, key);
            Assert.Equal("F9 doesn't work", Txt.EngHotkeyBusyTitle("F9")); // saved, not read again yet: the running process keeps its language
            UiLanguage.Reload(key);
            Assert.Equal("F9 não funciona", Txt.EngHotkeyBusyTitle("F9"));
            Assert.Equal("Gamemode ligado", Txt.GvGamemodeOn);

            UiLanguage.Save(false, key);
            UiLanguage.Reload(key);
            Assert.Equal("F9 doesn't work", Txt.EngHotkeyBusyTitle("F9")); // and back to English without a restart
        }
        finally
        {
            UiLanguage.SetForProcess(false); // the other tests read English
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
        }
    }
}
