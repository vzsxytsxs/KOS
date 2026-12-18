namespace KosToolbox.Core.Text;

/// <summary>Texts of the taskbar widget (KOS Bar) outside the catalog: its line in KOS Engine's status and in the anticheat check.</summary>
public static partial class Txt
{
    public static string BarTitle => L("Taskbar widget", "Widget da barra de tarefas");
    public static string BarStarting => L("Starting", "Iniciando");
    public static string BarOffInGame => L("Closed while gamemode is on", "Fechada enquanto o Gamemode está ligado");
    public static string BarWaitingDesktop => L("Waiting for the desktop", "Esperando a área de trabalho");
    public static string BarExeMissing => L("KosBar.exe isn't beside the engine.", "O KosBar.exe não está ao lado do engine.");
    public static string BarKeptClosing => L("KosBar.exe kept closing; turn the widget off and on to try again.", "O KosBar.exe ficou fechando; desligue e ligue o widget para tentar de novo.");

    public static string AntiCheatKosBar => L("KOS Bar (the taskbar widget) is on: KosBar.exe has windows of its own on the taskbar and, from its own process, reads where the taskbar's buttons are (on a Windows 10-style taskbar it also resizes their window and the band that holds it). Information only: nothing of KOS is loaded into Explorer or a game for it, and it stays on in anticheat mode.", "O KOS Bar (o widget da barra de tarefas) está ligado: o KosBar.exe tem janelas próprias na barra de tarefas e, do processo dele, lê onde ficam os botões da barra (numa barra no estilo do Windows 10, também redimensiona a janela deles e a faixa que a contém). Só informativo: nada do KOS é carregado no Explorer nem em um jogo por causa dele, e ele continua ligado no modo anticheat.");
    public static string AntiCheatWhatKosBar => L("the taskbar widget's switch", "a chave do widget da barra de tarefas");
}
