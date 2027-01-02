#pragma once
#include <atomic>
// Every text KOS Tasks shows, in English and Portuguese (Brazil), in one place: the app's texts live with the app's code.
// Each one is a Pair { L"English", L"Portuguese" } (non-ASCII as \u escapes: the compiler doesn't read these files as UTF-8) with the
// same printf specifiers in both; KosToolbox.Core.Tests' KosTasksTextTests reads this file and holds that.
namespace KosTasks::Text
{
    /// HKCU\Software\TheKOS, value Language, is "pt-BR" (KOS's choice, never Windows' language). Read once when the app starts.
    inline std::atomic<bool> Portuguese;

    struct Pair
    {
        const wchar_t* En;
        const wchar_t* Pt;
        constexpr Pair(const wchar_t* en, const wchar_t* pt) : En(en), Pt(pt) {} // both, always: a missing Portuguese doesn't build
        const wchar_t* operator()() const { return Portuguese ? Pt : En; }
    };

    inline const Pair AppName{ L"KOS Tasks", L"KOS Tasks" };
    inline const Pair Search{ L"Search name, PID, path or service", L"Buscar nome, PID, caminho ou servi\u00E7o" };
    inline const Pair Processes{ L"Processes", L"Processos" };
    inline const Pair Performance{ L"Performance", L"Desempenho" };
    inline const Pair Grouped{ L"Grouped", L"Agrupado" };
    inline const Pair Tree{ L"Tree", L"\u00C1rvore" };
    inline const Pair Columns{ L"Columns", L"Colunas" };
    inline const Pair SortBy{ L"Sort by", L"Ordenar por" };

    // the menus (& marks the key)
    inline const Pair MenuFile{ L"&File", L"&Arquivo" };
    inline const Pair MenuOptions{ L"&Options", L"&Op\u00E7\u00F5es" };
    inline const Pair MenuView{ L"&View", L"&Exibir" };
    inline const Pair Exit{ L"E&xit", L"Sai&r" };
    inline const Pair AlwaysOnTop{ L"&Always on top", L"&Sempre vis\u00EDvel" };
    inline const Pair SortNow{ L"&Sort now\tF5", L"&Ordenar agora\tF5" };
    inline const Pair ExpandAll{ L"&Expand all", L"E&xpandir tudo" };
    inline const Pair CollapseAll{ L"&Collapse all", L"&Recolher tudo" };

    inline const Pair Fewer{ L"Fewer details", L"Menos detalhes" };
    inline const Pair More{ L"More details", L"Mais detalhes" };
    inline const Pair ResourceMonitor{ L"Open Resource Monitor", L"Abrir Monitor de Recursos" };

    // the columns
    inline const Pair Name{ L"Name", L"Nome" };
    inline const Pair Pid{ L"PID", L"PID" };
    inline const Pair Cpu{ L"CPU", L"CPU" };
    inline const Pair Memory{ L"Memory", L"Mem\u00F3ria" };
    inline const Pair Gpu{ L"GPU", L"GPU" };
    inline const Pair GpuMemory{ L"GPU memory", L"Mem. de v\u00EDdeo" };
    inline const Pair Threads{ L"Threads", L"Threads" };
    inline const Pair Handles{ L"Handles", L"Identificadores" };
    inline const Pair User{ L"User", L"Usu\u00E1rio" };
    inline const Pair Path{ L"Path", L"Caminho" };

    inline const Pair Disk{ L"Disk", L"Disco" };
    inline const Pair Network{ L"Network", L"Rede" };
    inline const Pair Status{ L"Status", L"Status" };
    inline const Pair StatusSuspended{ L"Suspended", L"Suspenso" };
    inline const Pair StatusEnded{ L"Closed", L"Fechado" };

    inline const Pair ServiceHost{ L"Service Host: %s", L"Host de Servi\u00E7o: %s" };

    // the groups
    inline const Pair Apps{ L"Apps", L"Aplicativos" };
    inline const Pair Background{ L"Background processes", L"Processos em segundo plano" };
    inline const Pair Windows{ L"Windows processes", L"Processos do Windows" };

    // what a screen reader hears after a row's name
    inline const Pair Opened{ L"expanded", L"expandido" };
    inline const Pair Closed{ L"collapsed", L"recolhido" };
    inline const Pair Level{ L"level %d", L"n\u00EDvel %d" };
    inline const Pair Ended{ L"closed", L"fechado" };
    inline const Pair Suspended{ L"suspended", L"suspenso" };

    // the line over the list
    inline const Pair CountProcesses{ L"%d processes", L"%d processos" };
    inline const Pair Paused{ L"Paused while Ctrl is held", L"Pausado enquanto Ctrl estiver pressionado" };
    inline const Pair Still{ L"The order holds while the mouse is over the list", L"A ordem n\u00E3o muda com o mouse sobre a lista" };
    inline const Pair StillNew{ L"The order holds while the mouse is over the list; %d new", L"A ordem n\u00E3o muda com o mouse sobre a lista; %d novos" };
    inline const Pair StillReader{ L"The order holds for the screen reader; F5 sorts", L"A ordem n\u00E3o muda para o leitor de tela; F5 ordena" };
    inline const Pair NothingFound{ L"Nothing found", L"Nada encontrado" };
    inline const Pair NoList{ L"Windows didn't give the process list (0x%08lX)", L"O Windows n\u00E3o entregou a lista de processos (0x%08lX)" };

    // the process chosen
    inline const Pair DetailPid{ L"PID %u", L"PID %u" };
    inline const Pair DetailServices{ L"Services: %s", L"Servi\u00E7os: %s" };
    inline const Pair DetailNoPath{ L"Windows gives no path for it", L"O Windows n\u00E3o informa o caminho" };
    inline const Pair DetailNone{ L"Choose a process to see its path. Ctrl+C copies it.", L"Escolha um processo para ver o caminho. Ctrl+C copia." };

    // performance
    inline const Pair Resources{ L"Resources", L"Recursos" };
    inline const Pair DiskN{ L"Disk %d", L"Disco %d" };
    inline const Pair ChangeGraph{ L"Change &graph to", L"Alterar &gr\u00E1fico para" };
    inline const Pair GraphWhole{ L"&Overall utilization", L"&Utiliza\u00E7\u00E3o geral" };
    inline const Pair GraphCores{ L"&Logical processors", L"&Processadores l\u00F3gicos" };
    inline const Pair CoresUse{ L"%% Utilization over 60 seconds", L"%% de utiliza\u00E7\u00E3o em 60 segundos" };
    inline const Pair CoreP{ L"P-core", L"P-core" };
    inline const Pair CoreE{ L"E-core", L"E-core" };
    inline const Pair CoreLp{ L"LP E-core", L"LP E-core" };
    inline const Pair CoreCcd{ L"CCD %d", L"CCD %d" };
    inline const Pair CoreCcx{ L"CCX %d", L"CCX %d" };
    inline const Pair CoreV{ L"V-Cache", L"V-Cache" };
    inline const Pair LastMinute{ L"60 seconds", L"60 segundos" };
    inline const Pair PercentUse{ L"%% Utilization", L"%% de utiliza\u00E7\u00E3o" };
    inline const Pair MemoryUse{ L"Memory usage", L"Uso da mem\u00F3ria" };
    inline const Pair Throughput{ L"Throughput", L"Taxa de transfer\u00EAncia" };
    inline const Pair Utilization{ L"Utilization", L"Utiliza\u00E7\u00E3o" };
    inline const Pair Speed{ L"Speed", L"Velocidade" };
    inline const Pair UpTime{ L"Up time", L"Tempo ligado" };
    inline const Pair InUse{ L"In use", L"Em uso" };
    inline const Pair Available{ L"Available", L"Dispon\u00EDvel" };
    inline const Pair Committed{ L"Committed", L"Confirmada" };
    inline const Pair Cached{ L"Cached", L"Em cache" };
    inline const Pair Temperature{ L"Temperature", L"Temperatura" };
    inline const Pair ActiveTime{ L"Active time", L"Tempo ativo" };
    inline const Pair Send{ L"Send", L"Envio" };
    inline const Pair Receive{ L"Receive", L"Recebimento" };

    // performance: what stands at the right of the large numbers
    inline const Pair BaseSpeed{ L"Base speed:", L"Velocidade base:" };
    inline const Pair Sockets{ L"Sockets:", L"Soquetes:" };
    inline const Pair Cores{ L"Cores:", L"N\u00FAcleos:" };
    inline const Pair Logical{ L"Logical processors:", L"Processadores l\u00F3gicos:" };
    inline const Pair Virtualization{ L"Virtualization:", L"Virtualiza\u00E7\u00E3o:" };
    inline const Pair Enabled{ L"Enabled", L"Habilitado" };
    inline const Pair Disabled{ L"Disabled", L"Desabilitado" };
    inline const Pair CacheN{ L"L%d cache:", L"Cache L%d:" };
    inline const Pair Composition{ L"Memory composition", L"Composi\u00E7\u00E3o da mem\u00F3ria" };
    inline const Pair PagedPool{ L"Paged pool", L"Pool paginado" };
    inline const Pair NonpagedPool{ L"Non-paged pool", L"Pool n\u00E3o paginado" };
    inline const Pair MemorySpeed{ L"Speed:", L"Velocidade:" };
    inline const Pair Slots{ L"Slots used:", L"Slots usados:" };
    inline const Pair SlotsOf{ L"%d of %d", L"%d de %d" };
    inline const Pair FormFactor{ L"Form factor:", L"Fator forma:" };
    inline const Pair Reserved{ L"Hardware reserved:", L"Reservada para hardware:" };
    inline const Pair AverageResponse{ L"Average response time", L"Tempo m\u00E9dio de resposta" };
    inline const Pair TransferRate{ L"Disk transfer rate", L"Taxa de transfer\u00EAncia do disco" };
    inline const Pair ReadSpeed{ L"Read speed", L"Velocidade de leitura" };
    inline const Pair WriteSpeed{ L"Write speed", L"Velocidade de grava\u00E7\u00E3o" };
    inline const Pair Capacity{ L"Capacity:", L"Capacidade:" };
    inline const Pair Formatted{ L"Formatted:", L"Formatado:" };
    inline const Pair SystemDisk{ L"System disk:", L"Disco do sistema:" };
    inline const Pair DiskType{ L"Type:", L"Tipo:" };
    inline const Pair Yes{ L"Yes", L"Sim" };
    inline const Pair No{ L"No", L"N\u00E3o" };
    inline const Pair AdapterName{ L"Adapter name:", L"Nome do adaptador:" };
    inline const Pair ConnectionType{ L"Connection type:", L"Tipo de conex\u00E3o:" };
    inline const Pair Address{ L"IPv%d address:", L"Endere\u00E7o IPv%d:" };
    inline const Pair GpuN{ L"GPU %d", L"GPU %d" };
    inline const Pair DedicatedMemory{ L"Dedicated GPU memory usage", L"Uso de mem\u00F3ria de GPU dedicada" };
    inline const Pair DedicatedNow{ L"Dedicated GPU memory", L"Mem\u00F3ria de GPU dedicada" };
    inline const Pair SideSend{ L"S:", L"E:" };
    inline const Pair SideReceive{ L"R:", L"R:" };

    // performance: a moment of the chart
    inline const Pair MomentHint{ L"Click the chart to see who used the most", L"Clique no gr\u00E1fico para ver quem mais usava" };
    inline const Pair MomentAllDisks{ L"All disks together", L"Todos os discos juntos" };
    inline const Pair MomentAllNetworks{ L"All adapters together", L"Todos os adaptadores juntos" };
    inline const Pair MomentAllCards{ L"All graphics cards", L"Todas as placas de v\u00EDdeo" };
    inline const Pair MomentNobody{ L"No program used it", L"Nenhum programa usava" };
    inline const Pair MomentUnknown{ L"The window was minimized: who used it wasn't kept", L"A janela estava minimizada: quem usava n\u00E3o foi guardado" };
    inline const Pair MomentAdmin{ L"As an administrator, KOS Tasks also shows who used it", L"Como administrador, o KOS Tasks tamb\u00E9m mostra quem usava" };
    inline const Pair MomentNone{ L"Windows doesn't say who used it", L"O Windows n\u00E3o informa quem usava" };
    inline const Pair AskAdmin{ L"Do you want to restart KOS Tasks as an administrator?", L"Deseja reiniciar o KOS Tasks como administrador?" };
    inline const Pair AskAdminMore{ L"Windows tells only an administrator what each program does on the disk and the network.", L"O Windows s\u00F3 informa a um administrador o que cada programa faz no disco e na rede." };

    // the pages
    inline const Pair Startup{ L"Startup", L"Inicializar" };
    inline const Pair Details{ L"Details", L"Detalhes" };
    inline const Pair Services{ L"Services", L"Servi\u00E7os" };
    inline const Pair RunTask{ L"Run &new task...", L"Executar &nova tarefa..." };
    inline const Pair WindowsOwn{ L"Open &Windows' Task Manager", L"Abrir o Gerenciador de Tarefas do &Windows" };
    inline const Pair RestartAdmin{ L"Restart as &administrator", L"Reiniciar como &administrador" };

    inline const Pair ActEnd{ L"&End task", L"&Finalizar tarefa" };
    inline const Pair ActTree{ L"End process &tree", L"Finalizar \u00E1&rvore de processos" };
    inline const Pair ActSuspend{ L"S&uspend", L"S&uspender" };
    inline const Pair ActResume{ L"Res&ume", L"Reto&mar" };
    inline const Pair ActPriority{ L"Set &priority", L"Definir &prioridade" };
    inline const Pair ActAffinity{ L"Set a&ffinity...", L"Definir afini&dade..." };
    inline const Pair ActEfficient{ L"Effic&iency mode", L"Modo d&e efici\u00EAncia" };
    inline const Pair ActDetails{ L"&Go to details", L"&Ir para detalhes" };
    inline const Pair ActFolder{ L"&Open file location", L"&Abrir local do arquivo" };
    inline const Pair ActSearch{ L"Search o&nline", L"Pesquisar o&nline" };
    inline const Pair ActProperties{ L"P&roperties", L"Propriedade&s" };
    inline const Pair ActCopy{ L"&Copy\tCtrl+C", L"&Copiar\tCtrl+C" };
    inline const Pair Expand{ L"E&xpand", L"E&xpandir" };
    inline const Pair Collapse{ L"Co&llapse", L"Reco&lher" };
    inline const Pair PriorityRealtime{ L"Realtime", L"Tempo real" };
    inline const Pair PriorityHigh{ L"High", L"Alta" };
    inline const Pair PriorityAbove{ L"Above normal", L"Acima do normal" };
    inline const Pair PriorityNormal{ L"Normal", L"Normal" };
    inline const Pair PriorityBelow{ L"Below normal", L"Abaixo do normal" };
    inline const Pair PriorityLow{ L"Low", L"Baixa" };
    inline const Pair LeaveWindows{ L"Part of Windows itself: KOS Tasks leaves it alone", L"Parte do pr\u00F3prio Windows: o KOS Tasks n\u00E3o mexe" };
    inline const Pair LeaveAntiCheat{ L"An anti-cheat: KOS Tasks only reads it", L"\u00C9 um anticheat: o KOS Tasks s\u00F3 l\u00EA" };
    inline const Pair LeaveGame{ L"A game, and anti-cheat compatibility is on: only read", L"\u00C9 um jogo, e a compatibilidade com anticheat est\u00E1 ligada: s\u00F3 leitura" };
    inline const Pair AskEnd{ L"Do you want to end %s?", L"Deseja finalizar %s?" };
    inline const Pair AskEndMore{ L"What it has open and isn't saved is lost.", L"O que estiver aberto e n\u00E3o salvo ser\u00E1 perdido." };
    inline const Pair AskApp{ L"Do you want to end %s and what is in it (%d processes)?", L"Deseja finalizar %s e o que est\u00E1 nele (%d processos)?" };
    inline const Pair AskAppMore{ L"Other programs it opened end too: %s. What isn't saved is lost.", L"Outros programas que ele abriu tamb\u00E9m ser\u00E3o finalizados: %s. O que n\u00E3o foi salvo ser\u00E1 perdido." };
    inline const Pair AskTree{ L"Do you want to end %s and everything it opened (%d processes)?", L"Deseja finalizar %s e tudo o que ele abriu (%d processos)?" };
    inline const Pair AskPriority{ L"Do you want to change the priority of %s?", L"Deseja alterar a prioridade de %s?" };
    inline const Pair AskPriorityMore{ L"Some priorities can make the PC slow to answer.", L"Algumas prioridades podem deixar o PC lento para responder." };
    inline const Pair AskEfficient{ L"Do you want to change the efficiency mode of %s?", L"Deseja alterar o modo de efici\u00EAncia de %s?" };
    inline const Pair AskEfficientMore{ L"It runs slower and uses less energy; some programs may stop answering well.", L"Ele roda mais devagar e gasta menos energia; alguns programas podem responder mal." };
    inline const Pair FailedFor{ L"That didn't work on %s", L"N\u00E3o funcionou em %s" };
    inline const Pair FailedMany{ L"%s (and %d more)", L"%s (e mais %d)" };
    inline const Pair FailGone{ L"It had already ended.", L"Ele j\u00E1 tinha terminado." };
    inline const Pair FailCritical{ L"Windows would stop without it, or it is one KOS Tasks leaves alone.", L"O Windows pararia sem ele, ou \u00E9 um em que o KOS Tasks n\u00E3o mexe." };
    inline const Pair FailKept{ L"Windows didn't take the value; it stays as it was or at the nearest one.", L"O Windows n\u00E3o aceitou o valor; ficou como estava ou no mais pr\u00F3ximo." };
    inline const Pair FailThrottling{ L"Power throttling is off on this PC (a performance setting), and this mode needs it.", L"A limita\u00E7\u00E3o de energia est\u00E1 desligada neste PC (um ajuste de desempenho), e este modo precisa dela." };
    inline const Pair FailDenied{ L"Access denied. It belongs to Windows, to another user or to a protected program.", L"Acesso negado. Ele \u00E9 do Windows, de outro usu\u00E1rio ou de um programa protegido." };
    inline const Pair FailDeniedAdmin{ L"Access denied. As an administrator it may work.", L"Acesso negado. Como administrador pode funcionar." };
    inline const Pair FailOther{ L"Windows says: %s", L"O Windows diz: %s" };
    inline const Pair AffinityTitle{ L"Processor affinity", L"Afinidade do processador" };
    inline const Pair AffinityWhich{ L"Which processors may run %s?", L"Quais processadores podem executar %s?" };
    inline const Pair AffinityAll{ L"<All processors>", L"<Todos os processadores>" };
    inline const Pair CpuN{ L"CPU %d", L"CPU %d" };
    inline const Pair SelectColumns{ L"Select &columns...", L"Selecionar &colunas..." };
    inline const Pair SelectColumnsTitle{ L"Select columns", L"Selecionar colunas" };
    inline const Pair SelectColumnsWhich{ L"The columns shown on the Details page", L"As colunas mostradas na p\u00E1gina Detalhes" };
    inline const Pair HideColumn{ L"&Hide column", L"&Ocultar coluna" };
    inline const Pair Ok{ L"OK", L"OK" };
    inline const Pair Cancel{ L"Cancel", L"Cancelar" };

    inline const Pair Running{ L"Running", L"Executando" };
    inline const Pair Idle{ L"System Idle Process", L"Processo ocioso do sistema" };
    inline const Pair FMemory{ L"Memory (private)", L"Mem\u00F3ria (particular)" };
    inline const Pair FDescription{ L"Description", L"Descri\u00E7\u00E3o" };
    inline const Pair FSession{ L"Session ID", L"ID da sess\u00E3o" };
    inline const Pair FParent{ L"Parent PID", L"PID de quem abriu" };
    inline const Pair FCpuTime{ L"CPU time", L"Tempo de CPU" };
    inline const Pair FCycles{ L"Cycles", L"Ciclos" };
    inline const Pair FWorkingSet{ L"Working set (memory)", L"Conjunto de trabalho" };
    inline const Pair FPeakWorkingSet{ L"Peak working set", L"Pico do conjunto de trabalho" };
    inline const Pair FWorkingSetDelta{ L"Working set delta", L"Delta do conjunto de trabalho" };
    inline const Pair FMemoryDelta{ L"Memory delta (private)", L"Delta da mem\u00F3ria particular" };
    inline const Pair FShared{ L"Memory (shared)", L"Mem\u00F3ria (compartilhada)" };
    inline const Pair FCommit{ L"Commit size", L"Tamanho da confirma\u00E7\u00E3o" };
    inline const Pair FVirtual{ L"Virtual size", L"Tamanho virtual" };
    inline const Pair FPageFaults{ L"Page faults", L"Falhas de p\u00E1gina" };
    inline const Pair FPageFaultDelta{ L"PF delta", L"Delta de FP" };
    inline const Pair FHardFaults{ L"Hard faults", L"Falhas graves" };
    inline const Pair FPriority{ L"Base priority", L"Prioridade base" };
    inline const Pair FPeakThreads{ L"Peak threads", L"Pico de threads" };
    inline const Pair FSwitches{ L"Context switches", L"Trocas de contexto" };
    inline const Pair FSwitchDelta{ L"Context switch delta", L"Delta de trocas de contexto" };
    inline const Pair FReads{ L"I/O reads", L"Leituras de E/S" };
    inline const Pair FWrites{ L"I/O writes", L"Grava\u00E7\u00F5es de E/S" };
    inline const Pair FOthers{ L"I/O other", L"Outras de E/S" };
    inline const Pair FReadBytes{ L"I/O read bytes", L"Bytes lidos de E/S" };
    inline const Pair FWriteBytes{ L"I/O write bytes", L"Bytes gravados de E/S" };
    inline const Pair FOtherBytes{ L"I/O other bytes", L"Outros bytes de E/S" };
    inline const Pair FReadDelta{ L"I/O read delta", L"Delta de bytes lidos" };
    inline const Pair FWriteDelta{ L"I/O write delta", L"Delta de bytes gravados" };
    inline const Pair FStarted{ L"Started", L"Iniciado em" };
    inline const Pair FArchitecture{ L"Architecture", L"Arquitetura" };
    inline const Pair FCompany{ L"Company", L"Empresa" };
    inline const Pair FServices{ L"Services", L"Servi\u00E7os" };
    inline const Pair FPath{ L"Image path", L"Caminho da imagem" };

    inline const Pair StartsFrom{ L"From", L"Origem" };
    inline const Pair CommandLine{ L"Command", L"Comando" };
    inline const Pair On{ L"Enabled", L"Habilitado" };
    inline const Pair Off{ L"Disabled", L"Desabilitado" };
    inline const Pair OnUnknown{ L"Not known", L"Desconhecido" };
    inline const Pair TurnOn{ L"&Enable", L"&Habilitar" };
    inline const Pair TurnOff{ L"&Disable", L"&Desabilitar" };
    inline const Pair FromUser{ L"Registry, this user", L"Registro, este usu\u00E1rio" };
    inline const Pair FromMachine{ L"Registry, all users", L"Registro, todos os usu\u00E1rios" };
    inline const Pair FromMachine32{ L"Registry, all users (32-bit)", L"Registro, todos os usu\u00E1rios (32 bits)" };
    inline const Pair FromUserFolder{ L"Startup folder, this user", L"Pasta Inicializar, este usu\u00E1rio" };
    inline const Pair FromMachineFolder{ L"Startup folder, all users", L"Pasta Inicializar, todos os usu\u00E1rios" };
    inline const Pair FromStore{ L"Store app", L"App da Loja" };
    inline const Pair CountStartup{ L"%d programs, %d enabled", L"%d programas, %d habilitados" };
    inline const Pair Loading{ L"Reading...", L"Lendo..." };
    inline const Pair SGroup{ L"Group", L"Grupo" };
    inline const Pair SStart{ L"Startup type", L"Tipo de inicializa\u00E7\u00E3o" };
    inline const Pair StateStopped{ L"Stopped", L"Parado" };
    inline const Pair StateStarting{ L"Starting", L"Iniciando" };
    inline const Pair StateStopping{ L"Stopping", L"Parando" };
    inline const Pair StateRunning{ L"Running", L"Em execu\u00E7\u00E3o" };
    inline const Pair StatePaused{ L"Paused", L"Pausado" };
    inline const Pair StartAuto{ L"Automatic", L"Autom\u00E1tico" };
    inline const Pair StartDelayed{ L"Automatic (delayed)", L"Autom\u00E1tico (atrasado)" };
    inline const Pair StartManual{ L"Manual", L"Manual" };
    inline const Pair StartDisabled{ L"Disabled", L"Desativado" };
    inline const Pair ServiceStart{ L"&Start", L"&Iniciar" };
    inline const Pair ServiceStop{ L"S&top", L"&Parar" };
    inline const Pair ServiceRestart{ L"&Restart", L"&Reiniciar" };
    inline const Pair ServiceSetStart{ L"Startup t&ype", L"&Tipo de inicializa\u00E7\u00E3o" };
    inline const Pair ServiceDisable{ L"Disable", L"Desativar" };
    inline const Pair AskDisable{ L"Do you want to disable %s?", L"Deseja desativar %s?" };
    inline const Pair AskDisableMore{ L"Service: %s. Startup type now: %s.\n\nIt won't start any more, not even when Windows or a program needs it, and something may stop working. Without some of Windows' own services the PC may not even sign in. If it is running now, it goes on until it is stopped or the PC restarts.",
                                      L"Servi\u00E7o: %s. Tipo de inicializa\u00E7\u00E3o agora: %s.\n\nEle n\u00E3o vai mais iniciar, nem quando o Windows ou um programa precisar, e algo pode parar de funcionar. Sem alguns servi\u00E7os do pr\u00F3prio Windows, o PC pode nem entrar na conta. Se estiver em execu\u00E7\u00E3o agora, continua at\u00E9 ser parado ou o PC reiniciar." };
    inline const Pair OpenServices{ L"&Open Windows' Services", L"&Abrir Servi\u00E7os do Windows" };
    inline const Pair CountServices{ L"%d services, %d running", L"%d servi\u00E7os, %d em execu\u00E7\u00E3o" };
    inline const Pair DetailNoneService{ L"Choose a service to see what it does.", L"Escolha um servi\u00E7o para ver o que ele faz." };
    inline const Pair DetailNoneStartup{ L"Choose a program to see where it is.", L"Escolha um programa para ver onde ele est\u00E1." };
}
