using System.Globalization;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the GPU page.</summary>
public static partial class Txt
{
    public static string PageGpu => "GPU";
    public static string PageGpuSubtitle => L("NVIDIA monitoring, overclocking, thermal target, V/F curve and fan control.", "Monitoramento NVIDIA, overclock, alvo térmico, curva V/F e controle das ventoinhas.");
    public static string NvmlMissing => L("NVIDIA's management library (nvml.dll) wasn't found. It's installed with the NVIDIA driver.", "A biblioteca de gerenciamento da NVIDIA (nvml.dll) não foi encontrada. Ela é instalada com o driver NVIDIA.");
    public static string GpuInitFailed(string reason, int code) => L($"NVIDIA's management library couldn't start: {reason} ({code}). Use Refresh to try again.", $"A biblioteca de gerenciamento da NVIDIA não conseguiu iniciar: {reason} ({code}). Use Atualizar para tentar de novo.");
    public static string GpuNoNvidia => L("No NVIDIA GPU was found.", "Nenhuma GPU NVIDIA foi encontrada.");
    public static string GpuOtherAdapters(IEnumerable<string> names) => L($"Not supported yet (only NVIDIA cards are supported for now): {string.Join(", ", names)}.", $"Ainda sem suporte (por enquanto só placas NVIDIA têm suporte): {string.Join(", ", names)}.");
    public static string GpuNotExported(string function) => L($"This driver doesn't provide {function}. Updating the NVIDIA driver may enable it.", $"Este driver não oferece {function}. Atualizar o driver NVIDIA pode ativar isso.");
    public static string GpuUnnamed => L("NVIDIA GPU", "GPU NVIDIA");
    public static string GpuInvalidDevice(string id) => L($"No NVIDIA GPU has the PCI bus id {id}.", $"Nenhuma GPU NVIDIA tem o id de barramento PCI {id}.");
    public static string GpuDriver(string? version) => version is null ? "" : $"Driver {version}";
    public static string GpuReadFailed(string message) => L($"The GPU couldn't be read: {message}", $"Não foi possível ler a GPU: {message}");
    public static string GpuDriverReset => L("The display driver restarted: readings are back. Its clocks, limits and fans went back to defaults; apply your settings again (or turn on Apply at sign-in to have them reapplied by themselves).", "O driver de vídeo reiniciou: as leituras voltaram. Clocks, limites e ventoinhas voltaram ao padrão; aplique suas configurações de novo (ou ligue Aplicar no login para que sejam reaplicadas sozinhas).");
    public static string GpuDriverResetReapplied => L("The display driver restarted: readings are back and the settings saved for sign-in were applied again.", "O driver de vídeo reiniciou: as leituras voltaram e as configurações salvas para o login foram aplicadas de novo.");
    public static string GpuDriverResetGovernor => L("The display driver restarted: readings are back; KOS Engine is applying the settings saved for sign-in again.", "O driver de vídeo reiniciou: as leituras voltaram; o KOS Engine está aplicando de novo as configurações salvas para o login.");

    // ---------- monitoring ----------
    public static string GpuMonitor => L("Live readings", "Leituras ao vivo");
    public static string GpuMonitorNote => L("Updated every second while this page is open.", "Atualizadas a cada segundo enquanto esta página está aberta.");
    public static string GpuTemperature => L("Temperature", "Temperatura");
    public static string GpuCoreClock => L("Core clock", "Clock do núcleo");
    public static string GpuMemoryClock => L("Memory clock", "Clock da memória");
    public static string GpuSmClock => L("SM clock", "Clock SM");
    public static string GpuXbarClock => L("XBAR clock", "Clock XBAR");
    public static string GpuSysClock => L("SYS clock", "Clock SYS");
    public static string GpuClockEffective(uint mhz, uint effectiveMhz) => L($"{mhz} MHz · effective {effectiveMhz} MHz", $"{mhz} MHz · efetivo {effectiveMhz} MHz");
    public static string GpuLoad => L("GPU load", "Carga da GPU");
    public static string GpuMemoryControllerLoad => L("Memory controller load", "Carga do controlador de memória");
    public static string GpuPowerDraw => L("Power draw", "Consumo de energia");
    public static string GpuVram => "VRAM";
    public static string GpuPcie => L("PCIe link", "Link PCIe");
    public static string GpuPState => L("Dynamic P-state", "P-state dinâmico");
    public static string GpuFanSpeed => L("Fan speed", "Ventoinha");
    public static string GpuThermalSlowdown => L("Thermal slowdown", "Redução térmica");
    public static string GpuHotspot => L("Hotspot temperature", "Temperatura do hotspot");
    public static string GpuMemoryJunction => L("Memory junction", "Junção da memória");
    public static string GpuVoltage => L("GPU voltage", "Tensão da GPU");
    public static string GpuBandwidth => L("PCIe bandwidth", "Largura de banda PCIe");
    public static string GpuFanN(int index) => L($"Fan {index + 1}", $"Ventoinha {index + 1}");
    public static string GpuPcieLink(uint? gen, uint? width, uint? genMax, uint? widthMax) => L($"Gen {N(gen)} x{N(width)} (max Gen {N(genMax)} x{N(widthMax)})", $"Gen {N(gen)} x{N(width)} (máx. Gen {N(genMax)} x{N(widthMax)})");
    public static string GpuVramUsage(ulong used, ulong total) => FormattableString.Invariant($"{used / 1048576:N0} / {total / 1048576:N0} MB");
    public static string GpuPowerDrawText(uint mw, uint? limitMw) => limitMw is { } l ? $"{W1(mw)} / {W(l)} W" : $"{W1(mw)} W";
    static string W1(uint mw) => (mw / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
    static string N(uint? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "?";

    // ---------- gamemode (KOS Governor) ----------
    public static string GpuGamemodeTitle => "Gamemode";
    public static string GpuGamemodeNote => L("KOS Engine writes these profiles when gamemode turns on and off (by hand or automatically with a game); they are chosen in Games › Every game. Before writing the gamemode profile it saves what the card has, and \"Back to how it was\" puts that back when gamemode turns off. A profile with a fan curve runs that curve while it is on. Saving a chosen profile here updates the values gamemode writes.", "O KOS Engine grava estes perfis quando o gamemode liga e desliga (à mão ou automaticamente com um jogo); eles são escolhidos em Jogos › Todos os jogos. Antes de gravar o perfil do gamemode, ele salva o que a placa tem, e \"Voltar como estava\" devolve isso quando o gamemode desliga. Um perfil com curva da ventoinha roda essa curva enquanto está ligado. Salvar aqui um perfil escolhido atualiza os valores que o gamemode grava.");
    public static string GpuGamemodeNone => L("Don't change the card", "Não mudar a placa");
    public static string GpuGamemodeBack => L("Back to how it was", "Voltar como estava");
    public static string GpuGamemodeNeedsAdmin => L("Choosing gamemode profiles needs the toolbox running as administrator (Settings › Restart as administrator).", "Escolher perfis do gamemode exige o Toolbox rodando como administrador (Configurações › Reiniciar como administrador).");
    public static string GpuGamemodeSaved(string on, string off, string? onValues, string? offValues) => L($"KOS Governor gamemode: on → {on}{(onValues is null ? "" : $" ({onValues})")}; off → {off}{(offValues is null ? "" : $" ({offValues})")}.", $"Gamemode do KOS Governor: ligado → {on}{(onValues is null ? "" : $" ({onValues})")}; desligado → {off}{(offValues is null ? "" : $" ({offValues})")}.");
    public static string GpuGamemodeInvalid(string profile, string problem) => L($"Profile \"{profile}\" can't be used for gamemode on this card: {problem}", $"O perfil \"{profile}\" não pode ser usado no gamemode nesta placa: {problem}");
    public static string GpuGamemodeSuspended(string profile) => L($"Profile \"{profile}\" is paused: KOS Engine started writing it and never finished (the PC may have crashed). Choose it again to turn it back on.", $"O perfil \"{profile}\" está pausado: o KOS Engine começou a gravá-lo e nunca terminou (o PC pode ter travado). Escolha-o de novo para religá-lo.");

    // ---------- tuning ----------
    public static string GpuTuningNote => L("Overclocking can make games, apps or the driver crash, and a wrong fan speed can overheat the card. Changes reset when the driver or Windows restarts; \"Apply at sign-in\" writes them again at every sign-in, and opening the toolbox applies the chosen profile. Changing these values needs administrator rights.", "O overclock pode travar jogos, aplicativos ou o driver, e uma velocidade de ventoinha errada pode superaquecer a placa. As mudanças voltam ao padrão quando o driver ou o Windows reinicia; \"Aplicar no login\" as grava de novo a cada login, e abrir o Toolbox aplica o perfil escolhido. Mudar estes valores exige direitos de administrador.");
    public static string GpuPowerLimit => L("Power limit (W)", "Limite de energia (W)");
    public static string GpuCoreOffset => L("Core clock offset (MHz)", "Offset do núcleo (MHz)");
    public static string GpuMemOffset => L("Memory clock offset (MHz)", "Offset da memória (MHz)");
    public static string GpuXbarOffset => L("XBAR clock offset (MHz)", "Offset do clock XBAR (MHz)");
    public static string GpuSysOffset => L("SYS clock offset (MHz)", "Offset do clock SYS (MHz)");
    public static string GpuAuxOffsetHint => L("The driver gives no range for this clock. Above ±300 MHz isn't recommended.", "O driver não informa uma faixa para este clock. Acima de ±300 MHz não é recomendado.");
    public static string GpuAuxOffsetHigh => L("Not recommended: more than ±300 MHz. The driver sets no limit here, so a value this far can crash games or the driver.", "Não recomendado: mais de ±300 MHz. O driver não põe limite aqui, então um valor tão longe pode travar jogos ou o driver.");
    public static string GpuAuxOffsetUnavailable => L("This card doesn't offer XBAR and SYS offsets.", "Esta placa não oferece offsets de XBAR e SYS.");
    public static string GpuAuxOffsetTooLarge(int maxMhz) => L($"Enter an offset from −{maxMhz} to +{maxMhz} MHz: the driver keeps it in kHz.", $"Digite um offset de −{maxMhz} a +{maxMhz} MHz: o driver o guarda em kHz.");
    public static string GpuAuxOffsetsRead(string xbar, string sys) => L($"Read back: XBAR {xbar}, SYS {sys}.", $"Lido de volta: XBAR {xbar}, SYS {sys}.");
    public static string GpuFan => L("Fan speed (%)", "Velocidade da ventoinha (%)");
    public static string GpuThermalLimit => L("Temperature target (°C)", "Alvo de temperatura (°C)");
    public static string GpuVfCurve => L("V/F curve", "Curva V/F");
    public static string GpuVfLock => L("V/F point lock", "Trava de ponto V/F");
    public static string GpuClockLock => L("Clock lock", "Trava de clock");
    /// <summary>The line under the V/F editor: the red dot (the clock and voltage now) and, where the driver keeps clock samples, their mean since the last reading (a second ago).</summary>
    public static string GpuVfLive(long mhz, double mv, uint? effectiveMhz) =>
        L($"Red: the card now, {mhz} MHz at {mv:0.#} mV", $"Vermelho: a placa agora, {mhz} MHz a {mv:0.#} mV")
        + (effectiveMhz is { } eff ? L($"; effective {eff} MHz over the last second.", $"; efetivo {eff} MHz no último segundo.") : ".");
    public static string GpuMinClock => L("Minimum clock (MHz)", "Clock mínimo (MHz)");
    public static string GpuMinClockUnavailable => L("The card's highest graphics clock couldn't be read.", "Não foi possível ler o clock gráfico máximo da placa.");
    public static string GpuMinClockConflict => L("The minimum clock and the clock lock can't both be on: the driver has one lock. Turn the clock lock off (V/F curve) first.", "O clock mínimo e a trava de clock não podem ficar ligados juntos: o driver tem uma trava só. Desligue antes a trava de clock (curva V/F).");
    public static string GpuMinClockHint(int max) => L($"0 = off, or 100 to {max}. The card's clock never goes below it (it doesn't idle at low clocks, which can stop long DPC times on the display driver); the highest clock stays free. Costs idle power and heat. A restart releases it; \"Apply at sign-in\" sets it again.", $"0 = desligado, ou 100 a {max}. O clock da placa nunca fica abaixo dele (ela não fica ociosa em clocks baixos, o que pode evitar tempos de DPC longos no driver de vídeo); o clock máximo fica livre. Custa energia e calor em repouso. Uma reinicialização o libera; \"Aplicar no login\" o define de novo.");
    public static string GpuMinClockOutOfRange(int max) => L($"Enter 0 (off) or a clock from 100 to {max} MHz.", $"Digite 0 (desligado) ou um clock de 100 a {max} MHz.");
    public static string GpuClockLockOutOfRange => L("The clock lock must be between 100 and 5000 MHz.", "A trava de clock precisa ficar entre 100 e 5000 MHz.");
    public static string GpuThermalNote => L("The temperature target changes the driver's target, not the card's shutdown threshold.", "O alvo de temperatura muda o alvo do driver, não o limite de desligamento da placa.");
    public static string GpuThermalSlowdownWarning => L("Not recommended. Off stops the driver from lowering the clocks when the card gets too hot, so it can run past its temperature target. Leave it on.", "Não recomendado. Desligado impede o driver de baixar os clocks quando a placa esquenta demais, então ela pode passar do alvo de temperatura. Deixe ligado.");
    public static string GpuThermalSlowdownUnavailable => L("The driver does not expose thermal slowdown control for this card.", "O driver não oferece controle da redução térmica para esta placa.");
    public static string GpuStartSlowdownKept(string profile) => L($"Profile \"{profile}\" turns thermal slowdown off. Opening the toolbox leaves it on: to turn it off, press Apply on the GPU page.", $"O perfil \"{profile}\" desliga a redução térmica. Abrir o Toolbox a deixa ligada: para desligá-la, clique em Aplicar na página GPU.");
    public static string GpuCurveNote => L("Choose a voltage point and stage its clock. Apply writes only the selected point deltas; the voltage anchors are fixed by the driver.", "Escolha um ponto de tensão e prepare o clock dele. Aplicar grava só as diferenças dos pontos escolhidos; as âncoras de tensão são fixadas pelo driver.");
    public static string GpuCurveUnavailable => L("The driver does not expose an editable V/F curve for this card.", "O driver não oferece uma curva V/F editável para esta placa.");
    public static string GpuLockUnavailable => L("The driver does not expose V/F point locking for this card.", "O driver não oferece trava de ponto V/F para esta placa.");
    public static string GpuThermalUnavailable => L("The driver does not expose an adjustable temperature target for this card.", "O driver não oferece um alvo de temperatura ajustável para esta placa.");
    public static string GpuCurveInvalid => L("A V/F point no longer matches the driver or exceeds its clock range. Refresh the page.", "Um ponto V/F não corresponde mais ao driver ou passa da faixa de clock dele. Atualize a página.");
    public static string GpuThermalOutOfRange(int min, int max) => L($"The temperature target must be from {min} to {max} °C.", $"O alvo de temperatura precisa ser de {min} a {max} °C.");
    public static string GpuThermalRange(int min, int max, int def) => L($"{min}–{max} °C · default {def} °C", $"{min}–{max} °C · padrão {def} °C");
    public static string GpuCurveRange(int min, int max) => L($"Per-point offset: {min:+0;-0;0} to {max:+0;-0;0} MHz", $"Offset por ponto: {min:+0;-0;0} a {max:+0;-0;0} MHz");
    public static string GpuFanFixed => L("Fixed speed", "Velocidade fixa");
    public static string GpuMemOffsetNote => L("In the units NVML uses for the memory clock domain. Some tools (for example MSI Afterburner) show a different scale, so the same number may not mean the same change.", "Nas unidades que o NVML usa para o domínio do clock da memória. Algumas ferramentas (por exemplo o MSI Afterburner) mostram outra escala, então o mesmo número pode não significar a mesma mudança.");
    public static string GpuFanFixedNote => L("A fixed speed stays until you choose Automatic again or the driver restarts; the card doesn't speed the fan up when it gets hot.", "Uma velocidade fixa fica até Automático ser escolhido de novo ou o driver reiniciar; a placa não acelera a ventoinha quando esquenta.");
    public static string GpuWattsRange(uint minMw, uint maxMw, uint defMw) => L($"{W(minMw)}–{W(maxMw)} W · default {W(defMw)} W", $"{W(minMw)}–{W(maxMw)} W · padrão {W(defMw)} W");
    public static string GpuMhzRange(int min, int max) => L($"{min:+0;-0;0} to {max:+0;-0;0} MHz", $"{min:+0;-0;0} a {max:+0;-0;0} MHz");
    public static string GpuPercentRange(uint min, uint max) => L($"{min}–{max} % (applied to every fan)", $"{min}–{max} % (aplicado a todas as ventoinhas)");
    public static string W(uint mw) => (mw / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
    public static string GpuResetDefaults => L("Reset to defaults", "Restaurar padrões");
    public static string GpuResetDefaultsTooltip => L("Stages default power and temperature targets, zero offsets, a stock V/F curve and automatic fan control", "Prepara os alvos padrão de energia e temperatura, offsets zerados, uma curva V/F de fábrica e controle automático das ventoinhas");
    public static string GpuEnterWatts => L("Enter the power limit in watts, for example 100 or 92.5.", "Digite o limite de energia em watts, por exemplo 100 ou 92.5.");
    public static string GpuEnterTemperature => L("Enter a whole temperature in °C.", "Digite uma temperatura inteira em °C.");
    public static string GpuEnterMhz => L("Enter a whole number of MHz, for example 100 or -50.", "Digite um número inteiro de MHz, por exemplo 100 ou -50.");
    public static string GpuEnterVfMhz => L("Enter a positive clock in MHz (up to three decimal places).", "Digite um clock positivo em MHz (até três casas decimais).");
    public static string GpuEnterPercent => L("Enter a whole percentage.", "Digite uma porcentagem inteira.");
    public static string GpuAllReadings(int count) => L($"All {count} readings", $"Todas as {count} leituras");
    public static string GpuFewerReadings => L("Fewer readings", "Menos leituras");
    public static string GpuReadBackNote => L("Every value is read back from the card.", "Cada valor é lido de volta da placa.");
    public static string VfStockCurve => L("Stock curve", "Curva de fábrica");
    public static string GpuPending(int count) => count == 1 ? L("1 change not applied", "1 mudança não aplicada") : L($"{count} changes not applied", $"{count} mudanças não aplicadas");
    public static string GpuApplied(int count) => L($"{count} value{(count == 1 ? "" : "s")} applied and verified.", $"{count} {(count == 1 ? "valor aplicado e verificado" : "valores aplicados e verificados")}.");
    public static string GpuNotConfirmed(IEnumerable<string> names) => L($"The GPU reports different values for: {string.Join(", ", names)}. Details are in the log.", $"A GPU informa valores diferentes para: {string.Join(", ", names)}. Os detalhes estão no log.");
    public static string GpuNoChanges => L("Nothing to apply: these are the current values.", "Nada para aplicar: estes são os valores atuais.");

    // ---------- validation ----------
    public static string GpuPowerFixed => L("This card doesn't allow changing its power limit.", "Esta placa não permite mudar o limite de energia.");
    public static string GpuNoFans => L("This card has no fans the driver can control.", "Esta placa não tem ventoinhas que o driver possa controlar.");
    public static string GpuFanRangeInvalid(uint min, uint max) => L($"The driver reported an invalid fan range ({min}–{max} %).", $"O driver informou uma faixa de ventoinha inválida ({min}–{max} %).");
    public static string GpuOffsetNotSupported => L("The driver reports that clock offsets aren't supported on this card through NVML (NVIDIA's public API). Tools like MSI Afterburner use other, private interfaces.", "O driver informa que offsets de clock não têm suporte nesta placa pelo NVML (a API pública da NVIDIA). Ferramentas como o MSI Afterburner usam outras interfaces, privadas.");
    public static string GpuOffsetFixed => L("The driver reports no adjustable range for this clock.", "O driver não informa uma faixa ajustável para este clock.");
    public static string GpuNoOffsetApi => L("This driver doesn't offer clock offsets through NVML (nvmlDeviceSetClockOffsets or the older VF offset functions).", "Este driver não oferece offsets de clock pelo NVML (nvmlDeviceSetClockOffsets ou as funções antigas de offset VF).");
    public static string GpuNothingToApply => L("The request has no values to apply.", "O pedido não tem valores para aplicar.");
    public static string GpuPowerOutOfRange(uint minMw, uint maxMw) => L($"The power limit must be from {W(minMw)} to {W(maxMw)} W.", $"O limite de energia precisa ser de {W(minMw)} a {W(maxMw)} W.");
    public static string GpuOffsetOutOfRange(int min, int max) => L($"The offset must be from {min} to {max} MHz.", $"O offset precisa ser de {min} a {max} MHz.");
    public static string GpuFanMixed => L("Choose either automatic fan control or a fixed speed.", "Escolha controle automático das ventoinhas ou uma velocidade fixa.");
    public static string GpuFanOutOfRange(uint min, uint max) => L($"The fan speed must be from {min} to {max} %.", $"A velocidade da ventoinha precisa ser de {min} a {max} %.");

    // ---------- apply at logon ----------
    public static string GpuSignIn => L("Apply at sign-in", "Aplicar no login");
    public static string GpuSignInNote => L("Saves the current values (power, temperature, offsets, V/F points and fan) and applies them each time you sign in, through the scheduled task \"KOS Toolbox GPU tuning\". The values are checked against the card's limits every time.", "Salva os valores atuais (energia, temperatura, offsets, pontos V/F e ventoinha) e os aplica a cada login, pela tarefa agendada \"KOS Toolbox GPU tuning\". Os valores são conferidos com os limites da placa toda vez.");
    public static string GpuSignInNeedsProgramFiles => L("\"Apply at sign-in\" runs the toolbox as administrator at every sign-in, so it needs the toolbox installed in Program Files.", "\"Aplicar no login\" executa o Toolbox como administrador a cada login, então exige o Toolbox instalado em Program Files.");
    public static string GpuPendingFirst => L("Apply or discard the pending changes first.", "Aplique ou descarte as mudanças pendentes primeiro.");
    public static string GpuSignInOn => L("Saved. These values are applied at every sign-in.", "Salvo. Estes valores são aplicados a cada login.");
    public static string GpuSignInOff => L("The sign-in task was removed.", "A tarefa de login foi removida.");
    public static string GpuSignInNotConfirmed => L("The scheduled task wasn't found after the change. Details are in the log.", "A tarefa agendada não foi encontrada depois da mudança. Os detalhes estão no log.");
    public static string GpuSignInStillOn => L("The scheduled task still exists after the change. Details are in the log.", "A tarefa agendada ainda existe depois da mudança. Os detalhes estão no log.");
    // ---------- profile applied when the toolbox opens ----------
    public static string GpuStartApplied(string profile) => L($"GPU profile \"{profile}\" applied.", $"Perfil de GPU \"{profile}\" aplicado.");
    public static string GpuStartFailed(string profile, string? reason) => L($"GPU profile \"{profile}\" wasn't applied: {reason}", $"O perfil de GPU \"{profile}\" não foi aplicado: {reason}");
    public static string GpuStartInvalid(string profile) => L($"GPU profile \"{profile}\" has values this card doesn't accept, so it wasn't applied. Open GPU › Overclock to fix them.", $"O perfil de GPU \"{profile}\" tem valores que esta placa não aceita, então não foi aplicado. Abra GPU › Overclock para corrigi-los.");
    public static string GpuStartSkipped(string profile) => L($"GPU profile \"{profile}\" wasn't applied: the last time, Windows or the toolbox closed while it was being applied. Apply it on GPU › Overclock to turn this back on.", $"O perfil de GPU \"{profile}\" não foi aplicado: da última vez, o Windows ou o Toolbox fechou enquanto ele era aplicado. Aplique-o em GPU › Overclock para religar isto.");

    // ---------- VRAM test (memtest_vulkan, downloaded on demand) ----------
    public static string VramTestTitle => L("VRAM test", "Teste de VRAM");
    public static string VramTestStart => L("Test VRAM", "Testar VRAM");
    public static string VramTestStop => L("Stop", "Parar");
    public static string VramTestDuration => L("Duration", "Duração");
    public static string VramTestNote => L("Writes and checks the card's video memory with memtest_vulkan (zlib license, by GpuZelenograd), to find memory errors after a memory overclock. The first test downloads it from its official GitHub release (0.5.0, about 600 KB); it runs only when its SHA-256 matches the pinned one. It tests the first GPU it finds (a discrete card first) and changes no clock, fan or limit. It loads the card fully: close games first. Leaving the page or closing the toolbox stops it.", "Escreve e confere a memória de vídeo da placa com o memtest_vulkan (licença zlib, de GpuZelenograd), para achar erros de memória depois de um overclock de memória. O primeiro teste o baixa da release oficial no GitHub (0.5.0, cerca de 600 KB); ele só roda quando o SHA-256 corresponde ao fixado. Ele testa a primeira GPU que encontra (uma placa dedicada primeiro) e não muda nenhum clock, ventoinha ou limite. Ele carrega a placa por completo: feche os jogos antes. Sair da página ou fechar o Toolbox o interrompe.");
    public static string VramTestNeedsAdmin => L("The VRAM test needs the toolbox running as administrator (Settings › Restart as administrator).", "O teste de VRAM exige o Toolbox rodando como administrador (Configurações › Reiniciar como administrador).");
    public static string VramTestDownloading => L("Downloading memtest_vulkan...", "Baixando o memtest_vulkan...");
    public static string VramTestStarting => L("Starting...", "Iniciando...");
    public static string VramTestMinutes(int minutes) => minutes == 5 ? L("5 minutes (its standard test)", "5 minutos (o teste padrão dele)") : minutes < 60 ? L($"{minutes} minutes", $"{minutes} minutos") : L($"{minutes / 60} hour{(minutes >= 120 ? "s" : "")}", $"{minutes / 60} hora{(minutes >= 120 ? "s" : "")}");
    public static string MemtestWrongFile(string what) => L($"The memtest_vulkan file doesn't match the pinned one ({what}); it was not run.", $"O arquivo do memtest_vulkan não corresponde ao fixado ({what}); ele não foi executado.");
    public static string MemtestDownloadFailed(string why) => L($"memtest_vulkan couldn't be downloaded ({why}).", $"Não foi possível baixar o memtest_vulkan ({why}).");
    static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    static string Speeds(double write, double check) => L(FormattableString.Invariant($"write {write:0.0} GB/s, check {check:0.0} GB/s"), FormattableString.Invariant($"escrita {write:0.0} GB/s, conferência {check:0.0} GB/s"));
    public static string VramTestRunning(TimeSpan elapsed, TimeSpan total, long iterations, double write, double check, long errors) =>
        L($"Testing: {Clock(elapsed)} of {Clock(total)}", $"Testando: {Clock(elapsed)} de {Clock(total)}")
        + (iterations > 0 ? L($", {iterations:N0} passes, {Speeds(write, check)}", $", {iterations:N0} passadas, {Speeds(write, check)}") : "")
        + (errors > 0 ? L($", {errors:N0} errors so far", $", {errors:N0} erros até agora") : L(", no errors so far", ", nenhum erro até agora"));
    public static string VramTestErrors(long errors, TimeSpan elapsed) => L($"VRAM errors found ({errors:N0} after {Clock(elapsed)}). Lower the memory clock offset and test again.", $"Erros de VRAM encontrados ({errors:N0} após {Clock(elapsed)}). Baixe o offset do clock da memória e teste de novo.");
    public static string VramTestPassed(TimeSpan elapsed, long iterations, double write, double check, bool standardPassed, bool stoppedEarly) =>
        L($"No VRAM errors in {Clock(elapsed)} ({iterations:N0} passes, {Speeds(write, check)})", $"Nenhum erro de VRAM em {Clock(elapsed)} ({iterations:N0} passadas, {Speeds(write, check)})") +
        (standardPassed ? L(": its standard 5-minute test passed.", ": o teste padrão de 5 minutos passou.") : stoppedEarly ? L(". Stopped before the chosen time.", ". Interrompido antes do tempo escolhido.") : L(". Its standard test is 5 minutes; run longer for more confidence.", ". O teste padrão é de 5 minutos; rode por mais tempo para mais confiança."));
    public static string VramTestFailed(string why) => L($"The VRAM test couldn't run: {why}", $"Não foi possível rodar o teste de VRAM: {why}");
    public static string VramTestDevice(string device) => L($"Tested: {device}", $"Testado: {device}");
}
