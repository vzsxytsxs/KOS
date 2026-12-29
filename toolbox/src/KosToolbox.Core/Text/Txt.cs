using KosToolbox.Core.Tweaks;

namespace KosToolbox.Core.Text;

/// <summary>
/// All the text the toolbox displays, in English and in one place (core and UI; the XAML uses
/// {x:Static t:Txt.Name}). The UI doesn't depend on the Windows language. Proper names, paths, commands,
/// GUIDs and raw system messages are shown as they come, always accompanied by an explanation from here.
/// </summary>
public static partial class Txt
{
    /// <summary>A text in English and in Portuguese (Brazil), the one of <see cref="UiLanguage"/>. Both always written, with the same parameters (TxtLanguageTests).</summary>
    static string L(string en, string pt) => UiLanguage.Pick(en, pt);

    // ---------- standard terms ----------
    public static string Enabled => L("Enabled", "Ativado");
    public static string Disabled => L("Disabled", "Desativado");
    public static string Partial => L("Partial", "Parcial");
    public static string NotConfigured => L("Not configured", "Não configurado");
    public static string NotConfiguredOption => L("Not configured", "Não configurado");
    public static string Unknown => L("Unknown", "Desconhecido");
    public static string Unavailable => L("Unavailable", "Indisponível");
    public static string ReadError => L("Read error", "Erro de leitura");
    public static string RestartRequired => L("Restart required", "Reinício necessário");
    public static string Active => L("Active", "Ativo");
    public static string Running => L("Running", "Em execução");
    public static string Stopped => L("Stopped", "Parado");
    public static string Apply => L("Apply", "Aplicar");
    public static string Discard => L("Discard", "Descartar");
    /// <summary>The pending bar: how many changes wait for Apply.</summary>
    public static string ChangesNotApplied(int n) => L($"{n} change{(n == 1 ? "" : "s")} not applied", n == 1 ? "1 alteração não aplicada" : $"{n} alterações não aplicadas");
    public static string Restore => L("Restore", "Restaurar");
    public static string Refresh => L("Refresh", "Atualizar");
    public static string Open => L("Open", "Abrir");
    public static string OpenFolder => L("Open folder", "Abrir pasta");
    public static string Cancel => L("Cancel", "Cancelar");
    public static string Ok => "OK";
    public static string Close => L("Close", "Fechar");
    public static string Run => L("Run", "Executar");
    public static string Restart => L("Restart", "Reiniciar");
    public static string Standard => L("Standard", "Padrão");
    public static string Advanced => L("Advanced", "Avançado");
    public static string Enable => L("Enable", "Ativar");
    public static string Disable => L("Disable", "Desativar");
    public static string CreateSnapshot => L("Create snapshot", "Criar snapshot");
    public static string Details => L("Details", "Detalhes");
    public static string More => L("More", "Mais");
    public static string ViewDetails => L("View details", "Ver detalhes");
    public static string NotFound => L("Not found", "Não encontrado");
    public static string ReadErrorWith(string message) => L($"Read error: {message}", $"Erro de leitura: {message}");

    // ---------- tweak state ----------
    public static string NoComponentsPresent => L("None of the components this setting uses exist on this installation.", "Nenhum dos componentes que este ajuste usa existe nesta instalação.");
    public static string NotConfiguredDetail => L("None of the values this setting uses are present, and no option is defined by their absence. Windows uses its built-in behavior.", "Nenhum dos valores que este ajuste usa está presente, e nenhuma opção é definida pela ausência deles. O Windows usa o comportamento padrão.");
    public static string UnknownDetail => L("Values are present, but they don't match any option.", "Os valores estão presentes, mas não correspondem a nenhuma opção.");
    public static string ReadFailed(string display, string message) => L($"Couldn't read {display}: {message}", $"Não foi possível ler {display}: {message}");
    public static string PartialDetail(int hits, int total, string label) => L($"{hits} of {total} values match \"{label}\"; the others are missing or different.", $"{hits} de {total} valores correspondem a \"{label}\"; os outros estão ausentes ou diferentes.");

    /// <summary>Short name of the state; <paramref name="label"/> is the option when there is a match.</summary>
    public static string StatusName(TweakStatus status, string? label) => status switch
    {
        TweakStatus.Matched => label ?? Unknown,
        TweakStatus.Partial => Partial,
        TweakStatus.NotConfigured => NotConfigured,
        TweakStatus.Unavailable => Unavailable,
        TweakStatus.ReadError => ReadError,
        _ => Unknown,
    };

    public static string CantApplyReadError(string? detail) => L($"The current state couldn't be read, so nothing was changed. {detail}", $"Não foi possível ler o estado atual, então nada foi alterado. {detail}").TrimEnd();
    public static string AlreadySet(string label) => L($"Already set to \"{label}\".", $"Já está em \"{label}\".");
    public static string AppliedRestart(string label) => L($"Set to \"{label}\" and verified. Restart required.", $"Definido como \"{label}\" e verificado. Reinício necessário.");
    public static string AppliedVerified(string label) => L($"Set to \"{label}\" and verified.", $"Definido como \"{label}\" e verificado.");
    public static string NotConfirmed(string state) => L($"The change wasn't confirmed when the system was read again. Current state: {state}. Details are in the log.", $"A mudança não se confirmou ao ler o sistema de novo. Estado atual: {state}. Os detalhes estão no log.");
    public static string NoSavedState => L("There is no saved state to restore.", "Não há estado salvo para restaurar.");
    public static string CustomStateScriptRestore => L("The saved state doesn't match any option, and this setting is applied by a script. Choose an option instead.", "O estado salvo não corresponde a nenhuma opção, e este ajuste é aplicado por um script. Escolha uma opção.");
    public static string CustomStateNeedsAdmin => L("Restoring custom values needs the toolbox to run as administrator (Settings › Restart as administrator).", "Restaurar valores personalizados exige o Toolbox rodando como administrador (Configurações › Reiniciar como administrador).");
    public static string ValuesRestored => L("Values restored and verified.", "Valores restaurados e verificados.");
    public static string SomeValuesNotRestored(string list) => L($"Some values weren't restored: {list}", $"Alguns valores não foram restaurados: {list}");
    public static string ActionNotImplemented => L("This action has no implementation.", "Esta ação não tem implementação.");
    public static string Done => L("Done.", "Pronto.");
    public static string DoneRestart => L("Done. Restart required.", "Pronto. Reinício necessário.");
    public static string ScriptNonZero => L("The script returned a nonzero exit code; see the log.", "O script retornou um código de saída diferente de zero; veja o log.");
    // ---------- anti-cheats (after turning VBS or memory integrity off) ----------
    public static string AntiCheatVanguard => L("Riot Vanguard is installed: Riot can ask for memory integrity, which needs VBS (error VAN: RESTRICTION: 5).", "O Riot Vanguard está instalado: a Riot pode exigir a integridade da memória, que precisa de VBS (erro VAN: RESTRICTION: 5).");
    public static string AntiCheatFaceitVbs => L("FACEIT is installed: FACEIT requires VBS and IOMMU on some accounts.", "O FACEIT está instalado: o FACEIT exige VBS e IOMMU em algumas contas.");
    public static string AntiCheatFaceitHvci => L("FACEIT is installed: it asks for memory integrity only on some accounts, and tells you when it does.", "O FACEIT está instalado: ele exige a integridade da memória só em algumas contas, e avisa quando exige.");

    public static string DefenderRemoved => L("Microsoft Defender was removed from this image (its services are gone): that cannot be undone from the Toolbox. A build that keeps Defender installed (off by default) has this control.", "O Microsoft Defender foi removido desta imagem (os serviços dele não existem mais): isso não pode ser desfeito pelo Toolbox. Uma build que mantém o Defender instalado (desligado por padrão) tem este controle.");
    public static string DefenderTamperProtection => L("Tamper Protection is on, or its state can't be read: Windows reverts changes to Defender's settings while it is on. Turn it off in Windows Security › Virus & threat protection › Manage settings first, then try again.", "A Proteção contra Violações está ligada, ou o estado dela não pode ser lido: o Windows desfaz mudanças nas configurações do Defender enquanto ela está ligada. Desligue-a primeiro em Segurança do Windows › Proteção contra vírus e ameaças › Gerenciar configurações e tente de novo.");
    public static string DefenderRisk => L("Turning Microsoft Defender and SmartScreen off leaves this PC without real-time protection: malware and unsafe downloads are no longer blocked or reported. A restart finishes it. Windows or a Defender update can turn it on again; KOS turns it off again at the next sign-in while you leave it off, and you can turn it on here at any time.", "Desligar o Microsoft Defender e o SmartScreen deixa este PC sem proteção em tempo real: malware e downloads inseguros deixam de ser bloqueados ou avisados. Uma reinicialização conclui a mudança. O Windows ou uma atualização do Defender pode ligá-lo de novo; o KOS o desliga de novo no próximo login enquanto ele estiver desligado aqui, e dá para ligá-lo aqui a qualquer momento.");
    public static string DefenderSecurityNote => L("Defender and SmartScreen are off: files and downloads are no longer scanned.", "Defender e SmartScreen estão desligados: arquivos e downloads não são mais verificados.");

    public static string IntelOnly => L("Available only on Intel processors.", "Disponível só em processadores Intel.");
    public static string AmdOnly => L("Available only on AMD processors.", "Disponível só em processadores AMD.");
    /// <summary>Why Windows refuses the RW driver (RwDrv.sys); null when it can load.</summary>
    public static string RwBlocked(string reason) => L($"Windows blocks the RW driver this needs: {reason}. {RwHow(reason)}", $"O Windows bloqueia o driver RW de que isto precisa: {reason}. {RwHow(reason)}");

    /// <summary>What to do about each reason, naming the catalog entry (Tweaks › Security) that turns it off; each of those asks first.</summary>
    static string RwHow(string reason) =>
        // the reason is one of the texts below, of this process's language (a switch needs constants)
        reason == RwBlocklistOn ? L("Turn off “Vulnerable driver blocklist” under Tweaks › Security (it asks first, and a restart applies it). Smart App Control, if it is on, keeps the blocklist on and can only be turned off in Windows Security.",
            "Desligue “Lista de bloqueio de drivers vulneráveis” em Ajustes › Segurança (ele pede confirmação antes, e uma reinicialização aplica). O Controle Inteligente de Aplicativos, se estiver ligado, mantém a lista ligada e só pode ser desligado na Segurança do Windows.")
        : reason == RwHvciRunning ? L("Turn off “Memory integrity (HVCI)” under Tweaks › Security (it asks first), then restart.",
            "Desligue “Integridade da memória (HVCI)” em Ajustes › Segurança (ele pede confirmação antes) e reinicie.")
        // The same text covers "the secure kernel state couldn't be read": if VBS is not on in Windows, run the toolbox as administrator and try again.
        : reason == RwVbsRunning ? L("Turn off “Virtualization-based security (VBS)” under Tweaks › Security (it asks first), then restart. If VBS is not on, Windows would not tell the toolbox its state: run the toolbox as administrator and try again.",
            "Desligue “Segurança baseada em virtualização (VBS)” em Ajustes › Segurança (ele pede confirmação antes) e reinicie. Se a VBS não estiver ligada, o Windows não informou o estado dela ao Toolbox: execute o Toolbox como administrador e tente de novo.")
        : L("Run the toolbox as administrator and try again.", "Execute o Toolbox como administrador e tente de novo.");
    public static string RwBlocklistOn => L("the vulnerable driver blocklist is on", "a lista de bloqueio de drivers vulneráveis está ligada");
    public static string RwVbsRunning => L("virtualization-based security (VBS) is running", "a segurança baseada em virtualização (VBS) está em execução");
    public static string RwHvciRunning => L("memory integrity (HVCI) is running", "a integridade da memória (HVCI) está em execução");
    public static string RwUnreadable => L("the driver blocklist or Smart App Control state couldn't be read", "não foi possível ler o estado da lista de bloqueio de drivers ou do Controle Inteligente de Aplicativos");
    public static string RwNotInstalled(string dropFile) => L($"RW (Rw.exe) isn't installed. Put the file with SHA-256 {Devices.RwPackage.Sha256} at {dropFile} and try again.", $"O RW (Rw.exe) não está instalado. Coloque o arquivo com SHA-256 {Devices.RwPackage.Sha256} em {dropFile} e tente de novo.");
    public static string RwWrongFile(string what) => L($"The Rw.exe offered doesn't match the pinned file ({what}); it was not installed.", $"O Rw.exe oferecido não corresponde ao arquivo fixado ({what}); ele não foi instalado.");
    public static string RwRiskNote => L("This installs RW-Everything and, at every sign-in, loads its driver (RwDrv.sys) to write USB controller registers. That driver is on Microsoft's vulnerable driver blocklist: any program that can talk to it can read and write memory and hardware as the system. It only loads while the blocklist, Smart App Control, virtualization-based security and memory integrity are all off. You can turn this option off again here.", "Isto instala o RW-Everything e, a cada login, carrega o driver dele (RwDrv.sys) para escrever registradores do controlador USB. Esse driver está na lista de bloqueio de drivers vulneráveis da Microsoft: qualquer programa que fale com ele pode ler e escrever memória e hardware como o sistema. Ele só carrega enquanto a lista de bloqueio, o Controle Inteligente de Aplicativos, a segurança baseada em virtualização e a integridade da memória estão todos desligados. Dá para desligar esta opção de novo aqui.");
    public static string RwSecurityNote => L("RW's driver (RwDrv.sys) is loaded at every sign-in while this is on.", "O driver do RW (RwDrv.sys) é carregado a cada login enquanto isto estiver ligado.");

    // ---------- Start menu ----------
    public static string StartSearchOpenShell => L("Open-Shell is the active Start menu and has its own search. To change this, set \"Start menu\" to Windows first.", "O Open-Shell é o menu Iniciar ativo e tem a própria pesquisa. Para mudar isto, defina antes \"Menu Iniciar\" como Windows.");
    public static string StartSearchNoWindowsMenu => L("The Windows Start menu is off (StartMenuExperienceHost.exe is renamed or missing), so its search isn't used.", "O menu Iniciar do Windows está desligado (StartMenuExperienceHost.exe foi renomeado ou não existe), então a pesquisa dele não é usada.");
    public static string StartMenuHostMissing => L("The Windows Start menu app (StartMenuExperienceHost) isn't on this installation.", "O aplicativo do menu Iniciar do Windows (StartMenuExperienceHost) não está nesta instalação.");
    public static string StartMenuHostBoth => L("Both StartMenuExperienceHost.exe and StartMenuExperienceHost.old exist, so it can't be told whether the Windows Start menu is on. Remove the extra file first.", "StartMenuExperienceHost.exe e StartMenuExperienceHost.old existem ao mesmo tempo, então não dá para saber se o menu Iniciar do Windows está ligado. Remova o arquivo a mais primeiro.");
    public static string OpenShellMissing => L("Open-Shell isn't installed.", "O Open-Shell não está instalado.");
    public static string OpenShellAskTitle => L("Download and install Open-Shell?", "Baixar e instalar o Open-Shell?");
    public static string OpenShellAskApply => L("Install", "Instalar");
    public static string DarkFileDialogsAskTitle => L("Turn it on with anti-cheat compatibility on?", "Ligar com o modo anticheat ligado?");
    public static string DarkFileDialogsAskApply => L("Turn on", "Ligar");
    public static string DarkFileDialogsAsk => L("Anti-cheat compatibility is on. With this switch, KOS loads a DLL (KosShell.dll) into other programs when they show an Open or Save window. It never goes into the games KOS knows, but it stays in those programs until they close, and some anti-cheat may object to it.",
        "O modo anticheat está ligado. Com esta chave, o KOS carrega uma DLL (KosShell.dll) em outros programas quando eles abrem Abrir ou Salvar. Ela nunca entra nos jogos que o KOS conhece, mas fica nesses programas até eles fecharem, e algum anticheat pode reclamar.");
    public static string DarkWindowsAsk => L("Anti-cheat compatibility is on, and \"Dark Open and Save in other programs too\" was left on: it comes back with this switch. KOS then loads a DLL (KosShell.dll) into other programs when they show an Open or Save window. It never goes into the games KOS knows, but it stays in those programs until they close, and some anti-cheat may object to it. To avoid that, turn that switch off first.",
        "O modo anticheat está ligado, e \"Abrir e Salvar escuros também em outros programas\" ficou ligado: ele volta junto com esta chave. O KOS então carrega uma DLL (KosShell.dll) em outros programas quando eles abrem Abrir ou Salvar. Ela nunca entra nos jogos que o KOS conhece, mas fica nesses programas até eles fecharem, e algum anticheat pode reclamar. Para evitar isso, desligue antes aquela chave.");
    public static string DarkFileDialogsNeedsWindows => L("Turn on \"Dark mode in Windows' own programs\" first.", "Ligue antes \"Modo escuro nos programas do Windows\".");
    public static string OpenShellQuestion(long bytes) => L($"Its setup ({bytes / 1048576.0:0.0} MB) is downloaded from Open-Shell's releases on github.com, checked against the pinned SHA-256 and installed.", $"O instalador ({bytes / 1048576.0:0.0} MB) é baixado das versões do Open-Shell no github.com, conferido pelo SHA-256 fixado e instalado.");
    public static string OpenShellDownloadFailed(string why) => L($"Open-Shell couldn't be downloaded ({why}); nothing was installed.", $"Não foi possível baixar o Open-Shell ({why}); nada foi instalado.");
    public static string OpenShellWrongFile(string what) => L($"The Open-Shell setup downloaded doesn't match the pinned file ({what}); it was not run.", $"O instalador do Open-Shell baixado não corresponde ao arquivo fixado ({what}); ele não foi executado.");
    public static string OpenShellInstallFailed(int exitCode) => L($"Open-Shell's setup ended (exit code {exitCode}) without installing it.", $"O instalador do Open-Shell terminou (código de saída {exitCode}) sem instalá-lo.");
    public static string KosStartNoSuperUser => L("KOS Start turns the Windows Start menu off, which needs superUser64.exe in the Windows folder (the KOS image and KOS Setup put it there). It isn't there, so KOS Start isn't chosen: run KOS Setup again, then choose it.", "O KOS Start desliga o menu Iniciar do Windows, o que exige o superUser64.exe na pasta do Windows (a imagem do KOS e o KOS Setup o colocam lá). Ele não está lá, então o KOS Start não foi escolhido: execute o KOS Setup de novo e depois escolha-o.");
    public static string SuperUserMissing(string path) => L($"This needs TrustedInstaller's rights, which KOS gets through superUser ({path}), and it isn't there (an install from before December 2026 had PowerRun instead). Run KOS Setup again: it installs superUser.", $"Isto precisa dos direitos do TrustedInstaller, que o KOS obtém pelo superUser ({path}), e ele não está lá (uma instalação de antes de dezembro de 2026 tinha o PowerRun no lugar). Execute o KOS Setup de novo: ele instala o superUser.");
    public static string TrustedInstallerFailed(string command, int exitCode) => L($"As TrustedInstaller, \"{command}\" ended with exit code {exitCode}: it didn't work.", $"Como TrustedInstaller, \"{command}\" terminou com o código de saída {exitCode}: não funcionou.");
    public static string SuperUserCouldNotRun(string command, int exitCode) => L($"superUser couldn't run \"{command}\" as TrustedInstaller (its own error {exitCode}).", $"O superUser não conseguiu executar \"{command}\" como TrustedInstaller (erro dele mesmo, {exitCode}).");
    public static string TrustedInstallerTimedOut(string command, int seconds) => L($"As TrustedInstaller, \"{command}\" didn't end within {seconds} s and was stopped.", $"Como TrustedInstaller, \"{command}\" não terminou em {seconds} s e foi interrompido.");
    public static string KosStartNoSignIn => L("KOS Start turns the Windows Start menu off, and only KOS Engine starts KOS Start, but KOS Engine doesn't start with Windows here. Turn on \"Start with Windows\" in KOS Governor's Settings first.", "O KOS Start desliga o menu Iniciar do Windows, e só o KOS Engine inicia o KOS Start, mas aqui o KOS Engine não inicia com o Windows. Ligue antes \"Iniciar com o Windows\" nas Configurações do KOS Governor.");
    public static string KosStartMissing => L("KOS Start isn't installed (KosStart.exe isn't in the KOS Engine folder). Reinstall KOS to get it.", "O KOS Start não está instalado (KosStart.exe não está na pasta do KOS Engine). Reinstale o KOS para tê-lo.");

    // ---------- other settings ----------
    public static string FirewallRulesMissing => L("None of these firewall rules exist (the Advanced profile deletes every rule).", "Nenhuma destas regras de firewall existe (o perfil Avançado exclui todas as regras).");
    public static string NoDisks => L("No internal disks were found.", "Nenhum disco interno foi encontrado.");
    public static string FileMissing(string path) => L($"{path} isn't on this installation.", $"{path} não está nesta instalação.");
    public static string RenamedBoth(string path) => L($"Both {Path.GetFileName(path)} and its .old copy exist, so it can't be told whether it's on. Remove the extra file first.", $"{Path.GetFileName(path)} e a cópia .old dele existem ao mesmo tempo, então não dá para saber se está ligado. Remova o arquivo a mais primeiro.");

    // ---------- elevation ----------
    public static string ElevatedRefused(string logs) => L($"The elevated process refused the request. Details are in the log ({logs}).", $"O processo elevado recusou o pedido. Os detalhes estão no log ({logs}).");
    public static string ElevatedFailed(int code, string logs) => L($"The elevated task failed (exit code {code}). Details are in the log ({logs}).", $"A tarefa elevada falhou (código de saída {code}). Os detalhes estão no log ({logs}).");

    // ---------- folders and actions ----------
    public static string FolderNotFound(string path) => L($"Folder not found: {path}", $"Pasta não encontrada: {path}");
    public static string FolderOpened => L("Folder opened.", "Pasta aberta.");
    public static string ExplorerRestarted => L("Explorer restarted.", "Explorer reiniciado.");
    public static string ExplorerNotBack => L("Explorer didn't come back on its own. Start it from Task Manager (the elevated toolbox shouldn't start it).", "O Explorer não voltou sozinho. Inicie-o pelo Gerenciador de Tarefas (o Toolbox elevado não deve iniciá-lo).");
    public static string EventLogsCleared(int count) => L($"{count} event logs cleared.", $"{count} logs de eventos limpos.");
    public static string EventLogsPartial(int ok, int total, IEnumerable<string> failed) => L($"{ok} of {total} event logs cleared. Not cleared: {string.Join("; ", failed)}", $"{ok} de {total} logs de eventos limpos. Não limpos: {string.Join("; ", failed)}");

    // ---------- Home ----------
    public static string InfoKosVersion => L("KOS version", "Versão do KOS");
    public static string InfoPostSetup => L("Post-setup", "Pós-instalação");
    public static string RebootComponentServicing => L("Windows component servicing", "Manutenção de componentes do Windows");
    public static string RebootWindowsUpdate => "Windows Update";
    public static string RebootPendingFiles => L("Files waiting to be replaced", "Arquivos aguardando substituição");
    public static string RebootCheckFailed(string message) => L($"Couldn't check ({message})", $"Não foi possível verificar ({message})");
}
