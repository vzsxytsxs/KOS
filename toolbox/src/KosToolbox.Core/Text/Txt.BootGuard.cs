namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public const string BootGuardTitle = "Boot safety net";
    public const string BootGuardDetail =
        "Before a change that needs a restart (BCD timers, the hypervisor, memory integrity, VBS, DEP), KOS writes down the option it had. If Windows then starts twice without the KOS Engine confirming that it came up well, KOS puts that option back at the next start and restarts once. The KOS Engine confirms after running for the time below.";
    public const string BootGuardConfirmLabel = "Confirm a good start after";
    public static string BootGuardConfirmChoice(int seconds) => seconds < 60 ? $"{seconds} s" : $"{seconds / 60} min";
    public const string BootGuardNothingPending = "Nothing is waiting for a restart.";
    public static string BootGuardPending(int boots, IEnumerable<string> names) =>
        $"Waiting for a good start: {string.Join(", ", names)} ({(boots == 0 ? "not restarted yet" : $"{boots} start(s) so far")}).";
    public const string BootGuardRecoveryTitle = "When Windows doesn't start at all";
    public const string BootGuardRecovery =
        "Open a command prompt from Windows' recovery screen (Troubleshoot › Advanced options › Command Prompt) or from the KOS USB or ISO (Repair your computer › Troubleshoot › Command Prompt) and type the line below. If the drive isn't C: there, try D: or E: (the one that has a ProgramData folder). It puts back what KOS changed before the restart; then restart.";
    public const string BootGuardRecoveryCommand = @"C:\ProgramData\TheKOS\BootGuard\kos-undo";
    public const string BootGuardHomeTitle = "KOS put a change back";
    public static string BootGuardUndone(string reason, IEnumerable<string> names, DateTime at) => reason switch
    {
        "boots" => $"On {at:g}, Windows started twice without the KOS Engine confirming it came up well, so KOS put back: {string.Join(", ", names)}.",
        "recovery" => $"On {at:g}, kos-undo put back from the recovery prompt: {string.Join(", ", names)}.",
        _ => $"On {at:g}, Windows started twice without the KOS Engine confirming, and putting back {string.Join(", ", names)} failed. Use kos-undo from the recovery prompt or set it on its page.",
    };
    public const string BootGuardUndoneNote = "The setting is back to the option it had before the change. Check its page before trying it again.";
    public const string BootGuardDismiss = "Got it";
}
