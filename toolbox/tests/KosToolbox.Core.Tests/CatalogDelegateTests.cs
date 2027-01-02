using KosToolbox.Core.Catalog;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Firewall;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Behaviour of the catalog entries that are more than data: what each one runs to say it is unavailable (Compatibility), to refuse an option (Refuse), to prepare one (Prepare) or to describe
/// what applies to this PC (SecurityDetail). The golden file cannot see them (a function is only "present" in it): swapping IntelOnly and AmdOnly between two entries would leave it untouched.
/// So, for every entry that has one: which method it is, and what it returns, read on this PC and compared with the thing it is meant to ask. All of it only reads the system; Prepare changes it
/// (it puts Rw.exe in place and removes it) and is therefore only checked for which method it is (the VM harness at the end of the item runs it).
/// </summary>
public class CatalogDelegateTests
{
    // entry id -> (kind of delegate -> the method it must be: declaring type, name)
    static readonly (string Id, string Kind, Type Owner, string Method)[] Expected =
    {
        ("start-menu-search", "Compatibility", typeof(StartMenus), nameof(StartMenus.SearchUnavailable)),
        ("intel-ppm", "Compatibility", typeof(KosCatalog), "IntelOnly"),
        ("amd-ppm", "Compatibility", typeof(KosCatalog), "AmdOnly"),
        ("xhci-imod", "Refuse", typeof(KosCatalog), nameof(KosCatalog.XhciRefuse)),
        ("xhci-imod", "Prepare", typeof(KosCatalog), nameof(KosCatalog.XhciPrepare)),
        ("start-menu", "Prepare", typeof(KosCatalog), nameof(KosCatalog.StartMenuPrepare)),
        ("defender", "Compatibility", typeof(DefenderMode), nameof(DefenderMode.Unavailable)),
        ("defender", "Refuse", typeof(KosCatalog), nameof(KosCatalog.DefenderRefuse)),
        ("dark-file-dialogs", "Refuse", typeof(DarkMode), nameof(DarkMode.RefuseFileDialogs)),
        ("firewall", "Refuse", typeof(KosCatalog), nameof(KosCatalog.KosFirewallRefuse)),
        ("vbs", "SecurityDetail", typeof(KosCatalog), nameof(KosCatalog.VbsSecurityDetail)),
        ("hvci", "SecurityDetail", typeof(KosCatalog), nameof(KosCatalog.HvciSecurityDetail)),
        ("clipboard-hotkey", "Warning", typeof(ClipSettings), nameof(ClipSettings.HotkeyWarning)),
    };

    static Delegate? Of(Tweak t, string kind) => kind switch
    {
        "Compatibility" => t.Compatibility, "Refuse" => t.Refuse, "Prepare" => t.Prepare, "SecurityDetail" => t.SecurityDetail, "Warning" => t.Warning, _ => throw new ArgumentException(kind),
    };

    static Tweak Find(string id) => KosCatalog.Tweaks.Single(t => t.Id == id);

    public static IEnumerable<object[]> Entries() => Expected.Select(e => new object[] { e.Id, e.Kind });

    [Theory]
    [MemberData(nameof(Entries))]
    public void EachDelegateIsTheMethodItMustBe(string id, string kind)
    {
        var (_, _, owner, method) = Expected.Single(e => e.Id == id && e.Kind == kind);
        var d = Of(Find(id), kind);
        Assert.NotNull(d);
        Assert.Equal(owner, d!.Method.DeclaringType);
        Assert.Equal(method, d.Method.Name);
        Assert.Null(d.Target); // a static method, not a closure over something
    }

    [Fact]
    public void NoOtherEntryHasADelegateAndNoneOfThemLostOne()
    {
        // a new delegate on an entry, or one dropped from it, must be a decision made here
        // the main list only: the GPU entries (NVIDIA, AMD Radeon) are built from the adapters, stay in C#, and have their own tests
        var main = KosCatalog.CatalogOrder().ToHashSet();
        var actual = KosCatalog.Tweaks.Where(t => main.Contains(t.Id)).SelectMany(t => new[] { "Compatibility", "Refuse", "Prepare", "SecurityDetail", "Warning" }.Where(k => Of(t, k) is not null).Select(k => (t.Id, k))).ToList();
        Assert.Equal(Expected.Select(e => (e.Id, e.Kind)).OrderBy(x => x).ToList(), actual.OrderBy(x => x).ToList());
    }

    // ---------- what they return (read-only on this PC) ----------

    static string? CpuVendor()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return k?.GetValue("VendorIdentifier") as string;
    }

    [Fact]
    public void TheProcessorEntriesAreAvailableOnlyOnTheirOwnVendor()
    {
        var vendor = CpuVendor();
        Assert.Equal(vendor == "GenuineIntel" ? null : Txt.IntelOnly, Find("intel-ppm").Compatibility!());
        Assert.Equal(vendor == "AuthenticAMD" ? null : Txt.AmdOnly, Find("amd-ppm").Compatibility!());
        // whatever the CPU, the two are never both available
        Assert.True(Find("intel-ppm").Compatibility!() is not null || Find("amd-ppm").Compatibility!() is not null);
    }

    [Fact]
    public void TheStartMenuSearchEntryAsksTheStartMenuCode()
        => Assert.Equal(StartMenus.SearchUnavailable(), Find("start-menu-search").Compatibility!());

    [Fact]
    public void TheDefenderEntryIsUnavailableWhereDefenderIsRemovedAndRefusesOffUnderTamperProtection()
    {
        var t = Find("defender");
        Assert.Equal(DefenderMode.Unavailable(), t.Compatibility!());
        Assert.Equal(DefenderMode.RefuseOff(), t.Refuse!("off"));
        Assert.Null(t.Refuse!("on"));
        Assert.Null(t.Refuse!(null)); // a custom restore is checked elsewhere (the service guard), not by this
    }

    [Fact]
    public void TheFirewallEntryRefusesKosFirewallWhereTheFilteringEngineIsDown()
    {
        var t = Find("firewall");
        Assert.Equal(KosToolbox.Core.Firewall.KosFirewall.BfeProblem(), t.Refuse!(KosCatalog.KosFirewallOption));
        Assert.Null(t.Refuse!("on"));
        Assert.Null(t.Refuse!("off"));
        Assert.Null(t.Refuse!(null));
    }

    [Fact]
    public void TheXhciEntryRefusesOnWhereTheRwDriverCannotLoadAndNothingElse()
    {
        var t = Find("xhci-imod");
        Assert.Equal(RwDriver.Blocked(), t.Refuse!("on"));
        Assert.Null(t.Refuse!("off"));
        Assert.Null(t.Refuse!(null));
    }

    /// <summary>"KOS" keeps Windows' history off as the image does, leaves the notifications as they are, and is told from it by KOS's own switch.</summary>
    [Fact]
    public void KossClipboardHistoryKeepsWindowsOff_AndEveryOtherOptionTurnsItOff()
    {
        var t = Find("clipboard");
        var own = t.Specs.Single(s => s.Setting.Key.Contains(@"TheKOS\Clip", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("1", own.Targets["kos"].Value);
        foreach (var o in new[] { "on", "history-off", "off" }) Assert.True(own.Targets[o].Matches(own.Setting, null) && own.Targets[o].Value == "0", o);
        Assert.Equal("history-off", t.KosDefault); // nobody gets it without choosing it
        foreach (var s in t.Specs.Where(s => s != own))
            Assert.True(s.Targets["kos"] == s.Targets["history-off"] || (s.Targets["kos"].Ignore && s.Setting.Key.Contains("Wpn")), s.Setting.Key);
    }

    [Fact]
    public void VbsAndMemoryIntegrityDescribeTheAntiCheatsInstalledHere()
    {
        var installed = AntiCheats.Installed();
        Assert.Equal(AntiCheats.Note(installed, memoryIntegrity: false), Find("vbs").SecurityDetail!());
        Assert.Equal(AntiCheats.Note(installed, memoryIntegrity: true), Find("hvci").SecurityDetail!());
    }
}
