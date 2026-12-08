namespace KosGovernor.Core;

/// <summary>What the quick panel shows, read when it opens and once a second while it is open (unknown numbers are -1).</summary>
public sealed record PanelData
{
    public bool Gamemode { get; init; }
    public string[] Profiles { get; init; } = [];
    public int Profile { get; init; }
    /// <summary>The active profile's gamemode RTSS frame limit (0 = none); <see cref="Rtss"/> whether RTSS is installed.</summary>
    public int FpsLimit { get; init; }
    public bool Rtss { get; init; }
    /// <summary>Why the frame limit can't change from here now (anti-cheat mode, the game's own limit); null: it can.</summary>
    public string? FpsHeld { get; init; }
    public int Volume { get; init; } = -1;
    public bool Muted { get; init; }
    public PanelApp[] Apps { get; init; } = [];
    public PanelOutput[] Outputs { get; init; } = [];
    public int Fps { get; init; } = -1;
    public int Cpu { get; init; } = -1;
    public int CpuTemp { get; init; } = -1;
    public int Gpu { get; init; } = -1;
    public int GpuTemp { get; init; } = -1;
    /// <summary>The instant replay records now; otherwise <see cref="ReplayState"/> says why not.</summary>
    public bool Recording { get; init; }
    public string ReplayState { get; init; } = "Off";
    public PanelButton[] Deck { get; init; } = [];
    /// <summary>The toolbox's gamemode GPU profile ("on"), null when none is chosen; <see cref="GpuOff"/> the "off" one (null: what the card had).</summary>
    public string? GpuOn { get; init; }
    public string? GpuOff { get; init; }
    /// <summary>The "on" profile is on the card now (gamemode wrote it and it wasn't put back).</summary>
    public bool GpuApplied { get; init; }
}

public sealed record PanelApp(string Id, string Name, int Volume, bool Muted);
public sealed record PanelOutput(string Id, string Name, bool Default);
public sealed record PanelButton(string Id, string Name);

public enum PanelRowKind { Toggle, Choice, Slider, Button, Info }
public enum PanelAction { Gamemode, Profile, FpsLimit, Volume, Mute, AppVolume, AppMute, Output, Clip, Screenshot, Deck, Gpu }
public enum PanelKey { Up, Down, Left, Right, Enter, Home, End }

/// <summary>One line of the panel. <see cref="Level"/> is a slider's 0–100; <see cref="Id"/> the program, output or button it acts on.</summary>
public sealed record PanelRow(string Item, PanelRowKind Kind, string Label, string Value, int Level = -1, string? Id = null, bool Enabled = true)
{
    public bool Interactive => Kind != PanelRowKind.Info && Enabled;
}

/// <summary>What a key or click asks the engine to do.</summary>
public sealed record PanelCommand(PanelAction Action, int Value = 0, string? Id = null);

/// <summary>Where a point is on the panel: a row (or -1) and which part of it.</summary>
public enum PanelPart { None, Row, Previous, Next, Bar }

/// <summary>
/// The quick panel's logic without a window (the tests drive it): its rows from the data and the chosen parts, the keys and clicks as
/// commands, the selection, the scrolling and the layout in logical pixels (96 DPI), and whether it may open over the window in front.
/// </summary>
public static class QuickPanelModel
{
    public const int Width = 360, Pad = 12, HeaderHeight = 44, RowHeight = 40, InfoHeight = 32, MaxApps = 5, MaxDeck = 6, VolumeStep = 5;
    /// <summary>The frame limits Left/Right step through (0 = no limit); a limit set elsewhere steps to the nearest one.</summary>
    public static readonly int[] FpsSteps = [0, 30, 60, 75, 90, 120, 144, 165, 240, 360];

    public static List<PanelRow> Rows(PanelData d, IReadOnlyList<string> items)
    {
        var rows = new List<PanelRow>();
        foreach (var item in items)
            switch (item)
            {
                case "gamemode": rows.Add(new(item, PanelRowKind.Toggle, "Gamemode", d.Gamemode ? "On" : "Off", d.Gamemode ? 1 : 0)); break;
                case "profile":
                    rows.Add(new(item, PanelRowKind.Choice, "Profile", d.Profiles.Length == 0 ? "—" : d.Profiles[Math.Clamp(d.Profile, 0, d.Profiles.Length - 1)], Enabled: d.Profiles.Length > 1));
                    break;
                case "fps-limit":
                    rows.Add(new(item, PanelRowKind.Choice, "FPS limit", !d.Rtss ? "RTSS isn't installed" : d.FpsHeld ?? (d.FpsLimit > 0 ? $"{d.FpsLimit} FPS" : "Off"),
                        Enabled: d.Rtss && d.FpsHeld is null));
                    break;
                case "volume":
                    rows.Add(new(item, PanelRowKind.Slider, "Volume", d.Volume < 0 ? "—" : d.Muted ? "Muted" : $"{d.Volume} %", d.Muted ? 0 : d.Volume, Enabled: d.Volume >= 0));
                    break;
                case "apps":
                    foreach (var a in d.Apps.Take(MaxApps))
                        rows.Add(new(item, PanelRowKind.Slider, a.Name, a.Muted ? "Muted" : $"{a.Volume} %", a.Muted ? 0 : a.Volume, a.Id));
                    break;
                case "output":
                    var current = d.Outputs.FirstOrDefault(o => o.Default);
                    rows.Add(new(item, PanelRowKind.Choice, "Output", current?.Name ?? "—", Id: current?.Id, Enabled: d.Outputs.Length > 1));
                    break;
                case "readings": rows.Add(new(item, PanelRowKind.Info, "", Readings(d))); break;
                case "clip":
                    rows.Add(new(item, PanelRowKind.Button, "Save clip", d.Recording ? "" : d.ReplayState, Enabled: d.Recording));
                    break;
                case "screenshot": rows.Add(new(item, PanelRowKind.Button, "Screenshot", "")); break;
                case "deck":
                    foreach (var b in d.Deck.Take(MaxDeck)) rows.Add(new(item, PanelRowKind.Button, b.Name, "", Id: b.Id));
                    break;
                case "gpu":
                    rows.Add(new(item, PanelRowKind.Toggle, "GPU profile", d.GpuOn is null ? "None chosen" : d.GpuApplied ? d.GpuOn : d.GpuOff ?? "As before gamemode",
                        d.GpuApplied ? 1 : 0, Enabled: d.GpuOn is not null));
                    break;
            }
        return rows;
    }

    /// <summary>"FPS 144 · CPU 23 % 61 °C · GPU 87 % 70 °C", leaving out what isn't known.</summary>
    public static string Readings(PanelData d)
    {
        static string Part(string name, int load, int temp) =>
            load < 0 && temp < 0 ? "" : $"{name}{(load >= 0 ? $" {load} %" : "")}{(temp >= 0 ? $" {temp} °C" : "")}";
        var parts = new[] { d.Fps >= 0 ? $"FPS {d.Fps}" : "", Part("CPU", d.Cpu, d.CpuTemp), Part("GPU", d.Gpu, d.GpuTemp) }.Where(p => p.Length > 0);
        var text = string.Join(" · ", parts);
        return text.Length == 0 ? "No readings" : text;
    }

    /// <summary>The command for a key on a row, or null (nothing to do: Up/Down move the selection instead).</summary>
    public static PanelCommand? Key(PanelRow row, PanelKey key, PanelData d)
    {
        if (!row.Interactive) return null;
        var step = key switch { PanelKey.Left => -1, PanelKey.Right => 1, _ => 0 };
        var enter = key == PanelKey.Enter;
        if (step == 0 && !enter) return null;
        switch (row.Item)
        {
            case "gamemode": return new(PanelAction.Gamemode, enter ? (d.Gamemode ? 0 : 1) : step > 0 ? 1 : 0);
            case "profile":
                if (enter || d.Profiles.Length < 2) return enter && d.Profiles.Length > 1 ? new(PanelAction.Profile, (d.Profile + 1) % d.Profiles.Length) : null;
                return new(PanelAction.Profile, (d.Profile + step + d.Profiles.Length) % d.Profiles.Length);
            case "fps-limit": return new(PanelAction.FpsLimit, NextFps(d.FpsLimit, enter ? 1 : step));
            case "volume":
                if (enter) return new(PanelAction.Mute, d.Muted ? 0 : 1);
                return new(PanelAction.Volume, Math.Clamp(d.Volume + step * VolumeStep, 0, 100));
            case "apps":
                var app = d.Apps.FirstOrDefault(a => a.Id == row.Id);
                if (app is null) return null;
                if (enter) return new(PanelAction.AppMute, app.Muted ? 0 : 1, app.Id);
                return new(PanelAction.AppVolume, Math.Clamp(app.Volume + step * VolumeStep, 0, 100), app.Id);
            case "output":
                if (d.Outputs.Length < 2) return null;
                var i = Array.FindIndex(d.Outputs, o => o.Default);
                var next = d.Outputs[((i < 0 ? 0 : i) + (enter ? 1 : step) + d.Outputs.Length) % d.Outputs.Length];
                return new(PanelAction.Output, 0, next.Id);
            case "clip": return enter ? new(PanelAction.Clip) : null;
            case "screenshot": return enter ? new(PanelAction.Screenshot) : null;
            case "deck": return enter ? new(PanelAction.Deck, 0, row.Id) : null;
            case "gpu": return new(PanelAction.Gpu, enter ? (d.GpuApplied ? 0 : 1) : step > 0 ? 1 : 0);
        }
        return null;
    }

    /// <summary>The next frame limit from <paramref name="now"/>: the step above or below it (a custom limit goes to its neighbours).</summary>
    public static int NextFps(int now, int step)
    {
        if (step > 0) return FpsSteps.FirstOrDefault(f => f > now, FpsSteps[^1]);
        if (now <= 0) return 0;
        return FpsSteps.LastOrDefault(f => f < now, 0);
    }

    /// <summary>A slider's level for a click at <paramref name="x"/> on its bar (left edge to right edge, in the same pixels).</summary>
    public static int LevelAt(int x, int barLeft, int barRight) =>
        barRight <= barLeft ? 0 : (int)Math.Round(Math.Clamp((x - barLeft) * 100.0 / (barRight - barLeft), 0, 100));

    /// <summary>The selection after a move: the next interactive row in that direction, else where it was (first: the first interactive one).</summary>
    public static int Move(IReadOnlyList<PanelRow> rows, int from, PanelKey key)
    {
        int Find(int start, int dir)
        {
            for (var i = start; i >= 0 && i < rows.Count; i += dir) if (rows[i].Interactive) return i;
            return -1;
        }
        var found = key switch
        {
            PanelKey.Up => Find(from - 1, -1),
            PanelKey.Down => Find(from + 1, 1),
            PanelKey.Home => Find(0, 1),
            PanelKey.End => Find(rows.Count - 1, -1),
            _ => -1,
        };
        if (found >= 0) return found;
        return from >= 0 && from < rows.Count && rows[from].Interactive ? from : Find(0, 1);
    }

    static int Height(PanelRow r) => r.Kind == PanelRowKind.Info ? InfoHeight : RowHeight;

    /// <summary>The panel's height for rows <paramref name="first"/>.. that fit in <paramref name="maxHeight"/> (logical pixels), and how many fit.</summary>
    public static (int Height, int Count) Fit(IReadOnlyList<PanelRow> rows, int first, int maxHeight)
    {
        int h = HeaderHeight + Pad, n = 0;
        for (var i = first; i < rows.Count && h + Height(rows[i]) + Pad <= maxHeight; i++) { h += Height(rows[i]); n++; }
        return (h + Pad, n);
    }

    /// <summary>The first row shown so <paramref name="selected"/> is in view (scrolling only as far as needed).</summary>
    public static int Scroll(IReadOnlyList<PanelRow> rows, int first, int selected, int maxHeight)
    {
        first = Math.Clamp(first, 0, Math.Max(0, rows.Count - 1));
        if (selected < 0) return first;
        if (selected < first) return selected;
        while (first < selected && Fit(rows, first, maxHeight).Count <= selected - first) first++;
        return first;
    }

    /// <summary>The row and part at (x, y) in logical pixels, with rows from <paramref name="first"/> shown.</summary>
    public static (int Row, PanelPart Part, int Level) Hit(IReadOnlyList<PanelRow> rows, int first, int count, int x, int y)
    {
        if (x < Pad || x >= Width - Pad) return (-1, PanelPart.None, -1);
        var top = HeaderHeight + Pad;
        for (var i = first; i < first + count && i < rows.Count; i++)
        {
            var h = Height(rows[i]);
            if (y >= top && y < top + h)
            {
                var r = rows[i];
                if (!r.Interactive) return (i, PanelPart.None, -1);
                var (barLeft, barRight) = Bar();
                return r.Kind switch
                {
                    PanelRowKind.Slider when x >= barLeft - 6 => (i, PanelPart.Bar, LevelAt(x, barLeft, barRight)),
                    PanelRowKind.Choice when x >= ValueLeft && x < ValueLeft + ArrowWidth => (i, PanelPart.Previous, -1),
                    PanelRowKind.Choice when x >= Width - Pad - ArrowWidth => (i, PanelPart.Next, -1),
                    _ => (i, PanelPart.Row, -1),
                };
            }
            top += h;
        }
        return (-1, PanelPart.None, -1);
    }

    /// <summary>Where a row's value starts (the label is left of it), the width of a choice's arrows, and a slider's bar.</summary>
    public const int ValueLeft = 150, ArrowWidth = 28;
    public static (int Left, int Right) Bar() => (ValueLeft + 8, Width - Pad - 64);

    /// <summary>
    /// Whether the panel may open over the window in front: SHQueryUserNotificationState says 3 (QUNS_RUNNING_D3D_FULL_SCREEN) only for a
    /// game in exclusive full screen, where any window of ours would take it out of full screen (or not show). Null: it may.
    /// </summary>
    public static string? Blocked(int notificationState, string game, bool fullscreenOptimizationsOff)
    {
        if (notificationState != 3) return null;
        var name = game.Length == 0 ? "The game in front" : game;
        return fullscreenOptimizationsOff
            ? $"{name} runs in exclusive full screen because fullscreen optimizations are off for it (KOS's per-game setting), so the panel can't open over it without taking it out of full screen. To use the panel, untick \"Fullscreen opt. off\" for it in KOS Governor › Gamemode › Windows settings and restart the game, or play it borderless."
            : $"{name} runs in exclusive full screen, so the panel can't open over it without taking it out of full screen. Play it borderless or windowed (its own video settings) to use the panel.";
    }
}
