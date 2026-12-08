namespace KosToolbox.Core.Text;

/// <summary>Texts for the Phone page's Power card (protocol version 2): power from the phone and Wake-on-LAN.</summary>
public static partial class Txt
{
    public const string PhonePowerTitle = "Power",
        PhonePowerTurnOn = "Allow power", PhonePowerTurnOff = "Don't allow power",
        PhonePowerOnText = "On: a paired phone can shut down, restart, sleep or lock this PC (it asks you to hold the button first).",
        PhonePowerOffText = "Off: phones can't shut down, restart, sleep or lock this PC.",
        PhonePowerTurnedOn = "Power from the phone allowed.", PhonePowerTurnedOff = "Power from the phone no longer allowed.",
        PhonePowerHelp = "Every power action from a phone is written to KOS Engine's log with the phone's name. Shut down and restart go through Windows' own shutdown: a program with unsaved work can still hold it. Changed here, the phone shows it the next time it connects.",
        PhoneShotTitle = "Screenshots",
        PhoneShotTurnOn = "Allow screenshots", PhoneShotTurnOff = "Don't allow screenshots",
        PhoneShotOnText = "On: a paired phone can take a screenshot of this PC and see it (the picture is also saved where KOS saves screenshots).",
        PhoneShotOffText = "Off: phones can't see this PC's screen.",
        PhoneShotTurnedOn = "Screenshots from the phone allowed.", PhoneShotTurnedOff = "Screenshots from the phone no longer allowed.",
        PhoneShotHelp = "A screenshot shows whatever is on the screen, passwords and messages included. At most one every 3 seconds per phone. Changed here, the phone shows it the next time it connects.",
        PhoneClipTitle = "Save clip",
        PhoneClipTurnOn = "Allow saving clips", PhoneClipTurnOff = "Don't allow saving clips",
        PhoneClipOnText = "On: a paired phone can save the instant replay's last seconds as a clip on this PC.",
        PhoneClipOffText = "Off: phones can't save clips.",
        PhoneClipTurnedOn = "Saving clips from the phone allowed.", PhoneClipTurnedOff = "Saving clips from the phone no longer allowed.",
        PhoneClipHelp = "Each clip takes disk space, and over the clip folder's limit the oldest clips are deleted. At most one clip per clip length per phone (at least 15 s) and 12 an hour from all phones. Changed here, the phone shows it the next time it connects.",
        PhoneWakeTitle = "Wake PC from the phone",
        PhoneWakeHelp = "The phone keeps this PC's network address from pairing and, when the PC doesn't answer, sends Wake-on-LAN's magic packet on the local network. It wakes the PC only when the network adapter's Wake on Magic Packet is on and the PC's firmware (BIOS/UEFI) allows waking from the network; from a full shutdown it also needs Windows' fast startup or the firmware's own setting. Wi-Fi adapters rarely wake a PC.",
        PhoneWakeNone = "No connected network adapter found.",
        PhoneWakeTurnOn = "Turn on";

    public static string PhoneWakeLine(bool? on, bool offByKos) => on switch
    {
        null => "Doesn't offer Wake on Magic Packet: this adapter can't wake the PC.",
        true => "Wake on Magic Packet: on.",
        false when offByKos => "Wake on Magic Packet: off. KOS's network setup turns it off on a KOS image (it saves the adapter some work); turn it back on for the phone's Wake PC. The adapter restarts: the connection drops for a few seconds.",
        false => "Wake on Magic Packet: off. Turn it on for the phone's Wake PC. The adapter restarts: the connection drops for a few seconds.",
    };

    public static string PhoneWakeTurnedOn(string adapter) => $"{adapter}: Wake on Magic Packet on.";
    public static string PhoneWakeTurnedOnReboot(string adapter) => $"{adapter}: Wake on Magic Packet on; Windows asks for a restart before it applies.";
}
