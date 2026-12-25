namespace KosToolbox.Core.Text;

/// <summary>Texts for Games › Every game and each game's own page (Phase 17): the tabs, the inherit pattern and the summary lines elsewhere.</summary>
public static partial class Txt
{
    // ---------- a game's NVIDIA low latency mode (the game's page, Performance) ----------
    public static string GameLowLatencyLabel => L("NVIDIA low latency", "Baixa latência da NVIDIA");
    public static string GameLowLatencyDefault => L("Default", "Padrão");
    public static string GameLowLatencyOn => L("On", "Ligado");
    public static string GameLowLatencyNote(string program, bool ultra) => L($"NVIDIA low latency is for DirectX 9 and 11 games; in DirectX 12 and Vulkan the game decides. Set in the driver for every program named {program} and any others in the same NVIDIA profile, with gamemode on or off, from the next time it opens. Default puts back what was there.{(ultra ? "" : " This driver doesn't take Ultra from KOS: look for it in NVIDIA's own Control Panel.")}", $"A baixa latência da NVIDIA é para jogos DirectX 9 e 11; em DirectX 12 e Vulkan quem decide é o jogo. Fica no driver para todo programa chamado {program} e os outros do mesmo perfil da NVIDIA, com o Gamemode ligado ou não, a partir da próxima vez que ele abrir. Padrão devolve o que havia antes.{(ultra ? "" : " Este driver não aceita o Ultra vindo do KOS: procure no Painel de Controle da própria NVIDIA.")}");
    public static string GameLowLatencyNotKept => L("The NVIDIA driver didn't keep the low latency setting.", "O driver da NVIDIA não manteve o ajuste de baixa latência.");
    public static string GameLowLatencyJournal(string path) => L($"KOS can't read {path}, where it keeps what the NVIDIA driver had before, so nothing was changed. If it is damaged, delete it to start over.", $"O KOS não consegue ler {path}, onde guarda o que o driver da NVIDIA tinha antes, então nada mudou. Se estiver danificado, apague para começar de novo.");
    public static string GameLowLatencyPanel => L("Ultra was set in NVIDIA's own Control Panel, and this driver doesn't let KOS change it. Change it there.", "O Ultra foi ligado no Painel de Controle da própria NVIDIA, e este driver não deixa o KOS mudar. Mude por lá.");
    public static string GameLowLatencyRefused => L("The NVIDIA driver refused the low latency setting.", "O driver da NVIDIA recusou o ajuste de baixa latência.");
    public static string EveryGame => L("Every game", "Todos os jogos");
    public static string EveryGameSubtitle => L("What gamemode changes when it turns on, for any game, and puts back when it turns off. A game's own page can differ.",
        "O que o Gamemode muda quando liga, em qualquer jogo, e devolve quando desliga. A página de um jogo pode ser diferente.");
    public static string EveryGameRow(string summary) => L($"What gamemode changes for any game: {summary}", $"O que o Gamemode muda em qualquer jogo: {summary}");
    public static string EveryGameNothing => L("nothing yet", "nada ainda");
    public static string FieldsSet(int set, int of) => L($"{set} of {of} set", $"{set} de {of} definidos");
    public static string EveryGameSaved => L("Every game: saved. It applies the next time gamemode turns on.", "Todos os jogos: salvo. Vale na próxima vez que o Gamemode ligar.");
    public static string GamesBack => L("‹ Games", "‹ Jogos");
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

    // a game's own image (Overview)
    public static string GameChooseImage => L("Choose image…", "Escolher imagem…");
    public static string GameChooseImageTip => L("A PNG, JPEG, BMP or GIF from this PC, up to 20 MB; KOS keeps a reduced copy in its data folder", "Um PNG, JPEG, BMP ou GIF deste PC, até 20 MB; o KOS guarda uma cópia reduzida na pasta de dados dele");
    public static string GameRemoveImage => L("Use the default cover", "Usar a capa padrão");
    public static string GameImageFilter => L("Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif", "Imagens (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif");
    public static string GameImageTooBig(int mb) => L($"the file is over {mb} MB.", $"o arquivo tem mais de {mb} MB.");
    public static string GameImageTooManyPixels(int millions) => L($"the image has over {millions} million pixels.", $"a imagem tem mais de {millions} milhões de pixels.");
    public static string GameImageNotAsAdmin => L("KOS Toolbox runs as administrator; open it normally to change a game's image (it is kept in your own folder).", "O KOS Toolbox está rodando como administrador; abra-o normalmente para mudar a imagem de um jogo (ela fica na sua própria pasta).");
    public static string GameImageNotImage => L("it isn't a PNG, JPEG, BMP or GIF image KOS can read.", "não é uma imagem PNG, JPEG, BMP ou GIF que o KOS consiga ler.");
    public static string GameImageNotSaved(string why) => L($"Image not used: {why}", $"Imagem não usada: {why}");
    public static string GameImageSet(string game) => L($"{game}: image saved.", $"{game}: imagem salva.");
    public static string GameImageRemoved(string game) => L($"{game}: image removed; the launcher's cover or the program's icon is shown again.", $"{game}: imagem removida; a capa do launcher ou o ícone do programa volta a aparecer.");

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
