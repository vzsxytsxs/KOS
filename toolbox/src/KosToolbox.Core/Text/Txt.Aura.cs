namespace KosToolbox.Core.Text;

/// <summary>Texts for ASUS Aura motherboard lighting on the Peripherals page.</summary>
public static partial class Txt
{
    public static string AuraChannel(bool mainboard, int header) => mainboard
        ? L("ASUS Aura · Motherboard", "ASUS Aura · Placa-mãe")
        : L($"ASUS Aura · ARGB header {header}", $"ASUS Aura · Conector ARGB {header}");
    public static string PeripheralAuraNote => L(
        "The motherboard's own lights and its 12 V RGB headers share one effect. Each change is saved on the board and stays after a shutdown, with nothing running. The board can't report its effect: what's shown is the last one KOS set.",
        "As luzes da própria placa e os conectores RGB 12 V dela usam um só efeito. Cada mudança fica gravada na placa e continua depois de desligar, sem nada rodando. A placa não informa o efeito em uso: o que aparece é o último que o KOS gravou.");
    public static string PeripheralAuraVendorApp => L(
        "Armoury Crate's lighting service is running: it and KOS both write to these lights and the last one wins. Close Armoury Crate and stop its lighting service, or uninstall Armoury Crate, then refresh this page.",
        "O serviço de iluminação do Armoury Crate está rodando: ele e o KOS gravam nestas luzes e vale o último. Feche o Armoury Crate e pare o serviço de iluminação dele, ou desinstale o Armoury Crate, e atualize esta página.");
    public static string PeripheralLastSetByKos(string what) => L($"Last set by KOS: {what}", $"Última gravada pelo KOS: {what}");
    public static string PeripheralNotSetByKos => L("Not set by KOS yet (the board can't report its effect)", "Ainda não gravada pelo KOS (a placa não informa o efeito)");
    public static string PeripheralsAuraScope => L(
        "ASUS motherboard lights show here when the board has the USB Aura controller (X570 and newer); boards and memory lit over SMBus, and other brands' RGB hubs, aren't supported.",
        "As luzes de placas-mãe ASUS aparecem aqui quando a placa tem o controlador Aura por USB (X570 em diante); placas e memórias iluminadas por SMBus, e hubs RGB de outras marcas, não são suportados.");
}
