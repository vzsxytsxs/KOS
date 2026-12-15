using KosToolbox.Core.Persistence;

namespace KosToolbox.ViewModels;

/// <summary>Toolbox preferences, in %LocalAppData%\KOS\Toolbox\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>Transitions and smooth scrolling; independent of the Windows animation setting.</summary>
    public bool EnableAnimations { get; set; } = true;
    /// <summary>Reads the memory SPD and timings through CPU-Z when the toolbox opens.</summary>
    public bool ReadMemoryOnStart { get; set; } = true;
    /// <summary>The sidebar shows icons only (its Collapse button); open, with names, by default.</summary>
    public bool NavCollapsed { get; set; }
    /// <summary>The sidebar categories closed on their name (NavListViewModel.Key); the others show their pages.</summary>
    public List<string> NavClosedGroups { get; set; } = new();
    /// <summary>Windows build and update number ("26200.7171") at the last KOS state check; Home checks again when it changes.</summary>
    public string? KosCheckedBuild { get; set; }
    /// <summary>Servicing packages installed at that check (<see cref="Core.KosState.KosUpdates"/>): one an update adds without a new build counts too.</summary>
    public List<string>? KosCheckedUpdates { get; set; }
    /// <summary>Latency › Frames saves each capture to its list as soon as it ends; off by default.</summary>
    public bool SaveFramesAutomatically { get; set; }

    /// <summary>KOS update checks: null = not asked yet (the first run asks once), true = on, false = off. Opt-in: nothing is requested while it is not true.</summary>
    public bool? UpdateChecks { get; set; }
    /// <summary>When the last update check ran (UTC); the automatic one at start waits twelve hours after it.</summary>
    public DateTime? LastUpdateCheck { get; set; }
    /// <summary>The first-boot assistant was finished or closed: "--first-boot" (the one-time sign-in entry) doesn't open it again; Settings still does.</summary>
    public bool FirstBootDone { get; set; }
    /// <summary>The What's new content (<see cref="Core.Setup.WhatsNew.Release"/>) this user last saw or skipped; null = none yet.</summary>
    public string? WhatsNewSeen { get; set; }
    /// <summary>Boot safety net: how long the KOS Engine runs before it confirms a good start (read, clamped, by the elevated side when a change is armed).</summary>
    public int BootGuardConfirmSeconds { get; set; } = Core.Safety.GuardState.DefaultConfirm;
    /// <summary>The boot safety net's last undo this user has seen (its undone.txt time): Home shows a newer one.</summary>
    public DateTime? BootGuardSeenAt { get; set; }

    public static AppSettings Current { get; } = JsonFile.Load<AppSettings>(AppPaths.Settings);

    /// <summary>Animations in every app built on the toolbox (KOS Firewall, KOS Builder, the tests) follow this file, with no call to forget.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void HookAnimations() => Motion.Enabled = () => Current.EnableAnimations;

    public void Save()
    {
        try { JsonFile.Save(AppPaths.Settings, this); }
        catch (Exception ex) { Log.Error("Couldn't save the preferences", ex); }
    }
}
