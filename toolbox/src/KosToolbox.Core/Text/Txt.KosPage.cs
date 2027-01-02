namespace KosToolbox.Core.Text;

/// <summary>Texts of the Toolbox's KOS page (Overview › KOS): what its rows, cards and drawings say. The settings' own texts are in the catalog.</summary>
public static partial class Txt
{
    public static string PageKos => "KOS";
    public static string PageKosSubtitle => L("What only KOS has: its Start menu, taskbar, panels, dark mode, couch mode and apps.", "O que só o KOS tem: o menu Iniciar, a barra de tarefas, os painéis, o modo escuro, o modo sofá e os apps.");
    public static string KosPageApplied(string name, string option) => $"{name}: {option}";
    public static string KosSelected => L("Selected", "Selecionado");

    /// <summary>The short line under a row's name; null = the name says it. The whole explanation is in the open row.</summary>
    public static string? KosHint(string id) => id switch
    {
        "start-menu" => L("The Windows key opens it too.", "Vale também para a tecla do Windows."),
        "kos-start-animations" => L("Opening, closing and the mouse over an item. 150 ms at most.", "Abrir, fechar e passar o mouse. No máximo 150 ms."),
        "kos-start-frames" => L("The quick panel's too.", "Vale também para o painel rápido."),
        "kos-start-panel" => L("Opens with Win+A, or a click on the network, volume or battery icon.", "Abre com Win+A ou clicando na rede, no volume ou na bateria."),
        "taskbar-tint" => L("A color over the chosen style.", "Uma cor por cima do estilo escolhido."),
        "kos-bar" => L("Small readings on the taskbar. On the real one, drag each part where you want it.", "Leituras pequenas na barra de tarefas. Na barra de verdade, arraste cada parte para onde quiser."),
        "dark-windows" => L("Registry Editor, Services, Control Panel, Properties and other old windows.", "Editor do Registro, Serviços, Painel de Controle, Propriedades e outras janelas antigas."),
        "dark-file-dialogs" => L("When another program opens or saves a file.", "Quando outro programa abre ou salva um arquivo."),
        "no-blank-folders" => L("The current folder stays until the next one is ready.", "A pasta atual fica na tela até a próxima ficar pronta."),
        "menu-icons" => L("Only works with Windows in English for now.", "Por enquanto só funciona com o Windows em inglês."),
        "kos-couch" => L("Full screen for the TV, used with a controller. Its logo button opens it.", "Tela cheia para usar com o controle na TV. O botão do logo abre."),
        "kos-couch-hold" => L("Opens the quick panel over the game.", "Abre o painel rápido por cima do jogo."),
        "kos-couch-combo" => L("For controllers without the logo button. Hold for 1 second.", "Para controles sem o botão do logo. Segure por 1 segundo."),
        "kos-couch-capture" => L("PlayStation controllers: a tap takes a screenshot, holding saves the clip.", "Controles PlayStation: um toque salva um print, segurar salva o clipe."),
        "kos-couch-tv-start" => L("Picture and sound on the TV only.", "Imagem e som só na TV."),
        "task-manager" => L("Ctrl+Shift+Esc and the taskbar's menu open KOS Tasks.", "Ctrl+Shift+Esc e o menu da barra de tarefas abrem o KOS Tasks."),
        _ => null,
    };

    // Why a row is dimmed: what it depends on is off.
    public static string KosNeedsStart => L("Only with KOS Start as the Start menu.", "Só com o KOS Start como menu Iniciar.");
    public static string KosNeedsTaskbarStyle => L("Only with a taskbar style other than Windows'.", "Só com um estilo de barra diferente do Windows.");
    public static string KosNeedsBar => L("Only with the taskbar widget on.", "Só com o widget da barra de tarefas ligado.");
    public static string KosNeedsDark => L("Only with dark mode in Windows' own programs on.", "Só com o modo escuro nos programas do Windows ligado.");
    public static string KosNeedsCouch => L("Only with couch mode on.", "Só com o modo sofá ligado.");

    // Cards
    public static string KosLayoutCompact => L("Compact", "Compacto");
    public static string KosLayoutCompactText => L("Pins on top and one line with the search and the quick buttons.", "Fixados em cima e uma linha só com a pesquisa e os botões rápidos.");
    public static string KosLayoutWide => L("Wide", "Largo");
    public static string KosLayoutWideText => L("Pins, quick buttons that say their state, and your folders.", "Fixados, botões rápidos com o estado escrito e as suas pastas.");
    public static string KosLayoutRecent => L("Recent files", "Arquivos recentes");
    public static string KosLayoutRecentText => L("Round buttons, pins and the last files you opened.", "Botões redondos, fixados e os últimos arquivos que você abriu.");
    public static string KosPanelColumnsText => L("The name beside the icon.", "O nome ao lado do ícone.");
    public static string KosPanelPlainText => L("The icon lights up while it is on.", "O ícone acende quando está ligado.");
    public static string KosPanelListText => L("One per line.", "Um por linha.");
    public static string KosClockSeparateText => L("The clock opens the calendar, Win+N the notifications.", "O relógio abre o calendário, Win+N as notificações.");
    public static string KosClockTogetherText => L("Either one opens both.", "Qualquer um dos dois abre os dois.");
    public static string KosDarkOffText => L("Light, as Windows has them.", "Claras, como no Windows.");
    public static string KosDarkClassicText => L("Windows' own look, dark.", "O visual do próprio Windows, escuro.");
    public static string KosDarkModernText => L("Buttons and boxes drawn anew, in your accent color.", "Botões e caixas redesenhados, na sua cor de destaque.");

    // The apps
    public static string KosAppGovernor => L("Process rules, gamemode and the fan curve", "Regras de processos, gamemode e curva da ventoinha");
    public static string KosAppFirewall => L("Who can use the internet", "Quem pode usar a internet");
    public static string KosAppTasks => L("Processes, performance and startup", "Processos, desempenho e inicialização");
    public static string KosAppEqualizer => L("It is in Audio", "Fica em Áudio");
    public static string KosAppPhotos => L("View and edit pictures", "Ver e editar imagens");
    public static string KosAppVideo => L("Watch and cut videos", "Ver e cortar vídeos");
    public static string KosAppPhoneName => L("KOS on the phone", "KOS no celular");
    public static string KosAppPhone => L("It is in Settings", "Fica em Configurações");
    public static string KosAppBuilder => L("Build the Windows image", "Montar a imagem do Windows");

    // The rows that are not catalog entries
    public static string KosOtherColor => L("Another color", "Outra cor");
    public static string KosAdd => L("Add", "Adicionar");
    public static string KosListHasIt => L("It is already in the list.", "Já está na lista.");
    public static string KosNoShortcut => L("None", "Nenhum");
    public static string KosChangeShortcut => L("Click, then press the keys", "Clique e pressione as teclas");
    public static string KosClearShortcut => L("Clear the shortcut", "Limpar o atalho");

    // In the drawings
    public static string KosDrawFiles => L("Files", "Arquivos");
    public static string KosDrawBrowser => L("Browser", "Navegador");
    public static string KosDrawChat => L("Chat", "Conversa");
    public static string KosDrawMusic => L("Music", "Música");
    public static string KosDrawGames => L("Games", "Jogos");
    public static string KosDrawSearch => L("Search", "Pesquisar");
    public static string KosDrawSearchAll => L("Search apps, settings and files", "Pesquisar apps, configurações e arquivos");
    public static string KosDrawPinned => L("Pinned", "Fixados");
    public static string KosDrawAllApps => L("All apps", "Todos os apps");
    public static string KosDrawQuick => L("Quick", "Rápido");
    public static string KosDrawHome => L("Home", "Casa");
    public static string KosDrawFolders => L("Folders", "Pastas");
    public static string KosDrawRecent => L("Recent", "Recentes");
    public static string KosDrawFolderNames => L("Documents|Downloads|Pictures|Videos|Music", "Documentos|Downloads|Imagens|Vídeos|Músicas");
    public static string KosDrawFileNames => L("Latency report.pdf|screenshot.png|Shopping list.txt", "Relatório de latência.pdf|captura.png|Lista de compras.txt");
    public static string KosDrawWindowsMenu => L("Windows' own menu. KOS Start's layout is kept.", "O menu do próprio Windows. O layout do KOS Start fica guardado.");
    public static string KosDrawOpenShell => L("The classic menu. Asks before downloading if it isn't installed.", "O menu clássico. Pergunta antes de baixar, se não estiver instalado.");
    public static string KosDrawSong => L("Night drive", "Noite na estrada");
    public static string KosDrawArtist => L("Artist", "Artista");
    public static string KosDrawMicrophone => L("Microphone", "Microfone");
    public static string KosDrawNightLight => L("Night light", "Luz noturna");
    public static string KosDrawNotices => L("Notifications", "Notificações");
    public static string KosDrawMonth => L("January", "Janeiro");
    public static string KosDrawClock => L("Clock", "Relógio");
    public static string KosDrawClockAndKeys => L("Clock or Win+N", "Relógio ou Win+N");
    public static string KosDrawOpen => L("Open", "Abrir");
    public static string KosDrawRegistry => L("Registry Editor", "Editor do Registro");
    public static string KosDrawThisPc => L("This PC", "Este PC");
    public static string KosDrawMenus => L("File    Edit    View    Favorites", "Arquivo    Editar    Exibir    Favoritos");
    public static string KosDrawName => L("Name", "Nome");
    public static string KosDrawType => L("Type", "Tipo");
    public static string KosDrawData => L("Data", "Dados");
    public static string KosDrawWorking => L("Working on it...", "Trabalhando nisso...");
    public static string KosDrawControls => L("Controls", "Controles");
    public static string KosDrawCaptures => L("Captures", "Capturas");
    public static string KosDrawPlay => L("Play", "Jogar");
    public static string KosDrawBack => L("Back", "Voltar");
}
