namespace KosToolbox.Core.Text;

/// <summary>One gamemode option as people read it: its group, name, one-line description and full explanation.</summary>
/// <param name="Key">The phone protocol's key (docs/phone-api.md); never changes with the text.</param>
public sealed record GamemodeOptionText(string Key, string Group, string Name, string Short, string Help);

public static partial class Txt
{
    // ---------- KOS Governor › Gamemode options ----------
    // The same name and explanation on KOS Governor's Gamemode page and in the phone app (the engine sends them: PhoneOptions), so the two
    // never say different things. The phone app keeps only a fallback copy for an older PC.
    public static string GmGroupCpu => "CPU";
    public static string GmGroupWindows => "Windows";
    public static string GmGroupMemory => L("Memory", "Memória");
    public static string GmGroupNetworkAudio => L("Network and audio", "Rede e áudio");
    public static string GmGroupBackground => L("Background programs", "Programas em segundo plano");
    public static string GmGroupTurningOn => L("Turning on", "Ao ligar");

    public static string GmAutoName => L("Turn on when a game starts", "Ligar quando um jogo abrir");
    public static string GmAutoShort => L("When a listed game opens.", "Quando um jogo da lista abre.");
    public static string GmAutoHelp => L("Gamemode turns on by itself when a listed game opens, and off after the last one closes. Turned on by hand stays on until you turn it off; turned off by hand while a game runs stays off until that game closes.", "O Gamemode liga sozinho quando um jogo da lista abre, e desliga depois que o último fecha. Ligado à mão, fica ligado até ser desligado; desligado à mão com um jogo rodando, fica desligado até esse jogo fechar.");
    public static string GmDirectorName => L("Thread director", "Diretor de threads");
    public static string GmDirectorShort => L("The game's busiest threads get a core of their own.", "As threads mais ocupadas do jogo ganham um núcleo só delas.");
    public static string GmDirectorHelp => L("The game's busiest threads get a core of their own that the rest of the game stays off; worker and pool threads, threads the game pinned and threads with a rule are left alone. Undone when the game closes.", "As threads mais ocupadas do jogo ganham um núcleo só delas, do qual o resto do jogo fica fora; threads de trabalho e de pool, threads que o jogo fixou e threads com regra ficam como estão. Desfeito quando o jogo fecha.");
    public static string GmHeavyName => L("Threads with their own core", "Threads com núcleo próprio");
    public static string GmHeavyShort => L("How many of the busiest threads (Automatic, or 1 to 4).", "Quantas das threads mais ocupadas (Automático, ou de 1 a 4).");
    public static string GmHeavyHelp => L("How many of the game's busiest threads (1 to 4) get a core of their own. Automatic: one when the game has up to 6 physical cores, two when it has more.", "Quantas das threads mais ocupadas do jogo (1 a 4) ganham um núcleo só delas. Automático: uma quando o jogo tem até 6 núcleos físicos, duas quando tem mais.");
    public static string GmMoveName => L("Move other programs off the game's cores", "Tirar outros programas dos núcleos do jogo");
    public static string GmMoveShort => L("Other programs leave the game's cores.", "Os outros programas saem dos núcleos do jogo.");
    public static string GmMoveHelp => L("While the thread director runs, other programs leave the cores the game uses.", "Enquanto o diretor de threads roda, os outros programas saem dos núcleos que o jogo usa.");
    public static string GmNormalizeName => L("Lower other programs' Realtime and time-critical threads", "Baixar Tempo real e threads de tempo crítico de outros programas");
    public static string GmNormalizeShort => L("Realtime drops to High.", "Tempo real cai para Alta.");
    public static string GmNormalizeHelp => L("While the thread director runs, other programs' Realtime priority drops to High and their time-critical threads to Highest, so none can push the game's threads aside.", "Enquanto o diretor de threads roda, a prioridade Tempo real de outros programas cai para Alta e as threads de tempo crítico deles para Mais alta, para que nenhum tire as threads do jogo do caminho.");
    public static string GmInterruptsName => L("Avoid the cores with the most interrupt work", "Evitar os núcleos com mais trabalho de interrupção");
    public static string GmInterruptsShort => L("Off the cores busiest with driver work.", "Fora dos núcleos mais ocupados com drivers.");
    public static string GmInterruptsHelp => L("The game's busiest threads stay off the cores busiest with driver work (DPC/ISR). A short trace once a minute outside gamemode finds them.", "As threads mais ocupadas do jogo ficam fora dos núcleos mais ocupados com trabalho de drivers (DPC/ISR). Um rastreamento curto uma vez por minuto, fora do Gamemode, os encontra.");
    public static string GmCStatesName => L("Disable processor idle states", "Desativar os estados ociosos do processador");
    public static string GmCStatesShort => L("Lower latency; more power and heat, even idle.", "Latência menor; mais consumo e calor, mesmo ocioso.");
    public static string GmCStatesHelp => L("On the active power plan. Lower latency; higher power use and temperature, even when idle.", "No plano de energia ativo. Latência menor; consumo e temperatura maiores, mesmo ocioso.");
    public static string GmEfficiencyName => L("Efficiency mode for background programs", "Modo de eficiência para programas em segundo plano");
    public static string GmEfficiencyShort => L("Programs behind the game run in EcoQoS.", "Programas atrás do jogo rodam em EcoQoS.");
    public static string GmEfficiencyHelp => L("Programs behind the game run in efficiency mode (EcoQoS), back to automatic when gamemode turns off. Left alone: games, the program in front, Windows' own, voice and capture programs (Discord, OBS, Voicemeeter) and programs with a rule: add a rule to keep one out.", "Programas atrás do jogo rodam no modo de eficiência (EcoQoS), e voltam ao automático quando o Gamemode desliga. Ficam como estão: jogos, o programa em primeiro plano, os do próprio Windows, programas de voz e captura (Discord, OBS, Voicemeeter) e programas com regra: adicione uma regra para deixar um de fora.");
    public static string GmRestrainName => L("Lower busy background programs", "Baixar programas ocupados em segundo plano");
    public static string GmRestrainShort => L("Over 15 % CPU for 6 s drops to Below normal.", "Acima de 15 % de CPU por 6 s cai para Abaixo do normal.");
    public static string GmRestrainHelp => L("A background program that keeps using more than 15 % of the CPU for 6 s drops to Below normal priority until it has been quiet for 15 s. The same programs are left alone as for efficiency mode.", "Um programa em segundo plano que usa mais de 15 % da CPU por 6 s seguidos cai para a prioridade Abaixo do normal até ficar quieto por 15 s. Ficam como estão os mesmos programas que no modo de eficiência.");
    public static string GmKeepOffName => L("Keep background programs off the game's cores", "Manter programas em segundo plano fora dos núcleos do jogo");
    public static string GmKeepOffHelp => L("While a listed game is open, the programs behind it run on the other cores. The game's cores are the ones chosen in Cores for games, or, with none chosen, the 3D V-Cache CCD, the P-cores or the best-rated CCD; a game with a rule uses its rule's. The game itself isn't touched. A program you bring to the front gets every core back at once and keeps them until the game's cores change. With the thread director on, the director does this instead, by its own rules, in the games it can direct. Left alone: the same programs as for low disk and memory priority, and ones with cores of their own. Meant for CPUs with a second CCD or E-cores to spare (not measured there), not for 6 cores or fewer: on a 6-core one with busy programs, the average FPS and the 1 % low fell by over 20 %.", "Enquanto um jogo da lista está aberto, os programas atrás dele rodam nos outros núcleos. Os núcleos do jogo são os escolhidos em Núcleos para jogos ou, sem nenhum escolhido, o CCD com 3D V-Cache, os P-cores ou o CCD mais bem avaliado; um jogo com regra usa os da regra. O jogo em si não é tocado. Um programa que você traz para a frente recebe todos os núcleos de volta na hora e fica com eles até os núcleos do jogo mudarem. Com o diretor de threads ligado, quem faz isso é o diretor, pelas regras dele, nos jogos que ele consegue dirigir. Ficam como estão: os mesmos programas da prioridade baixa de disco e memória e os que têm núcleos próprios. Feito para CPUs com um segundo CCD ou E-cores sobrando (não medido nelas), não para 6 núcleos ou menos: em uma de 6 núcleos com programas ocupados, o FPS médio e o 1 % mínimo caíram mais de 20 %.");
    public static string GmKeepOffNone => L("No effect on this PC: its cores are all alike, so none are left over. Turn on Cores for games and choose some whole cores for the game.", "Sem efeito neste PC: os núcleos são todos iguais, então não sobra nenhum. Ligue Núcleos para jogos e escolha alguns núcleos inteiros para o jogo.");
    public static string GmKeepOffTaken => L("No effect: the cores chosen in Cores for games leave no whole core for the other programs.", "Sem efeito: os núcleos escolhidos em Núcleos para jogos não deixam nenhum núcleo inteiro para os outros programas.");
    public static string GmLowDiskName => L("Low disk and memory priority for background programs", "Prioridade baixa de disco e memória para programas em segundo plano");
    public static string GmLowDiskHelp => L("Programs behind the game wait their turn on the disk, and Windows takes memory from them first. A program you bring to the front goes back to normal at once and stays there; the rest go back when gamemode turns off. Left alone: games and what they opened, the program in front, Windows' own, game launchers (a game gets its launcher's priority), anti-cheats, voice and capture programs, peripheral makers' apps, KOS's own programs, programs with a rule and ones that chose their own priority. If a game you open from another program loads slowly, add a rule for that program. It is for games that load from a disk another program is using, not for the frame rate; that program gets much slower meanwhile.", "Os programas atrás do jogo esperam a vez no disco, e o Windows tira memória deles primeiro. Um programa que você traz para a frente volta ao normal na hora e fica assim; os outros voltam quando o Gamemode desliga. Ficam como estão: jogos e o que eles abriram, o programa em primeiro plano, os do próprio Windows, launchers de jogos (o jogo recebe a prioridade do launcher dele), anticheats, programas de voz e captura, apps de periféricos, os programas do próprio KOS, programas com regra e os que escolheram a própria prioridade. Se um jogo que você abre por outro programa carregar devagar, adicione uma regra para esse programa. É para jogos que carregam de um disco que outro programa está usando, não para o FPS; esse programa fica bem mais lento enquanto isso.");
    public static string GmUpdateName => L("No updates while you play", "Sem atualizações durante o jogo");
    public static string GmUpdateShort => L("Windows, Store and Delivery Optimization; every profile.", "Windows, Store e Otimização de Entrega; todos os perfis.");
    public static string GmUpdateHelp => L("While a game is open or gamemode is on, Windows Update, Microsoft Store updates and Delivery Optimization are stopped, also when Windows starts them again. What was running starts again after the last game closes. The same for every profile.", "Enquanto um jogo está aberto ou o Gamemode está ligado, o Windows Update, as atualizações da Microsoft Store e a Otimização de Entrega ficam parados, mesmo se o Windows os ligar de novo. O que estava rodando volta depois que o último jogo fecha. Vale para todos os perfis.");
    public static string GmSearchName => L("Stop Windows Search indexing", "Parar a indexação do Windows Search");
    public static string GmSearchShort => L("Search still works, without the index.", "A pesquisa continua funcionando, sem o índice.");
    public static string GmSearchHelp => L("Stops the indexer (WSearch); searching files still works, without the index.", "Para o indexador (WSearch); pesquisar arquivos continua funcionando, sem o índice.");
    public static string GmCleanName => L("Clean memory when gamemode turns on", "Limpar a memória quando o Gamemode liga");
    public static string GmCleanShort => L("Trims open programs and purges the standby list.", "Reduz os programas abertos e esvazia a lista de standby.");
    public static string GmCleanHelp => L("Once, after the wait you choose: trims the memory of open programs and purges the standby list. Left alone: Windows processes like Explorer, the games, what they opened, their launcher and anti-cheats.", "Uma vez, depois da espera escolhida: reduz a memória dos programas abertos e esvazia a lista de standby. Ficam como estão: processos do Windows como o Explorer, os jogos, o que eles abriram, o launcher deles e os anticheats.");
    public static string GmDwmName => L("Desktop compositor in MMCSS", "Compositor da área de trabalho no MMCSS");
    public static string GmDwmShort => L("DWM runs in the multimedia scheduling class.", "O DWM roda na classe de agendamento multimídia.");
    public static string GmDwmHelp => L("DWM (the desktop compositor) runs in the multimedia scheduling class while gamemode is on, for steadier frame pacing in windowed and borderless games.", "O DWM (o compositor da área de trabalho) roda na classe de agendamento multimídia enquanto o Gamemode está ligado, para um ritmo de quadros mais estável em jogos em janela e sem bordas.");
    public static string GmTransparencyName => L("Turn off transparency effects", "Desligar os efeitos de transparência");
    public static string GmTransparencyShort => L("Same as Personalization › Colors.", "O mesmo que Personalização › Cores.");
    public static string GmTransparencyHelp => L("Windows' transparency effects are off while gamemode is on. Same as Personalization › Colors › Transparency effects.", "Os efeitos de transparência do Windows ficam desligados enquanto o Gamemode está ligado. O mesmo que Personalização › Cores › Efeitos de transparência.");
    public static string GmAwakeName => L("Keep the PC and the screen awake", "Manter o PC e a tela acordados");
    public static string GmAwakeShort => L("For controller play and long loading screens.", "Para jogar com controle e telas de carregamento longas.");
    public static string GmAwakeHelp => L("For controller play and long loading screens, where nothing resets the idle timer: the PC and the screen don't sleep while gamemode is on.", "Para jogar com controle e telas de carregamento longas, em que nada zera o tempo de inatividade: o PC e a tela não suspendem enquanto o Gamemode está ligado.");
    public static string GmBarOffName => L("Turn off the KOS Bar during the game", "Desligar a KOS Bar durante o jogo");
    public static string GmBarOffHelp => L("The KOS Bar on the taskbar closes while gamemode is on, its readings with it, and comes back as it was when gamemode ends (only if it is turned on in KOS Toolbox).", "A KOS Bar na barra de tarefas fecha enquanto o Gamemode está ligado, junto com as leituras dela, e volta como estava quando o Gamemode desliga (só se estiver ligada no KOS Toolbox).");
    public static string GmAudioName => L("Low-latency audio", "Áudio de baixa latência");
    public static string GmAudioShort => L("Smallest driver buffer instead of 10 ms.", "Menor buffer do driver em vez de 10 ms.");
    public static string GmAudioHelp => L("The default playback device runs at the driver's smallest buffer instead of 10 ms. Only if the driver supports it; can crackle under heavy CPU load.", "O dispositivo de reprodução padrão roda com o menor buffer do driver em vez de 10 ms. Só se o driver aceitar; pode estalar com a CPU muito carregada.");
    public static string GmWifiName => L("Wi-Fi without background scans", "Wi-Fi sem buscas em segundo plano");
    public static string GmWifiShort => L("No scans for other networks (ping spikes).", "Sem buscar outras redes (picos de ping).");
    public static string GmWifiHelp => L("Connected Wi-Fi adapters stop scanning for other networks (ping spikes) and use the driver's streaming mode. No effect on wired connections.", "Adaptadores Wi-Fi conectados param de buscar outras redes (picos de ping) e usam o modo de streaming do driver. Sem efeito em conexões cabeadas.");

    /// <summary>Every option the phone may change, in the order and groups the phone shows them.</summary>
    public static IReadOnlyList<GamemodeOptionText> GamemodeOptions =>
    [
        new("autoGamemode", GmGroupTurningOn, GmAutoName, GmAutoShort, GmAutoHelp),
        new("threadDirector", GmGroupCpu, GmDirectorName, GmDirectorShort, GmDirectorHelp),
        new("heavyThreads", GmGroupCpu, GmHeavyName, GmHeavyShort, GmHeavyHelp),
        new("moveBackground", GmGroupCpu, GmMoveName, GmMoveShort, GmMoveHelp),
        new("normalizePriorities", GmGroupCpu, GmNormalizeName, GmNormalizeShort, GmNormalizeHelp),
        new("avoidInterrupts", GmGroupCpu, GmInterruptsName, GmInterruptsShort, GmInterruptsHelp),
        new("cStatesOff", GmGroupCpu, GmCStatesName, GmCStatesShort, GmCStatesHelp),
        new("stopWindowsUpdate", GmGroupWindows, GmUpdateName, GmUpdateShort, GmUpdateHelp),
        new("stopSearch", GmGroupWindows, GmSearchName, GmSearchShort, GmSearchHelp),
        new("transparencyOff", GmGroupWindows, GmTransparencyName, GmTransparencyShort, GmTransparencyHelp),
        new("keepAwake", GmGroupWindows, GmAwakeName, GmAwakeShort, GmAwakeHelp),
        new("dwmMmcss", GmGroupWindows, GmDwmName, GmDwmShort, GmDwmHelp),
        new("cleanMemory", GmGroupMemory, GmCleanName, GmCleanShort, GmCleanHelp),
        new("wifiLowLatency", GmGroupNetworkAudio, GmWifiName, GmWifiShort, GmWifiHelp),
        new("lowLatencyAudio", GmGroupNetworkAudio, GmAudioName, GmAudioShort, GmAudioHelp),
        new("backgroundEfficiency", GmGroupBackground, GmEfficiencyName, GmEfficiencyShort, GmEfficiencyHelp),
        new("restrainBackground", GmGroupBackground, GmRestrainName, GmRestrainShort, GmRestrainHelp),
    ];
}
