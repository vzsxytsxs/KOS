namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Frames: saved captures, their graphs and the comparison.</summary>
public static partial class Txt
{
    public static string FramesNameInvalid => L("A capture name has 1 to 120 characters.", "O nome de uma captura tem de 1 a 120 caracteres.");
    public static string FramesImportTooLarge => L("That file is too large for a frame capture.", "Esse arquivo é grande demais para uma captura de quadros.");
    public static string FramesCaptures => L("Captures", "Capturas");
    public static string FramesSave => L("Save capture", "Salvar captura");
    public static string FramesAutoSave => L("Save every capture automatically", "Salvar toda captura automaticamente");
    public static string FramesAutoSaveTip => L("Each capture is saved to the list as soon as it ends.", "Cada captura é salva na lista assim que termina.");
    public static string FramesImport => L("Import…", "Importar…");
    public static string FramesImportTip => L("A PresentMon CSV (also from CapFrameX's capture folder or this list's CSV export) or a saved capture file (.json).",
        "Um CSV do PresentMon (também da pasta de capturas do CapFrameX ou da exportação CSV desta lista) ou um arquivo de captura salvo (.json).");
    public static string FramesCompare => L("Compare", "Comparar");
    public static string FramesCompareTip => L("Tick 2 to 4 captures: the first one ticked is the reference the others are measured against.", "Marque de 2 a 4 capturas: a primeira marcada é a referência com que as outras são comparadas.");
    public static string FramesCloseCompare => L("Close comparison", "Fechar comparação");
    public static string FramesLoad => L("Load", "Carregar");
    public static string FramesRename => L("Rename", "Renomear");
    public static string FramesRenameDone => L("Done", "Pronto");
    public static string FramesDelete => L("Delete", "Excluir");
    public static string FramesExport => L("Export CSV…", "Exportar CSV…");
    public static string FramesNoCaptures => L("No saved captures yet. Capture a game, then Save capture, or import a PresentMon CSV.", "Nenhuma captura salva ainda. Capture um jogo e clique em Salvar captura, ou importe um CSV do PresentMon.");
    public static string FramesGraphLabel => L("Graph", "Gráfico");
    public static string FramesComparison => L("Comparison", "Comparação");
    public static string FramesReference => L("reference", "referência");
    public static string FramesGraphFrameTime => L("Frame time over time", "Tempo de quadro ao longo do tempo");
    public static string FramesGraphFps => L("FPS over time", "FPS ao longo do tempo");
    public static string FramesGraphHistogram => L("Frame-time histogram", "Histograma do tempo de quadro");
    public static string FramesGraphPercentiles => L("Frame time at percentiles", "Tempo de quadro por percentil");
    public static string FramesGraphBars => L("Average FPS and lows", "FPS médio e lows");
    public static string FramesAxisSeconds => L("Seconds", "Segundos");
    public static string FramesAxisFrameTime => L("Frame time (ms)", "Tempo de quadro (ms)");
    public static string FramesAxisFps => "FPS";
    public static string FramesAxisShare => L("Frames (%)", "Quadros (%)");
    public static string FramesLowsNote => L("1 % and 0.1 % low: the 99th and 99.9th percentile frame time as FPS. Worst 1 % / 0.1 % average: the average FPS of the slowest 1 % / 0.1 % of frames (CapFrameX's \"1 % low\").",
        "1 % low e 0,1 % low: o tempo de quadro dos percentis 99 e 99,9 em FPS. Média dos piores 1 % / 0,1 %: o FPS médio dos 1 % / 0,1 % de quadros mais lentos (o \"1 % low\" do CapFrameX).");
    public static string FramesStoreFull(int max) => L($"The captures folder already holds {max} captures: delete some before saving more.", $"A pasta de capturas já tem {max} capturas: exclua algumas antes de salvar mais.");
    public static string FramesImportUnreadable(string file) => L($"{file} isn't a PresentMon CSV with at least 10 frames or a saved capture.", $"{file} não é um CSV do PresentMon com pelo menos 10 quadros nem uma captura salva.");
    public static string FramesUnreadable(IReadOnlyList<string> files) => L($"{files.Count} capture file{(files.Count == 1 ? " is" : "s are")} damaged and left out: {string.Join(", ", files.Take(3))}{(files.Count > 3 ? ", …" : "")}.",
        $"{files.Count} {(files.Count == 1 ? "arquivo de captura está danificado e ficou" : "arquivos de captura estão danificados e ficaram")} de fora: {string.Join(", ", files.Take(3))}{(files.Count > 3 ? ", …" : "")}.");
    public static string FramesSaved(string name) => L($"Saved as \"{name}\".", $"Salvo como \"{name}\".");
    public static string FramesDeleted(string name) => L($"\"{name}\" deleted.", $"\"{name}\" excluído.");
    public static string FramesExported(string file) => L($"Exported to {file}.", $"Exportado para {file}.");
    public static string FramesImported(string name) => L($"Imported as \"{name}\".", $"Importado como \"{name}\".");
    public static string FramesLoaded(string name, string program, DateTime date) => L($"{name}: {program}, {date:yyyy-MM-dd HH:mm}.", $"{name}: {program}, {date:dd/MM/yyyy HH:mm}.");
    public static string FramesPicked(int count) => count switch
    {
        0 => L("Tick 2 to 4 captures to compare them.", "Marque de 2 a 4 capturas para compará-las."),
        1 => L("1 ticked: tick 1 to 3 more to compare.", "1 marcada: marque mais 1 a 3 para comparar."),
        > 4 => L($"{count} ticked: a comparison takes up to 4.", $"{count} marcadas: uma comparação aceita até 4."),
        _ => L($"{count} ticked.", $"{count} marcadas."),
    };
}
