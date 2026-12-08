using System.Text.RegularExpressions;
using KosToolbox.Core.Persistence;
using Microsoft.Win32;

namespace KosToolbox.Core.KosState;

/// <summary>Windows was updated between two reads: the builds and the servicing packages that are new.</summary>
public sealed record KosUpdateSince(string? From, string? To, IReadOnlyList<string> NewUpdates);

/// <summary>
/// What a Windows update installed, read-only: the build and update number (UBR) and the servicing packages the component store lists as
/// installed (cumulative, servicing stack, .NET and KB packages, which an update can add without changing the UBR). No Windows Update API:
/// it needs wuauserv, which the KOS keeps off, and asking it can start a scan.
/// </summary>
public static class KosUpdates
{
    const string PackagesKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages";
    const int Installed112 = 0x70; // CBS CurrentState "installed"
    static readonly Regex Top = new(@"^Package_for_(RollupFix|KB\d+|DotNetRollup\w*|ServicingStack\w*)~[^~]*~[^~]*~[^~]*~(?<v>[\d.]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"RollupFix 26100.9974.1.23" for a top-level servicing package name, null for the thousands of others.</summary>
    internal static string? ShortName(string package)
    {
        var m = Top.Match(package);
        return m.Success ? $"{m.Groups[1].Value} {m.Groups["v"].Value}" : null;
    }

    /// <summary>The installed ones, sorted; null when the list can't be read.</summary>
    public static List<string>? Installed()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(PackagesKey);
            if (k is null) return null;
            var list = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in k.GetSubKeyNames())
            {
                if (ShortName(name) is not { } shortName) continue; // filtered before opening: only a few keys are read
                using var p = k.OpenSubKey(name);
                if (p?.GetValue("CurrentState") is int state && unchecked((uint)state) == Installed112) list.Add(shortName);
            }
            return list.ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Warn($"KOS state: installed updates not read ({ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// Null when nothing says Windows was updated between <paramref name="before"/> and <paramref name="now"/> (or there's no before):
    /// otherwise the builds and the packages that are new. A before written without its package list compares the build only.
    /// </summary>
    public static KosUpdateSince? Since(KosWindowsBuild? before, KosWindowsBuild? now)
    {
        if (before is null || now is null) return null;
        string? from = KosSnapshots.BuildText(before), to = KosSnapshots.BuildText(now);
        var added = before.Updates is { } old && now.Updates is { } current
            ? current.Except(old, StringComparer.OrdinalIgnoreCase).ToList() : new List<string>();
        return from != to || added.Count > 0 ? new KosUpdateSince(from, to, added) : null;
    }
}

/// <summary>What an update undid, in the groups the KOS state page shows (anything else is only counted).</summary>
public enum KosUndoneKind { Tweaks, Services, Hvci, RefreshRate, KosStart, Defender, Other }

public sealed record KosUndoneRow(KosUndoneKind Kind, KosItem Item);

/// <summary>A Windows update since the reference the check compared with, and the differences found outside the toolbox, grouped.</summary>
public sealed record KosUpdateReport(KosUpdateSince Since, IReadOnlyList<KosUndoneRow> Rows, int Other)
{
    public const string HvciId = "hvci", RefreshRateId = "variable-refresh-rate", StartMenuId = "start-menu";

    /// <summary>
    /// The report for a check, or null when Windows wasn't updated since the reference the check compared with (the last good state,
    /// else the setup's baseline: it stays until a check with nothing to fix saves a new one).
    /// </summary>
    public static KosUpdateReport? From(KosReport report) =>
        KosUpdates.Since((report.MachineReference ?? report.UserReference)?.Snapshot.Windows, report.MachineNow.Windows) is { } since
            ? Build(since, report.Items) : null;

    internal static KosUpdateReport Build(KosUpdateSince since, IEnumerable<KosItem> items)
    {
        var rows = items.Where(i => i.Section == KosSection.Outside).Select(i => new KosUndoneRow(Kind(i), i)).ToList();
        return new(since, rows.Where(r => r.Kind != KosUndoneKind.Other).OrderBy(r => r.Kind).ToList(), rows.Count(r => r.Kind == KosUndoneKind.Other));
    }

    /// <summary>
    /// The group of a difference. Refresh rate is the DirectX variable refresh rate setting the KOS writes (VRROptimizeEnable in
    /// DirectXUserGlobalSettings), its catalog entry or its raw value.
    /// </summary>
    internal static KosUndoneKind Kind(KosItem i) => i.TweakId switch
    {
        StartMenuId => KosUndoneKind.KosStart,
        HvciId => KosUndoneKind.Hvci,
        RefreshRateId => KosUndoneKind.RefreshRate,
        _ when i.Area == KosArea.Defender => KosUndoneKind.Defender,
        _ when i.Path.Contains(@"DirectX\UserGpuPreferences", StringComparison.OrdinalIgnoreCase) => KosUndoneKind.RefreshRate,
        _ when i.Area == KosArea.Services => KosUndoneKind.Services,
        not null => KosUndoneKind.Tweaks,
        _ => KosUndoneKind.Other,
    };
}
