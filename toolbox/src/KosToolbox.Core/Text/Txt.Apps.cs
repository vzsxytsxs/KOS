namespace KosToolbox.Core.Text;

/// <summary>Texts for the Apps page (installed programs and Store apps).</summary>
public static partial class Txt
{
    public static string PageApps => L("Apps", "Aplicativos");
    public static string PageAppsSubtitle => L("Installed programs and Microsoft Store apps.", "Programas instalados e aplicativos da Microsoft Store.");
    public static string TabStoreApps => L("Store apps", "Apps da Store");
    public static string Opened => L("Opened.", "Aberto.");
    public static string ColPublisher => L("Publisher", "Editor");
    public static string ColVersion => L("Version", "Versão");
    public static string ColInstalled => L("Installed", "Instalado");
    public static string ColKind => L("Type", "Tipo");
    public static string AppsReadFailed(string message) => L($"The list couldn't be read: {message}", $"Não foi possível ler a lista: {message}");

    // ---------- programs ----------
    public static string ProgramsNote => L("The same entries as Settings › Apps (Uninstall registry keys). Uninstall runs the program's own uninstaller; when it closes, the list is read again.", "As mesmas entradas de Configurações › Aplicativos (chaves de registro Uninstall). Desinstalar executa o desinstalador do próprio programa; quando ele fecha, a lista é lida de novo.");
    public static string Uninstall => L("Uninstall", "Desinstalar");
    public static string UninstallChecked => L("Uninstall checked", "Desinstalar marcados");
    public static string AppsChecked(int n) => n == 1 ? L("1 program checked", "1 programa marcado") : L($"{n} programs checked", $"{n} programas marcados");
    public static string AppsUninstallCheckedNote => L("A silent uninstall can't be stopped midway.", "Uma desinstalação silenciosa não para no meio.");
    public static string ColFolder => L("Folder", "Pasta");
    public static string OpenLocation => L("Open install location", "Abrir local de instalação");
    public static string WaitingForUninstaller => L("Waiting for the uninstaller to finish…", "Esperando o desinstalador terminar…");
    public static string UninstallerMissing(string? command) => L($"The uninstaller wasn't found: {command}", $"O desinstalador não foi encontrado: {command}");
    public static string Uninstalled(string name) => L($"{name} was removed.", $"{name} foi removido.");
    public static string StillListed(string name) => L($"The uninstaller closed, but {name} is still listed. If it's still open or was cancelled, finish it and press Refresh (F5).", $"O desinstalador fechou, mas {name} continua na lista. Se ele ainda estiver aberto ou foi cancelado, termine-o e pressione Atualizar (F5).");

    // ---------- leftovers and Force removal ----------
    public static string ForceRemoval => L("Force removal", "Remoção forçada");
    public static string ScanningLeftovers => L("Looking for leftovers…", "Procurando restos…");
    public static string DeletingLeftovers => L("Deleting the checked items…", "Excluindo os itens marcados…");
    public static string ForceRemovalTooltip => L("For a program whose uninstaller is broken or missing: finds its folder, its uninstall entry and its leftovers without running the uninstaller. Nothing is deleted before you check and confirm the list.", "Para um programa cujo desinstalador está quebrado ou faltando: encontra a pasta, a entrada de desinstalação e os restos dele sem executar o desinstalador. Nada é excluído antes de você marcar e confirmar a lista.");
    public static string UninstalledLeftovers(string name, int count) => L($"{name} was removed. {count} leftover{(count == 1 ? "" : "s")} found: check what to delete.", $"{name} foi removido. {count} {(count == 1 ? "resto encontrado" : "restos encontrados")}: marque o que excluir.");
    public static string UninstalledClean(string name) => L($"{name} was removed. No leftovers were found.", $"{name} foi removido. Nenhum resto foi encontrado.");
    public static string AppRemovedLeftovers(string name, int count) => L($"{name} was removed for your account. {count} leftover{(count == 1 ? "" : "s")} found: check what to delete.", $"{name} foi removido da sua conta. {count} {(count == 1 ? "resto encontrado" : "restos encontrados")}: marque o que excluir.");
    public static string ForceRemovalFound(string name, int count) => L($"{count} item{(count == 1 ? "" : "s")} of {name} found: check what to delete.", $"{count} {(count == 1 ? "item" : "itens")} de {name} {(count == 1 ? "encontrado" : "encontrados")}: marque o que excluir.");
    public static string NothingFound(string name) => L($"Nothing of {name} was found to delete.", $"Nada de {name} foi encontrado para excluir.");
    public static string LeftoversTitle(string name) => L($"Leftovers of {name}", $"Restos de {name}");
    public static string ForceRemovalTitle(string name) => L($"Force removal: {name}", $"Remoção forçada: {name}");
    public static string LeftoversNote => L("Found after the uninstaller closed: folders and shortcuts that point to the program or have its name, and its registry entries, services and scheduled tasks. Checked items are deleted permanently (not to the Recycle Bin); registry entries, services and tasks are saved to a backup first.", "Encontrados depois que o desinstalador fechou: pastas e atalhos que apontam para o programa ou têm o nome dele, e as entradas de registro, serviços e tarefas agendadas dele. Itens marcados são excluídos permanentemente (não vão para a Lixeira); entradas de registro, serviços e tarefas são salvos antes em um backup.");
    public static string ForceRemovalNote => L("Everything of the program, without running its uninstaller: its folder, its uninstall entry and its leftovers. Checked items are deleted permanently (not to the Recycle Bin); registry entries, services and tasks are saved to a backup first.", "Tudo do programa, sem executar o desinstalador: a pasta, a entrada de desinstalação e os restos dele. Itens marcados são excluídos permanentemente (não vão para a Lixeira); entradas de registro, serviços e tarefas são salvos antes em um backup.");
    public static string ColItem => "Item";
    public static string ColReason => L("Why", "Motivo");
    public static string LeftoversStats(int total, int checkedCount, long size) => L($"{total} items · {checkedCount} checked · {Size(size)} in checked folders and files", $"{total} itens · {checkedCount} marcados · {Size(size)} em pastas e arquivos marcados");
    public static string LeftoversRemoved(int removed, int kept, int failed, string? backup) =>
        L($"{removed} item{(removed == 1 ? "" : "s")} deleted and confirmed.", $"{removed} {(removed == 1 ? "item excluído e confirmado" : "itens excluídos e confirmados")}.")
        + (kept > 0 ? L($" {kept} kept (not empty).", $" {kept} mantidos (não vazios).") : "") + (failed > 0 ? L($" {failed} not deleted.", $" {failed} não excluídos.") : "")
        + (backup is null ? "" : L($" Registry, services and tasks backup: {backup}", $" Backup de registro, serviços e tarefas: {backup}"));
    public static string LeftoversFailed(IEnumerable<string> lines) => L("Not deleted: ", "Não excluídos: ") + string.Join("; ", lines);
    public static string LeftoversAllGone => L("Nothing else was found.", "Nada mais foi encontrado.");
    public static string LeftoverNeedsAdmin => L("Deleting this needs the toolbox running as administrator (Settings › Restart as administrator).", "Excluir isto precisa do Toolbox rodando como administrador (Configurações › Reiniciar como administrador).");
    public static string LeftoverNotAllowed => L("For safety, the toolbox doesn't delete this location.", "Por segurança, o Toolbox não exclui este local.");
    public static string LeftoverBackupFailed(string message) => L($"Not deleted: the backup failed ({message}).", $"Não excluído: o backup falhou ({message}).");
    public static string LeftoverFolderPartly(string message) => L($"Some files couldn't be deleted (in use or protected): {message}", $"Alguns arquivos não puderam ser excluídos (em uso ou protegidos): {message}");
    public static string KindFolder => L("Folder", "Pasta");
    public static string KindFile => L("Shortcut", "Atalho");
    public static string KindRegistryKey => L("Registry key", "Chave do registro");
    public static string KindRegistryValue => L("Registry value", "Valor do registro");
    public static string KindService => L("Service", "Serviço");
    public static string KindTask => L("Scheduled task", "Tarefa agendada");
    public static string GroupFiles => L("Files and folders", "Arquivos e pastas");
    public static string GroupShortcuts => L("Shortcuts", "Atalhos");
    public static string GroupRegistry => L("Registry", "Registro");
    public static string GroupServicesTasks => L("Services and scheduled tasks", "Serviços e tarefas agendadas");
    public static string LeftoverInstallFolder => L("Install folder", "Pasta de instalação");
    public static string LeftoverNamed => L("Has the program's name", "Tem o nome do programa");
    public static string LeftoverVendor => L("Publisher folder or key (deleted only if empty)", "Pasta ou chave do editor (excluída só se vazia)");
    public static string LeftoverDotNetSettings => L("Settings of the program's .exe", "Configurações do .exe do programa");
    public static string LeftoverShortcut => L("Shortcut to the program's folder", "Atalho para a pasta do programa");
    public static string LeftoverStartMenu => L("Start menu folder with the program's name", "Pasta do menu Iniciar com o nome do programa");
    public static string LeftoverUninstallEntry => L("Uninstall entry", "Entrada de desinstalação");
    public static string LeftoverMsi => L("Windows Installer registration", "Registro do Windows Installer");
    public static string LeftoverRun => L("Starts the program at sign-in", "Inicia o programa no login");
    public static string LeftoverMuiCache => L("Program name remembered by Windows (MuiCache)", "Nome do programa lembrado pelo Windows (MuiCache)");
    public static string LeftoverCompat => L("Compatibility setting of the program", "Configuração de compatibilidade do programa");
    public static string LeftoverUsage => L("Usage record of the program (taskbar and Start)", "Registro de uso do programa (barra de tarefas e Iniciar)");
    public static string LeftoverAppPaths => L("App Paths entry of the program", "Entrada App Paths do programa");
    public static string LeftoverTrayIcon => L("Tray icon settings of the program", "Configurações do ícone do programa na bandeja");
    public static string LeftoverTracing => L("Network tracing settings created for the program's .exe", "Configurações de rastreamento de rede criadas para o .exe do programa");
    public static string LeftoverService => L("Service that runs from the program's folder", "Serviço que roda da pasta do programa");
    public static string LeftoverTask => L("Scheduled task that runs from the program's folder", "Tarefa agendada que roda da pasta do programa");
    public static string LeftoverPackageData => L("App data folder", "Pasta de dados do app");
    public static string LeftoverPackageSettings => L("App settings of your account", "Configurações do app na sua conta");

    // ---------- Store apps ----------
    public static string StoreAppsNote => L("Packages installed for your account: Microsoft Store apps and the apps that come with Windows. Removing affects only your account; apps can be installed again from the Microsoft Store.", "Pacotes instalados para a sua conta: aplicativos da Microsoft Store e os que vêm com o Windows. Remover afeta só a sua conta; os aplicativos podem ser instalados de novo pela Microsoft Store.");
    public static string StoreServiceDisabled => L("Store apps can't be listed or removed while the AppX Deployment Service (AppXSvc) is disabled. Turn on Tweaks › System › App installs and licenses and restart.", "Os apps da Store não podem ser listados nem removidos enquanto o Serviço de Implantação de AppX (AppXSvc) estiver desativado. Ligue Ajustes › Sistema › Instalação e licenças de aplicativos e reinicie.");
    public static string KindApps => L("Apps", "Aplicativos");
    public static string KindSystem => L("System apps", "Apps do sistema");
    public static string KindFrameworks => "Frameworks";
    public static string KindAll => L("All packages", "Todos os pacotes");
    public static string RemoveApp => L("Remove", "Remover");
    public static string SearchStore => L("Search in Microsoft Store", "Pesquisar na Microsoft Store");
    public static string Removing2 => L("Removing…", "Removendo…");
    public static string AppRemoved(string name) => L($"{name} was removed for your account.", $"{name} foi removido da sua conta.");
    public static string AppRemovedAllUsers(string name) => L($"{name} was removed for every user and for new accounts.", $"{name} foi removido para todos os usuários e para novas contas.");
    public static string RemoveForAllUsers => L("Every user and new accounts (system apps too)", "Todos os usuários e novas contas (apps do sistema também)");
    public static string RemoveForAllUsersTip => L("Removes the app for every account and deprovisions it, so new accounts and feature updates don't bring it back. System apps can be removed this way too: removing the wrong one can break parts of Windows such as Start, Settings or sign-in. Needs the toolbox running as administrator.", "Remove o app de todas as contas e o desprovisiona, para que novas contas e atualizações de recursos não o tragam de volta. Apps do sistema também podem ser removidos assim: remover o errado pode quebrar partes do Windows como o Iniciar, as Configurações ou o login. Precisa do Toolbox rodando como administrador.");
    public static string AllUsersNeedsAdmin => L("Removing an app for every user needs the toolbox running as administrator (Settings › Restart as administrator).", "Remover um app para todos os usuários precisa do Toolbox rodando como administrador (Configurações › Reiniciar como administrador).");
    public static string AppStillThere(string name) => L($"Windows reported success, but {name} is still installed.", $"O Windows informou sucesso, mas {name} continua instalado.");
    public static string PackagesCount(int shown, int total) => shown == total ? L($"{total} packages", $"{total} pacotes") : L($"{shown} of {total} packages", $"{shown} de {total} pacotes");

    // ---------- Windows optional features ----------
    public static string TabWindowsFeatures => L("Windows features", "Recursos do Windows");
    public static string ColState => L("State", "Estado");
    public static string LoadingFeatures => L("Reading Windows features (DISM)…", "Lendo os recursos do Windows (DISM)…");
    public static string FeaturesNote => L("The same list as \"Turn Windows features on or off\", read with the Windows DISM tool. Turning a feature on also turns on the features it depends on; some download files from Windows Update and can take several minutes.", "A mesma lista de \"Ativar ou desativar recursos do Windows\", lida com a ferramenta DISM do Windows. Ligar um recurso também liga os recursos de que ele depende; alguns baixam arquivos do Windows Update e podem levar vários minutos.");
    public static string FeaturesNeedAdmin => L("Listing and changing Windows features needs administrator rights. Use Settings › Restart as administrator.", "Listar e mudar recursos do Windows precisa de direitos de administrador. Use Configurações › Reiniciar como administrador.");
    public static string TurnOn => L("Turn on", "Ligar");
    public static string TurnOff => L("Turn off", "Desligar");
    public static string ChangingFeature => L("Changing the feature (DISM)… this can take several minutes.", "Mudando o recurso (DISM)… isso pode levar vários minutos.");
    public static string FeatureChanged(string name, bool enabled, bool reboot) =>
        L($"{name} turned {(enabled ? "on" : "off")} and verified.", $"{name} {(enabled ? "ligado" : "desligado")} e verificado.") + (reboot ? L(" Restart Windows to finish.", " Reinicie o Windows para concluir.") : "");
    public static string FeatureNotConfirmed(string name, string state) => L($"DISM finished, but {name} now reads as \"{state}\".", $"O DISM terminou, mas {name} agora aparece como \"{state}\".");
    public static string FeatureDetail(string displayName, string description, string restart) => L($"{displayName}\n{description}\nRestart required: {restart}", $"{displayName}\n{description}\nReinício necessário: {restart}");
    public static string FeaturesCount(int shown, int total) => shown == total ? L($"{total} features", $"{total} recursos") : L($"{shown} of {total} features", $"{shown} de {total} recursos");
    public static string DismFailed(int code, string output) =>
        L($"DISM failed (exit code {code}). ", $"O DISM falhou (código de saída {code}). ") + (output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("Error", StringComparison.Ordinal) || l.Length > 0) ?? "");
}
