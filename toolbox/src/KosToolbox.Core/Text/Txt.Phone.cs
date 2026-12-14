namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Phone page (KOS Engine's phone API) ----------
    public static string PagePhone => L("Phone", "Celular");
    public static string PagePhoneSubtitle => L("See this PC's temperatures, FPS and load on your phone, and turn gamemode on or change the Governor profile from it. Local network only.", "Veja as temperaturas, o FPS e a carga deste PC no celular, e ligue o Gamemode ou troque o perfil do Governor por ele. Só na rede local.");
    public static string PhoneApiTitle => L("Phone API", "API do celular");
    public static string PhoneTurnOn => L("Turn on", "Ligar");
    public static string PhoneTurnOff => L("Turn off", "Desligar");
    public static string PhoneNewCode => L("New QR code", "Novo código QR");
    public static string PhoneRevoke => L("Revoke", "Revogar");
    public static string PhoneCopyLink => L("Copy link", "Copiar link");
    public static string PhoneOffText => L("Off: KOS Engine has no open port and does nothing for it.", "Desligada: o KOS Engine não tem porta aberta e não faz nada por ela.");
    public static string PhoneOnText(int port, bool listening, bool engine) =>
        !engine ? L($"On, but KOS Engine isn't running: start it and the API opens TCP {port}.", $"Ligada, mas o KOS Engine não está rodando: inicie-o e a API abre a porta TCP {port}.")
        : listening ? L($"On · KOS Engine listens on TCP {port}, for this PC's local network only.", $"Ligada · o KOS Engine escuta na porta TCP {port}, só para a rede local deste PC.")
        : L($"On · KOS Engine doesn't listen on TCP {port} (see its log).", $"Ligada · o KOS Engine não escuta na porta TCP {port} (veja o log dele).");
    public static string PhoneRuleText(bool saved, bool firewallOn, bool inFilters) =>
        !saved ? L("KOS Firewall: no rule for it.", "KOS Firewall: nenhuma regra para ela.")
        : !firewallOn ? L("KOS Firewall is off: its rule waits there for when it's on.", "O KOS Firewall está desligado: a regra espera lá até ele ser ligado.")
        : inFilters ? L("KOS Firewall: TCP in from the local network only, to KOS Engine.", "KOS Firewall: entrada TCP só da rede local, para o KOS Engine.")
        : L("KOS Firewall: the rule is saved but not in its filters.", "KOS Firewall: a regra está salva, mas não está nos filtros dele.");
    public static string PhoneScanTitle => L("Pair a phone", "Parear um celular");
    public static string PhoneScanHelp => L("Open the KOS app on your phone and scan this code. It works once, for one phone, and only on this network.", "Abra o app KOS no celular e leia este código. Ele funciona uma vez, para um celular, e só nesta rede.");
    public static string PhoneCodeValid(DateTime expiresLocal) => L($"Valid until {expiresLocal:t}.", $"Válido até {expiresLocal:t}.");
    public static string PhoneCodeExpired => L("This code has expired or was used: make a new one.", "Este código expirou ou já foi usado: crie um novo.");
    public static string PhoneDevicesTitle => L("Paired phones", "Celulares pareados");
    public static string PhoneNoDevices => L("No phone is paired. New QR code shows the code to scan with the phone.", "Nenhum celular pareado. Novo código QR mostra o código para ler com o celular.");
    public static string PhoneDeviceLine(DateTime pairedLocal, DateTime lastSeenLocal, DateTime expiresLocal, bool expired) =>
        L($"Paired {pairedLocal:d} · last seen {lastSeenLocal:g} · ", $"Pareado em {pairedLocal:d} · visto por último em {lastSeenLocal:g} · ")
        + (expired ? L("token expired: pair it again", "token expirado: pareie de novo") : L($"token valid until {expiresLocal:d}", $"token válido até {expiresLocal:d}"));
    public static string PhoneNetworkNote => L("Nothing leaves your network: the phone talks to KOS Engine directly over TLS (pinned certificate), with a token that expires 30 days after its last use.", "Nada sai da sua rede: o celular fala direto com o KOS Engine por TLS (certificado fixado), com um token que expira 30 dias depois do último uso.");
    public static string PhoneNoNetwork => L("This PC has no local network connection (an address like 192.168.x.x or 10.x.x.x): the phone couldn't reach it.", "Este PC não tem conexão de rede local (um endereço como 192.168.x.x ou 10.x.x.x): o celular não conseguiria alcançá-lo.");
    public static string PhoneNoEngine => L("KOS Engine isn't installed (or its folder isn't protected): the firewall rule could only be for any program, so the phone API stays off. Install KOS Engine with KOS Setup.", "O KOS Engine não está instalado (ou a pasta dele não está protegida): a regra do firewall só poderia valer para qualquer programa, então a API do celular fica desligada. Instale o KOS Engine com o KOS Setup.");
    public static string PhonePublicNetwork => L("This PC is only on networks Windows calls Public (such as a coffee shop's Wi-Fi): the phone API opens only on a Private network. In Windows' network settings, set your home network to Private.", "Este PC só está em redes que o Windows chama de Pública (como o Wi-Fi de uma cafeteria): a API do celular só abre numa rede Privada. Nas configurações de rede do Windows, defina a rede de casa como Privada.");
    public static string PhoneNeedsAdmin => L("The phone API's settings and its firewall rule are for administrators: restart KOS Toolbox as administrator to see or change them.", "As configurações da API do celular e a regra de firewall dela são para administradores: reinicie o KOS Toolbox como administrador para ver ou mudar.");
    public static string PhoneIsOff => L("The phone API is off: turn it on first.", "A API do celular está desligada: ligue-a primeiro.");
    public static string PhoneTurnedOn(int port, bool listening, bool rule) =>
        listening ? L($"Phone API on: KOS Engine listens on TCP {port}{(rule ? "; the KOS Firewall rule is in place" : "")}. Scan the code with the KOS app.",
                      $"API do celular ligada: o KOS Engine escuta na porta TCP {port}{(rule ? "; a regra do KOS Firewall está no lugar" : "")}. Leia o código com o app KOS.")
                  : L($"Phone API saved as on, but nothing listens on TCP {port} yet: is KOS Engine running?", $"API do celular salva como ligada, mas nada escuta na porta TCP {port} ainda: o KOS Engine está rodando?");
    public static string PhoneTurnedOff(bool closed, bool ruleGone) =>
        closed && ruleGone ? L("Phone API off: the port is closed and the KOS Firewall rule removed.", "API do celular desligada: a porta está fechada e a regra do KOS Firewall foi removida.")
        : L($"Phone API saved as off, but {(closed ? "the KOS Firewall rule is still there" : "the port is still open")}.", $"API do celular salva como desligada, mas {(closed ? "a regra do KOS Firewall ainda está lá" : "a porta ainda está aberta")}.");
    public static string PhoneRevoked(string name) => L($"{name} can no longer connect.", $"{name} não pode mais se conectar.");
    public static string PhoneFailed(string message) => L($"Phone API: {message}", $"API do celular: {message}");

    // Stream Deck
    public static string DeckTitle => "Stream Deck";
    public static string DeckHelp => L("Buttons for the phone. Tap opens the program as you, without administrator rights, or closes it politely when it runs; hold ends it. The phone only sees the name and icon: the program and its arguments stay on this PC.", "Botões para o celular. Tocar abre o programa como você, sem direitos de administrador, ou o fecha educadamente quando está rodando; segurar o encerra. O celular só vê o nome e o ícone: o programa e os argumentos ficam neste PC.");
    public static string DeckEmpty => L("No buttons yet. Add button creates the first one.", "Nenhum botão ainda. Adicionar botão cria o primeiro.");
    public static string DeckCount(int count, int max) => L($"{count} of {max} buttons", $"{count} de {max} botões");
    public static string PhoneCan => L("What a phone can do", "O que um celular pode fazer");
    public static string DeckName => L("Name", "Nome");
    public static string DeckProgram => L("Program", "Programa");
    public static string DeckArguments => L("Arguments (optional)", "Argumentos (opcional)");
    public static string DeckIcon => L("Icon", "Ícone");
    public static string DeckBrowse => L("Browse…", "Procurar…");
    public static string DeckChooseIcon => L("Choose image…", "Escolher imagem…");
    public static string DeckProgramIcon => L("Program's icon", "Ícone do programa");
    public static string DeckAdd => L("Add button", "Adicionar botão");
    public static string DeckSave => L("Save button", "Salvar botão");
    public static string DeckCancel => L("Cancel", "Cancelar");
    public static string DeckEdit => L("Edit", "Editar");
    public static string DeckRemove => L("Remove", "Remover");
    public static string DeckUp => L("Up", "Subir");
    public static string DeckDown => L("Down", "Descer");
    public static string DeckNoIcon => L("This image can't be used as an icon (PNG, JPEG, BMP, ICO or a program; at most 16 KB once made 64 px).", "Esta imagem não pode ser usada como ícone (PNG, JPEG, BMP, ICO ou um programa; no máximo 16 KB depois de reduzida a 64 px).");
    public static string DeckSaved(string name) => L($"Stream Deck: \"{name}\" saved; the phone shows it now.", $"Stream Deck: \"{name}\" salvo; o celular já o mostra.");
    public static string DeckRemoved(string name) => L($"Stream Deck: \"{name}\" removed.", $"Stream Deck: \"{name}\" removido.");
    public static string DeckBadName(int max) => L($"The name must be 1 to {max} characters.", $"O nome deve ter de 1 a {max} caracteres.");
    public static string DeckBadArguments(int max) => L($"The arguments must be at most {max} characters, on one line.", $"Os argumentos devem ter no máximo {max} caracteres, numa linha.");
    public static string DeckBadIcon => L("The icon isn't a PNG image of at most 16 KB.", "O ícone não é uma imagem PNG de no máximo 16 KB.");
    public static string DeckBadPath => L("The program must be a full path to an .exe on this PC.", "O programa deve ser um caminho completo para um .exe neste PC.");

    // Terminal
    public static string TermTitle => "Terminal";
    public static string TermHelp => L("A command prompt on the phone, run as you without administrator rights, in a process of its own. Only the phones you allow in the list above can open it, with this PIN; it closes after 5 idle minutes, and 5 wrong PINs lock a phone out for 15 minutes. Everything typed is written to the history first. It opens when you sign in to Windows with a standard (not administrator) account, with an administrator account and UAC at \"Always notify\", or with UAC off after a restart (then your account is a full administrator's, and the terminal is administrator access to this PC). With an administrator account at UAC's other levels, what it runs could still get administrator rights, so it stays closed.",
        "Um prompt de comando no celular, rodando como você sem direitos de administrador, num processo próprio. Só os celulares permitidos na lista acima podem abri-lo, com este PIN; ele fecha depois de 5 minutos parado, e 5 PINs errados bloqueiam um celular por 15 minutos. Tudo o que é digitado vai antes para o histórico. Ele abre quando você entra no Windows com uma conta padrão (não administrador), com uma conta de administrador e o UAC em \"Sempre notificar\", ou com o UAC desligado depois de reiniciar (aí a sua conta é de administrador completo, e o terminal é acesso de administrador a este PC). Com uma conta de administrador nos outros níveis do UAC, o que ele executa ainda poderia ganhar direitos de administrador, então ele fica fechado.");
    public static string TermTurnOn => L("Turn terminal on", "Ligar o terminal");
    public static string TermTurnOff => L("Turn terminal off", "Desligar o terminal");
    public static string TermPin => L("PIN (6 to 12 digits)", "PIN (6 a 12 dígitos)");
    public static string TermSetPin => L("Set PIN", "Definir PIN");
    public static string TermHistory => L("History", "Histórico");
    public static string TermRefresh => L("Refresh", "Atualizar");
    public static string TermNoHistory => L("Nothing run from a phone yet.", "Nada executado por um celular ainda.");
    public static string TermAllow => L("Allow terminal", "Permitir terminal");
    public static string TermDisallow => L("No terminal", "Sem terminal");
    public static string TermTurnedOn => L("Terminal on: the phones you allowed can open it with the PIN.", "Terminal ligado: os celulares permitidos podem abri-lo com o PIN.");
    public static string TermTurnedOff => L("Terminal off: any open session was ended.", "Terminal desligado: as sessões abertas foram encerradas.");
    public static string TermPinSet => L("Terminal PIN set; every phone's wrong attempts were cleared.", "PIN do terminal definido; as tentativas erradas de todos os celulares foram zeradas.");
    /// <param name="account">The engine's own check (<c>PhoneTerminal.AccountProblem</c>): null, or why it refuses.</param>
    public static string TermStatus(bool on, bool pin, int allowed, string? account) =>
        account switch { "term-uac-off" => TermElevatedShell, "term-admin-account" => TermAdminAccount, null => null, _ => TermNoUser } is { } refused ? refused
        : !on ? L("Off.", "Desligado.") : !pin ? L("On, but no PIN is set yet: no phone can open it.", "Ligado, mas nenhum PIN foi definido ainda: nenhum celular pode abri-lo.")
        : allowed == 0 ? L("On, but no phone is allowed yet.", "Ligado, mas nenhum celular foi permitido ainda.")
        : L($"On for {allowed} phone{(allowed == 1 ? "" : "s")}.", $"Ligado para {allowed} celular{(allowed == 1 ? "" : "es")}.");
    /// <summary>On the closed Terminal group's line while it is on and <see cref="TermStatus"/> says why no phone can open it.</summary>
    public static string TermStateBlocked => L("On, but no phone can open it", "Ligado, mas nenhum celular pode abrir");
    public static string TermAllowed(string name, bool allowed) => allowed ? L($"{name} can open the terminal (with the PIN).", $"{name} pode abrir o terminal (com o PIN).") : L($"{name} can no longer open the terminal.", $"{name} não pode mais abrir o terminal.");
    public static string TermPinProblem(int min, int max) => L($"The PIN must be {min} to {max} digits.", $"O PIN deve ter de {min} a {max} dígitos.");
    public static string TermElevatedShell => L("Windows runs your desktop (Explorer) with full administrator rights, so a terminal can't run without them: the phone can't open it.", "O Windows roda a sua área de trabalho (Explorer) com direitos de administrador completos, então um terminal não pode rodar sem eles: o celular não pode abri-lo.");
    public static string TermRiskName => L("the phone's terminal", "o terminal do celular");
    public static string TermRiskApply => L("Turn on anyway", "Ligar mesmo assim");
    /// <summary>The question before turning the terminal on, for the account signed in when it is asked. An administrator's: with UAC off (restarted or
    /// not) the terminal is administrator access; with UAC on, a UAC prompt approved later can lift what it left, and turning UAC off makes it administrator
    /// access. A standard user's: the switch is for the whole PC, so an administrator who signs in with UAC off gets administrator access through it.</summary>
    public static string TermRisk(bool uacOff, bool administrator) => L("The phones you allow can open a command prompt on this PC with the PIN and run anything your account can: read, change or delete your files and start programs.", "Os celulares que você permitir podem abrir um prompt de comando neste PC com o PIN e executar tudo o que a sua conta pode: ler, alterar ou apagar os seus arquivos e abrir programas.")
        + " " + (!administrator ? L("The switch is for the whole PC: when an administrator signs in with UAC off, the terminal is administrator access to this PC.", "O interruptor vale para o PC todo: quando um administrador entra com o UAC desligado, o terminal é acesso de administrador a este PC.")
            : uacOff ? TermUacOffWarning
            : L("It runs without administrator rights, but a UAC prompt you approve later can give them to what it left behind, and if UAC is turned off it amounts to administrator access to this PC.", "Ele roda sem direitos de administrador, mas um pedido do UAC que você aprovar depois pode dá-los ao que ele deixou, e se o UAC for desligado ele passa a equivaler a acesso de administrador a este PC."));
    /// <summary>Next to the terminal's switch while UAC is off (the terminal still opens: the user's decision, 2026-12-13).</summary>
    public static string TermUacOffWarning => L("UAC is off: your account is a full administrator's, so the phone's terminal amounts to administrator access to this PC.", "O UAC está desligado: a sua conta é de administrador completo, então o terminal do celular equivale a acesso de administrador a este PC.");
    public static string TermAdminAccount => L("You're signed in with an administrator account and UAC isn't at \"Always notify\": what the terminal runs could still get administrator rights, so the phone can't open it. Use a standard account, or set UAC to \"Always notify\".", "Você entrou com uma conta de administrador e o UAC não está em \"Sempre notificar\": o que o terminal executa ainda poderia ganhar direitos de administrador, então o celular não pode abri-lo. Use uma conta padrão, ou ponha o UAC em \"Sempre notificar\".");
    public static string TermNoUser => L("Nobody is signed in to Windows (no desktop), so the terminal can't open.", "Ninguém entrou no Windows (sem área de trabalho), então o terminal não pode abrir.");
    public static string TermHistoryLine(DateTime local, string device, string what) => $"{local:yyyy-MM-dd HH:mm:ss}  {device}  {what}";
}
