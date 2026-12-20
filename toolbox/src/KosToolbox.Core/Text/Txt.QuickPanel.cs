namespace KosToolbox.Core.Text;

/// <summary>Texts of KOS Engine's quick panel (governor/src/KosGovernor.Core/Panel): its rows, values, notices and the full-screen refusal.</summary>
public static partial class Txt
{
    public static string PanelHeader => "KOS";
    public static string PanelEscHint => "Esc";
    public static string PanelGamemodeOnTitle => L("Gamemode on", "Gamemode ligado");
    public static string PanelNoticeTitle => L("Quick panel", "Painel rápido");
    public static string PanelGamemode => "Gamemode";
    public static string PanelProfile => L("Profile", "Perfil");
    public static string PanelFpsLimit => L("FPS limit", "Limite de FPS");
    public static string PanelVolume => "Volume";
    public static string PanelOutput => L("Output", "Saída");
    public static string PanelSaveClip => L("Save clip", "Salvar clipe");
    public static string PanelScreenshot => L("Screenshot", "Captura de tela");
    public static string PanelGpuProfile => L("GPU profile", "Perfil GPU");
    public static string PanelOn => L("On", "Ligado");
    public static string PanelOff => L("Off", "Desligado");
    public static string PanelNone => "—";
    public static string PanelMuted => L("Muted", "Mudo");
    public static string PanelNoRtss => L("RTSS isn't installed", "O RTSS não está instalado");
    public static string PanelGpuNone => L("None chosen", "Nenhum escolhido");
    public static string PanelGpuBefore => L("As before gamemode", "Como antes do Gamemode");
    public static string PanelNoReadings => L("No readings", "Sem leituras");
    public static string PanelFpsHeld => L("Held off (anti-cheat mode)", "Suspenso (modo anticheat)");
    public static string PanelScreenshotSaved => L("Screenshot saved", "Captura de tela salva");
    public static string PanelScreenshotFailed => L("Screenshot failed", "A captura de tela falhou");
    public static string PanelSeeLog => L("See the engine's log.", "Veja o log do Engine.");
    public static string PanelNoReplay => L("Instant replay isn't running in this engine.", "O replay instantâneo não está rodando neste Engine.");
    public static string PanelDeckGone => L("That Stream Deck button is gone (KOS Toolbox › Settings › Phone).", "Esse botão do Stream Deck não existe mais (KOS Toolbox › Configurações › Celular).");
    public static string PanelSoundGone => L("That program or output isn't playing any more.", "Esse programa ou saída não está mais tocando.");
    // The full-screen panel's three blocks and the key hints at its foot (the key names themselves are the keyboard's)
    public static string PanelBlockGame => L("Game", "Jogo");
    public static string PanelBlockSound => L("Sound", "Som");
    public static string PanelBlockCapture => L("Capture", "Captura");
    public static string PanelKeyNextBlock => L("next block", "próximo bloco");
    public static string PanelKeyMove => L("move", "mover");
    public static string PanelKeyChange => L("change", "mudar");
    public static string PanelKeyPress => L("press", "apertar");
    public static string PanelKeyClose => L("close", "fechar");
    // The hints when the controller opened it (couch mode's hold of the logo button): what A does on the selected row (a slider or a
    // choice is taken, adjusted with Left and Right, and let go), B, Y on a slider, the shoulder buttons, the logo button
    public static string PanelPadDo => L("Do", "Fazer");
    public static string PanelPadChange => L("Change", "Mudar");
    public static string PanelPadAdjust => L("Adjust", "Ajustar");
    public static string PanelPadDone => L("Done", "Pronto");
    public static string PanelPadBack => L("Back", "Voltar");
    public static string PanelPadMute => L("Mute", "Mudo");
    public static string PanelPadBlocks => L("Blocks", "Blocos");
    public static string PanelPadClose => L("Close", "Fechar");
    public static string PanelPadCloseOverlay => L("Close the overlay", "Fechar o overlay");
    public static string PanelSoundRefused => L("Windows refused the sound change (see the engine's log).", "O Windows recusou a mudança de som (veja o log do Engine).");

    public static string PanelFps(int fps) => $"{fps} FPS";
    public static string PanelGameFps(int fps) => L($"{fps} FPS (this game's own)", $"{fps} FPS (o do próprio jogo)");
    public static string PanelPercent(int level) => $"{level} %";
    public static string PanelDeckFailed(string button, string error) => L($"The button \"{button}\" didn't work ({error}).", $"O botão \"{button}\" não funcionou ({error}).");
    public static string PanelFailed(string message) => L($"That didn't work: {message}", $"Não funcionou: {message}");

    /// <summary>Why the panel didn't open over a game in exclusive full screen, and what to do (<paramref name="game"/> empty: unknown).</summary>
    public static string PanelExclusiveFullScreen(string game, bool fullscreenOptimizationsOff)
    {
        var name = game.Length == 0 ? L("The game in front", "O jogo em primeiro plano") : game;
        return fullscreenOptimizationsOff
            ? L($"{name} runs in exclusive full screen because fullscreen optimizations are off for it (KOS's per-game setting), so the panel can't open over it without taking it out of full screen. To use the panel, untick \"Fullscreen opt. off\" for it in KOS Governor › Gamemode › Windows settings and restart the game, or play it borderless.",
                $"{name} roda em tela cheia exclusiva porque as otimizações de tela cheia estão desligadas para ele (ajuste por jogo do KOS), então o painel não pode abrir sobre ele sem tirá-lo da tela cheia. Para usar o painel, desmarque \"Sem otim. tela cheia\" para ele em KOS Governor › Gamemode › Configurações do Windows e reinicie o jogo, ou jogue sem bordas.")
            : L($"{name} runs in exclusive full screen, so the panel can't open over it without taking it out of full screen. Play it borderless or windowed (its own video settings) to use the panel.",
                $"{name} roda em tela cheia exclusiva, então o painel não pode abrir sobre ele sem tirá-lo da tela cheia. Jogue sem bordas ou em janela (nas configurações de vídeo do próprio jogo) para usar o painel.");
    }
}
