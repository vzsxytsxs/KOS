using KosToolbox.Core.Catalog;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The catalog in Portuguese (Phase 16): built in each language (for the fixed GPUs of <see cref="CatalogGoldenTests"/>, so the NVIDIA and AMD entries exist on every PC),
/// every text an entry shows must read differently in Portuguese, and every tab and group must have a Portuguese heading (<see cref="Txt.CatalogHeading"/>).
/// The entries written in C# (GPU tweaks, every action) are checked on their own; the data entries (data\tweaks\*.json) take their Portuguese from the JSON's "pt".
/// </summary>
[Collection("CatalogHardwareSources")] // swaps the GPU sources, like CatalogGoldenTests: never at the same time
public class CatalogLanguageTests
{
    /// <summary>Texts that are the same in both languages on purpose (names, words Portuguese shares).</summary>
    static readonly HashSet<string> SameText = new(StringComparer.Ordinal)
    {
        "Radeon Software Slimmer", "Experimental",
        "Manual", // a service start type: Windows pt-BR's Services console says Manual too
        "1 s", "View + Menu", // couch mode: a time, and the names printed on the controller's two buttons

        // data entries: product and feature names, registry value and BCD names, numbers, date patterns, servers
        "Windows Update", "Firewall", "KOS Firewall", "IPv6", "Multi-Plane Overlay (MPO)", "SystemResponsiveness (MMCSS)", "20 (Windows)", "10 (KOS)", "100", "NoLazyMode (MMCSS)", "LazyModeTimeout (MMCSS)", "10000", "25000", "150000", "LargeSystemCache", "IoLatencyCap (StorPort)", "80 (KOS)", "0 (Windows)", "20", "25", "50", "500", "IOPageLockLimit", "1 MB", "2 MB", "4 MB", "8 MB", "2 (Windows)", "disabledynamictick (BCD)", "useplatformclock (BCD)", "useplatformtick (BCD)", "tscsyncpolicy (BCD)", "IncreaseUserVA 3072 (BCD)", "50 Hz (KOS)", "125 Hz (Windows)", "eXtended Flow Guard (XFG)", "Restricted (Windows)", "RemoteSigned", "Unrestricted (KOS)", "Microsoft Store", "M/d/yyyy", "dd/MM/yyyy", "dd.MM.yyyy", "yyyy-MM-dd", "time.windows.com (Windows)", "time.cloudflare.com", "time.google.com", "Windows", "Windows 11", "KOS Start", "Open-Shell", "Windows Search", "Hyper-V", "Wi-Fi", "Bluetooth", "Desktop", "60 Hz",
        "KOS", "Win+V", "Win+Alt+V", "Ctrl+Alt+V", "Win+Y", // the clipboard history: whose it is, and key names
    };

    /// <summary>Tabs and groups whose heading is the same in Portuguese.</summary>
    static readonly HashSet<string> SameHeading = new(StringComparer.Ordinal) { "MMCSS", "Interface", "Firewall", "Driver", "AMD Radeon" };

    static (List<Tweak> Tweaks, List<ActionItem> Actions) Build(bool portuguese)
    {
        using (UiLanguage.Use(portuguese))
            return CatalogGoldenTests.WithFixedHardware(() => (KosCatalog.BuildAllTweaks(), KosCatalog.BuildAllActions()));
    }

    /// <summary>Each text an entry shows, as ("tweak id.Field", text, written in C#).</summary>
    static IEnumerable<(string Key, string? Text, bool CSharp)> Texts(List<Tweak> tweaks, List<ActionItem> actions)
    {
        foreach (var t in tweaks)
        {
            var cs = t.Page == Pages.Gpu; // the data entries are on the Windows, Power and Services pages
            yield return ($"tweak {t.Id}.Name", t.Name, cs);
            yield return ($"tweak {t.Id}.Description", t.Description, cs);
            foreach (var o in t.Options) yield return ($"tweak {t.Id}.Option[{o.Key}]", o.Label, cs);
            yield return ($"tweak {t.Id}.SecurityNote", t.SecurityNote, cs);
            yield return ($"tweak {t.Id}.ConfirmationNote", t.ConfirmationNote, cs);
            yield return ($"tweak {t.Id}.RiskNote", t.RiskNote, cs);
            yield return ($"tweak {t.Id}.EvidenceNote", t.EvidenceNote, cs);
        }
        foreach (var a in actions)
        {
            yield return ($"action {a.Id}.Name", a.Name, true);
            yield return ($"action {a.Id}.Description", a.Description, true);
            yield return ($"action {a.Id}.ButtonText", a.ButtonText, true);
        }
    }

    /// <summary>"key: text" of every text that reads the same in Portuguese as in English.</summary>
    static List<string> Untranslated(bool csharpOnly)
    {
        var en = Build(false); var pt = Build(true);
        var ptTexts = Texts(pt.Tweaks, pt.Actions).ToDictionary(x => x.Key, x => x.Text);
        return Texts(en.Tweaks, en.Actions)
            .Where(x => (!csharpOnly || x.CSharp) && !string.IsNullOrEmpty(x.Text) && !SameText.Contains(x.Text) && ptTexts[x.Key] == x.Text)
            .Select(x => $"{x.Key}: {x.Text}").ToList();
    }

    [Fact]
    public void EveryCSharpEntryReadsInPortuguese()
    {
        var same = Untranslated(csharpOnly: true);
        Assert.True(same.Count == 0, $"{same.Count} texts of the C# entries are the same in Portuguese (put them in Txt.Catalog.cs, or list a real name in SameText):\n  " + string.Join("\n  ", same));
    }

    [Fact]
    public void EveryEntryReadsInPortuguese()
    {
        var same = Untranslated(csharpOnly: false);
        Assert.True(same.Count == 0, $"{same.Count} catalog texts are the same in Portuguese (a data entry: its \"pt\" in data\\tweaks; a real name: SameText):\n  " + string.Join("\n  ", same));
    }

    [Fact]
    public void EveryTabAndGroupHasAPortugueseHeading()
    {
        var (tweaks, actions) = Build(false);
        var keys = tweaks.SelectMany(t => new[] { t.Tab, t.Group }).Concat(actions.SelectMany(a => new[] { a.Tab, a.Group }))
            .Concat(Pages.WindowsTabs).Concat(Pages.WindowsGroups)
            .Where(k => !string.IsNullOrEmpty(k)).Select(k => k!).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        using (UiLanguage.Use(false)) Assert.All(keys, k => Assert.Equal(k, Txt.CatalogHeading(k))); // English shows the key itself
        List<string> missing;
        using (UiLanguage.Use(true)) missing = keys.Where(k => !SameHeading.Contains(k) && Txt.CatalogHeading(k) == k).ToList();
        Assert.True(missing.Count == 0, "Tabs and groups with no Portuguese heading in Txt.CatalogHeading:\n  " + string.Join("\n  ", missing));
        Assert.Contains("Performance", keys); // the English build was read (the GPU groups too: the fixed hardware)
        Assert.Contains("AMD Radeon", keys);
    }
}
