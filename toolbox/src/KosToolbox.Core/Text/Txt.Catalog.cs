namespace KosToolbox.Core.Text;

// The catalog entries written in C# (Catalog\KosCatalog*.cs: Tools actions, GPU › Tweaks, AMD Radeon) and the shown names of the catalog's tabs and groups.
// The entries of data\tweaks\*.json carry their Portuguese in the JSON ("pt"), not here.
public static partial class Txt
{
    /// <summary>
    /// The shown name of a catalog tab or group from its English key (the model keeps the key: Pages.WindowsTabs/WindowsGroups order by it).
    /// A text this table doesn't know (a group that already comes from Txt, a page title) is returned unchanged.
    /// </summary>
    public static string CatalogHeading(string english) => !UiLanguage.IsPortuguese ? english : english switch
    {
        // Windows tabs
        "Performance" => "Desempenho",
        "Gaming" => "Jogos",
        "Visuals" => "Visual",
        "System" => "Sistema",
        "Peripherals" => "Periféricos",
        "Security" => "Segurança",
        "Connectivity" => "Conectividade",
        // Windows groups
        "CPU and scheduling" => "CPU e agendamento",
        "Timers" => "Temporizadores",
        "Interrupts and DPC" =>"Interrupções e DPC",
        "Memory and storage" => "Memória e armazenamento",
        "Game Bar and Xbox" => "Game Bar e Xbox",
        "Graphics" => "Gráficos",
        "Game servers" => "Servidores de jogos",
        "Couch mode" => "Modo sofá",
        "Taskbar" => "Barra de tarefas",
        "Taskbar widget" => "Widget da barra de tarefas",
        "Dark mode" => "Modo escuro",
        "Start menu" => "Menu Iniciar",
        "File Explorer" => "Explorador de Arquivos",
        // The KOS page's tabs
        "Theme" => "Tema",
        "Search" => "Pesquisa",
        "Panels" => "Painéis",
        "Explorer" => "Explorador",
        "Shortcuts" => "Atalhos",
        "KOS apps" => "Apps do KOS",
        "Updates" => "Atualizações",
        "Apps" => "Aplicativos",
        "Search and notifications" => "Pesquisa e notificações",
        "Sign-in and input" => "Login e entrada",
        "Diagnostics" => "Diagnóstico",
        "Date and time" => "Data e hora",
        "Clipboard and capture" => "Área de transferência e captura",
        "Devices" => "Dispositivos",
        "Display" => "Tela",
        "Audio" => "Áudio",
        "Mouse and keyboard" => "Mouse e teclado",
        "Exploit mitigations" => "Proteção contra explorações",
        "Windows protections" => "Proteções do Windows",
        "Virtualization" => "Virtualização",
        "Anti-cheat compatibility" => "Compatibilidade com anticheat",
        "Network tuning" => "Ajustes de rede",
        "Network services" => "Serviços de rede",
        "Wireless" => "Sem fio",
        "Remote access" => "Acesso remoto",
        "Privacy" => "Privacidade",
        // Power
        "KOS profiles" => "Perfis do KOS",
        "Sleep and hibernation" => "Suspensão e hibernação",
        // Services
        "Accounts and sign-in" => "Contas e login",
        "Media" => "Mídia",
        "Power (laptops)" => "Energia (notebooks)",
        "Storage" => "Armazenamento",
        // Tools
        "Maintenance" => "Manutenção",
        "Fixes" => "Correções",
        "Sound" => "Som",
        "Folders" => "Pastas",
        // GPU
        "Control Panel and tray" => "Painel de Controle e bandeja",
        "Scheduled tasks" => "Tarefas agendadas",
        "Driver profiles (NVIDIA Profile Inspector)" => "Perfis do driver (NVIDIA Profile Inspector)",
        _ => english,
    };

    // ---------- Tools actions ----------
    public static string CatRestartExplorerName => L("Restart Explorer", "Reiniciar o Explorer");
    public static string CatRestartExplorerDescription => L("Applies interface settings that depend on Explorer.", "Aplica as configurações da interface que dependem do Explorer.");
    public static string CatRebootUefiName => L("Restart to UEFI settings", "Reiniciar nas configurações UEFI");
    public static string CatRebootUefiDescription => L("Restarts the computer now, straight into the UEFI (BIOS) setup. Save your work first. Needs a UEFI system.",
        "Reinicia o computador agora, direto na configuração do UEFI (BIOS). Salve seu trabalho antes. Precisa de um sistema UEFI.");
    public static string CatCleanupName => L("KOS cleanup", "Limpeza do KOS");
    public static string CatCleanupDescription => L("Removes devices missing for 7 days, Windows and user logs and temporary files, and the Windows Update download cache.",
        "Remove dispositivos ausentes há 7 dias, logs e arquivos temporários do Windows e do usuário, e o cache de downloads do Windows Update.");
    public static string CatCleanupButton => L("Clean up", "Limpar");
    public static string CatClearEventLogsName => L("Clear event logs", "Limpar logs de eventos");
    public static string CatClearEventLogsDescription => L("Clears every classic Event Viewer log; what they recorded can't be used for troubleshooting afterwards.",
        "Limpa todos os logs clássicos do Visualizador de Eventos; o que eles registraram não poderá ser usado para solucionar problemas depois.");
    public static string CatClearButton => L("Clear", "Limpar");
    public static string CatFixButton => L("Fix", "Corrigir");
    public static string CatFixVhdName => L("Fix Disk Management/VHD", "Corrigir Gerenciamento de Disco/VHD");
    public static string CatFixVhdDescription => L("Turns vds, defragsvc, vdrvroot and the virtual drive enumerator back on.", "Liga de novo vds, defragsvc, vdrvroot e o enumerador de unidades virtuais.");
    public static string CatFixCdromName => L("Fix CD/DVD drive", "Corrigir unidade de CD/DVD");
    public static string CatFixCdromDescription => L("Turns the cdrom driver back on.", "Liga de novo o driver cdrom.");
    public static string CatNetworkResetName => L("Reset network", "Redefinir a rede");
    public static string CatNetworkResetDescription => L("For slow or broken internet after network tweaks: removes the power-saving and wake overrides from every network adapter (each driver goes back to its default, undoing the Network page's changes) and the network power policies, resets Winsock and TCP/IP, renews the IP address and flushes the DNS and ARP caches. The connection drops for a moment. Firewall rules and Nagle's setting stay.",
        "Para internet lenta ou quebrada depois de ajustes de rede: remove as substituições de economia de energia e de despertar de todos os adaptadores de rede (cada driver volta ao padrão, desfazendo as mudanças da página Rede) e as políticas de energia da rede, redefine o Winsock e o TCP/IP, renova o endereço IP e limpa os caches de DNS e ARP. A conexão cai por um momento. As regras de firewall e a configuração do Nagle ficam.");
    public static string CatResetButton => L("Reset", "Redefinir");
    public static string CatFixTimeSyncName => L("Fix time sync", "Corrigir a sincronização de hora");
    public static string CatFixTimeSyncDescription => L("Registers the Windows Time service again, keeps the server chosen in Time server (NTP) and syncs the clock now.",
        "Registra o serviço Horário do Windows de novo, mantém o servidor escolhido em Servidor de horário (NTP) e sincroniza o relógio agora.");
    public static string CatFixPartitionToolsName => L("Fix partition tools (MiniTool)", "Corrigir ferramentas de partição (MiniTool)");
    public static string CatFixPartitionToolsDescription => L("For MiniTool Partition Wizard and similar tools that stop with \"Failed to modify registry\" when you move or resize the system drive and choose Restart Now: they add their job to the session manager's BootExecute list, which KOS deleted. This creates it again, empty, so Windows still skips its disk check at boot. A value that already exists stays as it is.",
        "Para o MiniTool Partition Wizard e ferramentas parecidas que param com \"Failed to modify registry\" ao mover ou redimensionar a unidade do sistema e escolher Restart Now: elas acrescentam o trabalho delas à lista BootExecute do gerenciador de sessão, que o KOS excluiu. Isto a cria de novo, vazia, para o Windows continuar pulando a verificação de disco no boot. Um valor que já existe fica como está.");
    public static string CatVbsUnlockName => L("Clear the VBS UEFI lock", "Remover o bloqueio UEFI do VBS");
    public static string CatVbsUnlockDescription => L("When VBS or Credential Guard was turned on \"with UEFI lock\", the setting is also stored in the firmware and Windows keeps it on even after the registry turns it off. " +
        "This schedules Microsoft's SecConfig.efi for the next restart: at boot it asks you to confirm (press the key it shows), then clears the lock. Turn VBS off and restart first; use this only if VBS still runs.",
        "Quando o VBS ou o Credential Guard foi ligado \"com bloqueio UEFI\", a configuração também fica guardada no firmware e o Windows a mantém ligada mesmo depois de o registro desligá-la. " +
        "Isto agenda o SecConfig.efi da Microsoft para o próximo reinício: no boot ele pede uma confirmação (pressione a tecla que ele mostra) e então remove o bloqueio. Desligue o VBS e reinicie antes; use isto só se o VBS ainda estiver rodando.");
    public static string CatScheduleButton => L("Schedule", "Agendar");
    public static string CatVolumeMixerName => L("Volume mixer", "Mixer de volume");
    public static string CatVolumeMixerDescription => L("Per-app volume and output device (Settings › System › Sound › Volume mixer).", "Volume e dispositivo de saída por aplicativo (Configurações › Sistema › Som › Mixer de volume).");
    public static string CatSoundPanelName => L("Sound control panel", "Painel de controle de som");
    public static string CatSoundPanelDescription => L("Playback and recording devices, default device, format, enhancements and exclusive mode.", "Dispositivos de reprodução e gravação, dispositivo padrão, formato, aprimoramentos e modo exclusivo.");
    public static string CatSetupScriptsName => L("KOS setup scripts", "Scripts de instalação do KOS");
    public static string CatSetupScriptsDescription => L("Opens the Setup folder with the original scripts.", "Abre a pasta Setup com os scripts originais.");
    public static string CatPostSetupLogsName => L("Post-setup logs", "Logs pós-instalação");
    public static string CatPostSetupLogsDescription => L("Opens the logs written by the KOS RunOnce.", "Abre os logs gravados pelo RunOnce do KOS.");

    // ---------- GPU › Tweaks (NVIDIA) ----------
    public static string NvDriverNotInstalled => L("The NVIDIA driver isn't installed.", "O driver NVIDIA não está instalado.");
    public static string NvPstateName => L("Dynamic P-states", "P-states dinâmicos");
    public static string NvPstateDescription => L("Lets the GPU lower clocks and voltage when idle. Off keeps it at full clocks (P0) all the time: more heat and power use.",
        "Deixa a GPU baixar clocks e tensão quando ociosa. Desligado a mantém nos clocks máximos (P0) o tempo todo: mais calor e consumo.");
    public static string NvHdcpName => L("HDCP (copy protection)", "HDCP (proteção contra cópia)");
    public static string NvHdcpDescription => L("High-bandwidth Digital Content Protection on HDMI/DisplayPort. Off can stop protected video (streaming services, Blu-ray) from playing.",
        "High-bandwidth Digital Content Protection no HDMI/DisplayPort. Desligado pode impedir a reprodução de vídeo protegido (serviços de streaming, Blu-ray).");
    public static string NvMsiName => L("MSI mode (GPU)", "Modo MSI (GPU)");
    public static string NvMsiDescription => L("Message-signaled interrupts for the GPU, with the interrupt priority left undefined. The same values as Devices › Interrupts.",
        "Interrupções sinalizadas por mensagem para a GPU, com a prioridade de interrupção indefinida. Os mesmos valores de Dispositivos › Interrupções.");
    public static string NvWriteCombiningName => L("Write combining", "Combinação de escrita");
    public static string NvWriteCombiningDescription => L("The driver's write-combined memory writes. The NVIDIA tool turns it off (DisableWriteCombining).",
        "As escritas de memória combinadas (write-combined) do driver. A ferramenta NVIDIA as desliga (DisableWriteCombining).");
    public static string NvTelemetryName => L("Driver telemetry", "Telemetria do driver");
    public static string NvTelemetryDescription => L("Telemetry sent by the display driver (SendTelemetryData).", "Telemetria enviada pelo driver de vídeo (SendTelemetryData).");
    public static string NvLoggingName => L("Driver event logging", "Log de eventos do driver");
    public static string NvLoggingDescription => L("Warning, paging, event and error entries the driver writes to the event log.", "Entradas de aviso, paginação, evento e erro que o driver grava no log de eventos.");
    public static string NvDisplayPowerSavingName => L("Display power saving", "Economia de energia da tela");
    public static string NvDisplayPowerSavingDescription => L("The driver's display power saving.", "A economia de energia da tela feita pelo driver.");
    public static string NvEccName => L("Error correcting code (ECC)", "Código de correção de erros (ECC)");
    public static string NvEccDescription => L("ECC on the GPU memory: catches and fixes memory errors, at a small cost in performance and usable VRAM. Available on cards that support it (workstation and data-center cards, and some GeForce RTX 40/50 like the RTX 4090 and 5090); detected through the driver.",
        "ECC na memória da GPU: detecta e corrige erros de memória, com um pequeno custo de desempenho e de VRAM utilizável. Disponível nas placas que o suportam (placas de workstation e de data center, e algumas GeForce RTX 40/50 como a RTX 4090 e a 5090); detectado pelo driver.");
    public static string NvRegistryTweaksName => L("Driver registry tweaks", "Ajustes de registro do driver");
    public static string NvRegistryTweaksDescription => L("About 70 driver registry values that turn off power gating, clock gating, ASPM, idle slowdown and several protections. " +
        "Optimized keeps the GPU at full power all the time: more heat and power. Driver default removes every override. " +
        "Optimized also turns off DSC (high-refresh modes may go black), HDCP 2.2 (protected video stops) and ECC.",
        "Cerca de 70 valores de registro do driver que desligam power gating, clock gating, ASPM, a redução de clock em ociosidade e várias proteções. " +
        "Otimizado mantém a GPU em potência máxima o tempo todo: mais calor e consumo. Padrão do driver remove todas as substituições. " +
        "Otimizado também desliga o DSC (modos de alta taxa de atualização podem ficar com a tela preta), o HDCP 2.2 (vídeo protegido para) e o ECC.");
    public static string NvOptimized => L("Optimized", "Otimizado");
    public static string NvRegistryTweaksConfirmation => L("Optimized turns off DSC (high-refresh modes may go black), HDCP 2.2 (streaming DRM stops working) and ECC. The GPU stays at full power all the time. Driver default undoes it after a restart.",
        "Otimizado desliga o DSC (modos de alta taxa de atualização podem ficar com a tela preta), o HDCP 2.2 (o DRM de streaming para de funcionar) e o ECC. A GPU fica em potência máxima o tempo todo. Padrão do driver desfaz isso depois de um reinício.");
    public static string NvContainerName => L("NVIDIA Control Panel (Display Container service)", "Painel de Controle NVIDIA (serviço Display Container)");
    public static string NvContainerDescription => L("The NVDisplay.ContainerLocalSystem service, which the NVIDIA Control Panel and the tray icon need.",
        "O serviço NVDisplay.ContainerLocalSystem, de que o Painel de Controle NVIDIA e o ícone da bandeja precisam.");
    public static string NvTrayName => L("NVIDIA tray icon", "Ícone da NVIDIA na bandeja");
    public static string NvTrayDescription => L("The NVIDIA icon in the notification area.", "O ícone da NVIDIA na área de notificação.");
    public static string NvDlssIndicatorName => L("DLSS indicator", "Indicador de DLSS");
    public static string NvDlssIndicatorDescription => L("Shows the DLSS version and mode in the corner of games that use it.", "Mostra a versão e o modo do DLSS no canto dos jogos que o usam.");
    public static string NvTasksName => L("NVIDIA scheduled tasks", "Tarefas agendadas da NVIDIA");
    public static string NvTasksDescription => L("Crash reports (NvTmRep), the daily driver update check and the GeForce Experience self-update. Tasks that don't exist are skipped.",
        "Relatórios de falha (NvTmRep), a verificação diária de atualização do driver e a autoatualização do GeForce Experience. Tarefas que não existem são puladas.");

    public static string NvProfileBasic => L("Basic profile", "Perfil básico");
    public static string NvProfileLatency => L("Latency profile", "Perfil de latência");
    public static string NvProfileFps => L("FPS average profile", "Perfil de média de FPS");
    public static string NvImportButton => L("Import", "Importar");
    public static string NvProfileDescription(string id) => L($"Imports the bundled {id}.nip (checked against its pinned SHA-256; nothing is downloaded) into the driver, replacing the settings of the profile it targets, the global Base profile (like Profile Inspector's Replace): it turns G-SYNC/VRR and V-Sync off, sets the power mode to maximum performance, limits pre-rendered frames to 1, removes the shader cache size limit, zeroes the driver's event-log thresholds and, in the latency and FPS profiles, changes texture LOD bias. The previous settings are saved as a .nip backup first.",
        $"Importa o {id}.nip incluído (conferido com o SHA-256 fixado; nada é baixado) para o driver, substituindo as configurações do perfil a que ele se aplica, o perfil global Base (como o Replace do Profile Inspector): desliga G-SYNC/VRR e V-Sync, define o modo de energia como desempenho máximo, limita os quadros pré-renderizados a 1, remove o limite de tamanho do cache de shaders, zera os limites do log de eventos do driver e, nos perfis de latência e FPS, muda o LOD bias das texturas. As configurações anteriores são salvas antes num backup .nip.");
    public static string NvShaderCacheName => L("Clear shader cache", "Limpar cache de shaders");
    public static string NvShaderCacheDescription => L(@"Deletes the NVIDIA shader cache (%LocalAppData%\NVIDIA\DXCache and GLCache). Games rebuild it, so the first launch after is slower.",
        @"Exclui o cache de shaders da NVIDIA (%LocalAppData%\NVIDIA\DXCache e GLCache). Os jogos o refazem, então a primeira abertura depois é mais lenta.");
    static string NvDebloatRemoves => L("telemetry (NvTelemetry64), NvCamera, NVWMI, the CUDA PTX JIT compiler, NVENC/NVDEC Media Foundation encoders (nvEncMFT/nvDevMFT), nvtopps, the profile updater and debug tools. Deleted driver files only come back by reinstalling the driver.",
        "telemetria (NvTelemetry64), NvCamera, NVWMI, o compilador JIT do CUDA PTX, os codificadores Media Foundation de NVENC/NVDEC (nvEncMFT/nvDevMFT), nvtopps, o atualizador de perfis e as ferramentas de depuração. Arquivos do driver excluídos só voltam reinstalando o driver.");
    public static string NvDebloatName => L("Driver debloat (keeps NVIDIA app / GeForce Experience)", "Limpeza do driver (mantém NVIDIA app / GeForce Experience)");
    public static string NvDebloatDescription => L("Advanced. Deletes driver components: " + NvDebloatRemoves + " Apps that use NVENC through Media Foundation or CUDA PTX may stop working until then.",
        "Avançado. Exclui componentes do driver: " + NvDebloatRemoves + " Apps que usam NVENC pelo Media Foundation ou CUDA PTX podem parar de funcionar até lá.");
    public static string NvDebloatAppName => L("Driver debloat (without NVIDIA app / GeForce Experience)", "Limpeza do driver (sem NVIDIA app / GeForce Experience)");
    public static string NvDebloatAppDescription => L("Advanced. Same as above, and also removes C:\\Program Files\\NVIDIA Corporation and the capture libraries (NvFBC/NvIFR) the NVIDIA app, GeForce Experience and some streaming apps use.",
        "Avançado. O mesmo que acima, e também remove C:\\Program Files\\NVIDIA Corporation e as bibliotecas de captura (NvFBC/NvIFR) que o NVIDIA app, o GeForce Experience e alguns apps de streaming usam.");
    public static string NvDebloatButton => L("Debloat", "Limpar");
    public static string NipImported(string name, int applied, string backupDir) => L($"{name}.nip imported: {applied} driver setting(s) written, replacing the profile's previous settings (backup in {backupDir}).",
        $"{name}.nip importado: {applied} configuração(ões) do driver gravada(s), substituindo as configurações anteriores do perfil (backup em {backupDir}).");
    /// <summary>Appended to <see cref="NipImported"/> (it starts with a space).</summary>
    public static string NipNotInDriver(string list) => L($" Not in this driver: {list}.", $" Fora deste driver: {list}.");
    public static string ShaderCacheCleared(int deleted, int skipped) => skipped == 0
        ? L($"{deleted} files deleted.", $"{deleted} arquivos excluídos.")
        : L($"{deleted} files deleted; {skipped} in use were skipped (close the games and try again).", $"{deleted} arquivos excluídos; {skipped} em uso foram pulados (feche os jogos e tente de novo).");

    // ---------- GPU › AMD Radeon ----------
    public static string AmdTweaksName => L("Radeon driver tweaks", "Ajustes do driver Radeon");
    public static string AmdTweaksDescription => L("Driver overrides for Radeon cards. Safe turns off AMD telemetry, Chill, Boost, PCIe link power saving and spread spectrum, removes the ULPS overrides, " +
        "disables the AMD crash defender and logging services, and turns off Multi-Plane Overlay. Experimental also turns off clock gating, power gating and deep sleep " +
        "and forces the highest power state: more heat and power use, and not advised on RX 7000 and RX 9000 cards. Full (not recommended) adds about 250 more overrides, " +
        "including turning off the driver's thermal management and the hardware thermal protection. Driver default removes the overrides the other modes write and sets the four AMD services back to automatic; it leaves the ULPS and D3cold values as they are. Applied to every AMD adapter.",
        "Substituições do driver para placas Radeon. Seguro desliga a telemetria da AMD, Chill, Boost, a economia de energia do link PCIe e o spread spectrum, remove as substituições de ULPS, " +
        "desativa os serviços de crash defender e de log da AMD e desliga o Multi-Plane Overlay. Experimental também desliga clock gating, power gating e deep sleep " +
        "e força o estado de energia mais alto: mais calor e consumo, e não é recomendado em placas RX 7000 e RX 9000. Completo (não recomendado) acrescenta cerca de 250 substituições, " +
        "incluindo desligar o gerenciamento térmico do driver e a proteção térmica do hardware. Padrão do driver remove as substituições que os outros modos gravam e devolve os quatro serviços da AMD ao automático; deixa os valores de ULPS e D3cold como estão. Aplicado a todos os adaptadores AMD.");
    public static string AmdSafe => L("Safe", "Seguro");
    public static string AmdExperimental => "Experimental";
    public static string AmdFull => L("Full (not recommended)", "Completo (não recomendado)");
    public static string AmdTweaksSecurityNote => L("Full turns off the driver's thermal management, the hardware thermal protection and the VR-hot and thermal-out signals: nothing slows the card down when it overheats, which can damage it. Watch temperatures, and go back to Safe at the first crash or artifact.",
        "Completo desliga o gerenciamento térmico do driver, a proteção térmica do hardware e os sinais VR-hot e thermal-out: nada reduz a velocidade da placa quando ela superaquece, o que pode danificá-la. Fique de olho nas temperaturas e volte para Seguro no primeiro travamento ou artefato.");
    public static string AmdTweaksConfirmation => L("Experimental keeps the GPU at full clocks and turns off thermal auto-throttling: watch temperatures, and go back to Safe if you see crashes or artifacts.",
        "Experimental mantém a GPU nos clocks máximos e desliga a redução térmica automática: fique de olho nas temperaturas e volte para Seguro se aparecerem travamentos ou artefatos.");
    public static string AmdExtrasName => L("AMD Software extras", "Extras do AMD Software");
    public static string AmdExtrasDescription => L("Automatic update checks, the tray icon, web content (news and ads), toast notifications and animations of AMD Software: Adrenalin Edition, for this user. Off turns them off.",
        "Verificações automáticas de atualização, o ícone da bandeja, conteúdo da web (notícias e anúncios), notificações e animações do AMD Software: Adrenalin Edition, para este usuário. Desligado os desliga.");
    public static string AmdSlimmerDescription => L("Removes the parts of AMD Software you don't use (installers, telemetry, the overlay and other components) and its startup entries and tasks. Opens the tool from the KOS tools folder.",
        "Remove as partes do AMD Software que você não usa (instaladores, telemetria, o overlay e outros componentes) e as entradas e tarefas de inicialização dele. Abre a ferramenta da pasta de ferramentas do KOS.");
}
