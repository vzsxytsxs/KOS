namespace KosToolbox.Core.Text;

/// <summary>What KOS Engine shows (tray menu, notices, popups, status window, quick panel, screenshot overlay) and the texts KosGovernor.Core returns to the Governor UI.
/// KOS Engine calls <see cref="UiLanguage.Reload"/> before it builds a menu, a window or a notice, so these follow a language changed while it runs.</summary>
public static partial class Txt
{
    // ---------- tray: menu, tooltip, notices ----------
    public static string EngMenuStatus => L("Status", "Estado");
    public static string EngMenuOpen(string app) => L($"Open {app}", $"Abrir o {app}");
    public static string EngMenuKillswitch(string hotkey) => L($"Killswitch (cut the internet)\t{hotkey}", $"Bloqueio total (cortar a internet)\t{hotkey}");
    public static string EngMenuExit => L("Exit", "Sair");
    public static string EngTooltipMode(bool on, string? game) => !on ? L("off", "desligado") : game is null ? L("on", "ligado") : L($"on ({game})", $"ligado ({game})");
    public static string EngSessionTitle => L("Gamemode session", "Sessão do Gamemode");
    public static string EngSessionText(string summary) => L($"{summary}. Report on the toolbox's Stability page.", $"{summary}. Relatório na página Estabilidade do Toolbox.");
    public static string EngTaskbarStyle => L("Taskbar style", "Barra de tarefas"); // fits the status window's task column
    public static string EngBatteryTip(string name, int percent, bool charging) => charging ? L($"{name} · {percent} %, charging", $"{name} · {percent} %, carregando") : $"{name} · {percent} %";
    public static string EngHotkeyBusyTitle(string hotkey) => L($"{hotkey} doesn't work", $"{hotkey} não funciona");
    public static string EngGamemodeHotkeyBusy => L("Another program uses it, so the gamemode hotkey does nothing. Choose another in KOS Governor.",
        "Outro programa usa esse atalho, então o atalho do Gamemode não faz nada. Escolha outro no KOS Governor.");
    public static string EngKillswitchHotkeyBusy => L("Another program uses it, so the killswitch hotkey does nothing. Choose another in KOS Governor.",
        "Outro programa usa esse atalho, então o atalho do bloqueio total não faz nada. Escolha outro no KOS Governor.");
    public static string EngKillswitch => L("Killswitch", "Bloqueio total");
    public static string EngKillswitchOffTitle => L("Killswitch off", "Bloqueio total desligado");
    public static string EngNetworkBack => L("The network is back.", "A rede voltou.");
    public static string EngKillswitchFailed(string error) => L($"The network couldn't be cut: {error}", $"Não foi possível cortar a rede: {error}");
    public static string EngKillswitchOnTitle => L("Killswitch on", "Bloqueio total ligado");
    public static string EngKillswitchOn(bool lan, string hotkey) => lan
        ? L($"Every connection is cut, the local network too. {hotkey} brings it back.", $"Todas as conexões estão cortadas, a rede local também. {hotkey} traz de volta.")
        : L($"The internet is cut; the local network still works. {hotkey} brings it back.", $"A internet está cortada; a rede local continua funcionando. {hotkey} traz de volta.");
    public static string EngKillswitchIconTip(bool lan, string hotkey) => lan
        ? L($"Killswitch on: every connection is cut · {hotkey}", $"Bloqueio total ligado: todas as conexões cortadas · {hotkey}")
        : L($"Killswitch on: the internet is cut · {hotkey}", $"Bloqueio total ligado: internet cortada · {hotkey}");
    public static string EngKillswitchTipLine => L("Killswitch on: the network is cut\n", "Bloqueio total ligado: rede cortada\n");

    // ---------- gamemode notice (Engine) ----------
    public static string EngGamemodeOnText(string profile, string? automatic) => automatic is null
        ? L($"Profile: {profile}.", $"Perfil: {profile}.")
        : L($"Profile: {profile}. Turned on automatically: {automatic}.", $"Perfil: {profile}. Ligado automaticamente: {automatic}.");
    public static string EngAutoStarted(string label, string game, string? profile) => profile is null
        ? L($"{label} ({game}) started", $"{label} ({game}) foi aberto")
        : L($"{label} ({game}) started, with its own settings (profile \"{profile}\")", $"{label} ({game}) foi aberto, com as próprias configurações (perfil \"{profile}\")");

    // ---------- KosEngine.exe --firewall-off ----------
    public static string EngFirewallOffDone(int removed, string windows) => removed == 1
        ? L($"KOS Firewall is off: {removed} filter removed. {windows}", $"KOS Firewall desligado: {removed} filtro removido. {windows}")
        : L($"KOS Firewall is off: {removed} filters removed. {windows}", $"KOS Firewall desligado: {removed} filtros removidos. {windows}");
    public static string EngFirewallOffFailed(string error) => L($"KOS Firewall couldn't be turned off: {error}", $"Não foi possível desligar o KOS Firewall: {error}");
    public static string EngWinFirewallServiceOff => L("The Windows Firewall service isn't running: this PC has no firewall now.", "O serviço do Firewall do Windows não está em execução: este PC está sem firewall agora.");
    public static string EngWinFirewallOn => L("Windows Firewall is on.", "O Firewall do Windows está ligado.");
    public static string EngWinFirewallOffFor(string networks) => L($"Windows Firewall is off for {networks} networks: there is no firewall on them. Turn it on in Windows Security or on the toolbox's Firewall page.",
        $"O Firewall do Windows está desligado nas redes {networks}: elas estão sem firewall. Ligue-o na Segurança do Windows ou na página Firewall do Toolbox.");
    public static string EngWinFirewallUnreadable(string error) => L($"Windows Firewall's state couldn't be read: {error}", $"Não foi possível ler o estado do Firewall do Windows: {error}");

    // ---------- status window (EngineStatus, StatusWindow) ----------
    public static string EngStProcessRules => L("Process rules", "Regras de processos");
    public static string EngStRules(int rules, string profile) => rules == 1 ? L($"{rules} rule · {profile}", $"{rules} regra · {profile}") : L($"{rules} rules · {profile}", $"{rules} regras · {profile}");
    public static string EngStGamemodeAutoOff => L("Off · turns on when a game starts", "Desligado · liga quando um jogo abre");
    public static string EngStGamemodeGame(string game, string? profile) => profile is null
        ? L($"On · {game}", $"Ligado · {game}") : L($"On · {game} · its profile {profile}", $"Ligado · {game} · perfil próprio {profile}");
    public static string EngStGamemodeByHand => L("On · turned on by hand", "Ligado · ligado manualmente");
    public static string EngStFanCurve => L("GPU fan curve", "Ventoinha da GPU"); // the status window's task column: as long as the English
    public static string EngStGpuProfile => L("GPU gamemode profile", "GPU no Gamemode");
    public static string EngStApplied => L("Applied", "Aplicado");
    public static string EngStWaitingGamemode => L("Waiting for gamemode", "Esperando o Gamemode");
    public static string EngStNoneChosen => L("None chosen", "Nenhum escolhido");
    public static string EngStTimer => L("Timer resolution", "Resolução do timer");
    public static string EngStTimerHeld(string ms) => L($"{ms} ms held", $"{ms} ms mantido");
    public static string EngStRtss => L("RTSS overlay", "Overlay do RTSS");
    public static string EngStShowing => L("Showing", "Visível");
    public static string EngStKillswitchLan => L("On · every connection cut, local network too", "Ligado · todas as conexões cortadas, a rede local também");
    public static string EngStKillswitchInternet => L("On · the internet is cut", "Ligado · internet cortada");
    public static string EngStNoPhone => L("On · no phone connected", "Ligado · nenhum celular conectado");
    public static string EngStPhones(int phones) => phones == 1 ? L($"On · {phones} phone connected", $"Ligado · {phones} celular conectado") : L($"On · {phones} phones connected", $"Ligado · {phones} celulares conectados");
    public static string EngStLibrary => L("Game library", "Biblioteca de jogos");
    public static string EngStNoGames => L("No games found", "Nenhum jogo encontrado");
    public static string EngStGames(int games) => games == 1
        ? L($"{games} game · read again when a launcher's files change", $"{games} jogo · relida quando um launcher muda") // the status window's column
        : L($"{games} games · read again when a launcher's files change", $"{games} jogos · relida quando um launcher muda");
    public static string EngStReplayOwnProcess => L(" · its own process, KosReplay.exe", " · processo próprio, KosReplay.exe");
    public static string EngStPanelOn => L("On · its window waits hidden until its key", "Ligado · a janela espera oculta até o atalho");
    public static string EngStTray => L("Tray and this window", "Bandeja e esta janela");
    public static string EngStOpen => L("Open", "Aberta");
    public static string EngStElse => L("Everything else", "Todo o resto");
    public static string EngStRuntime => L("Runtime and idle threads", "Runtime e threads ociosas");
    public static string EngStFirewallNoFilters => L("On, but no filters in place: open KOS Firewall", "Ligado, mas sem filtros: abra o KOS Firewall");
    public static string EngStFirewall(int filters, int blocked, bool popups) => popups
        ? L($"{filters} filters · {blocked} blocked", $"{filters} filtros · {blocked} {Blocked(blocked)}")
        : L($"{filters} filters · {blocked} blocked · no popups", $"{filters} filtros · {blocked} {Blocked(blocked)} · sem pop-ups");
    static string Blocked(int connections) => connections == 1 ? "bloqueada" : "bloqueadas"; // connections (feminine), one or several
    public static string EngStDevices(int devices) => devices == 1 ? L($"{devices} device", $"{devices} dispositivo") : L($"{devices} devices", $"{devices} dispositivos");
    public static string EngStEqBypassed => L(" · switched off: flat", " · desligado: plano");
    public static string EngStEqNoProfile => L(" · no gamemode profile", " · sem perfil do Gamemode");
    public static string EngStEqPlaying => L(" · gamemode profile playing", " · perfil do Gamemode tocando");
    public static string EngStEqWaiting => L(" · gamemode profile waiting", " · perfil do Gamemode esperando");
    public static string EngStBatteries(int batteries) => batteries == 1 ? L($"{batteries} battery", $"{batteries} bateria") : L($"{batteries} batteries", $"{batteries} baterias");
    public static string EngStPeripheralProfile(bool applied, int devices) => applied
        ? L($"gamemode profile applied ({EngStDevices(devices)})", $"perfil do Gamemode aplicado ({EngStDevices(devices)})")
        : L($"gamemode profile waiting ({EngStDevices(devices)})", $"perfil do Gamemode esperando ({EngStDevices(devices)})");
    public static string EngStNothing => L("Nothing to do", "Nada a fazer");
    public static string EngStTotals(string cpu, string memory) => L($"CPU {cpu}  ·  Memory {memory}", $"CPU {cpu}  ·  Memória {memory}");
    public static string EngStColTask => L("TASK", "TAREFA");
    public static string EngStColStatus => L("STATUS", "ESTADO");
    public static string EngStColMemory => L("MEMORY", "MEMÓRIA");
    public static string EngStFooter => L("CPU is the share of all processors, measured only while this window is open. Memory per task is an estimate (≈): what the task took when it started plus what it has taken since.",
        "CPU é a parcela de todos os processadores, medida só enquanto esta janela está aberta. A memória por tarefa é uma estimativa (≈): o que a tarefa pegou ao iniciar mais o que pegou desde então.");

    // ---------- quick panel and hotkeys of the engine's own threads ----------
    public static string EngPanelNoWindow => L("Unavailable (its window couldn't be made)", "Indisponível (não foi possível criar a janela)");
    public static string EngPanelKeyTaken => L("On, but another program has its key", "Ligado, mas outro programa usa o atalho");
    public static string EngPanelSettingsMissing => L("The quick panel settings are missing.", "Faltam as configurações do painel rápido.");
    public static string EngPanelPartsWrong => L("The quick panel's parts must be from its list, each once.", "As partes do painel rápido precisam ser da lista dele, cada uma uma vez.");
    public static string EngKeyBusyTitle => L("Hotkey doesn't work", "O atalho não funciona");
    /// <summary><paramref name="key"/>: an EngKey* name ("the {key} key"; in Portuguese the name carries its "do"/"de").</summary>
    public static string EngKeyBusy(string key) => L($"Another program uses it, so the {key} key does nothing. Choose another in KOS Governor.",
        $"Outro programa usa esse atalho, então o atalho {key} não faz nada. Escolha outro no KOS Governor.");
    public static string EngKeyGamemode => L("gamemode", "do Gamemode");
    public static string EngKeyKillswitch => L("killswitch", "do bloqueio total");
    public static string EngKeyShotRegion => L("region screenshot", "da captura de região");
    public static string EngKeyShotFull => L("full-screen screenshot", "da captura de tela inteira");
    public static string EngKeyQuickPanel => L("quick panel", "do painel rápido");
    public static string EngKeySaveClip => L("save clip", "de salvar clipe");
    public static string EngKeyReplayToggle => L("replay on/off", "de ligar/desligar o replay");
    /// <summary>"The {key} hotkey is missing." (<paramref name="problem"/> from EngHk*).</summary>
    public static string EngHotkeyProblem(string key, string problem) => L($"The {key} hotkey {problem}", $"O atalho {key} {problem}");
    public static string EngHkMissing => L("is missing.", "está faltando.");
    public static string EngHkInvalid => L("isn't valid.", "não é válido.");
    public static string EngHkNeedsModifier => L("needs Ctrl, Alt, Shift or Win (only Print Screen works alone).", "precisa de Ctrl, Alt, Shift ou Win (só o Print Screen funciona sozinho).");
    public static string EngHotkeysSame(string key, string other) => L($"The {key} hotkey is the same as the {other} hotkey.", $"O atalho {key} é o mesmo que o atalho {other}.");

    // ---------- screenshots ----------
    public static string EngShotSettingsMissing => L("The screenshot settings are missing.", "Faltam as configurações de captura de tela.");
    public static string EngShotKeysSame => L("The two screenshot hotkeys are the same.", "Os dois atalhos de captura de tela são iguais.");
    public static string EngShotKeySameAs(string other) => L($"A screenshot hotkey is the same as the {other} hotkey.", $"Um atalho de captura de tela é o mesmo que o atalho {other}.");
    public static string EngShotFormat => L("The screenshot format must be png or bmp.", "O formato da captura de tela precisa ser png ou bmp.");
    public static string EngShotFolder => L("The screenshot folder must be a full local path, like D:\\Screenshots.", "A pasta de capturas precisa ser um caminho local completo, como D:\\Screenshots.");
    public static string EngShotKeyBusyTitle => L("Screenshot hotkey doesn't work", "O atalho de captura não funciona");
    public static string EngShotFailed => L("Screenshot failed", "Falha na captura de tela");
    public static string EngShotNotCopied => L("Not copied", "Não copiado");
    public static string EngShotNoMemory => L("Not enough memory for the image.", "Memória insuficiente para a imagem.");
    public static string EngShotClipboardBusy => L("Another program has the clipboard open. Try again.", "Outro programa está com a área de transferência aberta. Tente de novo.");
    public static string EngShotClipboardRefused => L("Windows didn't take the image.", "O Windows não aceitou a imagem.");
    public static string EngShotNotSaved => L("Screenshot not saved", "Captura de tela não salva");
    public static string EngShotNoFileName => L("No free file name in the screenshot folder.", "Não há nome de arquivo livre na pasta de capturas.");
    public static string EngShotHint => L("Drag to select · click for the whole screen · Esc to close", "Arraste para selecionar · clique para a tela inteira · Esc para fechar");
    public static string EngShotPen => L("Pen", "Caneta");
    public static string EngShotLine => L("Line", "Linha");
    public static string EngShotArrow => L("Arrow", "Seta");
    public static string EngShotRectangle => L("Rectangle", "Retângulo");
    public static string EngShotMarker => L("Marker", "Marca-texto");
    public static string EngShotText => L("Text", "Texto");
    public static string EngShotColor => L("Color", "Cor");
    public static string EngShotUndo => L("Undo (Ctrl+Z)", "Desfazer (Ctrl+Z)");
    public static string EngShotCopy => L("Copy (Ctrl+C)", "Copiar (Ctrl+C)");
    public static string EngShotCopyText => L("Copy text (Ctrl+Shift+C)", "Copiar texto (Ctrl+Shift+C)");
    public static string EngShotReading => L("Reading the text… Esc cancels", "Lendo o texto… Esc cancela");
    public static string EngShotTextCopied => L("Text copied", "Texto copiado");
    public static string EngShotTextNotCopied => L("Text not copied", "Texto não copiado");
    public static string EngShotNoText => L("No text was found in this area.", "Nenhum texto foi encontrado nesta área.");
    public static string EngShotTextTooLarge => L("This area is too large to read. Select a smaller one.", "Esta área é grande demais para ler. Selecione uma menor.");
    public static string EngShotTextTooLong => L("Reading took too long. Select a smaller area.", "A leitura demorou demais. Selecione uma área menor.");
    public static string EngShotTextFailed => L("The text couldn't be read. Try again.", "Não foi possível ler o texto. Tente de novo.");
    public static string EngShotTextRefused => L("Windows didn't take the text.", "O Windows não aceitou o texto.");
    public static string EngShotSave => L("Save (Ctrl+S)", "Salvar (Ctrl+S)");
    public static string EngShotClose => L("Close (Esc)", "Fechar (Esc)");

    // ---------- instant replay settings (ReplaySettings, ReplayProbe: KOS Governor shows them) ----------
    public static string EngRsMissing => L("The instant replay settings are missing.", "Faltam as configurações do replay instantâneo.");
    public static string EngRsUnknown => L("Unknown instant replay setting.", "Configuração desconhecida do replay instantâneo.");
    public static string EngRsResolution => L("The replay resolution must be native, 1080p or 720p.", "A resolução do replay precisa ser nativa, 1080p ou 720p.");
    public static string EngRsFrameRate => L("The replay frame rate must be 30, 60 or 120 FPS.", "A taxa de quadros do replay precisa ser 30, 60 ou 120 FPS.");
    public static string EngRsCodec => L("The replay codec must be H.264, HEVC or AV1.", "O codec do replay precisa ser H.264, HEVC ou AV1.");
    public static string EngRsLength(int minSeconds, int maxMinutes) => L($"The clip length must be {minSeconds} s to {maxMinutes} min.", $"A duração do clipe precisa ser de {minSeconds} s a {maxMinutes} min.");
    public static string EngRsBitrate(int min, int max) => L($"The replay bitrate must be {min}–{max} Mbit/s.", $"A taxa de bits do replay precisa ser de {min}–{max} Mbit/s.");
    public static string EngRsTooMuchMemory(double mbit, int seconds, double max) => L($"At {mbit:0.#} Mbit/s a {seconds} s clip takes too much memory: at most {max:0.#} Mbit/s for that length.",
        $"A {mbit:0.#} Mbit/s um clipe de {seconds} s ocupa memória demais: no máximo {max:0.#} Mbit/s para essa duração.");
    public static string EngRsVolumes(int max) => L($"The replay volumes must be 0–{max} %.", $"Os volumes do replay precisam ser de 0–{max} %.");
    public static string EngRsApps(int max) => L($"The replay's programs must be up to {max} program names, like game.exe.", $"Os programas do replay precisam ser até {max} nomes de programa, como game.exe.");
    public static string EngRsChooseApps => L("Choose the programs whose sound the replay records.", "Escolha os programas cujo som o replay grava.");
    public static string EngRsFolder => L("The clip folder must be a full local path, like D:\\Clips.", "A pasta de clipes precisa ser um caminho local completo, como D:\\Clips.");
    public static string EngRsFolderLimit => L("The clip folder's limit must be 0 (none) to 16384 GB.", "O limite da pasta de clipes precisa ser de 0 (nenhum) a 16384 GB.");
    public static string EngRsAppName => L("Enter a program name, like game.exe.", "Digite um nome de programa, como game.exe.");
    public static string EngRsMic => L("The replay's microphone isn't a sound device.", "O microfone do replay não é um dispositivo de som.");
    public static string EngRsNoEncoder => L("This PC's GPU has no hardware video encoder that KOS can use, and the instant replay never encodes on the CPU.",
        "A GPU deste PC não tem um codificador de vídeo por hardware que o KOS possa usar, e o replay instantâneo nunca codifica na CPU.");
    public static string EngRsMicrophone => L("Microphone", "Microfone");
    public static string EngRsNotInstalled => L("KosReplay.exe isn't installed with KOS Engine.", "O KosReplay.exe não está instalado com o KOS Engine.");
    public static string EngRsNoAnswer => L("KosReplay.exe didn't answer.", "O KosReplay.exe não respondeu.");
    public static string EngRsCouldntRun(string error) => L($"KosReplay.exe couldn't run: {error}", $"O KosReplay.exe não pôde rodar: {error}");

    // ---------- instant replay (ReplayHost): its state and notices ----------
    public static string EngReplayWaits => L("On: waits for gamemode", "Ligado: espera o Gamemode");
    public static string EngReplayUnavailableState(string why) => L($"Unavailable: {why}", $"Indisponível: {why}");
    public static string EngReplayStoppedOften => L("Stopped: it ended too often (tried again later)", "Parado: fechou vezes demais (tenta de novo depois)");
    public static string EngReplayStarting => L("Starting", "Iniciando");
    public static string EngReplayCouldntStart(string error) => L($"Couldn't start: {error}", $"Não iniciou: {error}");
    public static string EngReplayEnded => L("Ended (started again shortly)", "Fechou (inicia de novo em instantes)");
    public static string EngReplayRecording(string code, string text) => text.Length > 0 ? L($"Recording ({code}, {text})", $"Gravando ({code}, {text})") : L($"Recording ({code})", $"Gravando ({code})");
    public static string EngClipSavedTitle => L("Clip saved", "Clipe salvo");
    public static string EngClipSaved(string file, string seconds, string folder) => L($"{file}{seconds} in {folder}", $"{file}{seconds} em {folder}");
    public static string EngClipNotSaved => L("Clip not saved", "Clipe não salvo");
    public static string EngReplayUnavailableTitle => L("Instant replay unavailable", "Replay instantâneo indisponível");
    public static string EngReplayIsOff => L("Instant replay is off. Turn it on in KOS Governor or with its hotkey.", "O replay instantâneo está desligado. Ligue-o no KOS Governor ou com o atalho dele.");
    public static string EngReplayIsUnavailable(string why) => L($"Instant replay is unavailable: {why}", $"O replay instantâneo está indisponível: {why}");
    public static string EngReplayOnlyGamemode => L("Instant replay records only while gamemode is on.", "O replay instantâneo só grava com o Gamemode ligado.");
    public static string EngReplayNotYet => L("Instant replay isn't recording yet.", "O replay instantâneo ainda não está gravando.");
    public static string EngReplayOnGamemode => L("On: it records while gamemode is on.", "Ligado: grava enquanto o Gamemode está ligado.");
    public static string EngReplayOnNow => L("On: it records now.", "Ligado: grava agora.");
    public static string EngReplayOffNothing => L("Off: nothing is recorded.", "Desligado: nada é gravado.");
    public static string EngReplaySwitchFailed(string error) => L($"It couldn't be switched: {error}", $"Não foi possível mudar: {error}");

    // ---------- configuration checks (Validation: KOS Governor shows them when a change or an import is refused) ----------
    public static string EngVGameName => L("Enter the game's program name, like game.exe.", "Digite o nome do programa do jogo, como game.exe.");
    public static string EngVNoProfile => L("There must be at least one profile.", "É preciso ter pelo menos um perfil.");
    public static string EngVActiveProfile => L("The active profile doesn't exist.", "O perfil ativo não existe.");
    public static string EngVProfileName => L("Profile names must have 1 to 60 characters.", "Os nomes de perfil precisam ter de 1 a 60 caracteres.");
    public static string EngVTwoProfiles(string name) => L($"There are two profiles named \"{name}\".", $"Há dois perfis chamados \"{name}\".");
    public static string EngVGamemodeHotkey => L("The gamemode hotkey isn't valid.", "O atalho do Gamemode não é válido.");
    public static string EngVKillswitchHotkey => L("The killswitch hotkey isn't valid.", "O atalho do bloqueio total não é válido.");
    public static string EngVSameHotkeys => L("The killswitch and gamemode hotkeys are the same.", "Os atalhos do bloqueio total e do Gamemode são iguais.");
    public static string EngVGuiRefresh(int min, int max) => L($"The GUI refresh must be {min}–{max} ms.", $"A atualização da interface precisa ser de {min}–{max} ms.");
    public static string EngVTrayRefresh(int min, int max) => L($"The tray refresh must be {min}–{max} ms.", $"A atualização da bandeja precisa ser de {min}–{max} ms.");
    public static string EngVAutoDelay(int min, int max) => L($"The automatic gamemode delay must be {min}–{max} s.", $"O atraso do Gamemode automático precisa ser de {min}–{max} s.");
    public static string EngVTimer => L("The timer resolution must be 0.5–15.625 ms.", "A resolução do timer precisa ser de 0.5–15.625 ms.");
    public static string EngVGameList(string problem) => L($"Game list: {problem}", $"Lista de jogos: {problem}");
    public static string EngVGameListTwice(string game) => L($"Game list: {game} appears twice.", $"Lista de jogos: {game} aparece duas vezes.");
    public static string EngVPowerPlan(string profile) => L($"{profile}: pick the power plan for gamemode.", $"{profile}: escolha o plano de energia do Gamemode.");
    public static string EngVHeavyThreads(string profile) => L($"{profile}: the thread director gives 1–4 threads a core of their own, or 0 for Automatic.", $"{profile}: o diretor de threads dá um núcleo próprio a 1–4 threads, ou 0 para Automático.");
    public static string EngVCleanDelay(string profile, int max) => L($"{profile}: the memory clean delay must be 0–{max} s.", $"{profile}: o atraso da limpeza de memória precisa ser de 0–{max} s.");
    public static string EngVStandby(string profile) => L($"{profile}: the standby list limits must be 64 MB or more.", $"{profile}: os limites da lista de espera precisam ser de 64 MB ou mais.");
    public static string EngVRtssLimit(string profile) => L($"{profile}: the RTSS frame limit must be 10–1000 FPS, or 0 to keep RTSS's own.", $"{profile}: o limite de quadros do RTSS precisa ser de 10–1000 FPS, ou 0 para manter o do próprio RTSS.");
    public static string EngVRtssMode(string profile) => L($"{profile}: unknown RTSS limiter mode.", $"{profile}: modo de limitador do RTSS desconhecido.");
    public static string EngVRtssOsdItem(string profile) => L($"{profile}: unknown RTSS on-screen display item.", $"{profile}: item desconhecido no overlay do RTSS.");
    public static string EngVRtssOsdColor(string profile) => L($"{profile}: unknown RTSS on-screen display color.", $"{profile}: cor desconhecida no overlay do RTSS.");
    public static string EngVRtssOsdStyle(string profile) => L($"{profile}: unknown RTSS on-screen display style.", $"{profile}: estilo desconhecido no overlay do RTSS.");
    public static string EngVRtssGameName(string profile, string exe) => L($"{profile}: \"{exe}\" isn't a program name for an RTSS profile (for example game.exe).", $"{profile}: \"{exe}\" não é um nome de programa para um perfil do RTSS (por exemplo game.exe).");
    public static string EngVRtssGameLimit(string profile, string exe) => L($"{profile}: {exe}: the frame limit must be 10–1000 FPS.", $"{profile}: {exe}: o limite de quadros precisa ser de 10–1000 FPS.");
    public static string EngVRtssTwoLimits(string profile, string exe) => L($"{profile}: {exe} has two RTSS frame limits.", $"{profile}: {exe} tem dois limites de quadros do RTSS.");
    public static string EngVPerGameMax(int max) => L($"Game settings: at most {max} games.", $"Configurações por jogo: no máximo {max} jogos.");
    public static string EngVPerGameNoProgram => L("Game settings: an entry without a program.", "Configurações por jogo: uma entrada sem programa.");
    public static string EngVPerGameWho(string game) => L($"Game settings for {game}", $"Configurações de {game}");
    public static string EngVNoProfileNamed(string who, string profile) => L($"{who}: there is no profile \"{profile}\".", $"{who}: não há perfil \"{profile}\".");
    public static string EngVDpi(string who, int min, int max) => L($"{who}: DPI must be {min}–{max}.", $"{who}: o DPI precisa ser de {min}–{max}.");
    public static string EngVPolling(string who, string rates) => L($"{who}: the polling rate must be one of {rates} Hz.", $"{who}: a taxa de polling precisa ser uma de {rates} Hz.");
    public static string EngVEqName(string who) => L($"{who}: the equalizer profile name must have 1 to 60 characters.", $"{who}: o nome do perfil do equalizador precisa ter de 1 a 60 caracteres.");
    public static string EngVFpsLimit(string who) => L($"{who}: the frame limit must be 10–1000 FPS.", $"{who}: o limite de quadros precisa ser de 10–1000 FPS.");
    public static string EngVVibrance(string who) => L($"{who}: vibrance must be 0–100 %.", $"{who}: a vibração digital precisa ser de 0–100 %.");
    public static string EngVGpuProfileName(string who) => L($"{who}: the GPU profile name must have 1 to 60 characters.", $"{who}: o nome do perfil de GPU precisa ter de 1 a 60 caracteres.");
    public static string EngVLighting(string who) => L($"{who}: unknown lighting effect.", $"{who}: efeito de iluminação desconhecido.");
    public static string EngVColor(string who) => L($"{who}: the color must be 000000–FFFFFF.", $"{who}: a cor precisa ser 000000–FFFFFF.");
    public static string EngVScreenModeRange(string who) => L($"{who}: the screen mode must be at least 320×200 and at most 16384×16384, at 24–1000 Hz.", $"{who}: o modo de tela precisa ser de no mínimo 320×200 e no máximo 16384×16384, a 24–1000 Hz.");
    public static string EngVGameDevicesMax(string who, int max) => L($"{who}: at most {max} devices.", $"{who}: no máximo {max} dispositivos.");
    public static string EngVGameDeviceBad(string who) => L($"{who}: a device without its USB IDs or with a name over 120 characters.", $"{who}: um dispositivo sem os IDs USB ou com nome de mais de 120 caracteres.");
    public static string EngVGameDeviceTwice(string who, string device) => L($"{who}: {device} appears twice.", $"{who}: {device} aparece duas vezes.");
    public static string EngVPerGameTwice(string game) => L($"Game settings: {game} appears twice.", $"Configurações por jogo: {game} aparece duas vezes.");
    public static string EngVMaskName => L("Mask names must have 1 to 40 characters.", "Os nomes de máscara precisam ter de 1 a 40 caracteres.");
    public static string EngVTwoMasks(string name) => L($"There are two masks named \"{name}\".", $"Há duas máscaras chamadas \"{name}\".");
    public static string EngVMask(string name, string problem) => L($"Mask \"{name}\": {problem}", $"Máscara \"{name}\": {problem}");
    public static string EngVPickProcessor => L("pick at least one processor.", "escolha pelo menos um processador.");
    public static string EngVExe => L("Enter the program's file name, like game.exe.", "Digite o nome do arquivo do programa, como game.exe.");
    public static string EngVRuleExists(string exe) => L($"There's already a rule for {exe}.", $"Já existe uma regra para {exe}.");
    public static string EngVChildrenNeedApply => L("\"Also the programs it opens\" needs the \"Apply settings\" action.", "\"Também os programas que ele abre\" precisa da ação \"Aplicar configurações\".");
    public static string EngVDelay(int max) => L($"The delay must be 0–{max} s.", $"O atraso precisa ser de 0–{max} s.");
    public static string EngVCpuLimiter(int maxSeconds, int maxCores) => L($"The CPU limiter needs 1–100 %, 1–{maxSeconds} s over it, 1–{maxCores} processor(s) and 1–3600 s.",
        $"O limitador de CPU precisa de 1–100 %, 1–{maxSeconds} s acima disso, 1–{maxCores} processador(es) e 1–3600 s.");
    public static string EngVScreenMode => L("The screen mode isn't valid.", "O modo de tela não é válido.");
    public static string EngVExtrasNeedApply => L("Power plan, CPU limiter and screen mode need the \"Apply settings\" action.", "Plano de energia, limitador de CPU e modo de tela precisam da ação \"Aplicar configurações\".");
    public static string EngVServiceName => L("Service rules need the service name.", "As regras de serviço precisam do nome do serviço.");
    public static string EngVServiceApplyOnly => L("Service rules can only apply settings.", "As regras de serviço só podem aplicar configurações.");
    public static string EngVTwoServiceRules(string service) => L($"There are two rules for the service {service}.", $"Há duas regras para o serviço {service}.");
    public static string EngVThreadNeeds => L("Thread rules need a description or a module.", "As regras de thread precisam de uma descrição ou de um módulo.");
    public static string EngVNoProcessor(int cpu) => L($"Processor {cpu} doesn't exist.", $"O processador {cpu} não existe.");
    public static string EngVThread(string thread, string problem) => $"Thread {thread}: {problem}";
    public static string EngVUnknownAction => L("Unknown action.", "Ação desconhecida.");
    public static string EngVUnknownGpuPriority => L("Unknown GPU priority.", "Prioridade de GPU desconhecida.");
    public static string EngVUnknownCpuPriority => L("Unknown CPU priority.", "Prioridade de CPU desconhecida.");
    public static string EngVUnknownEfficiency => L("Unknown efficiency mode.", "Modo de eficiência desconhecido.");
    public static string EngVUnknownThreadPriority => L("Unknown thread priority.", "Prioridade de thread desconhecida.");
    public static string EngVUnknownIo => L("Unknown I/O priority.", "Prioridade de E/S desconhecida.");
    public static string EngVUnknownMemory => L("Unknown memory priority.", "Prioridade de memória desconhecida.");
    public static string EngVNoneOnlyThreads => L("\"None\" only works for thread CPU sets.", "\"Nenhum\" só funciona para CPU sets de threads.");
    public static string EngVPickGameCores => L("pick the cores for games in gamemode.", "escolha os núcleos dos jogos no Gamemode.");
    public static string EngVGameCores(string problem) => L($"cores for games: {problem}", $"núcleos dos jogos: {problem}");
    public static string EngVStartPath(string path) => L($"\"{path}\" must be the full path of an .exe.", $"\"{path}\" precisa ser o caminho completo de um .exe.");
    public static string EngVArgumentsLong => L("The arguments are too long.", "Os argumentos são longos demais.");

    // ---------- processor choices (CpuSpec: KOS Governor's rules and gamemode cores) ----------
    public static string EngCpuNoECores => L("This CPU has no E-cores.", "Este processador não tem E-cores.");
    public static string EngCpuNoLpECores => L("This CPU has no LP E-cores.", "Este processador não tem LP E-cores.");
    public static string EngCpuNoVCache => L("This CPU has no CCD with 3D V-Cache.", "Este processador não tem CCD com 3D V-Cache.");
    public static string EngCpuSingleCore => L("This CPU has a single core.", "Este processador tem um só núcleo.");
    public static string EngCpuCcds(int last) => L($"This CPU has CCDs 0 to {last}.", $"Este processador tem os CCDs 0 a {last}.");
    public static string EngCpuSingleCcd => L("This CPU has a single CCD.", "Este processador tem um só CCD.");
    public static string EngCpuNoMask(string name) => L($"Mask \"{name}\" doesn't exist.", $"A máscara \"{name}\" não existe.");
    public static string EngCpuListFormat => L("Use processor numbers like 0-3,6.", "Use números de processador como 0-3,6.");
    public static string EngCpuRange(int last) => L($"This PC has processors 0 to {last}.", $"Este PC tem os processadores 0 a {last}.");
    public static string EngCpuNoChange => L("(no change)", "(sem mudança)");
    public static string EngCpuAll => L("All", "Todos");
    public static string EngCpuNone => L("None", "Nenhum");
    public static string EngCpuSmtOff => L("SMT / HT off", "SMT / HT desligado");
    public static string EngCpuVCacheCcd => L("3D V-Cache CCD", "CCD com 3D V-Cache");
    public static string EngCpuFrequencyCcd => L("Frequency CCD", "CCD de frequência");
    public static string EngCpuNoCore0 => L("All but core 0", "Todos menos o núcleo 0");

    // ---------- KOS Shell's taskbar style and KOS Start (status window line, notices) ----------
    public static string EngLookTransparent => L("Transparent", "Transparente");
    public static string EngLookBlur => L("Blur", "Desfoque");
    public static string EngLookAcrylic => L("Acrylic", "Acrílico");
    public static string EngLookNeedsTransparency(string look) => L($"{look} needs Transparency effects (Tweaks › Visuals): transparent meanwhile", $"{look} precisa dos efeitos de transparência (Ajustes › Visual): transparente enquanto isso");
    public static string EngShellNoTaskbar(string look) => L($"{look} · no taskbar yet", $"{look} · ainda sem barra de tarefas");
    public static string EngShellWin10(string look) => L($"{look} · Windows 10 taskbar", $"{look} · barra de tarefas do Windows 10");
    public static string EngShellWin11Loaded(string look) => L($"{look} · Windows 11 taskbar (KOS Shell in Explorer)", $"{look} · barra de tarefas do Windows 11 (KOS Shell no Explorer)");
    public static string EngShellWin11NotLoaded(string look) => L($"{look} · Windows 11 taskbar: KOS Shell not loaded (see the log)", $"{look} · barra de tarefas do Windows 11: KOS Shell não carregado (veja o log)");
    public static string EngShellGuardBalloon => L("Explorer closed right after KOS Shell loaded, so it isn't loaded again until nothing needs it for a moment: in the toolbox, set the taskbar style to Windows and, if KOS Start is the Start menu, the Start menu to Windows, then set them back. Both are in Tweaks › Visuals.",
        "O Explorer fechou logo depois que o KOS Shell carregou, então ele não é carregado de novo até que nada precise dele por um momento: no Toolbox, defina o estilo da barra de tarefas como Windows e, se o KOS Start for o menu Iniciar, o menu Iniciar como Windows; depois volte os dois. Os dois ficam em Ajustes › Visual.");
    public static string EngStartGaveUp => L("KOS Start kept closing, so Windows' Start menu is back. Choose KOS Start again in the toolbox (Tweaks › Visuals) to retry.",
        "O KOS Start continuou fechando, então o menu Iniciar do Windows voltou. Escolha o KOS Start de novo no Toolbox (Ajustes › Visual) para tentar outra vez.");
    public static string EngStartRetries => L("KOS Start kept closing; it is tried again in a few minutes. Windows' own Start menu is off: Win+R, KosToolbox, then Tweaks › Visuals › Start menu › Windows brings it back.",
        "O KOS Start continuou fechando; ele é tentado de novo em alguns minutos. O menu Iniciar do próprio Windows está desligado: Win+R, KosToolbox, depois Ajustes › Visual › Menu Iniciar › Windows o traz de volta.");

    // ---------- KOS Firewall watch, peripherals (notices) ----------
    public static string EngFwRuleNotSaved(string program, string error) => L($"The rule for {program} couldn't be saved: {error}", $"Não foi possível salvar a regra de {program}: {error}");
    public static string EngFwTurnedOffTitle => L("KOS Firewall is off", "KOS Firewall desligado");
    public static string EngFwTurnedOff => L("Windows Firewall was turned on, so KOS Firewall turned itself off. Turn it on again on the toolbox's Firewall page.",
        "O Firewall do Windows foi ligado, então o KOS Firewall se desligou. Ligue-o de novo na página Firewall do Toolbox.");
    public static string EngPeriADevice => L("a device", "um dispositivo");
    public static string EngPeriDevice => L("Device", "Dispositivo");
    public static string EngPeriNotWrittenBack => L("its settings from before gamemode couldn't be written back; gamemode off tries again. Check it in its maker's app.",
        "não foi possível gravar de volta as configurações de antes do Gamemode; desligar o Gamemode tenta de novo. Confira no app do fabricante.");
    public static string EngPeriDpiSettings => L("DPI settings", "configurações de DPI");
    public static string EngPeriLightSettings => L("light settings", "configurações de luz");
    public static string EngPeriUnreadable(string what, int bytes, bool decoded) => decoded
        ? L($"the saved {what} from before gamemode were unreadable ({bytes} bytes); the values read before gamemode that the mouse takes back went back instead. Check it in its maker's app if anything differs.",
            $"as {what} salvas de antes do Gamemode estavam ilegíveis ({bytes} bytes); no lugar voltaram os valores lidos antes do Gamemode que o mouse aceita de volta. Confira no app do fabricante se algo estiver diferente.")
        : L($"the saved {what} from before gamemode were unreadable ({bytes} bytes) and can't be put back. Check the mouse in its maker's app.",
            $"as {what} salvas de antes do Gamemode estavam ilegíveis ({bytes} bytes) e não podem voltar. Confira o mouse no app do fabricante.");
    public static string EngLowBatteryTitle => L("Low battery", "Bateria fraca");
    public static string EngLowBattery(string device, int percent) => L($"{device}: {percent} %. Charge it soon.", $"{device}: {percent} %. Carregue logo.");

    // ---------- start with Windows, profile files (KOS Governor shows them) ----------
    public static string EngSignInFolder => L("Starting with Windows needs KOS installed under Program Files (a folder only administrators can change).",
        "Iniciar com o Windows precisa do KOS instalado em Arquivos de Programas (uma pasta que só administradores podem mudar).");
    public static string EngSignInKosStart => L("KOS Start is the Start menu and Windows' own is off, and only KOS Engine starts KOS Start: without it there would be no Start menu after the next sign-in. Choose Windows in KOS Toolbox > Tweaks > Visuals > Start menu first.",
        "O KOS Start é o menu Iniciar e o do Windows está desligado, e só o KOS Engine inicia o KOS Start: sem ele não haveria menu Iniciar depois do próximo login. Escolha Windows antes em KOS Toolbox > Ajustes > Visual > Menu Iniciar.");
    public static string EngFileEmpty => L("The file is empty.", "O arquivo está vazio.");
    public static string EngFileMaskDiffers(string mask, string theirs, string yours) => L($"The file has a mask \"{mask}\" with other processors ({theirs}) than yours ({yours}). Rename one first.",
        $"O arquivo tem uma máscara \"{mask}\" com outros processadores ({theirs}) que a sua ({yours}). Renomeie uma antes.");
    public static string EngGameProfile(string profile) => L($"profile {profile}", $"perfil {profile}");
    public static string EngGamePolling(int hz) => L($"{hz} Hz polling", $"polling de {hz} Hz");
    public static string EngGameEqualizer(string profile) => L($"equalizer {profile}", $"equalizador {profile}");
    public static string EngGameFpsLimit(int fps) => L($"{fps} FPS limit", $"limite de {fps} FPS");
    public static string EngGameScreen(string mode) => L($"screen {mode}", $"tela {mode}");
    public static string EngGameVibrance(int percent) => L($"vibrance {percent} %", $"vibração digital {percent} %");
    public static string EngGameHdr(bool on) => on ? L("HDR on", "HDR ligado") : L("HDR off", "HDR desligado");
    public static string EngGameLighting(string effect) => L($"lighting {effect}", $"iluminação {effect}");

    // ---------- gamemode session report (SessionRecorder: written by the engine, shown on the toolbox's Stability page) ----------
    public static string EngSrSession => L("Session", "Sessão");
    public static string EngSrMemory => L("Memory", "Memória");
    public static string EngSrInterference => L("Interference", "Interferência");
    public static string EngSrGame => L("Game", "Jogo");
    public static string EngSrProfile => L("Profile", "Perfil");
    public static string EngSrTime => L("Time", "Horário");
    public static string EngSrNoGame => L("No listed game was open", "Nenhum jogo da lista estava aberto");
    public static string EngSrFps(string average, string low) => L($"average {average}, 1 % low {low} (RTSS, once a second)", $"média {average}, 1 % low {low} (RTSS, uma vez por segundo)");
    public static string EngSrLoad => L("Load", "Carga");
    public static string EngSrTooShort => L("Not recorded (session shorter than a second)", "Não registrado (sessão menor que um segundo)");
    public static string EngSrAvgPeak(string average, string peak) => L($"average {average}%, peak {peak}%", $"média {average}%, pico {peak}%");
    public static string EngSrClockBusy => L("Clock while busy", "Clock com carga");
    public static string EngSrGhz(string average, string lowest) => L($"average {average} GHz, lowest {lowest} GHz", $"média {average} GHz, mínimo {lowest} GHz");
    public static string EngSrSpeedLimit => L("Speed limit", "Limite de velocidade");
    public static string EngSrNeverBelow => L("Never held below full speed", "Nunca ficou abaixo da velocidade total");
    public static string EngSrHeldBelow(string share, string lowest) => L($"Held below full speed {share}% of the time (down to {lowest}%): heat, a power limit or the power plan",
        $"Abaixo da velocidade total {share}% do tempo (até {lowest}%): calor, um limite de potência ou o plano de energia");
    public static string EngSrCpuLimited => L("CPU speed limited", "CPU com velocidade limitada");
    public static string EngSrDpcTime => L("DPC time", "Tempo de DPC");
    public static string EngSrInterruptTime => L("Interrupt time", "Tempo de interrupção");
    public static string EngSrOfCpu(string average, string peak) => L($"average {average}%, peak {peak}% of the CPU", $"média {average}%, pico {peak}% da CPU");
    public static string EngSrTemperature => L("Temperature", "Temperatura");
    public static string EngSrTemp(string average, string peak, string source) => L($"average {average} °C, peak {peak} °C ({source})", $"média {average} °C, pico {peak} °C ({source})");
    public static string EngSrCpuTemp => L("CPU temperature", "Temperatura da CPU");
    public static string EngSrPackagePower => L("Package power", "Potência do pacote");
    public static string EngSrWatts(string average, string peak) => L($"average {average} W, peak {peak} W", $"média {average} W, pico {peak} W");
    public static string EngSrThermal => L("Thermal throttling", "Throttling térmico");
    public static string EngSrNever => L("Never", "Nunca");
    public static string EngSrOfTime(string share) => L($"{share}% of the time", $"{share}% do tempo");
    public static string EngSrCpuThermal => L("CPU thermal throttling", "Throttling térmico da CPU");
    public static string EngSrPowerLimit => L("Power limit", "Limite de potência");
    public static string EngSrNeverReached => L("Never reached", "Nunca atingido");
    public static string EngSrPackageLimit(string share) => L($"Held by the package power limit {share}% of the time", $"Segurada pelo limite de potência do pacote {share}% do tempo");
    public static string EngSrNotRecordedWhy(string why) => L($"Not recorded: {why}", $"Não registrado: {why}");
    public static string EngSrPawnIoFailed => L("every PawnIO reading failed", "toda leitura do PawnIO falhou");
    public static string EngSrNoReading => L("no reading yet", "nenhuma leitura ainda");
    public static string EngSrInstallPawnIo => L("install PawnIO from the toolbox's Setup page to record it", "instale o PawnIO pela página Setup do Toolbox para registrar");
    public static string EngSrLowestAvailable => L("Lowest available", "Menor disponível");
    public static string EngSrOfTotal(string lowest, string total, string percent) => L($"{lowest} of {total} ({percent}%)", $"{lowest} de {total} ({percent}%)");
    public static string EngSrLowMemory => L("Low memory", "Pouca memória");
    public static string EngSrPeakCommit => L("Peak commit", "Pico de commit");
    public static string EngSrCommit(string percent) => L($"{percent}% of the commit limit", $"{percent}% do limite de commit");
    public static string EngSrCommitNear => L("Commit near the limit", "Commit perto do limite");
    public static string EngSrHardFaults => L("Read from disk (hard faults)", "Lido do disco (hard faults)");
    public static string EngSrHardFaultsValue(string total, string peak) => L($"{total} MB in total, peak {peak} MB/s", $"{total} MB no total, pico {peak} MB/s");
    public static string EngSrNotRecorded => L("Not recorded", "Não registrado");
    public static string EngSrEveryReadingFailed => L("every reading failed", "toda leitura falhou");
    public static string EngSrOnlyNvidia => L("only NVIDIA cards are read", "só placas NVIDIA são lidas");
    public static string EngSrClockLoad => L("Clock under load", "Clock sob carga");
    public static string EngSrMhz(string average, string lowest) => L($"average {average} MHz, lowest {lowest} MHz", $"média {average} MHz, mínimo {lowest} MHz");
    public static string EngSrPeakC(string peak) => L($"peak {peak} °C", $"pico {peak} °C");
    public static string EngSrHotspot(string peak) => L($", hotspot {peak} °C", $", ponto mais quente {peak} °C");
    public static string EngSrMemoryC(string peak) => L($", memory {peak} °C", $", memória {peak} °C");
    public static string EngSrPower => L("Power", "Potência");
    public static string EngSrPeakW(string peak) => L($"peak {peak} W", $"pico {peak} W");
    public static string EngSrOfW(string limit) => L($" of {limit} W", $" de {limit} W");
    public static string EngSrVram(string peak, string total) => L($"peak {peak} of {total} MB", $"pico {peak} de {total} MB");
    public static string EngSrVramFull => L("VRAM full", "VRAM cheia");
    public static string EngSrLimits => L("Limits", "Limites");
    public static string EngSrNever50 => L("The card was never above 50% load", "A placa nunca passou de 50% de carga");
    public static string EngSrLimitedBy(string reason) => L($"Limited by: {reason}", $"Limitado por: {reason}");
    public static string EngSrUnderLoad(string share) => L($"{share}% of the time under load", $"{share}% do tempo sob carga");
    public static string EngSrNoClockLimit => L("No clock limit under load", "Nenhum limite de clock sob carga");
    public static string EngSrFailedReadings => L("Failed readings", "Leituras com falha");
    public static string EngSrFailedValue(int failures) => L($"{failures} (a driver reset makes the card unreadable for a moment)", $"{failures} (um reset do driver deixa a placa ilegível por um momento)");
    public static string EngSrReasonPower => L("Power limit", "Limite de potência");
    public static string EngSrReasonThermalDriver => L("Thermal limit (driver)", "Limite térmico (driver)");
    public static string EngSrReasonThermalHardware => L("Thermal slowdown (hardware)", "Redução térmica (hardware)");
    public static string EngSrReasonHardware => L("Hardware slowdown", "Redução por hardware");
    public static string EngSrReasonPowerBrake => L("Power brake (power supply signal)", "Freio de energia (sinal da fonte)");
    public static string EngSrReasonSyncBoost => L("Sync boost", "Boost sincronizado");
    public static string EngSrReasonAppClock => L("Application clock setting", "Clock definido por aplicativo");
    public static string EngSrReasonDisplayClock => L("Display clock setting", "Clock definido pela tela");
    public static string EngSrBusyPrograms => L("Busy background programs", "Programas ocupados em segundo plano");
    public static string EngSrNoneAbove => L("None above 1% of the CPU", "Nenhum acima de 1% da CPU");
    public static string EngSrBusy(string program) => L($"{program} busy", $"{program} ocupado");
    public static string EngSrGameFocus => L("Game focus", "Foco do jogo");
    public static string EngSrNotTracked => L("Not tracked: no listed game was open", "Não acompanhado: nenhum jogo da lista estava aberto");
    public static string EngSrNeverLostFocus => L("The game never lost focus", "O jogo nunca perdeu o foco");
    public static string EngSrLostFocus => L("Game lost focus", "O jogo perdeu o foco");
    public static string EngSrTimesList(int times, string list) => L($"{times} times: {list}", $"{times} vezes: {list}");
    public static string EngSrDevicesDisconnected => L("Devices disconnected", "Dispositivos desconectados");
    public static string EngSrNone => L("None", "Nenhum");
    public static string EngSrDisconnected => L("Disconnected", "Desconectado");
    public static string EngSrDisconnectedBrief(string device) => L($"{device} disconnected", $"{device} desconectado");
    public static string EngSrLinkDrops => L("Network link drops", "Quedas de link de rede");
    public static string EngSrNoneDrops => L("None", "Nenhuma");
    public static string EngSrLinkDown => L("Network link down", "Link de rede caído");
    public static string EngSrLinkDownBrief(string adapter) => L($"{adapter} link down", $"{adapter} sem link");
    public static string EngSrAt(string what, string time) => L($"{what} at {time}", $"{what} às {time}");
    public static string EngSrTimes(int count, string first) => count == 1 ? L($"at {first}", $"às {first}") : L($"{count} times, first at {first}", $"{count} vezes, a primeira às {first}");
    public static string EngSrCpuAverage(string average) => L($"CPU average {average}%", $"CPU média {average}%");
    public static string EngSrGpuPeak(string peak) => L($"GPU peak {peak} °C", $"GPU pico {peak} °C");
    public static string EngSrNothing => L("nothing interfered", "nada interferiu");
    public static string EngSrWarnings(int count, string list) => count == 1 ? L($"{count} warning: {list}", $"{count} aviso: {list}") : L($"{count} warnings: {list}", $"{count} avisos: {list}");

    // ---------- thread director (its decisions and history: KOS Governor's Director page and the phone) ----------
    public static string EngDirOwnCore(string cpus) => L($"Own core: CPU {cpus}", $"Núcleo próprio: CPU {cpus}");
    public static string EngDirRefused => L("Left alone: can't be changed", "Deixada como está: não pode ser mudada");
    public static string EngDirLeftAlone(string why) => L($"Left alone: {why}", $"Deixada como está: {why}");
    public static string EngDirSpins => L("Left alone: spins on a wait", "Deixada como está: gira numa espera");
    public static string EngDirWaitsUnder(string share) => L($"Waits: under {share}", $"Espera: abaixo de {share}");
    public static string EngDirWaitsFree => L("Waits for a free core", "Espera um núcleo livre");
    public static string EngDirInputStack => L("input stack in the last trace", "pilha de entrada no último trace");
    public static string EngDirInterruptWork(string ms) => L($"interrupt work ({ms} ms in the last trace)", $"trabalho de interrupção ({ms} ms no último trace)");
    public static string EngDirStarted(string game, string cpus) => L($"Started on {game} (CPUs {cpus})", $"Iniciado em {game} (CPUs {cpus})");
    public static string EngDirCalmed(int thread) => L($"Thread {thread} calmed down; back to the game's cores", $"A thread {thread} acalmou; de volta aos núcleos do jogo");
    public static string EngDirSwapped(int from, int to) => L($"Thread {from} gave its core to thread {to}, far busier", $"A thread {from} deu o núcleo dela à thread {to}, bem mais ocupada");
    public static string EngDirWidened(string load, string seconds) => L($"Widened: game at {load} for {seconds} s", $"Ampliado: jogo a {load} por {seconds} s");
    public static string EngDirNarrowed(string cpus) => L($"Narrowed back to CPUs {cpus}", $"Reduzido de volta às CPUs {cpus}");
    public static string EngDirGotCore(int thread, string name, string cpus) => L($"Thread {thread}{name} got CPU {cpus}", $"A thread {thread}{name} ganhou a CPU {cpus}");
    public static string EngDirLowered(string programs) => L($"Lowered in {programs}", $"Prioridade reduzida em {programs}");
    public static string EngDirHasRule => L("has a rule", "tem uma regra");
    public static string EngDirWorker => L("worker or pool thread", "thread de trabalho ou de pool");
    public static string EngDirUnreadable => L("can't be read", "não pode ser lida");
    public static string EngDirPinned => L("pinned by the game", "fixada pelo jogo");
    public static string EngDirGameColumn(int own) => own == 0 ? L("Game", "Jogo") : own == 1 ? L($"Game · {own} own core", $"Jogo · {own} núcleo próprio") : L($"Game · {own} own cores", $"Jogo · {own} núcleos próprios");
    public static string EngDirRealtimeLowered => L("Realtime lowered", "Tempo real reduzido");
    public static string EngDirMovedOff => L("Moved off game cores", "Tirado dos núcleos do jogo");
    public static string EngDirSection => L("Director", "Diretor");
    public static string EngDirGameCores => L("Game cores", "Núcleos do jogo");
    public static string EngDirOwnCoreLabel => L("Own core", "Núcleo próprio");
    public static string EngDirThreads(int count, string list) => $"{count} thread(s): {list}";
    public static string EngDirWidenedLabel => L("Widened", "Ampliado");
    public static string EngDirWidenings(int times, string seconds) => L($"{times}× · {seconds} s in total", $"{times}× · {seconds} s no total");
    public static string EngDirMovedLabel => L("Moved", "Movidos");
    public static string EngDirPrograms(int count, string list) => L($"{count} program(s): {list}", $"{count} programa(s): {list}");
    public static string EngDirLoweredLabel => L("Lowered", "Reduzidos");
    public static string EngDirTimeCritical(int threads) => L($" ({threads} time-critical thread(s))", $" ({threads} thread(s) time-critical)");

    // ---------- RTSS on-screen display (in the game) ----------
    public static string EngOsdFrameTime => L("Frame time", "Tempo de quadro");
    public static string EngOsdFrameTimeCaps => L("FRAME TIME", "TEMPO DE QUADRO");

    // ---------- MMCSS (KOS Governor's DWM option says why it has no effect) ----------
    public static string EngMmcssDisabled => L("the MMCSS service is disabled", "o serviço MMCSS está desativado");
    public static string EngMmcssResponsiveness => L("SystemResponsiveness is 100, which turns MMCSS off", "SystemResponsiveness é 100, o que desliga o MMCSS");

    // ---------- KOS Firewall popup ----------
    public static string EngFwMoreWaiting(int waiting) => L($"{waiting} more waiting", $"mais {waiting} esperando");
    public static string EngFwBlockedTo(string target) => L($"Blocked a connection to {target}", $"Conexão bloqueada para {target}");
    public static string EngFwUntilRestartHelp => L("Until restart allows it until Windows restarts. Closing keeps it blocked.", "Até reiniciar permite até o Windows reiniciar. Fechar mantém bloqueado.");
    public static string EngFwUnknownAddress => L("an unknown address", "um endereço desconhecido");
    public static string EngFwProtocol(string number) => L($"protocol {number}", $"protocolo {number}");
}
