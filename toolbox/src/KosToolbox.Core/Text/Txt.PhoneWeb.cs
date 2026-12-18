namespace KosToolbox.Core.Text;

/// <summary>Texts for the Phone page's iPhone card: the web page, its profile and the read-back (docs/phone-api.md, Web page).</summary>
public static partial class Txt
{
    public static string PhoneWebTitle => L("iPhone (web page) · Beta", "iPhone (página web) · Beta");
    public static string PhoneWebBeta => L(
        "Beta, off by default: tested only in a browser on a PC, not yet on an iPhone.",
        "Beta, desligada por padrão: testada só num navegador no PC, ainda não num iPhone.");
    public static string PhoneWebHelp => L(
        "An iPhone controls this PC through a page KOS Engine serves on the local network, like the Android app (no terminal and no Wake PC). Apart from the app's switch. The iPhone installs a certificate authority made by this PC for this PC's addresses only; its key is never kept. Turning the page off deletes the page's certificate: turned on again, every iPhone installs the new profile.",
        "Um iPhone controla este PC por uma página que o KOS Engine serve na rede local, como o app Android (sem terminal e sem Ligar o PC). Separado do interruptor do app. O iPhone instala uma autoridade de certificados criada por este PC só para os endereços deste PC; a chave dela nunca é guardada. Desligar a página apaga o certificado da página: ligada de novo, todo iPhone instala o perfil novo.");
    public static string PhoneWebTurnOn => L("Turn on the web page", "Ligar a página web");
    public static string PhoneWebTurnOff => L("Turn off the web page", "Desligar a página web");
    public static string PhoneWebOffText => L("Off: no port is open for the web page.", "Desligada: nenhuma porta está aberta para a página web.");
    public static string PhoneWebOnText(int port, bool listening, string hosts) => listening
        ? L($"On: KOS Engine serves the page on TCP {port} for {hosts}.", $"Ligada: o KOS Engine serve a página na TCP {port} para {hosts}.")
        : L($"On, but TCP {port} isn't listening yet (is KOS Engine running?).", $"Ligada, mas a TCP {port} ainda não está escutando (o KOS Engine está rodando?).");
    public static string PhoneWebHostsChanged => L(
        "This PC's addresses changed since the page's certificate was made: iPhones can't reach it at the new address. Make a new certificate (every iPhone then installs the new profile), or reserve the PC's address in the router.",
        "Os endereços deste PC mudaram desde que o certificado da página foi criado: os iPhones não o alcançam no endereço novo. Crie um certificado novo (aí todo iPhone instala o perfil novo), ou reserve o endereço do PC no roteador.");
    public static string PhoneWebRenew => L("New certificate", "Novo certificado");
    public static string PhoneWebTurnedOn => L("Web page on. Pair an iPhone to use it.", "Página web ligada. Pareie um iPhone para usá-la.");
    public static string PhoneWebTurnedOff => L("Web page off; its certificate was deleted. Remove KOS's certificate from each phone (iPhone: Settings › General › VPN & Device Management; Android: search Settings for \"User credentials\" or \"Trusted credentials\").", "Página web desligada; o certificado dela foi apagado. Remova o certificado do KOS de cada celular (iPhone: Ajustes › Geral › VPN e Gerenciamento de Dispositivos; Android: procure \"Credenciais do usuário\" ou \"Credenciais confiáveis\" nas Configurações).");
    public static string PhoneWebPair => L("Pair iPhone", "Parear iPhone");
    public static string PhoneWebCancel => L("Cancel", "Cancelar");
    public static string PhoneWebNotEngine => L("Another program holds the profile's port, not KOS Engine: nothing was offered. Close it and try again.", "Outro programa ocupa a porta do perfil, não o KOS Engine: nada foi oferecido. Feche-o e tente de novo.");

    public static string PhoneWebStep1 => L("1. Scan with the iPhone's camera and allow the download", "1. Leia com a câmera do iPhone e permita o download");
    public static string PhoneWebStep1Help(DateTime until) => L(
        $"The profile is offered until {until:t}, and only once. Then open Settings › Profile Downloaded. Before tapping Install, check it lists exactly one certificate, and open its More Details.",
        $"O perfil é oferecido até {until:t}, e só uma vez. Depois abra Ajustes › Perfil Baixado. Antes de tocar Instalar, confira que ele lista exatamente um certificado e abra os Mais Detalhes dele.");
    public static string PhoneWebNoDownload => L("Not downloaded yet.", "Ainda não baixado.");
    public static string PhoneWebDownloads(IReadOnlyList<string> from) => from.Count == 1
        ? L($"Downloaded once, by {from[0]}. If that isn't your iPhone's address, cancel.", $"Baixado uma vez, por {from[0]}. Se esse não for o endereço do seu iPhone, cancele.")
        : L($"Downloaded {from.Count} times, by {string.Join(", ", from)}: cancel and start again.", $"Baixado {from.Count} vezes, por {string.Join(", ", from)}: cancele e comece de novo.");
    public static string PhoneWebStep2 => L("2. Before installing: type what the iPhone shows", "2. Antes de instalar: digite o que o iPhone mostra");
    public static string PhoneWebFingerprintLabel => L("The first 20 characters of SHA-256 (in More Details)", "Os primeiros 20 caracteres do SHA-256 (em Mais Detalhes)");
    public static string PhoneWebCountLabel => L("How many certificates the profile lists", "Quantos certificados o perfil lista");
    public static string PhoneWebCheck => L("Check", "Conferir");
    public static string PhoneWebMismatch => L(
        "It doesn't match: the profile may have been swapped on the way. Delete it from the phone and don't trust it (iPhone: Settings › General › VPN & Device Management; Android: the downloaded file, and any KOS certificate under \"User credentials\" or \"Trusted credentials\", found by searching Settings). Check what you typed, or start again.",
        "Não confere: o perfil pode ter sido trocado no caminho. Apague-o do celular e não confie nele (iPhone: Ajustes › Geral › VPN e Gerenciamento de Dispositivos; Android: o arquivo baixado, e qualquer certificado do KOS em \"Credenciais do usuário\" ou \"Credenciais confiáveis\", achado pela busca das Configurações). Confira o que digitou, ou comece de novo.");
    public static string PhoneWebStep3 => L("3. Install, trust, open the page", "3. Instale, confie, abra a página");
    public static string PhoneWebStep3Help => L(
        "It matches. Install the profile, then turn on full trust for \"KOS Engine on …\" in Settings › General › About › Certificate Trust Settings: exactly one new entry must be there (two: delete the profile and turn nothing on). iOS warns strongly: this authority can only vouch for this PC's addresses. Then scan this code with the camera, tap Share › Add to Home Screen, open it from the Home Screen and type the code there.",
        "Confere. Instale o perfil e depois ligue a confiança total para \"KOS Engine on …\" em Ajustes › Geral › Sobre › Ajustes de Confiança de Certificados: tem que aparecer exatamente uma entrada nova (duas: apague o perfil e não ligue nada). O iOS dá um aviso forte: esta autoridade só pode garantir os endereços deste PC. Depois leia este código com a câmera, toque em Compartilhar › Adicionar à Tela de Início, abra pela Tela de Início e digite o código lá.");
    public static string PhoneWebCode(string code, DateTime until) => L($"Code: {code} (until {until:t}, once)", $"Código: {code} (até {until:t}, uma vez)");
    public static string PhoneWebDevice => L("web page", "página web");
}
