using System.Text;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the Peripherals page (mice, keyboards and other HID devices).</summary>
public static partial class Txt
{
    public static string PagePeripherals => L("Peripherals", "Periféricos");
    public static string PagePeripheralsSubtitle => L("Mice, keyboards and other HID devices, over plain HID without vendor software.", "Mouses, teclados e outros dispositivos HID, por HID puro, sem software do fabricante.");
    public static string PeripheralNotSupported => L("Not supported", "Sem suporte");
    public static string PeripheralNotSupportedNote => L("The toolbox has no driver for this device yet, so it shows only what Windows reports about it; nothing is sent to the device. Copy device report puts its HID collections on the clipboard for a support request.", "O Toolbox ainda não tem driver para este dispositivo, então mostra só o que o Windows informa sobre ele; nada é enviado ao dispositivo. Copiar relatório do dispositivo coloca as coleções HID dele na área de transferência para um pedido de suporte.");
    public static string PeripheralsNone => L("No HID device found. Connect a mouse, keyboard or controller and read again (F5).", "Nenhum dispositivo HID encontrado. Conecte um mouse, teclado ou controle e leia de novo (F5).");
    public static string PeripheralInfo => "Info";
    public static string PeripheralCollections => L("HID collections", "Coleções HID");
    public static string CopyDeviceReport => L("Copy device report", "Copiar relatório do dispositivo");
    public static string DeviceReportCopied => L("Device report copied to the clipboard.", "Relatório do dispositivo copiado para a área de transferência.");
    public static string ClipboardBusy => L("The clipboard is busy; try again.", "A área de transferência está ocupada; tente de novo.");
    public static string HidInterfaceHeader => "Interface";
    public static string HidUsageHeader => L("Usage", "Uso");
    public static string HidInputHeader => L("Input", "Entrada");
    public static string HidOutputHeader => L("Output", "Saída");
    public static string HidFeatureHeader => L("Feature", "Recurso");
    public static string HidLengthsNote => L("Report lengths in bytes, report id included.", "Tamanhos dos relatórios em bytes, com o id do relatório.");
    public static string PeripheralVidPid => "VID:PID";
    public static string PeripheralProduct => L("Product string", "Nome do produto");
    public static string PeripheralConnection => L("Connection", "Conexão");
    public static string PeripheralRevision => L("Revision", "Revisão");
    public static string PeripheralKindLabel => L("Kind (guessed)", "Tipo (estimado)");
    public static string Bluetooth => "Bluetooth";

    public static string PeripheralsOthers(int n) => n == 1 ? L("1 other without support", "1 outro sem suporte") : L($"{n} others without support", $"{n} outros sem suporte");
    public static string PeripheralKeysTab => L("Keys", "Teclas");
    public static string PeripheralTestTab => L("Test", "Teste");
    public static string PeripheralTestNote => L("The stick, trigger and report rate test is in Latency.", "O teste de analógicos, gatilhos e taxa de relatórios fica em Latência.");
    public static string PeripheralSound => L("Sound", "Som");
    public static string PeripheralSoundNote => L("Volume, format and the equalizer are in Audio.", "Volume, formato e o equalizador ficam em Áudio.");
    public static string PeripheralOpenAudio => L("Open Audio", "Abrir Áudio");
    public static string PeripheralUntested => L("Untested model", "Modelo não testado");
    public static string PeripheralUntestedNote => L("This model hasn't been checked on hardware yet. Every change is read back from the device, but check it behaves as expected.", "Este modelo ainda não foi verificado no hardware. Cada mudança é lida de volta do dispositivo, mas confira se ele se comporta como esperado.");
    public static string PeripheralBatteryOnlyNote => L("The toolbox reads this device's battery only; it has no settings here.", "O Toolbox só lê a bateria deste dispositivo; ele não tem configurações aqui.");
    public static string PeripheralLightBarNote => L("The controller can't report its light bar, so the color shown is the last one sent from here. It goes back to the default when the controller disconnects, and Steam or DS4Windows, while running, set it themselves. The light bar has no brightness of its own: the brightness dims the color sent, and 100 % is the color itself. The polling rate is counted from its reports: the controller asks USB for it, and changing it takes a USB filter driver.", "O controle não informa a barra de luz, então a cor mostrada é a última enviada daqui. Ela volta ao padrão quando o controle desconecta, e o Steam ou o DS4Windows, enquanto rodam, definem a cor por conta própria. A barra de luz não tem brilho próprio: o brilho escurece a cor enviada, e 100 % é a própria cor. A taxa de polling é contada pelos relatórios dele: o controle a pede ao USB, e mudá-la exige um driver de filtro USB.");
    public static string PeripheralPerformance => L("Performance", "Desempenho");
    public static string PeripheralPower => L("Power", "Energia");
    public static string PeripheralLighting => L("Lighting", "Iluminação");
    public static string PeripheralDpi => "DPI";
    public static string PeripheralDpiStages => L("DPI stages", "Níveis de DPI");
    public static string PeripheralPolling => L("Polling rate", "Taxa de polling");
    public static string PeripheralBatteryLabel => L("Battery", "Bateria");
    public static string PeripheralCharging => L("Charging", "Carregando");
    public static string PeripheralSleep => L("Sleep after (minutes)", "Suspender após (minutos)");
    public static string PeripheralLowBattery => L("Low-battery warning (%)", "Aviso de bateria fraca (%)");
    public static string PeripheralBrightness => L("Brightness (%)", "Brilho (%)");
    public static string PeripheralFirmware => "Firmware";
    public static string PeripheralSerial => L("Serial number", "Número de série");
    public static string PeripheralFamily => L("Protocol", "Protocolo");
    public static string PeripheralLayers => L("Layers", "Camadas");
    public static string PeripheralReading => L("Reading the device…", "Lendo o dispositivo…");
    public static string PeripheralAsleep => L("Asleep", "Suspenso");
    public static string PeripheralAsleepNote => L("The receiver answered but the device didn't: it may be asleep, off or out of range. Move it and press Refresh.", "O receptor respondeu, mas o dispositivo não: ele pode estar suspenso, desligado ou fora de alcance. Mexa nele e clique em Atualizar.");
    public static string PeripheralOnboardNote => L("The mouse runs its onboard profile, so its live DPI and report rate come from that profile. Host mode lets the toolbox set them until the mouse is unplugged or another program switches it back; the profile itself isn't changed.", "O mouse usa o perfil interno dele, então o DPI e a taxa de relatório atuais vêm desse perfil. O modo host deixa o Toolbox defini-los até o mouse ser desconectado ou outro programa voltá-lo ao perfil; o perfil em si não muda.");
    public static string PeripheralUseHostMode => L("Use host mode", "Usar modo host");
    public static string PeripheralChargingSuffix => L(", charging", ", carregando");
    public static string PeripheralWireless => L("Wireless receiver", "Receptor sem fio");
    public static string PeripheralWired => L("Cable", "Cabo");

    public static string PeripheralBatteryText(Peripherals.PeripheralBattery? b) => b switch
    {
        null => "",
        { Asleep: true } => PeripheralAsleep,
        { Percent: { } p } => $"{p} %",
        { Level: { } l } => l,
        _ => "",
    };

    public static string PeripheralConnectionName(Peripherals.PeripheralConnection c) => c switch
    {
        Peripherals.PeripheralConnection.Receiver => PeripheralWireless, Peripherals.PeripheralConnection.Bluetooth => Bluetooth, _ => PeripheralWired,
    };

    public static string PeripheralGamemode => L("Gamemode profile", "Perfil do gamemode");
    public static string PeripheralUseInGamemode => L("Save", "Salvar");
    public static string PeripheralGamemodeClear => L("Remove", "Remover");
    public static string PeripheralGamemodeNote => L("When gamemode turns on, KOS Engine sets what is chosen here and in Games › Every game (DPI, polling rate, lighting), and puts back what the device had when it turns off. On a mouse or the dock these are live values only: nothing is stored in the device.", "Quando o gamemode liga, o KOS Engine define o que foi escolhido aqui e em Jogos › Todos os jogos (DPI, taxa de polling, iluminação) e, quando desliga, devolve o que o dispositivo tinha. Num mouse ou no dock são só valores ao vivo: nada fica gravado no dispositivo.");
    public static string PeripheralGamemodeSaved => L("Gamemode profile saved: KOS Engine applies it when gamemode turns on.", "Perfil do gamemode salvo: o KOS Engine o aplica quando o gamemode liga.");
    public static string PeripheralGamemodeRemoved => L("Gamemode profile removed.", "Perfil do gamemode removido.");
    public static string PeripheralGamemodeKeep => L("Keep", "Manter");
    public static string PeripheralGamemodeNone => L("No profile saved.", "Nenhum perfil salvo.");
    public static string PeripheralGamemodeNothing => L("choose at least one thing for gamemode to change.", "escolha pelo menos uma coisa para o gamemode mudar.");
    public static string PeripheralLightOff => L("Light off", "Luz desligada");
    public static string PeripheralLightOn => L("Light on", "Luz ligada");
    public static string PeripheralLivePreview => L("Shows the values above before they are written.", "Mostra os valores acima antes de serem gravados.");


    public static string PeripheralEffect => L("Effect", "Efeito");
    public static string PeripheralColor => L("Color (#RRGGBB)", "Cor (#RRGGBB)");
    public static string PeripheralColorInvalid => L("enter the color as #RRGGBB.", "digite a cor como #RRGGBB.");
    public static string PeripheralDockBattery => L("Mouse battery on the ring", "Bateria do mouse no anel");
    public static string PeripheralDockBatteryOn => L("On", "Ligado");
    public static string PeripheralDockBatteryOff => L("Off", "Desligado");
    public static string PeripheralTurnOn => L("Turn on", "Ligar");
    public static string PeripheralTurnOff => L("Turn off", "Desligar");
    public static string PeripheralDockBatteryNote => L("KOS Engine colors the ring by the Razer mouse's battery: red when low, then yellow, green when full, breathing while charging. It checks every minute and stores nothing in the dock; Turn off puts back the effect saved in the dock.", "O KOS Engine colore o anel pela bateria do mouse Razer: vermelho quando fraca, depois amarelo, verde quando cheia, pulsando enquanto carrega. Ele verifica a cada minuto e não grava nada no dock; Desligar devolve o efeito salvo no dock.");
    public static string PeripheralDockBatterySaved => L("The ring shows the mouse battery: KOS Engine sets it in a few seconds.", "O anel mostra a bateria do mouse: o KOS Engine o ajusta em alguns segundos.");
    public static string PeripheralDockBatteryRemoved => L("The ring no longer shows the mouse battery.", "O anel não mostra mais a bateria do mouse.");
    public static string PeripheralDockBatteryDark => L("The ring's brightness is 0, so the battery colors won't show: raise Brightness.", "O brilho do anel é 0, então as cores da bateria não aparecem: aumente o Brilho.");

    public static string LightingEffectName(LightingEffect e) => e switch
    {
        LightingEffect.Off => L("Off", "Desligado"), LightingEffect.Static => L("Static", "Estático"), LightingEffect.Breathing => L("Breathing", "Respiração"),
        LightingEffect.Spectrum => L("Spectrum", "Espectro"), _ => L("Other", "Outro"),
    };

    public static string PeripheralGamemodeValues(Peripherals.GamemodePeripheralEntry g, bool dock) =>
        string.Join(" · ", new[]
        {
            g.Dpi is { } d ? $"{d} DPI" : null, g.PollingHz is { } h ? $"{h} Hz" : null, g.Brightness == 0 ? (dock ? L("ring off", "anel desligado") : L("light off", "luz desligada")) : null,
            g.Effect is { } fx ? LightingEffectName(fx).ToLowerInvariant() + (g.Color is { } c ? $" #{c:X6}" : "") : null,
            g.DockBattery switch { true => L("battery on the ring", "bateria no anel"), false => L("no battery on the ring", "sem bateria no anel"), _ => null },
            g.RapidTrigger switch { true => $"rapid trigger {g.RapidTriggerMm ?? 0.1:0.##} mm", false => L("rapid trigger off", "rapid trigger desligado"), _ => null },
            g.LightBar switch { 0 => L("light bar off", "barra de luz desligada"), { } bar => L($"light bar #{bar:X6}", $"barra de luz #{bar:X6}") + (g.LightBarBrightness is { } lb and not 100 ? $" {lb} %" : ""), _ => null },
            g.AngleSnap switch { true => L("angle snap on", "correção de ângulo ligada"), false => L("angle snap off", "correção de ângulo desligada"), _ => null },
            g.Ripple switch { true => L("ripple control on", "controle de ripple ligado"), false => L("ripple control off", "controle de ripple desligado"), _ => null },
            g.DebounceMs is { } db ? L($"key response {db} ms", $"resposta da tecla {db} ms") : null,
            g.WinLock switch { true => L("Windows key locked", "tecla Windows bloqueada"), false => L("Windows key unlocked", "tecla Windows desbloqueada"), _ => null },
        }.OfType<string>()) is { Length: > 0 } s ? s : "—";

    public static string PeripheralGamemodeWinLock => L("Windows key", "Tecla Windows");
    public static string PeripheralGamemodeWinLocked => L("Locked", "Bloqueada");
    public static string PeripheralGamemodeWinUnlocked => L("Unlocked", "Desbloqueada");
    public static string PeripheralGamemodeExperimental => L("Experimental: gamemode on this device is covered by recorded or synthetic tests only, not checked on the device itself.", "Experimental: o gamemode neste dispositivo só é coberto por testes gravados ou sintéticos, sem verificação no próprio dispositivo.");

    public static string PeripheralGamemodeLightBarNote => L("When gamemode turns off, the light bar goes back to the color it has on this page (the controller can't report its own, so set it here first).", "Quando o gamemode desliga, a barra de luz volta à cor que tem nesta página (o controle não informa a própria cor, então defina-a aqui antes).");
    public static string PeripheralCouchLight => L("Light bar in couch mode", "Barra de luz no modo sofá");
    public static string PeripheralCouchLightNote => L("KOS Governor sets it while couch mode is on, on the cable and over Bluetooth. Controller's own leaves the light as the controller has it; Off turns it off. By game: each game's color is chosen on its page in couch mode. Couch mode's Controls tab has this same choice.", "O KOS Governor aplica enquanto o modo sofá está ligado, com cabo e por Bluetooth. A do controle deixa a luz como o controle a tem; Desligada apaga. Por jogo: a cor de cada jogo é escolhida na ficha dele no modo sofá. A aba Controles do modo sofá tem esta mesma escolha.");
    public static string PeripheralCouchLightOwn => L("Controller's own", "A do controle");
    public static string PeripheralCouchLightOff => L("Off", "Desligada");
    public static string PeripheralCouchLightFixed => L("One color", "Uma cor");
    public static string PeripheralCouchLightBattery => L("By battery", "Pela bateria");
    public static string PeripheralCouchLightGame => L("By game", "Por jogo");
    /// <summary>The light bar's colors in couch mode, in the engine's order (CouchLight.Colors).</summary>
    public static string[] PeripheralCouchLightColors => [L("Blue", "Azul"), L("Red", "Vermelho"), L("Green", "Verde"), L("Yellow", "Amarelo"), L("Pink", "Rosa"), L("Cyan", "Ciano"), L("Orange", "Laranja"), L("White", "Branco")];
    public static string PeripheralGamemodeLightBarUnknown => L("set the light bar on this page first: the controller can't report it, and gamemode needs it to put it back.", "defina a barra de luz nesta página antes: o controle não a informa, e o gamemode precisa dela para restaurá-la.");

    public static string PeripheralGamemodeRtInvalid(double max) => L($"the rapid-trigger step goes from 0.01 to {max} mm.", $"o passo do rapid trigger vai de 0.01 a {max} mm.");

    public static string PeripheralGamemodeLight => L("Light", "Luz");
    public static string PeripheralGamemodeRt => "Rapid trigger";
    public static string PeripheralGamemodeRtStep => L("Rapid-trigger step (mm)", "Passo do rapid trigger (mm)");
    public static string PeripheralGamemodeStoredNote => L("This device keeps every setting in its memory: gamemode writes it when it turns on and again when it turns off.", "Este dispositivo guarda cada configuração na própria memória: o gamemode a grava quando liga e de novo quando desliga.");
    public static string PeripheralSync => L("Lighting sync", "Sincronizar iluminação");
    public static string PeripheralSyncNote => L("The checked devices get this effect and color; a keyboard's brightness goes to 100 % if it was 0.", "Os dispositivos marcados recebem este efeito e esta cor; o brilho de um teclado vai a 100 % se estava em 0.");
    public static string PeripheralSyncApply => L("Apply to all", "Aplicar a todos");
    public static string PeripheralSyncNone => L("Check at least one device.", "Marque pelo menos um dispositivo.");
    public static string PeripheralShowInTray => L("Show in the tray", "Mostrar na bandeja");
    public static string PeripheralShowInTrayNote => L("KOS Engine shows this battery as its own icon in the taskbar tray (a ring that empties as it drops).", "O KOS Engine mostra esta bateria como um ícone próprio na bandeja da barra de tarefas (um anel que esvazia conforme ela cai).");
    public static string PeripheralShowOnBar => L("Show on KOS Bar", "Mostrar na KOS Bar");
    public static string PeripheralShowOnBarNote => L("KOS Bar shows this battery while it is on with its device batteries part (Tweaks › Visuals › Taskbar widget). The low-battery notice stays while the tray or KOS Bar shows the device.", "A KOS Bar mostra esta bateria enquanto estiver ligada com a parte das baterias (Ajustes › Visual › Widget da barra de tarefas). O aviso de bateria fraca continua enquanto a bandeja ou a KOS Bar mostrar o dispositivo.");
    public static string PeripheralBarShown => L("This battery shows on KOS Bar while the bar shows device batteries.", "Esta bateria aparece na KOS Bar enquanto a barra mostrar as baterias dos dispositivos.");
    public static string PeripheralBarHidden => L("This battery no longer shows on KOS Bar.", "Esta bateria não aparece mais na KOS Bar.");
    public static string PeripheralTrayShown => L("KOS Engine shows this battery in the tray.", "O KOS Engine mostra esta bateria na bandeja.");
    public static string PeripheralTrayHidden => L("KOS Engine no longer shows this battery in the tray.", "O KOS Engine não mostra mais esta bateria na bandeja.");

    public static string PeripheralGamemodeRingOffShort => L("Off", "Desligado");

    public static string PeripheralVendorApp(string app) => L($"{app} is running and may overwrite these settings.", $"{app} está em execução e pode sobrescrever estas configurações.");
    public static string PeripheralReadFailed(string message) => L($"The device couldn't be read: {message}", $"Não foi possível ler o dispositivo: {message}");
    public static string PeripheralWriteFailed(string message) => L($"Not changed: {message}", $"Não alterado: {message}");
    public static string PeripheralApplied(string what) => L($"{what} changed and read back from the device.", $"{what}: mudança feita e lida de volta do dispositivo.");

    // Corsair (SABRE v2 PRO, K65 RGB Mini, Virtuoso): the card of what the shared rows don't have
    public static string CorsairHeader => "Corsair";
    public static string CorsairMotionSync => "Motion sync";
    public static string CorsairAngleSnap => L("Angle snapping", "Correção de ângulo");
    public static string CorsairRipple => L("Ripple control", "Controle de ripple");
    public static string CorsairMotionSyncNote => L("Syncs the sensor with the USB polling.", "Sincroniza o sensor com o polling do USB.");
    public static string CorsairAngleSnapNote => L("Straightens nearly straight movements.", "Endireita movimentos quase retos.");
    public static string CorsairRippleNote => L("Smooths the sensor's jitter at high DPI; adds a little delay.", "Suaviza a trepidação do sensor em DPI alto; adiciona um pouco de atraso.");
    public static string CorsairLiftOff => L("Lift-off distance", "Distância de levantamento");
    public static string CorsairLiftLow => L("Low", "Baixa");
    public static string CorsairLiftMedium => L("Medium", "Média");
    public static string CorsairLiftHigh => L("High", "Alta");
    public static string CorsairLiftOffLocked => L("The lift-off distance follows the surface calibration while that is on, so it can't be changed here.", "A distância de levantamento segue a calibração de superfície enquanto ela está ligada, então não pode ser mudada aqui.");
    public static string CorsairButtonsHeader => L("Buttons", "Botões");
    public static string CorsairButtonsNote => L("Stored in the mouse. A left click always stays on one button.", "Gravado no mouse. O clique esquerdo sempre fica em algum botão.");
    public static string CorsairButton1 => L("1 · Left", "1 · Esquerdo");
    public static string CorsairButton2 => L("2 · Right", "2 · Direito");
    public static string CorsairButton3 => L("3 · Middle (wheel)", "3 · Meio (roda)");
    public static string CorsairButton4 => L("4 · Back", "4 · Voltar");
    public static string CorsairButton5 => L("5 · Forward", "5 · Avançar");
    public static string CorsairFnLeft => L("Left click", "Clique esquerdo");
    public static string CorsairFnRight => L("Right click", "Clique direito");
    public static string CorsairFnMiddle => L("Middle click", "Clique do meio");
    public static string CorsairFnBack => L("Back", "Voltar");
    public static string CorsairFnForward => L("Forward", "Avançar");
    public static string CorsairFnDpiCycle => L("DPI cycle", "Alternar DPI");
    public static string CorsairFnDpiUp => L("DPI up", "Aumentar DPI");
    public static string CorsairFnDpiDown => L("DPI down", "Diminuir DPI");
    public static string CorsairFnOff => L("Off", "Desligado");
    public static string CorsairFnCustom => L("Other (set in iCUE)", "Outra (definida no iCUE)");
    public static string CorsairButtonInvalid => L("choose one of the functions in the list; Other is a function set in iCUE.", "escolha uma das funções da lista; Outra é uma função definida no iCUE.");
    public static string CorsairWinLock => "Win Lock";
    public static string CorsairWinLockNote => L("Blocks the Windows key while it is on.", "Bloqueia a tecla Windows enquanto estiver ligado.");

    // Attack Shark X11 (its own card)
    public static string SharkHeader => "Attack Shark X11";
    public static string SharkRipple => L("Ripple control", "Controle de ripple");
    public static string SharkAngleSnap => L("Angle snap", "Correção de ângulo");
    public static string SharkRippleNote => L("Smooths the sensor's jitter at high DPI; adds a little delay.", "Suaviza a trepidação do sensor em DPI alto; adiciona um pouco de atraso.");
    public static string SharkAngleSnapNote => L("Straightens nearly straight movements.", "Endireita movimentos quase retos.");
    public static string SharkStagesHeader => L("DPI stages", "Níveis de DPI");
    public static string SharkStagesNote => L("50 to 22000 DPI (steps of 50 up to 10000, 100 up to 20000, then 200); the colour shows when the stage is chosen.", "50 a 22000 DPI (passos de 50 até 10000, de 100 até 20000, depois de 200); a cor aparece quando o nível é escolhido.");
    public static string SharkDeepSleep => L("Deep sleep after (minutes, 1 to 60)", "Suspensão profunda após (minutos, 1 a 60)");
    public static string SharkDebounce => L("Key response (ms, 4 to 50, even)", "Resposta da tecla (ms, 4 a 50, par)");
    public static string SharkButtonsHeader => L("Buttons", "Botões");
    public static string SharkButtonsNote => L("A left click always stays on one button. A macro is set in the macro editor below.", "O clique esquerdo sempre fica em algum botão. Uma macro é definida no editor de macros abaixo.");
    public static string SharkButtonLeft => L("1 · Left", "1 · Esquerdo");
    public static string SharkButtonRight => L("2 · Right", "2 · Direito");
    public static string SharkButtonMiddle => L("3 · Middle (wheel)", "3 · Meio (roda)");
    public static string SharkButtonFront => L("4 · Front side", "4 · Lateral frontal");
    public static string SharkButtonRear => L("5 · Rear side", "5 · Lateral traseira");
    public static string SharkFnLeft => L("Left click", "Clique esquerdo");
    public static string SharkFnRight => L("Right click", "Clique direito");
    public static string SharkFnMiddle => L("Middle click", "Clique do meio");
    public static string SharkFnForward => L("Forward", "Avançar");
    public static string SharkFnBack => L("Back", "Voltar");
    public static string SharkFnDouble => L("Double click", "Clique duplo");
    public static string SharkFnFire => L("Fire (rapid click)", "Disparo (clique rápido)");
    public static string SharkFnScrollUp => L("Scroll up", "Rolar para cima");
    public static string SharkFnScrollDown => L("Scroll down", "Rolar para baixo");
    public static string SharkFnTiltLeft => L("Tilt left", "Inclinar à esquerda");
    public static string SharkFnTiltRight => L("Tilt right", "Inclinar à direita");
    public static string SharkFnDpiCycle => L("DPI cycle", "Alternar DPI");
    public static string SharkFnDpiUp => L("DPI up", "Aumentar DPI");
    public static string SharkFnDpiDown => L("DPI down", "Diminuir DPI");
    public static string SharkFnPlayPause => L("Play / pause", "Reproduzir / pausar");
    public static string SharkFnNext => L("Next track", "Próxima faixa");
    public static string SharkFnPrevious => L("Previous track", "Faixa anterior");
    public static string SharkFnVolumeUp => L("Volume up", "Aumentar volume");
    public static string SharkFnVolumeDown => L("Volume down", "Diminuir volume");
    public static string SharkFnMute => L("Mute", "Mudo");
    public static string SharkFnOff => L("Off", "Desligado");
    public static string SharkFnKey => L("Key", "Tecla");
    public static string SharkFnMacro => "Macro";
    public static string SharkButtonInvalid => L("choose a function (and a key for Key; a macro is set in the macro editor).", "escolha uma função (e uma tecla para Tecla; uma macro é definida no editor de macros).");
    public static string SharkColorInvalid => L("the colour is #RRGGBB.", "a cor é #RRGGBB.");
    public static string SharkMacroHeader => "Macro";
    public static string SharkMacroButton => L("On button", "No botão");
    public static string SharkMacroLoopsLabel => L("Times", "Vezes");
    public static string SharkMacroTimes => L("Run the number of times", "Executar o número de vezes");
    public static string SharkMacroUntilPressed => L("Repeat until pressed again", "Repetir até pressionar de novo");
    public static string SharkMacroWhileHeld => L("Repeat while held", "Repetir enquanto pressionado");
    public static string SharkMacroStepsNote => L("One step per line: key down|up and the delay before it in ms (0 to 1270), e.g. \"A down 10\". Mouse1..5 are the mouse buttons. Up to 50 steps.", "Um passo por linha: tecla down|up e o atraso antes dele em ms (0 a 1270), por exemplo \"A down 10\". Mouse1..5 são os botões do mouse. Até 50 passos.");
    public static string SharkMacroSave => L("Save to the button", "Salvar no botão");
    public static string SharkMacroLength => L("a macro takes 1 to 50 steps.", "uma macro tem de 1 a 50 passos.");
    public static string SharkMacroDelay => L("a step's delay goes from 0 to 1270 ms.", "o atraso de um passo vai de 0 a 1270 ms.");
    public static string SharkMacroLoopsInvalid => L("the number of times goes from 1 to 255.", "o número de vezes vai de 1 a 255.");
    public static string SharkMacroNotAcknowledged => L("The mouse didn't confirm the macro, so the button wasn't changed. Try again with the mouse awake.", "O mouse não confirmou a macro, então o botão não foi alterado. Tente de novo com o mouse acordado.");
    public static string SharkGmDebounce => L("Key response in gamemode (ms; empty keeps it)", "Resposta da tecla no gamemode (ms; vazio mantém)");
    public static string SharkGmDebounceInvalid => L("the key response goes from 4 to 50 ms, even.", "a resposta da tecla vai de 4 a 50 ms, em número par.");
    public static string SharkMacroNote => L("The mouse can't report macros: the button runs this one now, but the steps themselves can't be read back.", "O mouse não informa macros: o botão executa esta agora, mas os passos em si não podem ser lidos de volta.");
    public static string SharkStage(int n) => L($"DPI stage {n}", $"Nível de DPI {n}");
    public static string SharkStageLabel(int n) => L($"Stage {n}", $"Nível {n}");
    public static string SharkStageColor(int n) => L($"Stage {n} color (click a stage's color to choose it)", $"Cor do nível {n} (clique na cor de um nível para escolhê-lo)");
    public static string SharkButton(string label) => L($"Button {label}", $"Botão {label}");
    public static string SharkMacro(string label) => L($"Macro on button {label}", $"Macro no botão {label}");
    public static string PeripheralProfile => L("Onboard profile", "Perfil interno");
    public static string PeripheralSwitches => "Switches";
    public static string PeripheralActuation => L("Actuation (mm)", "Acionamento (mm)");
    public static string PeripheralRapidTrigger => "Rapid trigger";
    public static string PeripheralRtPress => L("Press step (mm)", "Passo ao pressionar (mm)");
    public static string PeripheralRtRelease => L("Release step (mm)", "Passo ao soltar (mm)");
    public static string PeripheralDeadZone => L("Bottom dead zone (mm)", "Zona morta inferior (mm)");
    public static string PeripheralSwitchesNote => L("Applies the same travel to every key of the active profile (the release point follows the actuation); each key keeps its mode (snap tap, dynamic keystroke…).", "Aplica o mesmo curso a todas as teclas do perfil ativo (o ponto de soltura segue o acionamento); cada tecla mantém o modo dela (snap tap, toque dinâmico…).");
    public static string PeripheralSwitchesMixed => L("The keys have different values now: a change here sets these on every key.", "As teclas estão com valores diferentes agora: uma mudança aqui define estes em todas as teclas.");
    public static string PeripheralKeysMixed => L("The chosen keys have different values now: a change here sets these on each of them.", "As teclas escolhidas estão com valores diferentes agora: uma mudança aqui define estes em cada uma delas.");
    public static string PeripheralKeysAll => L("No key chosen: a change sets every key. Click keys to set only those.", "Nenhuma tecla escolhida: uma mudança define todas as teclas. Clique em teclas para definir só essas.");
    public static string PeripheralKeysSelectAll => L("All keys", "Todas as teclas");
    public static string PeripheralKeysClear => L("Clear", "Limpar");
    public static string PeripheralSwitchesInvalid => L("enter the travel in millimetres, like 1.5.", "digite o curso em milímetros, como 1.5.");
    public static string PeripheralTravel => L("Key travel", "Curso da tecla");
    public static string PeripheralTravelStart => L("Show key travel", "Mostrar curso da tecla");
    public static string PeripheralTravelStop => L("Stop", "Parar");
    public static string PeripheralTravelHint => L("Press a key: how far it goes shows here live. Nothing is stored.", "Pressione uma tecla: o quanto ela desce aparece aqui ao vivo. Nada é gravado.");
    public static string PeripheralTravelKey(int slot, double mm) => L($"Key slot {slot}: {mm:0.00} mm", $"Posição de tecla {slot}: {mm:0.00} mm");
    public static string PeripheralTravelFailed(string problem) => L($"The key travel couldn't start: {problem}", $"Não foi possível iniciar o curso da tecla: {problem}");
    public static string PeripheralKeyMode => L("Key mode", "Modo da tecla");
    public static string PeripheralModePlain => "Normal";
    public static string PeripheralModeSnap => "Snap tap";
    public static string PeripheralModeToggle => L("Toggle", "Alternar");
    public static string PeripheralModeModTap => "Mod-tap";
    public static string PeripheralModeDks => L("Dynamic keystroke", "Toque dinâmico");
    public static string PeripheralModeRepeat => L("Repeat while latched", "Repetir enquanto travada");
    public static string PeripheralModeHoldKey => L("Hold", "Segurar");
    public static string PeripheralModeTapKey => L("Tap", "Toque");
    public static string PeripheralModeHoldMs => L("Hold after (ms)", "Segurar após (ms)");
    public static string PeripheralModeFirstPoint => L("First point (mm)", "Primeiro ponto (mm)");
    public static string PeripheralModeNone => "—";
    public static string PeripheralModeSnapNote => L("Snap tap pairs the two chosen keys: pressing one releases the other.", "O snap tap emparelha as duas teclas escolhidas: pressionar uma solta a outra.");
    public static string PeripheralModeSnapNeedsTwo => L("Choose exactly two keys for snap tap.", "Escolha exatamente duas teclas para o snap tap.");
    public static string PeripheralModeOneKey => L("Choose one key to change its mode (two for snap tap).", "Escolha uma tecla para mudar o modo dela (duas para o snap tap).");
    public static string PeripheralModeToggleNote => L("A press latches the key down, the next press releases it.", "Um toque trava a tecla pressionada, o próximo toque a solta.");
    public static string PeripheralModeModTapNote => L("Tapped, the key sends Tap; held longer than the time, it sends Hold.", "Tocada, a tecla envia Toque; segurada por mais que o tempo, envia Segurar.");
    public static string PeripheralModeDksNote => L("Up to four keys, each with an action at: press past the first point, press past actuation, release above actuation, release above the first point.", "Até quatro teclas, cada uma com uma ação ao: pressionar além do primeiro ponto, pressionar além do acionamento, soltar acima do acionamento, soltar acima do primeiro ponto.");
    public static string PeripheralModeSet => L("Set key mode", "Definir modo da tecla");
    public static string PeripheralModeInvalid => L("check the key mode's values.", "confira os valores do modo da tecla.");
    public static string[] PeripheralDksCells => ["—", L("Tap", "Toque"), L("Press", "Pressionar"), L("Hold", "Segurar")];
    public static string PeripheralRemap => L("Remap", "Remapear");
    public static string PeripheralRemapKey => L("Key", "Tecla");
    public static string PeripheralRemapFn => L("With Fn", "Com Fn");
    public static string PeripheralRemapDefault => L("Restore default", "Restaurar padrão");
    public static string PeripheralRemapOther => L("(other)", "(outra)");
    public static string PeripheralMacros => "Macros";
    public static string PeripheralMacroSlot => "Macro";
    public static string PeripheralMacroRepeat => L("Repeat", "Repetir");
    public static string PeripheralMacroSteps => L("Steps, one per line: key down|up delay-ms (Mouse1..Mouse5 for buttons). Example: A down 20", "Passos, um por linha: tecla down|up atraso-ms (Mouse1..Mouse5 para botões). Exemplo: A down 20");
    public static string PeripheralMacroLoad => L("Read", "Ler");
    public static string PeripheralMacroSave => L("Save", "Salvar");
    public static string PeripheralMacroClear => L("Clear", "Limpar");
    public static string PeripheralMacroBind => L("Run on the chosen key", "Executar na tecla escolhida");
    public static string PeripheralMacroBindNote => L("Choose one key to run the macro on it.", "Escolha uma tecla para executar a macro nela.");
    public static string PeripheralPicture => L("Per-key colors", "Cores por tecla");
    public static string PeripheralPicturePaint => L("Paint chosen keys", "Pintar teclas escolhidas");
    public static string PeripheralPictureFill => L("Fill all", "Preencher tudo");
    public static string PeripheralPictureSend => L("Send to keyboard", "Enviar ao teclado");
    public static string PeripheralPictureNote => L("The keyboard can't report its per-key colors, so this picture starts from one color and is kept on this page only. Send replaces the keyboard's picture and shows it; one send every 10 s.", "O teclado não informa as cores por tecla, então esta imagem começa de uma cor só e fica guardada só nesta página. Enviar substitui a imagem do teclado e a mostra; um envio a cada 10 s.");
    public static string PeripheralPictureSent => L("Per-key colors sent and the picture mode is on. The keyboard can't report its colors back, so they aren't confirmed: check the keys.", "Cores por tecla enviadas e o modo de imagem está ligado. O teclado não informa as cores de volta, então elas não foram confirmadas: confira as teclas.");
    public static string[] PeripheralMacroModes => [L("Repeat count", "Repetir N vezes"), L("Toggle", "Alternar"), L("While held", "Enquanto pressionado")];
    public static string PeripheralMacroInvalid(int line) => L($"step {line} isn't \"key down|up ms\".", $"o passo {line} não está no formato \"tecla down|up ms\".");
    public static string PeripheralKeysChosen(int n) => n == 1 ? L("1 key chosen: a change sets only it.", "1 tecla escolhida: uma mudança define só ela.") : L($"{n} keys chosen: a change sets only them.", $"{n} teclas escolhidas: uma mudança define só elas.");
    public static string PeripheralSwitchesRange(double step) => L($"0.1 to 3.3 mm, steps of {step:0.###} mm", $"0.1 a 3.3 mm, passos de {step:0.###} mm");
    public static string PeripheralSwitchesStored(int? profile) => L($"The switch travel is stored in the keyboard's profile {profile?.ToString() ?? "(active)"}, not just for this session.", $"O curso dos switches fica gravado no perfil {profile?.ToString() ?? "(ativo)"} do teclado, não só nesta sessão.");
    public static string PeripheralProfileItem(int n) => L($"Profile {n}", $"Perfil {n}");
    public static string PeripheralProfileApplied(int n) => L($"Profile {n} is active and read back; the settings shown are now that profile's.", $"O perfil {n} está ativo e foi lido de volta; as configurações mostradas agora são desse perfil.");

    public static string PeripheralPollingApplied(int hz) => L($"Polling rate set to {hz} Hz and read back. Check it in Latency › Mouse.", $"Taxa de polling definida para {hz} Hz e lida de volta. Confira em Latência › Mouse.");
    public static string PeripheralUntestedApplied(string what) => L($"{what} changed on an untested model: check the device behaves as expected.", $"{what}: mudança feita em um modelo não testado; confira se o dispositivo se comporta como esperado.");
    public static string PeripheralStage(int n, DpiStage s) => s.X == s.Y ? $"{n}: {s.X}" : $"{n}: {s.X}×{s.Y}";
    public static string PeripheralDpiRange(PeripheralDpi d) => $"{d.Min}–{d.Max}";

    public static string PeripheralsReadFailed(string message) => L($"The HID devices couldn't be read: {message}", $"Não foi possível ler os dispositivos HID: {message}");
    public static string PeripheralUnnamed(ushort vendorId, ushort productId) => L($"HID device {HidIds(vendorId, productId)}", $"Dispositivo HID {HidIds(vendorId, productId)}");
    public static string HidIds(ushort vendorId, ushort productId) => $"{vendorId:X4}:{productId:X4}";
    public static string HidInterface(int number) => number < 0 ? "—" : $"MI_{number:X2}";
    public static string HidCollectionNumber(int number) => number < 0 ? "—" : $"COL{number:X2}";
    /// <summary>Interface and collection together (MI_01 COL02, MI_00, COL01), "—" when the path has neither.</summary>
    public static string HidLocation(int iface, int collection) =>
        string.Join(" ", new[] { iface < 0 ? null : HidInterface(iface), collection < 0 ? null : HidCollectionNumber(collection) }.OfType<string>()) is { Length: > 0 } s ? s : "—";
    /// <summary>bcdDevice as major.minor (0x0200 → 2.00).</summary>
    public static string HidRevision(ushort bcd) => $"{bcd >> 8:X}.{bcd & 0xFF:X2}";

    public static string PeripheralKindName(PeripheralKind kind) => kind switch
    {
        PeripheralKind.Mouse => "Mouse", PeripheralKind.Keyboard => L("Keyboard", "Teclado"), PeripheralKind.Headset => "Headset",
        PeripheralKind.Controller => L("Controller", "Controle"), _ => L("Other HID device", "Outro dispositivo HID"),
    };

    public static string HidUsage(ushort page, ushort usage) => $"{page:X4}:{usage:X4}" + (HidUsageName(page, usage) is { } name ? $" · {name}" : "");

    /// <summary>The name of the common top-level usages; null for the others.</summary>
    public static string? HidUsageName(ushort page, ushort usage) => (page, usage) switch
    {
        (0x01, 0x01) => L("Pointer", "Ponteiro"), (0x01, 0x02) => "Mouse", (0x01, 0x04) => "Joystick", (0x01, 0x05) => "Gamepad",
        (0x01, 0x06) => L("Keyboard", "Teclado"), (0x01, 0x07) => L("Keypad", "Teclado numérico"), (0x01, 0x80) => L("System control", "Controle do sistema"),
        (0x0B, 0x05) => "Headset", (0x0C, 0x01) => L("Consumer control", "Controle de mídia"), (0x0D, _) => L("Digitizer", "Digitalizador"), (0x84 or 0x85, _) => L("Power", "Energia"),
        ( >= 0xFF00, _) => L("Vendor-defined", "Definido pelo fabricante"),
        _ => null,
    };

    /// <summary>
    /// A device as text for a support request: ids, product string and every collection. Never the device path or instance id, which
    /// can carry a serial number or a Bluetooth address.
    /// </summary>
    public static string PeripheralReport(HidDevice device)
    {
        var s = new StringBuilder();
        s.AppendLine(L("KOS Toolbox device report", "Relatório de dispositivo do KOS Toolbox"));
        s.AppendLine($"{PeripheralProduct}: {device.Product ?? L("(none)", "(nenhum)")}");
        s.AppendLine($"{PeripheralVidPid}: {HidIds(device.VendorId, device.ProductId)}");
        s.AppendLine($"{PeripheralRevision}: {HidRevision(device.Version)}");
        s.AppendLine($"{Bluetooth}: {(device.Bluetooth ? L("yes", "sim") : L("no", "não"))}");
        s.AppendLine($"{PeripheralKindLabel}: {PeripheralKindName(device.Kind)}");
        s.AppendLine($"{PeripheralCollections} ({device.Collections.Count}):");
        foreach (var c in device.Collections)
            s.AppendLine($"  {HidInterface(c.Interface),-6} {HidCollectionNumber(c.Collection),-6} {HidUsage(c.UsagePage, c.Usage),-28}"
                + L($"  input {c.InputLength,3}  output {c.OutputLength,3}  feature {c.FeatureLength,3}", $"  entrada {c.InputLength,3}  saída {c.OutputLength,3}  recurso {c.FeatureLength,3}"));
        s.AppendLine(HidLengthsNote);
        return s.ToString();
    }
}
