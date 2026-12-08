using KosToolbox.Core.Catalog;
using KosToolbox.Core.Interop;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Services;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Windows.Management.Deployment;

namespace KosToolbox.Core.KosState;

/// <summary>One line of the health check: before and after the KOS setup's debloat (services only: the setup records them), now, and a verdict.</summary>
public sealed record HealthRow(string Name, string Before, string After, string Now, bool Ok, string Reason);

/// <summary>What the health check reads; <see cref="WindowsHealth.Real"/> reads this PC, tests give their own.</summary>
public sealed record HealthReader(
    Func<string, int?> Start,
    Func<string, bool?> Running,
    Func<string, bool?> PackageRegistered,
    Func<bool> WingetAlias,
    Func<string?> WindowsUpdateOption,
    Func<string, int?>? Before,
    Func<string, int?>? After);

/// <summary>
/// Read-only health of Windows Update, the Microsoft Store and winget: the services they need (startup type and whether they run),
/// the Store and App Installer packages registered for this user, and winget's app alias. It never changes or starts anything.
/// </summary>
public static class WindowsHealth
{
    public const string StoreFamily = "Microsoft.WindowsStore_8wekyb3d8bbwe", AppInstallerFamily = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";
    /// <summary>The services Windows Update's own setting in the catalog switches (the KOS turns them off with it).</summary>
    internal static readonly string[] UpdateServices = { "wuauserv", "bits", "UsoSvc", "dosvc" };
    /// <summary>Signatures (CryptSvc), Store licences (ClipSVC) and Store installs (InstallService).</summary>
    internal static readonly string[] OtherServices = { "CryptSvc", "ClipSVC", "InstallService" };

    public static IReadOnlyList<HealthRow> Evaluate(HealthReader r)
    {
        var rows = new List<HealthRow>();
        var wu = r.WindowsUpdateOption();
        foreach (var name in UpdateServices.Concat(OtherServices))
        {
            var start = r.Start(name);
            var running = start is null ? null : r.Running(name);
            var now = start is null ? Txt.HealthNotInstalled : Txt.HealthService(Txt.StartName(start.Value, false, false), running);
            var (ok, reason) = start switch
            {
                null => (false, Txt.HealthServiceMissing),
                4 when UpdateServices.Contains(name) && wu is "off" or "store" => (false, Txt.HealthOffByWindowsUpdate(wu!)),
                4 => (false, Txt.HealthServiceDisabled),
                _ => (true, ""),
            };
            rows.Add(new HealthRow(name, Recorded(r.Before, name), Recorded(r.After, name), now, ok, reason));
        }
        var store = r.PackageRegistered(StoreFamily);
        rows.Add(new HealthRow(Txt.HealthStore, Txt.HealthNotRecorded, Txt.HealthNotRecorded, Txt.HealthPackage(store), store == true,
            store switch { true => "", false => Txt.HealthStoreMissing, null => Txt.HealthUnreadable }));
        var appInstaller = r.PackageRegistered(AppInstallerFamily);
        var alias = r.WingetAlias();
        rows.Add(new HealthRow(Txt.HealthWinget, Txt.HealthNotRecorded, Txt.HealthNotRecorded, Txt.HealthWingetNow(appInstaller, alias),
            appInstaller == true && alias,
            appInstaller == false ? Txt.HealthAppInstallerMissing : appInstaller is null ? Txt.HealthUnreadable : alias ? "" : Txt.HealthWingetAliasMissing));
        return rows;
    }

    static string Recorded(Func<string, int?>? read, string name) =>
        read is null ? Txt.HealthNotRecorded : read(name) is { } start ? Txt.StartName(start, false, false) : Txt.HealthNotInstalled;

    public static HealthReader Real()
    {
        static Func<string, int?>? Snapshot(string name)
        {
            try
            {
                var s = ServiceSnapshots.Load(name).Services.ToDictionary(x => x.Name, x => x.Start, StringComparer.OrdinalIgnoreCase);
                return n => s.TryGetValue(n, out var v) ? v : null;
            }
            catch (Exception ex) { Log.Info($"Health check: {name} not read ({ex.Message})"); return null; }
        }
        return new HealthReader(
            n => int.TryParse(RegistrySetting.ServiceStart(n).Read(), out var v) ? v : null,
            n => ServiceControl.State(n) is { } s ? s == ServiceControl.StateRunning : null,
            family =>
            {
                try { return new PackageManager().FindPackagesForUser("", family).Any(); }
                catch (Exception ex) { Log.Warn($"Health check: {family} not read ({ex.Message})"); return null; }
            },
            () => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe")),
            () => KosCatalog.Find("windows-update") is { } t ? TweakEngine.Instance.Query(t).Option : null,
            Snapshot(ServiceSnapshots.Baseline),
            Snapshot(ServiceSnapshots.KosSnapshot));
    }
}
