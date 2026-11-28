using System.Windows.Input;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>One finding of the anti-cheat check as Home lists it.</summary>
public sealed class AntiCheatFindingItem(AntiCheatFinding finding)
{
    public string Id => finding.Id;
    public string Text => finding.Text;
    /// <summary>The colour of its dot: warning and error brushes only for what may block or blocks.</summary>
    public HomeLevel Level => finding.Severity switch { AntiCheatSeverity.Blocks => HomeLevel.Error, AntiCheatSeverity.MayBlock => HomeLevel.Warning, _ => HomeLevel.Muted };
    public string SeverityLabel => finding.Severity switch { AntiCheatSeverity.Blocks => Txt.AntiCheatSevBlocks, AntiCheatSeverity.MayBlock => Txt.AntiCheatSevMayBlock, _ => Txt.AntiCheatSevInfo };
    public string? AppliesTo => finding.AppliesTo.Count == 0 ? null : $"{Txt.AntiCheatAppliesLabel}: {string.Join(", ", finding.AppliesTo)}";
    public string? Fix => finding.Fix is { } f ? $"{Txt.AntiCheatFixLabel}: {f.Text}" : null;
    /// <summary>Where the statement comes from (the project's own text, or marked as a general caution); in the tooltip.</summary>
    public string Source => (finding.Generic ? Txt.AntiCheatGenericTag + " " : "") + finding.Source;
    public bool Generic => finding.Generic;
}

/// <summary>
/// Home's Anti-cheat compatibility row: the read-only check (<see cref="AntiCheatCompat.Check"/>), run when Home opens and by Check again, its findings, and the
/// switch (the catalog entry's card, so applying goes through the normal elevated path). The check is injectable so a test never reads the system. Nothing
/// is applied here.
/// </summary>
public sealed class AntiCheatViewModel : ObservableObject
{
    readonly Func<AntiCheatReport> _check;
    readonly Func<KosProfile?> _profile;
    bool _busy;
    string _sub = Txt.AntiCheatChecking, _switchText = "";
    HomeLevel _level = HomeLevel.Muted;
    IReadOnlyList<AntiCheatFindingItem> _findings = Array.Empty<AntiCheatFindingItem>();
    AntiCheatReport? _report;

    public AntiCheatViewModel(Func<AntiCheatReport>? check = null, TweakViewModel? switchTweak = null, Func<KosProfile?>? profile = null)
    {
        _check = check ?? (() => AntiCheatCompat.Check(SystemReader.Instance));
        _profile = profile ?? (() => KosProfiles.Current);
        Switch = switchTweak;
        CheckAgainCommand = new AsyncCommand(RunAsync, () => !_busy);
    }

    /// <summary>The catalog entry's card (a switch with the usual state, defaults and restore); null when a test has none.</summary>
    public TweakViewModel? Switch { get; }
    public ICommand CheckAgainCommand { get; }

    /// <summary>The row's second line.</summary>
    public string Sub { get => _sub; private set => Set(ref _sub, value); }
    public HomeLevel Level { get => _level; private set => Set(ref _level, value); }
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested(); } }
    public AntiCheatReport? Report { get => _report; private set => Set(ref _report, value); }
    public IReadOnlyList<AntiCheatFindingItem> Findings { get => _findings; private set => Set(ref _findings, value); }
    /// <summary>What the switch is now, as the engine reads it (Home shows the effective state; the catalog card says Not configured when the value is absent).</summary>
    public string SwitchText { get => _switchText; private set => Set(ref _switchText, value); }

    /// <summary>Runs the check off the UI thread and shows it. Never throws; a failed check says so and leaves the row quiet.</summary>
    public async Task RunAsync()
    {
        if (_busy) return;
        IsBusy = true;
        try
        {
            Show(await Task.Run(_check));
            if (Switch is not null) await Switch.RefreshAsync(); // reads the state; applies nothing
        }
        catch (Exception ex)
        {
            Log.Warn($"Anti-cheat compatibility: the check failed: {ex.Message}");
            (Report, Findings, SwitchText, Level, Sub) = (null, Array.Empty<AntiCheatFindingItem>(), "", HomeLevel.Muted, Txt.AntiCheatCheckFailed(ex.Message));
        }
        finally { IsBusy = false; }
    }

    void Show(AntiCheatReport report)
    {
        var (blocks, may) = (report.Count(AntiCheatSeverity.Blocks), report.Count(AntiCheatSeverity.MayBlock));
        Report = report;
        Findings = report.Findings.Select(f => new AntiCheatFindingItem(f)).ToList();
        SwitchText = report.SwitchSet ? (report.SwitchOn ? Txt.AntiCheatSwitchOnSet : Txt.AntiCheatSwitchOffSet)
            : _profile() switch
            {
                KosProfile.Basic => Txt.AntiCheatSwitchOnDefaultBasic,
                KosProfile.Advanced => Txt.AntiCheatSwitchOffDefaultAdvanced,
                _ => Txt.AntiCheatSwitchOnUnknown,
            };
        Level = report.Worst switch { AntiCheatSeverity.Blocks => HomeLevel.Error, AntiCheatSeverity.MayBlock => HomeLevel.Warning, _ => report.Installed.Count > 0 ? HomeLevel.Normal : HomeLevel.Muted };
        Sub = Txt.AntiCheatRowSub(blocks, may, report.Installed.Count > 0, report.SwitchOn);
    }
}
