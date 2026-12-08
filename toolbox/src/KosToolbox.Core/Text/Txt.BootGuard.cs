namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string BootGuardTitle => L("Boot safety net", "Boot safety net");
    public static string BootGuardDetail => L("Before a change that needs a restart (BCD timers, the hypervisor, memory integrity, VBS, DEP), KOS writes down the option it had. If Windows then starts twice without the KOS Engine confirming that it came up well, KOS puts that option back at the next start and restarts once. The KOS Engine confirms after running for the time below.", "Before a change that needs a restart (BCD timers, the hypervisor, memory integrity, VBS, DEP), KOS writes down the option it had. If Windows then starts twice without the KOS Engine confirming that it came up well, KOS puts that option back at the next start and restarts once. The KOS Engine confirms after running for the time below.");
    public static string BootGuardConfirmLabel => L("Confirm a good start after", "Confirm a good start after");
    public static string BootGuardConfirmChoice(int seconds) => seconds < 60 ? $"{seconds} s" : $"{seconds / 60} min";
    public static string BootGuardNothingPending => L("Nothing is waiting for a restart.", "Nothing is waiting for a restart.");
    public static string BootGuardPending(int boots, IEnumerable<string> names) => L($"Waiting for a good start: {string.Join(", ", names)} ({(boots == 0 ? "not restarted yet" : $"{boots} start(s) so far")}).", $"Waiting for a good start: {string.Join(", ", names)} ({(boots == 0 ? "not restarted yet" : $"{boots} start(s) so far")}).");
    public static string BootGuardRecoveryTitle => L("When Windows doesn't start at all", "When Windows doesn't start at all");
    public static string BootGuardRecovery => L("Open a command prompt from Windows' recovery screen (Troubleshoot › Advanced options › Command Prompt) or from the KOS USB or ISO (Repair your computer › Troubleshoot › Command Prompt) and type the line below. If the drive isn't C: there, try D: or E: (the one that has a ProgramData folder). It puts back what KOS changed before the restart; then restart.", "Open a command prompt from Windows' recovery screen (Troubleshoot › Advanced options › Command Prompt) or from the KOS USB or ISO (Repair your computer › Troubleshoot › Command Prompt) and type the line below. If the drive isn't C: there, try D: or E: (the one that has a ProgramData folder). It puts back what KOS changed before the restart; then restart.");
    public static string BootGuardRecoveryCommand => L(@"C:\ProgramData\TheKOS\BootGuard\kos-undo", @"C:\ProgramData\TheKOS\BootGuard\kos-undo");
    public static string BootGuardHomeTitle => L("A restart didn't go well", "A restart didn't go well");
    public static string BootGuardUndone(string reason, IReadOnlyList<string> names, IReadOnlyList<string> held, DateTime at)
    {
        var put = string.Join(", ", names);
        var text = reason switch
        {
            "recovery" => $"On {at:g}, kos-undo put back from the recovery prompt: {put}.",
            "failed" => $"On {at:g}, Windows started twice without the KOS Engine confirming, and putting back {put} failed. Use kos-undo from the recovery prompt or set it on its page.",
            _ when names.Count == 0 => $"On {at:g}, Windows started twice without the KOS Engine confirming it came up well.",
            _ => $"On {at:g}, Windows started twice without the KOS Engine confirming it came up well, so KOS put back: {put}.",
        };
        return held.Count == 0 ? text
            : text + $" Not put back on its own, because the option it had before is less secure: {string.Join(", ", held)}. If Windows still doesn't start well, use kos-undo from the recovery prompt or set it on its page.";
    }
    public static string BootGuardUndoneNote => L("Check the setting's page before trying the change again.", "Check the setting's page before trying the change again.");
    public static string BootGuardNotProtected(string why) => L($"Not covered by the boot safety net: {why}.", $"Not covered by the boot safety net: {why}.");
    public static string BootGuardDismiss => L("Got it", "Got it");
}
