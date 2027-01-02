namespace KosToolbox.Core.Text;

/// <summary>Texts for the AJAZZ AK820 keyboard on the Peripherals page.</summary>
public static partial class Txt
{
    public static string Ak820Note => L(
        "Not checked on hardware yet. The keyboard can't report its light: what's shown is the last one KOS set, not what the Fn keys changed. The first effect chosen here also sets brightness 4 and speed 3.",
        "Ainda não verificado no hardware. O teclado não informa a luz em uso: o que aparece é a última que o KOS gravou, não o que as teclas Fn mudaram. O primeiro efeito escolhido aqui também grava brilho 4 e velocidade 3.");
    public static string Ak820NotSet => L("Not set by KOS yet: choose an effect first.", "Ainda não gravada pelo KOS: escolha um efeito primeiro.");
    public static string Ak820Brightness => L("Brightness", "Brilho");
    public static string Ak820Speed => L("Speed", "Velocidade");
    public static string Ak820Sent(string what) => L($"{what} sent. The keyboard can't confirm it: check the light.", $"{what}: enviado. O teclado não confirma; confira a luz.");
    public static string Ak820NoAnswer => L("the keyboard didn't answer the version read, so nothing was sent.", "o teclado não respondeu à leitura da versão, então nada foi enviado.");
    public static string Ak820LightInvalid => L("this effect, brightness or speed doesn't exist on this keyboard.", "este efeito, brilho ou velocidade não existe neste teclado.");

    public static string Ak820Mode(int mode) => mode switch
    {
        1 => L("Static", "Estático"),
        3 => L("Breathing", "Respiração"),
        4 => L("Windmill", "Cata-vento"),
        5 => L("Wave", "Onda"),
        6 => L("Flow", "Fluxo"),
        7 => L("Shimmer", "Cintilação"),
        8 => L("Raindrops", "Gotas de chuva"),
        9 => L("Echo on key press", "Eco ao teclar"),
        10 => L("Flash on key press", "Clarão ao teclar"),
        11 => L("Trails", "Rastros"),
        12 => L("Ripple on key press", "Ondulação ao teclar"),
        13 => L("Bloom", "Florescer"),
        14 => L("Running light", "Luz corrida"),
        15 => L("Vortex", "Vórtice"),
        16 => L("Snake", "Cobra"),
        17 => L("Stars", "Estrelas"),
        18 => L("River", "Rio"),
        19 => L("Diagonal wave", "Onda diagonal"),
        20 => L("Sine wave", "Onda senoidal"),
        _ => mode.ToString(),
    };
}
