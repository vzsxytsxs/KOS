namespace KosToolbox.Core.Text;

/// <summary>KOS Governor's window and dialogs (governor\src\KosGovernor): the XAML texts (the XAML uses {x:Static t:Txt.Name}), then the texts set in C# (view models, menus, dialogs built in code, list columns, toasts).</summary>
public static partial class Txt
{
    // ==================== XAML ====================
    public static string GvEdit => L("Edit", "Editar");
    public static string GvMoreRuleActions => L("More: add a service rule, add a thread rule, delete", "Mais: adicionar regra de serviço, adicionar regra de thread, excluir");
    public static string GvAddServiceRule => L("Add service rule", "Adicionar regra de serviço");
    public static string GvAddServiceRuleTip => L("Add a rule for a service hosted by this program (svchost)", "Adicionar uma regra para um serviço hospedado neste programa (svchost)");
    public static string GvAddThreadRule => L("Add thread rule", "Adicionar regra de thread");
    public static string GvAddThreadRuleTip => L("Add a rule for threads of this program", "Adicionar uma regra para threads deste programa");
    public static string GvAddRulesTitle => L("Add rules from open programs", "Adicionar regras de programas abertos");
    public static string GvAddRulesHelp => L("Games get the cores as CPU sets: Windows can still use the other cores when it has to, and anti-cheats accept it better. Other programs get them as affinity.", "Jogos recebem os núcleos como CPU sets: o Windows ainda pode usar os outros núcleos quando precisa, e os anticheats aceitam melhor. Outros programas recebem os núcleos como afinidade.");
    public static string GvCoresColon => L("Cores:", "Núcleos:");
    public static string GvAlsoTheirChildren => L("Also the programs they open", "Também os programas que eles abrem");
    public static string GvAlsoTheirChildrenTip => L("A launcher's game, for example: programs these open get the same cores, unless they have a rule of their own.", "O jogo de um launcher, por exemplo: os programas que estes abrem recebem os mesmos núcleos, a menos que tenham uma regra própria.");
    public static string GvAdd => L("Add", "Adicionar");
    public static string GvNameColon => L("Name:", "Nome:");
    public static string GvAll => L("All", "Todos");
    public static string GvPreset => L("Preset", "Predefinição");
    public static string GvSave => L("Save", "Salvar");
    public static string GvYourChanges => L("Your changes", "Suas mudanças");
    public static string GvSearchProgramOrGame => L("Search program or game", "Pesquisar programa ou jogo");
    public static string GvGameSettingsTitle => L("Windows settings for games", "Configurações do Windows para jogos");
    public static string GvGsRemoveTip => L("Turns all three off for this program", "Desliga as três para este programa");
    public static string GvGsHelp => L("Network priority marks the program's traffic DSCP 46 (a QoS policy by file name; routers that honor it send it first). Windows marks it through the QoS Packet Scheduler, so that binding must be on for the adapter (toolbox › Network). Fullscreen optimizations off also sets the high-DPI override, and the GPU choice is the one in Settings › Display › Graphics; both are kept per user by the program's full path.", "A prioridade de rede marca o tráfego do programa com DSCP 46 (uma política de QoS pelo nome do arquivo; roteadores que a respeitam enviam esse tráfego primeiro). O Windows marca pelo Agendador de Pacotes QoS, então essa associação precisa estar ligada no adaptador (Toolbox › Rede). Otimizações de tela cheia desligadas também definem a substituição de DPI alto, e a escolha de GPU é a de Configurações › Tela › Gráficos; as duas ficam guardadas por usuário pelo caminho completo do programa.");
    public static string GvAddProgramEllipsis => L("+ Add program…", "+ Adicionar programa…");
    public static string GvShowServicesTip => L("Show the services in this process", "Mostrar os serviços deste processo");
    public static string GvGamemodeOff => L("Gamemode off", "Gamemode desligado");
    public static string GvGamemodeOn => L("Gamemode on", "Gamemode ligado");
    public static string GvEngineRunning => L("Engine running", "Engine em execução");
    public static string GvEngineStoppedSettings => L("Stopped: rules aren't applied.", "Parado: as regras não são aplicadas.");
    public static string GvEngineInTray => L("Running in the tray.", "Em execução na bandeja.");
    public static string GvGmOffManual => L("Off · turn it on here or with the hotkey.", "Desligado · ligue aqui ou com o atalho.");
    public static string GvGmOffAuto => L("Off · turns on by itself when a game starts.", "Desligado · liga sozinho quando um jogo abre.");
    public static string GvGmOnManual => L("On · stays on until you turn it off.", "Ligado · fica ligado até você desligar.");
    public static string GvGmOnAuto => L("On · turns off by itself after the last game closes, unless it was turned on by hand.",
        "Ligado · desliga sozinho depois que o último jogo fecha, a não ser que tenha sido ligado à mão.");
    public static string GvEngineStoppedBanner => L("Engine stopped: rules aren't applied", "Engine parado: as regras não são aplicadas");
    public static string GvProfilesTip => L("Switch, add, rename or delete profiles", "Trocar, adicionar, renomear ou excluir perfis");
    public static string GvViews => L("Views", "Visualizações");
    public static string GvTabChanges => L("What it changes", "O que muda");
    public static string GvTabOverlay => "Overlay";
    public static string GvClickProcess => L("Click a process to open its details.", "Clique num processo para abrir os detalhes.");
    public static string GvSearchProcess => L("Search name, PID or service", "Pesquisar nome, PID ou serviço");
    public static string GvCloseDetails => L("Close the details", "Fechar os detalhes");
    public static string GvOpenFileLocation => L("Open file location", "Abrir local do arquivo");
    public static string GvNowHeader => L("NOW", "AGORA");
    public static string GvOnOf(int on, int total) => L($"{on} of {total} on", $"{on} de {total} ligados");
    public static string GvDirHow => L("How it decides", "Como ele decide");
    public static string GvDirHowOwn => L("A thread gets a core of its own", "Uma thread ganha um núcleo só dela");
    public static string GvDirHowOwnText => L("The busiest first, by CPU use. A thread that uses little of a core waits; a far busier one takes the weakest one's core.", "As mais ocupadas primeiro, por uso de CPU. Uma thread que usa pouco de um núcleo espera; uma bem mais ocupada fica com o núcleo da mais fraca.");
    public static string GvDirHowWide => L("The game gets the other cores too", "O jogo recebe também os outros núcleos");
    public static string GvDirHowWideText(string at, string seconds, string narrowAt, string narrowSeconds) => L(
        $"When its load stays at {at} or more for {seconds} s. Back to its own cores after {narrowSeconds} s under {narrowAt}.",
        $"Quando a carga dele fica em {at} ou mais por {seconds} s. Volta aos núcleos dele depois de {narrowSeconds} s abaixo de {narrowAt}.");
    public static string GvDirHowAlone => L("Threads it leaves alone", "Threads que ele deixa como estão");
    public static string GvDirHowAloneText => L("Worker and pool threads, threads that spin on a wait, threads the game pinned, threads with a rule, and threads that can't be read or changed.",
        "Threads de trabalho e de pool, threads que giram numa espera, threads que o jogo fixou, threads com regra e threads que não podem ser lidas ou mudadas.");
    public static string GvProfileNote => L($"{GcSecRules}, {GvTabChanges}, {TabPrograms} and {GvTabOverlay} belong to the profile. {GcSecMasks}, the timer resolution, the game list, the shortcuts and turning on when a game starts are the same for every profile.",
        $"{GcSecRules}, {GvTabChanges}, {TabPrograms} e {GvTabOverlay} pertencem ao perfil. {GcSecMasks}, a resolução do timer, a lista de jogos, os atalhos e ligar quando um jogo abre valem para todos os perfis.");
    public static string GvSampleSpeakers => L("Speakers", "Alto-falantes");
    public static string GvOpenDirector => L("Open Director", "Abrir o Diretor");
    public static string GvPriorityHeader => L("PRIORITY", "PRIORIDADE");
    public static string GvCpuPriority => L("CPU priority", "Prioridade da CPU");
    public static string GvIoPriority => L("I/O priority", "Prioridade de E/S");
    public static string GvMemoryPriority => L("Memory priority", "Prioridade de memória");
    public static string GvProcessorsHeader => L("PROCESSORS", "PROCESSADORES");
    public static string GvRuleHeader => L("RULE", "REGRA");
    public static string GvSeeInRules => L("See it in Rules", "Ver em Regras");
    public static string GvOnlyWhileGamemode => L("Only while gamemode is on", "Só enquanto o Gamemode está ligado");
    public static string GvAddProcessRuleButton => L("+ Add Process Rule", "+ Adicionar regra de processo");
    public static string GvAddFromOpenPrograms => L("+ Add From Open Programs", "+ Adicionar de programas abertos");
    public static string GvRulesHint => L("Rules apply every time the program starts (and right away when you save).", "As regras valem toda vez que o programa abre (e na hora, ao salvar).");
    public static string GvSearch => L("Search", "Pesquisar");
    public static string GvNoRules => L("No rules yet. Add one here or right-click a process › Always.", "Nenhuma regra ainda. Adicione uma aqui ou clique com o botão direito num processo › Sempre.");
    public static string GvAddMask => L("+ Add Mask", "+ Adicionar máscara");
    public static string GvMasksHint => L("Named groups of processors to use in CPU Affinity and CPU Sets.", "Grupos nomeados de processadores para usar em Afinidade da CPU e CPU Sets.");
    public static string GvGamemodeSwitchHelp => L("Turns gamemode on or off", "Liga ou desliga o Gamemode");
    public static string GvTurningOnHeader => L("TURNING ON", "AO LIGAR");
    public static string GvOffDelayName => L("Seconds before turning off", "Segundos antes de desligar");
    public static string GvAutoOpensPrograms => L("Also open this profile's programs when it switches automatically", "Também abrir os programas deste perfil quando o Gamemode liga ou desliga sozinho");
    public static string GvReset => L("Reset", "Redefinir");
    public static string GvChange => L("Change", "Alterar");
    public static string GvHotkey => L("Hotkey", "Atalho");
    public static string GvKillswitchTip => L("Cuts the internet until pressed again (open connections too); KOS Engine closing brings it back. KOS Firewall's options say whether the local network is cut too.", "Corta a internet até ser pressionado de novo (conexões abertas também); fechar o KOS Engine traz de volta. As opções do KOS Firewall dizem se a rede local também é cortada.");
    public static string GvTimerHeader => L("TIMER RESOLUTION", "RESOLUÇÃO DO TIMER");
    public static string GvWhen => L("When", "Quando");
    public static string GvTimerTip => L("The engine asks Windows for a finer system timer: only while gamemode is on, or all the time. Games also keep their own timer requests while minimized.", "O engine pede ao Windows um timer de sistema mais fino: só enquanto o Gamemode está ligado, ou o tempo todo. Os jogos também mantêm os próprios pedidos de timer quando minimizados.");
    public static string GvBackToBuiltIn => L("Back to what the built-in list says", "Voltar ao que diz a lista embutida");
    public static string GvAddGame => L("+ Add game", "+ Adicionar jogo");
    public static string GvWindowsSettings => L("Windows settings", "Configurações do Windows");
    public static string GvWindowsSettingsHeader => L("WINDOWS SETTINGS", "CONFIGURAÇÕES DO WINDOWS");
    public static string GvWindowsSettingsTip => L("Network priority (DSCP 46), fullscreen optimizations and GPU choice per game", "Prioridade de rede (DSCP 46), otimizações de tela cheia e escolha de GPU por jogo");
    public static string GvStartProgram => L("Start a program", "Abrir um programa");
    public static string GvAddProcessRule => L("+ Add process rule", "+ Adicionar regra de processo");
    public static string GvWhenOn => L("When it turns on", "Quando liga");
    public static string GvWhenOff => L("When it turns off", "Quando desliga");
    public static string GvUndoneHint => L("Undone when it turns off, or at the next start after a crash.", "Desfeito quando desliga, ou na próxima inicialização depois de uma falha.");
    public static string GvSystemHelp => L("Applied when gamemode turns on, by hand or automatically, and undone when it turns off, when the engine exits, or the next time it starts after a crash. Only what is still as gamemode left it is undone. Changes here count from the next time gamemode turns on.", "Aplicado quando o Gamemode liga, manualmente ou automaticamente, e desfeito quando ele desliga, quando o engine fecha ou na próxima vez que ele abre depois de uma falha. Só o que ainda está como o Gamemode deixou é desfeito. Mudanças aqui valem a partir da próxima vez que o Gamemode ligar.");
    public static string GmFrameThreadName => L("Prefer the thread that delivers the frames (not recommended)", "Preferir a thread que entrega os quadros (não recomendado)");
    public static string GmFrameThreadHelp => L("Not recommended: no gain was measured, and its effect in games wasn't tested. Between threads about equally busy, the one that delivers the game's frames gets a core first, and it keeps that core while it delivers them. It still has to be busy enough to get one: in three of the four programs measured it was a light thread. A small trace runs during the game, only with this on.",
        "Não recomendado: nenhum ganho foi medido, e o efeito em jogos não foi testado. Entre threads mais ou menos igualmente ocupadas, a que entrega os quadros do jogo ganha um núcleo primeiro, e fica com ele enquanto os entrega. Ela ainda precisa estar ocupada o bastante para ganhar um: em três dos quatro programas medidos ela era uma thread leve. Um trace pequeno roda durante o jogo, só com isto ligado.");
    public static string GvHeavyAuto => L("Automatic", "Automático");
    public static string GvBusiestThreads => L("{0} busiest thread(s)", "{0} mais ocupada(s)"); // the Portuguese fits the 150 px list: the row says threads
    public static string GvGameCoresHelp => L("Listed games without a rule of their own get these cores as CPU sets; back to all cores when gamemode turns off.", "Jogos da lista sem regra própria recebem estes núcleos como CPU sets; voltam a todos os núcleos quando o Gamemode desliga.");
    public static string GvGameCores => L("Cores for games", "Núcleos para jogos");
    public static string GvChooseCores => L("Choose cores", "Escolher núcleos");
    public static string GvGameCoresShort => L("Listed games without a rule get these cores.", "Jogos da lista sem regra recebem estes núcleos.");
    public static string GvPlanHelp => L("Switches to this plan, then back to the previous one.", "Muda para este plano e depois volta ao anterior.");
    public static string GvChoosePlan => L("Choose a plan", "Escolher um plano");
    public static string GvPlanShort => L("Switches to this plan, then back.", "Muda para este plano e depois volta.");
    public static string GvCleanDelayTip => L("Wait after gamemode turns on, so the clean doesn't run while the game is loading.", "Espera depois que o Gamemode liga, para a limpeza não rodar enquanto o jogo carrega.");
    public static string GvCleanDelayName => L("Wait after gamemode turns on", "Espera depois que o Gamemode liga");
    public static string GvPurgeHelp => L("When the file cache grows past the first size while free memory is under the second (at most once a minute). Running programs keep their memory.", "Quando o cache de arquivos passa do primeiro tamanho enquanto a memória livre está abaixo do segundo (no máximo uma vez por minuto). Os programas em execução mantêm a memória deles.");
    public static string GvStandbyOver => L("Standby over", "Standby acima de");
    public static string GvAndFreeUnder => L("And free under", "E livre abaixo de");
    public static string GvFreeUnder => L("Free under", "Livre abaixo de");
    public static string GvPurgeName => L("Purge the standby list during the game", "Esvaziar a lista de standby durante o jogo");
    public static string GvPurgeShort => L("When the cache passes the limit and free memory is low.", "Quando o cache passa do limite e há pouca memória livre.");
    public static string GvDisplayAudioNetwork => L("Display, audio and network", "Tela, áudio e rede");
    public static string GvWhatChanges => L("What changes", "O que muda");
    public static string GvNothingYet => L("Nothing yet: add a process rule or a program to start.", "Nada ainda: adicione uma regra de processo ou um programa para abrir.");
    public static string GvRtssShort => L("Applies while gamemode is on, only while RTSS is running. Some anti-cheats refuse its hook.", "Vale enquanto o Gamemode está ligado, só com o RTSS em execução. Alguns anticheats recusam o hook dele.");
    public static string GvRtssHelp => L("RivaTuner Statistics Server, when it is installed: the governor never installs it. Everything here applies while gamemode is on (this profile), and only while RTSS is running. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.", "RivaTuner Statistics Server, quando instalado: o Governor nunca o instala. Tudo aqui vale enquanto o Gamemode está ligado (este perfil), e só com o RTSS em execução. O RTSS se conecta ao jogo para desenhar e limitar, o que alguns anticheats recusam.");
    public static string GvKeepRtssHelp => L("Starts RTSS in the tray when the engine starts, this setting is saved or gamemode turns on and it isn't running. RTSS has to be up before a game opens to draw on it, so without this, start it yourself first. Off by default: the governor otherwise never starts it.", "Abre o RTSS na bandeja quando o engine inicia, quando esta configuração é salva ou quando o Gamemode liga e ele não está em execução. O RTSS precisa estar aberto antes de um jogo abrir para desenhar nele; sem isto, abra-o antes. Desligado por padrão: fora isso, o Governor nunca o abre.");
    public static string GvKeepRtss => L("Keep RTSS running", "Manter o RTSS em execução");
    public static string GvKeepRtssShort => L("Start RTSS with the engine and when gamemode turns on. KOS never installs it.", "Abrir o RTSS com o engine e quando o Gamemode liga. O KOS nunca o instala.");
    public static string GvPreview => L("Preview", "Prévia");
    public static string GvOsd => L("On-screen display", "Exibição na tela");
    public static string GvOsdHelp => L("Updated every second in an OSD slot of the governor's own, freed when gamemode turns off. Needs RTSS running.", "Atualizado a cada segundo num espaço de OSD do próprio Governor, liberado quando o Gamemode desliga. Precisa do RTSS em execução.");
    public static string GvOsdName => L("Show on RTSS's overlay", "Mostrar no overlay do RTSS");
    public static string GvOsdShort => L("Updated every second while gamemode is on.", "Atualizado a cada segundo enquanto o Gamemode está ligado.");
    public static string GvLayoutHelp => L("A layout sets which items show, whether they share one line and how it looks: Steam style is a big FPS number over small grey labels, Benchmark has sections and a bar for each CPU core. The check boxes below still adjust the items (the box reads empty when they no longer match a layout). The label color uses RTSS's own text colors. FPS, frame time and the frame time graph are RTSS's own measurements of the game. The GPU items need an NVIDIA card. Changes show within a few seconds.", "Um layout define quais itens aparecem, se dividem uma linha e como fica: o Estilo Steam é um número de FPS grande sobre rótulos cinza pequenos, o Benchmark tem seções e uma barra para cada núcleo da CPU. As caixas abaixo ainda ajustam os itens (a caixa fica vazia quando eles não correspondem mais a um layout). A cor dos rótulos usa as cores de texto do próprio RTSS. FPS, tempo de quadro e o gráfico do tempo de quadro são medições do próprio RTSS sobre o jogo. Os itens de GPU precisam de uma placa NVIDIA. As mudanças aparecem em poucos segundos.");
    public static string GvOsdLayoutName => L("RTSS overlay layout", "Layout do overlay do RTSS");
    public static string GvLabelColor => L("Label color", "Cor dos rótulos");
    public static string GvOsdLabelColorName => L("RTSS overlay label color", "Cor dos rótulos do overlay do RTSS");
    public static string GvFrameLimit => L("Frame limit", "Limite de quadros");
    public static string GvFrameLimitHelp => L("10 to 1000 FPS, saved on Enter or when you leave the box; empty keeps RTSS's own limit. Async keeps the strictest limit and the lowest latency; front edge sync gives the evenest frame presentation (flat frame times) at some latency; back edge sync evens out frame starts and behaves close to async; NVIDIA Reflex uses the driver's limiter (NVIDIA, Direct3D 11/12; works with DLSS frame generation; RTSS falls back to async elsewhere).", "10 a 1000 FPS, salvo com Enter ou ao sair da caixa; vazio mantém o limite do próprio RTSS. Async mantém o limite mais rígido e a menor latência; front edge sync dá a apresentação de quadros mais uniforme (tempos de quadro planos) com alguma latência; back edge sync uniformiza o início dos quadros e se comporta quase como async; NVIDIA Reflex usa o limitador do driver (NVIDIA, Direct3D 11/12; funciona com a geração de quadros do DLSS; nos outros casos o RTSS volta para async).");
    public static string GvRtssOwn => L("RTSS's own", "Do RTSS"); // a 90 px box
    public static string GvRtssFrameLimit => L("RTSS frame limit", "Limite de quadros do RTSS");
    public static string GvRtssLimiterMode => L("RTSS limiter mode", "Modo do limitador do RTSS");
    public static string GvPerGame => L("Per game", "Por jogo");
    public static string GvPerGameHelp => L("Each game gets its own limit in its own RTSS profile (a copy of the global one when it has none) while gamemode is on; the limit above stays for every other game. When gamemode turns off, the profile goes back as it was, or is removed if gamemode created it. Use the game's program name as Task Manager shows it. Both go into RTSS's global profile when gamemode turns on (changes here count from the next time) and are put back when it turns off, only if still as set. A game's own RTSS profile with settings of its own wins over the global one.", "Cada jogo recebe o próprio limite no próprio perfil do RTSS (uma cópia do global quando não tem um) enquanto o Gamemode está ligado; o limite acima continua para todos os outros jogos. Quando o Gamemode desliga, o perfil volta como estava, ou é removido se o Gamemode o criou. Use o nome do programa do jogo como o Gerenciador de Tarefas mostra. Os dois vão para o perfil global do RTSS quando o Gamemode liga (mudanças aqui valem a partir da próxima vez) e voltam quando ele desliga, só se ainda estiverem como foram definidos. O perfil próprio de um jogo no RTSS, com configurações próprias, tem prioridade sobre o global.");
    public static string GvGameFrameLimit => L("Frame limit of this game", "Limite de quadros deste jogo");
    public static string GvGameProgramName => L("Program name of the game", "Nome do programa do jogo");
    public static string GvDirectorIntro => L("What the thread director is doing with the game, live. It reads only; nothing here changes the game.", "O que o diretor de threads está fazendo com o jogo, ao vivo. Só lê; nada aqui muda o jogo.");
    public static string GvOpenGamemode => L("Open Gamemode", "Abrir o Gamemode");
    public static string GvGameLoad => L("Game load", "Carga do jogo");
    public static string GvCoreLegend => L("Game · Own core (one busy thread) · Free (kept for one) · Avoided (dashed)", "Jogo · Núcleo próprio (uma thread ocupada) · Livre (reservado para uma) · Evitado (tracejado)");
    public static string GvCores => L("Cores", "Núcleos");
    public static string GvSmoothed => L("smoothed over 1 s", "suavizado em 1 s");
    public static string GvGameThreads => L("Game threads", "Threads do jogo");
    public static string GvSwitchesPerSecond => L("Switches/s", "Trocas/s");
    public static string GvDecision => L("Decision", "Decisão");
    public static string GvLastDecisions => L("Last decisions", "Últimas decisões");
    public static string GvMovedOff => L("Moved off the game's cores", "Tirados dos núcleos do jogo");
    public static string GvPrioritiesLowered => L("Priorities lowered", "Prioridades reduzidas");
    public static string GvReplayIntro => L("KOS Engine keeps the last seconds in memory and saves them as an MP4 when you press the key. Only the GPU's own video encoder records; off, its process doesn't run. Nothing leaves this PC.", "O KOS Engine guarda os últimos segundos na memória e salva como MP4 quando a tecla é pressionada. Só o codificador de vídeo da própria GPU grava; desligado, o processo dele não roda. Nada sai deste PC.");
    public static string GvWhenItRecords => L("When it records", "Quando grava");
    public static string GvAllTheTime => L("All the time", "O tempo todo");
    public static string GvReplayLeaveOut => L("A game can be left out in the toolbox's Games page, in its panel.", "Um jogo pode ficar de fora na página Jogos do Toolbox, no painel dele.");
    public static string GvPicture => L("Picture", "Imagem");
    public static string GvResolution => L("Resolution", "Resolução");
    public static string GvReplayResolution => L("Replay resolution", "Resolução do replay");
    public static string GvFrameRate => L("Frame rate", "Taxa de quadros");
    public static string GvReplayFrameRate => L("Replay frame rate", "Taxa de quadros do replay");
    public static string GvReplayCodec => L("Replay codec", "Codec do replay");
    public static string GvQuality => L("Quality", "Qualidade");
    public static string GvReplayQuality => L("Replay quality", "Qualidade do replay");
    public static string GvReplayBitrate => L("Replay bitrate in Mbit/s", "Taxa de bits do replay em Mbit/s");
    public static string GvClipLength => L("Clip length", "Duração do clipe");
    public static string GvGameWindowOnly => L("Only the game's window (the whole monitor when no game is in front)", "Só a janela do jogo (o monitor inteiro quando nenhum jogo está em primeiro plano)");
    public static string GvSound => L("Sound", "Som");
    public static string GvWholeSound => L("The PC's whole sound", "Todo o som do PC");
    public static string GvOnlyThesePrograms => L("Only these programs", "Só estes programas");
    public static string GvNoProgramSound => L("No program sound", "Sem som de programas");
    public static string GvClear => L("Clear", "Limpar");
    public static string GvSoundProgramName => L("Program whose sound is recorded", "Programa cujo som é gravado");
    public static string GvReplayMic => L("Replay microphone", "Microfone do replay");
    public static string GvOutVolumeName => L("Program sound volume", "Volume do som dos programas");
    public static string GvMicVolumeName => L("Microphone volume", "Volume do microfone");
    public static string GvSeparateTracks => L("Separate sound tracks too (programs, microphone)", "Faixas de som separadas também (programas, microfone)");
    public static string GvClips => L("Clips", "Clipes");
    public static string GvDefault => L("Default", "Padrão");
    public static string GvChoose => L("Choose", "Escolher");
    public static string GvSavedTo => L("Saved to", "Salvo em");
    public static string GvKeepAtMost => L("Keep at most", "Manter no máximo");
    public static string GvClipLimitName => L("Clip folder limit in GB", "Limite da pasta de clipes em GB");
    public static string GvClipLimitUnit => L("GB of clips (the oldest go; 0 = no limit)", "GB de clipes (os mais antigos saem; 0 = sem limite)");
    public static string GvReplayOnOff => L("Replay on or off", "Ligar ou desligar o replay");
    public static string GvPanelIntro => L("A window of KOS Engine over the game, opened by its key: nothing is put into the game. It never takes the focus from the game, so a full-screen game stays in full screen. While it is open, arrows, Enter, Tab and Esc are its own (the game doesn't get them) and the mouse works on it; Esc or the key again closes it. Over a game in exclusive full screen it doesn't open and says why.", "Uma janela do KOS Engine sobre o jogo, aberta pela tecla dela: nada é colocado dentro do jogo. Ela nunca tira o foco do jogo, então um jogo em tela cheia continua em tela cheia. Enquanto está aberta, as setas, Enter, Tab e Esc são dela (o jogo não os recebe) e o mouse funciona nela; Esc ou a tecla de novo a fecha. Sobre um jogo em tela cheia exclusiva ela não abre e diz por quê.");
    public static string GvOpenOrClose => L("Open or close", "Abrir ou fechar");
    public static string GvPanelInCaptures => L("Screenshots and clips can show the panel", "Capturas de tela e clipes podem mostrar o painel");
    public static string GvWhatItShows => L("What it shows", "O que ele mostra");
    public static string GvColumns => L("Columns", "Colunas");
    public static string GvMoreHint => L("GPU priority, efficiency mode, boost, Windows settings", "Prioridade da GPU, modo de eficiência, boost, configurações do Windows");
    public static string GvRefreshIntervals => L("Refresh intervals", "Intervalos de atualização");
    public static string GvRefreshHelp => L("How often the engine looks for new programs. Lower reacts faster and uses a little more CPU.", "Com que frequência o engine procura programas novos. Menor reage mais rápido e usa um pouco mais de CPU.");
    public static string GvStart => L("Start", "Iniciar");
    public static string GvStop => L("Stop", "Parar");
    public static string GvStartWithWindows => L("Start with Windows (after sign-in)", "Iniciar com o Windows (depois do login)");
    public static string GvRecordSession => L("Record a session report during gamemode (CPU, memory, GPU and what interfered; shown on the toolbox's Stability page)", "Gravar um relatório da sessão durante o Gamemode (CPU, memória, GPU e o que atrapalhou; aparece na página Estabilidade do Toolbox)");
    public static string GvCloseHint => L("Closing this window keeps the rules running; exit from the tray icon to stop them. The engine needs no window and uses little memory.", "Fechar esta janela mantém as regras funcionando; saia pelo ícone da bandeja para pará-las. O engine não precisa de janela e usa pouca memória.");
    public static string GvShotsTip => L("Off by default on a Windows that isn't KOS, where these keys open the Snipping Tool.", "Desligado por padrão num Windows que não é o KOS, onde essas teclas abrem a Ferramenta de Captura.");
    public static string GvShotsName => L("Take screenshots with KOS Engine (the screen freezes; select, draw, copy or save)", "Tirar capturas de tela com o KOS Engine (a tela congela; selecione, desenhe, copie ou salve)");
    public static string GvRegion => L("Region", "Região");
    public static string GvShotKeysResetTip => L("Both keys back to Win+Shift+S and Print Screen", "As duas teclas de volta para Win+Shift+S e Print Screen");
    public static string GvWholeScreen => L("Whole screen", "Tela inteira");
    public static string GvFormat => L("Format", "Formato");
    public static string GvShotFormat => L("Screenshot format", "Formato da captura de tela");
    public static string GvShotKeysHint => L("Esc closes, Ctrl+C or Enter copies, Ctrl+S saves, Ctrl+Z undoes. Nothing leaves this PC.", "Esc fecha, Ctrl+C ou Enter copia, Ctrl+S salva, Ctrl+Z desfaz. Nada sai deste PC.");
    public static string GvProfileFile => L("Profile file", "Arquivo de perfil");
    public static string GvExport => L("Export", "Exportar");
    public static string GvProfileFileHint => L("Export saves the active profile to a file; Import adds a profile from one.", "Exportar salva o perfil ativo num arquivo; Importar adiciona um perfil de um arquivo.");
    public static string GvProcessorsFormat => L("Processors {0}", "Processadores {0}");
    public static string GvOffDelayFormat => L("Turn off {0} s after the last game closes", "Desligar {0} s depois que o último jogo fecha");
    public static string GvOutVolumeFormat => L("Program sound volume: {0} %", "Volume do som dos programas: {0} %");
    public static string GvMicVolumeFormat => L("Microphone volume: {0} %", "Volume do microfone: {0} %");
    public static string GvGuiIntervalFormat => L("Process list: {0} ms", "Lista de processos: {0} ms");
    public static string GvEngineIntervalFormat => L("Engine (tray): {0} ms", "Engine (bandeja): {0} ms");
    public static string GvStartModuleColon => L("Start module:", "Módulo de início:");
    public static string GvActionColon => L("Action:", "Ação:");
    public static string GvRuleMoreHint => L("Delay, power plan, CPU limiter, screen mode", "Atraso, plano de energia, limitador de CPU, modo de tela");
    public static string GvDelayColon => L("Delay:", "Atraso:");
    public static string GvDelayTip => L("Waits this long after the program starts, for games and anti-cheats that don't like changes while they load. Also the programs it opens, counted from their own start.", "Espera esse tempo depois que o programa abre, para jogos e anticheats que não gostam de mudanças enquanto carregam. Também os programas que ele abre, contando a partir da abertura de cada um.");
    public static string GvCpuPriorityColon => L("CPU Priority:", "Prioridade da CPU:");
    public static string GvIoPriorityColon => L("I/O Priority:", "Prioridade de E/S:");
    public static string GvMemoryPriorityColon => L("Memory Priority:", "Prioridade de memória:");
    public static string GvEfficiencyColon => L("Efficiency Mode:", "Modo de eficiência:");
    public static string GvBoostColon => L("Priority Boost:", "Aumento de prioridade:");
    public static string GvIdealColon => L("Ideal Processor:", "Processador ideal:");
    public static string GvAffinityColon => L("CPU Affinity:", "Afinidade da CPU:");
    public static string GvPowerPlanColon => L("Power Plan:", "Plano de energia:");
    public static string GvRulePlanTip => L("Switches to this plan while the program runs, and back to the previous one when its last copy closes. Gamemode's own plan wins while gamemode is on.", "Muda para este plano enquanto o programa roda, e volta ao anterior quando a última cópia dele fecha. O plano do próprio Gamemode tem prioridade enquanto o Gamemode está ligado.");
    public static string GvCpuLimiterColon => L("CPU Limiter:", "Limitador de CPU:");
    public static string GvCpuLimitTip => L("When the program uses more than this share of the whole CPU for that long, it loses that many processors (the highest-numbered) for a while, then gets them back.", "Quando o programa usa mais que esta parte da CPU inteira por esse tempo, ele perde essa quantidade de processadores (os de número mais alto) por um tempo, e depois os recebe de volta.");
    public static string GvForAtLeast => L("For at least", "Por pelo menos");
    public static string GvProcessorsTaken => L("Processors taken away", "Processadores retirados");
    public static string GvFor => L("For", "Por");
    public static string GvScreenModeColon => L("Screen Mode:", "Modo de tela:");
    public static string GvScreenModeTip => L("Main screen's resolution while the program runs (a stretched resolution for a game, for example); the saved mode comes back when it closes.", "Resolução da tela principal enquanto o programa roda (uma resolução esticada para um jogo, por exemplo); o modo salvo volta quando ele fecha.");
    public static string GvGpuPriorityColon => L("GPU Priority:", "Prioridade da GPU:");
    public static string GvGpuPriorityTip => L("The process's GPU scheduling priority (how the GPU scheduler orders its work against other programs'). Realtime needs administrator.", "A prioridade de agendamento de GPU do processo (como o agendador da GPU ordena o trabalho dele em relação ao de outros programas). Tempo real precisa de administrador.");
    public static string GvAlsoChildrenTip => L("A launcher's game, for example: programs this one opens get the same settings, unless they have a rule of their own.", "O jogo de um launcher, por exemplo: os programas que este abre recebem as mesmas configurações, a menos que tenham uma regra própria.");
    public static string GvSearchDescription => L("Search description", "Pesquisar descrição");
    public static string GvSearchModule => L("Search module", "Pesquisar módulo");

    // ==================== texts set in C# ====================
    // ---------- common words ----------
    public static string GcSaved => L("Saved.", "Salvo.");
    public static string GcDelete => L("Delete", "Excluir");
    public static string GcDeleted => L("Deleted.", "Excluído.");
    public static string GcDeleteAsk(string what) => L($"Delete {what}?", $"Excluir {what}?");
    public static string GcAlways => L("Always", "Sempre");
    public static string GcApplyNow => L("Apply Now", "Aplicar agora");
    public static string GcDontChange => L("Don't change", "Não mudar");
    public static string GcNoChange => L("(no change)", "(sem mudança)");
    public static string GcNone => L("None", "Nenhum");
    public static string GcAuto => L("Auto", "Automático");
    public static string GcSuspend => L("Suspend", "Suspender");
    public static string GcResume => L("Resume", "Retomar");
    public static string GcTerminate => L("Terminate", "Encerrar");
    public static string GcSuspended => L("Suspended", "Suspenso");
    public static string GcGame => L("Game", "Jogo");
    public static string GcNeverAGame => L("Never a game", "Nunca é jogo");
    public static string GcFolder => L("Folder", "Pasta");
    public static string GcMemory => L("Memory", "Memória");
    public static string GcAffinity => L("Affinity", "Afinidade");
    public static string GcDescription => L("Description", "Descrição");
    public static string GcModule => L("Module", "Módulo");
    public static string GcIdealCpu => L("Ideal CPU", "CPU ideal");
    public static string GcColIcon => L("Icon", "Ícone");
    public static string GcMemPriShort => L("MemPri", "PriMem");
    public static string GcCpuPriority => L("CPU Priority", "Prioridade da CPU");
    public static string GcIoPriority => L("I/O Priority", "Prioridade de E/S");
    public static string GcMemoryPriority => L("Memory Priority", "Prioridade de memória");
    public static string GcPriorityBoost => L("Priority Boost", "Aumento de prioridade");
    public static string GcEfficiencyMode => L("Efficiency Mode", "Modo de eficiência");
    public static string GcGpuPriority => L("GPU Priority", "Prioridade da GPU");
    public static string GcCpuAffinity => L("CPU Affinity", "Afinidade da CPU");
    public static string GcIdealProcessor => L("Ideal Processor", "Processador ideal");
    public static string GcAllCpus => L("All", "Todas");
    public static string GcNoneProcess => L("None (use the process's)", "Nenhuma (usar as do processo)");
    public static string GcCustom => L("Custom…", "Personalizar…");
    public static string GcMaskOption(string name) => L($"Mask: {name}", $"Máscara: {name}");
    public static string GcExeFilter => L("Programs (*.exe)|*.exe", "Programas (*.exe)|*.exe");
    public static string GcPathUnreadable => L("The program's path can't be read.", "Não foi possível ler o caminho do programa.");

    // ---------- priority and mode values (Labels) ----------
    public static string GcLvIdle => L("Idle", "Ociosa");
    public static string GcLvLowest => L("Lowest", "Mínima");
    public static string GcLvBelowNormal => L("Below normal", "Abaixo do normal");
    public static string GcLvAboveNormal => L("Above normal", "Acima do normal");
    public static string GcLvHighest => L("Highest", "Máxima");
    public static string GcLvTimeCritical => L("Time critical", "Tempo crítico");
    public static string GcLvHigh => L("High", "Alta");
    public static string GcLvRealtime => L("Realtime", "Tempo real");
    public static string GcLvVeryLow => L("Very low", "Muito baixa");
    public static string GcLvLow => L("Low", "Baixa");
    public static string GcLvMedium => L("Medium", "Média");
    // the narrow list columns
    public static string GcShBelowNormal => L("BelowNorm", "Abaixo");
    public static string GcShAboveNormal => L("AboveNorm", "Acima");
    public static string GcShVeryLow => L("VeryLow", "Muito baixa");
    // thread priorities (threads window)
    public static string GcTpBelowNormal => L("Below Normal", "Abaixo do normal");
    public static string GcTpAboveNormal => L("Above Normal", "Acima do normal");
    public static string GcTpTimeCritical => L("Time Critical", "Tempo crítico");

    // ---------- rule summary ----------
    public static string GcSumAfter(int seconds) => L($" (after {seconds} s)", $" (depois de {seconds} s)");
    public static string GcSumPriority(string value) => L($"Priority {value}", $"Prioridade {value}");
    public static string GcSumMemory(string value) => L($"Memory {value}", $"Memória {value}");
    public static string GcSumBoost(bool on) => on ? L("Boost on", "Boost ligado") : L("Boost off", "Boost desligado");
    public static string GcSumEfficiency(string value) => L($"Efficiency {value}", $"Eficiência {value}");
    public static string GcSumIdealCpu(int cpu) => L($"Ideal CPU {cpu}", $"CPU ideal {cpu}");
    public static string GcSumAffinity(string value) => L($"Affinity {value}", $"Afinidade {value}");
    public static string GcSumChildren => L("Also the programs it opens", "Também os programas que ele abre");
    public static string GcSumPlan(string plan) => L($"Plan {plan}", $"Plano {plan}");
    public static string GcSumLimit(int percent, int cores, int seconds) => L($"Limit above {percent} %: −{cores} CPU for {seconds} s", $"Limite acima de {percent} %: −{cores} CPU por {seconds} s");
    public static string GcSumScreen(string mode) => L($"Screen {mode}", $"Tela {mode}");

    // ---------- sidebar, status bar ----------
    public static string GcSecProcesses => L("Processes", "Processos");
    public static string GcSecRules => L("Rules", "Regras");
    public static string GcSecMasks => L("CPU masks", "Máscaras de CPU");
    public static string GcEngineNoRules => L("Rules aren't applied.", "As regras não são aplicadas.");
    public static string GcEngineStartsWithWindows => L("In the tray. Starts with Windows.", "Na bandeja. Inicia com o Windows.");
    public static string GcEngineNoStart => L("In the tray. Doesn't start with Windows.", "Na bandeja. Não inicia com o Windows.");
    public static string GcCounts(int processes, int threads, long handles) => L($"Processes  {processes}     Threads  {threads}     Handles  {handles}", $"Processos  {processes}     Threads  {threads}     Handles  {handles}");
    public static string GcMemoryText(string value) => L($"Memory  {value}", $"Memória  {value}");
    public static string GcErrorTitle => L("Something went wrong", "Algo deu errado");
    public static string GcErrorDetails(string message, string folder) => L($"{message}\n\nDetails are in the log: {folder}", $"{message}\n\nOs detalhes estão no log: {folder}");

    // ---------- applying now (process list, menus, details panel) ----------
    public static string GcAppliedToProcesses(int count) => count == 1 ? L($"Applied to {count} process.", $"Aplicado a {count} processo.") : L($"Applied to {count} processes.", $"Aplicado a {count} processos.");
    public static string GcEndNowAsk(string name, int pid) => L($"End {name} ({pid}) now? Unsaved work in it is lost.", $"Encerrar {name} ({pid}) agora? O trabalho não salvo nele será perdido.");
    public static string GcFreezeAsk(string name, int pid) => L($"Freeze {name} ({pid})? It stays frozen until you resume it.", $"Congelar {name} ({pid})? Ele fica congelado até ser retomado.");
    public static string GcResumed(string name) => L($"{name} resumed.", $"{name} retomado.");
    public static string GcAlwaysTerminate => L("Always terminate", "Sempre encerrar");
    public static string GcAlwaysTerminateAsk(string programs) => L($"{programs} will be ended every time it starts while this profile is active.", $"{programs} será encerrado toda vez que abrir enquanto este perfil estiver ativo.");
    public static string GcCreateRule => L("Create rule", "Criar regra");
    public static string GcRuleSavedFor(string names) => L($"Rule saved for {names}.", $"Regra salva para {names}.");
    public static string GcOpenFileLocation => L("Open File Location", "Abrir local do arquivo");
    public static string GcProperties => L("Properties", "Propriedades");
    public static string GcWindowsSettingsMenu => L("Windows Settings", "Configurações do Windows");
    public static string GcAllPrograms => L("All programs…", "Todos os programas…");
    public static string GcUseBuiltIn => L("Use the built-in list", "Usar a lista embutida");
    public static string GcAddAsGame => L("Add as a game", "Adicionar como jogo");
    public static string GcGpuRealtimeTitle => L("Realtime GPU priority", "Prioridade de GPU em tempo real");
    public static string GcGpuRealtimeText => L("A program at Realtime GPU priority runs ahead of the desktop compositor: a busy one can freeze the screen until it stops. Use High unless you know you need it.",
        "Um programa com prioridade de GPU em Tempo real roda à frente do compositor da área de trabalho: um programa ocupado pode congelar a tela até parar. Use Alta, a não ser que saiba que precisa disso.");
    public static string GcRealtimeTitle => L("Realtime priority", "Prioridade em tempo real");
    public static string GcRealtimeText => L("Realtime runs ahead of the mouse, keyboard and disk drivers: a busy program can freeze Windows. Use High unless you know you need it.",
        "Tempo real roda à frente dos drivers de mouse, teclado e disco: um programa ocupado pode congelar o Windows. Use Alta, a não ser que saiba que precisa disso.");
    public static string GcUseRealtime => L("Use Realtime", "Usar Tempo real");

    // ---------- details panel ----------
    public static string GcServiceSuffix(string service) => L($"{service} (service)", $"{service} (serviço)");
    public static string GcProcessCount(int count) => L($"{count} processes", $"{count} processos");
    public static string GcOwnCoreLines(string threads) => L($"Own core:{Environment.NewLine}{threads}", $"Núcleo próprio:{Environment.NewLine}{threads}");
    public static string GcDirectedNoOwn => L("Directed: no thread has a core of its own yet", "Dirigido: nenhuma thread tem núcleo próprio ainda");
    public static string GcAffinityValue(string value) => L($"Affinity: {value}", $"Afinidade: {value}");
    public static string GcOneProcessorStays => L("At least one processor stays on.", "Pelo menos um processador fica ligado.");
    public static string GcApplyEveryTime(string name) => L($"Apply every time {name} starts", $"Aplicar toda vez que {name} abrir");
    public static string GcApplyEveryTimeThey => L("Apply every time they start", "Aplicar toda vez que abrirem");
    public static string GcRuleNote(string profile, bool gamemode) => L($"In the {profile} profile. Applied every time it starts{(gamemode ? " while gamemode is on" : "")}.",
        $"No perfil {profile}. Aplicado toda vez que abre{(gamemode ? " enquanto o Gamemode está ligado" : "")}.");
    public static string GcChangesLast => L("Changes here last until the process closes.", "As mudanças aqui duram até o processo fechar.");
    public static string GcRemoveRuleTitle => L("Remove the rule", "Remover a regra");
    public static string GcRemoveRuleText => L("The rule also has settings this panel doesn't show (in Rules). Removing it removes them too.", "A regra também tem configurações que este painel não mostra (em Regras). Removê-la remove essas também.");
    public static string GcRuleRemovedFor(string names) => L($"Rule removed for {names}.", $"Regra removida para {names}.");
    public static string GcHasGamemodeRule(string exe) => L($"{exe} already has a gamemode rule: change or remove it in Gamemode.", $"{exe} já tem uma regra do Gamemode: mude ou remova em Gamemode.");
    public static string GcHasRule(string exe) => L($"{exe} already has a rule in Rules: change or remove it there.", $"{exe} já tem uma regra em Regras: mude ou remova lá.");
    public static string GcAppliedWhileGamemode(string programs) => L($"{programs}: applied only while gamemode is on.", $"{programs}: aplicado só enquanto o Gamemode está ligado.");
    public static string GcAppliedEveryTime(string programs) => L($"{programs}: applied every time it starts.", $"{programs}: aplicado toda vez que abre.");

    // ---------- Director page ----------
    public static string GcDirTitle(string game) => L($"Directing {game}", $"Dirigindo {game}");
    public static string GcDirWaiting => L("Waiting for a game", "Esperando um jogo");
    public static string GcDirSubtitle(string game, int pid, string since) => L($"{game} · pid {pid} · for {since}", $"{game} · pid {pid} · há {since}");
    public static string GcDirSummary(string cores, bool widened, int own, string load) => L(
        $"Game on CPU {cores}{(widened ? " (widened to all cores)" : "")} · {own} busiest thread(s) on their own core · game load {load}",
        $"Jogo na CPU {cores}{(widened ? " (ampliado para todos os núcleos)" : "")} · {own} thread(s) mais ocupada(s) em núcleo próprio · carga do jogo {load}");
    public static string GcDirIdleSummary => L("When gamemode is on and a listed game runs, its busiest threads get a core of their own; other programs move off the game's cores.",
        "Quando o Gamemode está ligado e um jogo da lista roda, as threads mais ocupadas dele ganham um núcleo próprio; os outros programas saem dos núcleos do jogo.");
    public static string GcDirNarrows(string at, string seconds, string soFar) => L($"Narrows back below {at} for {seconds} s ({soFar} s so far)", $"Volta a reduzir abaixo de {at} por {seconds} s ({soFar} s até agora)");
    public static string GcDirWidens(string at, string seconds, string soFar) => L($"Widens to all cores at {at} for {seconds} s ({soFar} s so far)", $"Amplia para todos os núcleos em {at} por {seconds} s ({soFar} s até agora)");
    public static string GcDirNoName => L("(no name)", "(sem nome)");
    public static string GcDirTimeCriticalThreads(int threads) => L($" · {threads} time-critical thread(s)", $" · {threads} thread(s) time-critical");
    public static string GcDirIdle => L("idle", "ocioso");
    public static string GcDirOwnTile(int? tid) => L($"Own core · thread {tid}", $"Núcleo próprio · thread {tid}");
    public static string GcDirFreeTile => L("Kept for a busy thread", "Reservado para uma thread ocupada");
    public static string GcDirAvoidedTile => L("Game · no own core here", "Jogo · sem núcleo próprio aqui");
    public static string GcDirOtherTile => L("Other programs", "Outros programas");

    // ---------- rules ----------
    public static string GcServiceRow(string name) => L($"Service: {name}", $"Serviço: {name}");
    public static string GcTheRuleFor(string exe) => L($"the rule for {exe}", $"a regra de {exe}");
    public static string GcTheServiceRule(string name) => L($"the rule for the service {name}", $"a regra do serviço {name}");
    public static string GcThisThreadRule => L("this thread rule", "esta regra de thread");
    public static string GcRuleForSaved(string exe) => L($"Rule for {exe} saved.", $"Regra de {exe} salva.");
    public static string GcRulesSavedForPrograms(int count) => L($"Rules saved for {count} program(s).", $"Regras salvas para {count} programa(s).");
    public static string GcEnterServiceName => L("Enter the service name (as in services.msc → Service name).", "Digite o nome do serviço (como em services.msc → Nome do serviço).");
    public static string GcRuleExistsFor(string name) => L($"There's already a rule for {name}.", $"Já existe uma regra para {name}.");
    public static string GcRuleGone(string exe) => L($"The rule for {exe} no longer exists.", $"A regra de {exe} não existe mais.");
    public static string GcServiceRuleSaved(string service) => L($"Service rule for {service} saved.", $"Regra do serviço {service} salva.");
    public static string GcThreadRuleSaved => L("Thread rule saved.", "Regra de thread salva.");

    // ---------- rule editor (RuleDialog) ----------
    public static string GcAddProcessRule => L("Add Process Rule", "Adicionar regra de processo");
    public static string GcEditRule(string exe) => L($"Edit Rule: {exe}", $"Editar regra: {exe}");
    public static string GcProcessNameLabel => L("Process name:", "Nome do processo:");
    public static string GcAddServiceRule(string exe) => L($"Add Service Rule ({exe})", $"Adicionar regra de serviço ({exe})");
    public static string GcEditServiceRule(string service) => L($"Edit Service Rule: {service}", $"Editar regra de serviço: {service}");
    public static string GcServiceNameLabel => L("Service name:", "Nome do serviço:");
    public static string GcAddThreadRule(string exe) => L($"Add Thread Rule ({exe})", $"Adicionar regra de thread ({exe})");
    public static string GcEditThreadRule(string exe) => L($"Edit Thread Rule ({exe})", $"Editar regra de thread ({exe})");
    public static string GcDescriptionLabel => L("Description:", "Descrição:");
    public static string GcPriorityLabel => L("Priority:", "Prioridade:");
    public static string GcApplySettings => L("Apply settings", "Aplicar configurações");
    public static string GcAboveCpu(int percent) => L($"Above {percent} % of the CPU", $"Acima de {percent} % da CPU");
    public static string GcForSeconds(int seconds) => L($"for {seconds} s", $"por {seconds} s");

    // ---------- CPU picker, add rules from open programs ----------
    public static string GcPickProcessor => L("Pick at least one processor.", "Escolha pelo menos um processador.");
    public static string GcMaskNameNeeded => L("Give the mask a name (up to 40 characters).", "Dê um nome à máscara (até 40 caracteres).");
    public static string GcMaskNameColon => L("The name can't have \":\".", "O nome não pode ter \":\".");
    public static string GcMaskExists => L("There's already a mask with this name.", "Já existe uma máscara com esse nome.");
    public static string GcTickProgram => L("Tick at least one program.", "Marque pelo menos um programa.");

    // ---------- threads window ----------
    public static string GcProcessEnded => L("The process has ended.", "O processo terminou.");
    public static string GcTerminateThread => L("Terminate thread", "Encerrar thread");
    public static string GcEndThreadsAsk(int count, string exe) => L($"End {count} thread(s) of {exe}? The program will probably crash or misbehave.", $"Encerrar {count} thread(s) de {exe}? O programa provavelmente vai travar ou se comportar mal.");
    public static string GcAppliedToThreads(int count) => L($"Applied to {count} thread(s).", $"Aplicado a {count} thread(s).");
    public static string GcResumedDone => L("Resumed.", "Retomado.");
    public static string GcThreadNoKey => L("A thread without a description or start module can't get a rule.", "Uma thread sem descrição nem módulo inicial não pode ter regra.");
    public static string GcThreadRuleSavedFor(string exe) => L($"Thread rule saved for {exe}.", $"Regra de thread salva para {exe}.");
    public static string GcThreadRuleSavedList(string threads) => L($"Thread rule saved: {threads}.", $"Regra de thread salva: {threads}.");

    // ---------- gamemode: programs it opens, hotkeys, masks, profiles ----------
    public static string GcPhaseHintOn => L("While gamemode is on, these rules replace the profile's rules for the same program. Programs below open when it turns on.",
        "Enquanto o Gamemode está ligado, estas regras substituem as regras do perfil para o mesmo programa. Os programas abaixo abrem quando ele liga.");
    public static string GcPhaseHintOff => L("When gamemode turns off, these rules are applied once to the programs that are open. Programs below open when it turns off.",
        "Quando o Gamemode desliga, estas regras são aplicadas uma vez aos programas que estão abertos. Os programas abaixo abrem quando ele desliga.");
    public static string GcConfigUnreadable(string error) => L($"The configuration can't be read: {error}", $"Não foi possível ler a configuração: {error}");
    public static string GcStartRow(string file) => L($"Start: {file}", $"Iniciar: {file}");
    public static string GcFromTheList(string file) => L($"\"{file}\" from the list", $"\"{file}\" da lista");
    public static string GcProgramToOpen => L("Program to open", "Programa a abrir");
    public static string GcArguments => L("Arguments", "Argumentos");
    public static string GcArgumentsFor(string file) => L($"Arguments for {file} (optional).", $"Argumentos para {file} (opcional).");
    public static string GcAdded(string file) => L($"{file} added.", $"{file} adicionado.");
    public static string GcPressKeys => L("Press the new shortcut… (Esc cancels)", "Pressione o novo atalho… (Esc cancela)");
    public static string GcUseModifier => L("Use at least one of Ctrl, Alt, Shift or Win with the key.", "Use pelo menos um de Ctrl, Alt, Shift ou Win com a tecla.");
    public static string GcHotkeyReset => L("Hotkey reset to Ctrl+Shift+G.", "Atalho redefinido para Ctrl+Shift+G.");
    public static string GcKillswitchHotkeyReset => L("Killswitch hotkey reset to Ctrl+Shift+K.", "Atalho do bloqueio total redefinido para Ctrl+Shift+K.");
    public static string GcKillswitchHotkeySaved => L("Killswitch hotkey saved.", "Atalho do bloqueio total salvo.");
    public static string GcScreenshotKeySaved => L("Screenshot key saved.", "Atalho de captura de tela salvo.");
    public static string GcSaveClipKeySaved => L("Save clip key saved.", "Atalho de salvar clipe salvo.");
    public static string GcReplayKeySaved => L("Replay on/off key saved.", "Atalho de ligar/desligar o replay salvo.");
    public static string GcPanelKeySaved => L("Quick panel key saved.", "Atalho do painel rápido salvo.");
    public static string GcHotkeySaved => L("Hotkey saved.", "Atalho salvo.");
    public static string GcEngineStarted => L("Engine started.", "Engine iniciado.");
    public static string GcEngineStopped => L("Engine stopped: rules aren't applied until it starts again.", "Engine parado: as regras não são aplicadas até ele iniciar de novo.");
    public static string GcTheMask(string name) => L($"the mask \"{name}\"", $"a máscara \"{name}\"");
    public static string GcNewMask => L("New mask", "Nova máscara");
    public static string GcEditMask => L("Edit mask", "Editar máscara");
    public static string GcMaskSaved(string name) => L($"Mask \"{name}\" saved.", $"Máscara \"{name}\" salva.");
    public static string GcNewProfile => L("New profile", "Novo perfil");
    public static string GcDuplicateProfile => L("Duplicate profile", "Duplicar perfil");
    public static string GcProfileNameAsk => L("Name of the profile.", "Nome do perfil.");
    public static string GcProfileCopyName(string profile) => L($"{profile} copy", $"Cópia de {profile}");
    public static string GcProfileNumber(int number) => L($"Profile {number}", $"Perfil {number}");
    public static string GcProfileCreated(string name) => L($"Profile \"{name}\" created and active.", $"Perfil \"{name}\" criado e ativo.");
    public static string GcRenameProfile => L("Rename profile", "Renomear perfil");
    public static string GcNewProfileNameAsk => L("New name of the profile.", "Novo nome do perfil.");
    public static string GcProfileRenamed => L("Profile renamed.", "Perfil renomeado.");
    public static string GcOnlyProfile => L("The only profile can't be deleted.", "O único perfil não pode ser excluído.");
    public static string GcDeleteProfile => L("Delete profile", "Excluir perfil");
    public static string GcDeleteProfileAsk(string name) => L($"Delete the profile \"{name}\" and its rules?", $"Excluir o perfil \"{name}\" e as regras dele?");
    public static string GcProfileDeleted => L("Profile deleted.", "Perfil excluído.");
    public static string GcNameLength => L("Use 1 to 60 characters.", "Use de 1 a 60 caracteres.");
    public static string GcProfileExists => L("There's already a profile with this name.", "Já existe um perfil com esse nome.");
    public static string GcExportProfile => L("Export profile", "Exportar perfil");
    public static string GcProfileFilter => L("Governor profile (*.json)|*.json", "Perfil do Governor (*.json)|*.json");
    public static string GcProfileExported(string file) => L($"Profile exported to {file}.", $"Perfil exportado para {file}.");
    public static string GcExportFailed(string error) => L($"Export failed: {error}", $"Falha ao exportar: {error}");
    public static string GcImportProfile => L("Import profile", "Importar perfil");
    public static string GcFileUnreadable(string error) => L($"The file can't be read: {error}", $"Não foi possível ler o arquivo: {error}");
    /// <summary>What an imported profile opens and ends (null = none), before it is accepted.</summary>
    public static string GcImportAsk(string? starts, string? kills) => L(
        $"This profile{(starts is null ? "" : $" opens these programs with gamemode: {starts}")}{(starts is not null && kills is not null ? " and" : "")}{(kills is null ? "" : $" ends these programs: {kills}")}. Import it?",
        $"Este perfil{(starts is null ? "" : $" abre estes programas com o Gamemode: {starts}")}{(starts is not null && kills is not null ? " e" : "")}{(kills is null ? "" : $" encerra estes programas: {kills}")}. Importar?");
    public static string GcImport => L("Import", "Importar");
    public static string GcImportCancelled => L("Import cancelled.", "Importação cancelada.");
    public static string GcProfileImported(string name) => L($"Profile \"{name}\" imported. Pick it in the profile menu to use it.", $"Perfil \"{name}\" importado. Escolha-o no menu de perfis para usá-lo.");
    public static string GcNewProfileMenu => L("New profile…", "Novo perfil…");
    public static string GcDuplicateMenu => L("Duplicate…", "Duplicar…");
    public static string GcRenameMenu => L("Rename…", "Renomear…");

    // ---------- automatic gamemode, game list ----------
    public static string GcAutoGamemode(bool on) => on ? L("Automatic gamemode on.", "Gamemode automático ligado.") : L("Automatic gamemode off.", "Gamemode automático desligado.");
    public static string GcGameListText(int games, int never) =>
        L($"Built-in list: {games} games; {never} programs are never treated as games (launchers, browsers, tools). ", $"Lista embutida: {games} jogos; {never} programas nunca são tratados como jogos (launchers, navegadores, ferramentas). ")
        + L("Right-click a process › Gamemode to change it.", "Clique com o botão direito num processo › Gamemode para mudar isso.");
    public static string GcGameOn(string program) => L($"{program} turns gamemode on when it starts.", $"{program} liga o Gamemode quando abre.");
    public static string GcGameNever(string program) => L($"{program} is never treated as a game.", $"{program} nunca é tratado como jogo.");
    public static string GcGameBuiltIn(string program) => L($"{program} follows the built-in list again.", $"{program} segue a lista embutida de novo.");
    public static string GcSourceBuiltIn => L("Built-in", "Embutido");
    public static string GcSourceChanged => L("Changed by you", "Mudado por você");
    public static string GcSourceAdded => L("Added by you", "Adicionado por você");
    public static string GcGameListStatus(int shown, int total, int games, int never, int mine) => L(
        $"Showing {shown} of {total} · {games} games, {never} never a game, {mine} changed by you · right-click a row to change it",
        $"Mostrando {shown} de {total} · {games} jogos, {never} nunca é jogo, {mine} mudados por você · clique com o botão direito numa linha para mudar");
    public static string GcAddGame => L("Add game", "Adicionar jogo");
    public static string GcAddGameAsk => L("Program name of the game (as in Task Manager › Details), like game.exe.", "Nome do programa do jogo (como no Gerenciador de Tarefas › Detalhes), como game.exe.");

    // ---------- Windows settings for games ----------
    public static string GcAnyFolder => L("Any folder (network priority only)", "Qualquer pasta (só prioridade de rede)");
    public static string GcNetworkPriority => L("Network priority", "Prioridade de rede");
    public static string GcFullscreenOptOff => L("Fullscreen opt. off", "Sem otim. tela cheia");
    public static string GcHighPerfGpu => L("High-perf. GPU", "GPU de alto desemp.");
    public static string GcGsUnreadable(string error) => L($"The settings couldn't be read: {error}", $"Não foi possível ler as configurações: {error}");
    public static string GcGsNone => L("No program has any of these settings. Add one, or right-click a process › Windows Settings.", "Nenhum programa tem alguma dessas configurações. Adicione um, ou clique com o botão direito num processo › Configurações do Windows.");
    public static string GcProgramCount(int count) => L($"{count} program(s).", $"{count} programa(s).");
    public static string GcGsReadBack(string program, string setting, bool on) => L($"{program}: Windows reads {setting} back as {(on ? "off" : "on")}.", $"{program}: o Windows lê {setting} de volta como {(on ? "desligado" : "ligado")}.");
    public static string GcGsNotChanged(string program, string setting, string error) => L($"{program}: {setting} wasn't changed: {error}", $"{program}: {setting} não foi alterado: {error}");
    public static string GcGsDscp => L("network priority (DSCP 46)", "prioridade de rede (DSCP 46)");
    public static string GcGsFse => L("fullscreen optimizations off", "otimizações de tela cheia desligadas");
    public static string GcGsGpu => L("high-performance GPU", "GPU de alto desempenho");
    public static string GcGsDone(string program, string setting, bool on, bool nextStart) => L(
        $"{program}: {setting} {(on ? "on" : "off")}" + (nextStart ? " (takes effect the next time it starts)" : "") + ".",
        $"{program}: {setting} {(on ? "ligado" : "desligado")}" + (nextStart ? " (vale na próxima vez que abrir)" : "") + ".");
    public static string GcChooseGameProgram => L("Choose the game's program", "Escolher o programa do jogo");
    public static string GcTickWhat(string program) => L($"{program}: tick what it should have.", $"{program}: marque o que ele deve ter.");
    public static string GcAllThreeOff(string program) => L($"{program}: all three off.", $"{program}: os três desligados.");

    // ---------- screenshots ----------
    public static string GcScreenshots(bool on) => on ? L("Screenshots on: KOS Engine takes the keys.", "Capturas de tela ligadas: o KOS Engine fica com os atalhos.") : L("Screenshots off.", "Capturas de tela desligadas.");
    public static string GcScreenshotsDefaultFolder => L("Pictures\\Screenshots", "Imagens\\Capturas de Tela");
    public static string GcScreenshotsGoTo(string folder) => L($"Screenshots go to {folder}.", $"As capturas de tela vão para {folder}.");
    public static string GcScreenshotsSavedAs(string format) => L($"Screenshots are saved as {format}.", $"As capturas de tela são salvas como {format}.");
    public static string GcScreenshotKeysReset => L("Screenshot keys reset to Win+Shift+S and Print Screen.", "Atalhos de captura de tela redefinidos para Win+Shift+S e Print Screen.");
    public static string GcScreenshotFolder => L("Folder for screenshots", "Pasta das capturas de tela");

    // ---------- quick panel ----------
    public static string GcPanelShows(string part, bool shown) => shown ? L($"The panel shows {part}.", $"O painel mostra {part}.") : L($"The panel doesn't show {part}.", $"O painel não mostra {part}.");
    public static string GcPartGamemodeHelp => L("Its switch", "A chave dele");
    public static string GcPartProfileHelp => L("The active Governor profile", "O perfil ativo do Governor");
    public static string GcPartFpsHelp => L("Gamemode's RTSS frame limit (with RTSS)", "O limite de quadros do RTSS do Gamemode (com o RTSS)");
    public static string GcPartVolumeHelp => L("The default output's volume and mute", "O volume e o mudo da saída padrão");
    public static string GcPartApps => L("Programs' volume", "Volume dos programas");
    public static string GcPartAppsHelp => L("Up to 5 programs playing sound", "Até 5 programas tocando som");
    public static string GcPartOutput => L("Sound output", "Saída de som");
    public static string GcPartOutputHelp => L("The default output", "A saída padrão");
    public static string GcPartReadings => L("Readings", "Leituras");
    public static string GcPartReadingsHelp => L("FPS (RTSS), CPU and GPU load and temperature", "FPS (RTSS), carga e temperatura da CPU e da GPU");
    public static string GcPartClipHelp => L("The instant replay's last seconds", "Os últimos segundos do replay instantâneo");
    public static string GcPartScreenshotHelp => L("Saved where screenshots go", "Salva onde vão as capturas de tela");
    public static string GcPartDeckHelp => L("Up to 6 of the toolbox's Settings › Phone › Stream Deck buttons", "Até 6 botões de Configurações › Celular › Stream Deck do Toolbox");
    public static string GcPartGpuHelp => L("The toolbox's gamemode GPU profile, on or back", "O perfil de GPU do Gamemode do Toolbox, ligar ou voltar");
    public static string GcPanelOn(string key) => L($"Quick panel on: {key} opens it.", $"Painel rápido ligado: {key} abre o painel.");
    public static string GcPanelOff => L("Quick panel off: its key is free.", "Painel rápido desligado: o atalho dele está livre.");
    public static string GcPanelInCaptures(bool shown) => shown ? L("Screenshots and clips can show the panel.", "Capturas de tela e clipes podem mostrar o painel.") : L("Screenshots and clips leave the panel out.", "Capturas de tela e clipes deixam o painel de fora.");

    // ---------- instant replay ----------
    public static string GcReplayDefaultFolder => L("Videos\\KOS Replays", "Vídeos\\KOS Replays");
    public static string GcClipsGoTo(string folder) => L($"Clips go to {folder}.", $"Os clipes vão para {folder}.");
    public static string GcNoProgramsChosenDone => L("No programs chosen.", "Nenhum programa escolhido.");
    public static string GcNoProgramsChosen => L("No programs chosen", "Nenhum programa escolhido");
    public static string GcCheckFailed => L("The check failed.", "A verificação falhou.");
    public static string GcCheckingEncoder => L("Checking this GPU's encoder…", "Verificando o codificador desta GPU…");
    public static string GcUnavailable(string why) => L($"Unavailable: {why}", $"Indisponível: {why}");
    public static string GcEncoder(string encoders) => L($"Encoder: {encoders}", $"Codificador: {encoders}");
    public static string GcEncoderChecking => L("The GPU's encoder is still being checked.", "O codificador da GPU ainda está sendo verificado.");
    public static string GcReplayOnGamemode => L("Instant replay on: it records while gamemode is on.", "Replay instantâneo ligado: grava enquanto o Gamemode está ligado.");
    public static string GcReplayOnNow => L("Instant replay on: it records now.", "Replay instantâneo ligado: grava agora.");
    public static string GcReplayOff => L("Instant replay off: KosReplay.exe isn't running.", "Replay instantâneo desligado: o KosReplay.exe não está em execução.");
    public static string GcReplayWhenGamemode => L("The replay records while gamemode is on.", "O replay grava enquanto o Gamemode está ligado.");
    public static string GcReplayWhenAlways => L("The replay records all the time while it is on.", "O replay grava o tempo todo enquanto está ligado.");
    public static string GcClipsRecordedAt(string resolution) => L($"Clips are recorded at {resolution}.", $"Os clipes são gravados em {resolution}.");
    public static string GcClipsFps(int fps) => L($"Clips are recorded at {fps} FPS.", $"Os clipes são gravados a {fps} FPS.");
    public static string GcClipsEncodedAs(string codec) => L($"Clips are encoded as {codec}.", $"Os clipes são codificados em {codec}.");
    public static string GcQualityLow => L("Low", "Baixa");
    public static string GcQualityMedium => L("Medium", "Média");
    public static string GcQualityHigh => L("High", "Alta");
    public static string GcQualityCustom => L("Custom bitrate", "Bitrate personalizado");
    public static string GcReplayQuality(string quality) => L($"Replay quality: {quality}.", $"Qualidade do replay: {quality}.");
    public static string GcEnterBitrate => L("Enter the bitrate in Mbit/s, like 20.", "Digite o bitrate em Mbit/s, como 20.");
    public static string GcReplayBitrate(string mbps) => L($"Replay bitrate: {mbps} Mbit/s.", $"Bitrate do replay: {mbps} Mbit/s.");
    public static string GcReplayBitrateText(string mbps, long mb, string length) => L($"{mbps} Mbit/s · about {mb} MB of memory for {length}", $"{mbps} Mbit/s · cerca de {mb} MB de memória para {length}");
    public static string GcClipLength(string length) => L($"Clip length: {length}", $"Duração do clipe: {length}");
    public static string GcOnlyGame(bool only) => only ? L("Only the game's window is recorded (the monitor when none is in front).", "Só a janela do jogo é gravada (o monitor quando nenhuma está em primeiro plano).") : L("The whole monitor is recorded.", "O monitor inteiro é gravado.");
    public static string GcNoSound => L("No program sound is recorded.", "Nenhum som de programa é gravado.");
    public static string GcSystemSound => L("The PC's whole sound is recorded.", "Todo o som do PC é gravado.");
    public static string GcAddProgramFirst => L("Add a program first: pick one playing sound, or type its name (game.exe).", "Adicione um programa primeiro: escolha um que esteja tocando som ou digite o nome dele (game.exe).");
    public static string GcAppsSound => L("Only the chosen programs' sound is recorded.", "Só o som dos programas escolhidos é gravado.");
    public static string GcAppSoundAdded(string program) => L($"{program}'s sound can be recorded.", $"O som de {program} pode ser gravado.");
    public static string GcDefaultMic => L("Windows' default microphone", "Microfone padrão do Windows");
    public static string GcChosenMicGone => L("The chosen microphone (not connected)", "O microfone escolhido (não conectado)");
    public static string GcMicOff => L("The microphone isn't recorded.", "O microfone não é gravado.");
    public static string GcMicOn(string mic) => L($"The replay records {mic}.", $"O replay grava {mic}.");
    public static string GcSeparateTracks(bool on) => on ? L("Clips also get the sound in separate tracks.", "Os clipes também recebem o som em faixas separadas.") : L("Clips get one mixed sound track.", "Os clipes recebem uma só faixa de som mixada.");
    public static string GcClipFolder => L("Folder for clips", "Pasta dos clipes");
    public static string GcClipFolderFull => L("The clip folder must be a full local path, like D:\\Clips.", "A pasta dos clipes deve ser um caminho local completo, como D:\\Clips.");
    public static string GcEnterLimit => L("Enter the limit in GB (0 for none).", "Digite o limite em GB (0 para nenhum).");
    public static string GcClipsKept(int gb) => gb == 0 ? L("Old clips are never deleted.", "Clipes antigos nunca são excluídos.") : L($"The oldest clips go when the folder's clips pass {gb} GB.", $"Os clipes mais antigos saem quando os clipes da pasta passam de {gb} GB.");

    // ---------- RTSS, timer, cores, start with Windows ----------
    public static string GcTypeGameName => L("Type the program name of the game, for example game.exe (letters, digits, spaces and . _ ( ) - only).", "Digite o nome do programa do jogo, por exemplo game.exe (só letras, dígitos, espaços e . _ ( ) -).");
    public static string GcTypeFrameLimit => L("Type the frame limit as a whole number of FPS, 10 to 1000.", "Digite o limite de quadros como um número inteiro de FPS, de 10 a 1000.");
    public static string GcGameFps(string exe, int fps) => L($"{exe}: {fps} FPS while gamemode is on.", $"{exe}: {fps} FPS enquanto o Gamemode está ligado.");
    public static string GcGameFpsRemoved(string exe) => L($"{exe}'s frame limit removed.", $"Limite de quadros de {exe} removido.");
    public static string GcLimiterOwn => L("RTSS's own setting", "Configuração do próprio RTSS");
    public static string GcLimiterOwnHelp => L("Leave the mode as RTSS has it.", "Deixa o modo como o RTSS tem.");
    public static string GcLimiterAsyncHelp => L("Strictest limit, lowest latency.", "Limite mais rígido, menor latência.");
    public static string GcLimiterFrontHelp => L("Most even frame times, some latency.", "Tempos de quadro mais regulares, alguma latência.");
    public static string GcLimiterBackHelp => L("Even frame starts, close to async.", "Inícios de quadro regulares, perto do async.");
    public static string GcLimiterReflexHelp => L("Driver limiter (D3D11/12, works with DLSS FG).", "Limitador do driver (D3D11/12, funciona com DLSS FG).");
    public static string GcRtssNotInstalled => L("Not installed", "Não instalado");
    public static string GcRtssRunning => L("Installed · running", "Instalado · em execução");
    public static string GcRtssNotRunning => L("Installed · not running", "Instalado · parado");
    public static string GcTimerOff => L("Off (Windows decides)", "Desligado (o Windows decide)");
    public static string GcWhileGamemode => L("While gamemode is on", "Enquanto o Gamemode está ligado");
    public static string GcTimerLeft => L("Timer resolution left to Windows.", "Resolução do timer deixada para o Windows.");
    public static string GcTimerGamemode => L("The engine raises the timer resolution while gamemode is on.", "O engine aumenta a resolução do timer enquanto o Gamemode está ligado.");
    public static string GcTimerAlways => L("The engine keeps the timer resolution raised.", "O engine mantém a resolução do timer aumentada.");
    public static string GcTimerNote => L("\"Global timer resolution requests\" is off (KOS Toolbox › Tweaks › Performance): Windows only applies the engine's request to the engine itself. Turn it on there and restart for the timer to apply to games.",
        "\"Pedidos globais de resolução do timer\" está desligado (KOS Toolbox › Ajustes › Desempenho): o Windows só aplica o pedido do engine ao próprio engine. Ligue-o lá e reinicie para o timer valer nos jogos.");
    public static string GcNoCoreGroups => L("This processor has no core groups to pick; make a mask first.", "Este processador não tem grupos de núcleos para escolher; crie uma máscara primeiro.");
    public static string GcGameCores(bool on) => on ? L("Games get these cores in gamemode.", "Os jogos recebem estes núcleos no Gamemode.") : L("Games keep all cores in gamemode.", "Os jogos mantêm todos os núcleos no Gamemode.");
    public static string GcStartsWithWindows(bool on) => on ? L("KOS Governor starts with Windows (rules apply after sign-in).", "O KOS Governor inicia com o Windows (as regras valem depois do login).") : L("KOS Governor no longer starts with Windows.", "O KOS Governor não inicia mais com o Windows.");

    // ---------- Windows changes while gamemode is on, RTSS overlay ----------
    public static string GcPowerPlan(bool on) => on ? L("Gamemode switches the power plan.", "O Gamemode troca o plano de energia.") : L("Gamemode leaves the power plan alone.", "O Gamemode não mexe no plano de energia.");
    public static string GcPowerPlanSaved => L("Gamemode power plan saved.", "Plano de energia do Gamemode salvo.");
    public static string GcRightAway => L("Right away", "Na hora");
    public static string GcDwmNoEffect(string why) => L($"No effect on this PC: {why}. Change it on KOS Toolbox's Tweaks page.", $"Sem efeito neste PC: {why}. Mude isso na página Ajustes do KOS Toolbox.");
    public static string GcOsdFrameTimeGraph => L("Frame time graph", "Gráfico do tempo de quadro");
    public static string GcOsdGpuTemperature => L("GPU temperature", "Temperatura da GPU");
    public static string GcOsdGpuClock => L("GPU clock", "Clock da GPU");
    public static string GcOsdGpuPower => L("GPU power", "Consumo da GPU");
    public static string GcOsdCpuLoad => L("CPU load", "Carga da CPU");
    public static string GcTypeFrameLimitOrEmpty => L("Type the frame limit as a whole number of FPS (10–1000), or leave it empty for RTSS's own.", "Digite o limite de quadros como um número inteiro de FPS (10–1000), ou deixe vazio para usar o do RTSS.");
    public static string GcRtssOwnLimitSaved => L("Saved: RTSS's own frame limit stays.", "Salvo: fica o limite de quadros do próprio RTSS.");
    public static string GcFpsSaved(int fps) => L($"Saved: {fps} FPS while gamemode is on.", $"Salvo: {fps} FPS enquanto o Gamemode está ligado.");
    public static string GcLayoutMinimal => L("Minimal (FPS)", "Mínimo (FPS)");
    public static string GcLayoutCompact => L("Compact (one line)", "Compacto (uma linha)");
    public static string GcLayoutFrameTime => L("Frame time focus", "Foco no tempo de quadro");
    public static string GcLayoutFull => L("Full (everything and the graph)", "Completo (tudo e o gráfico)");
    public static string GcLayoutSteam => L("Steam style", "Estilo Steam");
    public static string GcLayoutBenchmark => L("Benchmark (TroyMetrics style)", "Benchmark (estilo TroyMetrics)");
    public static string GcColorOwn => L("RTSS's own color", "Cor do próprio RTSS");
    public static string GcColorGhostlyGreen => L("Ghostly green", "Verde fantasma");
    public static string GcColorPureGreen => L("Pure green", "Verde puro");
    public static string GcColorElectricBlue => L("Electric blue", "Azul elétrico");
    public static string GcColorBrightYellow => L("Bright yellow", "Amarelo vivo");
    public static string GcColorHotPink => L("Hot pink", "Rosa choque");
    public static string GcColorPureOrange => L("Pure orange", "Laranja puro");
}
