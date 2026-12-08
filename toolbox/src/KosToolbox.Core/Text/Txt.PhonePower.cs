namespace KosToolbox.Core.Text;

/// <summary>Texts for the Phone page's Power card (protocol version 2): power from the phone and Wake-on-LAN.</summary>
public static partial class Txt
{
    public static string PhonePowerTitle => L("Power", "Power");
    public static string PhonePowerTurnOn => L("Allow power", "Allow power");
    public static string PhonePowerTurnOff => L("Don't allow power", "Don't allow power");
    public static string PhonePowerOnText => L("On: a paired phone can shut down, restart, sleep or lock this PC (it asks you to hold the button first).", "On: a paired phone can shut down, restart, sleep or lock this PC (it asks you to hold the button first).");
    public static string PhonePowerOffText => L("Off: phones can't shut down, restart, sleep or lock this PC.", "Off: phones can't shut down, restart, sleep or lock this PC.");
    public static string PhonePowerTurnedOn => L("Power from the phone allowed.", "Power from the phone allowed.");
    public static string PhonePowerTurnedOff => L("Power from the phone no longer allowed.", "Power from the phone no longer allowed.");
    public static string PhonePowerHelp => L("Every power action from a phone is written to KOS Engine's log with the phone's name. Shut down and restart go through Windows' own shutdown: a program with unsaved work can still hold it. Changed here, the phone shows it the next time it connects.", "Every power action from a phone is written to KOS Engine's log with the phone's name. Shut down and restart go through Windows' own shutdown: a program with unsaved work can still hold it. Changed here, the phone shows it the next time it connects.");
    public static string PhoneShotTitle => L("Screenshots", "Screenshots");
    public static string PhoneShotTurnOn => L("Allow screenshots", "Allow screenshots");
    public static string PhoneShotTurnOff => L("Don't allow screenshots", "Don't allow screenshots");
    public static string PhoneShotOnText => L("On: a paired phone can take a screenshot of this PC and see it (the picture is also saved where KOS saves screenshots).", "On: a paired phone can take a screenshot of this PC and see it (the picture is also saved where KOS saves screenshots).");
    public static string PhoneShotOffText => L("Off: phones can't see this PC's screen.", "Off: phones can't see this PC's screen.");
    public static string PhoneShotTurnedOn => L("Screenshots from the phone allowed.", "Screenshots from the phone allowed.");
    public static string PhoneShotTurnedOff => L("Screenshots from the phone no longer allowed.", "Screenshots from the phone no longer allowed.");
    public static string PhoneShotHelp => L("A screenshot shows whatever is on the screen, passwords and messages included. At most one every 3 seconds per phone. Changed here, the phone shows it the next time it connects.", "A screenshot shows whatever is on the screen, passwords and messages included. At most one every 3 seconds per phone. Changed here, the phone shows it the next time it connects.");
    public static string PhoneClipTitle => L("Save clip", "Save clip");
    public static string PhoneClipTurnOn => L("Allow saving clips", "Allow saving clips");
    public static string PhoneClipTurnOff => L("Don't allow saving clips", "Don't allow saving clips");
    public static string PhoneClipOnText => L("On: a paired phone can save the instant replay's last seconds as a clip on this PC.", "On: a paired phone can save the instant replay's last seconds as a clip on this PC.");
    public static string PhoneClipOffText => L("Off: phones can't save clips.", "Off: phones can't save clips.");
    public static string PhoneClipTurnedOn => L("Saving clips from the phone allowed.", "Saving clips from the phone allowed.");
    public static string PhoneClipTurnedOff => L("Saving clips from the phone no longer allowed.", "Saving clips from the phone no longer allowed.");
    public static string PhoneClipHelp => L("Each clip takes disk space, and over the clip folder's limit the oldest clips are deleted. At most one clip per clip length per phone (at least 15 s) and 12 an hour from all phones. Changed here, the phone shows it the next time it connects.", "Each clip takes disk space, and over the clip folder's limit the oldest clips are deleted. At most one clip per clip length per phone (at least 15 s) and 12 an hour from all phones. Changed here, the phone shows it the next time it connects.");
    public static string PhoneWakeTitle => L("Wake PC from the phone", "Wake PC from the phone");
    public static string PhoneWakeHelp => L("The phone keeps this PC's network address from pairing and, when the PC doesn't answer, sends Wake-on-LAN's magic packet on the local network. It wakes the PC only when the network adapter's Wake on Magic Packet is on and the PC's firmware (BIOS/UEFI) allows waking from the network; from a full shutdown it also needs Windows' fast startup or the firmware's own setting. Wi-Fi adapters rarely wake a PC.", "The phone keeps this PC's network address from pairing and, when the PC doesn't answer, sends Wake-on-LAN's magic packet on the local network. It wakes the PC only when the network adapter's Wake on Magic Packet is on and the PC's firmware (BIOS/UEFI) allows waking from the network; from a full shutdown it also needs Windows' fast startup or the firmware's own setting. Wi-Fi adapters rarely wake a PC.");
    public static string PhoneWakeNone => L("No connected network adapter found.", "No connected network adapter found.");
    public static string PhoneWakeTurnOn => L("Turn on", "Turn on");

    public static string PhoneWakeLine(bool? on, bool offByKos) => on switch
    {
        null => "Doesn't offer Wake on Magic Packet: this adapter can't wake the PC.",
        true => "Wake on Magic Packet: on.",
        false when offByKos => "Wake on Magic Packet: off. KOS's network setup turns it off on a KOS image (it saves the adapter some work); turn it back on for the phone's Wake PC. The adapter restarts: the connection drops for a few seconds.",
        false => "Wake on Magic Packet: off. Turn it on for the phone's Wake PC. The adapter restarts: the connection drops for a few seconds.",
    };

    public static string PhoneWakeTurnedOn(string adapter) => L($"{adapter}: Wake on Magic Packet on.", $"{adapter}: Wake on Magic Packet on.");
    public static string PhoneWakeTurnedOnReboot(string adapter) => L($"{adapter}: Wake on Magic Packet on; Windows asks for a restart before it applies.", $"{adapter}: Wake on Magic Packet on; Windows asks for a restart before it applies.");
}
