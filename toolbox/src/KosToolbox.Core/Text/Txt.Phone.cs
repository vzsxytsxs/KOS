namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Phone page (KOS Engine's phone API) ----------
    public static string PagePhone => L("Phone", "Phone");
    public static string PagePhoneSubtitle => L("See this PC's temperatures, FPS and load on your phone, and turn gamemode on or change the Governor profile from it. Local network only.", "See this PC's temperatures, FPS and load on your phone, and turn gamemode on or change the Governor profile from it. Local network only.");
    public static string PhoneApiTitle => L("Phone API", "Phone API");
    public static string PhoneTurnOn => L("Turn on", "Turn on");
    public static string PhoneTurnOff => L("Turn off", "Turn off");
    public static string PhoneNewCode => L("New QR code", "New QR code");
    public static string PhoneRevoke => L("Revoke", "Revoke");
    public static string PhoneCopyLink => L("Copy link", "Copy link");
    public static string PhoneOffText => L("Off: KOS Engine has no open port and does nothing for it.", "Off: KOS Engine has no open port and does nothing for it.");
    public static string PhoneOnText(int port, bool listening, bool engine) =>
        !engine ? $"On, but KOS Engine isn't running: start it and the API opens TCP {port}."
        : listening ? $"On · KOS Engine listens on TCP {port}, for this PC's local network only." : $"On · KOS Engine doesn't listen on TCP {port} (see its log).";
    public static string PhoneRuleText(bool saved, bool firewallOn, bool inFilters) =>
        !saved ? "KOS Firewall: no rule for it."
        : !firewallOn ? "KOS Firewall is off: its rule waits there for when it's on."
        : inFilters ? "KOS Firewall: TCP in from the local network only, to KOS Engine." : "KOS Firewall: the rule is saved but not in its filters.";
    public static string PhoneScanTitle => L("Pair a phone", "Pair a phone");
    public static string PhoneScanHelp => L("Open the KOS app on your phone and scan this code. It works once, for one phone, and only on this network.", "Open the KOS app on your phone and scan this code. It works once, for one phone, and only on this network.");
    public static string PhoneCodeValid(DateTime expiresLocal) => L($"Valid until {expiresLocal:t}.", $"Valid until {expiresLocal:t}.");
    public static string PhoneCodeExpired => L("This code has expired or was used: make a new one.", "This code has expired or was used: make a new one.");
    public static string PhoneDevicesTitle => L("Paired phones", "Paired phones");
    public static string PhoneNoDevices => L("No phone is paired.", "No phone is paired.");
    public static string PhoneDeviceLine(DateTime pairedLocal, DateTime lastSeenLocal, DateTime expiresLocal, bool expired) =>
        $"Paired {pairedLocal:d} · last seen {lastSeenLocal:g} · " + (expired ? "token expired: pair it again" : $"token valid until {expiresLocal:d}");
    public static string PhoneNetworkNote => L("Nothing leaves your network: the phone talks to KOS Engine directly over TLS (pinned certificate), with a token that expires 30 days after its last use.", "Nothing leaves your network: the phone talks to KOS Engine directly over TLS (pinned certificate), with a token that expires 30 days after its last use.");
    public static string PhoneNoNetwork => L("This PC has no local network connection (an address like 192.168.x.x or 10.x.x.x): the phone couldn't reach it.", "This PC has no local network connection (an address like 192.168.x.x or 10.x.x.x): the phone couldn't reach it.");
    public static string PhoneNoEngine => L("KOS Engine isn't installed (or its folder isn't protected): the firewall rule could only be for any program, so the phone API stays off. Install KOS Engine with KOS Setup.", "KOS Engine isn't installed (or its folder isn't protected): the firewall rule could only be for any program, so the phone API stays off. Install KOS Engine with KOS Setup.");
    public static string PhonePublicNetwork => L("This PC is only on networks Windows calls Public (such as a coffee shop's Wi-Fi): the phone API opens only on a Private network. In Windows' network settings, set your home network to Private.", "This PC is only on networks Windows calls Public (such as a coffee shop's Wi-Fi): the phone API opens only on a Private network. In Windows' network settings, set your home network to Private.");
    public static string PhoneNeedsAdmin => L("The phone API's settings and its firewall rule are for administrators: restart KOS Toolbox as administrator to see or change them.", "The phone API's settings and its firewall rule are for administrators: restart KOS Toolbox as administrator to see or change them.");
    public static string PhoneIsOff => L("The phone API is off: turn it on first.", "The phone API is off: turn it on first.");
    public static string PhoneTurnedOn(int port, bool listening, bool rule) =>
        listening ? $"Phone API on: KOS Engine listens on TCP {port}{(rule ? "; the KOS Firewall rule is in place" : "")}. Scan the code with the KOS app."
                  : $"Phone API saved as on, but nothing listens on TCP {port} yet: is KOS Engine running?";
    public static string PhoneTurnedOff(bool closed, bool ruleGone) =>
        closed && ruleGone ? "Phone API off: the port is closed and the KOS Firewall rule removed." : $"Phone API saved as off, but {(closed ? "the KOS Firewall rule is still there" : "the port is still open")}.";
    public static string PhoneRevoked(string name) => L($"{name} can no longer connect.", $"{name} can no longer connect.");
    public static string PhoneFailed(string message) => L($"Phone API: {message}", $"Phone API: {message}");

    // Stream Deck
    public static string DeckTitle => L("Stream Deck", "Stream Deck");
    public static string DeckHelp => L("Buttons for the phone. Tap opens the program as you, without administrator rights, or closes it politely when it runs; hold ends it. The phone only sees the name and icon: the program and its arguments stay on this PC.", "Buttons for the phone. Tap opens the program as you, without administrator rights, or closes it politely when it runs; hold ends it. The phone only sees the name and icon: the program and its arguments stay on this PC.");
    public static string DeckEmpty => L("No buttons yet.", "No buttons yet.");
    public static string DeckName => L("Name", "Name");
    public static string DeckProgram => L("Program", "Program");
    public static string DeckArguments => L("Arguments (optional)", "Arguments (optional)");
    public static string DeckIcon => L("Icon", "Icon");
    public static string DeckBrowse => L("Browse…", "Browse…");
    public static string DeckChooseIcon => L("Choose image…", "Choose image…");
    public static string DeckProgramIcon => L("Program's icon", "Program's icon");
    public static string DeckAdd => L("Add button", "Add button");
    public static string DeckSave => L("Save button", "Save button");
    public static string DeckCancel => L("Cancel", "Cancel");
    public static string DeckEdit => L("Edit", "Edit");
    public static string DeckRemove => L("Remove", "Remove");
    public static string DeckUp => L("Up", "Up");
    public static string DeckDown => L("Down", "Down");
    public static string DeckNoIcon => L("This image can't be used as an icon (PNG, JPEG, BMP, ICO or a program; at most 16 KB once made 64 px).", "This image can't be used as an icon (PNG, JPEG, BMP, ICO or a program; at most 16 KB once made 64 px).");
    public static string DeckSaved(string name) => L($"Stream Deck: \"{name}\" saved; the phone shows it now.", $"Stream Deck: \"{name}\" saved; the phone shows it now.");
    public static string DeckRemoved(string name) => L($"Stream Deck: \"{name}\" removed.", $"Stream Deck: \"{name}\" removed.");
    public static string DeckBadName(int max) => L($"The name must be 1 to {max} characters.", $"The name must be 1 to {max} characters.");
    public static string DeckBadArguments(int max) => L($"The arguments must be at most {max} characters, on one line.", $"The arguments must be at most {max} characters, on one line.");
    public static string DeckBadIcon => L("The icon isn't a PNG image of at most 16 KB.", "The icon isn't a PNG image of at most 16 KB.");
    public static string DeckBadPath => L("The program must be a full path to an .exe on this PC.", "The program must be a full path to an .exe on this PC.");

    // Terminal
    public static string TermTitle => L("Terminal", "Terminal");
    public static string TermHelp => L("A command prompt on the phone, run as you without administrator rights, in a process of its own. Only the phones you allow in the list above can open it, with this PIN; it closes after 5 idle minutes, and 5 wrong PINs lock a phone out for 15 minutes. Everything typed is written to the history first. It opens only when you sign in to Windows with a standard (not administrator) account, or with an administrator account and UAC at \"Always notify\": otherwise what it runs could still get administrator rights, and it stays closed.", "A command prompt on the phone, run as you without administrator rights, in a process of its own. Only the phones you allow in the list above can open it, with this PIN; it closes after 5 idle minutes, and 5 wrong PINs lock a phone out for 15 minutes. Everything typed is written to the history first. It opens only when you sign in to Windows with a standard (not administrator) account, or with an administrator account and UAC at \"Always notify\": otherwise what it runs could still get administrator rights, and it stays closed.");
    public static string TermTurnOn => L("Turn terminal on", "Turn terminal on");
    public static string TermTurnOff => L("Turn terminal off", "Turn terminal off");
    public static string TermPin => L("PIN (6 to 12 digits)", "PIN (6 to 12 digits)");
    public static string TermSetPin => L("Set PIN", "Set PIN");
    public static string TermHistory => L("History", "History");
    public static string TermRefresh => L("Refresh", "Refresh");
    public static string TermNoHistory => L("Nothing run from a phone yet.", "Nothing run from a phone yet.");
    public static string TermAllow => L("Allow terminal", "Allow terminal");
    public static string TermDisallow => L("No terminal", "No terminal");
    public static string TermTurnedOn => L("Terminal on: the phones you allowed can open it with the PIN.", "Terminal on: the phones you allowed can open it with the PIN.");
    public static string TermTurnedOff => L("Terminal off: any open session was ended.", "Terminal off: any open session was ended.");
    public static string TermPinSet => L("Terminal PIN set; every phone's wrong attempts were cleared.", "Terminal PIN set; every phone's wrong attempts were cleared.");
    /// <param name="account">The engine's own check (<c>PhoneTerminal.AccountProblem</c>): null, or why it refuses.</param>
    public static string TermStatus(bool on, bool pin, int allowed, string? account) =>
        account switch { "term-uac-off" => TermUacOff, "term-admin-account" => TermAdminAccount, null => null, _ => TermNoUser } is { } refused ? refused
        : !on ? "Off." : !pin ? "On, but no PIN is set yet: no phone can open it." : allowed == 0 ? "On, but no phone is allowed yet." : $"On for {allowed} phone{(allowed == 1 ? "" : "s")}.";
    public static string TermAllowed(string name, bool allowed) => allowed ? $"{name} can open the terminal (with the PIN)." : $"{name} can no longer open the terminal.";
    public static string TermPinProblem(int min, int max) => L($"The PIN must be {min} to {max} digits.", $"The PIN must be {min} to {max} digits.");
    public static string TermUacOff => L("UAC is off on this PC: your account is a full administrator's, so a terminal can't run without administrator rights. The phone can't open it while UAC is off.", "UAC is off on this PC: your account is a full administrator's, so a terminal can't run without administrator rights. The phone can't open it while UAC is off.");
    public static string TermAdminAccount => L("You're signed in with an administrator account and UAC isn't at \"Always notify\": what the terminal runs could still get administrator rights, so the phone can't open it. Use a standard account, or set UAC to \"Always notify\".", "You're signed in with an administrator account and UAC isn't at \"Always notify\": what the terminal runs could still get administrator rights, so the phone can't open it. Use a standard account, or set UAC to \"Always notify\".");
    public static string TermNoUser => L("Nobody is signed in to Windows (no desktop), so the terminal can't open.", "Nobody is signed in to Windows (no desktop), so the terminal can't open.");
    public static string TermHistoryLine(DateTime local, string device, string what) => L($"{local:yyyy-MM-dd HH:mm:ss}  {device}  {what}", $"{local:yyyy-MM-dd HH:mm:ss}  {device}  {what}");
}
