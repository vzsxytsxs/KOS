namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- first-boot assistant ----------
    public static string FirstBootTitle => L("Welcome to KOS", "Bem-vindo ao KOS");
    public static string FirstBootBack => L("Back", "Voltar");
    public static string FirstBootNext => L("Next", "Avançar");
    public static string FirstBootApply => L("Apply", "Aplicar");
    public static string FirstBootSkip => L("Skip setup", "Pular configuração");
    public static string FirstBootClose => L("Close", "Fechar");
    public static string FirstBootCancel => L("Stop after this step", "Parar depois desta etapa");
    public static string FirstBootOpenToolbox => L("Open KOS Toolbox", "Abrir o KOS Toolbox");
    public static string FirstBootWelcomeHeading => L("Let's finish setting up this PC", "Vamos terminar de configurar este PC");
    public static string FirstBootWelcomeText => L("A few choices, one per page. Nothing changes until you press Apply on the summary, and you can open this assistant again from KOS Toolbox › Settings.", "Algumas escolhas, uma por página. Nada muda até você clicar em Aplicar no resumo, e dá para abrir este assistente de novo em KOS Toolbox › Configurações.");
    public static string FirstBootProfile(string? profile) => profile is null ? L("Security profile: couldn't be read.", "Perfil de segurança: não foi possível ler.") : L($"Security profile: {profile}.", $"Perfil de segurança: {profile}.");
    public static string FirstBootAntiCheat(bool on) => on
        ? L("Anticheat compatibility mode is working: KOS leaves out what could conflict with game anti-cheats. When it is Automatic, you can mark the games that have none.", "O modo de compatibilidade com anticheat está funcionando: o KOS deixa de fora o que poderia conflitar com os anticheats dos jogos. No Automático, você pode marcar os jogos que não têm nenhum.")
        : L("Anticheat compatibility mode is off. Turn it on in KOS Toolbox › Tweaks if you play games with a kernel anti-cheat.", "O modo de compatibilidade com anticheat está desligado. Ligue-o em KOS Toolbox › Ajustes se você joga jogos com anticheat de kernel.");
    public static string FirstBootProfileBasic => L("Basic", "Básico");
    public static string FirstBootProfileAdvanced => L("Advanced", "Avançado");

    public static string FirstBootRuntimesHeading => L("Game runtimes", "Runtimes de jogos");
    public static string FirstBootRuntimesText => L("Most games need some of Microsoft's Visual C++ runtimes and the older DirectX files. KOS no longer ships them in the image; they come from Microsoft and install silently. Every one that is missing is checked: games usually don't say which one they need.", "A maioria dos jogos precisa de alguns runtimes Visual C++ da Microsoft e dos arquivos antigos do DirectX. O KOS não os traz mais na imagem; eles vêm da Microsoft e instalam em silêncio. Todos os que faltam vêm marcados: os jogos costumam não dizer qual precisam.");
    public static string FirstBootInstalled => L("installed", "instalado");

    public static string FirstBootBrowserHeading => L("Browser", "Navegador");
    public static string FirstBootBrowserText => L("Pick a browser to install, or none. Each one is its vendor's own installer, checked before it runs.", "Escolha um navegador para instalar, ou nenhum. Cada um é o instalador do próprio fabricante, conferido antes de rodar.");
    public static string FirstBootNoBrowser => L("None", "Nenhum");
    public static string FirstBootNoBrowserDetail => L("Nothing is installed. KOS Toolbox › Install has more browsers for later.", "Nada é instalado. KOS Toolbox › Instalar tem mais navegadores para depois.");
    public static string FirstBootWelcomeHero => L("KOS Start, the Start menu of this PC. You choose its layout a few pages ahead.", "O KOS Start, o menu Iniciar deste PC. Você escolhe o layout dele algumas páginas à frente.");

    public static string FirstBootGpuHeading => L("Graphics driver", "Driver de vídeo");
    public static string FirstBootGpuFound(string name) => L($"Graphics card: {name}.", $"Placa de vídeo: {name}.");
    public static string FirstBootGpuNone => L("No NVIDIA, AMD or Intel graphics card was found, so there is no driver to offer here.", "Nenhuma placa de vídeo NVIDIA, AMD ou Intel foi encontrada, então não há driver para oferecer aqui.");
    public static string FirstBootNvidiaOption => L("Download and install NVIDIA's newest Game Ready driver (only the driver and its control panel)", "Baixar e instalar o driver Game Ready mais novo da NVIDIA (só o driver e o painel de controle dele)");
    public static string FirstBootVendorPageOption(string vendor) => L($"Open {vendor}'s official driver page when the setup ends", $"Abrir a página oficial de drivers da {vendor} quando a configuração terminar");

    public static string FirstBootStartHeading => L("Start menu", "Menu Iniciar");
    public static string FirstBootStartText => L("KOS Start is the Start menu: the Windows key and the Start button open it (Windows' own menu is off). Choose how it looks; KOS Toolbox changes it later (Tweaks › Visuals › KOS Start layout), and the menu itself changes its pins, folders and quick buttons (right-click).", "O KOS Start é o menu Iniciar: a tecla Windows e o botão Iniciar o abrem (o menu do próprio Windows fica desligado). Escolha a aparência; o KOS Toolbox a muda depois (Ajustes › Visual › Layout do KOS Start), e o próprio menu muda os itens fixados, as pastas e os botões rápidos (clique com o botão direito).");
    public static string FirstBootLayoutB5c => L("B5c: compact. Pins above a search box that holds the quick buttons (recommended)", "B5c: compacto. Itens fixados acima de uma caixa de pesquisa com os botões rápidos (recomendado)");
    public static string FirstBootLayoutB1 => L("B1: wide. Pins, quick buttons and your folders", "B1: largo. Itens fixados, botões rápidos e as suas pastas");
    public static string FirstBootLayoutB3 => L("B3: round quick buttons, pins and your recent files", "B3: botões rápidos redondos, itens fixados e os seus arquivos recentes");
    public static string FirstBootLayoutRecentOff => L("Windows keeps no recent files now (the KOS image turns that off), so B3's recent files stay hidden until you turn them on: the menu shows a button for it.", "O Windows não guarda arquivos recentes agora (a imagem do KOS desliga isso), então os arquivos recentes do B3 ficam ocultos até você ligá-los: o menu mostra um botão para isso.");
    public static string FirstBootSummaryLayout(string layout) => L($"KOS Start layout: {layout}", $"Layout do KOS Start: {layout}");

    public static string FirstBootUpdatesHeading => L("KOS updates", "Atualizações do KOS");
    public static string FirstBootUpdatesOption => L("Check for KOS updates when KOS Toolbox opens", "Procurar atualizações do KOS quando o KOS Toolbox abrir");

    public static string FirstBootSummaryHeading => L("Summary", "Resumo");
    public static string FirstBootSummaryEmpty => L("Nothing to apply.", "Nada para aplicar.");
    public static string FirstBootSummaryInstall(string name) => L($"Install {name}", $"Instalar {name}");
    public static string FirstBootSummaryNoBrowser => L("No browser", "Nenhum navegador");
    public static string FirstBootSummaryUpdatesOn => L("KOS update checks: on", "Busca de atualizações do KOS: ligada");
    public static string FirstBootSummaryUpdatesOff => L("KOS update checks: off", "Busca de atualizações do KOS: desligada");

    public static string FirstBootProgressHeading => L("Applying", "Aplicando");
    public static string FirstBootDoneHeading => L("Done", "Concluído");
    public static string FirstBootDoneAll => L("Everything was applied and checked.", "Tudo foi aplicado e conferido.");
    public static string FirstBootDoneSome => L("Some steps didn't finish. What happened to each one is below; you can do them later from KOS Toolbox.", "Algumas etapas não terminaram. O que aconteceu com cada uma está abaixo; dá para fazê-las depois pelo KOS Toolbox.");
    public static string FirstBootStepWaiting => L("Waiting", "Esperando");
    public static string FirstBootStepRunning => L("Working…", "Trabalhando…");
    public static string FirstBootStepDone => L("Done", "Concluído");
    public static string FirstBootStepSkipped => L("Not done: stopped before this step", "Não feito: parou antes desta etapa");
    public static string FirstBootStepNotInstalled => L("Not installed: Programs and Features doesn't list it", "Não instalado: Programas e Recursos não o lista");
    public static string FirstBootStepInstalled => L("Installed", "Instalado");
    public static string FirstBootStepFailed(string why) => L($"Failed: {why}", $"Falhou: {why}");
    public static string FirstBootPrograms => L("Programs", "Programas");
    public static string FirstBootUpdatesSaved => L("Saved", "Salvo");
    public static string FirstBootPageOpened => L("Opened in the browser", "Aberta no navegador");
    public static string FirstBootNvidiaStep(string version) => L($"NVIDIA driver {version}", $"Driver NVIDIA {version}");
    public static string FirstBootNvidiaName => L("NVIDIA driver", "Driver NVIDIA");
    public static string FirstBootSettingsTitle => L("First-boot assistant", "Assistente de primeiro uso");
    public static string FirstBootSettingsDetail => L("Runtimes, a browser, the graphics driver, KOS updates and the Start menu's layout, one choice per page. It opened once by itself after KOS was installed.", "Runtimes, um navegador, o driver de vídeo, as atualizações do KOS e o layout do menu Iniciar, uma escolha por página. Ele abriu sozinho uma vez depois que o KOS foi instalado.");
    public static string FirstBootSettingsOpen => L("Open", "Abrir");
    public static string FirstBootCloseWhileBusy => L("A step is still running. It finishes on its own and the steps after it won't run; this window then shows what was done.", "Uma etapa ainda está rodando. Ela termina sozinha e as etapas depois dela não vão rodar; esta janela então mostra o que foi feito.");
    public static string FirstBootSettingNotKept => L("the setting didn't keep the value", "a configuração não manteve o valor");
    public static string FirstBootNoNvidiaDriver => L("NVIDIA lists no driver for this card.", "A NVIDIA não lista nenhum driver para esta placa.");
}
