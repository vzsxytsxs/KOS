namespace KosToolbox.Core.Text;

/// <summary>Texts for the Devices page.</summary>
public static partial class Txt
{
    public static string On => L("On", "Ligado");
    public static string Off => L("Off", "Desligado");
    public static string NotSet => L("Not set", "Não definido");
    public static string NotSetShort => "—";
    public static string Remove => L("Remove", "Remover");
    public static string Removing => L("Removing…", "Removendo…");

    // ---------- processors ----------
    public static string CpuListInvalid => L("Enter processors as numbers and ranges, for example 0-3,6.", "Digite os processadores como números e intervalos, por exemplo 0-3,6.");
    public static string CpuMaskOutOfRange => L("The processor mask includes processors this PC doesn't have.", "A máscara de processadores inclui processadores que este PC não tem.");
    public static string CpuOutOfRange(int count) => L($"This PC has {count} logical processors: use numbers from 0 to {count - 1}.", $"Este PC tem {count} processadores lógicos: use números de 0 a {count - 1}.");
    public static string CpuInfo(int count) => L($"This PC has {count} logical processors (0–{count - 1}).", $"Este PC tem {count} processadores lógicos (0–{count - 1}).");

    // ---------- Devices ----------
    public static string PageDevices => L("Devices", "Dispositivos");
    public static string PageDevicesSubtitle => L("Interrupt settings (MSI, priority, affinity) and devices that aren't connected anymore.", "Configurações de interrupção (MSI, prioridade, afinidade) e dispositivos que não estão mais conectados.");
    public static string TabInterrupts => L("Interrupts", "Interrupções");
    public static string TabGhostDevices => L("Ghost devices", "Dispositivos fantasma");
    public static string IrqNote => L("Settings for connected PCI devices, read from Enum\\…\\Device Parameters\\Interrupt Management (the values MSI utilities use). They take effect after restarting the device or Windows. A device that doesn't support MSI can stop working with it on; if Windows doesn't start, undo it in Safe Mode.", "Configurações dos dispositivos PCI conectados, lidas de Enum\\…\\Device Parameters\\Interrupt Management (os valores que os utilitários de MSI usam). Valem depois de reiniciar o dispositivo ou o Windows. Um dispositivo que não aceita MSI pode parar de funcionar com ele ligado; se o Windows não iniciar, desfaça no Modo de Segurança.");
    public static string DevicesChipMsi(int n) => L($"Supports MSI {n}", $"Aceita MSI {n}");
    public static string DevicesChipAll(int n) => L($"All devices {n}", $"Todos os dispositivos {n}");
    public static string DevicesAdviceCount(int n) => n == 1 ? L("1 thing could be better", "1 ponto pode melhorar") : L($"{n} things could be better", $"{n} pontos podem melhorar");
    public static string ColDevice => L("Device", "Dispositivo");
    public static string ColClass => L("Class", "Classe");
    public static string ColMsi => "MSI";
    public static string ColLimit => L("Limit", "Limite"); // KOS Governor's frame limit row
    public static string ColPriority => L("Priority", "Prioridade");
    public static string ColPolicy => L("Affinity", "Afinidade");
    public static string ColLastSeen => L("Last connected", "Última conexão");
    public static string ColInstanceId => L("Instance ID", "ID da instância");
    public static string LabelMsi => L("Interrupt mode", "Modo de interrupção");
    public static string LabelLimit => L("Message limit", "Limite de mensagens");
    public static string LabelPriority => L("Priority", "Prioridade");
    public static string LabelPolicy => L("Affinity", "Afinidade");
    public static string LabelCpus => L("Processors", "Processadores");
    public static string LimitHint => L("Empty = no limit (1–2048)", "Vazio = sem limite (1–2048)");
    public static string CpusHint => L("Used with \"Specified processors\", for example 2,4-5", "Usado com \"Specified processors\", por exemplo 2,4-5");
    public static string IrqLineBased => L("Line-based (MSI off)", "Por linha (MSI desligado)");
    public static string IrqMsi => "MSI / MSI-X";
    public static string RestoreOriginal => L("Restore original", "Restaurar original");
    public static string RestoreOriginalTooltip => L("Values saved before the toolbox first changed this device", "Valores salvos antes de o Toolbox mudar este dispositivo pela primeira vez");
    public static string IrqLimitInvalid => L("The message limit must be a whole number from 1 to 2048, or empty.", "O limite de mensagens precisa ser um número inteiro de 1 a 2048, ou vazio.");
    public static string IrqNeedsCpus => L("\"Specified processors\" needs a list of processors.", "\"Specified processors\" precisa de uma lista de processadores.");
    public static string IrqNoChanges => L("Nothing changed: these are the current values.", "Nada mudou: estes são os valores atuais.");
    public static string IrqApplied => L("Saved and verified. Restart the device or Windows for it to take effect.", "Salvo e verificado. Reinicie o dispositivo ou o Windows para valer.");
    public static string IrqMsiUnsupported => L("Windows doesn't report MSI support for this device. With MSI on it can stop working; if Windows doesn't start, undo it in Safe Mode.", "O Windows não informa suporte a MSI para este dispositivo. Com MSI ligado ele pode parar de funcionar; se o Windows não iniciar, desfaça no Modo de Segurança.");
    public static string IrqPendingName(string device) => L($"Interrupt settings: {device}", $"Configurações de interrupção: {device}");
    public static string IrqSupport(uint? bits) => bits is not { } b ? Unknown
        : string.Join(", ", new[] { (1u, L("Line", "Linha")), (2u, "MSI"), (4u, "MSI-X") }.Where(x => (b & x.Item1) != 0).Select(x => x.Item2)) is { Length: > 0 } s ? s : Unknown;
    public static string IrqDetail(string id, string support, uint? max) =>
        L($"{id}\nSupports: {support}", $"{id}\nAceita: {support}") + (max is { } m ? L($" · up to {m} messages", $" · até {m} mensagens") : "");
    // ---------- interrupts in effect, advice, suggested layout ----------
    public static string ColInEffect => L("In effect", "Em vigor");
    public static string IrqInEffect(Devices.IrqState? s, bool pending, ulong allMask)
    {
        if (s is not { Count: > 0 }) return NotSetShort;
        var a = s.Affinity & allMask;
        var cpus = a == 0 ? "" : a == allMask ? L(" · all CPUs", " · todas as CPUs") : $" · {(System.Numerics.BitOperations.PopCount(a) == 1 ? "CPU" : "CPUs")} {SystemInfo.Cpus.Format(a)}";
        var mode = s.MessageSignaled ? $"MSI ×{s.Count}" : s.Lines.Count > 0 ? L($"Line IRQ {string.Join(",", s.Lines)}", $"IRQ de linha {string.Join(",", s.Lines)}") : L($"Mixed ×{s.Count}", $"Misto ×{s.Count}");
        return mode + cpus + (pending ? L(" · pending restart", " · reinício pendente") : "");
    }

    public static string AdviceNone => L("Nothing to point out in the interrupts in effect.", "Nada a apontar nas interrupções em vigor.");
    public static string AdviceLineBased(string device) => L($"{device}: runs on a line-based interrupt; MSI mode gives it its own.", $"{device}: usa uma interrupção por linha; o modo MSI dá uma só para ele.");
    public static string AdviceSharedLine(uint irq, IEnumerable<string> devices) => L($"{string.Join(" and ", devices)} share line IRQ {irq}.", $"{string.Join(" e ", devices)} compartilham a IRQ de linha {irq}.");
    public static string AdviceOverlap(string a, string b, string cpus) => L($"{a} and {b} take interrupts on the same CPU(s) {cpus}: one waits behind the other.", $"{a} e {b} recebem interrupções na(s) mesma(s) CPU(s) {cpus}: um espera atrás do outro.");
    public static string AdviceInputOnCore0(string device) => L($"{device} has mouse or keyboard input and is pinned to CPU 0's core, where Windows handles most other interrupts and DPCs.", $"{device} tem entrada de mouse ou teclado e está fixado no núcleo da CPU 0, onde o Windows trata a maioria das outras interrupções e DPCs.");

    public static string LayoutTitle => L("Suggested layout", "Layout sugerido");
    public static string ApplyLayout => L("Apply suggested layout", "Aplicar layout sugerido");
    public static string LayoutKept => L("already set", "já definido");
    public static string LayoutNote => L("P-cores only, never CPU 0's core (nor the game CCD on CPUs with several). Applying pins each device (Specified processors) and restarts the USB controllers and network adapters: input and network drop for a moment. The graphics card and audio take it after a Windows restart.", "Só P-cores, nunca o núcleo da CPU 0 (nem o CCD do jogo em CPUs com vários). Aplicar fixa cada dispositivo (Specified processors) e reinicia os controladores USB e os adaptadores de rede: entrada e rede caem por um instante. A placa de vídeo e o áudio pegam depois de reiniciar o Windows.");
    public static string LayoutShortNote => L("USB and network restart at once (a short drop); graphics and audio after a Windows restart.", "USB e rede reiniciam na hora (uma queda curta); vídeo e áudio depois de reiniciar o Windows.");
    public static string LayoutEmpty => L("No suggestion: this CPU has no core to spare besides CPU 0's.", "Sem sugestão: esta CPU não tem núcleo sobrando além do da CPU 0.");
    public static string LayoutNothingToDo => L("The suggested layout is already set.", "O layout sugerido já está definido.");
    public static string LayoutRow(string device, ulong mask, bool kept) => $"{device} → CPU {SystemInfo.Cpus.Format(mask)}" + (kept ? $" ({LayoutKept})" : "");

    public static string EnableMsiAll => L("Enable MSI on all supported devices", "Ativar MSI em todos os dispositivos compatíveis");
    public static string EnableMsiAllTooltip => L("Sets MSISupported = 1 on every connected PCI device that reports MSI or MSI-X support; others are never touched. Storage controllers (NVMe, SATA) are left out: if the boot drive's controller misbehaves Windows may not start; set them one by one.", "Define MSISupported = 1 em todo dispositivo PCI conectado que informa suporte a MSI ou MSI-X; os outros nunca são tocados. Controladores de armazenamento (NVMe, SATA) ficam de fora: se o controlador do disco de boot se comportar mal, o Windows pode não iniciar; defina-os um a um.");
    public static string MsiAllNone => L("Every device that supports MSI already has it on.", "Todo dispositivo que aceita MSI já está com ele ligado.");
    public static string MsiAllWarning => L("MSI takes effect after a restart; if a device misbehaves, select it and use Restore original.", "O MSI vale depois de reiniciar; se um dispositivo se comportar mal, selecione-o e use Restaurar original.");
    public static string MsiAllApplied(int done, int total) => done == total
        ? L($"MSI turned on for {done} devices and read back.", $"MSI ligado em {done} dispositivos e lido de volta.")
        : L($"MSI turned on for {done} of {total} devices; the rest didn't read back as written.", $"MSI ligado em {done} de {total} dispositivos; os outros não foram lidos de volta como gravados.");

    public static string RestartDevice => L("Restart device", "Reiniciar dispositivo");
    public static string RestartDeviceTooltip => L("Restarts a USB controller or network adapter so its interrupt settings take effect now (it drops for a moment).", "Reinicia um controlador USB ou adaptador de rede para as configurações de interrupção valerem agora (ele cai por um instante).");
    public static string RestartNeedsWindows => L("Graphics, audio and storage controllers aren't restarted here: their interrupt settings take effect after a Windows restart.", "Controladores de vídeo, áudio e armazenamento não são reiniciados aqui: as configurações de interrupção deles valem depois de reiniciar o Windows.");
    public static string DeviceRestartFailed => L("A device restart failed; details are in the log. Its settings take effect after a Windows restart.", "Falha ao reiniciar um dispositivo; os detalhes estão no log. As configurações dele valem depois de reiniciar o Windows.");
    public static string RestartInEffect => L("Restarted: the settings are in effect now.", "Reiniciado: as configurações já estão em vigor.");
    public static string RestartNotYet => L("Restarted, but the settings take effect after a Windows restart.", "Reiniciado, mas as configurações valem depois de reiniciar o Windows.");

    /// <summary>Result of applying several devices: which read back, which are in effect now and which wait for Windows.</summary>
    public static string IrqBatchResult(IReadOnlyCollection<string> now, IReadOnlyCollection<string> later, IReadOnlyCollection<string> failed) =>
        string.Join("\n", new[]
        {
            now.Count > 0 ? L($"In effect now: {string.Join(", ", now)}.", $"Em vigor agora: {string.Join(", ", now)}.") : null,
            later.Count > 0 ? L($"After a Windows restart: {string.Join(", ", later)}.", $"Depois de reiniciar o Windows: {string.Join(", ", later)}.") : null,
            failed.Count > 0 ? L($"Didn't read back as written: {string.Join(", ", failed)}.", $"Não foram lidos de volta como gravados: {string.Join(", ", failed)}.") : null,
        }.Where(s => s is not null));

    public static string DevicesReadFailed(string message) => L($"The devices couldn't be read: {message}", $"Não foi possível ler os dispositivos: {message}");

    public static string GhostNote => L("Devices installed before but not connected now (Device Manager › Show hidden devices). Removing one deletes its entry and settings, like \"Uninstall device\"; drivers stay installed and Windows adds the device again when it's connected. Connected devices are never removed. Check all skips devices with an interrupt affinity set (marked), so they keep it if they come back.", "Dispositivos instalados antes, mas não conectados agora (Gerenciador de Dispositivos › Mostrar dispositivos ocultos). Remover um exclui a entrada e as configurações dele, como \"Desinstalar dispositivo\"; os drivers continuam instalados e o Windows adiciona o dispositivo de novo quando ele for conectado. Dispositivos conectados nunca são removidos. Marcar todos pula os dispositivos com afinidade de interrupção definida (sinalizados), para que a mantenham se voltarem.");
    public static string RemoveChecked => L("Remove checked", "Remover marcados");
    public static string GhostChecked(int n) => n == 1 ? L("1 device checked", "1 dispositivo marcado") : L($"{n} devices checked", $"{n} dispositivos marcados");
    public static string GhostNoneChecked => L("Check the devices to remove first.", "Marque primeiro os dispositivos a remover.");
    public static string GhostAffinity => L("interrupt affinity set", "afinidade de interrupção definida");
    public static string GhostRemoved(int removed, int total) => removed == total
        ? L($"{removed} devices removed.", $"{removed} dispositivos removidos.")
        : L($"{removed} of {total} devices removed. Details are in the log.", $"{removed} de {total} dispositivos removidos. Os detalhes estão no log.");
    public static string GhostCount(int shown, int total) => total == 0 ? L("No ghost device: nothing to remove.", "Nenhum dispositivo fantasma: nada a remover.")
        : shown == total ? L($"{total} devices", $"{total} dispositivos") : L($"{shown} of {total} devices", $"{shown} de {total} dispositivos");
}
