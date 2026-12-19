namespace KosToolbox.Core.Text;

/// <summary>Texts for the Phone page's Power card (protocol version 2): power from the phone and Wake-on-LAN.</summary>
public static partial class Txt
{
    public static string PhonePowerTitle => L("Power", "Energia");
    public static string PhonePowerTurnOn => L("Allow power", "Permitir energia");
    public static string PhonePowerTurnOff => L("Don't allow power", "Não permitir energia");
    public static string PhonePowerOnText => L("On: a paired phone can shut down, restart, sleep or lock this PC (it asks you to hold the button first).", "Ligado: um celular pareado pode desligar, reiniciar, suspender ou bloquear este PC (ele pede para segurar o botão antes).");
    public static string PhonePowerOffText => L("Off: phones can't shut down, restart, sleep or lock this PC.", "Desligado: os celulares não podem desligar, reiniciar, suspender nem bloquear este PC.");
    public static string PhonePowerTurnedOn => L("Power from the phone allowed.", "Energia pelo celular permitida.");
    public static string PhonePowerTurnedOff => L("Power from the phone no longer allowed.", "Energia pelo celular não é mais permitida.");
    public static string PhonePowerHelp => L("Every power action from a phone is written to KOS Engine's log with the phone's name. Shut down and restart go through Windows' own shutdown: a program with unsaved work can still hold it. Changed here, the phone shows it the next time it connects.", "Cada ação de energia vinda de um celular vai para o log do KOS Engine com o nome do celular. Desligar e reiniciar passam pelo desligamento do próprio Windows: um programa com trabalho não salvo ainda pode segurá-lo. Mudado aqui, o celular mostra na próxima vez que se conectar.");
    public static string PhoneShotTitle => L("Screenshots", "Capturas de tela");
    public static string PhoneShotTurnOn => L("Allow screenshots", "Permitir capturas de tela");
    public static string PhoneShotTurnOff => L("Don't allow screenshots", "Não permitir capturas de tela");
    public static string PhoneShotOnText => L("On: a paired phone can take a screenshot of this PC and see it (the picture is also saved where KOS saves screenshots).", "Ligado: um celular pareado pode fazer uma captura de tela deste PC e vê-la (a imagem também é salva onde o KOS salva as capturas de tela).");
    public static string PhoneShotOffText => L("Off: phones can't see this PC's screen.", "Desligado: os celulares não podem ver a tela deste PC.");
    public static string PhoneShotTurnedOn => L("Screenshots from the phone allowed.", "Capturas de tela pelo celular permitidas.");
    public static string PhoneShotTurnedOff => L("Screenshots from the phone no longer allowed.", "Capturas de tela pelo celular não são mais permitidas.");
    public static string PhoneShotHelp => L("A screenshot shows whatever is on the screen, passwords and messages included. At most one every 3 seconds per phone. Changed here, the phone shows it the next time it connects.", "Uma captura de tela mostra o que estiver na tela, inclusive senhas e mensagens. No máximo uma a cada 3 segundos por celular. Mudado aqui, o celular mostra na próxima vez que se conectar.");
    public static string PhoneClipTitle => L("Save clip", "Salvar clipe");
    public static string PhoneClipTurnOn => L("Allow saving clips", "Permitir salvar clipes");
    public static string PhoneClipTurnOff => L("Don't allow saving clips", "Não permitir salvar clipes");
    public static string PhoneClipOnText => L("On: a paired phone can save the instant replay's last seconds as a clip on this PC.", "Ligado: um celular pareado pode salvar os últimos segundos do replay instantâneo como um clipe neste PC.");
    public static string PhoneClipOffText => L("Off: phones can't save clips.", "Desligado: os celulares não podem salvar clipes.");
    public static string PhoneClipTurnedOn => L("Saving clips from the phone allowed.", "Salvar clipes pelo celular permitido.");
    public static string PhoneClipTurnedOff => L("Saving clips from the phone no longer allowed.", "Salvar clipes pelo celular não é mais permitido.");
    public static string PhoneClipHelp => L("Each clip takes disk space, and over the clip folder's limit the oldest clips are deleted. At most one clip per clip length per phone (at least 15 s) and 12 an hour from all phones. Changed here, the phone shows it the next time it connects.", "Cada clipe ocupa espaço em disco, e acima do limite da pasta de clipes os mais antigos são excluídos. No máximo um clipe por duração de clipe por celular (pelo menos 15 s) e 12 por hora somando todos os celulares. Mudado aqui, o celular mostra na próxima vez que se conectar.");
    public static string PhoneWakeTitle => L("Wake PC from the phone", "Ligar o PC pelo celular");
    public static string PhoneWakeHelp => L("The phone keeps this PC's network address from pairing and, when the PC doesn't answer, sends Wake-on-LAN's magic packet on the local network. It wakes the PC only when the network adapter's Wake on Magic Packet is on and the PC's firmware (BIOS/UEFI) allows waking from the network. From shut down it also needs the adapter's Wake from shut down where the driver has one, and in the firmware ErP/EuP off and wake by PCI-E or LAN on (KOS doesn't change the firmware: set it there yourself). Wi-Fi adapters rarely wake a PC.", "O celular guarda o endereço de rede deste PC desde o pareamento e, quando o PC não responde, envia o magic packet do Wake-on-LAN na rede local. Ele só acorda o PC quando o Wake on Magic Packet do adaptador de rede está ligado e o firmware do PC (BIOS/UEFI) permite acordar pela rede. A partir do PC desligado também precisa do Acordar do desligamento do adaptador, quando o driver tem um, e no firmware o ErP/EuP desligado e o despertar por PCI-E ou LAN ligado (o KOS não muda o firmware: ajuste lá você mesmo). Adaptadores Wi-Fi raramente acordam um PC.");
    public static string PhoneWakeNone => L("No connected network adapter found.", "Nenhum adaptador de rede conectado encontrado.");
    public static string PhoneWakeTurnOn => L("Turn on", "Ligar");

    public static string PhoneWakeLine(bool? on, bool offByKos) => on switch
    {
        null => L("Doesn't offer Wake on Magic Packet: this adapter can't wake the PC.", "Não oferece Wake on Magic Packet: este adaptador não pode acordar o PC."),
        true => L("Wake on Magic Packet: on.", "Wake on Magic Packet: ligado."),
        false when offByKos => L("Wake on Magic Packet: off. KOS's network setup turns it off on a KOS image (it saves the adapter some work); turn it back on for the phone's Wake PC. The adapter restarts: the connection drops for a few seconds.", "Wake on Magic Packet: desligado. A configuração de rede do KOS o desliga numa imagem do KOS (poupa trabalho ao adaptador); ligue-o de novo para o Ligar o PC do celular. O adaptador reinicia: a conexão cai por alguns segundos."),
        false => L("Wake on Magic Packet: off. Turn it on for the phone's Wake PC. The adapter restarts: the connection drops for a few seconds.", "Wake on Magic Packet: desligado. Ligue-o para o Ligar o PC do celular. O adaptador reinicia: a conexão cai por alguns segundos."),
    };

    /// <summary>The driver's own switch for waking from shut down (Realtek's Shutdown Wake-On-Lan); shown only where the driver has one.</summary>
    public static string PhoneWakeShutdownLine(bool on, bool offByKos) => (on, offByKos) switch
    {
        (true, _) => L("Wake from shut down: on.", "Acordar do desligamento: ligado."),
        (false, true) => L("Wake from shut down: off. KOS's network setup turns it off on a KOS image; without it this adapter can't wake the PC from shut down, only from sleep. Turn on turns it on (the adapter restarts: the connection drops for a few seconds).", "Acordar do desligamento: desligado. A configuração de rede do KOS o desliga numa imagem do KOS; sem ele este adaptador não acorda o PC desligado, só suspenso. Ligar o liga (o adaptador reinicia: a conexão cai por alguns segundos)."),
        (false, false) => L("Wake from shut down: off. Without it this adapter can't wake the PC from shut down, only from sleep. Turn on turns it on (the adapter restarts: the connection drops for a few seconds).", "Acordar do desligamento: desligado. Sem ele este adaptador não acorda o PC desligado, só suspenso. Ligar o liga (o adaptador reinicia: a conexão cai por alguns segundos)."),
    };

    public static string PhoneWakeTurnedOn(string adapter) => L($"{adapter}: Wake-on-LAN on.", $"{adapter}: Wake-on-LAN ligado.");
    public static string PhoneWakeTurnedOnReboot(string adapter) => L($"{adapter}: Wake-on-LAN on; Windows asks for a restart before it applies.", $"{adapter}: Wake-on-LAN ligado; o Windows pede um reinício antes de valer.");
}
