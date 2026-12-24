namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string ToolMissing(string path) => L($"The program no longer exists: {path}", $"O programa não existe mais: {path}");
    public static string ScriptChanged(string path, string hash) => L($"The script {path} changed since the version reviewed for the toolbox (SHA-256 {hash}…), so it won't run. Run KOS Setup (with the KOS scripts for one in Setup): it puts the reviewed version back over an older KOS version. A file it doesn't recognise as a KOS version is kept (someone may have edited it): delete it first.", $"O script {path} mudou desde a versão revisada para o Toolbox (SHA-256 {hash}…), então não vai rodar. Execute o KOS Setup (com os scripts do KOS, se for um do Setup): ele põe a versão revisada de volta sobre uma versão antiga do KOS. Um arquivo que ele não reconhece como versão do KOS é mantido (alguém pode tê-lo editado): exclua-o antes.");
    public static string WritableByOthers(string sid) => L($"{sid} can write in it, so it is not trusted to hold a program that runs elevated.", $"{sid} pode escrever nele, então não é confiável para guardar um programa que roda como administrador.");
    public static string ToolOwnerProblem(string path, string? owner) => L($"{path} is owned by {owner ?? "an unknown account"}, not by SYSTEM, Administrators or TrustedInstaller. A standard user could have replaced it, and it would open with the toolbox's administrator rights.", $"{path} pertence a {owner ?? "uma conta desconhecida"}, não a SYSTEM, Administradores ou TrustedInstaller. Um usuário padrão poderia tê-lo substituído, e ele abriria com os direitos de administrador do Toolbox.");
    public static string LinkUnknown(string path, string message) => L($"Couldn't check whether {path} is a link, so it isn't used: {message}", $"Não foi possível conferir se {path} é um link, então ele não é usado: {message}");
    public static string LogFileIsLink(string path) => L($"{path} is a link; the log isn't written through links.", $"{path} é um link; o log não é escrito através de links.");
    public static string FolderIsLink(string path) => L($"{path} is a link to another folder; for safety KOS doesn't save or load anything there.", $"{path} é um link para outra pasta; por segurança o KOS não salva nem carrega nada lá.");
    public static string ToolOwnerUnknown(string path, string message) => L($"Couldn't check who owns {path}: {message}", $"Não foi possível conferir o dono de {path}: {message}");

    // ---------- Tools › Get tools ----------
    public static string TabGetTools => L("Get tools", "Obter ferramentas");
    public static string GetToolsIntro => L("KOS doesn't ship these programs. A pinned one is downloaded from its vendor and checked (SHA-256, and the vendor's signature when the program is signed) before it goes into the tools folder; for the others, the button opens the official page and you download it yourself.", "O KOS não traz estes programas. Um fixado é baixado do fabricante e conferido (SHA-256, e a assinatura do fabricante quando o programa é assinado) antes de ir para a pasta de ferramentas; para os outros, o botão abre a página oficial e você mesmo baixa.");
    public static string ToolDownload => L("Download", "Baixar");
    public static string ToolOfficialPage => L("Official page", "Página oficial");
    public static string ToolRemove => L("Remove", "Remover");
    public static string ToolNotOurs(string name, string folder) => L($"{name}: {folder} wasn't downloaded by KOS Toolbox, so it is left as it is.", $"{name}: {folder} não foi baixado pelo KOS Toolbox, então fica como está.");
    public static string ToolRemoved(string name) => L($"{name} was removed.", $"{name} foi removido.");
    public static string ToolInUse(string name) => L($"{name} couldn't be removed: close it and click Remove again.", $"Não foi possível remover {name}: feche o programa e clique em Remover de novo.");
    public static string ToolNotSigned => L("Not signed by its developer", "Sem assinatura do desenvolvedor");
    public static string ToolInstallerFailed(string name, int exitCode) => L($"{name}'s setup ended (exit code {exitCode}) without installing it.", $"O instalador de {name} terminou (código de saída {exitCode}) sem instalar.");
    public static string ToolInstalledBadge => L("In the tools folder", "Na pasta de ferramentas");
    public static string ActionsCount(int n) => n == 1 ? L("1 action", "1 ação") : L($"{n} actions", $"{n} ações");
    public static string RestartsNow => L("Restarts right away", "Reinicia na hora");
    public static string NeedsRestartTag => L("Needs a restart", "Precisa reiniciar");
    public static string ToolLinkOnly(string name) => L($"{name} isn't pinned by KOS: get it from its official page.", $"{name} não é fixado pelo KOS: baixe-o pela página oficial.");
    public static string ToolAlreadyThere(string name, string folder) => L($"{name} is already in {folder}. Delete that folder first to download it again.", $"{name} já está em {folder}. Exclua essa pasta primeiro para baixá-lo de novo.");
    public static string ToolProgramMissing(string name, string exe) => L($"{name}: the download doesn't contain {exe}; nothing was installed.", $"{name}: o download não contém {exe}; nada foi instalado.");
    public static string ToolWrongSigner(string name, string publisher, string? signer) => L($"{name}: {(signer is null ? "the program isn't signed" : $"the program is signed by {signer}")}, not {publisher}; nothing was installed.", $"{name}: {(signer is null ? "o programa não é assinado" : $"o programa é assinado por {signer}")}, não por {publisher}; nada foi instalado.");
    public static string ToolDownloaded(string name) => L($"{name} is in the tools folder.", $"{name} está na pasta de ferramentas.");

    // ---------- fixes ----------
    public static string CommandFailed(string command, int code, string output) => L($"{command} failed (exit code {code}): {output}", $"{command} falhou (código de saída {code}): {output}");
    public static string RestartingToFirmware => L("Restarting into the UEFI firmware settings.", "Reiniciando nas configurações do firmware UEFI.");
    public static string NetworkResetDone(int values) => L($"Network reset: {values} adapter power and wake overrides removed, Winsock and TCP/IP reset, DNS and ARP caches flushed. Restart to finish.", $"Rede redefinida: {values} ajustes de energia e despertar de adaptadores removidos, Winsock e TCP/IP redefinidos, caches de DNS e ARP limpos. Reinicie para terminar.");
    public static string TimeSynced(string servers) => L($"Windows Time registered again and synced with {servers}.", $"Horário do Windows registrado de novo e sincronizado com {servers}.");
    public static string TimeServiceFixedNoSync(string servers) => L($"Windows Time registered again with {servers}, but the sync didn't answer yet. Check the internet connection; Windows retries on its own.", $"Horário do Windows registrado de novo com {servers}, mas a sincronização ainda não respondeu. Confira a conexão com a internet; o Windows tenta de novo sozinho.");
    public static string BootExecuteAlreadyThere => L("BootExecute is already there, so partition tools can schedule their restart job: nothing changed.", "O BootExecute já está lá, então as ferramentas de partição podem agendar a tarefa delas no reinício: nada mudou.");
    public static string BootExecuteFixed => L("BootExecute is back (empty, so Windows still skips its disk check at boot). Partition tools such as MiniTool Partition Wizard can schedule their restart job again.", "O BootExecute voltou (vazio, então o Windows continua pulando a verificação de disco no boot). Ferramentas de partição como o MiniTool Partition Wizard podem agendar a tarefa delas no reinício de novo.");
    public static string BootExecuteNotWritten => L("BootExecute couldn't be written: reading it back didn't give an empty multi-string.", "Não foi possível gravar o BootExecute: a releitura não deu um multi-string vazio.");
    public static string SecConfigMissing => L("SecConfig.efi isn't in System32, so the UEFI lock can't be cleared on this installation.", "O SecConfig.efi não está no System32, então o bloqueio UEFI não pode ser removido nesta instalação.");
    public static string VbsNotLocked => L("VBS isn't kept on by a UEFI lock: either it's off, or the registry still turns it on. Turn VBS off and restart first; use this only if it still runs after that.", "O VBS não é mantido ligado por um bloqueio UEFI: ou ele está desligado, ou o registro ainda o liga. Desligue o VBS e reinicie primeiro; use isto só se ele ainda rodar depois disso.");
    public static string NoFreeDriveLetter => L("No free drive letter to mount the EFI partition.", "Nenhuma letra de unidade livre para montar a partição EFI.");
    public static string VbsUnlockScheduled => L("Scheduled for the next restart: confirm at boot when SecConfig asks (press the key it shows), and the VBS UEFI lock is cleared.", "Agendado para o próximo reinício: confirme no boot quando o SecConfig pedir (pressione a tecla que ele mostra), e o bloqueio UEFI do VBS é removido.");
}
