namespace KosToolbox.Core.Text;

/// <summary>Texts for the game launchers and GPU apps on the Debloat page.</summary>
public static partial class Txt
{
    public static string LauncherAutostartInfo(string name) => L($"Turns off {name}'s own entries that start it with Windows (its Run, Startup-folder and scheduled-task entries), with Windows' own switch, the one Task Manager's Startup tab uses: nothing is deleted, and unticking turns back on the ones KOS turned off (an entry you had already turned off stays off). Games and their updates keep working; the launcher just opens when you open it. Anticheat programs (Riot Vanguard, Easy Anti-Cheat, BattlEye, FACEIT, EA Javelin) are never touched.", $"Desliga as entradas do próprio {name} que o iniciam com o Windows (as entradas Run, da pasta Inicializar e de tarefas agendadas), com a chave do próprio Windows, a mesma que a guia Aplicativos de inicialização do Gerenciador de Tarefas usa: nada é excluído, e desmarcar religa as que o KOS desligou (uma entrada que você já tinha desligado continua desligada). Os jogos e as atualizações deles continuam funcionando; o launcher só abre quando você o abre. Programas anticheat (Riot Vanguard, Easy Anti-Cheat, BattlEye, FACEIT, EA Javelin) nunca são mexidos.");
}
