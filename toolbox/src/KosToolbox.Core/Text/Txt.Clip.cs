namespace KosToolbox.Core.Text;

/// <summary>Texts of KOS's clipboard history outside the catalog: KOS Engine's status and notices, the toolbox's warning and the anticheat check.</summary>
public static partial class Txt
{
    public static string ClipTitle => L("KOS clipboard history", "Histórico de copiar do KOS");
    public static string ClipExeMissing => L("KosClip.exe isn't beside the engine.", "O KosClip.exe não está ao lado do engine.");
    public static string ClipKeptClosing => L("KosClip.exe kept closing; choose another option in Clipboard history and then KOS again to retry.", "O KosClip.exe ficou fechando; escolha outra opção em Histórico da área de transferência e depois KOS de novo para tentar outra vez.");
    public static string ClipHotkeyTaken(string keys) => L($"{keys} is in use by Windows or another program. If you just turned Windows' history off, restart the PC; otherwise choose another shortcut in Clipboard history: shortcut.", $"{keys} está em uso pelo Windows ou por outro programa. Se você acabou de desligar o histórico do Windows, reinicie o PC; senão, escolha outro atalho em Histórico de copiar: atalho.");
    public static string AntiCheatKosClip => L("KOS's clipboard history is on: KosClip.exe listens to the clipboard and, when you choose an item, sends Ctrl+V to the window that was in front. Information only: nothing of KOS is loaded into another program or a game for it.", "O histórico de copiar do KOS está ligado: o KosClip.exe escuta a área de transferência e, quando você escolhe um item, manda Ctrl+V para a janela que estava na frente. Só informação: nada do KOS é carregado em outro programa ou jogo por causa dele.");
    public static string AntiCheatWhatKosClip => L("the clipboard history's switch", "a chave do histórico de copiar");
}
