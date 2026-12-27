namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string StartupBackBadge => L("Came back", "Voltou");
    public static string StartupBackText => L("You turned this off in KOS, and it is on again: usually the program turned it back on when it updated. KOS doesn't turn it off by itself.", "Você desligou isto no KOS, e está ligado de novo: em geral é o próprio programa que se religa ao atualizar. O KOS não desliga sozinho.");
    public static string StartupTurnOffAgain => L("Turn off again", "Desligar de novo");
    public static string StartupKeepOn => L("Leave it on", "Deixar ligado");
    public static string StartupKept(string name) => L($"{name} stays on. KOS won't say it came back.", $"{name} continua ligado. O KOS não avisa mais que ele voltou.");
    public static string StartupBackHomeTitle => L("Startup item that came back", "Item de inicialização que voltou");
    public static string StartupBackHome(int count, string names) => count == 1 ? L($"{names} starts with Windows again.", $"{names} voltou a iniciar com o Windows.") : L($"{count} items start with Windows again: {names}.", $"{count} itens voltaram a iniciar com o Windows: {names}.");
    public static string StartupBackNoticeText(string names) => L($"{names}: you had turned it off. Click to see it.", $"{names}: você tinha desligado. Clique para ver.");

    // ---------- sources ----------
    public static string SourceRunKeys => L("Run and RunOnce registry keys", "Chaves de registro Run e RunOnce");
    public static string SourcePolicyRun => L("Policy Run keys", "Chaves Run de política");
    public static string SourceStartupFolders => L("Startup folders", "Pastas de Inicialização");
    public static string SourceScheduledTasks => L("Scheduled tasks (startup and logon triggers)", "Tarefas agendadas (gatilhos de inicialização e logon)");
    public static string SourceServices => L("Services", "Serviços");
    public static string SourceDrivers => "Drivers";
    public static string SourceRunHkcu => "Run (HKCU)";
    public static string SourceRunOnceHkcu => "RunOnce (HKCU)";
    public static string SourceRunHklm => "Run (HKLM)";
    public static string SourceRunHklm32 => L("Run (HKLM 32-bit)", "Run (HKLM 32 bits)");
    public static string SourceRunOnceHklm => "RunOnce (HKLM)";
    public static string SourceRunOnceHklm32 => L("RunOnce (HKLM 32-bit)", "RunOnce (HKLM 32 bits)");
    public static string SourcePolicyHkcu => L("Policy Run (HKCU)", "Run de política (HKCU)");
    public static string SourcePolicyHklm => L("Policy Run (HKLM)", "Run de política (HKLM)");
    public static string SourceStartupFolderUser => L("Startup folder (user)", "Pasta de Inicialização (usuário)");
    public static string SourceStartupFolderAll => L("Startup folder (all users)", "Pasta de Inicialização (todos os usuários)");
    public static string SourceTask => L("Scheduled task", "Tarefa agendada");
    public static string SourceService => L("Service", "Serviço");
    public static string SourceDriver => "Driver";
    public static string GroupLogon => "Logon";
    public static string GroupTasks => L("Scheduled tasks", "Tarefas agendadas");
    public static string GroupServices => L("Services", "Serviços");
    public static string GroupDrivers => "Drivers";
    public static string GroupHooks => L("System hooks", "Hooks do sistema");
    public static string SourceHooks => L("System hooks (AppInit DLLs, image hijacks, boot execute, LSA, print monitors, known DLLs, Winsock)", "Hooks do sistema (AppInit DLLs, sequestros de imagem, boot execute, LSA, monitores de impressão, known DLLs, Winsock)");
    public static string SourceWmi => L("WMI subscriptions", "Assinaturas WMI");
    public static string SourceAppInit => "AppInit DLLs";
    public static string SourceIfeo => L("Image hijack (IFEO)", "Sequestro de imagem (IFEO)");
    public static string SourceBootExecute => "Boot execute";
    public static string SourceLsa => L("LSA package", "Pacote LSA");
    public static string SourcePrintMonitors => L("Print monitor", "Monitor de impressão");
    public static string SourceKnownDlls => "Known DLL";
    public static string SourceWinsock => L("Winsock provider", "Provedor Winsock");
    public static string TypeAppInit => L("Loaded into every program", "Carregado em todo programa");
    public static string TypeIfeo => L("Runs in place of the program", "Roda no lugar do programa");
    public static string TypeBootExecute => L("Before Windows starts", "Antes de o Windows iniciar");
    public static string TypeLsa => L("Loaded by LSA at boot", "Carregado pelo LSA no boot");
    public static string TypePrintMonitor => L("Loaded by the print spooler", "Carregado pelo spooler de impressão");
    public static string TypeKnownDll => L("Loaded from System32 for every program", "Carregado da System32 para todo programa");
    public static string TypeWinsock => L("Loaded by programs that use the network", "Carregado por programas que usam a rede");
    public static string TypeWmiCommand => L("WMI event: runs a command", "Evento WMI: executa um comando");
    public static string TypeWmiScript => L("WMI event: runs a script", "Evento WMI: executa um script");
    public static string AppInitOn => L("LoadAppInit_DLLs is 1: Windows loads it into every program that uses user32 (unless Secure Boot is on).", "LoadAppInit_DLLs é 1: o Windows o carrega em todo programa que usa a user32 (a não ser que o Secure Boot esteja ligado).");
    public static string AppInitOff => L("LoadAppInit_DLLs isn't 1: Windows doesn't load it.", "LoadAppInit_DLLs não é 1: o Windows não o carrega.");
    public static string IfeoDetail(string exe) => L($"Starting {exe} runs this command instead, with {exe} as its argument.", $"Iniciar {exe} executa este comando no lugar, com {exe} como argumento.");
    public static string IfeoKos(string exe) => L($"Set by KOS: {exe} doesn't start (Windows runs systray.exe, which exits). The toolbox setting that turns the feature back on removes it.",
        $"Definido pelo KOS: {exe} não inicia (o Windows executa o systray.exe, que fecha). O ajuste do Toolbox que liga o recurso de novo remove isto.");
    public static string BootExecuteDetail => L("Run by the session manager before Windows starts (autocheck autochk * is Windows' own disk check).", "Executado pelo gerenciador de sessão antes de o Windows iniciar (autocheck autochk * é a verificação de disco do próprio Windows).");
    public static string LsaDetail(string value) => L($"Listed in {value}: lsass loads it at boot.", $"Listado em {value}: o lsass o carrega no boot.");
    public static string PrintMonitorDetail => L("The print spooler loads it when it starts.", "O spooler de impressão o carrega quando inicia.");
    public static string KnownDllDetail => L("Windows always loads this name from System32, never from a program's folder.", "O Windows sempre carrega este nome da System32, nunca da pasta de um programa.");
    public static string WinsockDetail => L("A Winsock transport or name-space provider: loaded into every program that uses the network.", "Um provedor de transporte ou de namespace do Winsock: carregado em todo programa que usa a rede.");
    public static string WmiDetail => L("A permanent WMI event consumer: it runs when its event filter fires, with no Run entry or task.", "Um consumidor permanente de eventos WMI: roda quando o filtro de eventos dele dispara, sem entrada Run nem tarefa.");
    public static string HooksReadOnly => L("Shown for reference: these belong to Windows or to the program that added them, and a wrong change can stop Windows from starting or signing in.",
        "Mostrado como referência: estes pertencem ao Windows ou ao programa que os adicionou, e uma mudança errada pode impedir o Windows de iniciar ou de entrar.");
    public static string WordService => L("service", "serviço");
    public static string WordDriver => "driver";

    // ---------- startup types ----------
    public static string TypeLogon => L("At logon", "Ao fazer logon");
    public static string TypeRunOnce => L("Once, at next logon", "Uma vez, no próximo logon");
    public static string TypeAtStartup => L("At startup", "Na inicialização");
    public static string TypeAtLogon => L("At logon", "Ao fazer logon");
    public static string TriggerDisabled(string trigger) => L($"{trigger} (trigger disabled)", $"{trigger} (gatilho desativado)");

    /// <summary>Start value of services and drivers (0–4).</summary>
    public static string StartName(int start, bool delayed, bool trigger)
    {
        var name = start switch
        {
            0 => "Boot",
            1 => L("System", "Sistema"),
            2 => delayed ? L("Automatic (delayed start)", "Automático (atraso na inicialização)") : L("Automatic", "Automático"),
            3 => "Manual",
            4 => L("Disabled", "Desativado"),
            _ => L($"Unknown ({start})", $"Desconhecido ({start})"),
        };
        return trigger && start is 2 or 3 ? name + L(", trigger start", ", início por gatilho") : name;
    }

    public static string StartDetail(int start) => start == 4
        ? L("Startup type is Disabled (Start = 4), so Windows won't start it.", "O tipo de inicialização é Desativado (Start = 4), então o Windows não o inicia.")
        : L($"Startup type allows it to start (Start = {start}). Whether it's running now is shown separately.", $"O tipo de inicialização permite que ele inicie (Start = {start}). Se está rodando agora aparece à parte.");
    public static string StartMissing => L("The Start value is missing or invalid, so the startup type is unknown.", "O valor Start está ausente ou é inválido, então o tipo de inicialização é desconhecido.");

    public static string RunStateName(uint state) => state switch
    {
        1 => L("Stopped", "Parado"),
        2 => L("Start pending", "Iniciando"),
        3 => L("Stop pending", "Parando"),
        4 => L("Running", "Em execução"),
        5 => L("Continue pending", "Retomando"),
        6 => L("Pause pending", "Pausando"),
        7 => L("Paused", "Pausado"),
        _ => L($"Unknown ({state})", $"Desconhecido ({state})"),
    };

    public static string ErrorControlName(int value) => value switch
    {
        0 => L("Ignore (0)", "Ignorar (0)"),
        1 => "Normal (1)",
        2 => L("Severe (2)", "Grave (2)"),
        3 => L("Critical (3)", "Crítico (3)"),
        _ => value.ToString(),
    };

    public static string TaskState(int state) => state switch
    {
        1 => L("Disabled", "Desativado"),
        2 => L("Queued", "Na fila"),
        3 => L("Ready", "Pronto"),
        4 => L("Running", "Em execução"),
        _ => L("Unknown", "Desconhecido"),
    };

    // ---------- state and details ----------
    public static string ApprovedAbsent => L("No StartupApproved flag, so it's enabled (Windows default).", "Sem flag StartupApproved, então está ativado (padrão do Windows).");
    public static string ApprovedFlag(byte flag, bool enabled) => L($"StartupApproved flag 0x{flag:X2}: {(enabled ? "enabled" : "disabled")} (the same flag Task Manager uses).", $"Flag StartupApproved 0x{flag:X2}: {(enabled ? "ativado" : "desativado")} (a mesma flag que o Gerenciador de Tarefas usa).");
    public static string ApprovedUnexpected => L("The StartupApproved value has an unexpected type, so the state is unknown.", "O valor StartupApproved tem um tipo inesperado, então o estado é desconhecido.");
    public static string ApprovedReadError(string message) => L($"Couldn't read StartupApproved: {message}", $"Não foi possível ler StartupApproved: {message}");
    public static string RunValueNotText => L("The value isn't text, so Windows can't run it as a command. State unknown.", "O valor não é texto, então o Windows não pode executá-lo como comando. Estado desconhecido.");
    public static string RunOnceDetail => L("RunOnce entries run once at the next logon and are then removed by Windows.", "Entradas RunOnce rodam uma vez no próximo logon e depois são removidas pelo Windows.");
    public static string RunOnceReadOnly => L("RunOnce entries have no enable/disable flag; Windows removes them after they run.", "Entradas RunOnce não têm flag de ativar/desativar; o Windows as remove depois que rodam.");
    public static string SourceActiveSetup => "Active Setup";
    public static string SourceActiveSetup32 => L("Active Setup (32-bit)", "Active Setup (32 bits)");
    public static string SourceWinlogon => "Winlogon";
    public static string TypeActiveSetup => L("Once per user, at sign-in", "Uma vez por usuário, ao entrar");
    public static string TypeWinlogon => L("Every sign-in", "A cada entrada");
    public static string TypeOnDemand => L("On demand only", "Só sob demanda");
    public static string ActiveSetupDetail(bool installed) => installed
        ? L("IsInstalled isn't 0: it runs for each user who hasn't run this version yet.", "IsInstalled não é 0: roda para cada usuário que ainda não rodou esta versão.")
        : L("IsInstalled is 0: Windows skips it.", "IsInstalled é 0: o Windows o ignora.");
    public static string ActiveSetupReadOnly => L("Shown for reference: Active Setup entries belong to the programs that installed them and aren't switched here.", "Mostrado como referência: entradas do Active Setup pertencem aos programas que as instalaram e não são ligadas ou desligadas aqui.");
    public static string WinlogonDetail => L("Started by Winlogon at every sign-in.", "Iniciado pelo Winlogon a cada entrada.");
    public static string WinlogonReadOnly => L("Shown for reference: a wrong Winlogon value can stop Windows from signing in, so it isn't changed here.", "Mostrado como referência: um valor errado do Winlogon pode impedir o Windows de entrar, então ele não é mudado aqui.");
    public static string TriggerKind(int type) => type switch
    {
        0 => L("On an event", "Em um evento"), 1 => L("At a set time", "Em um horário"), 2 => L("Daily", "Diariamente"), 3 => L("Weekly", "Semanalmente"), 4 => L("Monthly", "Mensalmente"),
        5 => L("Monthly (day of the week)", "Mensalmente (dia da semana)"),
        6 => L("When idle", "Quando ocioso"), 7 => L("When created or changed", "Ao criar ou modificar"), 11 => L("On lock, unlock or connection", "Ao bloquear, desbloquear ou conectar"), 12 => L("Custom trigger", "Gatilho personalizado"),
        _ => L($"Trigger type {type}", $"Tipo de gatilho {type}"),
    };
    public static string PolicyDetail => L("Set by policy; runs at every logon. Policy entries have no enable/disable flag.", "Definido por política; roda a cada logon. Entradas de política não têm flag de ativar/desativar.");
    public static string PolicyReadOnly => L("Managed by policy. Change it in Group Policy or remove the value from the policy key.", "Gerenciado por política. Mude na Política de Grupo ou remova o valor da chave de política.");
    public static string DefaultValueName => L("(Default)", "(Padrão)");
    public static string ShortcutBroken => L("The shortcut's target doesn't exist.", "O destino do atalho não existe.");
    public static string ShortcutNoTarget => L("The shortcut has no file target.", "O atalho não tem um arquivo de destino.");
    public static string ShortcutBrokenTarget(string target) => L($"Broken shortcut: {target} doesn't exist.", $"Atalho quebrado: {target} não existe.");
    public static string ShortcutUnreadable(string message) => L($"Couldn't read the shortcut: {message}", $"Não foi possível ler o atalho: {message}");
    public static string TaskSchedulerMissing => L("The Task Scheduler service isn't available.", "O serviço Agendador de Tarefas não está disponível.");
    public static string TaskComHandler(string classId) => L($"COM handler {classId}", $"Manipulador COM {classId}");
    public static string TaskOtherAction(int type) => L($"Action type {type}", $"Tipo de ação {type}");
    public static string TaskEnabledDetail(bool enabled) => enabled
        ? L("The task is enabled in Task Scheduler.", "A tarefa está ativada no Agendador de Tarefas.")
        : L("The task is disabled in Task Scheduler; its triggers and actions are kept.", "A tarefa está desativada no Agendador de Tarefas; os gatilhos e as ações dela são mantidos.");
    public static string TasksSkipped(int count) => L($"{count} scheduled tasks couldn't be read. Run the toolbox as administrator to include them.", $"{count} tarefas agendadas não puderam ser lidas. Execute o Toolbox como administrador para incluí-las.");
    public static string SourceFailed(string source, string message) => L($"{source} couldn't be read: {message}", $"Não foi possível ler {source}: {message}");
    public static string ServiceKeyMissing => L("The service's registry key wasn't found.", "A chave de registro do serviço não foi encontrada.");
    public static string ServiceKeyUnreadable(string message) => L($"Couldn't read the service's registry key: {message}", $"Não foi possível ler a chave de registro do serviço: {message}");
    public static string DriverDefaultImage => L(@"(no ImagePath; Windows loads System32\drivers\<name>.sys)", @"(sem ImagePath; o Windows carrega System32\drivers\<name>.sys)");
    public static string CriticalBootStart => L("Loaded during boot (Boot or System start). Disabling it can stop Windows from starting.", "Carregado durante o boot (início Boot ou System). Desativar pode impedir o Windows de iniciar.");
    public static string CriticalErrorControl => L("Windows treats a failure to start it as severe or critical (ErrorControl 2 or 3). Disabling it can stop Windows from starting or force the last known good configuration.",
        "O Windows trata uma falha ao iniciá-lo como grave ou crítica (ErrorControl 2 ou 3). Desativar pode impedir o Windows de iniciar ou forçar a última configuração válida.");
    public static string ChangeNotConfirmed => L("The change wasn't confirmed when the system was read again.", "A mudança não foi confirmada quando o sistema foi lido de novo.");
    public static string StateUnknownCantChange => L("The current state is unknown, so it can't be changed safely.", "O estado atual é desconhecido, então não pode ser mudado com segurança.");

    public static string DetailRegistryValue => L("Registry value", "Valor do registro");
    public static string DetailRegistryKey => L("Registry key", "Chave do registro");
    public static string DetailFile => L("File", "Arquivo");
    public static string DetailShortcutTarget => L("Shortcut target", "Destino do atalho");
    public static string DetailArguments => L("Arguments", "Argumentos");
    public static string DetailWorkingDirectory => L("Start in", "Iniciar em");
    public static string DetailTaskPath => L("Task path", "Caminho da tarefa");
    public static string DetailServiceName => L("Service name", "Nome do serviço");
    public static string DetailDisplayName => L("Display name (from Windows)", "Nome de exibição (do Windows)");
    public static string DetailServiceDll => L("Service DLL", "DLL do serviço");
    public static string DetailErrorControl => L("Error control", "Controle de erros");
    public static string DetailPreviousStart => L("Startup type saved by the toolbox", "Tipo de inicialização salvo pelo Toolbox");

    // ---------- warnings after disabling ----------
    public static string CriticalWarning(string kind, string reason) => L($"This {kind} is critical. {reason}", $"Item crítico ({kind}). {reason}");
    public static string WindowsComponentWarning(string kind) => L($"This {kind} is part of Windows. Disabling it can break Windows features that depend on it.", $"Item que faz parte do Windows ({kind}). Desativá-lo pode quebrar recursos do Windows que dependem dele.");
}
