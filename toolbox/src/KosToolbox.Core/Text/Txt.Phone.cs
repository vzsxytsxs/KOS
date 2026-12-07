namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Phone page (KOS Engine's phone API) ----------
    public const string PagePhone = "Phone";
    public const string PagePhoneSubtitle = "See this PC's temperatures, FPS and load on your phone, and turn gamemode on or change the Governor profile from it. Local network only.";
    public const string PhoneApiTitle = "Phone API";
    public const string PhoneTurnOn = "Turn on", PhoneTurnOff = "Turn off", PhoneNewCode = "New QR code", PhoneRevoke = "Revoke", PhoneCopyLink = "Copy link";
    public const string PhoneOffText = "Off: KOS Engine has no open port and does nothing for it.";
    public static string PhoneOnText(int port, bool listening, bool engine) =>
        !engine ? $"On, but KOS Engine isn't running: start it and the API opens TCP {port}."
        : listening ? $"On · KOS Engine listens on TCP {port}, for this PC's local network only." : $"On · KOS Engine doesn't listen on TCP {port} (see its log).";
    public static string PhoneRuleText(bool saved, bool firewallOn, bool inFilters) =>
        !saved ? "KOS Firewall: no rule for it."
        : !firewallOn ? "KOS Firewall is off: its rule waits there for when it's on."
        : inFilters ? "KOS Firewall: TCP in from the local network only, to KOS Engine." : "KOS Firewall: the rule is saved but not in its filters.";
    public const string PhoneScanTitle = "Pair a phone";
    public const string PhoneScanHelp = "Open the KOS app on your phone and scan this code. It works once, for one phone, and only on this network.";
    public static string PhoneCodeValid(DateTime expiresLocal) => $"Valid until {expiresLocal:t}.";
    public const string PhoneCodeExpired = "This code has expired or was used: make a new one.";
    public const string PhoneDevicesTitle = "Paired phones";
    public const string PhoneNoDevices = "No phone is paired.";
    public static string PhoneDeviceLine(DateTime pairedLocal, DateTime lastSeenLocal, DateTime expiresLocal, bool expired) =>
        $"Paired {pairedLocal:d} · last seen {lastSeenLocal:g} · " + (expired ? "token expired: pair it again" : $"token valid until {expiresLocal:d}");
    public const string PhoneNetworkNote = "Nothing leaves your network: the phone talks to KOS Engine directly over TLS (pinned certificate), with a token that expires 30 days after its last use.";
    public const string PhoneNoNetwork = "This PC has no local network connection (an address like 192.168.x.x or 10.x.x.x): the phone couldn't reach it.";
    public const string PhoneNoEngine = "KOS Engine isn't installed (or its folder isn't protected): the firewall rule could only be for any program, so the phone API stays off. Install KOS Engine with KOS Setup.";
    public const string PhonePublicNetwork = "This PC is only on networks Windows calls Public (such as a coffee shop's Wi-Fi): the phone API opens only on a Private network. In Windows' network settings, set your home network to Private.";
    public const string PhoneNeedsAdmin = "The phone API's settings and its firewall rule are for administrators: restart KOS Toolbox as administrator to see or change them.";
    public const string PhoneIsOff = "The phone API is off: turn it on first.";
    public static string PhoneTurnedOn(int port, bool listening, bool rule) =>
        listening ? $"Phone API on: KOS Engine listens on TCP {port}{(rule ? "; the KOS Firewall rule is in place" : "")}. Scan the code with the KOS app."
                  : $"Phone API saved as on, but nothing listens on TCP {port} yet: is KOS Engine running?";
    public static string PhoneTurnedOff(bool closed, bool ruleGone) =>
        closed && ruleGone ? "Phone API off: the port is closed and the KOS Firewall rule removed." : $"Phone API saved as off, but {(closed ? "the KOS Firewall rule is still there" : "the port is still open")}.";
    public static string PhoneRevoked(string name) => $"{name} can no longer connect.";
    public static string PhoneFailed(string message) => $"Phone API: {message}";

    // Stream Deck
    public const string DeckTitle = "Stream Deck";
    public const string DeckHelp = "Buttons for the phone. Tap opens the program as you, without administrator rights, or closes it politely when it runs; hold ends it. The phone only sees the name and icon: the program and its arguments stay on this PC.";
    public const string DeckEmpty = "No buttons yet.";
    public const string DeckName = "Name", DeckProgram = "Program", DeckArguments = "Arguments (optional)", DeckIcon = "Icon";
    public const string DeckBrowse = "Browse…", DeckChooseIcon = "Choose image…", DeckProgramIcon = "Program's icon", DeckAdd = "Add button", DeckSave = "Save button",
        DeckCancel = "Cancel", DeckEdit = "Edit", DeckRemove = "Remove", DeckUp = "Up", DeckDown = "Down";
    public const string DeckNoIcon = "This image can't be used as an icon (PNG, JPEG, BMP, ICO or a program; at most 16 KB once made 64 px).";
    public static string DeckSaved(string name) => $"Stream Deck: \"{name}\" saved; the phone shows it now.";
    public static string DeckRemoved(string name) => $"Stream Deck: \"{name}\" removed.";
    public static string DeckBadName(int max) => $"The name must be 1 to {max} characters.";
    public static string DeckBadArguments(int max) => $"The arguments must be at most {max} characters, on one line.";
    public const string DeckBadIcon = "The icon isn't a PNG image of at most 16 KB.", DeckBadPath = "The program must be a full path to an .exe on this PC.";

    // Terminal
    public const string TermTitle = "Terminal";
    public const string TermHelp = "A command prompt on the phone, run as you without administrator rights, in a process of its own. Only the phones you allow in the list above can open it, with this PIN; it closes after 5 idle minutes, and 5 wrong PINs lock a phone out for 15 minutes. Everything typed is written to the history first. It opens only when you sign in to Windows with a standard (not administrator) account, or with an administrator account and UAC at \"Always notify\": otherwise what it runs could still get administrator rights, and it stays closed.";
    public const string TermTurnOn = "Turn terminal on", TermTurnOff = "Turn terminal off";
    public const string TermPin = "PIN (6 to 12 digits)", TermSetPin = "Set PIN", TermHistory = "History", TermRefresh = "Refresh", TermNoHistory = "Nothing run from a phone yet.";
    public const string TermAllow = "Allow terminal", TermDisallow = "No terminal";
    public const string TermTurnedOn = "Terminal on: the phones you allowed can open it with the PIN.";
    public const string TermTurnedOff = "Terminal off: any open session was ended.";
    public const string TermPinSet = "Terminal PIN set; every phone's wrong attempts were cleared.";
    /// <param name="account">The engine's own check (<c>PhoneTerminal.AccountProblem</c>): null, or why it refuses.</param>
    public static string TermStatus(bool on, bool pin, int allowed, string? account) =>
        account switch { "term-uac-off" => TermUacOff, "term-admin-account" => TermAdminAccount, null => null, _ => TermNoUser } is { } refused ? refused
        : !on ? "Off." : !pin ? "On, but no PIN is set yet: no phone can open it." : allowed == 0 ? "On, but no phone is allowed yet." : $"On for {allowed} phone{(allowed == 1 ? "" : "s")}.";
    public static string TermAllowed(string name, bool allowed) => allowed ? $"{name} can open the terminal (with the PIN)." : $"{name} can no longer open the terminal.";
    public static string TermPinProblem(int min, int max) => $"The PIN must be {min} to {max} digits.";
    public const string TermUacOff = "UAC is off on this PC: your account is a full administrator's, so a terminal can't run without administrator rights. The phone can't open it while UAC is off.";
    public const string TermAdminAccount = "You're signed in with an administrator account and UAC isn't at \"Always notify\": what the terminal runs could still get administrator rights, so the phone can't open it. Use a standard account, or set UAC to \"Always notify\".";
    public const string TermNoUser = "Nobody is signed in to Windows (no desktop), so the terminal can't open.";
    public static string TermHistoryLine(DateTime local, string device, string what) => $"{local:yyyy-MM-dd HH:mm:ss}  {device}  {what}";
}
