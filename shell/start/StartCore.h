#pragma once
// KOS Start's logic without UI or system access: the user's config (read and written as JSON), the search ranking and the quick
// buttons. KosStart.exe links it; KosStartCore.dll (build.cmd) exports the C functions below so the xUnit tests can call them.
#include <string>
#include <vector>
#include <functional>

namespace KosStart
{
    enum class LayoutKind { B5c, B1, B3 };
    /// KOS Start's animations: as KOS Toolbox's own animations setting says (the default), or always on or off.
    enum class Motion { Kos, On, Off };
    /// The quick panel's blocks: two columns with the name beside the icon ("columns", the default), no boxes ("plain"), or a list with
    /// switches ("list").
    enum class PanelLook { Columns = 0, Plain = 1, List = 2 };
    enum class Kind { App = 0, Setting = 1, Folder = 2, File = 3, Command = 4, Game = 5 };

    /// The quick buttons KOS Start knows, in the order the Toolbox lists them.
    inline const wchar_t* const QuickIds[] = { L"wifi", L"bluetooth", L"volume", L"kos", L"gamemode" };
    /// B1's folders: Windows' own folders by these names (resolved by KosStart.exe), the default list in this order.
    inline const wchar_t* const FolderNames[] = { L"documents", L"downloads", L"pictures", L"videos", L"music", L"desktop" };
    constexpr size_t MaxFolders = 12;

    struct Config
    {
        LayoutKind Layout = LayoutKind::B5c;
        std::vector<std::wstring> Quick{ L"wifi", L"bluetooth", L"volume", L"kos" };
        /// App ids (an Apps folder parsing name, or a name matched against the apps' names); the KOS default list when the file has none.
        std::vector<std::wstring> Pins;
        bool PinsFromFile = false;
        Motion Animations = Motion::Kos;
        /// The menu's and the quick panel's animations at 60 frames a second instead of the monitor's own refresh rate ("frames": "60").
        bool Sixty = false;
        /// Everything KosStart.exe draws, by the processor instead of the GPU ("drawing": "cpu"): no video driver is loaded.
        bool CpuDrawing = false;
        PanelLook Panel = PanelLook::Columns; // "panel"
        /// B1's folders: a name of FolderNames or a full path on a drive letter; the default list until the user changes it (then saved).
        std::vector<std::wstring> Folders{ std::begin(FolderNames), std::end(FolderNames) };
        bool FoldersFromFile = false;
        /// Couch mode's hidden games (library ids, as a game pin's after "game:"): KOS Start only keeps them through its own writes.
        std::vector<std::wstring> Hidden;
    };
    constexpr size_t MaxHidden = 500;

    /// A folder B1 can show: one of FolderNames, or a full path on a drive letter (never relative, never a network path: the menu
    /// never waits on a network to draw it), shorter than 1024.
    bool UsableFolder(const std::wstring& folder);
    /// Adds a folder at the end (from the right-click menu's "Add a folder"); false when it isn't usable, is there already (any case)
    /// or the list has MaxFolders. Removes the one at index. Either way the list is the user's from then on (written to the file).
    bool AddFolder(Config& config, const std::wstring& folder);
    bool RemoveFolder(Config& config, size_t index);

    std::vector<std::wstring> DefaultPins();
    /// A pinned game is "game:" and its library id ("game:steam:730"); a pin naming another prefix ("game:foo") isn't kept.
    constexpr const wchar_t* GamePrefix = L"game:";
    bool GamePinOk(const std::wstring& pin);
    /// Reads the config's JSON. Anything it can't use (not JSON, another version, an unknown layout or button, a wrong type) falls back to
    /// that part's default, never to an error: a broken file can't stop the menu. At most 4 quick buttons and 24 pins, no duplicates.
    Config ParseConfig(const std::wstring& json);
    std::wstring WriteConfig(const Config& config);
    const wchar_t* LayoutName(LayoutKind layout);
    /// Whether a frame is due at a monitor's refresh, ms after the last one drawn: always, or about 60 times a second (the refreshes that
    /// come nearest to it: every 4th at 240 Hz, every 2nd at 120, each one at 75 and below).
    inline bool FrameDue(double ms, bool sixty) { return !sixty || ms >= 13; }
    /// Whether KOS Start animates: the config's choice, or for Motion::Kos the "EnableAnimations" of KOS Toolbox's settings.json
    /// (on when that file is missing, unreadable or doesn't say).
    bool AnimationsOn(const Config& config, const std::wstring& toolboxSettings);

    struct Item { std::wstring Name, Keys; Kind What; };
    /// The items matching the query, best first: name starts with it, then a word of the name does, then the name contains it, then a
    /// keyword does; ties by kind (apps, games, settings, folders, files) and name. At most max; an empty query matches nothing. A Command
    /// item (a file the query's command resolved to, "cmd.exe") comes before everything, and only when the query is exactly that
    /// command (ParseCommand's name: "cmd", "cmd.exe", "cmd /k dir"), never for a part of its name. A command with arguments goes
    /// last instead when something else matches the whole query ("control panel" is the Control Panel app, not control.exe).
    std::vector<int> Rank(const std::wstring& query, const std::vector<Item>& items, int max);

    /// A query read the way the Run box reads one: a program's name ("regedit", "services.msc", no path) and what follows it as its
    /// arguments. False when it can't be one: a path or wildcard character in the name, an extension that isn't a program's.
    struct Command { std::wstring Name, Arguments; };
    bool ParseCommand(const std::wstring& query, Command& command);
    /// The file names to look for, in order: the name itself when it has a program's extension, else the name with each of them
    /// (.msc, .exe, .com, .bat, .cmd, .cpl: the console first, so "services" is services.msc and not the system's services.exe).
    std::vector<std::wstring> CommandFiles(const std::wstring& name);
    /// The command's file: folder by folder in the order of dirs (CommandDirs: System32 first), each folder tried with every name of
    /// CommandFiles before the next folder, so a file in a later folder (a PATH folder the user can write to) never wins over one in
    /// System32, whatever its extension. isFile says whether a full path is a file. Empty when no folder has one.
    std::wstring FindCommand(const std::wstring& dirs, const std::wstring& name, const std::function<bool(const std::wstring&)>& isFile);
    /// A full path on a drive letter ("C:\..."): not relative, not a network (UNC) path.
    bool DrivePath(const std::wstring& path);
    /// The folders a command is looked for in, joined with ';': System32, the Windows folder, then PATH's entries that are full
    /// paths on a drive letter (never a relative or empty entry, which would mean the current folder, nor a network path, nor a
    /// mapped network drive: remote(letter) says whether a drive letter is one).
    std::wstring CommandDirs(const std::wstring& system, const std::wstring& windows, const std::wstring& path, const std::function<bool(wchar_t)>& remote);

    /// A game of KOS Engine's library cache (%ProgramData%\TheKOS\Governor\games.json, KosGovernor.Core's GameLibraryFile). KOS Start
    /// never reads a launcher's own files: only this cache, as untrusted text (any field may be anything).
    struct Game { std::wstring Id, Name, Launcher, Folder, Exe, Cover, Icon, LaunchData; };
    constexpr size_t MaxGamesBytes = 16 << 20, MaxGames = 2000, MaxGamesDepth = 8;
    /// The games of games.json: version 1, at most MaxGames, each once by id (ignoring case), with an id, a name and a launcher as
    /// strings within their length caps (a game that hasn't them is skipped; an optional field of another type or too long is empty).
    /// Anything else (not JSON, too big, nested deeper than MaxGamesDepth, another version): no games, never an error.
    std::vector<Game> ParseGames(const std::wstring& json);
    /// GameLaunch's GameLaunch.For (governor\src\KosGovernor.Core\Games\GameLaunch.cs) with the same id patterns and checks: a URI
    /// opened as the user (Steam, Epic, EA, Ubisoft), or a program and its arguments (Riot's client, a GOG game's program, a program
    /// the user added). isFile says whether a full local path is a file. Riot's client and a GOG program must also be AdminOwned (named
    /// by files any account can write: another account's program is never started). False: Play isn't offered.
    struct GameStart { bool Uri = false; std::wstring Program, Arguments; };
    bool GameLaunch(const Game& game, GameStart& start, const std::function<bool(const std::wstring&)>& isFile);
    /// AdminFolder.OwnerProblem's rule: the file's owner is SYSTEM, the Administrators group or TrustedInstaller. False when it can't be read.
    bool AdminOwned(const std::wstring& path);
    /// KosGovernor's SteamLibrary.LocalFolder: a full path on a drive letter, trimmed, '\' only, no "..", no second ':', no control or
    /// path-invalid character, at most 260, without a trailing '\'. Empty when it isn't one.
    std::wstring LocalPath(const std::wstring& path);
    /// GameLibrary.InFolder: path is inside folder (a whole folder name, ignoring case).
    bool InFolder(const std::wstring& path, const std::wstring& folder);

    /// The Windows key (from raw input) and Ctrl+Esc (from KosStart.exe's low-level keyboard hook). The Windows key is never swallowed: when Win
    /// goes down and the menu is there, the hook has a mask key (a code no keyboard sends) sent right after, so Windows sees a shortcut
    /// and won't open its own Start menu on the up; the real up always goes on. A Win up with nothing pressed in between, after a mask
    /// that was sent, asks the menu to open (it must claim the press in time, or Windows' Start menu is opened instead when it is in place: ClaimStep). Ctrl+Esc (Ctrl
    /// really held, no Shift, Alt or Win) with the menu there asks it to open too, and its Esc down, repeats and up are swallowed
    /// (Windows can't be masked there). Injected keys change nothing. A taken Esc whose up never came is ended by the next Esc without
    /// Ctrl; another Ctrl+Esc before that counts as its repeat (swallowed, nothing opens): KosStart.exe resets the state when the menu
    /// closes, which is when such an up goes missing (the menu was in front).
    struct WinKeys { bool Down = false, Other = false, Esc = false; };
    enum class KeyAction { Pass = 0, SendMask = 1, Open = 2, OpenSwallow = 3, Swallow = 4 };
    /// vk 0 is a mouse button going down. menuThere: the menu's window exists and answers; maskSent: the last mask went out. held: the
    /// modifiers really down at an Esc down (1 Ctrl, 2 Shift, 4 Alt; read from the system, never tracked from the hook's events,
    /// which can miss an up).
    KeyAction WinKeyStep(WinKeys& state, unsigned vk, bool down, bool injected, bool menuThere, bool maskSent, unsigned held = 0);
    /// KOS Start's own injected keys (the mask key, the Win tap for Windows' menu) carry this tag in dwExtraInfo and are the only ones
    /// it lets through: keys injected by anything else (remote control such as TeamViewer, on-screen keyboards) are a press like a
    /// physical one.
    constexpr unsigned long long OwnInput = 0x4B4F5353; // "KOSS"
    /// Whether a key is one of KOS Start's own: injected (LLKHF_INJECTED in the hook, no device in raw input) and tagged.
    inline bool OwnKey(bool injected, unsigned long long extraInfo) { return injected && extraInfo == OwnInput; }

    /// The watchdog for a dropped hook: the hook notes when it was last called (HookSaw, any key); Windows posts a key's raw input after
    /// it called the hook for it (and a hook call is handled before any posted message), so a raw key with no hook call in the 500 ms
    /// before it (RawMissed) is one the hook never saw. A miss counts as a call: the next one is reported 500 ms later at the earliest.
    struct HookWatch { unsigned long long Seen = 0; };
    /// A Windows key press or Start click handed to the menu (the claim: 0 idle, 1 pending, 2 taken, 3 abandoned, as KosStart.exe's Claim).
    /// A new press while one is still pending is dropped (Wait): a busy menu opens once, not open/close/open. At the claim timer a pending
    /// press is given to Windows' Start menu (Abandon) only when it is there; with Windows' menu turned off (KOS Start renames it away) it
    /// stays pending and the menu takes it late (Wait). Otherwise Post (a new press) or nothing to do (Wait).
    enum class ClaimNext { Post, Wait, Abandon };
    ClaimNext ClaimStep(bool timer, int claim, bool windowsStart);
    void HookSaw(HookWatch& watch, unsigned long long now);
    bool RawMissed(HookWatch& watch, unsigned long long now);

    /// Where the menu goes, its top-left in pixels: by the taskbar's edge (0 left, 1 top, 2 right, 3 bottom: ABE_*) inside the work area,
    /// gap away from the taskbar and the screen's edge; along a top or bottom taskbar at the left, or centered when the taskbar centers
    /// its icons; along a left or right one at the top. A menu taller than the room starts at the top.
    struct Spot { int X, Y; };
    Spot MenuSpot(unsigned edge, int left, int top, int right, int bottom, int width, int height, bool centered, int gap);

    /// The KOS state line from kos-state.json (KOS Toolbox writes it after a KOS state check) for the Windows build now ("26300.9457").
    enum class KosLine { NotChecked = 0, AsSet = 1, WindowsChanged = 2, Changed = 3 };
    KosLine KosStateLine(const std::wstring& json, const std::wstring& build, int& changed);

    /// Keyboard focus between the menu's clickable parts: from part `from`, the nearest part lying past its edge in direction dir (0
    /// left, 1 up, 2 right, 3 down), by the centers' distance along that way plus twice the gap across (0 when the ranges overlap) plus
    /// a tenth of the centers' distance across. From nowhere (-1): part 0.
    /// Nothing in that direction: from itself. No parts: -1.
    struct Box { float Left, Top, Right, Bottom; };
    int NextFocus(const std::vector<Box>& parts, int from, int dir);

    /// The right-click menu's top, in the menu's own coordinates: at the point when it fits inside the menu below it (8 from the
    /// menu's bottom). Otherwise it reaches past the menu's edge, on the side away from the taskbar: above the point when the menu
    /// stands on a bottom taskbar (MenuSpot puts it at the work area's bottom), below it for every other edge (the menu is at the top).
    float PopupTop(float pointY, float height, float menuHeight, bool bottomTaskbar);
    /// The row the keyboard focus goes to from row `from` (-1: none), one step up (-1) or down (1), round the ends, past the rows that
    /// can't be chosen; `from` when no row can.
    int PopupNext(const std::vector<bool>& disabled, int from, int step);

    // ---------- pinning (the menu's own right-click menu and the taskbar apps' one) ----------
    constexpr size_t MaxPins = 24;
    /// The app's pin in the config (-1: not pinned): a pin is its id or, for an app, its name (the default pins are names), ignoring
    /// case. A game ("game:<id>") matches by its id only: a game named like a pinned app never unpins the app.
    int PinIndex(const Config& config, const std::wstring& id, const std::wstring& name);
    /// "Pin to Start" / "Unpin from Start": unpins a pinned app, else pins it by its id at the end; Full (nothing changed) at MaxPins.
    enum class PinChange { Pinned = 0, Unpinned = 1, Full = 2 };
    PinChange TogglePin(Config& config, const std::wstring& id, const std::wstring& name);
    /// The row a menu shows for an app: Unpin when pinned; else Pin, Full (greyed) at MaxPins, or None when KOS Start doesn't know
    /// the app (known: it is in the Apps list, so a pin of it would show).
    enum class PinRow { None = 0, Pin = 1, Unpin = 2, Full = 3 };
    PinRow PinFor(const Config& config, const std::wstring& id, const std::wstring& name, bool known);

    // ---------- the taskbar apps' right-click menu ----------
    /// What the menu needs of a top-level window. AppId: the shell's own id of the window, the one the taskbar groups its buttons by
    /// (KosStart.exe asks the shell for it; the clicked button carries the same id).
    struct BarWindow { std::wstring AppId; bool Visible = false, Tool = false, AppWindow = false, Owned = false, Cloaked = false; };
    /// A window the taskbar shows a button for: visible and not cloaked (another desktop's, a suspended app's), and either marked as
    /// an app window or neither a tool window nor owned by another window.
    bool OnTaskbar(const BarWindow& window);
    /// The clicked app's windows (indexes): on the taskbar, with exactly that id (ignoring case). An empty id is no app's.
    std::vector<int> AppWindows(const std::wstring& appId, const std::vector<BarWindow>& windows);
    /// "End task": why a process isn't ended, with KOS Governor's own refusals (ProcessControl): never a process Windows marks as
    /// critical, never one whose pid now belongs to another process, and never Explorer or a KOS program.
    enum class EndRefusal { None = 0, Denied = 1, Gone = 2, Critical = 3, Explorer = 4, Kos = 5 };
    /// opened: Windows let KOS Start open it to end it (it doesn't for an app running as administrator when KOS Start isn't).
    /// created: its start time when the menu listed it; createdNow: now (0: it can't be read). image: its program's full path (empty:
    /// unreadable, refused as Denied). windows: the Windows folder; kos: the folder KOS is installed in.
    EndRefusal EndCheck(bool opened, unsigned long long created, unsigned long long createdNow, bool critical, const std::wstring& image, const std::wstring& windows, const std::wstring& kos);
    /// The menu's rows, top to bottom. One window is "Close window", several "Close all windows (N)"; none is a line saying so (it
    /// can't be chosen). With windows, "End task" when a process of theirs may be ended (processes: EndCheck of each); when none may
    /// and Windows refused one, a line saying it runs as administrator (it can't be chosen); nothing for Explorer, KOS or critical ones.
    /// Last, "Pin to Start" or "Unpin from Start" as PinFor says (Pin greyed when the pins are full; no row for an app KOS Start
    /// can't show).
    enum class BarRow { NoWindows = 0, Close = 1, CloseAll = 2, EndTask = 3, EndDenied = 4, Pin = 5, Unpin = 6, PinFull = 7 };
    std::vector<BarRow> BarRows(size_t windows, const std::vector<EndRefusal>& processes, PinRow pin);
    /// Where the menu goes (its top-left, pixels): centered on the button and gap above it; below it when there is no room above
    /// (a taskbar at the top); kept gap inside the monitor's left and right.
    Spot BarSpot(int centerX, int top, int bottom, int width, int height, int left, int monitorTop, int right, int gap);

    // ---------- the app's jump list (Windows' files for it, read only) ----------
    // %APPDATA%\Microsoft\Windows\Recent\AutomaticDestinations\<hash>.automaticDestinations-ms holds what Windows recorded for the app
    // (its DestList stream: the pinned and recent items), CustomDestinations\<hash>.customDestinations-ms what the app registered
    // itself (its tasks and categories, as shell links). Any app writes them: every size is checked against the data before it is
    // read, counts and lengths are capped, and anything that doesn't add up gives nothing (that part of the menu is left out).
    /// The files' name: the shell's 64-bit CRC (reflected, polynomial 0x92C64265D32139A4, starting at all ones, no final xor) of the
    /// app's id in upper case as UTF-16; the id is the one the taskbar groups the app by (checked on this PC against real files).
    unsigned long long JumpListHash(const std::wstring& appId);
    constexpr size_t JumpMaxEntries = 200, JumpMaxPath = 1024, JumpMaxText = 260, JumpMaxCategories = 20, JumpMaxLinks = 100;
    /// An item Windows recorded (DestList). Pin: its place among the pinned ones, -1 when it isn't pinned. Time: when it was last
    /// used (FILETIME); Uses: how many times.
    struct JumpEntry { std::wstring Path; int Pin = -1; unsigned long long Time = 0; unsigned Uses = 0; };
    /// The DestList stream of an automaticDestinations-ms file (an OLE compound file); empty when it isn't one or doesn't add up.
    std::vector<JumpEntry> ParseAutomaticDestinations(const unsigned char* data, size_t size);
    /// A shell link the app registered: where it is in the file (KosStart.exe loads those bytes as a link to run it, as Windows
    /// does), its title (the link's own title, else its name), target, arguments and icon. Separator: a line between tasks.
    struct JumpLink { size_t Offset = 0, Size = 0; std::wstring Title, Target, Arguments, Icon; int IconIndex = 0; bool Separator = false; };
    /// A category of a customDestinations-ms file. Kind: 0 the app's own (Name), 1 one of Windows' (Known: 1 frequent, 2 recent),
    /// 2 the app's tasks.
    struct JumpCategory { int Kind = 0; std::wstring Name; int Known = 0; std::vector<JumpLink> Links; };
    /// The categories up to the first one that doesn't add up (it and what follows are left out).
    std::vector<JumpCategory> ParseCustomDestinations(const unsigned char* data, size_t size);
    /// What the menu shows of them, top to bottom: the pinned items (in their order), the app's own categories, Windows' recent (or
    /// frequent, when the app asked for that; Explorer's is frequent) items that aren't pinned, then the tasks. max: how many items
    /// a list shows (Windows' own setting); empty categories are left out.
    struct JumpMenu { std::vector<JumpEntry> Pinned, Listed; bool Frequent = false; std::vector<JumpCategory> Custom; std::vector<JumpLink> Tasks; };
    JumpMenu JumpListMenu(const std::vector<JumpEntry>& entries, const std::vector<JumpCategory>& categories, size_t max, bool explorer);

    /// A jump list title or category name that names a resource ("@file,-id", read by SHLoadIndirectString) may be read: a package's
    /// ("@{...}"), a bare file name, or a file on a local fixed drive, checked as Windows reads the name (variables expanded, '/' as
    /// '\'). Never a network path or a mapped drive: that server would be reached each time the menu opens.
    bool ResourceTitleAllowed(const std::wstring& text);

    /// A 32-bit BGRA bitmap from the shell's image factory holds straight alpha when any color byte is above its pixel's alpha
    /// (impossible when premultiplied). An app icon usually comes so; read as premultiplied, its soft edges light up (a light fringe).
    bool StraightAlpha(const unsigned char* bgra, size_t pixels);

    /// The search box's edits. It has no caret position, only "the whole query selected" (Ctrl+A, never with an empty query): a
    /// typed character replaces it, Backspace / Ctrl+Backspace / Delete clear it, Other (arrows) drops it. A control character
    /// (WM_CHAR after a key already handled) changes nothing. At most 100 characters. Returns true when the query changed.
    enum class SearchKey { Char, SelectAll, Back, WordBack, Delete, Other };
    bool SearchEdit(std::wstring& query, bool& all, SearchKey key, wchar_t ch = 0);

    /// The rest of the menu, under the lists, top to bottom as Windows' own: the app's name (a new window), "Run as administrator",
    /// pin to KOS Start, pin to the taskbar, then close and end task (BarRows' part, only when the app has windows).
    /// open: KOS Start knows how to start the app. admin: it is a program file (not a packaged app, not KOS). taskbar: 0 no row
    /// (Explorer didn't say), 1 pin, 2 unpin.
    enum class BarHead { AppName = 8, RunAdmin = 9, TaskbarPin = 10, TaskbarUnpin = 11 };
    /// "Run as administrator" is offered for a program file only: never a packaged app (its id has a '!'), never a program of the
    /// KOS folder; exe: the app's program (empty: unknown, no row).
    bool RunAsAdminFor(const std::wstring& appId, const std::wstring& exe, const std::wstring& kos);
    std::vector<int> BarMenuRows(bool open, bool admin, PinRow pin, int taskbar, size_t windows, const std::vector<EndRefusal>& processes);
}

extern "C"
{
    /// Tests: WinKeyStep over count events (vk | down 0x10000 | injected 0x20000 | menu there 0x40000 | mask sent 0x80000 | held << 20);
    /// writes the actions.
    __declspec(dllexport) int KosStartWinKeys(const int* events, int count, int* actions);
    /// Tests: OwnKey (1 own, 0 not).
    __declspec(dllexport) int KosStartOwnKey(int injected, unsigned long long extraInfo);
    /// Tests: KosStateLine; changed receives the count for Changed.
    __declspec(dllexport) int KosStartKosState(const wchar_t* json, const wchar_t* build, int* changed);
    /// Tests: the normalized config (WriteConfig of ParseConfig) of json; returns its length, or -1 when out is too small.
    __declspec(dllexport) int KosStartNormalizeConfig(const wchar_t* json, wchar_t* out, int outLength);
    /// Tests: the config after AddFolder(folder) when index is -1, else RemoveFolder(index); returns the length, -1 when out is too
    /// small, -2 when the change was refused (out still has the config).
    __declspec(dllexport) int KosStartEditFolders(const wchar_t* json, const wchar_t* folder, int index, wchar_t* out, int outLength);
    /// Tests: Rank over count items; writes up to max indexes into out and returns how many.
    __declspec(dllexport) int KosStartRank(const wchar_t* query, const wchar_t* const* names, const wchar_t* const* keys, const int* kinds, int count, int* out, int max);
    /// Tests: the watchdog over count events (the time in ms << 1 | 1 for raw input, 0 for the hook); writes 1 for each raw event the hook missed.
    /// Tests: ClaimStep; returns 0 Post, 1 Wait, 2 Abandon.
    __declspec(dllexport) int KosStartClaimStep(int timer, int claim, int windowsStart);
    __declspec(dllexport) int KosStartHookWatch(const int* events, int count, int* missed);
    /// Tests: MenuSpot; writes x and y.
    __declspec(dllexport) void KosStartMenuSpot(unsigned edge, int left, int top, int right, int bottom, int width, int height, int centered, int gap, int* x, int* y);
    /// Tests: NextFocus over count boxes (left, top, right, bottom each).
    __declspec(dllexport) int KosStartNextFocus(const float* boxes, int count, int from, int dir);
    /// Tests: PopupTop, and PopupNext over count rows (1: can't be chosen).
    __declspec(dllexport) float KosStartPopupTop(float pointY, float height, float menuHeight, int bottomTaskbar);
    __declspec(dllexport) int KosStartPopupNext(const int* disabled, int count, int from, int step);
    /// Tests: AppWindows over count windows (flags: 1 visible, 2 tool window, 4 app window, 8 owned, 16 cloaked); writes the indexes
    /// and returns how many.
    __declspec(dllexport) int KosStartBarWindows(const wchar_t* appId, const wchar_t* const* ids, const int* flags, int count, int* out);
    /// Tests: BarRows with count processes (each an EndRefusal) and a PinRow; writes the rows (at most 8) and returns how many.
    __declspec(dllexport) int KosStartBarRows(int windows, const int* processes, int count, int pin, int* out);
    /// Tests: PinFor for the config's JSON (the PinRow), then TogglePin: out gets the config after it; change gets the PinChange.
    /// Returns the PinRow, -1 when out is too small.
    __declspec(dllexport) int KosStartTogglePin(const wchar_t* json, const wchar_t* id, const wchar_t* name, int known, int* change, wchar_t* out, int outLength);
    /// Tests: EndCheck; returns the EndRefusal.
    __declspec(dllexport) int KosStartEndCheck(int opened, unsigned long long created, unsigned long long createdNow, int critical, const wchar_t* image, const wchar_t* windows, const wchar_t* kos);
    /// Tests: BarSpot; writes x and y.
    __declspec(dllexport) void KosStartBarSpot(int centerX, int top, int bottom, int width, int height, int left, int monitorTop, int right, int gap, int* x, int* y);
    /// Tests: BarMenuRows (count processes, each an EndRefusal); writes the rows (at most 16) and returns how many.
    __declspec(dllexport) int KosStartBarMenuRows(int open, int admin, int pin, int taskbar, int windows, const int* processes, int count, int* out);
    /// Tests: RunAsAdminFor (1 offered).
    __declspec(dllexport) int KosStartRunAsAdmin(const wchar_t* appId, const wchar_t* exe, const wchar_t* kos);
    /// Tests: JumpListHash.
    __declspec(dllexport) unsigned long long KosStartJumpHash(const wchar_t* appId);
    /// Tests: TaskbarIdPath (TaskbarPin.h).
    __declspec(dllexport) int KosStartTaskbarIdPath(const wchar_t* appId);
    /// Tests: ResourceTitleAllowed (1 allowed).
    __declspec(dllexport) int KosStartResourceTitle(const wchar_t* text);
    /// Tests: StraightAlpha (1 straight).
    __declspec(dllexport) int KosStartStraightAlpha(const unsigned char* bgra, int pixels);
    /// Tests: SearchEdit on query (a buffer of length characters, edited in place) and *all; key is SearchKey's number.
    __declspec(dllexport) int KosStartSearchEdit(wchar_t* query, int length, int* all, int key, wchar_t ch);
    /// Tests: ParseAutomaticDestinations as "pin\ttime\tuses\tpath" lines; returns how many, -2 when out is too small.
    __declspec(dllexport) int KosStartParseAutomatic(const unsigned char* data, int size, wchar_t* out, int outLength);
    /// Tests: ParseCustomDestinations as "C\tkind\tname\tknown" lines, each followed by its links' "L\toffset\tsize\ttitle\ttarget\targuments\ticon\
    /// index\tseparator" lines; returns how many categories, -2 when out is too small.
    __declspec(dllexport) int KosStartParseCustom(const unsigned char* data, int size, wchar_t* out, int outLength);
    /// Tests: JumpListMenu of both files: "F" or "R" (frequent or recent), then "P\tpath" pinned, "C\tname" and its "I\ttitle" items,
    /// "L\tpath" listed, "T\ttitle" tasks ("S\t" a separator); returns the pinned, listed and task count, -2 when out is too small.
    __declspec(dllexport) int KosStartJumpMenu(const unsigned char* automatic, int automaticSize, const unsigned char* custom, int customSize, int max, int explorer, wchar_t* out, int outLength);
    /// Tests: the PanelLook of a config's JSON.
    __declspec(dllexport) int KosStartPanelLook(const wchar_t* config);
    /// Tests: how many of a monitor's refreshes in a second are frames, for a config's JSON.
    __declspec(dllexport) int KosStartFrames(const wchar_t* config, double hertz);
    /// Tests: AnimationsOn for a config's JSON and KOS Toolbox's settings JSON.
    /// Tests: 1 when this config draws with the processor.
    __declspec(dllexport) int KosStartCpuDrawing(const wchar_t* config);
    __declspec(dllexport) int KosStartAnimations(const wchar_t* config, const wchar_t* toolboxSettings);
    /// Tests: ParseCommand and CommandFiles as "name\narguments\nfile|file|..."; returns the length, -1 when the query isn't a
    /// command, -2 when out is too small.
    __declspec(dllexport) int KosStartCommand(const wchar_t* query, wchar_t* out, int outLength);
    /// Tests: CommandDirs with remoteDrives the letters that count as network drives ("Z" ...); returns the length, -2 when out is too small.
    /// Tests: FindCommand with the files given as "path|path|..."; returns the length, -2 when out is too small.
    __declspec(dllexport) int KosStartFindCommand(const wchar_t* dirs, const wchar_t* name, const wchar_t* files, wchar_t* out, int outLength);
    __declspec(dllexport) int KosStartCommandDirs(const wchar_t* system, const wchar_t* windows, const wchar_t* path, const wchar_t* remoteDrives, wchar_t* out, int outLength);
    /// Tests: ParseGames as one line per game, "id\tname\tlauncher\tfolder\texe\tcover\ticon\tlaunchData"; returns the count, -2 when
    /// out is too small.
    __declspec(dllexport) int KosStartParseGames(const wchar_t* json, wchar_t* out, int outLength);
    /// Tests: GameLaunch for the game id of games.json, with the files given as "path|path|..." existing: "uri\n<uri>" or
    /// "run\n<program>\n<arguments>"; returns the length, -1 when there is no launch (or no such game), -2 when out is too small.
    __declspec(dllexport) int KosStartGameLaunch(const wchar_t* json, const wchar_t* id, const wchar_t* files, wchar_t* out, int outLength);
}
