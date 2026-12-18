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
    /// <summary>The engine's notice, once: the overlay opened by the logo button's hold while Steam's own overlay is on for a game.</summary>
    public static string CouchSteamTitle => L("Steam and the logo button", "A Steam e o botão do logo");
    public static string CouchSteamText => L("Steam answers the logo button too: in a game it started, its own overlay can open along with this one. To change that, see Controller in Steam's settings.", "A Steam também responde ao botão do logo: em um jogo aberto por ela, o overlay dela pode abrir junto com este. Para mudar isso, veja Controle nas configurações da Steam.");

    public static string AntiCheatKosCouch => L("Couch mode (KOS Couch) is on: KosCouch.exe is a program of its own, without administrator rights, that KOS Engine keeps hidden until the controller's logo button opens it; the engine reads the controllers (through XInput, and the HID reports of a DualShock 4 or a DualSense) and brings that window in front of the game, or its own quick panel when the logo button is held over a game. Information only: nothing of KOS is loaded into a game for it, a game is only closed when you choose Close the game in couch mode, and it stays on in anticheat mode.","O modo sofá (KOS Couch) está ligado: o KosCouch.exe é um programa à parte, sem direitos de administrador, que o KOS Engine mantém escondido até o botão do logo do controle abrir; o engine lê os controles (pelo XInput, e pelos relatórios HID de um DualShock 4 ou DualSense) e traz essa janela para a frente do jogo, ou o próprio painel rápido quando o botão do logo é segurado sobre um jogo. Só informativo: nada do KOS é carregado em um jogo por causa dele, um jogo só é fechado quando você escolhe Fechar o jogo no modo sofá, e ele continua ligado no modo anticheat.");
    public static string AntiCheatWhatKosCouch => L("couch mode's switch", "a chave do modo sofá");
}
