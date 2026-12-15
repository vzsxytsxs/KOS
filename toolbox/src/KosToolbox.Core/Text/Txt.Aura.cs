namespace KosToolbox.Core.Text;

/// <summary>Texts for ASUS Aura motherboard lighting on the Peripherals page.</summary>
public static partial class Txt
{
    public static string AuraChannel(bool mainboard, int header) => mainboard
        ? L("ASUS Aura · Motherboard", "ASUS Aura · Placa-mãe")
        : L($"ASUS Aura · ARGB header {header}", $"ASUS Aura · Conector ARGB {header}");
    public static string PeripheralAuraNote(bool mainboard) => (mainboard
        ? L("The motherboard's own lights and its 12 V RGB headers share one effect. ", "As luzes da própria placa e os conectores RGB 12 V dela usam um só efeito. ")
        : L("The fans or strips on this header, all in one color. ", "As fans ou fitas deste conector, todas numa cor só. "))
        + L("Each change is saved on the board and stays after a shutdown, with nothing running. The board can't report its effect: what's shown is the last one KOS set.",
            "Cada mudança fica gravada na placa e continua depois de desligar, sem nada rodando. A placa não informa o efeito em uso: o que aparece é o último que o KOS gravou.");
    public static string PeripheralAuraNotRead => L(
        "The board's ASUS Aura lighting controller didn't answer, or is an older one KOS doesn't drive (X570 and newer only). If Armoury Crate runs, close it and stop its lighting service, then refresh this page.",
        "O controlador de luzes ASUS Aura da placa não respondeu, ou é um mais antigo que o KOS não controla (só X570 em diante). Se o Armoury Crate estiver rodando, feche-o, pare o serviço de iluminação dele e atualize esta página.");
    public static string PeripheralAuraVendorApp => L(
        "Armoury Crate's lighting service is running: it and KOS both write to these lights and the last one wins. Close Armoury Crate and stop its lighting service, or uninstall Armoury Crate, then refresh this page.",
        "O serviço de iluminação do Armoury Crate está rodando: ele e o KOS gravam nestas luzes e vale o último. Feche o Armoury Crate e pare o serviço de iluminação dele, ou desinstale o Armoury Crate, e atualize esta página.");
    public static string PeripheralRed => L("Red", "Vermelho");
    public static string PeripheralGreen => L("Green", "Verde");
    public static string PeripheralBlue => L("Blue", "Azul");
    public static string PeripheralHue => L("Hue", "Matiz");
    public static string PeripheralSaturation => L("Saturation", "Saturação");
    public static string PeripheralValue => L("Value", "Valor");
    public static string PeripheralColorNumberInvalid => L("red, green and blue go from 0 to 255; hue from 0 to 360; saturation and value from 0 to 100",
        "vermelho, verde e azul vão de 0 a 255; matiz de 0 a 360; saturação e valor de 0 a 100");
    public static string PeripheralHueSaturation =>L("Hue and saturation", "Matiz e saturação");
    public static string PeripheralColorModel => L("Color model", "Modelo de cor");
    public static string PeripheralHex => L("Hex", "Hex");
    public static string ColorModeRgb => L("RGB", "RGB");
    public static string ColorModeHsv => L("HSV", "HSV");
    public static string PeripheralLastSetByKos(string what) => L($"Last set by KOS: {what}", $"Última gravada pelo KOS: {what}");
    public static string PeripheralNotSetByKos => L("Not set by KOS yet (the board can't report its effect)", "Ainda não gravada pelo KOS (a placa não informa o efeito)");
    public static string PeripheralsAuraScope => L(
        "ASUS motherboard lights show here when the board has the USB Aura controller (X570 and newer); boards and memory lit over SMBus, and other brands' RGB hubs, aren't supported.",
        "As luzes de placas-mãe ASUS aparecem aqui quando a placa tem o controlador Aura por USB (X570 em diante); placas e memórias iluminadas por SMBus, e hubs RGB de outras marcas, não são suportados.");
}
