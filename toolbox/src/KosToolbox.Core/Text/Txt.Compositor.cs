namespace KosToolbox.Core.Text;

/// <summary>Texts of the desktop compositor (phase 19) that have no page of their own yet: why its restart is refused or failed, and the thread director's note.</summary>
public static partial class Txt
{
    public static string CompositorNoReading => L("No recent reading of the compositor.", "Sem leitura recente do compositor.");
    public static string CompositorOffInGamemode => L("Off while gamemode is on: restarting the compositor can take a game out of full screen.", "Desligado enquanto o gamemode está ligado: reiniciar o compositor pode tirar um jogo da tela cheia.");
    public static string CompositorNotFound => L("This session's dwm.exe wasn't found.", "O dwm.exe desta sessão não foi encontrado.");
    public static string CompositorChanged => L("The process changed before it could be restarted.", "O processo mudou antes de poder ser reiniciado.");
    public static string CompositorNotBack => L("Windows didn't start the compositor again within 20 s.", "O Windows não iniciou o compositor de novo em 20 s.");
    public static string EngDirCompositor(string cpus) => L($"Desktop compositor on CPU {cpus}", $"Compositor da área de trabalho na CPU {cpus}");
}
