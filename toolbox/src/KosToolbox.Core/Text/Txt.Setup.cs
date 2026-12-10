namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PageInstall => L("Install", "Instalar");
    public static string PageInstallSubtitle => L("Download and install browsers, launchers, tools and peripheral software from the official sources.", "Baixe e instale navegadores, launchers, ferramentas e software de periféricos das fontes oficiais.");
    public static string TabSetupApps => L("Apps", "Aplicativos");
    public static string TabSetupDownloads => "Downloads";
    public static string TabSetupUpdates => L("Updates", "Atualizações");
    public static string TabSetupStore => "Microsoft Store";
    public static string SetupInstall => L("Install", "Instalar");
    public static string SetupOpenStore => L("Install", "Instalar");
    public static string SetupInstallSelected => L("Install selected", "Instalar selecionados");
    public static string SetupClearSelection => L("Clear selection", "Limpar seleção");
    public static string SetupRun => L("Run", "Executar");
    public static string SetupRetry => L("Retry", "Tentar de novo");
    public static string SetupRemove => L("Remove", "Remover");
    public static string SetupClearFinished => L("Clear finished", "Limpar concluídos");
    public static string SetupNotInstalled => L("Not installed", "Não instalado");
    public static string SetupPortable => L("Portable (no installer)", "Portátil (sem instalador)");
    public static string SetupStoreOnly => L("Microsoft Store app (installs through Install › Microsoft Store)", "App da Microsoft Store (instala por Instalar › Microsoft Store)");
    public static string SetupSelect => L("Select", "Selecionar");
    public static string SetupChooseTitle(string name) => L($"Install {name}", $"Instalar {name}");
    public static string SetupSelectedVariants(string list) => L($"Selected: {list}", $"Selecionados: {list}");
    public static string SetupInstalled(string? version) => string.IsNullOrWhiteSpace(version) ? L("Installed", "Instalado") : L($"Installed · {version}", $"Instalado · {version}");
    public static string SetupAppsSelected(int n) => n == 1 ? L("1 app selected", "1 aplicativo selecionado") : L($"{n} apps selected", $"{n} aplicativos selecionados");
    public static string SetupUpdatesSelected(int n) => n == 1 ? L("1 update selected", "1 atualização selecionada") : L($"{n} updates selected", $"{n} atualizações selecionadas");
    public static string SetupSignatureNote => L("An installer opens only with a valid signature; one its developer doesn't sign waits for your click on Run.", "Um instalador só abre com assinatura válida; o que o desenvolvedor não assina espera o seu clique em Executar.");
    public static string SetupActiveCount(int n) => n == 0 ? "" : n == 1 ? L("1 in progress", "1 em andamento") : L($"{n} in progress", $"{n} em andamento");
    public static string SetupNoDownloads => L("Nothing downloaded yet. Pick apps in the Apps tab.", "Nada baixado ainda. Escolha aplicativos na aba Aplicativos.");
    public static string SetupFolder(string folder, string portable) => L($"Installers are downloaded to {folder} and deleted after installing; portable programs go to {portable}.", $"Os instaladores são baixados em {folder} e excluídos depois de instalar; programas portáteis vão para {portable}.");
    public static string SetupPortableDownloaded(string file) => L($"Downloaded · {file}", $"Baixado · {file}");
    public static string SetupAria2(string? path) => path is null
        ? L(@"Built-in downloader. To download with aria2 (8 connections), put aria2c.exe in C:\ProgramData\TheKOS\tools.", @"Downloader embutido. Para baixar com o aria2 (8 conexões), coloque o aria2c.exe em C:\ProgramData\TheKOS\tools.")
        : L($"Downloading with aria2: {path}", $"Baixando com o aria2: {path}");

    // ---------- states of a download ----------
    public static string SetupQueued => L("Waiting for a free download slot…", "Esperando uma vaga de download…");
    public static string SetupResolving => L("Finding the latest version…", "Procurando a versão mais recente…");
    public static string SetupDownloading => L("Downloading…", "Baixando…");
    public static string SetupVerifying => L("Checking the signature…", "Verificando a assinatura…");
    public static string SetupWaitingInstaller => L("Waiting for the previous installer to close…", "Esperando o instalador anterior fechar…");
    public static string SetupInstalling => L("Installer open…", "Instalador aberto…");
    public static string SetupOpened => L("Opened", "Aberto");
    public static string SetupInstalledDone => L("Installed. The installer was deleted.", "Instalado. O instalador foi excluído.");
    public static string SetupInstallerClosed => L("Installer closed", "Instalador fechado");
    public static string SetupCancelled => L("Cancelled", "Cancelado");
    public static string SetupInstallerCancelled => L("The installer was cancelled at the administrator prompt.", "O instalador foi cancelado na confirmação de administrador.");
    public static string SetupInstallerExit(int code) => L($"Installer closed with code {code}", $"Instalador fechado com o código {code}");
    public static string SetupFailed(string message) => L($"Failed: {message}", $"Falhou: {message}");
    public static string SetupSignedBy(string signer) => L($"Signed by {signer}", $"Assinado por {signer}");
    public static string SetupUnsigned => L("Not signed, or the signature doesn't match. It wasn't opened.", "Sem assinatura, ou a assinatura não confere. Não foi aberto.");
    public static string SetupUnsignedByDeveloper => L("Downloaded. The developer doesn't sign this installer, so it doesn't open by itself: click Run.", "Baixado. O desenvolvedor não assina este instalador, então ele não abre sozinho: clique em Executar.");
    public static string SetupInstalledKept(string error) => L($"Installed. The installer couldn't be deleted ({error}); Remove deletes it.", $"Instalado. Não foi possível excluir o instalador ({error}); Remover o exclui.");
    public static string SetupDeleteFailed(string list) => L($"Couldn't delete (probably still in use):\n{list}", $"Não foi possível excluir (provavelmente ainda em uso):\n{list}");
    // ---------- Chocolatey ----------
    public static string ChocoInstalling => L("Installing Chocolatey (first time only)…", "Instalando o Chocolatey (só na primeira vez)…");
    public static string ChocoNotStarted => L("Chocolatey couldn't be started.", "Não foi possível iniciar o Chocolatey.");
    public static string ChocoDoneNotDetected => L("Chocolatey finished, but the program isn't in Programs and Features yet.", "O Chocolatey terminou, mas o programa ainda não está em Programas e Recursos.");
    public static string ChocoInstallingPackage(string id) => L($"Installing with Chocolatey ({id})…", $"Instalando com o Chocolatey ({id})…");
    public static string ChocoFailed(int code) => L($"Chocolatey failed (exit code {code}). Details are in the log.", $"O Chocolatey falhou (código de saída {code}). Os detalhes estão no log.");
    public static string ChocoUnsigned(string? signer) => signer is null
        ? L("The Chocolatey installer isn't signed, so it wasn't run.", "O instalador do Chocolatey não é assinado, então não foi executado.")
        : L($"The Chocolatey installer is signed by {signer}, not by Chocolatey, so it wasn't run.", $"O instalador do Chocolatey é assinado por {signer}, não pelo Chocolatey, então não foi executado.");
    public static string ChocoNotInstalled(int? code) => L($"Chocolatey isn't installed after its installer closed (code {code?.ToString() ?? "none"}).", $"O Chocolatey não está instalado depois que o instalador dele fechou (código {code?.ToString() ?? "nenhum"}).");
    // ---------- the download manifest (manifests/downloads.json): what is not pinned is not offered ----------
    public static string DownloadNotPinned(string name) => L($"{name} isn't available: KOS has not pinned this download (the download manifest has no link, SHA-256 and publisher for it), so it can't be checked; a program whose installer has no signature to check can't be pinned at all. See docs/network.md.", $"{name} não está disponível: o KOS não fixou este download (o manifesto de downloads não tem link, SHA-256 e editor para ele), então ele não pode ser verificado; um programa cujo instalador não tem assinatura para verificar não pode ser fixado de jeito nenhum. Veja docs/network.md.");
    public static string DownloadNotHttps(string name) => L($"{name} isn't available: its link in the download manifest isn't https.", $"{name} não está disponível: o link dele no manifesto de downloads não é https.");
    public static string DownloadMovingLink(string name) => L($"{name} isn't available: its link in the download manifest moves (a branch, latest or nightly), so no fixed file can be pinned.", $"{name} não está disponível: o link dele no manifesto de downloads muda (um branch, latest ou nightly), então não há um arquivo fixo para fixar.");
    public static string DownloadBadHash(string name) => L($"{name} isn't available: its SHA-256 in the download manifest isn't 64 hexadecimal digits.", $"{name} não está disponível: o SHA-256 dele no manifesto de downloads não tem 64 dígitos hexadecimais.");
    public static string DownloadNotInManifest(string id) => L($"{id} isn't in the download manifest, so it isn't downloaded.", $"{id} não está no manifesto de downloads, então não é baixado.");
    public static string DownloadHashMismatch(string name, string expected, string actual) => L($"{name}: the downloaded file does not match the SHA-256 KOS pinned (expected {expected}, got {actual}). It was deleted and nothing was run.", $"{name}: o arquivo baixado não confere com o SHA-256 que o KOS fixou (esperado {expected}, obtido {actual}). Ele foi excluído e nada foi executado.");
    public static string DownloadSizeMismatch(string name, long expected, long actual) => L($"{name}: the downloaded file is {actual:N0} bytes, not the {expected:N0} KOS pinned. It was deleted and nothing was run.", $"{name}: o arquivo baixado tem {actual:N0} bytes, não os {expected:N0} que o KOS fixou. Ele foi excluído e nada foi executado.");
    public static string DownloadWrongPublisher(string name, string expected, string? actual) => L($"{name}: the file is signed by {actual ?? "nobody"}, not by {expected}. Nothing was run.", $"{name}: o arquivo é assinado por {actual ?? "ninguém"}, não por {expected}. Nada foi executado.");
    // ---------- KOS updates (the signed release manifest) ----------
    public static string UpdateNotInstalledBySetup => L("This KOS wasn't installed by KOS Setup, so there is no release to compare with.", "Este KOS não foi instalado pelo KOS Setup, então não há versão para comparar.");
    public static string UpdateSourceNotHttps => L("The update source isn't https.", "A origem da atualização não é https.");
    public static string UpdateCouldNotRead(string why) => L($"The KOS release couldn't be read: {why}", $"Não foi possível ler a versão do KOS: {why}");
    public static string UpdateExpired(string date) => L($"its signed manifest expired on {date}: a newer one should be published, or this PC's date is wrong", $"o manifesto assinado dela expirou em {date}: um mais novo deveria ser publicado, ou a data deste PC está errada");
    public static string UpdateRejected(string why) => L($"The KOS release was refused ({why}). Nothing was used from it.", $"A versão do KOS foi recusada ({why}). Nada dela foi usado.");
    public static string UpdateAvailable(string version, string installed) => L($"KOS {version} is available (installed: {installed}).", $"KOS {version} disponível (instalado: {installed}).");
    public static string UpdateUpToDate(string installed) => L($"KOS is up to date ({installed}).", $"O KOS está atualizado ({installed}).");
    public static string UpdateVersionChanged(string shown, string now) => L($"The release changed from {shown} to {now} since it was shown: check again.", $"A versão mudou de {shown} para {now} desde que foi mostrada: verifique de novo.");
    public static string UpdateAskTitle => L("Check for KOS updates?", "Verificar atualizações do KOS?");
    public static string UpdateAskText => L("KOS can look for a newer release when you open the Toolbox. It downloads only a small signed manifest from github.com/vzsxytsxs/KOS (GitHub sees your address, as for any download); nothing is sent about your PC, and nothing is installed without your click. You can change this in Settings.", "O KOS pode procurar uma versão mais nova quando o Toolbox abre. Ele baixa só um pequeno manifesto assinado de github.com/vzsxytsxs/KOS (o GitHub vê o seu endereço, como em qualquer download); nada é enviado sobre o seu PC, e nada é instalado sem o seu clique. Dá para mudar isso em Configurações.");
    public static string UpdateTurnOn => L("Turn on", "Ligar");
    public static string UpdateNotNow => L("Not now", "Agora não");
    public static string UpdateChecking => L("Checking for a KOS update…", "Procurando uma atualização do KOS…");
    public static string UpdateOpening => L("Opening KOS Setup…", "Abrindo o KOS Setup…");
    public static string UpdateSetupOpened => L("KOS Setup is open: finish the update there. KOS apps are closed by it.", "O KOS Setup está aberto: termine a atualização lá. Ele fecha os apps do KOS.");
    public static string UpdateHomeTitle => L("KOS update", "Atualização do KOS");
    public static string UpdateWhatsNew => L("What's new", "Novidades");
    public static string UpdateInstallButton => L("Update", "Atualizar");
    public static string UpdateCheckAgain => L("Check again", "Verificar de novo");
    public static string UpdateNote => L("Updating asks for administrator rights and opens KOS Setup, which shows what it will install and waits for you to click Install.", "Atualizar pede direitos de administrador e abre o KOS Setup, que mostra o que vai instalar e espera você clicar em Instalar.");
    public static string PrefUpdates => L("Check for KOS updates", "Verificar atualizações do KOS");
    public static string PrefUpdatesDetail => L("Looks for a newer KOS release when the Toolbox opens, at most twice a day: only a small signed manifest is downloaded from github.com/vzsxytsxs/KOS. Nothing is installed without your click. Off until you turn it on.", "Procura uma versão mais nova do KOS quando o Toolbox abre, no máximo duas vezes por dia: só um pequeno manifesto assinado é baixado de github.com/vzsxytsxs/KOS. Nada é instalado sem o seu clique. Desligado até você ligar.");
    public static string UpdateCheckNow => L("Check now", "Verificar agora");
    public static string ChocoCommunityPackages => L("Installs through Chocolatey, whose community packages KOS cannot verify (no pinned hash and publisher), so it isn't offered. See docs/network.md.", "Instala pelo Chocolatey, cujos pacotes da comunidade o KOS não consegue verificar (sem hash e editor fixados), então não é oferecido. Veja docs/network.md.");
    public static string SetupVersionsUnavailable => L("None of its versions can be downloaded: KOS has not pinned them yet. See docs/network.md.", "Nenhuma das versões dele pode ser baixada: o KOS ainda não as fixou. Veja docs/network.md.");
    public static string SetupProgress(long received, long? total, double speed, bool aria2) =>
        (total is > 0 ? L($"{Size(received)} of {Size(total.Value)}", $"{Size(received)} de {Size(total.Value)}") : Size(received)) + (speed > 0 ? $" · {Size((long)speed)}/s" : "") + (aria2 ? " · aria2" : "");
}
