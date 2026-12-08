namespace KosToolbox.Core.Text;

/// <summary>Texts for Games › Every game and each game's own page (Phase 17): the tabs, the inherit pattern and the summary lines elsewhere.</summary>
public static partial class Txt
{
    public static string EveryGame => L("Every game", "Todos os jogos");
    public static string EveryGameSubtitle => L("What gamemode changes when it turns on, for any game, and puts back when it turns off. A game's own page can differ.",
        "O que o Gamemode muda quando liga, em qualquer jogo, e devolve quando desliga. A página de um jogo pode ser diferente.");
    public static string EveryGameRow(string summary) => L($"What gamemode changes for any game: {summary}", $"O que o Gamemode muda em qualquer jogo: {summary}");
    public static string EveryGameNothing => L("nothing yet", "nada ainda");
    public static string EveryGameEdit => L("Edit", "Editar");
    public static string EveryGameSaved => L("Every game: saved. It applies the next time gamemode turns on.", "Todos os jogos: salvo. Vale na próxima vez que o Gamemode ligar.");
    public static string GamesBack => L("Games", "Jogos");
    public static string GamesBackTip => L("Back to the games", "Voltar aos jogos");

    // the inherit pattern
    public static string DontChange => L("Don't change", "Não mudar");
    public static string FieldDefault => L("Default", "Padrão");
    public static string FieldThisGame => L("This game", "Este jogo");
    public static string FieldBackToDefault => L("Back to Every game's value", "Voltar ao valor de Todos os jogos");
    public static string GameLegend => L("Grey with \"Default\" = the same as Every game · \"This game\" = only here · ↺ back to the default",
        "Cinza com \"Padrão\" = igual a Todos os jogos · \"Este jogo\" = só aqui · ↺ volta ao padrão");
    public static string GamePutAllBack => L("Put everything back to default", "Voltar tudo ao padrão");
    public static string GameOwnCount(int n) => L($"{n} own", n == 1 ? "1 próprio" : $"{n} próprios");
    public static string GameOwnCountTip(int n) => L(n == 1 ? "1 setting of its own" : $"{n} settings of its own", n == 1 ? "1 configuração própria" : $"{n} configurações próprias");
    public static string GameNumberRange(string field, int min, int max) => L($"{field} must be {min}–{max}.", $"{field} precisa ser de {min}–{max}.");

    public static string GameFilesTitle => L("Files and program", "Arquivos e programa");

    // tabs
    public static string TabOverview => L("Overview", "Visão geral");
    public static string TabPerformance => L("Performance", "Desempenho");
    public static string TabDisplay => L("Display", "Tela");
    public static string TabPeripherals => L("Peripherals", "Periféricos");
    public static string TabAudio => L("Audio", "Áudio");
    public static string TabOwnTip(int n) => GameOwnCountTip(n);

    // performance
    public static string EveryGpuOn => L("GPU profile when gamemode turns on", "Perfil de GPU quando o Gamemode liga");
    public static string EveryGpuOff => L("GPU profile when gamemode turns off", "Perfil de GPU quando o Gamemode desliga");
    public static string GameFpsDefault(int fps) => fps > 0 ? L($"The profile's limit ({fps} FPS)", $"O limite do perfil ({fps} FPS)") : L("The profile's limit (none)", "O limite do perfil (nenhum)");
    public static string PerfFooter => L("Process rules, cores, timer and power plan belong to the Governor profile.", "Regras de processo, núcleos, timer e plano de energia ficam no perfil do Governor.");
    public static string OpenGovernor => L("Open KOS Governor", "Abrir o KOS Governor");
    public static string RtssNotRunning => L("RivaTuner isn't running, so the limit doesn't apply.", "O RivaTuner não está rodando, então o limite não vale.");
    public static string RtssStart => L("Start RivaTuner", "Iniciar o RivaTuner");
    public static string RtssNotInstalled => L("RivaTuner isn't installed, so the limit doesn't apply. KOS never installs it.", "O RivaTuner não está instalado, então o limite não vale. O KOS nunca o instala.");
    public static string RtssStarted => L("RivaTuner started.", "RivaTuner iniciado.");
    public static string RtssNotStarted(string why) => L($"RivaTuner wasn't started: {why}", $"O RivaTuner não foi iniciado: {why}");

    // display
    public static string DisplayModesNone => L("Unavailable: Windows listed no modes for the main screen.", "Indisponível: o Windows não listou modos para a tela principal.");

    // peripherals
    public static string PeriDeviceOff(string kind) => L($"{kind} · not connected, its settings are kept", $"{kind} · não conectado, as configurações ficam guardadas");
    public static string PeriKindMouse => L("Mouse", "Mouse");
    public static string PeriKindKeyboard => L("Keyboard", "Teclado");
    public static string PeriKindDock => L("Dock", "Dock");
    public static string PeriKindOther => L("Device", "Dispositivo");
    public static string PeriNoneForGamemode => L("No connected device has settings gamemode can change (DPI, polling rate or lighting).",
        "Nenhum dispositivo conectado tem configurações que o Gamemode pode mudar (DPI, taxa de polling ou iluminação).");
    public static string PeriDockRing => L("Ring", "Anel");
    public static string PeriRingBattery => L("Mouse battery level", "Nível da bateria do mouse");
    public static string PeriRingOwn => L("Its own light", "A própria luz");
    public static string GameDpiField => "DPI";

    // audio
    public static string AudioPlayback => L("Playback", "Reprodução");
    public static string AudioEveryOutput => L("Every output device with the equalizer on", "Todo dispositivo de saída com o equalizador ligado");
    public static string AudioEveryOutputNote => L("A game has one equalizer profile for every output device (a device's own profile by that name, else the built-in preset).",
        "Um jogo tem um perfil de equalizador para todos os dispositivos de saída (o perfil do dispositivo com esse nome, senão a predefinição).");
    public static string EqEachDevice => L("Each device's gamemode profile", "O perfil de Gamemode de cada dispositivo");
    public static string EqNoDevices => L("The equalizer isn't on for any output device yet.", "O equalizador ainda não está ligado em nenhum dispositivo de saída.");
    public static string EqProfileField => L("Equalizer profile", "Perfil do equalizador");

    // summary lines on the GPU and Peripherals pages and the equalizer
    public static string InGamemode(string what) => L($"In gamemode: {what}", $"No Gamemode: {what}");
    public static string InGamemodeGpu(string on, string off) => L($"{on} when it turns on · {off} when it turns off", $"{on} quando liga · {off} quando desliga");
    public static string ChangeInGames => L("Change in Games › Every game", "Mudar em Jogos › Todos os jogos");
    public static string InGamemodeNothing => L("nothing", "nada");
}
