using KosToolbox.Core.KosState;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the KOS state page: what Windows Update, sfc or DISM put back after the KOS changed it.</summary>
public static partial class Txt
{
    public static string PageKosState => L("KOS state", "KOS state");
    public static string PageKosStateSubtitle => L("What Windows Update, sfc or DISM put back after the KOS changed it.", "What Windows Update, sfc or DISM put back after the KOS changed it.");
    public static string KosStateIntro => L("Compares this PC with what every install of this KOS sets, with your KOS profile's defaults, and the other values of the KOS keys with their last good state. Nothing changes until you apply.", "Compares this PC with what every install of this KOS sets, with your KOS profile's defaults, and the other values of the KOS keys with their last good state. Nothing changes until you apply.");
    public static string KosCheckNow => L("Check", "Check");
    public static string KosApplyChecked => L("Apply checked", "Apply checked");
    public static string KosNothing => L("Everything matches the KOS.", "Everything matches the KOS.");
    public static string KosChecking => L("Checking…", "Checking…");
    public static string KosNotChecked => L("Not checked yet.", "Not checked yet.");
    public static string KosApplyNote => L("Checked items go back to the KOS value (or to the last good state's). Some need a restart. What you leave unchecked in the other changes is kept as the new last good state.", "Checked items go back to the KOS value (or to the last good state's). Some need a restart. What you leave unchecked in the other changes is kept as the new last good state.");

    // layout system: tiles, groups, one-line notes (the full text in the (i))
    public static string KosApplyNoteShort => L("Checked items go back to the KOS value. Some need a restart.", "Checked items go back to the KOS value. Some need a restart.");
    public static string KosTileUnreadable => L("Couldn't be read", "Couldn't be read");
    public static string KosTileChecked => L("Checked", "Checked");
    public static string KosUnreadableWhich => L("Point here to see which", "Point here to see which");
    public static string KosExpandAll => L("Expand all", "Expand all");
    public static string KosCollapseAll => L("Collapse all", "Collapse all");
    public static string KosSectionShort(KosSection s) => s switch
    {
        KosSection.Outside => "Windows Update, sfc, DISM or by hand",
        KosSection.Other => "KOS keys vs. the last good state",
        _ => "Your own choices",
    };
    public static string KosLastCheck(DateTime? at) => at is { } t ? $"Last check {t:t} · check again" : "Not checked yet · check now";

    public static string KosAbsent => L("absent", "absent");
    public static string KosDeleted => L("deleted", "deleted");
    public static string KosExists => L("exists", "exists");
    public static string KosDefaultValue => L("(Default)", "(Default)");

    public static string KosSectionTitle(KosSection s) => s switch
    {
        KosSection.Outside => "Changed outside the toolbox",
        KosSection.Other => "Other changes in the KOS keys",
        _ => "Changed in the toolbox",
    };

    public static string KosSectionNote(KosSection s) => s switch
    {
        KosSection.Outside => "Windows Update, sfc, DISM or a manual change. Checked: they go back to the KOS value.",
        KosSection.Other => "Values in the keys the KOS sets that changed since the last good state. Checked: they go back to it.",
        _ => "You changed these on purpose in the toolbox (its history). Check one to put the KOS value back.",
    };

    public static string KosAreaName(KosArea a) => a switch
    {
        KosArea.Settings => "Setting",
        KosArea.Services => "Service",
        KosArea.Tasks => "Scheduled task",
        KosArea.Apps => "App",
        KosArea.Features => "Windows feature",
        KosArea.Files => "File",
        KosArea.Ai => "AI",
        KosArea.Defender => "Defender / SmartScreen",
        _ => "Registry",
    };

    public static string KosRemoved => L("removed", "removed");
    public static string KosInstalled(string version, bool provisionedOnly) =>
        provisionedOnly ? $"provisioned for new accounts ({version})" : $"installed ({version})";
    public static string KosFeatureState(bool capability, bool on) => capability ? (on ? "installed" : "not installed") : on ? "on" : "off";
    public static string KosCapabilityNotInstalled => L("The toolbox doesn't install capabilities: add it in Settings › System › Optional features.", "The toolbox doesn't install capabilities: add it in Settings › System › Optional features.");
    public static string KosDefenderSafeMode => L("Defender's own files are in use and protected while it runs: they can only be removed with Defender, in Safe Mode (not available yet).", "Defender's own files are in use and protected while it runs: they can only be removed with Defender, in Safe Mode (not available yet).");
    public static string KosRestartToFinish => L("Windows features and capabilities finish changing after a restart.", "Windows features and capabilities finish changing after a restart.");

    public static string KosValues(KosSection s, string expected, string current) =>
        s == KosSection.Other ? $"Last good: {expected} · now: {current}" : $"KOS: {expected} · now: {current}";

    public static string KosService(string service, string value) =>
        value.Equals("Start", StringComparison.OrdinalIgnoreCase) ? $"{service} (service)" : $"{service} (service) → {value}";
    public static string KosServiceKey(string service) => L($"{service} (service key)", $"{service} (service key)");
    public static string KosKey(string name) => L($"{name} (key)", $"{name} (key)");
    public static string KosTaskState(string state) => state switch { "absent" => "deleted", "enabled" => "enabled", _ => "disabled" };
    public static string KosShortValue(string v)
    {
        var one = v.Replace('\n', ' ');
        return one.Length == 0 ? "(empty)" : one.Length > 48 ? one[..47] + "…" : one;
    }
    public static string KosSourceDetail(string? source) => string.IsNullOrEmpty(source) ? "" : $"Set by {source}";
    public static string KosCantWriteType(string type) => L($"A {type} value can't be written back.", $"A {type} value can't be written back.");
    public static string KosDefenderProtected => L("Defender is installed on this PC: its settings change only on the Microsoft Defender and SmartScreen entry, which checks Tamper Protection and asks first.", "Defender is installed on this PC: its settings change only on the Microsoft Defender and SmartScreen entry, which checks Tamper Protection and asks first.");
    public static string DefenderServiceRefused => L("Defender is installed: its services are turned off only by the Microsoft Defender and SmartScreen entry (Windows › Security), which checks Tamper Protection and asks first.", "Defender is installed: its services are turned off only by the Microsoft Defender and SmartScreen entry (Windows › Security), which checks Tamper Protection and asks first.");
    public static string KosDefenderMarkerProtected => L("This marker records how the image treats Defender: it is only written by the image and the Defender script.", "This marker records how the image treats Defender: it is only written by the image and the Defender script.");
    public static string KosHighRiskOwnPage => L("This setting belongs to a high-risk entry: change it on that entry's own page, which asks first.", "This setting belongs to a high-risk entry: change it on that entry's own page, which asks first.");

    public static string KosReferenceText(KosReference? machine, KosReference? user)
    {
        var r = machine ?? user;
        if (r is null) return "No saved state yet: the first check with nothing to fix (or the first fix) saves the last good state for the other changes.";
        var when = DateTime.TryParse(r.Snapshot.CapturedAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? t.ToLocalTime().ToString("g") : r.Snapshot.CapturedAt ?? "?";
        return r.Kind == KosReferenceKind.LastGood ? $"Other changes are compared with the last good state ({when})."
            : $"Other changes are compared with the state the KOS setup left ({when}).";
    }

    public static string KosSummary(int compared, int outside, int other, int toolbox) =>
        outside + other + toolbox == 0 ? $"{compared:N0} items checked. {KosNothing}"
        : $"{compared:N0} items checked: {outside} changed outside the toolbox, {other} other changes, {toolbox} changed in the toolbox.";
    public static string KosUnreadable(int count, bool admin) => L($"{count} items couldn't be read{(admin ? "" : ": restart as administrator to check them")}.", $"{count} items couldn't be read{(admin ? "" : ": restart as administrator to check them")}.");
    public static string KosSavedLastGood => L("Nothing to fix: saved as the last good state.", "Nothing to fix: saved as the last good state.");
    public static string KosCheckedCount(int count) => count == 1 ? "1 item checked" : $"{count} items checked";
    public static string KosApplied(int ok, int total) => ok == total
        ? $"{total} {(total == 1 ? "item is" : "items are")} back to the KOS state (read back)."
        : $"{ok} of {total} items are back to the KOS state; the others are still different (details in the log).";
    public static string KosDeclined(int count) => count == 1 ? "1 item was left as it is: its risk question was answered no." : $"{count} items were left as they are: their risk questions were answered no.";

    // ---------- KOS Doctor ----------
    public static string DoctorButton => L("Repair what Windows Update undid", "Repair what Windows Update undid");
    public static string DoctorRepair => L("Repair", "Repair");
    public static string DoctorCancel => L("Cancel", "Cancel");
    public static string DoctorTitle => L("Repair what Windows Update undid: preview (nothing is changed yet)", "Repair what Windows Update undid: preview (nothing is changed yet)");
    public static string DoctorTooltip => L("Checks again, then lists only what changed outside the toolbox (Windows Update, sfc, DISM or by hand). Repair puts exactly those back; High-risk entries and Defender items still ask first. Your own toolbox choices are never included.", "Checks again, then lists only what changed outside the toolbox (Windows Update, sfc, DISM or by hand). Repair puts exactly those back; High-risk entries and Defender items still ask first. Your own toolbox choices are never included.");
    public static string DoctorNothing => L("Nothing to repair: everything outside the toolbox matches the KOS.", "Nothing to repair: everything outside the toolbox matches the KOS.");
    public static string DoctorNotFixableHeader => L("Not repaired here", "Not repaired here");
    public static string DoctorRepairHeader(int count) => count == 1 ? "Puts back 1 item" : $"Puts back {count} items";
    public static string DoctorRow(string title, string now, string kos, bool asksFirst) => L($"{title}: {now} → {kos}{(asksFirst ? " (asks first)" : "")}", $"{title}: {now} → {kos}{(asksFirst ? " (asks first)" : "")}");
    public static string DoctorLeft(int toolbox, int other) => L($"Left as they are: {toolbox} changed in the toolbox (your choices) and {other} other {(other == 1 ? "change" : "changes")} in the KOS keys (check them in the list to put them back).", $"Left as they are: {toolbox} changed in the toolbox (your choices) and {other} other {(other == 1 ? "change" : "changes")} in the KOS keys (check them in the list to put them back).");

    public static string KosHomeTitle => L("KOS state", "KOS state");
    public static string KosHomeReview => L("Review", "Review");
    public static string KosHomeNote => L("Read-only check, run when Windows isn't at the build of the last KOS state check. Review and put them back on that page.", "Read-only check, run when Windows isn't at the build of the last KOS state check. Review and put them back on that page.");
    public static string KosHomeNotice(string? before, string now, int count)
    {
        var items = count == 1 ? "1 KOS item" : $"{count} KOS items";
        return before is null ? $"{items} differ from what the KOS sets (Windows {now})."
            : $"Windows was updated ({before} → {now}): {items} {(count == 1 ? "was" : "were")} put back or changed.";
    }

    public static string KosDefenderNote => L("Defender and SmartScreen items put back to the KOS state lower this PC's protection: files, downloads and apps are no longer scanned or checked by Windows Security.", "Defender and SmartScreen items put back to the KOS state lower this PC's protection: files, downloads and apps are no longer scanned or checked by Windows Security.");
    // ---------- Repair Windows (sfc, DISM) ----------
    public static string TabKosCheck => L("Check", "Check");
    public static string TabWindowsRepair => L("Repair Windows", "Repair Windows");
    public static string RepairIntro => L("Windows' own repair and cleanup tools, one at a time, each with its progress. They need administrator and can take from a few minutes to half an hour. sfc and the component store repair can put back files and settings the KOS removed: check the KOS state afterwards.", "Windows' own repair and cleanup tools, one at a time, each with its progress. They need administrator and can take from a few minutes to half an hour. sfc and the component store repair can put back files and settings the KOS removed: check the KOS state afterwards.");
    public static string SfcTitle => L("System File Checker", "System File Checker");
    public static string SfcCommand => L("sfc /scannow", "sfc /scannow");
    public static string SfcDescription => L("Checks the protected Windows files and replaces damaged or missing ones from the component store.", "Checks the protected Windows files and replaces damaged or missing ones from the component store.");
    public static string DismTitle => L("Component store repair", "Component store repair");
    public static string DismCommand => L("DISM /Online /Cleanup-Image /RestoreHealth", "DISM /Online /Cleanup-Image /RestoreHealth");
    public static string DismDescription => L("Checks the component store that sfc repairs from and fixes it with clean files from Windows Update. Run it first when sfc can't fix everything.", "Checks the component store that sfc repairs from and fixes it with clean files from Windows Update. Run it first when sfc can't fix everything.");
    public static string StoreAnalyzeTitle => L("Component store size", "Component store size");
    public static string StoreAnalyzeCommand => L("DISM /Online /Cleanup-Image /AnalyzeComponentStore", "DISM /Online /Cleanup-Image /AnalyzeComponentStore");
    public static string StoreAnalyzeDescription => L("Measures the component store (WinSxS): its real size, what backups and replaced updates take, the last cleanup and whether one is recommended. Changes nothing.", "Measures the component store (WinSxS): its real size, what backups and replaced updates take, the last cleanup and whether one is recommended. Changes nothing.");
    public static string StoreCleanupTitle => L("Component store cleanup", "Component store cleanup");
    public static string StoreCleanupCommand => L("DISM /Online /Cleanup-Image /StartComponentCleanup", "DISM /Online /Cleanup-Image /StartComponentCleanup");
    public static string StoreCleanupDescription => L("Removes component versions that newer updates replaced. The KOS image was cleaned when it was built; every update installed since leaves the old versions behind.", "Removes component versions that newer updates replaced. The KOS image was cleaned when it was built; every update installed since leaves the old versions behind.");
    public static string StoreResetBaseTitle => L("Component store cleanup with ResetBase", "Component store cleanup with ResetBase");
    public static string StoreResetBaseCommand => L("DISM /Online /Cleanup-Image /StartComponentCleanup /ResetBase", "DISM /Online /Cleanup-Image /StartComponentCleanup /ResetBase");
    public static string StoreResetBaseDescription => L("Also removes the old versions each installed update keeps, which frees the most space. Afterwards the installed updates can't be uninstalled.", "Also removes the old versions each installed update keeps, which frees the most space. Afterwards the installed updates can't be uninstalled.");
    public static string StoreResetBaseNote => L("ResetBase finished: the updates installed so far can no longer be uninstalled.", "ResetBase finished: the updates installed so far can no longer be uninstalled.");
    public static string RepairRun => L("Run", "Run");
    public static string RepairStarting => L("Starting…", "Starting…");
    public static string RepairCheckNow => L("Check KOS state", "Check KOS state");
    public static string RepairRunning(RepairProgress p) => L($"{(p.Percent is { } v ? v.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " %" : "…")}{(p.Status is { } s ? " · " + s : "")}", $"{(p.Percent is { } vPt ? vPt.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " %" : "…")}{(p.Status is { } sPt ? " · " + sPt : "")}");
    public static string RepairFinished(RepairResult r) =>
        r.Error is { } e ? $"Didn't run: {e}"
        : r.ExitCode == -1 ? "Stopped after 4 hours without finishing."
        : r.Summary.Count > 0 ? string.Join("\n", r.Summary)
        : $"Finished (exit code {r.ExitCode}).";
    public static string RepairNoResult => L("The repair ended without a result: details are in the toolbox log.", "The repair ended without a result: details are in the toolbox log.");
    public static string DismSourceHint => L("DISM couldn't get clean files: it downloads them through Windows Update, which the KOS turns off. Set Windows › System › Windows Update to On or Paused, run DISM again, then set it back.", "DISM couldn't get clean files: it downloads them through Windows Update, which the KOS turns off. Set Windows › System › Windows Update to On or Paused, run DISM again, then set it back.");
    public static string RepairCheckSuggestion => L("sfc and DISM can put back what the KOS removed: check the KOS state now.", "sfc and DISM can put back what the KOS removed: check the KOS state now.");

    public static string KosApplyFailed => L("Applying didn't finish", "Applying didn't finish");
    public static string KosApplyError(string message) => L($"{KosApplyFailed}: {message}", $"{KosApplyFailed}: {message}");

    // ---------- After a Windows update ----------
    public static string KosStartMenuBoth => L("Windows Start is back next to the renamed one (.exe and .old)", "Windows Start is back next to the renamed one (.exe and .old)");
    public static string KosYourChoiceDetail(DateTime at) => L($"Your choice in the toolbox ({at.ToLocalTime():g}); it no longer reads as you left it.", $"Your choice in the toolbox ({at.ToLocalTime():g}); it no longer reads as you left it.");
    public static string KosUpdateTitle(KosUpdateSince s)
    {
        var builds = s.From == s.To ? $"Windows {s.To}" : $"Windows {s.From} → {s.To}";
        var added = s.NewUpdates.Count == 0 ? "" : $", new: {string.Join(", ", s.NewUpdates)}";
        return $"Windows was updated since the last good KOS state ({builds}{added}). What differs now:";
    }
    public static string KosUpdateOther(int count) => count == 0 ? "" : $"{count} other KOS {(count == 1 ? "item differs" : "items differ")} too: they are in the list below.";
    public static string KosUpdateNothing => L("Nothing in these groups differs.", "Nothing in these groups differs.");
    public static string KosReapply => L("Reapply", "Reapply");
    public static string KosUndoneKindName(KosUndoneKind k) => k switch
    {
        KosUndoneKind.Tweaks => "Settings",
        KosUndoneKind.Services => "Services",
        KosUndoneKind.Hvci => "Memory integrity (HVCI)",
        KosUndoneKind.RefreshRate => "Variable refresh rate (DirectX)",
        KosUndoneKind.KosStart => "KOS Start (Windows Start renamed to .old)",
        KosUndoneKind.Defender => "Defender (removed by the KOS)",
        _ => "Other",
    };
    public static string KosUndoneRow(KosUndoneRow r) => L($"{KosUndoneKindName(r.Kind)} · {r.Item.Title}: {r.Item.Current} → {r.Item.Expected}", $"{KosUndoneKindName(r.Kind)} · {r.Item.Title}: {r.Item.Current} → {r.Item.Expected}");

    // ---------- Windows Update, Store and winget health ----------
    public static string HealthTitle => L("Windows Update, Microsoft Store and winget", "Windows Update, Microsoft Store and winget");
    public static string HealthIntro => L("Read-only: the services they need, the Store and App Installer packages and winget's command. Nothing is changed or started. Before and after the debloat are the service backups the KOS setup took (Windows.Default.Services, TheKOS.services); the packages weren't recorded then.", "Read-only: the services they need, the Store and App Installer packages and winget's command. Nothing is changed or started. Before and after the debloat are the service backups the KOS setup took (Windows.Default.Services, TheKOS.services); the packages weren't recorded then.");
    public static string HealthRun => L("Check", "Check");
    public static string HealthColName => L("Item", "Item");
    public static string HealthColBefore => L("Before debloat", "Before debloat");
    public static string HealthColAfter => L("After debloat", "After debloat");
    public static string HealthColNow => L("Now", "Now");
    public static string HealthColStatus => L("Status", "Status");
    public static string HealthOk => L("OK", "OK");
    public static string HealthProblem => L("Problem", "Problem");
    public static string HealthStore => L("Microsoft Store", "Microsoft Store");
    public static string HealthWinget => L("winget (App Installer)", "winget (App Installer)");
    public static string HealthNotInstalled => L("Not installed", "Not installed");
    public static string HealthNotRecorded => L("—", "—");
    public static string HealthServiceMissing => L("The service isn't installed.", "The service isn't installed.");
    public static string HealthServiceDisabled => L("Disabled: it can't start when needed.", "Disabled: it can't start when needed.");
    public static string HealthStoreMissing => L("The Store isn't registered for this account.", "The Store isn't registered for this account.");
    public static string HealthAppInstallerMissing => L("App Installer (winget) isn't registered for this account.", "App Installer (winget) isn't registered for this account.");
    public static string HealthWingetAliasMissing => L("winget.exe isn't in WindowsApps: turn its app execution alias on in Settings › Apps › Advanced app settings.", "winget.exe isn't in WindowsApps: turn its app execution alias on in Settings › Apps › Advanced app settings.");
    public static string HealthUnreadable => L("Couldn't be read (details in the log).", "Couldn't be read (details in the log).");
    public static string HealthService(string start, bool? running) => running switch { true => $"{start}, running", false => $"{start}, stopped", _ => start };
    public static string HealthPackage(bool? registered) => registered switch { true => "Registered", false => "Not registered", _ => "Unknown" };
    public static string HealthWingetNow(bool? appInstaller, bool alias) => L($"{HealthPackage(appInstaller)}, winget.exe {(alias ? "found" : "not found")}", $"{HealthPackage(appInstaller)}, winget.exe {(alias ? "found" : "not found")}");
    public static string HealthOffByWindowsUpdate(string option) => L($"Disabled by Windows › System › Windows Update ({(option == "store" ? "Microsoft Store only" : "Off")}), as the KOS sets it.", $"Disabled by Windows › System › Windows Update ({(option == "store" ? "Microsoft Store only" : "Off")}), as the KOS sets it.");
    public static string HealthStatus(bool ok, string reason) => ok ? HealthOk : $"{HealthProblem}: {reason}";
}
