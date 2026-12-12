using KosToolbox.Core.Startup;

namespace KosToolbox.Core.Text;

/// <summary>UI texts (window, pages, dialogs). The XAML uses {x:Static t:Txt.Name}.</summary>
public static partial class Txt
{
    // ---------- confirmation of high-risk changes ----------
    public static string RiskApply => L("Apply anyway", "Aplicar mesmo assim");
    public static string RiskRestore => L("Restore anyway", "Restaurar mesmo assim");
    public static string ServicesRiskName => L("restoring services", "restaurar serviços");
    public static string KosDefenderRiskName => L("Defender and SmartScreen", "Defender e SmartScreen");
    public static string KosDefenderRisk => L("The selected items change Windows Defender or SmartScreen settings, services or tasks to match the KOS list. Some of them turn protection off, and removing Defender's service keys cannot be undone.",
        "Os itens selecionados mudam configurações, serviços ou tarefas do Windows Defender ou do SmartScreen para ficarem como na lista do KOS. Alguns desligam a proteção, e remover as chaves de serviço do Defender não pode ser desfeito.");
    public static string RiskTitle(string name) => L($"High-risk change: {name}", $"Mudança de alto risco: {name}");
    /// <summary>The engine's answer when a risky option arrives without the user's confirmation.</summary>
    public static string ConfirmationRequired(string consequence) => L($"Not applied: this change needs a confirmation first. {consequence}", $"Não aplicado: esta mudança precisa de uma confirmação antes. {consequence}");
    /// <summary>The dialog's text: the consequence first, then how to go back.</summary>
    public static string RiskMessage(string consequence) => L($"{consequence}\n\nYou can set it back later from this page.", $"{consequence}\n\nDá para voltar depois por esta página.");

    // ---------- window and navigation ----------
    public static string WindowTitle => "KOS Toolbox";
    public static string WindowTitleAdmin => L("KOS Toolbox (Administrator)", "KOS Toolbox (Administrador)");
    public static string Navigation => L("Navigation", "Navegação");
    public static string Tabs => L("Tabs", "Abas");
    public static string SearchPlaceholder => L("Search", "Pesquisar");
    public static string SearchSettings => L("Search settings", "Pesquisar configurações");
    /// <summary>The key that puts the cursor in the search box, as the keyboard says it (the same in both languages).</summary>
    public static string SearchKey => "Ctrl K";
    public static string ClearSearch => L("Clear search", "Limpar pesquisa");
    public static string RefreshTooltip => L("Read the system state again (F5)", "Ler o estado do sistema de novo (F5)");
    public static string FilterPlaceholder => L("Filter", "Filtrar");
    public static string SearchSubtitle => L("Matches by name and description on every page.", "Resultados por nome e descrição em todas as páginas.");
    public static string NothingMatches => L("Nothing matches the search or the filter. Clear it to see everything.", "Nada corresponde à pesquisa ou ao filtro. Limpe para ver tudo.");
    public static string NoSearchResults => L("No setting or action matches the search.", "Nenhuma configuração ou ação corresponde à pesquisa.");
    public static string SearchResults(string query) => L($"Results for \"{query}\"", $"Resultados para \"{query}\"");

    public static string NavOverview => L("Overview", "Visão geral");
    public static string NavWindows => "Windows";
    public static string NavHardware => "Hardware";
    public static string NavApps => L("Apps", "Aplicativos");
    public static string NavDiagnose => L("Diagnose", "Diagnosticar");
    public static string NavCollapse => L("Collapse", "Recolher");
    public static string NavCollapseTooltip => L("Collapse the menu", "Recolher o menu");
    public static string NavExpandTooltip => L("Expand the menu", "Expandir o menu");

    // The other KOS apps, opened from the sidebar
    public static string OpenApp => L("Open", "Abrir");
    public static string AppGovernorLink => "Governor";
    public static string AppGovernorSubtitle => L("Opens KOS Governor: process rules, gamemode and the GPU fan curve.", "Abre o KOS Governor: regras de processos, Gamemode e a curva da ventoinha da GPU.");
    public static string AppFirewall => "KOS Firewall";
    public static string AppFirewallLink => "Firewall";
    public static string AppFirewallSubtitle => L("Opens KOS Firewall: the allow-list firewall, Windows Firewall and the hosts file.", "Abre o KOS Firewall: o firewall por lista de permissões, o Firewall do Windows e o arquivo hosts.");
    public static string AppBuilderLink => "Builder";
    public static string AppBuilderSubtitle => L("Opens KOS Builder: builds the KOS ISO from a Windows ISO folder.", "Abre o KOS Builder: cria a ISO do KOS a partir de uma pasta de ISO do Windows.");
    public static string AppNotInstalled(string name, string path) => L($"{name} isn't installed ({path}).", $"{name} não está instalado ({path}).");
    public static string PageHome => L("Home", "Início");
    public static string PageHomeSubtitle => L("Hardware, system status and pending changes.", "Hardware, estado do sistema e mudanças pendentes.");

    // ---------- Home: list and inspector ----------
    public static string HomeLook(int count) => count == 0 ? L("Nothing needs a look", "Nada precisa de atenção")
        : count == 1 ? L("1 thing needs a look", "1 coisa precisa de atenção") : L($"{count} things need a look", $"{count} coisas precisam de atenção");
    public static string HomeGamemode => "Gamemode";
    public static string HomeLastSession(string game, string line) => L($"Last session: {game}, {line}", $"Última sessão: {game}, {line}");
    public static string HomeNoSession => L("No gamemode session recorded yet.", "Nenhuma sessão do Gamemode registrada ainda.");
    public static string HomeGamemodeLink => L("What gamemode changes", "O que o Gamemode muda");
    public static string HomeKeepPlaying => L("Keep playing", "Continuar jogando");
    public static string HomeAllGames => L("All games", "Ver todos");
    public static string HomeSystemStatus => L("System status", "Estado do sistema");
    public static string HomePendingTitle => L("Pending changes", "Mudanças pendentes");
    public static string HomeSixtySeconds => L(" · 60 seconds", " · 60 segundos");
    public static string HomeGraphUsage => L("Utilization", "Utilização");
    public static string HomeGraphMemory => L("In use", "Em uso");
    public static string HomeGraphDisk => L("Active time", "Tempo ativo");
    public static string HomeGraphNetwork => L("Send and receive", "Envio e recebimento");
    public static string HomePending(int count) => count == 0 ? NothingPendingRestart
        : count == 1 ? L("1 change takes effect after a restart", "1 mudança vale depois de reiniciar")
        : L($"{count} changes take effect after a restart", $"{count} mudanças valem depois de reiniciar");
    public static string HomeStatusCount(int count) => L($"{count} settings and checks, read now", $"{count} configurações e verificações, lidas agora");

    // ---------- Home › System status checks ----------
    public static string StatusRefresh(string? monitor) => monitor is null ? L("Refresh rate", "Taxa de atualização") : L($"Refresh rate · {monitor}", $"Taxa de atualização · {monitor}");
    public static string StatusRefreshValue(int hz, int best, int width, int height) => best > hz
        ? L($"{hz} Hz, but the monitor can do {best} Hz at {width}×{height}: choose it in Windows display settings or on the GPU page",
            $"{hz} Hz, mas o monitor aceita {best} Hz em {width}×{height}: escolha nas configurações de tela do Windows ou na página GPU")
        : L($"{hz} Hz (the highest at {width}×{height})", $"{hz} Hz (a maior em {width}×{height})");
    public static string StatusRebar => "Resizable BAR";
    public static string StatusGpuLink => L("GPU PCIe link", "Link PCIe da GPU");
    public static string StatusRebarValue(ulong bar1, ulong vram) => bar1 >= vram / 2
        ? L($"On ({bar1 / 1048576:N0} MB window)", $"Ligado (janela de {bar1 / 1048576:N0} MB)")
        : L($"Off ({bar1 / 1048576:N0} MB window; needs a card, board and BIOS that support it)", $"Desligado (janela de {bar1 / 1048576:N0} MB; precisa de placa de vídeo, placa-mãe e BIOS compatíveis)");
    public static string StatusGpuLinkValue(uint? linkGen, uint? width, uint? cardGen) =>
        L($"Up to Gen {linkGen?.ToString() ?? "?"} x{width?.ToString() ?? "?"}", $"Até Gen {linkGen?.ToString() ?? "?"} x{width?.ToString() ?? "?"}")
        + (cardGen > linkGen ? L($" (the card supports Gen {cardGen}: the slot or the BIOS limits it)", $" (a placa aceita Gen {cardGen}: o slot ou a BIOS limita)") : "");
    public static string StatusStability => L("Crashes (30 days)", "Travamentos (30 dias)");
    public static string StatusCpuFrequency => L("CPU frequency", "Frequência da CPU");
    public static string CpuFreqFixed(int nominalMhz) => L($"Fixed by the BIOS (EIST and Speed Shift off: no P-states for Windows; nominal {nominalMhz} MHz). The power plan's processor settings, EPP and the IntelPPM/AmdPPM drivers don't change it.",
        $"Fixada pela BIOS (EIST e Speed Shift desligados: sem P-states para o Windows; nominal {nominalMhz} MHz). As configurações de processador do plano de energia, o EPP e os drivers IntelPPM/AmdPPM não a mudam.");
    public static string CpuFreqCppc => "Windows (CPPC / Speed Shift)";
    public static string CpuFreqPStates => "Windows (ACPI P-states)";

    public static string StatusBypassIo(string drive) => $"BypassIO (DirectStorage) · {drive}";
    public static string StatusBypassIoValue(bool supported, string? driver, string? reason) => supported ? L("Supported", "Compatível")
        : L($"Blocked{(driver is null ? "" : $" by {driver}")}{(reason is null ? "" : $": {reason}")}", $"Bloqueado{(driver is null ? "" : $" por {driver}")}{(reason is null ? "" : $": {reason}")}");
    public static string PageWindows => L("Tweaks", "Ajustes");
    public static string TabGeneral => L("General", "Geral");
    public static string PageWindowsSubtitle => L("Performance, gaming, visuals, system, peripherals, security and connectivity.", "Desempenho, jogos, visual, sistema, periféricos, segurança e conectividade.");
    public static string PageStartup => L("Startup", "Inicialização");
    public static string PageStartupSubtitle => L("What starts with Windows, by source. Disabling keeps the entry so it can be enabled again.", "O que inicia com o Windows, por origem. Desativar mantém a entrada, para poder ativar de novo.");
    public static string PagePower => L("Power", "Energia");
    public static string PagePowerSubtitle => L("KOS power profiles and the power plan editor.", "Perfis de energia do KOS e o editor de planos de energia.");
    public static string PageServices => L("Services", "Serviços");
    public static string PageServicesSubtitle => L("Optional services and snapshots: capture, compare and restore startup types.", "Serviços opcionais e snapshots: salvar, comparar e restaurar tipos de inicialização.");
    public static string TabServiceOptions => L("Options", "Opções");
    public static string TabServiceSnapshots => "Snapshots";
    public static string ServiceOptionsExplanation => L("Windows services and drivers that KOS leaves as a choice. The start type applies after a restart; Windows default marks what a clean Windows uses.",
        "Serviços e drivers do Windows que o KOS deixa como escolha. O tipo de inicialização vale depois de reiniciar; Padrão do Windows marca o que um Windows limpo usa.");
    public static string StartAutomatic => L("Automatic", "Automático");
    public static string StartManual => "Manual";
    public static string StartSystem => L("On (system start)", "Ligado (início do sistema)");
    public static string StartBoot => L("On (boot start)", "Ligado (início do boot)");
    public static string StartWindowsDefault => L(" (Windows default)", " (padrão do Windows)");
    public static string PageTools => L("Tools", "Ferramentas");
    public static string PageToolsSubtitle => L("KOS programs, maintenance and fixes.", "Programas do KOS, manutenção e correções.");
    public static string PageSettings => L("Settings", "Configurações");
    public static string PageSettingsSubtitle => L("Preferences, logs and information about the toolbox.", "Preferências, logs e informações sobre o Toolbox.");

    // ---------- operations ----------
    public static string Applying => L("Applying…", "Aplicando…");
    public static string Restoring => L("Restoring…", "Restaurando…");
    public static string RunningAction => L("Running…", "Executando…");
    public static string Reading => L("Reading…", "Lendo…");
    public static string RestartingExplorer => L("Restarting Explorer…", "Reiniciando o Explorer…");
    public static string WaitingForOther => L("Waiting for another change to finish…", "Esperando outra mudança terminar…");
    public static string WaitingForElevation => L("Waiting for the administrator prompt (UAC)…", "Esperando a confirmação de administrador (UAC)…");
    public static string CancelledBeforeStart => L("Cancelled before it started. Nothing was changed.", "Cancelado antes de começar. Nada foi mudado.");
    public static string PendingDiscarded(int count) => count == 1 ? L("1 unsaved change discarded.", "1 mudança não salva descartada.") : L($"{count} unsaved changes discarded.", $"{count} mudanças não salvas descartadas.");
    public static string NotOpened(string problem) => L($"{problem} It wasn't opened.", $"{problem} Não foi aberto.");
    public static string ChangeInProgress => L("A change is still being applied.", "Uma mudança ainda está sendo aplicada.");
    public static string ChangeInProgressTitle => L("Change in progress", "Mudança em andamento");
    public static string CloseWhileBusy => L("A change is still being applied. Close anyway? The running process continues until it finishes.", "Uma mudança ainda está sendo aplicada. Fechar mesmo assim? O processo em andamento continua até terminar.");
    public static string UnexpectedError => L("Unexpected error", "Erro inesperado");
    public static string UnexpectedErrorDetail(string message, string? logFile) =>
        message + "\n\n" + (logFile is null ? L("The log couldn't be written (see Settings).", "Não foi possível escrever o log (veja Configurações).") : L($"Details are in the log: {logFile}", $"Os detalhes estão no log: {logFile}"));
    public static string Activate => L("Activate", "Ativar");
    public static string RestartNow => L("Restart now", "Reiniciar agora");
    public static string RestartAsAdmin => L("Restart as administrator", "Reiniciar como administrador");
    public static string Modified => L("Modified", "Modificado");

    // ---------- tweak cards ----------
    public static string PartialTooltip => L("Some of the values this setting uses match an option and others don't. Choosing an option applies all of its values.", "Alguns valores deste ajuste correspondem a uma opção e outros não. Escolher uma opção aplica todos os valores dela.");
    public static string RestartPendingTooltip => L("The setting was written; Windows uses it only after a restart.", "O ajuste foi gravado; o Windows só o usa depois de reiniciar.");
    public static string NeedsRestartTooltip => L("Takes effect after a restart.", "Vale depois de reiniciar.");
    public static string NeedsRestartAfterTooltip => L("Needs a restart afterwards.", "Precisa reiniciar depois.");
    public static string NeedsAdminTooltip => L("Asks for administrator confirmation (UAC).", "Pede confirmação de administrador (UAC).");
    public static string RestartExplorerNow => L("Restart Explorer now", "Reiniciar o Explorer agora");
    public static string NotKosValue => L("Not the KOS value", "Fora do valor do KOS");
    public static string CatalogFilters => L("Show", "Mostrar");
    public static string CatalogFilterAll(int n) => L($"All {n}", $"Todos {n}");
    public static string CatalogFilterNotKos(int n) => L($"Not the KOS value {n}", $"Fora do valor do KOS {n}");
    public static string CatalogFilterRestart(int n) => L($"Waiting for restart {n}", $"Aguardando reinício {n}");
    public static string CatalogFilterEmpty => L("No setting of this tab is in that state. Choose All to see every setting.", "Nenhum ajuste desta aba está nesse estado. Escolha Todos para ver todos os ajustes.");
    public static string MoreInformation => L("More information", "Mais informações");
    public static string RestorePreviousMenu => L("Restore previous state", "Restaurar o estado anterior");
    public static string RestoreOriginalMenu => L("Restore original state (before the toolbox)", "Restaurar o estado original (antes do Toolbox)");
    public static string DetailsMenu => L("Details and source", "Detalhes e fonte");
    /// <summary><paramref name="profile"/>: security profile, only for tweaks whose default depends on it.</summary>
    public static string KosDefaultMenu(string? label, string? profile = null) => (label, profile) switch
    {
        (null, null) => L("KOS default: not defined", "Padrão do KOS: não definido"),
        (null, _) => L($"KOS default: not defined in the {profile} profile", $"Padrão do KOS: não definido no perfil {profile}"),
        (_, null) => L($"Apply KOS default ({label})", $"Aplicar o padrão do KOS ({label})"),
        _ => L($"Apply KOS default for {profile} ({label})", $"Aplicar o padrão do KOS para {profile} ({label})"),
    };
    public static string WindowsDefaultMenu(string? label) => label is null ? L("Windows default: not documented", "Padrão do Windows: não documentado") : L($"Apply Windows default ({label})", $"Aplicar o padrão do Windows ({label})");

    public static string DetailState => L("Current state", "Estado atual");
    public static string DetailSource => L("Source", "Fonte");
    public static string DetailScript => L("Applied by script", "Aplicado por script");
    public static string DetailAdmin => L("Administrator", "Administrador");
    public static string DetailRestart => L("Restart", "Reiniciar");
    public static string DetailRequired => L("Required", "Necessário");
    public static string DetailNotRequired => L("Not required", "Não necessário");
    public static string DetailSaved => L("Saved states", "Estados salvos");
    public static string DetailReadings => L("Values read now", "Valores lidos agora");
    public static string DetailSetting => L("Setting", "Configuração");
    public static string DetailValue => L("Value", "Valor");
    public static string DetailMissing => L("(missing)", "(ausente)");
    public static string DetailHowDetermined => L("✓ matches the option in that column, ✗ doesn't, – the option doesn't use this value. An option is selected only when all its values match; a missing value matches only options defined by its absence.",
        "✓ corresponde à opção daquela coluna, ✗ não corresponde, – a opção não usa este valor. Uma opção só fica selecionada quando todos os valores dela correspondem; um valor ausente só corresponde a opções definidas pela ausência dele.");
    public static string DetailSavedStates(DateTime? original, DateTime? previous) => string.Join("  ·  ",
        new[] { original is { } o ? L($"Original {o:g}", $"Original {o:g}") : null, previous is { } p ? L($"Before the last change {p:g}", $"Antes da última mudança {p:g}") : null }.Where(s => s is not null));

    // ---------- KOS defaults ----------
    public static string ApplyKosDefaults => L("Apply KOS defaults", "Aplicar os padrões do KOS");
    public static string ApplyKosDefaultsTooltip => L("Applies right away every setting on this page whose KOS default was verified in the project files. "
            + "Security settings use the defaults of the KOS security profile (Basic or Advanced).",
        "Aplica na hora cada ajuste desta página cujo padrão do KOS foi verificado nos arquivos do projeto. "
            + "Os ajustes de segurança usam os padrões do perfil de segurança do KOS (Básico ou Avançado).");
    public static string KosDefaultsNothing => L("The settings on this page that have a KOS default already use it (or couldn't be read).", "Os ajustes desta página que têm padrão do KOS já o usam (ou não puderam ser lidos).");
    public static string KosDefaultsResult(int ok, int total) => ok == total
        ? L($"{ok} settings applied and verified.", $"{ok} ajustes aplicados e verificados.")
        : L($"{ok} of {total} settings applied and verified. See the message on the cards that failed.", $"{ok} de {total} ajustes aplicados e verificados. Veja a mensagem nos cartões que falharam.");
    public static string KosDefaultsWarned(IEnumerable<string> names) =>
        L($"These reduce Windows protections or can't be undone: {string.Join(", ", names)}.", $"Estes reduzem proteções do Windows ou não podem ser desfeitos: {string.Join(", ", names)}.");

    // ---------- Home ----------
    public static string NothingPendingRestart => L("No change is waiting for a restart.", "Nenhuma mudança esperando reiniciar.");
    public static string HomeLocationWarning => L(@"For system changes, install the toolbox in C:\Program Files\KOS Toolbox. In folders standard users can change (Downloads, Documents, ProgramData), a file placed next to the .exe could run with the administrator rights the toolbox asks for.",
        @"Para mudanças no sistema, instale o Toolbox em C:\Program Files\KOS Toolbox. Em pastas que usuários padrão podem mudar (Downloads, Documentos, ProgramData), um arquivo colocado ao lado do .exe poderia rodar com os direitos de administrador que o Toolbox pede.");
    public static string PostSetupTitle => L("KOS post-setup", "Pós-instalação do KOS");
    public static string OpenPostSetupLogs => L("Open logs", "Abrir logs");
    public static string ShowDetails => L("Show all details", "Mostrar todos os detalhes");
    public static string ChangedByToolbox(string name) => L($"{name} (changed by the toolbox)", $"{name} (mudado pelo Toolbox)");

    // ---------- Settings and logs ----------
    public static string SectionPreferences => L("Preferences", "Preferências");
    public static string SectionAbout => L("About", "Sobre");
    public static string PrefMemoryRead => L("Read memory SPD and timings at startup", "Ler o SPD e os timings da memória ao abrir");
    public static string PrefMemoryReadDetail => L("When the toolbox opens, runs CPU-Z from the KOS tools folder in the background (no window, about 10 seconds) so Home › Hardware › Memory already shows the SPD and timings. Only as administrator.",
        "Quando o Toolbox abre, roda o CPU-Z da pasta de ferramentas do KOS em segundo plano (sem janela, cerca de 10 segundos) para que Início › Hardware › Memória já mostre o SPD e os timings. Só como administrador.");
    public static string PrefAnimations => L("Enable animations", "Ativar animações");
    public static string PrefAnimationsDetail => L("Short transitions on pages, groups, menus and buttons, and smooth scrolling. Independent of the Windows animation setting (Accessibility › Visual effects).",
        "Transições curtas em páginas, grupos, menus e botões, e rolagem suave. Independente da configuração de animação do Windows (Acessibilidade › Efeitos visuais).");
    public static string PrefLanguage => L("Language", "Idioma");
    public static string PrefLanguageDetail => L("The language of KOS Toolbox, KOS Governor, KOS Engine, KOS Builder, KOS Start and the catalog, for this Windows user. Reopen the apps to see it.",
        "O idioma do KOS Toolbox, KOS Governor, KOS Engine, KOS Builder, KOS Start e do catálogo, para este usuário do Windows. Reabra os apps para ver.");
    // each language in its own name, the same in both
    public static string LanguageEnglish => "English";
    public static string LanguagePortuguese => "Português (Brasil)";
    public static string LanguageSaved => L("Language saved. Reopen the KOS apps to see it.", "Idioma salvo. Reabra os apps do KOS para ver.");
    public static string LanguageNotSaved(string message) => L($"The language couldn't be saved: {message}", $"Não foi possível salvar o idioma: {message}");
    public static string LogsDetail => L("Daily logs, rotated by size and kept for 30 days.", "Logs diários, divididos por tamanho e guardados por 30 dias.");
    public static string LogsUserFormat => L("Normal toolbox: {0}", "Toolbox normal: {0}");
    public static string LogsElevatedFormat => L("As administrator: {0}", "Como administrador: {0}");
    public static string OpenUserLogs => L("Open toolbox logs", "Abrir os logs do Toolbox");
    public static string OpenElevatedLogs => L("Open administrator logs", "Abrir os logs de administrador");
    public static string LogProblemTitle => L("The log can't be written", "Não é possível escrever o log");
    public static string LogProblemDetail => L("The toolbox keeps working and doesn't write the log anywhere else. If the folder belongs to another account, an administrator has to remove it.",
        "O Toolbox continua funcionando e não escreve o log em outro lugar. Se a pasta pertence a outra conta, um administrador precisa removê-la.");
    public static string SavedStatesTitle => L("Saved states and preferences", "Estados salvos e preferências");
    public static string DataFolderDetail(string path) => L($"backups.json (previous states), history.json (change history), startup-backups.json and settings.json in {path}",
        $"backups.json (estados anteriores), history.json (histórico de mudanças), startup-backups.json e settings.json em {path}");

    // ---------- change history (Settings) ----------
    public static string SectionHistory => L("Change history", "Histórico de mudanças");
    public static string PageHistory => L("History", "Histórico");
    public static string SectionProfilesData => L("Profiles and data", "Perfis e dados");
    public static string LogsAndStates => L("Logs and saved states", "Logs e estados salvos");
    public static string HistoryDetail => L("Settings changed on the Windows, Power, GPU and Tools pages, newest first. Undo puts back the state from before a change, as long as nothing changed it since.",
        "Ajustes mudados nas páginas Windows, Energia, GPU e Ferramentas, os mais novos primeiro. Desfazer volta o estado de antes de uma mudança, desde que nada o tenha mudado depois.");
    public static string HistoryEmpty => L("No changes yet.", "Nenhuma mudança ainda.");
    public static string HistoryUndo => L("Undo", "Desfazer");
    public static string HistoryCustom => L("Custom values", "Valores personalizados");
    public static string HistoryRestoredValues => L("Restored values", "Valores restaurados");
    public static string HistoryNotConfirmed => L("Not confirmed when read back", "Não confirmado na releitura");
    public static string HistoryAbsent => L("(absent)", "(ausente)");
    public static string HistoryChangedSince => L("It was changed again since, so nothing was undone.", "Foi mudado de novo depois, então nada foi desfeito.");
    public static string HistoryNotInCatalog => L("This setting is no longer in the catalog.", "Este ajuste não está mais no catálogo.");
    public static string HistoryMore(int count) => L($"{count} older change(s) in history.json.", $"{count} mudança(s) mais antiga(s) em history.json.");
    public static string RunAsAdminTitle => L("Run as administrator", "Executar como administrador");
    public static string RunAsAdminDetail => L("Lets the toolbox read BCD settings and apply changes with a single UAC prompt.", "Deixa o Toolbox ler as configurações do BCD e aplicar mudanças com uma única confirmação do UAC.");
    public static string OpenGitHub => L("Open the KOS GitHub", "Abrir o GitHub do KOS");
    public static string VersionText(string? version) => L($"KOS Toolbox · Version {version}", $"KOS Toolbox · Versão {version}");
    public static string ScriptsFolder(string path) => L($"KOS scripts: {path}", $"Scripts do KOS: {path}");

    // ---------- Startup ----------
    public static string Mode => L("Mode", "Modo");
    public static string SourceFilter => L("Source", "Origem");
    public static string FilterAll => L("All sources", "Todas as origens");
    public static string FilterAllNoDrivers => L("All sources (except drivers)", "Todas as origens (menos drivers)");
    public static string WordEntry => L("entry", "entrada");
    public static string WordTask => L("task", "tarefa");
    public static string ColName => L("Name", "Nome");
    public static string ColSource => L("Source", "Origem");
    public static string ColStatus => L("Status", "Estado");
    public static string ColStartupType => L("Startup type", "Tipo de inicialização");
    public static string ColCommand => L("Command", "Comando");
    public static string ColSigner => L("Signer", "Assinante");
    public static string ColRunState => L("Run state", "Execução");
    public static string ColLocation => L("Location", "Local");
    public static string CriticalTooltip => L("Critical: disabling it can stop Windows from starting.", "Crítico: desativar pode impedir o Windows de iniciar.");
    public static string StartupStandardDetail => L("Standard: logon entries, scheduled tasks outside the Microsoft folder and services that aren't from Microsoft.", "Padrão: entradas de logon, tarefas agendadas fora da pasta Microsoft e serviços que não são da Microsoft.");
    public static string StartupAdvancedDetail => L("Advanced: also Microsoft and hidden scheduled tasks, services, Winlogon, Active Setup and system hooks (read-only). Drivers have their own filter.",
        "Avançado: também tarefas agendadas da Microsoft e ocultas, serviços, Winlogon, Active Setup e hooks do sistema (só leitura). Drivers têm filtro próprio.");
    public static string HideMicrosoft => L("Hide Microsoft-signed", "Ocultar assinados pela Microsoft");
    public static string HideMicrosoftTip => L("Hides entries whose file is signed by Microsoft (its own signature or a Windows catalog). Unsigned and missing files always show.", "Oculta entradas cujo arquivo é assinado pela Microsoft (assinatura própria ou um catálogo do Windows). Arquivos sem assinatura ou ausentes sempre aparecem.");
    public static string DriversWarning => L("Drivers load before Windows starts. Disabling the wrong driver can leave Windows unable to start, and you may need recovery tools to undo it.",
        "Drivers carregam antes de o Windows iniciar. Desativar o driver errado pode deixar o Windows sem iniciar, e talvez sejam necessárias ferramentas de recuperação para desfazer.");
    public static string StartupCoverage(IEnumerable<string> sources) =>
        L("Read: " + string.Join(", ", sources) + ". Not covered: Explorer add-ons and codecs.", "Lido: " + string.Join(", ", sources) + ". Fora da lista: complementos do Explorer e codecs.");
    public static string ReadingSource(string source) => L($"Reading {source}…", $"Lendo {source}…");
    public static string EntriesCount(int shown, int total) => shown == total ? L($"{total} entries", $"{total} entradas") : L($"{shown} of {total} entries", $"{shown} de {total} entradas");
    public static string StartupScanFailed(string message) => L($"The startup entries couldn't be read: {message}", $"Não foi possível ler as entradas de inicialização: {message}");
    public static string StartupChanged(string name, bool enabled) => L($"\"{name}\" {(enabled ? "enabled" : "disabled")} and verified.", $"\"{name}\" {(enabled ? "ativado" : "desativado")} e verificado.");
    public static string GroupName(StartupGroup group) => group switch
    {
        StartupGroup.Logon => GroupLogon,
        StartupGroup.ScheduledTasks => GroupTasks,
        StartupGroup.Services => GroupServices,
        StartupGroup.Hooks => GroupHooks,
        _ => GroupDrivers,
    };

    // ---------- Power ----------
    public static string PowerPlan => L("Power plan", "Plano de energia");
    public static string PowerSource => L("Power source", "Fonte de energia");
    public static string PowerAc => L("Plugged in (AC)", "Na tomada (CA)");
    public static string PowerDc => L("On battery (DC)", "Na bateria (CC)");
    public static string ShowAdvancedSettings => L("Show advanced settings", "Mostrar configurações avançadas");
    public static string PlanIsActive => L("This plan is active. Saved changes take effect right away.", "Este plano está ativo. Mudanças salvas valem na hora.");
    public static string PlanNotActive => L("You're editing a plan that isn't active. Changes are saved to it; Activate makes it the active plan.", "Este plano não está ativo. As mudanças são salvas nele; Ativar o torna o plano ativo.");
    public static string PowerEditorNote => L("Plan editor: changes stay pending until Apply. An opened setting has a custom value, the Windows default and showing it in Windows power options. Settings Windows doesn't describe are read-only.",
        "Editor de planos: as mudanças ficam pendentes até Aplicar. Uma configuração aberta tem um valor personalizado, o padrão do Windows e a opção de mostrá-la nas opções de energia do Windows. Configurações que o Windows não descreve são só leitura.");
    public static string PowerFilterAll(int n) => L($"All {n}", $"Todas {n}");
    public static string PowerFilterChanged(int n) => L($"Changed {n}", $"Mudadas {n}");
    public static string FixValueFirst => L("A value is not valid: correct it or discard it first.", "Um valor não é válido: corrija ou descarte primeiro.");
    public static string PowerNoMatches => L("No setting matches the filter. Clear it to see every setting.", "Nenhuma configuração corresponde ao filtro. Limpe para ver todas.");
    public static string PowerEnterNumber => L("Enter a whole number (decimal, or hexadecimal starting with 0x).", "Digite um número inteiro (decimal, ou hexadecimal começando com 0x).");
    public static string PlanNotConfirmed => L("Windows didn't confirm the plan change.", "O Windows não confirmou a troca de plano.");
    public static string PlanActive(string name) => $"{name} — {Active}";
    public static string PlanActivated(string name) => L($"\"{name}\" activated and verified.", $"\"{name}\" ativado e verificado.");
    public static string PowerPending(int count) => count == 1 ? L("1 setting changed and not saved.", "1 configuração mudada e não salva.") : L($"{count} settings changed and not saved.", $"{count} configurações mudadas e não salvas.");
    public static string PowerSaved(int count) => count == 1 ? L("1 value saved and verified.", "1 valor salvo e verificado.") : L($"{count} values saved and verified.", $"{count} valores salvos e verificados.");
    public static string PowerNotConfirmed(int failed, int total) => L($"{failed} of {total} values weren't confirmed when the plan was read again. The list shows what Windows has now.",
        $"{failed} de {total} valores não foram confirmados quando o plano foi lido de novo. A lista mostra o que o Windows tem agora.");
    public static string PowerPlansFailed(string message) => L($"The power plans couldn't be read: {message}", $"Não foi possível ler os planos de energia: {message}");
    public static string PowerPlanReadFailed(string plan, string message) => L($"\"{plan}\" couldn't be read: {message}", $"Não foi possível ler \"{plan}\": {message}");
    public static string PowerValueNotListed(uint value) => L($"Value {value} (0x{value:X}) isn't in the list", $"O valor {value} (0x{value:X}) não está na lista");
    public static string PowerRangeHint(uint min, uint max, uint step, string units) =>
        $"{min}–{max}{(units.Length == 0 ? "" : " " + units)}{(step > 1 ? L($", steps of {step}", $", passos de {step}") : "")}";

    // ---------- Services ----------
    public static string SnapshotsExplanation => L("A service snapshot saves only the startup type of each service (Start, DelayedAutoStart, StartOverride), in the same format as the KOS ServiceBackup script. It isn't a system image or a restore point: it doesn't save files, drivers, apps or other settings, and it can't recreate deleted services. Restoring needs a restart to take effect.",
        "Um snapshot de serviços salva só o tipo de inicialização de cada serviço (Start, DelayedAutoStart, StartOverride), no mesmo formato do script ServiceBackup do KOS. Não é uma imagem do sistema nem um ponto de restauração: não salva arquivos, drivers, aplicativos ou outras configurações, e não recria serviços apagados. Restaurar precisa reiniciar para valer.");
    public static string SavedSnapshots => L("Saved snapshots", "Snapshots salvos");
    public static string NoSnapshots => L("No snapshots yet. Create snapshot saves how the services start now.", "Nenhum snapshot ainda. Criar snapshot salva como os serviços iniciam agora.");
    public static string FullExport => L("Full export (.full.reg)", "Exportação completa (.full.reg)");
    public static string ServicesCountFormat => L("{0} services", "{0} serviços");
    public static string Differences => L("Differences", "Diferenças");
    public static string NoDifferences => L("No differences from the current state.", "Nenhuma diferença do estado atual.");
    public static string ColService => L("Service", "Serviço");
    public static string ColInSnapshot => L("In snapshot", "No snapshot");
    public static string ColCurrent => L("Current", "Atual");
    public static string CheckAll => L("Check all", "Marcar todos");
    public static string UncheckAll => L("Uncheck all", "Desmarcar todos");
    public static string ExportCsv => L("Export CSV", "Exportar CSV");
    public static string FilterServices => L("Filter services", "Filtrar serviços");
    public static string RestoreChecked => L("Restore checked", "Restaurar marcados");
    public static string CsvFilter => L("CSV files (*.csv)|*.csv", "Arquivos CSV (*.csv)|*.csv");
    public static string ServicesChecked(int count) => count == 1 ? L("1 service checked.", "1 serviço marcado.") : L($"{count} services checked.", $"{count} serviços marcados.");
    public static string RestoreBarNote => L("A safety snapshot (PreRestore) is saved first. Takes effect after a restart.", "Um snapshot de segurança (PreRestore) é salvo antes. Vale depois de reiniciar.");
    public static string RestoreNote => L("Only checked services are restored. A safety snapshot (PreRestore) is saved first. Changes take effect after a restart.", "Só os serviços marcados são restaurados. Um snapshot de segurança (PreRestore) é salvo antes. As mudanças valem depois de reiniciar.");
    public static string NotInSnapshot => L("Not in the snapshot, so there's nothing to restore.", "Não está no snapshot, então não há nada para restaurar.");
    public static string NewSnapshotTitle => L("Create snapshot", "Criar snapshot");
    public static string NewSnapshotPrompt => L("Name for the snapshot (letters, numbers, dot, underscore and hyphen):", "Nome do snapshot (letras, números, ponto, sublinhado e hífen):");
    public static string FullExportOption => L("Also export the whole Services key (.full.reg), the only way to bring back services KOS removes", "Exportar também a chave Services inteira (.full.reg), o único jeito de trazer de volta serviços que o KOS remove");
    public static string Capturing => L("Reading the services…", "Lendo os serviços…");
    public static string Moving => L("Moving files…", "Movendo arquivos…");
    public static string BaselineKept => L("Windows.Default.Services already exists and was kept.", "Windows.Default.Services já existe e foi mantido.");
    public static string SnapshotCaptured(string name, int count, bool full, int skipped) =>
        L($"{name} saved with {count} services.", $"{name} salvo com {count} serviços.")
        + (full ? skipped == 0 ? L(" Full export saved.", " Exportação completa salva.") : L($" Full export saved; {skipped} keys couldn't be read and are listed in the file.", $" Exportação completa salva; {skipped} chaves não puderam ser lidas e estão listadas no arquivo.") : "");
    public static string SnapshotCapturedElevated(string name) => L($"{name} saved by the elevated process.", $"{name} salvo pelo processo de administrador.");
    public static string SnapshotStats(int services, int differ, int checkedCount) => L($"Services: {services} · Differ: {differ} · Checked: {checkedCount}", $"Serviços: {services} · Diferentes: {differ} · Marcados: {checkedCount}");
    public static string RestoreSummary(int ok, int total) => ok == total
        ? L($"{ok} services restored and verified. Restart required.", $"{ok} serviços restaurados e verificados. Reinício necessário.")
        : L($"{ok} of {total} services restored and verified. The others weren't changed or didn't match.", $"{ok} de {total} serviços restaurados e verificados. Os outros não foram mudados ou não corresponderam.");
    public static string RestoreReport(IEnumerable<(string Name, bool Ok, string? Error)> items, string? safety)
    {
        var list = items.ToList();
        var ok = list.Count(i => i.Ok);
        var failed = list.Where(i => !i.Ok).Select(i => $"• {i.Name}: {i.Error}").ToList();
        return RestoreSummary(ok, list.Count)
            + (failed.Count > 0 ? L("\n\nNot restored:\n", "\n\nNão restaurados:\n") + string.Join("\n", failed) : "")
            + "\n\n" + (safety is null ? L("A PreRestore safety snapshot was saved before restoring.", "Um snapshot de segurança PreRestore foi salvo antes de restaurar.") : L($"Safety snapshot: {safety}.", $"Snapshot de segurança: {safety}."));
    }
    public static string MoveLegacy => L("Move to Backups", "Mover para Backups");
    public static string LegacyMovedElevated => L("Files moved by the elevated process.", "Arquivos movidos pelo processo de administrador.");
    public static string LegacySnapshots(int count, string folder) => L($"{count} snapshot files from an older version are in {folder}.", $"{count} arquivos de snapshot de uma versão antiga estão em {folder}.");
    public static string LegacyMoved(int count) => L($"{count} files moved.", $"{count} arquivos movidos.");
    public static string CsvSaved(string path) => L($"Saved {path}.", $"{path} salvo.");

    // ---------- Tools ----------
    public static string TabPrograms => L("Programs", "Programas");
    public static string TabMaintenance => L("Maintenance", "Manutenção");
    public static string ToolsFolderFormat => L("Programs in {0}. Listing never runs them; a program opens only when you click Open.", "Programas em {0}. Listar nunca os executa; um programa só abre quando você clica em Abrir.");
    public static string ToolsElevatedNote => L("The toolbox is running as administrator, so programs open as administrator too.", "O Toolbox está rodando como administrador, então os programas também abrem como administrador.");
    public static string ReadingToolsFolder => L("Reading the tools folder…", "Lendo a pasta de ferramentas…");
    public static string NoProgramsMatch => L("No program matches the filter. Clear it to see every program.", "Nenhum programa corresponde ao filtro. Limpe para ver todos.");
    public static string NoPrograms(string folder) => L($"No programs found in {folder}. Get tools downloads some.", $"Nenhum programa encontrado em {folder}. Obter ferramentas baixa alguns.");
    public static string ProgramsCount(int shown, int total) => shown == total ? L($"{total} programs", $"{total} programas") : L($"{shown} of {total} programs", $"{shown} de {total} programas");
    public static string ToolsScanFailed(string folder, string message) => L($"{folder} couldn't be read: {message}", $"Não foi possível ler {folder}: {message}");
    public static string OpenFailed(string message) => L($"The program couldn't be opened: {message}", $"Não foi possível abrir o programa: {message}");
}
