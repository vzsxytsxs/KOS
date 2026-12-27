namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- What's new (the changes since KOS 4.0.0; an area's changes are one per line) ----------
    public static string WhatsNewTitle => L("What's new in KOS", "Novidades do KOS");
    public static string WhatsNewSubtitle => L("KOS 4.0.0 was the Windows image with its scripts and a folder of tools. Since then KOS has its own apps. Here is what changed, by area.", "O KOS 4.0.0 era a imagem do Windows com os scripts e uma pasta de ferramentas. Desde então o KOS tem apps próprios. Veja o que mudou, por área.");
    public static string WhatsNewNext => L("Next", "Próxima");
    public static string WhatsNewPrevious => L("Previous", "Anterior");
    public static string WhatsNewDone => L("Done", "Concluir");
    public static string WhatsNewPosition(int n, int of) => L($"{n} of {of}", $"{n} de {of}");
    public static string WhatsNewImageName(string area) => L($"Screenshot: {area}", $"Captura de tela: {area}");
    public static string WhatsNewOpen => L("What's new", "Novidades");
    public static string WhatsNewOpenDetail => L("The changes since KOS 4.0.0, with screenshots. It opened by itself the first time this version of KOS Toolbox started.", "As mudanças desde o KOS 4.0.0, com capturas de tela. Ela abriu sozinha da primeira vez que esta versão do KOS Toolbox iniciou.");

    public static string WhatsNewToolboxTitle => L("KOS Toolbox", "KOS Toolbox");
    public static string WhatsNewToolboxText => L("One app for tweaks, hardware, games, audio, peripherals, diagnostics and repair.", "Um app para ajustes, hardware, jogos, áudio, periféricos, diagnóstico e reparo.");
    public static string WhatsNewToolboxItems => L(
        "In English and Portuguese (Brazil): Settings › General\nSearch every page and setting with Ctrl+K\nOne row per setting; a click on its name explains it\nChanges wait on a bar with Apply and Discard\nHigh-risk tweaks ask once; the rest apply with a click\nPartitions, Install, Debloat, Cleanup and BIOS pages\nPartitions: every disk in one table and map; changes wait in a list until Apply",
        "Em inglês e português (Brasil): Configurações › Geral\nPesquise qualquer página e ajuste com Ctrl+K\nUma linha por ajuste; um clique no nome explica o ajuste\nAs mudanças esperam numa barra com Aplicar e Descartar\nAjustes de alto risco perguntam uma vez; o resto aplica com um clique\nPáginas de Partições, Instalar, Debloat, Limpeza e BIOS\nPartições: todos os discos numa tabela e num mapa; as mudanças esperam numa lista até Aplicar");

    public static string WhatsNewStartTitle => L("KOS Start", "KOS Start");
    public static string WhatsNewStartText => L("KOS's own Start menu, the default on a KOS install.", "O menu Iniciar do próprio KOS, o padrão numa instalação do KOS.");
    public static string WhatsNewStartItems => L(
        "Three layouts: compact, wide with your folders, or with recent files\nThe Windows key, Ctrl+Esc and the Start button open it\nType right away to search apps, settings and files\nQuick buttons, pins and folders you change with a right-click\nFinds your games and launches them\nQuick panel (Win+A): volume by app, sound output, brightness, Bluetooth, HDR, night light",
        "Três layouts: compacto, largo com as suas pastas, ou com arquivos recentes\nA tecla Windows, Ctrl+Esc e o botão Iniciar o abrem\nDigite logo para pesquisar apps, configurações e arquivos\nBotões rápidos, itens fixados e pastas que você muda com o botão direito\nEncontra os seus jogos e os abre\nPainel rápido (Win+A): volume por app, saída de som, brilho, Bluetooth, HDR, luz noturna");

    public static string WhatsNewBarTitle => L("KOS Bar", "KOS Bar");
    public static string WhatsNewBarText => L("A widget on the taskbar. Off until you turn it on.", "Um widget na barra de tarefas. Desligado até você ligar.");
    public static string WhatsNewBarItems => L(
        "Now playing with player buttons\nCPU, RAM, GPU load, temperatures and the batteries of the devices you choose\nOne switch per part in Tweaks › Visuals › Taskbar widget\nDrag a part to reorder it; a click opens its Toolbox page\nThe Windows 11 and the Windows 10-style taskbar",
        "Tocando agora, com os botões do player\nCPU, RAM, uso da GPU, temperaturas e baterias dos dispositivos que você escolher\nUma chave por parte em Ajustes › Visual › Widget da barra de tarefas\nArraste uma parte para reordenar; um clique abre a página dela no Toolbox\nA barra de tarefas do Windows 11 e a no estilo do Windows 10");

    public static string WhatsNewGamesTitle => L("Games", "Jogos");
    public static string WhatsNewGamesText => L("Every installed game in one place, with settings per game.", "Todos os jogos instalados num lugar só, com ajustes por jogo.");
    public static string WhatsNewGamesItems => L(
        "Steam, Epic, Riot, EA, GOG, Ubisoft, Xbox, Battle.net, Rockstar, Minecraft and games you add\nPer game: Governor profile, mouse, equalizer, FPS limit, screen mode, GPU profile, HDR\nEvery game holds the shared defaults; a game's own value wins\nHistory per game: FPS, 1% low and temperatures, marked after a driver or Windows change\nCovers: your own image for any game, on KOS Start and the phone too; missing ones from the Steam store if you turn it on",
        "Steam, Epic, Riot, EA, GOG, Ubisoft, Xbox, Battle.net, Rockstar, Minecraft e jogos que você adiciona\nPor jogo: perfil do Governor, mouse, equalizador, limite de FPS, modo de tela, perfil da GPU, HDR\nTodos os jogos guarda o padrão comum; o valor do próprio jogo vence\nHistórico por jogo: FPS, 1% low e temperaturas, marcado depois de uma troca de driver ou do Windows\nCapas: sua própria imagem para qualquer jogo, no KOS Start e no celular também; as que faltam, da loja Steam, se você ligar");

    public static string WhatsNewPeripheralsTitle => L("Peripherals", "Periféricos");
    public static string WhatsNewPeripheralsText => L("Mice, keyboards, headsets and controllers without the vendor's app.", "Mouses, teclados, headsets e controles sem o app do fabricante.");
    public static string WhatsNewPeripheralsItems => L(
        "Razer mice and Mouse Dock: DPI stages, polling, lighting\nAttack Shark, Corsair, DualShock 4, DualSense and ASUS Aura lighting\nThe PlayStation controllers' light bar: a color and its brightness\nA value is written when you let go and read back from the device\nA gamemode profile per device and a battery icon in the tray",
        "Mouses Razer e Mouse Dock: estágios de DPI, polling, iluminação\nAttack Shark, Corsair, DualShock 4, DualSense e iluminação ASUS Aura\nA barra de luz dos controles PlayStation: uma cor e o brilho dela\nO valor é gravado quando você solta o controle e lido de volta do dispositivo\nUm perfil de gamemode por dispositivo e um ícone de bateria na bandeja");

    public static string WhatsNewEqualizerTitle => L("Equalizer", "Equalizador");
    public static string WhatsNewEqualizerText => L("A system-wide equalizer per playback device, in Audio › Equalizer.", "Um equalizador para o sistema todo, por dispositivo de reprodução, em Áudio › Equalizador.");
    public static string WhatsNewEqualizerItems => L(
        "Bluetooth devices too\nA Footsteps (FPS) preset and separate profiles for gamemode\nFind my headphones: a ready-made correction for your model\nImport presets and correction files; what can't play is refused with the reason\nKOS Mic: noise suppression and a noise gate for your microphone, in calls and games too",
        "Dispositivos Bluetooth também\nUm preset Passos (FPS) e perfis separados para o gamemode\nEncontrar meus fones: uma correção pronta para o seu modelo\nImporte presets e arquivos de correção; o que não dá para tocar é recusado com o motivo\nKOS Mic: supressão de ruído e noise gate para o seu microfone, em chamadas e jogos também");

    public static string WhatsNewGovernorTitle => L("KOS Governor and KOS Engine", "KOS Governor e KOS Engine");
    public static string WhatsNewGovernorText => L("Process rules and gamemode, run by KOS Engine in the background.", "Regras de processos e gamemode, executados pelo KOS Engine em segundo plano.");
    public static string WhatsNewGovernorItems => L(
        "Gamemode (Ctrl+Shift+G) with an on-screen display and FPS limit through RTSS\nThread director: a game's busy threads get the best cores\nInstant replay from the GPU encoder: Ctrl+Shift+F10 saves a clip\nQuick panel over a game: Ctrl+Shift+F12\nPhone app (Android): gamemode, peripherals and Stream Deck buttons on your local network; it finds the PC again when its address changes\nPhone panel (Settings › Phone): the phone's battery, notifications with replies, find my phone, silence and music beside the quick panel",
        "Gamemode (Ctrl+Shift+G) com informações na tela e limite de FPS pelo RTSS\nDiretor de threads: as threads mais ocupadas de um jogo ganham os melhores núcleos\nReplay instantâneo pelo codificador da GPU: Ctrl+Shift+F10 salva um clipe\nPainel rápido por cima do jogo: Ctrl+Shift+F12\nApp de celular (Android): gamemode, periféricos e botões de Stream Deck na sua rede local; ele acha o PC de novo quando o endereço muda\nPainel do celular (Configurações › Celular): bateria, notificações com resposta, achar o celular, silêncio e música ao lado do painel rápido");

    public static string WhatsNewDiagnoseTitle => L("Diagnose", "Diagnóstico");
    public static string WhatsNewDiagnoseText => L("Measure before and after a change.", "Meça antes e depois de uma mudança.");
    public static string WhatsNewDiagnoseItems => L(
        "Latency: DPC/ISR with a verdict, ping, timer and mouse\nFrame captures you save, compare and export\nA/B: measures a setting and says proven, marginal or placebo\nWhat's slow finds what slows the PC down\nStability page and a stutter report",
        "Latência: DPC/ISR com veredito, ping, timer e mouse\nCapturas de quadros que você salva, compara e exporta\nA/B: mede um ajuste e diz comprovado, marginal ou placebo\nO que está lento encontra o que deixa o PC lento\nPágina de estabilidade e um relatório de travadas");

    public static string WhatsNewFirewallTitle => L("KOS Firewall", "KOS Firewall");
    public static string WhatsNewFirewallText => L("An allow-list firewall: only what you allow goes out.", "Um firewall por lista de permissões: só sai o que você permite.");
    public static string WhatsNewFirewallItems => L(
        "A popup for a blocked program: allow it for good or until restart\nApps, Services, Store apps, Rules, Log and Hosts\nNetwork killswitch: Ctrl+Shift+K cuts all traffic at once\nWindows Firewall, KOS Firewall or off",
        "Um aviso para um programa bloqueado: permita de vez ou até reiniciar\nApps, Serviços, Apps da Store, Regras, Registro e Hosts\nKillswitch de rede: Ctrl+Shift+K corta todo o tráfego de uma vez\nFirewall do Windows, KOS Firewall ou desligado");

    public static string WhatsNewPhotosTitle => L("KOS Photos", "KOS Photos");
    public static string WhatsNewPhotosText => L("A photo viewer that opens fast. It is in \"Open with\"; your default app stays the one you chose.", "Um visualizador de fotos que abre rápido. Ele está em \"Abrir com\"; o seu app padrão continua o que você escolheu.");
    public static string WhatsNewPhotosItems => L(
        "Arrows go through the folder; wheel to zoom, drag to move, F11 for full screen\nDraw on a photo: pen, line, arrow, rectangle, marker, text and an eraser\nSaving writes a copy beside the photo; replacing the original is a second button\nRemove all metadata (GPS, date, camera) without touching the picture's quality\nAfter removing, it reads the file again and shows what it found",
        "As setas passam pela pasta; roda do mouse para zoom, arraste para mover, F11 para tela cheia\nDesenhe na foto: caneta, linha, seta, retângulo, marca-texto, texto e uma borracha\nSalvar grava uma cópia ao lado da foto; substituir o original é um segundo botão\nRemova todos os metadados (GPS, data, câmera) sem mexer na qualidade da imagem\nDepois de remover, ele lê o arquivo de novo e mostra o que encontrou");
    public static string WhatsNewVideoTitle => L("KOS Video", "KOS Video");
    public static string WhatsNewVideoText => L("A video player that cuts and cleans videos. It is in \"Open with\"; your default app stays the one you chose.", "Um player de vídeo que corta e limpa vídeos. Ele está em \"Abrir com\"; o seu app padrão continua o que você escolheu.");
    public static string WhatsNewVideoItems => L(
        "Space plays and pauses; the arrows jump 5 seconds, comma and period step one frame, F11 for full screen\nCut a part out or keep only a part: fast, with no quality loss, or exact on the frame\nRemove the sound of a video\nRemove all metadata (GPS, date, camera, software) without re-encoding\nSaving writes a copy beside the video; replacing the original is a second button",
        "Espaço reproduz e pausa; as setas pulam 5 segundos, vírgula e ponto andam um quadro, F11 para tela cheia\nCorte uma parte fora ou fique só com uma parte: rápido, sem perder qualidade, ou exato no quadro\nRemova o som de um vídeo\nRemova todos os metadados (GPS, data, câmera, programa) sem recodificar\nSalvar grava uma cópia ao lado do vídeo; substituir o original é um segundo botão");
    public static string WhatsNewTasksTitle => L("KOS Tasks", "KOS Tasks");
    public static string WhatsNewTasksText => L("What is using the PC, in a window that opens fast and needs no administrator rights.", "O que está usando o PC, em uma janela que abre rápido e não precisa de administrador.");
    public static string WhatsNewTasksItems => L(
        "Every process with its CPU, memory, GPU and video memory, grouped by app or as a tree\nThe rows hold still while the mouse is over the list; holding Ctrl pauses everything\nSearch by name, number, path or service, and choose the columns\nEach svchost shows the services it runs\nEnd, suspend, priority and affinity with a right click\nA Details page with 46 columns, the services, and what starts with Windows\nCharts of the PC: click one to see who used the most at that second\nIn place of Windows' Task Manager if you want: Tweaks › System",
        "Cada processo com CPU, memória, GPU e memória de vídeo, agrupado por app ou em árvore\nAs linhas não mudam de lugar com o mouse sobre a lista; segurar Ctrl pausa tudo\nBusque por nome, número, caminho ou serviço, e escolha as colunas\nCada svchost mostra os serviços que ele roda\nFinalizar, suspender, prioridade e afinidade com o botão direito\nUma página Detalhes com 46 colunas, os serviços e o que inicia com o Windows\nGráficos do PC: clique em um para ver quem mais usava naquele segundo\nNo lugar do Gerenciador de Tarefas do Windows, se você quiser: Ajustes › Sistema");
    public static string WhatsNewCouchTitle => L("Couch mode", "Modo sofá");
    public static string WhatsNewCouchText => L("Your games on the whole screen, used with a controller. Off until you turn it on.", "Os seus jogos na tela toda, usados com o controle. Desligado até você ligar.");
    public static string WhatsNewCouchItems => L(
        "Turn it on in Tweaks › Gaming › Couch mode; the controller's logo button opens it\nXbox, DualShock 4 and DualSense controllers, each with its own button icons\nYour games with their covers, Continue, favorites and a filter per store\nIn a game, a tap of the logo button goes to couch mode and back; holding it opens the quick panel (some games still read the buttons)\nControls: volume, sound output, gamemode, profile, the screens, HDR, sleep, restart and shut down\nCaptures: the replay's clips and your screenshots, the newest first\nTV mode: one press puts the picture on the TV, the sound on its output and HDR as you chose, and puts them back when you leave\nThe DualShock 4's Share or DualSense's Create button as a capture button: tap for a screenshot, hold for a clip\nThe screen darkens after a few minutes without a press; notices for a low battery, a game that closed with an error and a finished Steam download\nA game's page has its sessions, the clips and screenshots of each, its own FPS limit, GPU profile, HDR and vibrance, and Hide\nControls › Controllers: the light bar of a DualSense or DualShock 4 (off, one color, by battery or by game) and a controller test\nSearch your games by name: type, paste, or write from a paired phone\nA keyboard on the screen for the controller, in QWERTY or ABC order\nControls › Controllers: Steam's overlay in games, off or on (it asks first, then closes and reopens Steam)",
        "Ligue em Ajustes › Jogos › Modo sofá; o botão do logo do controle abre\nControles de Xbox, DualShock 4 e DualSense, cada um com os ícones dos seus botões\nOs seus jogos com as capas, Continuar, favoritos e um filtro por loja\nNum jogo, um toque no botão do logo vai para o modo sofá e volta; segurar abre o painel rápido (alguns jogos continuam lendo os botões)\nControles: volume, saída de som, gamemode, perfil, as telas, HDR, suspender, reiniciar e desligar\nCapturas: os clipes do replay e as suas capturas de tela, os mais novos primeiro\nModo TV: um toque leva a imagem para a TV, o som para a saída dela e o HDR como você escolheu, e devolve tudo quando você sai\nO Share do DualShock 4 ou o Create do DualSense como botão de captura: toque para um print, segure para um clipe\nA tela escurece depois de alguns minutos sem tocar no controle; avisos de bateria fraca, de jogo que fechou com erro e de download da Steam terminado\nA ficha do jogo tem as sessões, os clipes e prints de cada uma, o limite de FPS, o perfil de GPU, o HDR e a vibrance só dele, e Esconder\nControles › Controles: a barra de luz do DualSense ou do DualShock 4 (desligada, uma cor, pela bateria ou por jogo) e o teste do controle\nBusque os jogos pelo nome: digite, cole ou escreva por um celular pareado\nUm teclado na tela para o controle, em ordem QWERTY ou ABC\nControles › Controles: o painel Steam nos jogos, desligado ou ligado (pergunta antes, fecha e reabre a Steam)");

    public static string WhatsNewSafetyTitle => L("Safety and updates", "Segurança e atualizações");
    public static string WhatsNewSafetyText => L("Changes you can undo, and KOS updates you choose.", "Mudanças que você pode desfazer, e atualizações do KOS que você escolhe.");
    public static string WhatsNewSafetyItems => L(
        "Boot safety net: a tweak that stops Windows from starting is undone on its own\nKOS state finds what a Windows update undid and puts back exactly that\nProfiles: export and import a .kosprofile with your settings\nKOS Setup updates an install and takes only a signed release\nUpdate checks are opt-in; nothing installs without your click",
        "Rede de segurança do boot: um ajuste que impede o Windows de iniciar é desfeito sozinho\nO estado do KOS encontra o que uma atualização do Windows desfez e devolve exatamente isso\nPerfis: exporte e importe um .kosprofile com as suas configurações\nO KOS Setup atualiza uma instalação e só aceita uma versão assinada\nA busca de atualizações é opcional; nada instala sem o seu clique");
}
