#pragma once
// KOS couch mode without a window: what is in focus and what each button does (the approved preview's script, ported), the hints at
// the foot, the grid's numbers, the lines exchanged with the engine and the favorites (KOS Start's game pins). KosCouch.exe links it;
// KosCouchCore.dll (build.cmd) exports CouchTest.cpp's functions over it for the xUnit tests.
#include <string>
#include <vector>

namespace KosCouch
{
    /// Viewer: one capture over the whole screen, opened from the Captures tab (a screenshot shown, a clip played).
    enum class Screen { Games, Detail, Controls, Captures, Viewer };
    enum class Zone { Hero, Filters, Grid };
    enum class Button { Up, Down, Left, Right, A, B, X, Y, LB, RB, Logo };
    /// Display: where the picture is shown was switched, and goes back by itself unless it is kept (State::Seconds counts down).
    /// TvSetup: TV mode's choices (the TV, its sound output, HDR). Alerts: the list of couch mode's notices (Alert).
    /// Pads: the controllers' card (the light bar, the test, Steam's overlay). PadTest: the
    /// controller test (the engine sends what the controller in use reads; its buttons do nothing else meanwhile).
    /// SteamOverlay (phase 26f): the question before Steam is closed to switch its overlay.
    enum class Notice { None, GameBar, Stuck, Display, TvSetup, Alerts, Pads, PadTest, SteamOverlay };
    /// Steam's in-game overlay as the card shows it (State::Overlay): 1 on, 0 off, or why KOS can't say.
    constexpr int OverlayClosed = -1, OverlayUnknown = -2, OverlayBusy = -3;
    /// Whose button icons are drawn: a PlayStation controller's (Cross, Circle, Square, Triangle, L1, R1, PS), or Xbox's for any other.
    enum class Pad { Xbox, PlayStation };
    /// The controls, block by block as the tab draws them (the tiles from Sleep on). The four directions go from one to the one
    /// drawn beside it (CouchCore.cpp's Beside). Sounds and OpenSound are the Sound block's fourth and fifth rows: last here, so
    /// the others keep their numbers. Phase 26d's extras, last again: Tv (TV mode on or off) and TvSetup (its choices) are the
    /// Display block's third and fourth rows, Alerts (the notices' list) the Game block's third, Pads (the controllers) its fourth.
    enum class Control { Volume, Mute, Output, Gamemode, Profile, Where, Hdr, Sleep, Restart, Shutdown, Lock, Desktop, Sounds, OpenSound, Tv, TvSetup, Alerts, Pads };
    constexpr int ControlCount = 18;
    /// The light bar option's colours, in the engine's order (CouchLight.Colors), as 0xRRGGBB: the app says a colour by its place.
    constexpr unsigned LightColors[] = { 0x0040FF, 0xFF0000, 0x00FF00, 0xFFC000, 0xFF00C0, 0x00FFFF, 0xFF6000, 0xFFFFFF };
    constexpr int LightColorCount = 8;
    /// The light bar option's modes, by the engine's numbers (LightMode): 0 the controller's own, 1 one colour, 2 by the battery, 3 by
    /// game, 4 off. LightOrder is the order they are shown and stepped through in: off second.
    constexpr int LightModeCount = 5, LightOneColor = 1;
    constexpr int LightOrder[LightModeCount] = { 0, 4, 1, 2, 3 };
    /// The controller test, as the engine says it: the sticks (thousandths, -1000 to 1000, up and right positive), the triggers (0 to
    /// 1000), the buttons down now (the toolbox's test's bits) and every one seen down since it opened. Rest, once measured: each
    /// stick's place at rest (x, y), how far it wandered and the dead zone suggested, the left stick's four then the right's.
    struct PadTest { int Lx = 0, Ly = 0, Rx = 0, Ry = 0, L2 = 0, R2 = 0; unsigned Buttons = 0, Seen = 0; bool Live = false, Rested = false; int Rest[8]{}; };
    /// A notice of couch mode (phase 26d), as the engine says it: a controller's battery is low, a game ended with an error, a Steam
    /// download finished. Kept in the Controls tab's list, the newest first (at most MaxAlerts).
    enum class AlertKind { Battery, Crash, Download };
    struct Alert { AlertKind Kind; std::wstring Name; int Value = -1; };
    constexpr size_t MaxAlerts = 20;
    /// A menu sound (phase 26d): what a press, or a line from the engine, asks to be heard. Move: the focus moved, or a taken value
    /// changed. Select: A (or X, Y) did something. Back: B did. Tab: another tab. Deny: the button did nothing here. Notice: a
    /// notice opened. Open and Close: couch mode came to the front, or leaves it. OpenDeep: the other opening sound, which the
    /// user can choose instead of Open.
    enum class Cue { None, Move, Select, Back, Tab, Deny, Notice, Open, Close, OpenDeep };
    constexpr int CueCount = 10;

    /// A game as the engine lists it: last played (Unix seconds, 0 never) and the minutes played are already worked out there.
    struct Game { std::wstring Id, Name, Launcher, Cover, Exe, Icon, Profile; long long LastPlayed = 0; int Minutes = 0; };
    struct Output { std::wstring Id, Name; };
    /// A clip of the replay or a screenshot as the engine lists it: its file, and a clip's length in seconds (-1 when it isn't known).
    struct Capture { std::wstring Path; bool Clip = false; int Seconds = -1; };
    constexpr size_t MaxGames = 2000, MaxCaptures = 200, MaxLine = 4096;
    /// A session of the game whose page is open, as the engine says it (phase 26d): when it began (Unix seconds), its minutes, and
    /// what was measured, -1 when it wasn't: the average FPS, the 1 % low, the CPU's and the GPU's highest temperature.
    struct Session { long long Start = 0; int Minutes = 0, Fps = -1, Low = -1, Cpu = -1, Gpu = -1; };
    /// The game's page beyond its buttons: its newest sessions and its own settings (the ones the toolbox's Games page keeps). Fps:
    /// 0 none of its own; Gpu: a place in Gpus, -1 none of its own; Hdr: -1 none of its own, 0 off, 1 on; Vibrance: -1 none of its
    /// own, else 0 to 100. Grey: what can't be changed and why, as bits (GreyNoProgram and the rest).
    struct Sheet
    {
        std::wstring Id;
        std::vector<Session> Sessions;
        int Grey = 0, Fps = 0, Gpu = -1, Hdr = -1, Vibrance = -1, Light = -1; // Light: a place in LightColors, -1 none of its own
        std::vector<std::wstring> Gpus;
    };
    constexpr int GreyNoProgram = 1, GreyFpsHeld = 2, GreyNoGpu = 4, GreyNoHdr = 8, GreyNoVibrance = 16, GreyNoLight = 32;
    constexpr size_t MaxSessions = 20, MaxGpus = 16;
    /// The page's focus (State::Di): its three buttons, then its rows: the five settings (FPS limit, GPU profile, HDR, vibrance,
    /// the light bar's colour), the game's captures, and its sessions from SheetSessions on. AllSessions: the captures of any of
    /// the game's sessions.
    constexpr int SheetFps = 3, SheetSettings = 5, SheetCaptures = SheetFps + SheetSettings, SheetSessions = SheetCaptures + 1, AllSessions = 99;
    /// A row's height on the page, and how far the page is pushed up beyond a row for each session below the first.
    constexpr float SheetRow = 56, SheetPush = 90;
    /// The filter that shows the favorites (a launcher's name shows that store, an empty one every game).
    constexpr const wchar_t* FavoritesFilter = L"*";
    /// The filter that shows the hidden games (phase 26d): listed only while a game is hidden, and the only place they show.
    constexpr const wchar_t* HiddenFilter = L"#";

    /// The name search (phase 26d): the filter row's last chip opens it, and the grid shows the games whose names hold its text. It
    /// takes the keyboard, a paste (Ctrl+V) and what a paired phone types; MaxQuery UTF-16 units, as the engine takes from a phone.
    constexpr const wchar_t* SearchFilter = L"?";
    constexpr size_t MaxQuery = 200;

    /// The keyboard on the screen (the search opened with the controller): four rows of ten keys and a row of four below them (the
    /// other order, space, erase, done). The two orders have the same keys, the letters as QWERTY or as ABC.
    constexpr const wchar_t* KeyRows[2][4] = { { L"1234567890", L"qwertyuiop", L"asdfghjkl-", L"zxcvbnm'.:" }, { L"1234567890", L"abcdefghij", L"klmnopqrst", L"uvwxyz-'.:" } };
    constexpr int CharKeys = 40, KeyOrder = 40, KeySpace = 41, KeyErase = 42, KeyDone = 43, KeyCount = 44, FirstLetter = 10;
    /// The columns the last row's keys cover: each from its number to the next.
    constexpr int ActionColumns[] = { 0, 2, 6, 8, 10 };

    struct State
    {
        Screen On = Screen::Games;
        Zone In = Zone::Grid;
        /// The focus inside each part: the grid's game, the filter, the hero's button, the page's button, the control, the notice's
        /// button, the capture.
        int Gi = 0, Fi = 0, Hi = 0, Di = 0, Ci = 0, Ni = 0, Ki = 0;
        /// The control in focus is taken (A on a value, Steps): left and right change it until A, B or a move lets it go. Until
        /// then the four directions only move.
        bool Held = false;
        std::wstring Filter;
        /// The search field is open (Typing), and its text: the grid keeps to it until B or another filter clears it.
        bool Typing = false;
        std::wstring Query;
        /// The keyboard on the screen is up (Keys), with the focus on Key, its letters as ABC (the window keeps that choice). A key
        /// of a real keyboard puts it away: that one types by itself.
        bool Keys = false, Abc = false;
        int Key = 0;
        /// The id of the game whose page is open.
        std::wstring Detail;
        Notice Note = Notice::None;
        /// The grid's columns on this screen (Columns).
        int Cols = 8;
        /// The engine's order: last played first. Incoming: a list still arriving.
        std::vector<Game> Games, Incoming;
        std::vector<std::wstring> Favorites;
        /// The games hidden from the grid (their ids), kept in KOS Start's config beside the pins.
        std::vector<std::wstring> Hidden;
        /// The open page's sessions and settings (Page.Id says whose: until they arrive for the game in Detail, the page has its
        /// buttons alone), and a block still arriving.
        Sheet Page, PageIncoming;
        bool PageArriving = false;
        /// The captures shown are one game's (asked from its page): which session's (AllSessions: any), and B goes back to the page.
        bool FromPage = false;
        int PageSession = AllSessions;
        /// The clips and screenshots, the newest first (the engine's order), and how many fit a row on this screen (CaptureColumns).
        /// Arriving: a list still coming in.
        std::vector<Capture> Captures, Arriving;
        int CaptureCols = 4;
        /// The capture the viewer shows, by its file: a list that arrives meanwhile may move it (Clamp finds it again, and
        /// leaves the viewer when the file left the list). Clip: what the window says of the clip it plays there (the model
        /// plays nothing): the seconds played and its length (0 until it is known), paused, and that it can't be played here.
        std::wstring Viewing;
        struct Playback { int At = 0, Length = 0; bool Paused = false, Failed = false; } Clip;
        /// A game is open behind couch mode. Its id is empty when the library doesn't have it.
        bool Running = false;
        Game Now;
        long long Since = 0;
        int Volume = 0;
        bool Muted = false, Gamemode = false;
        std::vector<std::wstring> Profiles;
        int Profile = 0;
        std::vector<Output> Outputs;
        int Out = 0;
        /// The controller's battery: -1 unknown (or on a cable), 0 empty to 3 full.
        int Battery = -1;
        /// The battery of a controller that says a percentage instead (0 to 100); -1 when it doesn't.
        int Percent = -1;
        /// The controller in use (the last one a button was pressed on): its icons are the ones shown.
        Pad Icons = Pad::Xbox;
        /// The Display block, as the engine says it: where the picture is shown (0 this screen only, 1 each screen its own, 2 the
        /// same on all), the screens connected (with one there is nothing to choose) and this screen's HDR (-1 it has none, 0 off,
        /// 1 on). Seconds: what is left of a switch's count (the Display notice shows it).
        int Where = 0, Screens = 1, Hdr = -1, Seconds = 0;
        /// The menu's sounds are on (the Sounds switch; the window keeps the choice for the user), and the one the last press or
        /// line from the engine asked for. The model only names it: the window plays it, and nothing while Sounds is off.
        bool Sounds = true;
        Cue Sound = Cue::None;
        /// Couch mode opens with the other opening sound (the Opening sound choice; the window keeps it for the user too).
        bool OpenDeep = false;
        /// TV mode (phase 26d), as the engine says it: on, a TV chosen, opening in it. Its setup: the screens to choose from, and
        /// what is chosen there (the screen's place, -1 none; the output's place, -1 leave the sound as it is; HDR 0 off, 1 on, 2 as
        /// it is), with Ti its row in focus (0 the TV, 1 the sound, 2 HDR, 3 Save, 4 Cancel).
        /// TvThen: the setup was opened by TV mode's first press: once the engine says it is saved (done tv-saved), TV mode is asked for too.
        bool Tv = false, TvConfigured = false, TvAtStart = false, TvThen = false;
        std::vector<std::wstring> TvScreens;
        int TvScreen = -1, TvOutput = -1, TvHdr = 2, Ti = 0;
        std::vector<Alert> Alerts;
        /// The window is dark (idle long enough, in front: Idle). The first button, key or click only brings it back (Wake).
        bool Dim = false;
        /// The light bar option (phase 26d), as the engine says it: a mode (LightModeCount) and the one colour's place in LightColors.
        int Light = 0, LightColor = 0;
        /// The row in focus on the controllers' card (0 the light bar, 1 its colour, 2 the test, 3 Steam's overlay, 4 Close).
        int Pi = 0;
        /// Steam's in-game overlay: the window reads it as the card comes up (nothing from the engine).
        int Overlay = OverlayClosed;
        PadTest Test;
    };

    enum class Act { None, Play, Back, CloseGame, ForceClose, Volume, Mute, Output, Gamemode, Profile, Power, Exit, Favorite, GameBarClose, GameBarRemove,
        Captures, OpenCapture, Where, Hdr, DisplayKeep, DisplayBack, Sounds, OpenSound, ClipPlay, ClipSeek, Tv, TvScreens, TvSetup, Hide, Sheet, GameSet, GameCaptures,
        Light, PadTest, KeyLayout, SteamOverlay, SteamBusy };
    /// What a press asks for beyond the focus change. Text: the game's id (Play, Favorite), the output's id, the power action, the
    /// capture's file name (OpenCapture: the engine opens it in its own app). Value: the volume, 1 or 0 (Mute, Gamemode, Hdr,
    /// Sounds, OpenSound), the profile's index, where to show the picture (Where: 0 to 2), the seconds to go on or back (ClipSeek).
    /// Captures asks the engine for the list (the tab was opened). DisplayKeep and DisplayBack answer the Display notice: the
    /// picture stays where it was switched to, or goes back now. Sounds, OpenSound (the other opening sound was chosen, 1, or the
    /// default one, 0), ClipPlay (the viewer's clip plays or pauses) and ClipSeek are the app's own: the engine is asked nothing.
    /// Hide (the game's id): the app hides the game from the grid, or shows it again.
    /// Sheet (the game's id): its page opened, the engine is asked for its sessions and settings. GameSet: a setting of that game a
    /// step down or up (Value: the setting, 0 to 4, twice, plus 1 for up). GameCaptures: the captures of one of its sessions (Value:
    /// its place) or of all (AllSessions).
    /// Light: the light bar option (Value: the mode times 8, plus the colour's place). PadTest: the controller test opens (1) or was
    /// left from the keyboard (0). KeyLayout: the keyboard's letters as ABC (1) or QWERTY (0), for the window to keep.
    /// SteamOverlay: the app's own (the engine is asked nothing): Steam's overlay on (1) or off (0).
    /// SteamBusy: Play was pressed on a Steam game while that switch is under way: nothing starts, and the window says why.
    struct Action { Act What = Act::None; std::wstring Text; int Value = 0; };

    /// A text as the field keeps it: one line (no control character or line separator), at most MaxQuery units, a pair never cut.
    std::wstring CleanQuery(const std::wstring& text);
    /// The field is open and in sight: the window tells the engine, and only then is a phone's text taken.
    bool FieldOpen(const State& state);
    void SetQuery(State& state, const std::wstring& text);
    /// A character typed on a keyboard into the open field (8: the last one erased, a pair whole). False: the field isn't open.
    bool TypeChar(State& state, wchar_t c);
    /// The filters shown: every game, each store that has a game (in a fixed order), the favorites.
    std::vector<std::wstring> Filters(const State& state);
    /// The games the grid shows (indexes into Games) under the filter.
    std::vector<int> List(const State& state);
    bool IsFavorite(const State& state, const std::wstring& id);
    bool IsHidden(const State& state, const std::wstring& id);
    /// The game page's rows are there: its sessions and settings arrived for the game it shows.
    bool PageOn(const State& state);
    /// A setting of the page (0 the FPS limit, 1 the GPU profile, 2 HDR, 3 the vibrance, 4 the light bar's colour) can't be changed.
    bool SettingGrey(const State& state, int setting);
    /// A setting's value as the page shows it (why not, when it is grey), and a session's line: the day and time it began, how
    /// long it was, and what was measured.
    std::wstring SettingText(const State& state, int setting);
    std::wstring SessionText(const Session& session, int offsetMinutes);
    const Game* Find(const State& state, const std::wstring& id);
    /// "Continue": the game played last; none when nothing was ever played.
    const Game* Continue(const State& state);
    /// The big block at the top is there: a game is running, or there is one to continue.
    bool HeroOn(const State& state);
    /// Puts every index back inside what exists now (a list that shrank, a game that closed, a filter whose store emptied).
    void Clamp(State& state);
    /// One button press: moves the focus, changes the screen or a value, and returns what must be done outside the model.
    Action Press(State& state, Button button);
    /// A tab chosen directly (a click on it), in the top bar's order: 0 games, 1 controls, 2 captures.
    Action OpenTab(State& state, int tab);
    /// A control is a value that left and right change once it is taken: the volume, the opening sound (one of two), and the
    /// output, the profile or where the picture is shown while there is another to choose.
    bool Steps(const State& state, Control control);
    /// A click on a control: the focus goes there. A value changes at once, down on the left of its row and up on the right
    /// (the mouse takes nothing); any other control is pressed.
    Action ClickControl(State& state, int control, bool right);
    /// A menu sound as a WAV file in memory (what Windows' PlaySound takes): one channel, 16 bits, WaveRate samples a second. A
    /// few sines or a rush of noise that come in and die away, made here: no audio file is shipped or read. Empty for None and
    /// for a number that names no sound.
    constexpr int WaveRate = 44100;
    std::vector<unsigned char> WaveFile(Cue cue);
    /// The sound to play now: the one the state names, and none while the menu's sounds are off. The opening sound is the one
    /// chosen, as the choice stands when the sound is asked for: the window reads it after the line that opens couch mode.
    inline Cue Audible(const State& state) { return !state.Sounds ? Cue::None : state.Sound == Cue::Open && state.OpenDeep ? Cue::OpenDeep : state.Sound; }
    /// The window's two own settings, as the registry holds them (a DWORD each; not found: absent, or a value of another type).
    /// The menu's sounds are on unless the value is there and 0. The other opening sound is chosen only by a value that is there
    /// and 1: anything else is the default one.
    inline void Kept(State& state, bool soundsFound, unsigned long sounds, bool openingFound, unsigned long opening)
    {
        state.Sounds = !soundsFound || sounds != 0;
        state.OpenDeep = openingFound && opening == 1;
    }
    /// A capture's file name: what the engine is asked to open (never a path).
    std::wstring CaptureName(const Capture& capture);
    /// A clip's length as shown: "0:30", "12:05", "1:02:03"; empty when it isn't known.
    std::wstring ClipLength(int seconds);

    enum class Glyph { A, B, X, Y, Tabs, Logo, Gap };
    struct Hint { Glyph What; const wchar_t* Text; };
    /// The foot's hints for the focus now, left to right; Gap pushes what follows to the right edge.
    std::vector<Hint> Hints(const State& state);

    // The preview's measures, in its own units: a screen 1080 high (everything scales by the screen's height).
    constexpr float Margin = 72, CoverWidth = 198, CoverHeight = 297, ColumnGap = 26, RowPitch = 371, MainTop = 132, HeroHeight = 380,
        FilterHeight = 50, BlockGap = 30, FocusRow = 573;
    /// How many covers fit a row on a screen of this size: 8 on 1920x1080, more on a wider screen, fewer on a narrower one.
    int Columns(float width, float height);
    /// The grid's top before any scroll.
    float GridTop(const State& state);
    /// How far the page is pushed up: with the focus on the grid's second row or below, that row sits at FocusRow (the row before it
    /// stays whole above); 0 otherwise. The captures' grid the same way: the row in focus is the second one on the screen.
    float ScrollY(const State& state);
    /// The captures' grid: its top (under the line that says what the tab holds), a capture's height and the gap between two.
    constexpr float CaptureTop = MainTop + 28 + BlockGap, CaptureHeight = 236, CaptureGap = 26;
    /// How many captures fit a row: 4 on 1920x1080 and on 1280x800, more on a wider screen (none narrower than 370).
    int CaptureColumns(float width, float height);
    /// The viewer: a clip plays above this line, with its time and the hints under it. A screenshot takes the whole screen,
    /// the hints over its foot.
    constexpr float ViewBottom = 960;

    // ---------- what moves ----------
    /// The moves on the screen, each one toward the scene at rest: the page's push, the mark of what is in focus coming in (a cover
    /// grows with it), couch mode coming out of the dark as it opens, a page coming in (another tab, a game's page), the glow behind
    /// changing to another game's, a notice coming in, a toast coming in. MoveMs: how long each takes, in milliseconds.
    enum class Moved { Scroll, Focus, Open, Page, Tint, Note, Toast, Count };
    constexpr double MoveMs[] = { 220, 120, 180, 180, 300, 150, 150 };
    /// Play was pressed: the scene goes away in LeaveMs, and the window hides then. Couch mode opened behind another window: the
    /// scene waits in the dark for the window to come to the front, WaitMs at most. Never: a time no move began at.
    constexpr double LeaveMs = 160, WaitMs = 400, Never = -1e12;
    /// The game whose picture glows behind the tabs: the grid's game in focus, else the hero's, else the first; null with no game.
    /// And how strong that glow is: none on a game's page, which has the game's own picture.
    const Game* HeroGame(const State& state);
    const Game* Behind(const State& state);
    float Glow(const State& state);
    /// What of the state the moves follow: when one of these changes, its move begins. Focus: which thing has the focus, a number
    /// that differs between any two (a notice's button, with a notice open).
    struct Look
    {
        int Focus = -1;
        float Scroll = 0, Glow = 0;
        Screen On = Screen::Games;
        std::wstring Behind;
        Notice Note = Notice::None;
    };
    Look Seen(const State& state);
    /// When each move began, on one clock of milliseconds; where the page's push goes from and to; the glow the backdrop changes
    /// from (that game's id, and how strong it was); since when an opening waits (Opening) and when Play was pressed (Leave).
    struct Motion
    {
        double At[static_cast<int>(Moved::Count)]{};
        float ScrollFrom = 0, ScrollTo = 0, GlowFrom = 0;
        std::wstring BehindFrom;
        double Waits = Never, Left = Never;
        Look Was;
    };
    /// Everything at rest as this state shows it (couch mode opens, or hides): no move is under way.
    void Rest(Motion& motion, const State& state);
    /// After the state changed: the moves of what changed since the last call begin now. The page goes on from where it is. A
    /// notice that opens or closes moves no mark: its buttons come in with it, and what it covered kept its own.
    void Follow(Motion& motion, const State& state, double now, bool animate);
    /// A move that no change of the state begins (a toast shown) begins now.
    void Begin(Motion& motion, Moved move, double now);
    /// Couch mode opens behind another window: the scene waits in the dark until Fronted, or is shown whole after WaitMs.
    void Opening(Motion& motion, double now);
    /// The window came to the front: an opening that still waits comes out of the dark from now.
    void Fronted(Motion& motion, double now);
    /// Play was pressed: the scene goes away from now. Leaving: how far it has gone, 0 (all there, and always before Leave) to 1.
    void Leave(Motion& motion, double now);
    float Leaving(const Motion& motion, double now);
    /// How far a move is: 0 until it begins, 1 from its end on, and always 1 with the animations off. An opening that waits is at 0.
    float Progress(const Motion& motion, Moved move, double now, bool animate);
    /// How far the page is pushed up at this time (eased out), in the preview's units.
    float ScrollAt(const Motion& motion, double now, bool animate);
    /// A move is under way at this time: the window draws another frame. Never with the animations off, nor while the window
    /// isn't the one in front (behind a game it draws no frame of a move).
    bool Moving(const Motion& motion, double now, bool animate, bool front);

    /// What a line from the engine asks of the window (the state is already changed). Corner: a notice (phase 26d) shown in a corner
    /// for a while, taking no focus; Said: a toast whose text was made from the line (TV mode's "not put back").
    struct Step { bool Show = false, Hide = false, Quit = false, Changed = false; Action Do; const wchar_t* Toast = nullptr; std::wstring Corner, Said; };
    /// A notice's text, as the corner and the list show it.
    std::wstring AlertText(const Alert& alert);
    /// A colour of the light bar's, by its place in LightColors, as shown.
    const wchar_t* LightColorName(int color);
    /// The focus of the notice that is open: which of its rows or buttons.
    inline int State::* NoteRow(const State& state)
    {
        return state.Note == Notice::TvSetup ? &State::Ti : state.Note == Notice::Pads ? &State::Pi : &State::Ni;
    }
    /// When the window darkens after the last button, key or mouse (phase 26d), in milliseconds (0: never): the user's minutes (0:
    /// never), unless Windows turns the screen off sooner (windowsSeconds, the power plan's time; 0: never): then a little before
    /// that (30 s, or half of it when that is shorter), so the darkening always comes first.
    long long DimAfterMs(int minutes, long long windowsSeconds);
    /// Nothing was pressed for idleMs: the window goes dark after afterMs (0: never), and only in front (behind a game, never).
    /// True when it went dark now.
    bool Idle(State& state, long long idleMs, long long afterMs, bool front);
    /// Something was pressed: a dark window comes back. True when it was dark: that press does nothing else.
    bool Wake(State& state);
    /// One line from the engine, fields split by tabs: show, hide, quit, pad (a button), games-begin / game / games-end, running,
    /// gamemode, profiles, audio, outputs, battery (a level, or -1 and a percentage), controller (ps or xbox: whose icons),
    /// captures-begin / capture (c or s, a clip's seconds, the file) / captures-end, display (where, screens, HDR), note (a notice;
    /// "note display" with the seconds left of a switch's count, 0 when it is over), done (a result, shown as a toast), light (the
    /// light bar option), padtest / padrest / padtest-end (the controller test). An unknown or malformed line changes nothing.
    Step Feed(State& state, const std::wstring& line);
    /// The line that asks the engine for an action; empty for what the app does by itself (Exit, Favorite, GameBarRemove) and None.
    /// The window (KosCouch.cpp) sends five more: ready (its pipes are open), shown (it is on the screen: the engine then brings it
    /// to the front), left (the user left couch mode) and open (the Start menu's shortcut asked for it), those four with no value,
    /// and frames (how its moves were drawn: the frames, the milliseconds they spanned, the milliseconds spent drawing). The engine
    /// checks every line against this closed list (KosGovernor.Core's CouchVerb.Parse).
    std::wstring Verb(const Action& action);

    /// The favorites in KOS Start's config (its game pins' library ids).
    std::vector<std::wstring> FavoriteIds(const std::wstring& startConfig);
    /// Pins or unpins the game in KOS Start's config: 1 pinned, 0 unpinned, -1 refused (KOS Start's pins are full, or the id can't be a pin).
    int ToggleFavorite(std::wstring& startConfig, const std::wstring& id);
    /// The hidden games in KOS Start's config.
    std::vector<std::wstring> HiddenIds(const std::wstring& startConfig);
    /// Hides the game or shows it again in KOS Start's config: 1 hidden, 0 shown again, -1 refused (the list is full, or the id can't be a game's).
    int ToggleHidden(std::wstring& startConfig, const std::wstring& id);

    /// "Today, 14:02", "Yesterday, 23:10", "3 days ago", "1 week ago"...: by the days between the two dates on the local calendar
    /// (offsetMinutes east of UTC).
    std::wstring When(long long played, long long now, int offsetMinutes);
    /// "38 min", "2 h 05 min", "41 h" (from ten hours on, the hours alone).
    std::wstring Duration(int minutes);
    /// A launcher's name as shown ("Added" in the user's language, the others as they are).
    std::wstring Store(const std::wstring& launcher);
}
