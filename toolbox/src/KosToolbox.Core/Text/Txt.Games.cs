namespace KosToolbox.Core.Text;

/// <summary>Texts for the Games page: the library KOS Engine reads from the launchers, and each game's panel (its gamemode settings).</summary>
public static partial class Txt
{
    public static string PageGames => L("Games", "Jogos");
    public static string PageGamesSubtitle => L("Every game your launchers installed, with what gamemode does for each one.", "Todos os jogos que os seus launchers instalaram, com o que o Gamemode faz em cada um.");
    public static string GamesSearch => L("Search games", "Pesquisar jogos");
    public static string GamesSortLastPlayed => L("Last played", "Jogado por último");
    public static string GamesSortName => L("Name", "Nome");
    public static string GamesSortLauncher => "Launcher";
    public static string GamesAdd => L("Add a game…", "Adicionar um jogo…");
    public static string GamesAddTitle => L("A game's program", "O programa de um jogo");
    public static string GamesRefresh => L("Read the launchers again", "Ler os launchers de novo");
    public static string GamesEmpty => L("No games found. KOS reads Steam, Epic, GOG, EA app, Ubisoft Connect and Riot from their own files; add any other game with Add a game.", "Nenhum jogo encontrado. O KOS lê Steam, Epic, GOG, EA app, Ubisoft Connect e Riot pelos arquivos deles; adicione qualquer outro jogo com Adicionar um jogo.");
    public static string GamesNoEngine => L("KOS Engine hasn't listed the games yet: it reads the launchers when it starts. Is it running?", "O KOS Engine ainda não listou os jogos: ele lê os launchers quando inicia. Ele está rodando?");
    public static string GamesNotRead => L("Battle.net and Xbox app games aren't read (their lists aren't in a format KOS can check): add them with Add a game.", "Jogos do Battle.net e do app Xbox não são lidos (as listas deles não estão num formato que o KOS consiga conferir): adicione-os com Adicionar um jogo.");
    public static string GamesHoldUpdatesNote => L("Windows Update (security updates too), Microsoft Store updates and downloads wait while a game is open or gamemode is on, and go on when you finish.", "O Windows Update (as atualizações de segurança também) e as atualizações e downloads da Microsoft Store esperam enquanto um jogo está aberto ou o Gamemode está ligado, e continuam quando você termina.");
    public static string GamesHoldUpdatesOn => L("Updates will wait while you play.", "As atualizações vão esperar enquanto você joga.");
    public static string GamesHoldUpdatesOff => L("Updates may run while you play.", "As atualizações podem rodar enquanto você joga.");
    public static string GamesDownloadCovers => L("Download missing covers from the Steam store", "Baixar da loja Steam as capas que faltam");
    public static string GamesDownloadCoversNote => L(
        "Off by default. Only for games whose launcher keeps no cover and that have no image of your own: KOS Engine sends a Steam game's number, or any other game's name, to store.steampowered.com and shared.cloudflare.steamstatic.com (they also see this PC's IP address). Nothing else is sent; the covers are kept in KOS's folder.",
        "Desligado por padrão. Só para jogos cujo launcher não guarda capa e sem imagem sua: o KOS Engine envia o número de um jogo da Steam, ou o nome de qualquer outro jogo, para store.steampowered.com e shared.cloudflare.steamstatic.com (eles também veem o IP deste PC). Nada mais é enviado; as capas ficam na pasta do KOS.");
    public static string GamesDownloadCoversOn => L("Missing covers will be downloaded from the Steam store.", "As capas que faltam serão baixadas da loja Steam.");
    public static string GamesDownloadCoversOff => L("Covers are no longer downloaded; the launchers' covers and the programs' icons are shown.", "As capas não são mais baixadas; aparecem as capas dos launchers e os ícones dos programas.");

    // the panel
    public static string GamePlay => L("Play", "Jogar");
    public static string GameOpenFolder => L("Open folder", "Abrir pasta");
    public static string GameStorage => L("Storage", "Armazenamento");
    public static string GameCompress => L("Compress folder", "Compactar pasta");
    public static string GameUncompress => L("Uncompress", "Descompactar");
    public static string GameRemoveAdded => L("Remove from the library", "Remover da biblioteca");
    public static string GameAutoTitle => L("Turns gamemode on", "Liga o Gamemode");
    public static string GameAutoHelp => L("Gamemode turns on by itself while this game runs. Off: the game is left out of automatic gamemode.", "O Gamemode liga sozinho enquanto este jogo roda. Desligado: o jogo fica fora do Gamemode automático.");
    public static string GameChooseProgram => L("Choose its program…", "Escolher o programa…");
    public static string GameProfileLabel => L("Governor profile", "Perfil do Governor");
    public static string GameGpuLabel => L("GPU overclock profile", "Perfil de overclock da GPU");
    public static string GameVibranceLabel => L("Digital vibrance", "Vibração digital");
    public static string GameHdrLabel => "HDR";
    public static string GamePollingLabel => L("Polling rate", "Taxa de polling");
    public static string GameLightingLabel => L("Lighting", "Iluminação");
    public static string GameColorLabel => L("Color (hex)", "Cor (hex)");
    public static string GameEqLabel => L("Equalizer", "Equalizador");
    public static string GameFpsLabel => L("FPS limit", "Limite de FPS");
    public static string GameModeLabel => L("Resolution and refresh rate", "Resolução e taxa de atualização");
    public static string GameHdrOn => L("On", "Ligado");
    public static string GameHdrOff => L("Off", "Desligado");
    public static string GameReplayLabel => L("Instant replay", "Replay instantâneo");
    public static string GameReplayAsSet => L("As KOS Governor's replay settings say", "Como no replay do KOS Governor");
    public static string GameReplayOff => L("Off for this game", "Desligado para este jogo");
    public static string GameReplayOn => L("On for this game (also with the replay off)", "Ligado para este jogo (mesmo com o replay desligado)");
    public static string GameHistoryTitle => L("History", "Histórico");
    public static string GameHistoryNone => L("No session recorded yet: the history starts the next time this game turns gamemode on.", "Nenhuma sessão registrada ainda: o histórico começa na próxima vez que este jogo ligar o Gamemode.");

    public static string GameProgramUnknown(string launcher) => L($"KOS doesn't know this game's program yet: it learns it the first time the game runs, or choose it. {launcher}'s files don't name it.", $"O KOS ainda não conhece o programa deste jogo: ele aprende na primeira vez que o jogo roda, ou escolha-o. Os arquivos do {launcher} não o citam.");
    public static string GameProgram(string program) => L($"Program: {program}.exe", $"Programa: {program}.exe");
    public static string GameHelperProgram(string program) => L($"{program}.exe looks like a helper (installer, crash reporter), not the game.", $"{program}.exe parece um auxiliar (instalador, relator de erros), não o jogo.");
    public static string GameLastPlayed(DateTime? utc) => utc is { } t ? L($"Last played {t.ToLocalTime():d}", $"Jogado por último em {t.ToLocalTime():d}") : L("Never played (as far as the launcher knows)", "Nunca jogado (pelo que o launcher sabe)");
    public static string GameCount(int shown, int all) => shown == all ? Count(all, L("game", "jogo")) : L($"{shown} of {Count(all, "game")}", $"{shown} de {Count(all, "jogo")}");
    public static string GamePanelSaved(string name) => L($"{name}: settings saved. They apply the next time it turns gamemode on.", $"{name}: configurações salvas. Valem na próxima vez que ele ligar o Gamemode.");
    public static string GamePanelCleared(string name) => L($"{name}: its own settings removed.", $"{name}: as configurações próprias foram removidas.");
    public static string GameStarted(string name) => L($"{name}: started through its launcher.", $"{name}: iniciado pelo launcher.");
    public static string GameNotStarted(string name, string why) => L($"{name} wasn't started: {why}", $"{name} não foi iniciado: {why}");
    public static string GameAutoOff(string name) => L($"{name} no longer turns gamemode on by itself.", $"{name} não liga mais o Gamemode sozinho.");
    public static string GameAutoOn(string name) => L($"{name} turns gamemode on by itself again.", $"{name} liga o Gamemode sozinho de novo.");
    public static string GameAdded(string name) => L($"{name} added to the library. KOS Engine lists it in a few seconds.", $"{name} adicionado à biblioteca. O KOS Engine o lista em alguns segundos.");
    public static string GameBadNumber(string field) => L($"{field} must be a whole number.", $"{field} deve ser um número inteiro.");
    public static string GameNeedsProgram => L("Save needs the game's program: run the game once, or choose its program.", "Salvar precisa do programa do jogo: rode o jogo uma vez, ou escolha o programa.");

    // why an option is unavailable (shown instead of the control)
    public static string GameVibranceNone => L("Unavailable: NVIDIA's driver doesn't report digital vibrance for the main screen (KOS sets it only through NVIDIA's driver).", "Indisponível: o driver da NVIDIA não informa a vibração digital da tela principal (o KOS só a define pelo driver da NVIDIA).");
    public static string GameHdrNone => L("Unavailable: the main screen can't do HDR (or Windows doesn't report it).", "Indisponível: a tela principal não tem HDR (ou o Windows não o informa).");
    public static string GameGpuNoCard => L("Unavailable: GPU profiles are for NVIDIA cards, and none was found.", "Indisponível: perfis de GPU são para placas NVIDIA, e nenhuma foi encontrada.");
    public static string GameGpuNoProfile => L("There is no GPU profile \"{0}\".", "Não existe perfil de GPU \"{0}\".");
    public static string GameGpuNoProfiles => L("No GPU profile saved yet: make one on GPU › Overclock.", "Nenhum perfil de GPU salvo ainda: crie um em GPU › Overclock.");

    // history (item 3)
    public static string GameHistoryLine(DateTime start, int minutes, double? fps, double? low, int? cpuTemp, int? gpuTemp) =>
        $"{start.ToLocalTime():g} · {minutes} min" + (fps is { } f ? $" · {f:0} FPS" : "") + (low is { } l ? $" · 1 % low {l:0}" : "")
        + (cpuTemp is { } c ? $" · CPU {c} °C" : "") + (gpuTemp is { } g ? $" · GPU {g} °C" : "");
    public static string GameHistoryChange(string what, string from, string to) => L($"{what} changed: {from} → {to}", $"{what} mudou: {from} → {to}");
    public static string GameHistoryDrop(string what, string version, double before, double after) => L($"Average FPS fell from {before:0} to {after:0} after {what} {version}.", $"O FPS médio caiu de {before:0} para {after:0} depois de {what} {version}.");
    public static string GameHistoryDriver => L("GPU driver", "Driver da GPU");
    public static string GameHistoryWindows => L("Windows build", "Build do Windows");
    public static string GameHistoryFpsNote => L("FPS and 1 % low come from RTSS while it measured the game; sessions without RTSS show none.", "O FPS e o 1 % low vêm do RTSS enquanto ele mediu o jogo; sessões sem RTSS não mostram nada.");
}
