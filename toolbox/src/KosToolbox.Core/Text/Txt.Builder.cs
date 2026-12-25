namespace KosToolbox.Core.Text;

// KOS Builder (builder\): the app that builds the KOS ISO by running the image engine (image\building).
public static partial class Txt
{
    public static string AppBuilder => "KOS Builder";
    public static string PageBuilder => "Builder";
    public static string PageBuilderSubtitle => L("Builds the KOS ISO from a Windows ISO folder: checks first, then the build.", "Cria a ISO do KOS a partir de uma pasta de ISO do Windows: primeiro as verificações, depois a criação.");

    // Paths
    public static string BuilderIsoDir => L("Base ISO folder", "Pasta da ISO base");
    public static string BuilderIsoDirTip => L("The folder with the extracted Windows ISO (sources\\install.wim, sources\\boot.wim).", "A pasta com a ISO do Windows extraída (sources\\install.wim, sources\\boot.wim).");
    public static string BuilderMountDir => L("Mount folder", "Pasta de montagem");
    public static string BuilderMountDirTip => L("Where install.wim is mounted while the build runs (about 25 GB).", "Onde o install.wim fica montado durante a criação (cerca de 25 GB).");
    public static string BuilderOutIso => L("ISO to create", "ISO a criar");
    public static string BuilderOutIsoTip => L("The KOS ISO the build writes.", "A ISO do KOS que a criação grava.");

    // Preflight
    public static string BuilderPreflight => L("Checks", "Verificações");
    public static string BuilderRunPreflight => L("Check", "Verificar");
    public static string BuilderChecksLine(int passed, int toLook, int skipped) =>
        L($"{passed} passed, {toLook} to look at", $"{passed} passaram, {toLook} para olhar") + (skipped > 0 ? L($", {skipped} skipped", $", {skipped} puladas") : "");
    public static string BuilderShowAll => L("Show all", "Mostrar todas");
    public static string BuilderShowLess => L("Only what needs a look", "Só o que pede atenção");
    public static string BuilderChange => L("Change", "Alterar");
    public static string BuilderRunPreflightTip => L("Reads the PC and the base folder; changes nothing.", "Lê o PC e a pasta base; não muda nada.");
    public static string BuilderPreflightRunning => L("Checking…", "Verificando…");
    public static string BuilderCheckAgain => L("These checks were for before the build: check again before another one.", "Estas verificações valiam para antes da criação: verifique de novo antes de outra.");
    public static string BuilderPreflightOk => L("Everything a build needs is here.", "Tudo o que uma criação precisa está aqui.");
    public static string BuilderPreflightFailed => L("A build can't start until the failed checks are fixed.", "Uma criação só começa quando as verificações que falharam forem corrigidas.");
    public static string BuilderPreflightTimedOut => L("The checks did not finish in 10 minutes.", "As verificações não terminaram em 10 minutos.");
    public static string BuilderNoEngine => L("The image engine (image\\building with build.ps1 and preflight.ps1) was not found. KOS Builder builds from a KOS checkout: run the KosBuilder.exe published in its builder folder.", "O motor da imagem (image\\building com build.ps1 e preflight.ps1) não foi encontrado. O KOS Builder cria a partir de um checkout do KOS: execute o KosBuilder.exe publicado na pasta builder dele.");
    public static string BuilderCheckAdmin => L("Administrator", "Administrador");
    public static string BuilderCheckDism => "DISM";
    public static string BuilderCheckOscdimg => "oscdimg (Windows ADK)";
    public static string BuilderCheckBase => L("Base ISO folder", "Pasta da ISO base");
    public static string BuilderCheckMount => L("Mount folder free", "Pasta de montagem livre");
    public static string BuilderCheckBoot2023 => L("2023 boot files in boot.wim", "Arquivos de boot de 2023 no boot.wim");
    public static string BuilderCheckImage => L("Windows image", "Imagem do Windows");
    public static string BuilderCheckWindows => L("Verified Windows build", "Build do Windows verificada");
    public static string BuilderCheckPreflight => L("Checks", "Verificações");
    public static string BuilderCheckPaths => L("Folders", "Pastas");
    public static string BuilderCheckApps => L("KOS apps published", "Apps do KOS publicados");

    public static string BuilderPathEmpty(string label) => L($"{label} is empty.", $"{label} está em branco.");
    public static string BuilderPathInvalid(string label, string value) => L($"{label} must be a full path without \" * ? or control characters: {value}", $"{label} precisa ser um caminho completo sem \" * ? ou caracteres de controle: {value}");
    public static string BuilderPathNotIso(string value) => L($"The ISO to create must end in .iso: {value}", $"A ISO a criar precisa terminar em .iso: {value}");

    // Build
    public static string BuilderBuild => L("Build", "Criar");
    public static string BuilderStartTest => L("Build", "Criar");
    public static string BuilderStartTestTip => L("Mounts install.wim, runs every step and the chosen extras, and writes the ISO.", "Monta o install.wim, executa todas as etapas e os extras escolhidos, e grava a ISO.");
    public static string BuilderResume => L("Resume", "Retomar");
    public static string BuilderResumeTip => L("Goes on with the build that stopped, from the stage that didn't finish.", "Continua a criação que parou, a partir da etapa que não terminou.");
    public static string BuilderBuildIdle => L("Run the checks first: the build starts only when none failed.", "Rode as verificações primeiro: a criação só começa quando nenhuma falhou.");
    public static string BuilderBuildRunning => L("Building…", "Criando…");
    public static string BuilderBuildDone => L("The ISO is written.", "A ISO foi gravada.");
    public static string BuilderBuildTimedOut => L("KOS Builder: the build did not finish in 8 hours and was stopped.", "KOS Builder: a criação não terminou em 8 horas e foi interrompida.");

    // Build options (item 4)
    public static string BuilderOptions => L("Options", "Opções");
    public static string BuilderOptionProfile => L("Security profile", "Perfil de segurança");
    public static string BuilderOptionAntiCheat => L("Anticheat compatibility", "Compatibilidade com anticheat");
    public static string BuilderProfileAsk => L("Ask at the first sign-in", "Perguntar no primeiro login");
    public static string BuilderProfileBasic => L("Basic", "Básico");
    public static string BuilderProfileAdvanced => L("Advanced", "Avançado");
    public static string BuilderAntiCheatDefault => L("The profile's default", "O padrão do perfil");
    public static string BuilderAntiCheatOn => L("Always on", "Sempre ligado");
    public static string BuilderAntiCheatOff => L("Off", "Desligado");
    public static string BuilderOptionProfileTip => L("Written into the image: the first sign-in uses it instead of asking. Basic keeps DEP, the mitigations and the firewall rules on; Advanced turns them off. UAC is off in both (docs/security-profiles.md).", "Gravado na imagem: o primeiro login usa ele em vez de perguntar. Básico mantém a DEP, as mitigações e as regras do firewall ligadas; Avançado as desliga. O UAC fica desligado nos dois (docs/security-profiles.md).");
    public static string BuilderOptionAntiCheatTip => L("Written into the image (AntiCheatCompat): on skips what anticheats may refuse in every game; the default follows the profile (Basic automatic, per game; Advanced off).", "Gravado na imagem (AntiCheatCompat): ligado pula o que os anticheats podem recusar em todos os jogos; o padrão segue o perfil (Básico automático, por jogo; Avançado desligado).");
    public static string BuilderOptionUtilman => L("Utilman at the sign-in screen", "Utilman na tela de entrada");
    public static string BuilderUtilmanOff => L("Normal (Ease of access)", "Normal (Acessibilidade)");
    public static string BuilderUtilmanOn => L("cmd (High risk)", "cmd (Alto risco)");
    public static string BuilderOptionUtilmanTip => L("cmd replaces the accessibility button at the sign-in screen: whoever sits at the PC gets a SYSTEM prompt without signing in. The Toolbox can turn it back.", "O cmd substitui o botão de acessibilidade na tela de entrada: quem estiver no PC ganha um prompt SYSTEM sem fazer login. O Toolbox pode desfazer.");
    public static string BuilderExtras => "Extras";
    public static string BuilderExtraEsd => L("install.esd instead of install.wim: a much smaller ISO (about an hour more; DISM can't mount install.esd to edit it again).", "install.esd em vez de install.wim: uma ISO bem menor (cerca de uma hora a mais; o DISM não consegue montar o install.esd para editá-lo de novo).");
    public static string BuilderUtilmanRisk => L("Utilman at the sign-in screen becomes cmd: anyone who can reach this PC's sign-in screen gets a SYSTEM command prompt without a password, " +
        "until it is turned back in the Toolbox.", "O Utilman na tela de entrada vira cmd: qualquer pessoa que chegue à tela de entrada deste PC ganha um prompt de comando SYSTEM sem senha, " +
        "até que isso seja desfeito no Toolbox.");
    public static string BuilderBuildAnyway => L("Build anyway", "Criar mesmo assim");
    public static string BuilderNotConfirmed => L("Not started: the High-risk option wasn't confirmed.", "Não iniciada: a opção de alto risco não foi confirmada.");

    public static string BuilderBuildFailed(int code) => L($"The build stopped (exit code {code}). Its log is below; fix the cause and resume it.", $"A criação parou (código de saída {code}). O log dela está abaixo; corrija a causa e retome.");
    public static string BuilderBuildCouldNotStart(string why) => L($"The build could not start: {why}", $"A criação não pôde começar: {why}");

    // A base folder from an ISO file
    public static string BuilderFromIso => L("Windows ISO", "ISO do Windows");
    public static string BuilderIsoFile => L("ISO file", "Arquivo ISO");
    public static string BuilderIsoFileTip => L("An official Windows 11 ISO (x64, Pro edition inside).", "Uma ISO oficial do Windows 11 (x64, com a edição Pro).");
    public static string BuilderBaseDestination => L("New base folder", "Nova pasta base");
    public static string BuilderBaseDestinationTip => L("A folder that doesn't exist yet: KOS Builder creates it admin-only, and an existing base is never overwritten.", "Uma pasta que ainda não existe: o KOS Builder a cria só para administradores, e uma base existente nunca é sobrescrita.");
    public static string BuilderPrepare => L("Extract", "Extrair");
    public static string BuilderPrepareTip => L("Copies the ISO into the new folder and computes its SHA-256; nothing else is changed.", "Copia a ISO para a nova pasta e calcula o SHA-256 dela; nada mais é alterado.");
    public static string BuilderPreparing => L("Extracting…", "Extraindo…");
    public static string BuilderPrepareTimedOut => L("Extracting the ISO did not finish in an hour.", "A extração da ISO não terminou em uma hora.");
    public static string BuilderPresetGap => L("A base made straight from Microsoft's ISO hasn't been through the image preset step yet (docs/building.md): " +
        "until KOS Builder does that step itself, a build from it is not the same image as KOS's.", "Uma base feita direto da ISO da Microsoft ainda não passou pela etapa de preset da imagem (docs/building.md): " +
        "até o KOS Builder fazer essa etapa sozinho, uma criação a partir dela não é a mesma imagem do KOS.");
    public static string BuilderNotAnIso(string path) => L($"Not an .iso file: {path}", $"Não é um arquivo .iso: {path}");
    public static string BuilderBaseExists(string path) => L($"{path} already exists: choose a new folder (KOS Builder creates it admin-only; a base that builds changed is never overwritten).", $"{path} já existe: escolha uma pasta nova (o KOS Builder a cria só para administradores; uma base que as criações alteraram nunca é sobrescrita).");
    public static string BuilderPrepared(string sha256, int files) => L($"Extracted {files} files. SHA-256 {sha256}: compare it with the one the download page lists for this file.", $"{files} arquivos extraídos. SHA-256 {sha256}: compare com o que a página de download mostra para este arquivo.");

    // Windows media from Microsoft's catalogs (decision 0010)
    public static string BuilderFromMicrosoft => L("Download from Microsoft", "Baixar da Microsoft");
    public static string BuilderFromMicrosoftTip => L("Microsoft's own catalog (the one the Media Creation Tool reads): the Pro ESD for the language, checked against its SHA-256, made into a base folder with DISM.", "O catálogo da própria Microsoft (o que a Ferramenta de Criação de Mídia lê): o ESD Pro do idioma, conferido pelo SHA-256 dele e transformado em pasta base com o DISM.");
    public static string BuilderReleaseLatest => L("Latest (Windows Update catalog)", "Mais recente (catálogo do Windows Update)");
    public static string BuilderRelease25H2 => L("25H2 (Download Center catalog)", "25H2 (catálogo do Centro de Download)");
    public static string BuilderLanguage => L("Language", "Idioma");
    public static string BuilderDownload => L("Download", "Baixar");
    public static string BuilderMediaReading => L("Reading Microsoft's catalog…", "Lendo o catálogo da Microsoft…");
    public static string BuilderMediaConverting => L("Making the base folder with DISM…", "Criando a pasta base com o DISM…");
    public static string BuilderMediaNoCatalog => L("Microsoft's answer has no products catalog.", "A resposta da Microsoft não tem catálogo de produtos.");
    public static string BuilderMediaNoHash => L("Microsoft's catalog link has no SHA-256.", "O link do catálogo da Microsoft não tem SHA-256.");
    public static string BuilderMediaTooBig => L("Microsoft's catalog answer is larger than expected; nothing was used.", "A resposta do catálogo da Microsoft é maior que o esperado; nada foi usado.");
    public static string BuilderMediaNotFound => L("The catalog lists no Pro x64 ESD with a SHA-256 for this language.", "O catálogo não lista nenhum ESD Pro x64 com SHA-256 para este idioma.");
    public static string BuilderMedia25H2Changed => L("Microsoft's 25H2 catalog isn't the file KOS Builder pinned (Microsoft changed it, or the answer came from elsewhere): nothing was used.", "O catálogo 25H2 da Microsoft não é o arquivo que o KOS Builder fixou (a Microsoft o mudou, ou a resposta veio de outro lugar): nada foi usado.");
    public static string BuilderResultNoHash => L("the result has no SHA-256", "o resultado não tem SHA-256");
    public static string BuilderResultNoFolder => L("the result names no folder", "o resultado não indica pasta");
    public static string BuilderMediaWrongSize(string file) => L($"{file} isn't the size in Microsoft's catalog; it was deleted.", $"{file} não tem o tamanho do catálogo da Microsoft; foi excluído.");
    public static string BuilderMediaDownloadingEsd(long received, long total) => L($"Downloading Windows: {received / 1073741824.0:0.0} of {total / 1073741824.0:0.0} GB", $"Baixando o Windows: {received / 1073741824.0:0.0} de {total / 1073741824.0:0.0} GB");
    public static string BuilderMediaBadHost(string host) => L($"A link points to {host}, not to Microsoft's download servers; nothing was downloaded from it.", $"Um link aponta para {host}, não para os servidores de download da Microsoft; nada foi baixado dele.");
    public static string BuilderMediaHashMismatch(string file) => L($"{file} doesn't match the SHA-256 in Microsoft's catalog; it was deleted.", $"{file} não confere com o SHA-256 do catálogo da Microsoft; foi excluído.");
    public static string BuilderMediaNotSigned(string file) => L($"{file} isn't signed by Microsoft; it wasn't used.", $"{file} não é assinado pela Microsoft; não foi usado.");
    public static string BuilderMediaFound(string file, string? build, long size) => $"{file} (build {build ?? "?"}, {size / 1073741824.0:0.0} GB)";
    public static string BuilderMediaDone(string build, string folder) => L($"Build {build} is ready in {folder}.", $"A build {build} está pronta em {folder}.");

    // Gates (decision 10): Pro only; en-US or pt-BR; a build or language outside the list asks for its build number typed.
    public static string BuilderCheckEdition => L("Edition", "Edição");
    public static string BuilderCheckLanguage => L("Language", "Idioma");
    public static string BuilderEditionPro => "Windows 11 Pro.";
    public static string BuilderConfirmTip => L("Type the build number exactly as shown to build it anyway.", "Digite o número da build exatamente como mostrado para criar mesmo assim.");
    public static string BuilderEditionNotPro(string edition) => L($"{edition}: KOS is built from the Pro edition only.", $"{edition}: o KOS é criado só a partir da edição Pro.");
    public static string BuilderLanguageNotSupported(string languages) => L($"{languages}: KOS is built and tested in en-US and pt-BR. Building it asks for a typed confirmation.", $"{languages}: o KOS é criado e testado em en-US e pt-BR. Criar com este idioma pede uma confirmação digitada.");
    public static string BuilderConfirmBuild(string build) => L($"Not verified: type {build} to build it anyway.", $"Não verificada: digite {build} para criar mesmo assim.");
    public static string BuilderConfirmLanguage(string build) => L($"Not in en-US or pt-BR: type {build} to build it anyway.", $"Não está em en-US nem pt-BR: digite {build} para criar mesmo assim.");

    public static string BuilderCheckSpace(string drive) => L($"Free space on {drive}", $"Espaço livre em {drive}");
    public static string BuilderPreflightNoResult(int exitCode, string output) => L($"The checks wrote no result (exit code {exitCode}). {output}", $"As verificações não gravaram resultado (código de saída {exitCode}). {output}").Trim();
    public static string BuilderPreflightUnreadable(string why) => L($"The checks' result could not be read: {why}", $"Não foi possível ler o resultado das verificações: {why}");
    public static string BuilderWindowsVerified(string build, string name, string date) => L($"{build}: {name}, verified {date}.", $"{build}: {name}, verificada em {date}.");
    public static string BuilderWindowsNotVerified(string build) => L($"{build} is not a build KOS was verified on: building it asks for a typed confirmation.", $"{build} não é uma build em que o KOS foi verificado: criar com ela pede uma confirmação digitada.");
}
