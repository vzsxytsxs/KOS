namespace KosToolbox.Core.Text;

/// <summary>Texts of couch mode (KOS Couch) outside the catalog: its line in KOS Engine's status and in the anticheat check.</summary>
public static partial class Txt
{
    public static string CouchTitle => L("Couch mode", "Modo sofá");
    public static string CouchStarting => L("Starting", "Iniciando");
    public static string CouchWaitingDesktop => L("Waiting for the desktop", "Esperando a área de trabalho");
    public static string CouchExeMissing => L("KosCouch.exe isn't beside the engine.", "O KosCouch.exe não está ao lado do engine.");
    public static string CouchKeptClosing => L("KosCouch.exe kept closing; turn couch mode off and on to try again.", "O KosCouch.exe ficou fechando; desligue e ligue o modo sofá para tentar de novo.");
    public static string CouchCouldntStart(string why) => L($"KosCouch.exe couldn't start: {why}", $"O KosCouch.exe não pôde iniciar: {why}");
    /// <summary>On, and what opens it: the logo button, or only the combination (this Windows' XInput doesn't report that button).</summary>
    public static string CouchOnCombination => L("On (the logo button can't be read here: use the button combination)", "Ligado (o botão do logo não pode ser lido aqui: use a combinação de botões)");
    public static string CouchNoControllers => L("On (controllers can't be read: xinput1_4.dll didn't load; the Start menu shortcut opens it)", "Ligado (os controles não podem ser lidos: o xinput1_4.dll não carregou; o atalho do menu Iniciar abre)");
}
