namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string BootGuardTitle => L("Boot safety net", "Rede de segurança da inicialização");
    public static string BootGuardDetail => L("Before a change that needs a restart (BCD timers, the hypervisor, memory integrity, VBS, DEP), KOS writes down the option it had. If Windows then starts twice without the KOS Engine confirming that it came up well, KOS puts that option back at the next start and restarts once. The KOS Engine confirms after running for the time below.", "Antes de uma mudança que precisa reiniciar (timers do BCD, o hipervisor, a integridade da memória, VBS, DEP), o KOS anota a opção que estava. Se o Windows depois iniciar duas vezes sem o KOS Engine confirmar que ele subiu bem, o KOS põe essa opção de volta na inicialização seguinte e reinicia uma vez. O KOS Engine confirma depois de rodar pelo tempo abaixo.");
    public static string BootGuardConfirmLabel => L("Confirm a good start after", "Confirmar uma boa inicialização depois de");
    public static string BootGuardConfirmChoice(int seconds) => seconds < 60 ? $"{seconds} s" : $"{seconds / 60} min";
    public static string BootGuardNothingPending => L("Nothing is waiting for a restart.", "Nada esperando reiniciar.");
    public static string BootGuardPending(int boots, IEnumerable<string> names) => L($"Waiting for a good start: {string.Join(", ", names)} ({(boots == 0 ? "not restarted yet" : $"{boots} start(s) so far")}).", $"Esperando uma boa inicialização: {string.Join(", ", names)} ({(boots == 0 ? "ainda não reiniciou" : $"{boots} inicialização(ões) até agora")}).");
    public static string BootGuardRecoveryTitle => L("When Windows doesn't start at all", "Quando o Windows não inicia de jeito nenhum");
    public static string BootGuardRecovery => L("Open a command prompt from Windows' recovery screen (Troubleshoot › Advanced options › Command Prompt) or from the KOS USB or ISO (Repair your computer › Troubleshoot › Command Prompt) and type the line below. If the drive isn't C: there, try D: or E: (the one that has a ProgramData folder). It puts back what KOS changed before the restart; then restart.", "Abra um prompt de comando pela tela de recuperação do Windows (Solução de Problemas › Opções avançadas › Prompt de Comando) ou pelo pendrive ou ISO do KOS (Reparar o computador › Solução de Problemas › Prompt de Comando) e digite a linha abaixo. Se a unidade não for C: lá, tente D: ou E: (a que tem uma pasta ProgramData). Ela põe de volta o que o KOS mudou antes do reinício; depois reinicie.");
    public static string BootGuardRecoveryRow => L("Recovery command", "Comando de recuperação");
    public static string BootGuardRecoveryCopied => L("Recovery command copied.", "Comando de recuperação copiado.");
    public static string BootGuardRecoveryCommand => @"C:\ProgramData\TheKOS\BootGuard\kos-undo";
    public static string BootGuardHomeTitle => L("A restart didn't go well", "Um reinício não foi bem");
    public static string BootGuardUndone(string reason, IReadOnlyList<string> names, IReadOnlyList<string> held, DateTime at)
    {
        var put = string.Join(", ", names);
        var text = reason switch
        {
            "recovery" => L($"On {at:g}, kos-undo put back from the recovery prompt: {put}.", $"Em {at:g}, o kos-undo pôs de volta pelo prompt de recuperação: {put}."),
            "failed" => L($"On {at:g}, Windows started twice without the KOS Engine confirming, and putting back {put} failed. Use kos-undo from the recovery prompt or set it on its page.", $"Em {at:g}, o Windows iniciou duas vezes sem o KOS Engine confirmar, e pôr de volta {put} falhou. Use o kos-undo pelo prompt de recuperação ou defina na página do ajuste."),
            _ when names.Count == 0 => L($"On {at:g}, Windows started twice without the KOS Engine confirming it came up well.", $"Em {at:g}, o Windows iniciou duas vezes sem o KOS Engine confirmar que ele subiu bem."),
            _ => L($"On {at:g}, Windows started twice without the KOS Engine confirming it came up well, so KOS put back: {put}.", $"Em {at:g}, o Windows iniciou duas vezes sem o KOS Engine confirmar que ele subiu bem, então o KOS pôs de volta: {put}."),
        };
        return held.Count == 0 ? text
            : text + L($" Not put back on its own, because the option it had before is less secure: {string.Join(", ", held)}. If Windows still doesn't start well, use kos-undo from the recovery prompt or set it on its page.",
                $" Não foi posto de volta sozinho, porque a opção que estava antes é menos segura: {string.Join(", ", held)}. Se o Windows ainda não iniciar bem, use o kos-undo pelo prompt de recuperação ou defina na página do ajuste.");
    }
    public static string BootGuardUndoneNote => L("Check the setting's page before trying the change again.", "Confira a página do ajuste antes de tentar a mudança de novo.");
    public static string BootGuardNotProtected(string why) => L($"Not covered by the boot safety net: {why}.", $"Fora da rede de segurança da inicialização: {why}.");
    public static string BootGuardDismiss => L("Got it", "Entendi");
}
