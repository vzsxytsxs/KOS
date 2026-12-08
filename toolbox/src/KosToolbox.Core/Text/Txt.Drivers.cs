namespace KosToolbox.Core.Text;

/// <summary>Texts for the Drivers page (driver store).</summary>
public static partial class Txt
{
    public static string PageDrivers => L("Drivers", "Drivers");
    public static string PageDriversSubtitle => L("Third-party driver packages in the driver store.", "Third-party driver packages in the driver store.");
    public static string DriversNote => L("The packages \"pnputil /enum-drivers\" lists (oemNN.inf), read directly from Windows. Drivers that come with Windows aren't listed. Deleting removes the package from the driver store; a device that uses it needs another driver afterwards.", "The packages \"pnputil /enum-drivers\" lists (oemNN.inf), read directly from Windows. Drivers that come with Windows aren't listed. Deleting removes the package from the driver store; a device that uses it needs another driver afterwards.");
    public static string ColProvider => L("Provider", "Provider");
    public static string ColClassName => L("Class", "Class");
    public static string ColDate => L("Date", "Date");
    public static string ColUsedBy => L("Used by", "Used by");
    public static string OldVersionPill => L("Older version", "Older version");
    public static string CheckOldVersions => L("Check older versions", "Check older versions");
    public static string CheckOlderWide => L("Check older by provider and class", "Check older by provider and class");
    public static string DeleteChecked => L("Delete checked", "Delete checked");
    public static string ExportSelected => L("Export…", "Export…");
    public static string ForceDelete => L("Force: delete even while a device uses it (pnputil /force); that device may lose its driver after a restart", "Force: delete even while a device uses it (pnputil /force); that device may lose its driver after a restart");
    public static string UninstallFromDevices => L("Also remove it from devices that use it (pnputil /uninstall)", "Also remove it from devices that use it (pnputil /uninstall)");
    public static string NotInUse => L("Not in use", "Not in use");
    public static string NoDrivers => L("No third-party driver packages found.", "No third-party driver packages found.");
    public static string UsedBy(int count) => count == 1 ? "1 device" : $"{count} devices";
    public static string DriversCount(int shown, int total) => shown == total ? $"{total} packages" : $"{shown} of {total} packages";
    public static string DriversNothingChecked => L("Check the packages to delete first.", "Check the packages to delete first.");
    public static string DriverExportFolderInvalid => L("Choose an existing folder on a local drive.", "Choose an existing folder on a local drive.");
    public static string ExportDriverTitle => L("Export driver package", "Export driver package");
    public static string DriversDeleted(int deleted, int total) => deleted == total ? $"{deleted} packages deleted and verified." : $"{deleted} of {total} packages deleted. The others are still in the driver store (in use, or Windows refused); see the log.";
    public static string DriverExported(string name, string folder) => L($"{name} exported to {folder}.", $"{name} exported to {folder}.");
    public static string PnpUtilFailed(int code, string output) => L($"pnputil failed (exit code {code}). {output.Trim()}", $"pnputil failed (exit code {code}). {output.Trim()}");
    public static string DriversReadFailed(string message) => L($"The driver store couldn't be read: {message}", $"The driver store couldn't be read: {message}");

    // ---------- video driver ----------
    public static string DisplayDriverTitle => L("Display driver", "Display driver");
    public static string RemoveDisplayDriver => L("Remove display driver…", "Remove display driver…");
    public static string InstallFromFolder => L("Install from folder…", "Install from folder…");
    public static string AlsoRemoveAudio => L("Also remove this vendor's audio drivers (HDMI/DisplayPort audio)", "Also remove this vendor's audio drivers (HDMI/DisplayPort audio)");
    public static string NoDisplayDriver => L("No third-party display driver is installed (Windows uses its basic driver).", "No third-party display driver is installed (Windows uses its basic driver).");
    public static string DisplayDownloadNote => L("NVIDIA: use the NVIDIA driver card below. AMD and Intel: download the driver from the vendor's site, extract it (AMD extracts to C:\\AMD when started) and use Install from folder to install only the display driver, without the control panel, telemetry and extra services.", "NVIDIA: use the NVIDIA driver card below. AMD and Intel: download the driver from the vendor's site, extract it (AMD extracts to C:\\AMD when started) and use Install from folder to install only the display driver, without the control panel, telemetry and extra services.");
    public static string DisplayInfInvalid => L("Choose a folder that contains an extracted display driver (.inf of class Display).", "Choose a folder that contains an extracted display driver (.inf of class Display).");
    public static string ChooseDriverFolder => L("Choose the extracted driver folder", "Choose the extracted driver folder");
    public static string DownloadFrom(string vendor) => L($"{vendor} drivers", $"{vendor} drivers");
    public static string DisplayDriverInfo(string provider, string version, string inf, int devices) => L($"{provider} {version} · {inf} · {UsedBy(devices)}", $"{provider} {version} · {inf} · {UsedBy(devices)}");
    public static string DisplayRemoved(int removed, int total) => removed == total
        ? $"{removed} driver packages removed and verified. Restart Windows, then install a display driver."
        : $"{removed} of {total} driver packages removed; the others are still in the driver store. See the log.";
    public static string DisplayInstalled(string inf) => L($"{Path.GetFileName(inf)} installed and verified. Restart Windows if the screen or Device Manager asks for it.", $"{Path.GetFileName(inf)} installed and verified. Restart Windows if the screen or Device Manager asks for it.");
    public static string DisplayInstallNotConfirmed => L("pnputil finished, but no new display driver package appeared in the driver store.", "pnputil finished, but no new display driver package appeared in the driver store.");
    public static string DisplayDriverMoved => L("Installing and removing the display driver (NVIDIA driver download and install, and Display Driver Uninstaller) is on the GPU page, Driver tab.", "Installing and removing the display driver (NVIDIA driver download and install, and Display Driver Uninstaller) is on the GPU page, Driver tab.");
    public static string OpenGpuDriver => L("Open GPU › Driver", "Open GPU › Driver");

    // ---------- GPU › Driver: NVIDIA driver ----------
    public static string GpuTabDriver => L("Driver", "Driver");
    public static string NvidiaDriverTitle => L("NVIDIA driver", "NVIDIA driver");
    public static string GameReady => L("Game Ready", "Game Ready");
    public static string Studio => L("Studio", "Studio");
    public static string FindDrivers => L("Find drivers", "Find drivers");
    public static string FindAllDrivers => L("All versions", "All versions");
    public static string FindAllDriversTip => L("Every driver NVIDIA lists for this card, old versions included (Find drivers shows the newest 25). NVIDIA's server answers slowly: it takes a minute or two.", "Every driver NVIDIA lists for this card, old versions included (Find drivers shows the newest 25). NVIDIA's server answers slowly: it takes a minute or two.");
    public static string DownloadDriver => L("Download", "Download");
    public static string UseDownloadedFile => L("Use a downloaded file…", "Use a downloaded file…");
    public static string ChooseNvidiaPackage => L("Choose the NVIDIA driver package (.exe)", "Choose the NVIDIA driver package (.exe)");
    public static string NvidiaComponentsTitle => L("Components", "Components");
    public static string NvidiaComponentsNote => L("Display driver and NVI2 are always installed. Everything else is optional.", "Display driver and NVI2 are always installed. Everything else is optional.");
    public static string NvidiaAfterInstallTitle => L("After installing", "After installing");
    public static string CleanInstall => L("Clean install (removes the previous driver's settings and profiles)", "Clean install (removes the previous driver's settings and profiles)");
    public static string InstallDriver => L("Install", "Install");
    public static string NvidiaNoGpu => L("No NVIDIA GPU was found.", "No NVIDIA GPU was found.");
    public static string NvidiaNoReleases => L("NVIDIA returned no driver for this GPU.", "NVIDIA returned no driver for this GPU.");
    public static string NvidiaByDeviceNote => L("The GPU's name didn't match NVIDIA's product list (no driver installed?): found by its PCI id, so only the newest driver is offered (the PCI id database couldn't name the card either).", "The GPU's name didn't match NVIDIA's product list (no driver installed?): found by its PCI id, so only the newest driver is offered (the PCI id database couldn't name the card either).");
    public static string NvidiaNotPackage => L("That file isn't an NVIDIA driver package (it has no Display.Driver and NVI2 folders).", "That file isn't an NVIDIA driver package (it has no Display.Driver and NVI2 folders).");
    public static string SevenZipMissing => L("7-Zip wasn't found (C:\\Program Files\\7-Zip, or the copy in the KOS tools folder): it's needed to read the driver package.", "7-Zip wasn't found (C:\\Program Files\\7-Zip, or the copy in the KOS tools folder): it's needed to read the driver package.");
    public static string NvidiaInstallNote => L("The install takes a few minutes; the screen goes black and comes back while the driver changes. Restart Windows when it finishes.", "The install takes a few minutes; the screen goes black and comes back while the driver changes. Restart Windows when it finishes.");
    public static string NvidiaReadingAll => L("Reading every driver NVIDIA lists for this card… this takes a minute or two.", "Reading every driver NVIDIA lists for this card… this takes a minute or two.");
    public static string NvidiaReleasesFound(int count, string gpu) => count == 1 ? $"1 driver for {gpu}." : $"{count} drivers for {gpu}.";
    public static string NvidiaReleaseLabel(string version, DateTime? date, string? size) =>
        version + (date is { } d ? $" · {d:d}" : "") + (string.IsNullOrEmpty(size) ? "" : $" · {size}");
    // ---------- Bluetooth adapter driver (Windows › Connectivity › Wireless) ----------
    public static string BluetoothDriverName => L("Bluetooth adapter driver", "Bluetooth adapter driver");
    public static string BluetoothDriverButton => L("Find and install", "Find and install");
    public static string BluetoothDriverDescription => L("For a USB Bluetooth dongle that Windows runs with its generic driver (\"Generic Bluetooth Adapter\"): looks up the dongle's own driver in the Microsoft Update Catalog by its hardware id, downloads it (checked against the catalog's SHA-256 and Microsoft's signature) and installs it for that dongle only. Chips like the Realtek RTL8761 need it to load their firmware: without it the radio is on and finds no devices. KOS leaves Windows Update's driver updates off, so this driver never arrives by itself.", "For a USB Bluetooth dongle that Windows runs with its generic driver (\"Generic Bluetooth Adapter\"): looks up the dongle's own driver in the Microsoft Update Catalog by its hardware id, downloads it (checked against the catalog's SHA-256 and Microsoft's signature) and installs it for that dongle only. Chips like the Realtek RTL8761 need it to load their firmware: without it the radio is on and finds no devices. KOS leaves Windows Update's driver updates off, so this driver never arrives by itself.");
    public static string BluetoothDriverNone => L("No USB Bluetooth adapter is using the generic Windows driver, so there is nothing to install.", "No USB Bluetooth adapter is using the generic Windows driver, so there is nothing to install.");
    public static string BluetoothDriverBadFile => L("The downloaded driver package didn't match the catalog's checksum or Microsoft's signature; it was deleted.", "The downloaded driver package didn't match the catalog's checksum or Microsoft's signature; it was deleted.");
    public static string BluetoothDriverNotConfirmed => L("The driver was installed, but the adapter still shows the generic driver. Unplug the adapter and plug it back in, or restart Windows.", "The driver was installed, but the adapter still shows the generic driver. Unplug the adapter and plug it back in, or restart Windows.");
    public static string BluetoothDriverBadUrl(string url) => L($"Not a Microsoft download link: {url}", $"Not a Microsoft download link: {url}");
    public static string BluetoothDriverNotInCatalog(string id) => L($"The Microsoft Update Catalog has no driver for {id}.", $"The Microsoft Update Catalog has no driver for {id}.");
    public static string BluetoothDriverNoInf(string id) => L($"The package has no Bluetooth driver for {id}.", $"The package has no Bluetooth driver for {id}.");
    public static string BluetoothDriverInstalled(string model, string version) => L($"{(model.Length > 0 ? model : "Bluetooth driver")} {version} installed. The adapter now has its own driver.", $"{(model.Length > 0 ? model : "Bluetooth driver")} {version} installed. The adapter now has its own driver.");
    public static string NvidiaBadUrl(string url) => L($"Not an NVIDIA download link: {url}", $"Not an NVIDIA download link: {url}");
    public static string NvidiaNotSigned(string file) => L($"{file} isn't signed by NVIDIA Corporation; it wasn't used.", $"{file} isn't signed by NVIDIA Corporation; it wasn't used.");
    public static string SevenZipFailed(int code, string output) => L($"7-Zip failed (exit code {code}). {output.Trim()}", $"7-Zip failed (exit code {code}). {output.Trim()}");
    public static string NvidiaPackageReady(string file, int components) => L($"{file}: {components} components.", $"{file}: {components} components.");
    public static string NvidiaDownloading(long received, long? total) => total is > 0 ? $"Downloading… {Size(received)} of {Size(total.Value)}" : $"Downloading… {Size(received)}";
    /// <summary>The install's current step for the progress bar, with the time since Install was clicked.</summary>
    public static string NvidiaInstallStep(string? step, double? percent, TimeSpan elapsed) => (step switch
    {
        Drivers.NvidiaDriver.StepExtract => percent is { } p ? $"Extracting the chosen components… {p:F0}%" : "Extracting the chosen components…",
        Drivers.NvidiaDriver.StepSetup => "NVIDIA setup is installing the driver; the screen may go black for a moment…",
        Drivers.NvidiaDriver.StepTweaks => "Applying the chosen tweaks…",
        _ => "Copying and checking the package…",
    }) + $" · {(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
    public static string NvidiaInstalled(string version) => L($"NVIDIA driver {version} installed and verified. Restart Windows to finish.", $"NVIDIA driver {version} installed and verified. Restart Windows to finish.");
    public static string NvidiaInstallNotConfirmed(string expected, string? found) => L($"The installer finished, but the installed driver is {found ?? "not an NVIDIA driver"} instead of {expected}. See the log (setup.exe's exit code).", $"The installer finished, but the installed driver is {found ?? "not an NVIDIA driver"} instead of {expected}. See the log (setup.exe's exit code).");

    // ---------- GPU › Driver: Display Driver Uninstaller ----------
    public static string DduTitle => L("Advanced uninstall (Display Driver Uninstaller)", "Advanced uninstall (Display Driver Uninstaller)");
    public static string DduNote => L("Removes the driver with its services, folders, registry leftovers and devices, then restarts Windows. Save your work first.", "Removes the driver with its services, folders, registry leftovers and devices, then restarts Windows. Save your work first.");
    public static string DduSafeModeNote => L("Safe Mode is the most thorough. In Safe Mode, sign in as an administrator with the account password (the Windows Hello PIN may not work there); if you can't, restart: Windows starts normally again.", "Safe Mode is the most thorough. In Safe Mode, sign in as an administrator with the account password (the Windows Hello PIN may not work there); if you can't, restart: Windows starts normally again.");
    public static string DduVendor => L("Vendor", "Vendor");
    public static string DduOptionsTitle => L("Also remove", "Also remove");
    public static string DduRunNow => L("Clean and restart", "Clean and restart");
    public static string DduRunSafeMode => L("Restart in Safe Mode and clean", "Restart in Safe Mode and clean");
    public static string DduStarted => L("Display Driver Uninstaller is removing the driver; Windows restarts when it finishes.", "Display Driver Uninstaller is removing the driver; Windows restarts when it finishes.");
    public static string DduScheduled => L("Restarting into Safe Mode: Display Driver Uninstaller runs there and Windows restarts back to normal mode.", "Restarting into Safe Mode: Display Driver Uninstaller runs there and Windows restarts back to normal mode.");
    public static string DduMissing(string path) => L($"Display Driver Uninstaller wasn't found ({path}). It comes in the KOS tools folder.", $"Display Driver Uninstaller wasn't found ({path}). It comes in the KOS tools folder.");
    public static string BcdeditFailed(int code, string output) => L($"bcdedit couldn't set up the Safe Mode boot (exit code {code}); nothing was changed. {output.Trim()}", $"bcdedit couldn't set up the Safe Mode boot (exit code {code}); nothing was changed. {output.Trim()}");
    public static string RestartFailed(int code, string output) => L($"The restart failed (exit code {code}); the Safe Mode boot was undone and nothing was removed. {output.Trim()}", $"The restart failed (exit code {code}); the Safe Mode boot was undone and nothing was removed. {output.Trim()}");
}
