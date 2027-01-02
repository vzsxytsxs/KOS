using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the anti-cheat compatibility check and its switch (Tweaks › Security, Home).</summary>
public static partial class Txt
{
    public static string AntiCheatTitle => L("Anti-cheat compatibility", "Compatibilidade com anticheat");
    public static string AntiCheatCheckAgain => L("Check again", "Verificar de novo");
    public static string AntiCheatFixLabel => L("What to do", "O que fazer");
    public static string AntiCheatAppliesLabel => L("Applies to", "Vale para");
    public static string AntiCheatSwitchHeading => L("Compatibility switch", "Chave de compatibilidade");
    public static string AntiCheatNote => L("A read-only check of what this PC shows that an anti-cheat may object to. It does not know which games or anti-cheats you play and never says an anti-cheat will accept this PC; it says one refuses it only where that anti-cheat's official pages require what this PC fails.", "Uma verificação somente leitura do que este PC mostra e que um anticheat pode recusar. Ela não sabe quais jogos ou anticheats você usa e nunca diz que um anticheat vai aceitar este PC; diz que um o recusa só quando as páginas oficiais desse anticheat exigem algo que este PC não cumpre.");
    public static string AntiCheatSwitchOnDefaultBasic => L("Automatic (the Basic profile's default)", "Automático (o padrão do perfil Básico)");
    public static string AntiCheatSwitchOffDefaultAdvanced => L("Off (the Advanced profile's default)", "Desligado (o padrão do perfil Avançado)");
    public static string AntiCheatSwitchAutoSet => L("Automatic", "Automático");
    public static string AntiCheatSwitchOnSet => L("Always on", "Sempre ligado");
    public static string AntiCheatSwitchOffSet => L("Off", "Desligado");
    public static string AntiCheatSwitchOnUnknown => L("On (the profile or the value couldn't be read, so KOS stays on the cautious side)", "Ligado (não foi possível ler o perfil ou o valor, então o KOS fica do lado cauteloso)");
    public static string AntiCheatAnyKernel => L("any kernel anti-cheat", "qualquer anticheat de kernel");
    public static string AntiCheatGenericTag => L("General caution, not tied to a named anti-cheat: nothing in this project's own text says which ones care.", "Cuidado geral, sem ligação com um anticheat específico: nada no próprio texto deste projeto diz quais se importam.");

    // ---------- the switch (catalog entry anticheat-compat) ----------
    public static string AntiCheatToggleName => L("Anti-cheat compatibility", "Compatibilidade com anticheat");
    public static string AntiCheatOptionAuto => L("Automatic", "Automático");
    public static string AntiCheatOptionOn => L("Always on", "Sempre ligado");
    public static string AntiCheatOptionOff => L("Off", "Desligado");
    public static string AntiCheatToggleDescription => L("In safe mode, KOS skips what could conflict with an anti-cheat: KOS Governor's RTSS control (starting RTSS, the on-screen display and its frame limits), the thread director " +
        "(cores of their own for the game's threads, moving other programs off the game's cores, lowering other programs' priorities) and gamemode's memory clean. " +
        "Automatic: every game runs in safe mode except the ones you marked as having no anti-cheat on their page in Games, and only while KOS finds none in their folder and neither Riot Vanguard nor FACEIT is loaded. " +
        "Always on: safe mode for every game. Off: nothing is skipped. The RW driver option (USB interrupt moderation off) is refused in Automatic and Always on. " +
        "Rules you set for a game's own priority and CPU sets stay as you configured them. Nothing is removed: what is skipped works again when safe mode ends. " +
        "With the value absent it follows the security profile (Automatic in Basic, Off in Advanced). " +
        "It does not guarantee that any anti-cheat accepts this PC. KOS Governor reads it when gamemode turns on.", "No modo seguro, o KOS pula o que pode conflitar com um anticheat: o controle do RTSS pelo KOS Governor (iniciar o RTSS, a exibição na tela e os limites de quadros dele), o diretor de threads " +
        "(núcleos exclusivos para as threads do jogo, tirar outros programas dos núcleos do jogo, baixar a prioridade de outros programas) e a limpeza de memória do gamemode. " +
        "Automático: todo jogo roda no modo seguro, menos os que você marcou como sem anticheat na página deles em Jogos, e só enquanto o KOS não achar nenhum na pasta deles e nem o Riot Vanguard nem o FACEIT estiver carregado. " +
        "Sempre ligado: modo seguro em todos os jogos. Desligado: nada é pulado. A opção do driver RW (moderação de interrupções USB desligada) é recusada no Automático e no Sempre ligado. " +
        "As regras de prioridade e de conjuntos de CPU do próprio jogo ficam como você configurou. Nada é removido: o que foi pulado volta a funcionar quando o modo seguro termina. " +
        "Sem o valor, segue o perfil de segurança (Automático no Básico, Desligado no Avançado). " +
        "Não garante que algum anticheat aceite este PC. O KOS Governor o lê quando o gamemode liga.");

    public static string AntiCheatToggleSource => L("HKLM\\SOFTWARE\\TheKOS\\AntiCheatCompat (KOS; 2 automatic, 1 always on, 0 off; absent = the security profile's default, Basic automatic, Advanced off)", "HKLM\\SOFTWARE\\TheKOS\\AntiCheatCompat (KOS; 2 automático, 1 sempre ligado, 0 desligado; ausente = o padrão do perfil de segurança, Básico automático, Avançado desligado)");

    // ---------- a game's page (Automatic decides per game) ----------
    public static string GameAntiCheatTitle => L("Anti-cheat", "Anticheat");
    public static string GameNoAntiCheat => L("This game has no anti-cheat", "Este jogo não usa anticheat");
    public static string GameNoAntiCheatHelp => L("Only for a game that has none in any mode, online included. KOS then uses everything the profile turns on, RTSS included, which goes inside the game.", "Só para um jogo que não tenha nenhum em nenhum modo, inclusive online. Aí o KOS usa tudo o que o perfil liga, inclusive o RTSS, que entra dentro do jogo.");
    public static string GameAntiCheatChecking => L("Looking in the game's folder…", "Procurando na pasta do jogo…");
    public static string GameAntiCheatFound(IEnumerable<string> names) => L($"Found in the game's folder: {string.Join(", ", names)}. This game runs in safe mode, whatever is marked here.", $"Encontrado na pasta do jogo: {string.Join(", ", names)}. Este jogo roda no modo seguro, com ou sem a marcação.");
    public static string GameAntiCheatUnread(string why) => L($"KOS couldn't check the whole folder ({why}), so it treats this game as having an anti-cheat: safe mode.", $"O KOS não conseguiu verificar a pasta toda ({why}), então trata este jogo como se tivesse anticheat: modo seguro.");
    public static string GameAntiCheatLoaded(IEnumerable<string> names) => L($"{string.Join(", ", names)} is loaded on this PC: every game runs in safe mode.", $"{string.Join(", ", names)} está carregado neste PC: todos os jogos rodam no modo seguro.");
    public static string GameAntiCheatNoneSafe => L("KOS found none that it knows in the game's folder, but it can't see every anti-cheat (Steam's VAC leaves nothing there). The game runs in safe mode until you mark it.", "O KOS não achou nenhum que ele conhece na pasta do jogo, mas não enxerga todos os anticheats (o VAC da Steam não deixa nada lá). O jogo roda no modo seguro até você marcar.");
    public static string GameAntiCheatNoneFree => L("KOS found none that it knows in the game's folder, so what the profile turns on works in this game. If it does have an anti-cheat, unmark this.", "O KOS não achou nenhum que ele conhece na pasta do jogo, então o que o perfil liga funciona neste jogo. Se ele tiver anticheat, desmarque.");
    public static string GameAntiCheatAlwaysOn => L("Anti-cheat compatibility is Always on (Tweaks › Security): every game runs in safe mode.", "A compatibilidade com anticheat está em Sempre ligado (Ajustes › Segurança): todos os jogos rodam no modo seguro.");
    public static string GameAntiCheatOff => L("Anti-cheat compatibility is Off (Tweaks › Security): safe mode is not used in any game.", "A compatibilidade com anticheat está em Desligado (Ajustes › Segurança): o modo seguro não é usado em nenhum jogo.");
    public static string GameAntiCheatSaved(string game, bool none) => none ? L($"{game}: marked as having no anti-cheat.", $"{game}: marcado como sem anticheat.") : L($"{game}: safe mode.", $"{game}: modo seguro.");
    /// <summary>Why a folder couldn't be checked whole (the engine's log and the game's page).</summary>
    public static string AntiCheatScanNoFolder => L("its folder isn't known", "a pasta dele não é conhecida");
    public static string AntiCheatScanNotLocal => L("it isn't on a drive of this PC", "ela não fica em uma unidade deste PC");
    public static string AntiCheatScanShared => L("it isn't in a folder of its own", "ele não está em uma pasta só dele");
    public static string AntiCheatScanLink(string name) => L($"{name} leads to another folder", $"{name} leva a outra pasta");
    public static string AntiCheatScanTooBig => L("it has too many files", "ela tem arquivos demais");

    // ---------- findings ----------
    public static string AntiCheatNoneInstalled => L("No anti-cheat that KOS knows is installed. KOS looks for Riot Vanguard and FACEIT only, so any other anti-cheat is not seen; what follows is information.", "Nenhum anticheat que o KOS conhece está instalado. O KOS procura só o Riot Vanguard e o FACEIT, então qualquer outro anticheat não é visto; o que segue é informativo.");
    public static string AntiCheatInstalledList(IEnumerable<string> names) => L($"Installed anti-cheat: {string.Join(", ", names)}.", $"Anticheat instalado: {string.Join(", ", names)}.");

    public static string AntiCheatVbsOff => L("Virtualization-based security (VBS) isn't running.", "A segurança baseada em virtualização (VBS) não está em execução.");
    public static string AntiCheatHvciOff => L("Memory integrity (HVCI) isn't running.", "A integridade da memória (HVCI) não está em execução.");
    public static string AntiCheatVbsFix => L("Turn on Virtualization-based security under Tweaks › Security (a restart applies it).", "Ligue Segurança baseada em virtualização em Ajustes › Segurança (uma reinicialização aplica).");
    public static string AntiCheatHvciFix => L("Turn on Memory integrity (HVCI) under Tweaks › Security (a restart applies it).", "Ligue Integridade da memória (HVCI) em Ajustes › Segurança (uma reinicialização aplica).");

    public static string AntiCheatBlocklistOff => L("The vulnerable driver blocklist is off, so Windows can load drivers Microsoft lists as vulnerable. Kernel anti-cheats may refuse a PC like that.", "A lista de bloqueio de drivers vulneráveis está desligada, então o Windows pode carregar drivers que a Microsoft lista como vulneráveis. Anticheats de kernel podem recusar um PC assim.");
    public static string AntiCheatBlocklistFix => L("Turn the Vulnerable driver blocklist on under Tweaks › Security (a restart applies it).", "Ligue a Lista de bloqueio de drivers vulneráveis em Ajustes › Segurança (uma reinicialização aplica).");

    public static string AntiCheatSigningOn => L("Windows is set to load unsigned drivers (test signing or integrity checks off in the boot configuration). Kernel anti-cheats may refuse a PC like that.", "O Windows está configurado para carregar drivers sem assinatura (assinatura de teste ou verificações de integridade desligadas na configuração de inicialização). Anticheats de kernel podem recusar um PC assim.");
    public static string AntiCheatSigningFix => L("Run bcdedit /set testsigning off from an administrator prompt (and remove nointegritychecks if set), then restart. KOS has no switch for it.", "Execute bcdedit /set testsigning off num prompt de administrador (e remova nointegritychecks, se estiver definido) e reinicie. O KOS não tem chave para isso.");
    public static string AntiCheatSigningUnknown(string why) => L($"The boot configuration couldn't be read ({why}), so test signing wasn't checked. Run the Toolbox as administrator to check it.", $"Não foi possível ler a configuração de inicialização ({why}), então a assinatura de teste não foi verificada. Execute o Toolbox como administrador para verificá-la.");

    public static string AntiCheatRwInstalled => L("RW (the pinned Rw.exe and its driver, which Microsoft lists as vulnerable) is installed by the USB interrupt moderation option or is set to load at sign-in. Kernel anti-cheats may refuse a vulnerable driver.", "O RW (o Rw.exe fixado e o driver dele, que a Microsoft lista como vulnerável) foi instalado pela opção de moderação de interrupções USB ou está configurado para carregar no login. Anticheats de kernel podem recusar um driver vulnerável.");
    public static string AntiCheatRwFix => L("Turn USB interrupt moderation off (XHCI IMOD) off under Tweaks › Performance: it removes RW. The switch below only stops KOS from installing it.", "Desligue Moderação de interrupções USB desligada (XHCI IMOD) em Ajustes › Desempenho: isso remove o RW. A chave abaixo só impede o KOS de instalá-lo.");

    public static string AntiCheatRtssGovernor => L("KOS Governor is set to start RTSS, draw its on-screen display or set its frame limits while gamemode is on. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.", "O KOS Governor está configurado para iniciar o RTSS, desenhar a exibição na tela dele ou definir os limites de quadros dele enquanto o gamemode está ligado. O RTSS se injeta no jogo para desenhar e limitar, o que alguns anticheats recusam.");
    public static string AntiCheatRtssGovernorSkipped => L("KOS Governor is set to use RTSS, but the compatibility switch is on, so it is skipped: RTSS is not started and nothing is written to it.", "O KOS Governor está configurado para usar o RTSS, mas a chave de compatibilidade está ligada, então isso é pulado: o RTSS não é iniciado e nada é escrito nele.");
    public static string AntiCheatRtssGovernorAuto => L("KOS Governor is set to use RTSS. The compatibility switch is on Automatic, so only games you marked as having no anti-cheat, with none found and neither Vanguard nor FACEIT loaded, use it.", "O KOS Governor está configurado para usar o RTSS. A chave de compatibilidade está em Automático, então só os jogos que você marcou como sem anticheat, sem nenhum encontrado e sem o Vanguard nem o FACEIT carregado, o usam.");
    public static string AntiCheatRtssRunning => L("RTSS is running. RTSS hooks into the game to draw and limit, which some anti-cheats refuse.", "O RTSS está em execução. O RTSS se injeta no jogo para desenhar e limitar, o que alguns anticheats recusam.");
    public static string AntiCheatRtssFix => L("Turn the compatibility switch on, or turn off the RTSS options in KOS Governor.", "Ligue a chave de compatibilidade ou desligue as opções do RTSS no KOS Governor.");
    public static string AntiCheatRtssRunningFix => L("Close RTSS before the game. The switch only stops KOS from starting it; it doesn't close a copy you started.", "Feche o RTSS antes do jogo. A chave só impede o KOS de iniciá-lo; ela não fecha uma cópia que você abriu.");

    public static string AntiCheatDirector => L("KOS Governor's thread director is on: it gives the game's busiest threads cores of their own, can move other programs off the game's cores and lowers other programs' priorities while gamemode is on. An anti-cheat may protect the game's threads, and changes to other programs near it are a general caution.", "O diretor de threads do KOS Governor está ligado: ele dá núcleos exclusivos às threads mais ocupadas do jogo, pode tirar outros programas dos núcleos do jogo e baixa a prioridade de outros programas enquanto o gamemode está ligado. Um anticheat pode proteger as threads do jogo, e mudanças em outros programas perto dele são um cuidado geral.");
    public static string AntiCheatDirectorSkipped => L("KOS Governor's thread director is on in the profile, but the compatibility switch is on, so it is skipped.", "O diretor de threads do KOS Governor está ligado no perfil, mas a chave de compatibilidade está ligada, então ele é pulado.");
    public static string AntiCheatDirectorAuto => L("KOS Governor's thread director is on in the profile. The compatibility switch is on Automatic, so only games you marked as having no anti-cheat, with none found and neither Vanguard nor FACEIT loaded, use it.", "O diretor de threads do KOS Governor está ligado no perfil. A chave de compatibilidade está em Automático, então só os jogos que você marcou como sem anticheat, sem nenhum encontrado e sem o Vanguard nem o FACEIT carregado, o usam.");
    public static string AntiCheatDirectorFix => L("Turn the compatibility switch on, or turn the thread director off in KOS Governor.", "Ligue a chave de compatibilidade ou desligue o diretor de threads no KOS Governor.");

    public static string AntiCheatMemory => L("KOS Governor's gamemode memory clean is on: it empties the working set of other open programs once after gamemode turns on. Anti-cheats are left alone by it, but trimming other programs' memory around a running anti-cheat is a general caution.", "A limpeza de memória do gamemode do KOS Governor está ligada: ela esvazia o working set dos outros programas abertos uma vez depois que o gamemode liga. Ela não mexe nos anticheats, mas reduzir a memória de outros programas perto de um anticheat em execução é um cuidado geral.");
    public static string AntiCheatMemorySkipped => L("KOS Governor's gamemode memory clean is on in the profile, but the compatibility switch is on, so it is skipped.", "A limpeza de memória do gamemode do KOS Governor está ligada no perfil, mas a chave de compatibilidade está ligada, então ela é pulada.");
    public static string AntiCheatMemoryAuto => L("KOS Governor's gamemode memory clean is on in the profile. The compatibility switch is on Automatic, so it runs only with games you marked as having no anti-cheat, with none found and neither Vanguard nor FACEIT loaded.", "A limpeza de memória do gamemode do KOS Governor está ligada no perfil. A chave de compatibilidade está em Automático, então ela só roda com jogos que você marcou como sem anticheat, sem nenhum encontrado e sem o Vanguard nem o FACEIT carregado.");
    public static string AntiCheatMemoryFix => L("Turn the compatibility switch on, or turn Clean memory off in KOS Governor.", "Ligue a chave de compatibilidade ou desligue Limpar memória no KOS Governor.");

    public static string AntiCheatShell => L("KOS Shell is on (taskbar style, dark mode, the folder fix or menu icons). It loads KosShell.dll into Explorer and Windows' own programs and, only with \"Dark Open and Save in other programs too\" on, into other programs that show those windows; never into the games KOS knows.", "O KOS Shell está ligado (estilo da barra de tarefas, modo escuro, a correção de pastas ou ícones de menu). Ele carrega o KosShell.dll no Explorer e nos programas do Windows e, só com \"Abrir e Salvar escuros também em outros programas\" ligado, em outros programas que mostram essas janelas; nunca nos jogos que o KOS conhece.");
    public static string AntiCheatShellFix => L("To turn it off, set the taskbar style to Windows and turn off the dark mode, folder and menu icon switches, all on the toolbox's KOS page.", "Para desligá-lo, defina o estilo da barra de tarefas como Windows e desligue as chaves de modo escuro, pastas e ícones de menu, todos na página KOS do Toolbox.");
    public static string AntiCheatReplay => L("KOS Engine's instant replay is on: KosReplay.exe records the screen through Windows' own capture and the GPU's video encoder. Information only: nothing is put into a game.", "O replay instantâneo do KOS Engine está ligado: o KosReplay.exe grava a tela pela captura do próprio Windows e pelo codificador de vídeo da GPU. Só informativo: nada é colocado num jogo.");
    public static string AntiCheatKosStart => L("KOS Start (injected into Explorer) is the Start menu: KosShell.dll is in Explorer for the Start button and KosStart.exe watches the Windows key. Information only: it stays on in anticheat mode, and it is never in a game.", "O KOS Start (injetado no Explorer) é o menu Iniciar: o KosShell.dll fica no Explorer para o botão Iniciar e o KosStart.exe observa a tecla Windows. Só informativo: ele continua ligado no modo anticheat e nunca fica num jogo.");

    public static string AntiCheatFirewall => L("KOS Firewall is on. It blocks everything its own rules do not allow, so an anti-cheat's programs and services can lose network access until you allow them.", "O KOS Firewall está ligado. Ele bloqueia tudo o que as regras dele não permitem, então os programas e serviços de um anticheat podem perder acesso à rede até serem permitidos.");
    public static string AntiCheatFirewallFix => L("Allow the anti-cheat's programs and services on the Firewall page, or use the Windows firewall.", "Permita os programas e serviços do anticheat na página Firewall, ou use o firewall do Windows.");

    public static string AntiCheatSecureBootOff => L("Secure Boot is off or not available on this PC. The anti-cheat requirements below say which anti-cheats ask for it.", "O Secure Boot está desligado ou não está disponível neste PC. Os requisitos de anticheat abaixo dizem quais anticheats o exigem.");

    // ---------- the requirements checklist (AntiCheatRequirements) ----------
    public static string AcReqHeading => L("Anti-cheat requirements", "Requisitos de anticheat");
    public static string AcReqThisPc => L("This PC", "Este PC");
    public static string AcReqIntro => L("What each anti-cheat's official support pages say it requires, against what this PC shows. Only what those pages state is listed; nothing is guessed. A pass doesn't mean the anti-cheat accepts this PC.", "O que as páginas oficiais de suporte de cada anticheat dizem que ele exige, comparado com o que este PC mostra. Só o que essas páginas afirmam é listado; nada é suposto. Passar não quer dizer que o anticheat aceita este PC.");
    public static string AcReqPass => L("Pass", "Passa");
    public static string AcReqFail => L("Fail", "Falha");
    public static string AcReqUnknownResult => L("Unknown", "Desconhecido");
    public static string AcReqRequired => L("required", "exigência");
    public static string AcReqRequiredForSome => L("required for some players or modes", "exigência para alguns jogadores ou modos");
    public static string AcReqInstalled => L("installed", "instalado");
    public static string AcReqNotInstalled => L("not installed", "não instalado");
    public static string AcReqNotDetected => L("KOS doesn't detect whether it's installed", "o KOS não detecta se ele está instalado");
    public static string AcReqNotStatedLabel => L("Its official pages say nothing about", "As páginas oficiais dele não dizem nada sobre");
    public static string AcReqNothingStated => L("Its official pages that KOS could read state none of these requirements.", "As páginas oficiais dele que o KOS conseguiu ler não afirmam nenhum destes requisitos.");
    public static string AcReqYes => L("yes", "sim");
    public static string AcReqNo => L("no", "não");
    public static string AcReqNoStatement => L("No official statement found (checked 2026-12-07).", "Nenhuma declaração oficial encontrada (verificado em 2026-12-07).");
    public static string AcReqTpm20 => L("TPM 2.0, seen by Windows", "TPM 2.0, visto pelo Windows");
    public static string AcReqTpmNone => L("Windows sees no TPM (absent, or off in the BIOS)", "O Windows não vê nenhum TPM (ausente, ou desligado na BIOS)");
    public static string AcReqSecureBootOn => L("On", "Ligado");
    public static string AcReqSecureBootOff => L("Off (the PC boots in UEFI mode)", "Desligado (o PC inicia em modo UEFI)");
    public static string AcReqSecureBootNone => L("Not available (legacy BIOS boot, or Windows doesn't report it)", "Indisponível (inicialização por BIOS legado, ou o Windows não o informa)");
    public static string AcReqRunning => L("Running", "Em execução");
    public static string AcReqNotRunning => L("Not running", "Fora de execução");

    public static string AcReqRicochet => "Ricochet (Call of Duty)";
    public static string AcReqJavelin => "EA Javelin (Battlefield 6)";
    public static string AcReqBattlEye => "BattlEye";
    public static string AcReqEac => "Easy Anti-Cheat";
    public static string AcReqEsea => "ESEA";
    public static string AcReqGameGuard => "nProtect GameGuard";

    public static string AcReqVanguardNote => L("Riot says Kernel DMA protection is not a Vanguard requirement (IOMMU on in the BIOS is what it checks), and VAN:RESTRICTION also asks for Windows build 19045 or 26100 and later.", "A Riot diz que a Proteção de DMA de Kernel não é um requisito do Vanguard (o que ele verifica é o IOMMU ligado na BIOS), e o VAN:RESTRICTION também exige o Windows build 19045 ou 26100 e posteriores.");
    public static string AcReqFaceitNote => L("FACEIT requires IOMMU for a share of players (everyone above 3,000 Elo since August 2025) and VBS with it. Its Secure Boot page speaks of \"the required 2023 Microsoft certificates\" that modern BIOS updates bring.", "O FACEIT exige IOMMU de parte dos jogadores (todos acima de 3.000 Elo desde agosto de 2025) e VBS junto. A página dele sobre Secure Boot fala dos \"certificados Microsoft 2023 exigidos\" que as atualizações de BIOS modernas trazem.");
    public static string AcReqRicochetNote => L("Black Ops 7: without them some modes, Ranked included, are closed; the page also says other security measures may be enforced.", "Black Ops 7: sem eles alguns modos, incluindo o Ranqueado, ficam fechados; a página também diz que outras medidas de segurança podem ser exigidas.");
    public static string AcReqBattlEyeNote => L("BattlEye's FAQ says Kernel-mode Hardware-enforced Stack Protection (under Core isolation) stops its driver from loading, and test signing mode isn't supported.", "O FAQ do BattlEye diz que a Proteção de pilha imposta por hardware no modo kernel (em Isolamento de núcleo) impede o driver dele de carregar, e que o modo de assinatura de teste não é suportado.");
    public static string AcReqEacNote => L("No official Easy Anti-Cheat page could be read; requirements vary by game.", "Nenhuma página oficial do Easy Anti-Cheat pôde ser lida; os requisitos variam por jogo.");
    public static string AcReqEseaNote => L("ESEA's support now sends to FACEIT's help center; no ESEA statement found.", "O suporte do ESEA agora leva à central de ajuda do FACEIT; nenhuma declaração do ESEA encontrada.");

    public static string AcReqItem(PlatformItem item) => item switch
    {
        PlatformItem.Tpm2 => "TPM 2.0",
        PlatformItem.SecureBoot => "Secure Boot",
        PlatformItem.Ca2023 => L("Secure Boot 2023 certificate (Windows UEFI CA 2023)", "Certificado 2023 do Secure Boot (Windows UEFI CA 2023)"),
        PlatformItem.Vbs => L("Virtualization-based security (VBS)", "Segurança baseada em virtualização (VBS)"),
        PlatformItem.Hvci => L("Memory integrity (HVCI)", "Integridade da memória (HVCI)"),
        _ => "IOMMU (Intel VT-d / AMD-Vi)",
    };

    public static string AcReqFix(PlatformItem item) => item switch
    {
        PlatformItem.Tpm2 => L("In the BIOS, turn on the firmware TPM (Intel PTT or AMD fTPM) or the TPM chip; tpm.msc shows what Windows sees. A BIOS update may be needed.",
            "Na BIOS, ligue o TPM de firmware (Intel PTT ou AMD fTPM) ou o chip TPM; o tpm.msc mostra o que o Windows vê. Pode ser preciso atualizar a BIOS."),
        PlatformItem.SecureBoot => L("In the BIOS, boot in UEFI mode with CSM (legacy boot) off, then turn Secure Boot on. The system disk must be GPT.",
            "Na BIOS, inicie em modo UEFI com o CSM (inicialização legada) desligado e ligue o Secure Boot. O disco do sistema precisa ser GPT."),
        PlatformItem.Ca2023 => L("Install the latest Windows updates and the PC maker's latest BIOS: Windows adds the 2023 certificates to the Secure Boot database (it can take several restarts).",
            "Instale as atualizações mais recentes do Windows e a BIOS mais recente do fabricante do PC: o Windows adiciona os certificados 2023 ao banco de dados do Secure Boot (pode levar várias reinicializações)."),
        PlatformItem.Vbs => L("Turn virtualization (Intel VT-x / AMD SVM) on in the BIOS, then Virtualization-based security on under Tweaks › Security (a restart applies it).",
            "Ligue a virtualização (Intel VT-x / AMD SVM) na BIOS e depois Segurança baseada em virtualização em Ajustes › Segurança (uma reinicialização aplica)."),
        PlatformItem.Hvci => AntiCheatHvciFix,
        _ => L("In the BIOS, turn on VT-d (Intel) or IOMMU / AMD-Vi (AMD).", "Na BIOS, ligue o VT-d (Intel) ou o IOMMU / AMD-Vi (AMD)."),
    };

    public static string AcReqNotRead(string why) => L($"Couldn't be read ({why})", $"Não foi possível ler ({why})");
    public static string AcReqTpmOther(int version) => version == 1 ? L("TPM 1.2 (not 2.0)", "TPM 1.2 (não 2.0)") : L($"TPM of an unknown version ({version})", $"TPM de versão desconhecida ({version})");
    public static string AcReqCertsFromDb(string windows, string uefi, string optionRom, string kek) => L($"Secure Boot database: Windows UEFI CA 2023 {windows}, Microsoft UEFI CA 2023 {uefi}, Microsoft Option ROM UEFI CA 2023 {optionRom}; KEK 2K CA 2023 in KEK: {kek}", $"Banco de dados do Secure Boot: Windows UEFI CA 2023 {windows}, Microsoft UEFI CA 2023 {uefi}, Microsoft Option ROM UEFI CA 2023 {optionRom}; KEK 2K CA 2023 no KEK: {kek}");
    public static string AcReqCertsFromRegistry(int? capable, string? status, string why) => L($"From Windows' servicing values (the database itself needs administrator{(why.Length > 0 ? ": " + why : "")}): WindowsUEFICA2023Capable {(capable?.ToString() ?? "absent")}, UEFICA2023Status {status ?? "absent"}", $"Pelos valores de manutenção do Windows (o banco de dados em si exige administrador{(why.Length > 0 ? ": " + why : "")}): WindowsUEFICA2023Capable {(capable?.ToString() ?? "ausente")}, UEFICA2023Status {status ?? "ausente"}");
    public static string AcReqIommu(string? table, bool? kernelDma) =>
        (table switch { "DMAR" => L("The firmware publishes the IOMMU table (DMAR, Intel VT-d)", "O firmware publica a tabela do IOMMU (DMAR, Intel VT-d)"), "IVRS" => L("The firmware publishes the IOMMU table (IVRS, AMD-Vi)", "O firmware publica a tabela do IOMMU (IVRS, AMD-Vi)"), _ => L("The firmware publishes no IOMMU table (DMAR or IVRS)", "O firmware não publica nenhuma tabela do IOMMU (DMAR ou IVRS)") })
        + L("; Kernel DMA protection ", "; Proteção de DMA de Kernel ") + (kernelDma switch { true => L("on", "ligada"), false => L("off", "desligada"), _ => L("not reported", "não informada") });
    public static string AcReqFailed(string name, IEnumerable<string> items) => L($"{name} requires, per its official support pages, what this PC fails: {string.Join(", ", items)}.", $"{name} exige, segundo as páginas oficiais de suporte dele, o que este PC não cumpre: {string.Join(", ", items)}.");

    public static string AntiCheatUnknown(string what, string why) => L($"{what} couldn't be read ({why}).", $"Não foi possível ler: {what} ({why}).");
    public static string AntiCheatIsolationUnknown => L("The state of VBS and memory integrity couldn't be read (Windows tells only an administrator when VBS is off). Run the Toolbox as administrator to check it.", "Não foi possível ler o estado da VBS e da integridade da memória (o Windows só informa a um administrador quando a VBS está desligada). Execute o Toolbox como administrador para verificar.");

    // ---------- what the check was reading when a read fails ----------
    public static string AntiCheatSrcNotRead => L("not read", "não lido");
    public static string AntiCheatWhatInstalled => L("The installed anti-cheats", "Os anticheats instalados");
    public static string AntiCheatWhatSwitch => L("The compatibility switch", "A chave de compatibilidade");
    public static string AntiCheatWhatVbs => L("The state of VBS and memory integrity", "O estado da VBS e da integridade da memória");
    public static string AntiCheatWhatBlocklist => L("The vulnerable driver blocklist", "A lista de bloqueio de drivers vulneráveis");
    public static string AntiCheatWhatSigning => L("Test signing", "Assinatura de teste");
    public static string AntiCheatWhatRw => "RW";
    public static string AntiCheatWhatRtss => L("Whether RTSS is running", "Se o RTSS está em execução");
    public static string AntiCheatWhatGovernor => L("KOS Governor's settings", "Configurações do KOS Governor");
    public static string AntiCheatWhatShell => L("KOS Shell's switches", "Chaves do KOS Shell");
    public static string AntiCheatWhatKosStart => L("the Start menu choice", "a escolha do menu Iniciar");
    public static string AntiCheatWhatFirewall => L("KOS Firewall's state", "Estado do KOS Firewall");
    public static string AntiCheatWhatSecureBoot => "Secure Boot";

    // ---------- RW gate ----------
    public static string RwAntiCheatCompat => L("Anti-cheat compatibility is on (Automatic counts as on), so KOS does not install RW: its driver is on Microsoft's vulnerable driver blocklist and kernel anti-cheats may refuse a vulnerable driver. " +
        "An RW that is already installed keeps loading at sign-in until USB interrupt moderation off is turned off. " +
        "Turn Anti-cheat compatibility off under Tweaks › Security to use this option.", "A compatibilidade com anticheat está ligada (Automático conta como ligado), então o KOS não instala o RW: o driver dele está na lista de bloqueio de drivers vulneráveis da Microsoft e anticheats de kernel podem recusar um driver vulnerável. " +
        "Um RW já instalado continua carregando no login até Moderação de interrupções USB desligada ser desligada. " +
        "Desligue Compatibilidade com anticheat em Ajustes › Segurança para usar esta opção.");

    // ---------- Home row ----------
    public static string AntiCheatChecking => L("Checking…", "Verificando…");
    public static string AntiCheatSevBlocks => L("Blocks", "Bloqueia");
    public static string AntiCheatSevMayBlock => L("May block", "Pode bloquear");
    public static string AntiCheatSevInfo => "Info";
    public static string AntiCheatCheckFailed(string why) => L($"The check couldn't run: {why}", $"Não foi possível fazer a verificação: {why}");
    /// <summary>The row's second line: what was found, and whether the compatibility switch is on.</summary>
    public static string AntiCheatRowSub(int blocks, int mayBlock, bool installedAny, AntiCheatMode mode) =>
        (blocks > 0 ? L($"{blocks} blocking · {mayBlock} may block", $"{blocks} com bloqueio · {mayBlock} com possível bloqueio") : mayBlock > 0 ? L($"{mayBlock} may block", $"{mayBlock} com possível bloqueio") : installedAny ? L("Nothing found", "Nada encontrado") : L("No anti-cheat installed", "Nenhum anticheat instalado"))
        + (mode switch { AntiCheatMode.Off => L(" · switch off", " · chave desligada"), AntiCheatMode.Auto => L(" · switch automatic", " · chave no automático"), _ => L(" · switch on", " · chave ligada") });
}
