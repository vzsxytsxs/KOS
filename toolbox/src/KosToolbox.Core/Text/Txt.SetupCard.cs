using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Home › Share my setup (the card and its preview) ----------
    public static string CardShare => L("Share my setup", "Compartilhar meu setup");
    public static string CardShareTip => L("A picture of this PC's hardware and what KOS did, to paste or post where you want. Nothing is sent.",
        "Uma imagem do hardware deste PC e do que o KOS fez, para colar ou postar onde você quiser. Nada é enviado.");
    public static string CardPreviewNote => L("This is the picture. Copy it or save it, then post it yourself: KOS sends nothing.",
        "Esta é a imagem. Copie ou salve e poste você mesmo: o KOS não envia nada.");
    public static string CardCopy => L("Copy image", "Copiar imagem");
    public static string CardSave => L("Save to Pictures", "Salvar em Imagens");
    public static string CardCopied => L("Image copied: paste it where you want.", "Imagem copiada: cole onde quiser.");
    public static string CardCopyFailed => L("The image wasn't copied: another program is holding the clipboard. Try again.", "A imagem não foi copiada: outro programa está segurando a área de transferência. Tente de novo.");
    public static string CardSaved(string file) => L($"Saved in Pictures as {file}.", $"Salvo em Imagens como {file}.");
    public static string CardSaveFailed(string error) => L($"The image wasn't saved: {error}", $"A imagem não foi salva: {error}");
    public static string CardFailed(string error) => L($"The picture couldn't be made: {error}", $"Não foi possível gerar a imagem: {error}");

    public static string CardTitle => L("My setup", "Meu setup");
    public static string CardCpu => L("Processor", "Processador");
    public static string CardGpu => L("Graphics", "Placa de vídeo");
    public static string CardMemory => L("Memory", "Memória");
    public static string CardBoard => L("Motherboard", "Placa-mãe");
    public static string CardDisplay => L("Display", "Tela");
    public static string CardKosState => L("KOS settings", "Ajustes do KOS");
    public static string CardInPlace(int count) => L($"{count:N0} in place", $"{count:N0} no lugar");
    public static string CardKos(string version, KosProfile? profile) => profile switch
    {
        KosProfile.Basic => L($"KOS {version} · Basic profile", $"KOS {version} · perfil Básico"),
        KosProfile.Advanced => L($"KOS {version} · Advanced profile", $"KOS {version} · perfil Avançado"),
        _ => L($"KOS {version}", $"KOS {version}"),
    };
}
