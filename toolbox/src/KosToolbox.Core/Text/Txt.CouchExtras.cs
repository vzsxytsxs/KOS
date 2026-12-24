namespace KosToolbox.Core.Text;

/// <summary>Texts of couch mode's extras (phase 26d) that the engine says: TV mode's notice when it couldn't put everything back.</summary>
public static partial class Txt
{
    public static string CouchTvTitle => L("TV mode", "Modo TV");
    /// <summary>What TV mode left as it is when couch mode closed: someone changed it meanwhile, or Windows refused.</summary>
    public static string CouchTvMissed(string what) => L($"Not put back as it was before TV mode, because it was changed meanwhile or Windows refused: {what}.", $"Não voltou ao que era antes do Modo TV, porque mudou nesse meio-tempo ou o Windows recusou: {what}.");
    public static string CouchTvScreen => L("the screens", "as telas");
    public static string CouchTvSound => L("the sound output", "a saída de som");
}
