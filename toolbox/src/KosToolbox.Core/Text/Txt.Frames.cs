namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Frames: saved captures, their graphs and the comparison.</summary>
public static partial class Txt
{
    public static string FramesNameInvalid => L("A capture name has 1 to 120 characters.", "A capture name has 1 to 120 characters.");
    public static string FramesImportTooLarge => L("That file is too large for a frame capture.", "That file is too large for a frame capture.");
    public static string FramesCaptures => L("Captures", "Captures");
    public static string FramesSave => L("Save capture", "Save capture");
    public static string FramesAutoSave => L("Save every capture automatically", "Save every capture automatically");
    public static string FramesAutoSaveTip => L("Each capture is saved to the list as soon as it ends.", "Each capture is saved to the list as soon as it ends.");
    public static string FramesImport => L("Import…", "Import…");
    public static string FramesImportTip => L("A PresentMon CSV (also from CapFrameX's capture folder or this list's CSV export) or a saved capture file (.json).", "A PresentMon CSV (also from CapFrameX's capture folder or this list's CSV export) or a saved capture file (.json).");
    public static string FramesCompare => L("Compare", "Compare");
    public static string FramesCompareTip => L("Tick 2 to 4 captures: the first one ticked is the reference the others are measured against.", "Tick 2 to 4 captures: the first one ticked is the reference the others are measured against.");
    public static string FramesCloseCompare => L("Close comparison", "Close comparison");
    public static string FramesLoad => L("Load", "Load");
    public static string FramesRename => L("Rename", "Rename");
    public static string FramesRenameDone => L("Done", "Done");
    public static string FramesDelete => L("Delete", "Delete");
    public static string FramesExport => L("Export CSV…", "Export CSV…");
    public static string FramesNoCaptures => L("No saved captures yet. Capture a game, then Save capture, or import a PresentMon CSV.", "No saved captures yet. Capture a game, then Save capture, or import a PresentMon CSV.");
    public static string FramesGraphLabel => L("Graph", "Graph");
    public static string FramesComparison => L("Comparison", "Comparison");
    public static string FramesReference => L("reference", "reference");
    public static string FramesGraphFrameTime => L("Frame time over time", "Frame time over time");
    public static string FramesGraphFps => L("FPS over time", "FPS over time");
    public static string FramesGraphHistogram => L("Frame-time histogram", "Frame-time histogram");
    public static string FramesGraphPercentiles => L("Frame time at percentiles", "Frame time at percentiles");
    public static string FramesGraphBars => L("Average FPS and lows", "Average FPS and lows");
    public static string FramesAxisSeconds => L("Seconds", "Seconds");
    public static string FramesAxisFrameTime => L("Frame time (ms)", "Frame time (ms)");
    public static string FramesAxisFps => L("FPS", "FPS");
    public static string FramesAxisShare => L("Frames (%)", "Frames (%)");
    public static string FramesLowsNote => L("1 % and 0.1 % low: the 99th and 99.9th percentile frame time as FPS. Worst 1 % / 0.1 % average: the average FPS of the slowest 1 % / 0.1 % of frames (CapFrameX's \"1 % low\").", "1 % and 0.1 % low: the 99th and 99.9th percentile frame time as FPS. Worst 1 % / 0.1 % average: the average FPS of the slowest 1 % / 0.1 % of frames (CapFrameX's \"1 % low\").");
    public static string FramesStoreFull(int max) => L($"The captures folder already holds {max} captures: delete some before saving more.", $"The captures folder already holds {max} captures: delete some before saving more.");
    public static string FramesImportUnreadable(string file) => L($"{file} isn't a PresentMon CSV with at least 10 frames or a saved capture.", $"{file} isn't a PresentMon CSV with at least 10 frames or a saved capture.");
    public static string FramesUnreadable(IReadOnlyList<string> files) => L($"{files.Count} capture file{(files.Count == 1 ? " is" : "s are")} damaged and left out: {string.Join(", ", files.Take(3))}{(files.Count > 3 ? ", …" : "")}.", $"{files.Count} capture file{(files.Count == 1 ? " is" : "s are")} damaged and left out: {string.Join(", ", files.Take(3))}{(files.Count > 3 ? ", …" : "")}.");
    public static string FramesSaved(string name) => L($"Saved as \"{name}\".", $"Saved as \"{name}\".");
    public static string FramesDeleted(string name) => L($"\"{name}\" deleted.", $"\"{name}\" deleted.");
    public static string FramesExported(string file) => L($"Exported to {file}.", $"Exported to {file}.");
    public static string FramesImported(string name) => L($"Imported as \"{name}\".", $"Imported as \"{name}\".");
    public static string FramesLoaded(string name, string program, DateTime date) => L($"{name}: {program}, {date:yyyy-MM-dd HH:mm}.", $"{name}: {program}, {date:yyyy-MM-dd HH:mm}.");
    public static string FramesPicked(int count) => count switch
    {
        0 => "Tick 2 to 4 captures to compare them.",
        1 => "1 ticked: tick 1 to 3 more to compare.",
        > 4 => $"{count} ticked: a comparison takes up to 4.",
        _ => $"{count} ticked.",
    };
}
