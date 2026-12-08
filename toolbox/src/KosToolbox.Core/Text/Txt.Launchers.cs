namespace KosToolbox.Core.Text;

/// <summary>Texts for the game launchers and GPU apps on the Debloat page.</summary>
public static partial class Txt
{
    public static string LauncherAutostartInfo(string name) =>
        $"Turns off {name}'s own entries that start it with Windows (its Run, Startup-folder and scheduled-task entries), with Windows' own switch, the one Task Manager's Startup tab uses: nothing is deleted, and unticking turns them back on. Games and their updates keep working; the launcher just opens when you open it. Anticheat programs (Riot Vanguard, Easy Anti-Cheat, BattlEye, FACEIT, EA Javelin) are never touched.";
}
