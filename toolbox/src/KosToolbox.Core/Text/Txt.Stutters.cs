using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the stutters of a gamemode session: the report (Stability), the game's page and KOS Governor's ping option.</summary>
public static partial class Txt
{
    public static string GameStutterTitle => L("Why did it stutter?", "Por que travou?");
    public static string GameStutterNote => L("Moments when a frame of the game took far longer than the ones around it, and what KOS Engine saw at the same time. At the same time isn't proof that it was the cause. KOS leaves out what looks like loading, a menu opening with the mouse pointer or the game out of front, but some of those can still be listed.",
        "Momentos em que um quadro do jogo demorou muito mais que os vizinhos, e o que o KOS Engine viu na mesma hora. Ter acontecido junto não prova que foi a causa. O KOS deixa de fora o que parece carregamento, um menu abrindo com o ponteiro do mouse ou o jogo fora da frente, mas alguns desses ainda podem aparecer.");
    public static string GameStutterCountOf(int n) => n == 1 ? L("1 stutter", "1 travamento") : L($"{n} stutters", $"{n} travamentos");
    public static string GameStutterNone => L("No stutters.", "Nenhum travamento.");
    public static string GameStutterNotMeasured => L("The game's frame times couldn't be read, or too little of it was seen, so stutters can't be found.", "Não deu para ler o tempo dos quadros do jogo, ou ele foi visto por pouco tempo, então não dá para achar travamentos.");
    public static string GameStutterPingFailed => L("The network couldn't be fully watched: the router or the address never answered a ping (a firewall can refuse them).", "Não deu para observar a rede por completo: o roteador ou o endereço nunca respondeu a um ping (um firewall pode recusar).");
    public static string GameStutterPingOff => L("The network wasn't watched (KOS Governor › Settings has the option).", "A rede não foi observada (a opção está em KOS Governor › Configurações).");
    public static string GameStutterNotWatched(string causes) => L($"Couldn't be watched: {causes}.", $"Não deu para observar: {causes}.");
    public static string GameStutterListed(int listed, int count) => L($"The {listed} longest of {count}.", $"Os {listed} mais longos de {count}.");

    /// <summary>"4 stutters; 3 together with network loss": the count and the most common cause.</summary>
    public static string GameStutterSummary(SessionStutters r)
    {
        if (!r.Measured) return GameStutterNotMeasured;
        if (r.Count == 0) return GameStutterNone;
        var text = GameStutterCountOf(r.Count);
        return r.Causes.Count == 0 ? L($"{text}; it isn't known what happened", $"{text}; não deu para saber o que houve")
            : $"{text}; " + string.Join(", ", r.Causes.Take(2).Select(c => GameStutterWith(c.Count, GameStutterCauseName(c.Cause))));
    }

    public static string GameStutterWith(int n, string cause) => L($"{n} together with {cause}", $"{n} junto com {cause}");

    public static string GameStutterCauseName(StutterCause cause) => cause switch
    {
        StutterCause.Interrupts => L("a driver holding the processor", "um driver prendendo o processador"),
        StutterCause.Network => L("a network drop", "queda na rede"),
        StutterCause.Disk => L("the game at the disk", "o jogo usando o disco"),
        StutterCause.Memory => L("full memory", "memória cheia"),
        StutterCause.GpuLimit => L("the graphics card held back", "placa de vídeo limitada"),
        StutterCause.CpuLimit => L("a hot processor", "processador quente"),
        StutterCause.Program => L("a busy program", "um programa pesado"),
        StutterCause.Device => L("a device that dropped", "um dispositivo que caiu"),
        StutterCause.DriverReset => L("a display driver reset", "reinício do driver de vídeo"),
        _ => L("something else", "outra coisa"),
    };

    /// <summary>What is watched to see a cause, for the note on what couldn't be.</summary>
    public static string GameStutterSource(StutterCause cause) => cause switch
    {
        StutterCause.Interrupts => L("the drivers", "os drivers"),
        StutterCause.Disk => L("the disk", "o disco"),
        StutterCause.GpuLimit => L("the graphics card's limits", "os limites da placa de vídeo"),
        StutterCause.Device => L("when a device dropped", "quando um dispositivo caiu"),
        StutterCause.CpuLimit => L("the processor's heat", "o calor do processador"),
        _ => GameStutterCauseName(cause),
    };

    public static string GameStutterUnknown => L("Couldn't tell: nothing KOS was watching then was out of the ordinary.", "Não deu para saber: nada do que o KOS estava observando na hora saiu do normal.");

    /// <summary>One sentence: what was happening.</summary>
    public static string GameStutterWhat(StutterReason r) => r.Cause switch
    {
        StutterCause.Interrupts => L($"The driver {r.Name} held a processor for {r.Value:0} ms.", $"O driver {r.Name} prendeu um processador por {r.Value:0} ms."),
        StutterCause.Network => GameStutterNetwork(r),
        StutterCause.Disk => L($"The game was reading or writing the disk for {r.Value:0} ms of the stutter.", $"O jogo ficou lendo ou gravando no disco por {r.Value:0} ms do travamento."),
        StutterCause.Memory => L($"The memory was full ({r.Value:0} MB free) and Windows was reading it back from the disk.", $"A memória estava cheia ({r.Value:0} MB livres) e o Windows estava buscando dados dela no disco."),
        StutterCause.GpuLimit => r.Name == "heat" ? L("The graphics card slowed down because of heat or its power supply.", "A placa de vídeo reduziu a velocidade por calor ou pela alimentação.")
            : L("The graphics card reached its power limit and slowed down.", "A placa de vídeo atingiu o limite de energia e reduziu a velocidade."),
        StutterCause.CpuLimit => L("The processor slowed down because of heat.", "O processador reduziu a velocidade por calor."),
        StutterCause.Program => L($"The processor was full, and {r.Name} was using {r.Value:0}% of it.", $"O processador estava cheio, e {r.Name} usava {r.Value:0}% dele."),
        StutterCause.Device => L($"{r.Name} disconnected.", $"{r.Name} se desconectou."),
        StutterCause.DriverReset => L("Windows restarted the display driver.", "O Windows reiniciou o driver de vídeo."),
        _ => GameStutterCauseName(r.Cause),
    };

    static string GameStutterNetwork(StutterReason r)
    {
        if (r.Name.EndsWith("|down", StringComparison.Ordinal)) return L($"The network link {r.Name[..^5]} went down.", $"A conexão de rede {r.Name[..^5]} caiu.");
        var slow = r.Name.EndsWith("|slow", StringComparison.Ordinal);
        var target = slow ? r.Name[..^5] : r.Name;
        var where = target.Length == 0 ? L("the router", "o roteador") : target;
        return slow ? L($"The network was slow: {where} took {r.Value:0} ms to answer.", $"A rede estava lenta: {where} levou {r.Value:0} ms para responder.")
            : L($"The network lost packets: {where} didn't answer in time {r.Value:0} times.", $"A rede perdeu pacotes: {where} não respondeu a tempo {r.Value:0} vezes.");
    }

    /// <summary>What to try.</summary>
    public static string GameStutterTry(StutterCause cause) => cause switch
    {
        StutterCause.Interrupts => L("Measure the drivers on Latency, and update or replace that one.", "Meça os drivers em Latência, e atualize ou troque esse."),
        StutterCause.Network => L("Try a cable instead of Wi-Fi, and look for downloads on your network. Latency has a ping and a load test.", "Tente um cabo no lugar do Wi-Fi e veja se há downloads na sua rede. Latência tem um ping e um teste com carga."),
        StutterCause.Disk => L("See what else uses the disk, and whether the game is on a slow or nearly full one.", "Veja o que mais usa o disco, e se o jogo está num disco lento ou quase cheio."),
        StutterCause.Memory => L("Close programs you don't need while playing.", "Feche os programas de que você não precisa enquanto joga."),
        StutterCause.GpuLimit => L("Check the card's fans and temperature, and any overclock.", "Confira as ventoinhas e a temperatura da placa, e qualquer overclock."),
        StutterCause.CpuLimit => L("Check the processor's cooler and the power settings.", "Confira o cooler do processador e as opções de energia."),
        StutterCause.Program => L("Close it before playing.", "Feche-o antes de jogar."),
        StutterCause.Device => L("Try another cable or USB port.", "Tente outro cabo ou outra porta USB."),
        StutterCause.DriverReset => L("Undo any overclock or undervolt of the card, or try another driver.", "Desfaça qualquer overclock ou undervolt da placa, ou tente outro driver."),
        _ => "",
    };

    public static string GameStutterOpen(string page) => L($"Open {page}", $"Abrir {page}");
    public static string GameStutterSeeReport => L("See each one on Stability", "Ver cada um em Estabilidade");
    public static string GameStutterLast(string summary) => L($"Last session: {summary}", $"Última sessão: {summary}");

    // KOS Governor › Settings
    public static string GameStutterPingSwitch => L("Also watch the network during a game (ping)", "Observar também a rede durante o jogo (ping)");
    public static string GameStutterPingHelp => L("Off by default because it is network traffic. While a listed game is open in gamemode, KOS Engine pings your router and the address below four times a second, so the session report can tell whether the network dropped when the game stuttered. It shows your connection, not the game's server.",
        "Vem desligado porque gera tráfego de rede. Enquanto um jogo da lista está aberto no Gamemode, o KOS Engine faz ping no seu roteador e no endereço abaixo quatro vezes por segundo, para o relatório da sessão dizer se a rede caiu quando o jogo travou. Mostra a sua conexão, não o servidor do jogo.");
    public static string GameStutterPingAddress => L("Address on the internet", "Endereço na internet");
    public static string GameStutterPingInvalid => L("The address to ping isn't valid: type an IP address or a host name (e.g. 1.1.1.1).", "O endereço para o ping não é válido: digite um IP ou um nome (ex.: 1.1.1.1).");
}
