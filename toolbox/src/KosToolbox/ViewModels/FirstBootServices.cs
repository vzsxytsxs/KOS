using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using KosToolbox.Core.Apps;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Drivers;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>The assistant's real services: the Install page's catalog and read-back, one elevated job, the GPU page's NVIDIA path and the Toolbox settings.</summary>
public sealed class FirstBootServices : IFirstBootServices
{
    readonly AppSettings _settings = AppSettings.Current;

    public string? Profile => KosProfiles.Current?.ToString();
    public bool AntiCheatOn => AntiCheatCompat.IsOn();

    public GpuFound? Gpu { get; } = FindGpu();

    /// <summary>The first display adapter from NVIDIA (VEN_10DE), AMD (VEN_1002) or Intel (VEN_8086); a virtual machine's adapter is none of them.</summary>
    static GpuFound? FindGpu()
    {
        try
        {
            var vendors = new (string Ven, string Name)[] { ("VEN_10DE", "NVIDIA"), ("VEN_1002", "AMD"), ("VEN_8086", "Intel") };
            foreach (var (ven, name) in vendors) // a discrete NVIDIA or AMD card first, then Intel graphics
                if (PnpDevices.Enumerate("PCI", presentOnly: true).FirstOrDefault(d => d.Class.Equals("Display", StringComparison.OrdinalIgnoreCase)
                        && d.InstanceId.Contains(ven, StringComparison.OrdinalIgnoreCase)) is { } d)
                    return new GpuFound(name, d.Name);
        }
        catch (Exception ex) { Log.Warn($"First boot: the graphics card couldn't be read: {ex.Message}"); }
        return null;
    }

    public string NameOf(string id) => SetupCatalog.Find(id)?.Name ?? id;

    public async Task<IReadOnlySet<string>> InstalledAsync(IReadOnlyList<string> ids)
    {
        var programs = await Task.Run(InstalledPrograms.List);
        return ids.Where(id => SetupCatalog.Find(id) is { } app && SetupCatalog.Installed(app, programs) is not null).ToHashSet();
    }

    public async Task<int> InstallAsync(IReadOnlyList<string> ids, CancellationToken ct)
    {
        // Already elevated: the same code the elevated process runs. Otherwise one UAC prompt for all of them; the ids are checked again there.
        if (Elevation.IsAdmin) return await FirstBoot.ExecuteAsync(ids, ct);
        return await new ElevatedJob { FirstBootApps = [.. ids] }.RunElevatedAsync(ct);
    }

    public async Task<string> InstallNvidiaDriverAsync(CancellationToken ct)
    {
        var lookup = await NvidiaDriver.ListAsync(studio: false, all: false, ct);
        var release = lookup.Releases.FirstOrDefault() ?? throw new InvalidOperationException(Txt.FirstBootNoNvidiaDriver);
        var package = await NvidiaDriver.DownloadAsync(release, new Progress<DownloadProgress>(), ct);
        // Only the driver and what NVIDIA marks as required; no clean install, no tweaks. The elevated side checks NVIDIA's signature.
        var code = await NvidiaDriver.InstallAsync(new NvidiaInstallJob { Package = package });
        var expected = Regex.Match(Path.GetFileName(package), @"^\d{3}\.\d{2}").Value;
        var installed = DisplayDrivers.Installed(await Task.Run(DriverStore.List)).Where(p => DisplayDrivers.Vendor(p.Provider) == "NVIDIA")
            .Select(p => NvidiaDriver.FriendlyVersion(p.Version?.ToString())).Where(v => v is not null).ToList();
        if (expected.Length > 0 ? !installed.Contains(expected) : installed.Count == 0)
            throw new InvalidOperationException(Core.Text.Txt.NvidiaInstallNotConfirmed(expected.Length > 0 ? expected : "?", installed.FirstOrDefault()));
        try { File.Delete(package); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"First boot: couldn't delete {package}: {ex.Message}"); }
        Log.Info($"First boot: NVIDIA driver installed (code {code}).");
        return expected.Length > 0 ? expected : installed[0]!;
    }

    public void OpenPage(string url) => OpenAsUser(url);

    /// <summary>Opens a web page in the user's browser; from an elevated Toolbox through Explorer, so the browser doesn't run as administrator.</summary>
    public static void OpenAsUser(string url) =>
        Process.Start(Elevation.IsAdmin ? new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + url + "\"")
            : new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    public bool? UpdateChecks
    {
        get => _settings.UpdateChecks;
        set { _settings.UpdateChecks = value; _settings.Save(); }
    }

    public bool Done
    {
        get => _settings.FirstBootDone;
        set { _settings.FirstBootDone = value; _settings.Save(); }
    }

    public string StartLayout
    {
        get => new KosStartLayoutSetting().Read() ?? "B5c";
        set => new KosStartLayoutSetting().Write(value);
    }

    /// <summary>As KOS Start reads it: off by policy (NoRecentDocsHistory, user or machine) or by the user's switch (Start_TrackDocs = 0).</summary>
    public bool RecentFilesOn =>
        Dword(Registry.CurrentUser, PolicyKey, "NoRecentDocsHistory") != 1 && Dword(Registry.LocalMachine, PolicyKey, "NoRecentDocsHistory") != 1
        && Dword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackDocs") != 0;

    const string PolicyKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    static int? Dword(RegistryKey hive, string path, string name)
    {
        using var key = hive.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }
}
