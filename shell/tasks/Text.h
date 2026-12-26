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
    inline const Pair Options{ L"Options", L"Op\u00E7\u00F5es" };
    inline const Pair Exit{ L"E&xit", L"Sai&r" };
    inline const Pair AlwaysOnTop{ L"&Always on top", L"&Sempre vis\u00EDvel" };
    inline const Pair Style{ L"&Style", L"&Estilo" };
    inline const Pair StyleClassic{ L"Classic", L"Cl\u00E1ssico" };
    inline const Pair StyleRounded{ L"Rounded", L"Arredondado" };
    inline const Pair StyleCompact{ L"Compact", L"Compacto" };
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
    inline const Pair Read{ L"Read", L"Leitura" };
    inline const Pair Write{ L"Write", L"Grava\u00E7\u00E3o" };
    inline const Pair Response{ L"Response", L"Resposta" };
    inline const Pair Send{ L"Send", L"Envio" };
    inline const Pair Receive{ L"Receive", L"Recebimento" };
    inline const Pair Adapter{ L"Adapter", L"Adaptador" };
    inline const Pair LinkSpeed{ L"Link speed", L"Velocidade do link" };

    // performance, the Classic style's: what stands at the right of the large numbers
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
}
