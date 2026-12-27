using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for "who interrupted the game" (the session report on Stability) and its choice per program.</summary>
public static partial class Txt
{
    public static string InterrupterTitle => L("Who interrupted the game?", "Quem interrompeu o jogo?");
    public static string InterrupterNote => L("A few seconds of the session, a few times, KOS Engine looked at which programs ran on a processor while one of the game's four busiest threads was waiting for it. The waits of the four are added up. A small amount is normal. Efficiency mode makes a program run slower and saves the processor for the game. Suspending stops it completely while the game is in front: downloads, music and messages in it stop too, and it comes back when you leave the game. Don't suspend a program that listens to the keyboard or mouse everywhere (shortcuts, macros, clipboard): typing and clicks can lag while it is stopped. Both are undone after the game.",
        "Por alguns segundos, algumas vezes na sessão, o KOS Engine olhou quais programas rodaram num processador enquanto uma das quatro threads mais ocupadas do jogo esperava por ele. As esperas das quatro são somadas. Um pouco é normal. O modo de eficiência faz o programa rodar mais devagar e deixa o processador para o jogo. Suspender para o programa por completo enquanto o jogo está na frente: downloads, música e mensagens dele também param, e ele volta quando você sai do jogo. Não suspenda um programa que escuta o teclado ou o mouse o tempo todo (atalhos, macros, área de transferência): digitar e clicar podem atrasar enquanto ele está parado. Os dois são desfeitos depois do jogo.");
    public static string InterrupterNobody => L("Nobody took the processor from the game for long enough to matter.", "Ninguém tirou o processador do jogo por tempo suficiente para fazer diferença.");
    public static string InterrupterLooked(int samples, double seconds) => L($"Looked {samples} times, {seconds:0} seconds in all.", $"Olhou {samples} vezes, {seconds:0} segundos no total.");
    /// <summary>Per second of the time looked at.</summary>
    public static string InterrupterAmount(double ms, double times) => L($"{ms:0.0} ms of waiting a second, {times:0} times", $"{ms:0.0} ms de espera por segundo, {times:0} vezes");
    public static string InterrupterChoice => L("During games", "Durante os jogos");
    public static string InterrupterNothing => L("Do nothing", "Não fazer nada");
    public static string InterrupterEfficiency => L("Efficiency mode", "Modo de eficiência");
    public static string InterrupterSuspend => L("Suspend", "Suspender");
    public static string InterrupterOwnRule => L("It has a gamemode rule of yours in KOS Governor: change it there.", "Ele tem uma regra do Gamemode feita por você no KOS Governor: mude por lá.");
    public static string InterrupterNoConfig => L("KOS Governor's rules couldn't be read, so nothing can be chosen here.", "Não deu para ler as regras do KOS Governor, então não dá para escolher aqui.");
    public static string InterrupterEfficiencyOff => L("Efficiency mode isn't available: power throttling is turned off in Windows on this PC (Tweaks).", "O modo de eficiência não está disponível: a limitação de energia está desligada no Windows deste PC (Ajustes).");
    public static string InterrupterSaved(string exe, string choice) => L($"{exe} during games: {choice}.", $"{exe} durante os jogos: {choice}.");
    public static string InterrupterOnlyThat => L("This rule was chosen in a session's report and is undone after the game: it can only suspend the program or put it in efficiency mode. For anything else, remove it and make a new one.", "Esta regra foi escolhida no relatório de uma sessão e é desfeita depois do jogo: ela só pode suspender o programa ou colocá-lo em modo de eficiência. Para outra coisa, remova-a e crie uma nova.");
    public static string InterrupterOnlyGamemode => L("this rule is undone after the game, so it only works among the gamemode rules.", "esta regra é desfeita depois do jogo, então só funciona entre as regras do Gamemode.");
    public static string InterrupterRuleSummary(string action) => L($"{action}, only during the game", $"{action}, só durante o jogo");
    public static string InterrupterNoSuspend(string exe) => L($"{exe} can't be suspended during games: it is Windows', an anti-cheat, a launcher, an overlay, for voice or recording, for the mouse or keyboard, for accessibility, for security, shared by several programs, or KOS.", $"{exe} não pode ser suspenso durante os jogos: é do Windows, um anticheat, um launcher, um overlay, de voz ou gravação, do mouse ou teclado, de acessibilidade, de segurança, usado por vários programas, ou do KOS.");
    public static string InterrupterNoChange(string exe) => L($"{exe} can't be held back during games this way.", $"{exe} não pode ser contido durante os jogos deste jeito.");

    /// <summary>What it is, in plain words.</summary>
    public static string InterrupterWhat(InterrupterKind kind) => kind switch
    {
        InterrupterKind.Program => L("a program", "um programa"),
        InterrupterKind.Windows => L("part of Windows", "parte do Windows"),
        InterrupterKind.Service => L("a service in the background", "um serviço em segundo plano"),
        InterrupterKind.AntiCheat => L("an anti-cheat", "um anticheat"),
        InterrupterKind.Launcher => L("a game launcher", "um launcher de jogos"),
        InterrupterKind.Overlay => L("an overlay or monitor", "um overlay ou monitor"),
        InterrupterKind.VoiceOrRecording => L("voice, recording or streaming", "voz, gravação ou transmissão"),
        InterrupterKind.Peripheral => L("a mouse, keyboard or controller app", "um app de mouse, teclado ou controle"),
        InterrupterKind.Accessibility => L("an accessibility tool", "uma ferramenta de acessibilidade"),
        InterrupterKind.Security => L("security, firewall or VPN", "segurança, firewall ou VPN"),
        InterrupterKind.Shared => L("a part several programs use", "uma parte usada por vários programas"),
        InterrupterKind.Kos => "KOS",
        _ => L("a protected program", "um programa protegido"),
    };
}
