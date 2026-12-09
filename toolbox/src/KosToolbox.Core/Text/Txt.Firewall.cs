using KosToolbox.Core.Firewall;

namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PageFirewall => "Firewall";
    public static string PageFirewallSubtitle => L("KOS Firewall (an allow-list in the Windows filter engine), the Windows Firewall and the hosts file.", "KOS Firewall (uma lista de permissões no mecanismo de filtragem do Windows), o Firewall do Windows e o arquivo hosts.");

    public static string FirewallToggleRefused => L("KOS Firewall is on, and its filters need the Base Filtering Engine: turn KOS Firewall off on the Firewall page first.", "O KOS Firewall está ligado, e os filtros dele precisam do Mecanismo de Filtragem Base: desligue antes o KOS Firewall na página Firewall.");

    // Header
    public static string FwNeedsAdmin => L("KOS Firewall's filters and settings need administrator.", "Os filtros e as configurações do KOS Firewall precisam de administrador.");
    public static string FwKosSwitch => "KOS Firewall";
    public static string FwPopupsSwitch => L("Ask about new programs", "Perguntar sobre programas novos");
    public static string FwPopupsTip => L("KOS Engine asks Allow or Block when a program without a rule is blocked.", "O KOS Engine pergunta Permitir ou Bloquear quando um programa sem regra é bloqueado.");
    public static string FwMasterOn => L("KOS Firewall on", "KOS Firewall ligado");
    public static string FwMasterOff => L("KOS Firewall off", "KOS Firewall desligado");
    public static string FwMasterTip => L("Turns KOS Firewall on or off: its filters first, then Windows Firewall off (and the reverse).", "Liga ou desliga o KOS Firewall: primeiro os filtros dele, depois desliga o Firewall do Windows (e o inverso).");
    public static string FwKillswitchLan => L("Killswitch cuts the local network too", "O bloqueio total corta a rede local também");
    public static string FwKillswitchLanTip => L("KOS Engine's killswitch (Ctrl+Shift+K by default, set in KOS Governor) cuts the internet until pressed again, " +
        "with or without KOS Firewall on, and what this PC forwards (WSL, Hyper-V, a hotspot). Off, the local network stays " +
        "except DNS (the router would pass it on). On: printers, NAS and other PCs here are cut too. Loopback always stays.",
        "O bloqueio total do KOS Engine (Ctrl+Shift+K por padrão, definido no KOS Governor) corta a internet até ser pressionado de novo, " +
        "com ou sem o KOS Firewall ligado, e também o que este PC repassa (WSL, Hyper-V, um hotspot). Desligado, a rede local continua, " +
        "exceto o DNS (o roteador o repassaria). Ligado: impressoras, NAS e outros PCs daqui também são cortados. O loopback sempre continua.");
    public static string FwNote => L("An allow-list: everything not allowed is blocked. Loopback, DHCP, DNS, ICMPv6 and the KOS programs are always allowed. " +
        "Its filters stay in the filter engine and hold from boot, with no KOS program running. " +
        "While it's on, Windows Security reports the firewall as off: KOS Firewall isn't a registered firewall product.",
        "Uma lista de permissões: tudo o que não é permitido é bloqueado. Loopback, DHCP, DNS, ICMPv6 e os programas do KOS são sempre permitidos. " +
        "Os filtros ficam no mecanismo de filtragem e valem desde o boot, sem nenhum programa do KOS rodando. " +
        "Enquanto ele está ligado, a Segurança do Windows mostra o firewall como desligado: o KOS Firewall não é um produto de firewall registrado.");
    public static string FwStatusOff => L("Off", "Desligado");
    public static string FwStatusOnUnread => L("On", "Ligado");
    public static string FwStatusOnNoFilters => L("On, but the filter engine holds no KOS filters: turn it off and on again.", "Ligado, mas o mecanismo de filtragem não tem filtros do KOS: desligue e ligue de novo.");
    public static string FwEngineNotRunning => L("KOS Engine isn't running: programs without a rule are blocked without asking.", "O KOS Engine não está rodando: programas sem regra são bloqueados sem perguntar.");
    public static string FwWindowsServiceStopped => L("off (its service isn't running)", "desligado (o serviço dele não está rodando)");
    public static string FwWindowsOn => L("Turn Windows Firewall on", "Ligar o Firewall do Windows");
    public static string FwWindowsOnTip => L("Turns every Windows Firewall profile on; KOS Firewall then turns itself off.", "Liga todos os perfis do Firewall do Windows; o KOS Firewall então se desliga.");
    public static string FwStatusOn(int filters) => L($"On · {filters} filters", $"Ligado · {filters} filtros");
    public static string FwStatusOffLeftover(int filters) => L($"Off, but the filter engine still holds {filters} KOS filters: turn it on and off again.", $"Desligado, mas o mecanismo de filtragem ainda tem {filters} filtros do KOS: ligue e desligue de novo.");
    public static string FwStatusUnread(string message) => L($"The filters couldn't be read: {message}", $"Não foi possível ler os filtros: {message}");
    public static string FwWindows(string state) => L($"Windows Firewall: {state}", $"Firewall do Windows: {state}");
    public static string FwProfile(string profile, bool on, bool policy) => L($"{profile} {(on ? "on" : "off")}{(policy ? " (group policy)" : "")}", $"{FwProfileName(profile)} {(on ? "ligado" : "desligado")}{(policy ? " (política de grupo)" : "")}");
    /// <summary>A Windows Firewall profile (WindowsFirewall.Profiles' English key) as Windows names it in this language.</summary>
    public static string FwProfileName(string profile) => !UiLanguage.IsPortuguese ? profile : profile switch { "Domain" => "Domínio", "Private" => "Privado", "Public" => "Público", _ => profile };

    // Results
    public static string FwTurnedOn(string status) => $"KOS Firewall: {status}.";
    public static string FwTurnedOff(string windows) => L($"KOS Firewall is off. {windows}.", $"KOS Firewall desligado. {windows}.");
    public static string FwWindowsTurnedOn(string windows, bool kosOn) => $"{windows}." + (kosOn ? "" : L(" KOS Firewall is off.", " KOS Firewall desligado."));
    public static string FwSkipped(IEnumerable<string> rules) => L("Rules left out: ", "Regras deixadas de fora: ") + string.Join("; ", rules);
    public static string FwPopups(bool on) => on ? L("KOS Engine asks about newly blocked programs.", "O KOS Engine pergunta sobre programas recém-bloqueados.") : L("Newly blocked programs stay blocked without asking.", "Programas recém-bloqueados ficam bloqueados sem perguntar.");
    public static string FwKillswitchLanSet(bool on) =>
        (on ? L("The killswitch cuts the local network too", "O bloqueio total corta a rede local também") : L("The killswitch cuts the internet only; the local network stays", "O bloqueio total corta só a internet; a rede local continua"))
        + L(", from the next time it's turned on.", ", a partir da próxima vez que for ligado.");
    public static string FwSaved(string? status) => status is null ? L("Saved. KOS Firewall is off: the rules apply when it's turned on.", "Salvo. O KOS Firewall está desligado: as regras valem quando ele for ligado.") : L($"Saved. {status}.", $"Salvo. {status}.");

    // Tabs
    public static string FwTabApps => L("Apps", "Aplicativos");
    public static string FwTabServices => L("Services", "Serviços");
    public static string FwTabStore => L("Store apps", "Apps da Store");
    public static string FwTabRules => L("Rules", "Regras");
    public static string FwTabLog => "Log";
    public static string FwTabHosts => "Hosts";

    // Rules and rows
    public static string FwAllow => L("Allow", "Permitir");
    public static string FwBlock => L("Block", "Bloquear");
    public static string FwNone => L("None", "Nenhuma");
    public static string FwRemove => L("Remove rule", "Remover regra");
    public static string FwEnabledTip => L("Rule on (unchecked: kept, not applied)", "Regra ligada (desmarcada: mantida, não aplicada)");
    public static string FwOut => L("Out", "Saída");
    public static string FwIn => L("In", "Entrada");
    public static string FwBoth => L("In and out", "Entrada e saída");
    public static string FwAny => L("Any", "Qualquer");
    public static string FwMissingProgram => L("the program doesn't exist.", "o programa não existe.");
    public static string FwAddProgram => L("Add program…", "Adicionar programa…");
    public static string FwAddProgramTitle => L("Allow a program", "Permitir um programa");
    public static string FwExeFilter => L("Programs (*.exe)|*.exe", "Programas (*.exe)|*.exe");
    public static string FwAppsHint => L("Programs allowed or blocked, by path. A program added here is allowed out.", "Programas permitidos ou bloqueados, por caminho. Um programa adicionado aqui tem a saída permitida.");
    public static string FwAppsEmpty => L("No program rules yet. Add a program, or allow one from the Log.", "Nenhuma regra de programa ainda. Adicione um programa ou permita um pelo Log.");
    public static string FwServicesHint => L("Each service's outbound traffic, matched by its service SID (services inside svchost too).", "O tráfego de saída de cada serviço, identificado pelo SID do serviço (serviços dentro do svchost também).");
    public static string FwStoreHint => L("Each Store app's traffic, matched by its package SID.", "O tráfego de cada app da Store, identificado pelo SID do pacote.");
    public static string FwLoading => L("Reading…", "Lendo…");
    public static string FwLeftOut(string reason) => L($"Left out: {reason}", $"Deixado de fora: {reason}");
    public static string FwNoServiceSid(string service) => L($"{service} has no service SID, so it can't have a rule.", $"{service} não tem SID de serviço, então não pode ter regra.");
    public static string FwRuleSet(string name, bool? allow) => allow switch
    {
        true => L($"{name}: allowed.", $"{name}: permitido."),
        false => L($"{name}: blocked.", $"{name}: bloqueado."),
        _ => L($"{name}: rule removed.", $"{name}: regra removida."),
    };
    // layout system: the Apps table and its details panel (maximized window)
    public static string FwColProgram => L("Program", "Programa");
    public static string FwColAction => L("Action", "Ação");
    public static string FwColDir => L("Dir", "Dir.");
    public static string FwColPath => L("Path", "Caminho");
    public static string FwDetailPath => L("Path", "Caminho");
    public static string FwDetailAdded => L("Added", "Adicionado");
    public static string FwDetailRule => L("Rule", "Regra");
    public static string FwOpenFolder => L("Open folder", "Abrir pasta");
    public static string FwPickRow => L("Click a program to see its details.", "Clique em um programa para ver os detalhes.");
    public static string FwStateShort => L("Windows Firewall", "Firewall do Windows");
    public static string FwAddedText(DateTime local) => L(local.ToString("MMM d, yyyy"), local.ToString("dd/MM/yyyy"));
    public static string FwRuleState(bool allow, string direction, bool enabled) => L($"{(allow ? "Allowed" : "Blocked")} · {direction}{(enabled ? "" : " · off")}", $"{(allow ? "Permitido" : "Bloqueado")} · {direction}{(enabled ? "" : " · desligada")}");

    public static string FwUntilRestart => L("Until restart", "Até reiniciar");
    public static string FwUntilRestartTip => L("Allowed until Windows restarts. Then the program's other rule applies again, or KOS Engine asks again.", "Permitido até o Windows reiniciar. Depois vale de novo a outra regra do programa, ou o KOS Engine pergunta de novo.");
    public static string FwAllowedUntilRestart(string name) => L($"{name}: allowed until Windows restarts.", $"{name}: permitido até o Windows reiniciar.");

    // Custom rules
    public static string FwRuleName => L("Name", "Nome");
    public static string FwRuleProgram => L("Program (optional)", "Programa (opcional)");
    public static string FwBrowse => L("Browse…", "Procurar…");
    public static string FwRuleDirection => L("Direction", "Direção");
    public static string FwRuleProtocol => L("Protocol", "Protocolo");
    public static string FwRuleRemotePorts => L("Remote ports", "Portas remotas");
    public static string FwRuleLocalPorts => L("Local ports", "Portas locais");
    public static string FwRuleAddresses => L("Remote addresses", "Endereços remotos");
    public static string FwPortsExample => L("Any (e.g. 80, 443, 27000-27050)", "Qualquer (ex.: 80, 443, 27000-27050)");
    public static string FwAddressesExample => L("Any (e.g. 1.1.1.1, 10.0.0.0/8, fe80::/10)", "Qualquer (ex.: 1.1.1.1, 10.0.0.0/8, fe80::/10)");
    public static string FwAddRule => L("Add rule", "Adicionar regra");
    public static string FwNewRule => L("New rule", "Nova regra");
    public static string FwCustomRules => L("Custom rules", "Regras personalizadas");
    public static string FwRuleNeedsName => L("Give the rule a name.", "Dê um nome à regra.");
    public static string FwCustomEmpty => L("No custom rules yet.", "Nenhuma regra personalizada ainda.");
    public static string FwPresets => L("Presets", "Predefinições");
    public static string FwPresetNtp => "NTP";
    public static string FwPresetWindowsUpdate => "Windows Update";
    public static string FwPresetDiscovery => L("Network discovery", "Descoberta de rede");
    public static string FwPresetNtpTip => L("Time sync: UDP out to remote port 123.", "Sincronização de horário: UDP de saída para a porta remota 123.");
    public static string FwPresetWindowsUpdateTip => L("Allows the wuauserv, BITS, DoSvc and UsoSvc services out.", "Permite a saída dos serviços wuauserv, BITS, DoSvc e UsoSvc.");
    public static string FwPresetDiscoveryTip => L("Inbound on local ports UDP 137, 138, 1900, 3702, 5353, 5355 and TCP 139, 445, 2869, 5357, 5358.", "Entrada nas portas locais UDP 137, 138, 1900, 3702, 5353, 5355 e TCP 139, 445, 2869, 5357, 5358.");
    public static string FwPresetNtpRule => L("NTP (time sync)", "NTP (sincronização de horário)");
    public static string FwPresetDiscoveryUdp => L("Network discovery (UDP)", "Descoberta de rede (UDP)");
    public static string FwPresetDiscoveryTcp => L("Network discovery (TCP)", "Descoberta de rede (TCP)");
    public static string FwRuleProblem(string problem) => L($"Can't add it: {problem}", $"Não dá para adicionar: {problem}");
    public static string FwRuleAdded(string name) => L($"Rule added: {name}.", $"Regra adicionada: {name}.");
    public static string FwPresetAdded(int added) => added == 0 ? L("Those rules are already there.", "Essas regras já existem.") : L($"{added} rule(s) added.", $"{added} regra(s) adicionada(s).");
    public static string FwPresetServices(IEnumerable<string> allowed, IReadOnlyCollection<string> missing) =>
        L($"Allowed out: {string.Join(", ", allowed)}.", $"Saída permitida: {string.Join(", ", allowed)}.") + (missing.Count > 0 ? L($" Not on this PC: {string.Join(", ", missing)}.", $" Não existem neste PC: {string.Join(", ", missing)}.") : "");

    // Log
    public static string FwLogHint => L("Recent drops by KOS Firewall from the filter engine's own log (about the last hundred; a restart empties it), newest first.", "Bloqueios recentes do KOS Firewall, do log do próprio mecanismo de filtragem (cerca dos últimos cem; reiniciar o esvazia), os mais novos primeiro.");
    public static string FwLogEmpty => L("No drops by KOS Firewall in the filter engine's log.", "Nenhum bloqueio do KOS Firewall no log do mecanismo de filtragem.");
    public static string FwLogOff => L("The filter engine isn't keeping its event log (a system-wide option), so there's nothing to show.", "O mecanismo de filtragem não está mantendo o log de eventos dele (uma opção do sistema todo), então não há nada para mostrar.");
    public static string FwSystem => L("System", "Sistema");
    public static string FwRefreshLog => L("Refresh", "Atualizar");

    // Hosts
    public static string FwHostsHint => L($"{HostsFile.DefaultPath}: names Windows resolves before asking DNS. Saving keeps a backup of the previous file.", $"{HostsFile.DefaultPath}: nomes que o Windows resolve antes de perguntar ao DNS. Salvar guarda um backup do arquivo anterior.");
    public static string FwSave => L("Save", "Salvar");
    public static string FwReload => L("Reload", "Recarregar");
    public static string FwHostsUnsaved => L("Unsaved changes", "Mudanças não salvas");
    public static string FwHostsValid => L("No problems.", "Nenhum problema.");
    public static string FwHostsSavedNoBackup => L("Hosts file saved and read back.", "Arquivo hosts salvo e lido de volta.");
    public static string FwHostsSaved(string backup) => L($"Hosts file saved and read back. The previous file is in {backup}.", $"Arquivo hosts salvo e lido de volta. O arquivo anterior está em {backup}.");
    public static string FwHostsLine(int line, string message) => L($"Line {line}: {message}", $"Linha {line}: {message}");
}
