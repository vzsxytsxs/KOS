namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- winget (Install page: search and the cards with a winget id) ----------
    public static string WingetAppxOff => L("winget can't run: the App installs and licenses services are off (Services, or Settings › Microsoft Store). Turn them on and search again.", "O winget não pode rodar: os serviços de instalação e licença de aplicativos estão desligados (Serviços, ou Configurações › Microsoft Store). Ligue-os e pesquise de novo.");
    public static string WingetMissing => L("winget (Microsoft's App Installer) isn't installed for this account. Install App Installer from the Microsoft Store, then search again.", "O winget (Instalador de Aplicativo da Microsoft) não está instalado para esta conta. Instale o Instalador de Aplicativo pela Microsoft Store e pesquise de novo.");
    public static string WingetWrongPlace(string path) => L($"winget was found at {path}, outside the protected WindowsApps folder, so it isn't used.", $"O winget foi encontrado em {path}, fora da pasta protegida WindowsApps, então não é usado.");
    public static string WingetWrongSigner(string path, string? signer) => L($"{path} is {(signer is null ? "not signed" : $"signed by {signer}")}, not by Microsoft, so it isn't used.", $"{path} {(signer is null ? "não é assinado" : $"é assinado por {signer}")}, não pela Microsoft, então não é usado.");
    public static string WingetBadQuery => L("Type 2 to 64 letters, digits or spaces (+ . _ - also work).", "Digite de 2 a 64 letras, números ou espaços (+ . _ - também valem).");
    public static string WingetUnreadable => L("winget's answer couldn't be read (only English and Portuguese are read). Details are in the log.", "Não foi possível ler a resposta do winget (só inglês e português são lidos). Os detalhes estão no log.");
    public static string WingetTimedOut => L("winget didn't answer in time. Try again.", "O winget não respondeu a tempo. Tente de novo.");
    public static string WingetNoNetwork => L("winget couldn't reach cdn.winget.microsoft.com: check the connection, and allow winget (App Installer) in the KOS Firewall if it blocks it.", "O winget não conseguiu acessar cdn.winget.microsoft.com: confira a conexão e libere o winget (Instalador de Aplicativo) no Firewall do KOS se ele o bloqueia.");
    public static string WingetNotFound => L("The winget repository has no package with this id.", "O repositório do winget não tem um pacote com este id.");
    public static string WingetFailed(int code) => L($"winget failed (code 0x{code:X8}). Details are in the log.", $"O winget falhou (código 0x{code:X8}). Os detalhes estão no log.");
    public static string WingetSettingsNotKept(string path) => L($"winget's settings ({path}) don't keep telemetry off and the WinINet downloader, so nothing was installed.", $"As configurações do winget ({path}) não mantêm a telemetria desligada e o download pelo WinINet, então nada foi instalado.");
    public static string WingetSettingsUnreadable(string path, string message) => L($"winget's settings ({path}) couldn't be read or written ({message}), so nothing was installed.", $"Não foi possível ler ou gravar as configurações do winget ({path}) ({message}), então nada foi instalado.");
    public static string WingetInstallRootSet(string name) => L($"winget's settings set an install folder ({name}), so nothing was installed: KOS installs only where the package itself says. Remove it from winget's settings.json.", $"As configurações do winget definem uma pasta de instalação ({name}), então nada foi instalado: o KOS instala só onde o próprio pacote indica. Remova-a do settings.json do winget.");
    public static string WingetSettingsElsewhere(string file, string path) => L($"winget reads its settings from {file}, not {path}, which KOS checked, so nothing was installed.", $"O winget lê as configurações de {file}, não de {path}, que o KOS verificou, então nada foi instalado.");
    public static string WingetAdminSettingOn(string names) => L($"winget has an administrator setting on that skips a check ({names}), so KOS doesn't install through it. Turn it off with \"winget settings --disable\".", $"O winget tem uma configuração de administrador ligada que pula uma verificação ({names}), então o KOS não instala por ele. Desligue-a com \"winget settings --disable\".");
    public static string TabSetupWinget => L("More programs", "Mais programas");
    public static string WingetIntro => L("Searches the winget repository (Microsoft) for programs that aren't in the KOS list. A search reads winget's own index on this PC; Details and Install ask cdn.winget.microsoft.com, and the installer comes from the developer's site. Nothing installs without your click, and nothing updates by itself.", "Pesquisa no repositório do winget (Microsoft) programas que não estão na lista do KOS. Uma pesquisa lê o índice do próprio winget neste PC; Detalhes e Instalar consultam cdn.winget.microsoft.com, e o instalador vem do site do desenvolvedor. Nada é instalado sem o seu clique, e nada se atualiza sozinho.");
    public static string WingetQueryName => L("Program to search for", "Programa a pesquisar");
    public static string WingetSearch => L("Search", "Pesquisar");
    public static string WingetSearching => L("Searching…", "Pesquisando…");
    public static string WingetNoResults => L("Nothing found in the winget repository.", "Nada encontrado no repositório do winget.");
    public static string WingetResults(int n) => n == 1 ? L("1 program found.", "1 programa encontrado.") : L($"{n} programs found.", $"{n} programas encontrados.");
    public static string WingetNotChecked => L("From the winget repository (Microsoft), not checked by KOS", "Do repositório do winget (Microsoft), não verificado pelo KOS");
    public static string WingetDetails => L("Details", "Detalhes");
    public static string WingetLicense => L("License", "Licença");
    public static string WingetPackagePage => L("Package page", "Página do pacote");
    public static string WingetDetailsLine(string publisher, string version, string license) => L($"{publisher} · {version} · {license}", $"{publisher} · {version} · {license}");
    public static string WingetInList(string name) => L($"In the KOS list as {name}", $"Na lista do KOS como {name}");
    public static string WingetShowInList => L("Show in the list", "Mostrar na lista");
    public static string WingetInstalling(string id) => L($"Installing through winget ({id})…", $"Instalando pelo winget ({id})…");
    public static string WingetNotDetected => L("winget lists it, but it isn't in Programs and Features yet.", "O winget o lista, mas ele ainda não está em Programas e Recursos.");
    public static string WingetSourceChanged => L("winget's \"winget\" source doesn't point to Microsoft's repository (cdn.winget.microsoft.com), so nothing was installed. \"winget source reset --force\" puts it back.", "A origem \"winget\" do winget não aponta para o repositório da Microsoft (cdn.winget.microsoft.com), então nada foi instalado. \"winget source reset --force\" a restaura.");
}
