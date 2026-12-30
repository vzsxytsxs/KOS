#pragma once
// KOS Bar's logic without windows, media or drawing: the block KOS Engine publishes (its layout and the checks a block must pass),
// where the widget goes on the taskbar, and its settings. KosBar.exe links it; KosBarCore.dll (build.cmd) exports the C functions at
// the end of BarCore.cpp so the xUnit tests call the same code.
#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace KosBar
{
    // ---- the block (KOS Engine → KosBar, one way) ----
    // KOS Engine (an administrator) makes an unnamed section, writes this block into it about once a second, and hands KosBar a
    // read-only duplicate of its handle (a WM_APP message to KosBar's window): there is no name another program could take first, and
    // KosBar can't write nor ask for more access (the section's security allows only SYSTEM and administrators; with UAC off KosBar
    // runs as Explorer does, an administrator's, and nothing there keeps one administrator's program from another). KosBar never sends
    // anything back. A block that fails any check in Parse is ignored as a whole (the widget shows what it reads itself).
    constexpr uint32_t Magic = 0x5241424B; // "KBAR"
    constexpr uint32_t Version = 1;
    constexpr int MaxBatteries = 8;
    constexpr int NameChars = 40;
    /// The section's size (one page); the block is at its start.
    constexpr size_t SectionBytes = 4096;
    /// lParam = the handle's value in KosBar's process; wParam = ChannelCookie.
    constexpr unsigned ChannelMessage = 0x8000 + 0x19; // WM_APP + 0x19
    constexpr uintptr_t ChannelCookie = 0x4B424152;

    enum BatteryFlags : uint8_t { FlagCharging = 1, FlagAsleep = 2, FlagLow = 4 };
    enum class Glyph : uint8_t { Other, Mouse, Headset, Keyboard, Controller };

#pragma pack(push, 1)
    struct BlockBattery
    {
        /// VID << 16 | PID: the toolbox's --item for the device.
        uint32_t Id;
        /// 0–100 (the engine leaves a device without a reading out).
        int16_t Percent;
        uint8_t Flags;
        uint8_t Kind;
        /// The device's warning level (0 = off); FlagLow is set when Percent is at or under it.
        uint16_t WarnAt;
        uint16_t Reserved;
        /// The name to show (the user's own, or the model), zero-terminated.
        wchar_t Name[NameChars];
    };

    struct Block
    {
        uint32_t Magic;
        uint32_t Version;
        /// sizeof(Block): a larger or smaller one is another version.
        uint32_t Size;
        /// Odd while the engine writes; KosBar keeps a copy only when the sequence was even and the same before and after copying.
        uint32_t Sequence;
        /// The engine's GetTickCount64 when it wrote: older than StaleMs = the engine stopped (the widget drops what came from it).
        uint64_t Written;
        /// -1 = unknown or not asked for.
        int32_t GpuLoad, GpuTemp, CpuTemp;
        uint32_t Count;
        BlockBattery Batteries[MaxBatteries];
    };
#pragma pack(pop)
    static_assert(sizeof(BlockBattery) == 92 && sizeof(Block) == 40 + MaxBatteries * 92, "the engine writes this layout (BarChannel.cs)");
    constexpr uint64_t StaleMs = 10'000;

    struct Battery
    {
        uint32_t Id = 0;
        int Percent = 0;
        bool Charging = false, Asleep = false, Low = false;
        Glyph Kind = Glyph::Other;
        int WarnAt = 0;
        std::wstring Name;
    };

    struct EngineData
    {
        int GpuLoad = -1, GpuTemp = -1, CpuTemp = -1;
        uint64_t Written = 0;
        uint32_t Sequence = 0;
        std::vector<Battery> Batteries;
    };

    /// Checks and reads a block copied out of the section (length = the bytes copied). False, with why, when anything is off: the
    /// whole block is ignored then.
    bool Parse(const uint8_t* data, size_t length, EngineData& out, std::wstring& why);

    // ---- where the widget goes ----
    struct Box
    {
        int Left = 0, Top = 0, Right = 0, Bottom = 0;
        int Width() const { return Right - Left; }
        int Height() const { return Bottom - Top; }
    };
    enum class Place { NearTray, LeftEdge };
    constexpr int NoRoom = INT32_MIN;

    /// The widget's left edge in the taskbar's coordinates, or NoRoom (it isn't shown then). bar: the taskbar; tray: the notification
    /// area; tasks: the Start button and the running apps' buttons; taken: what other programs put on the taskbar. NearTray: right against
    /// the notification area; LeftEdge (only with centred icons): against the left edge. Never over the buttons or another program's
    /// window: it moves beside it, and gives up when there is no room left. A vertical taskbar never has it.
    int PlaceX(const Box& bar, const Box& tray, const Box& tasks, const std::vector<Box>& taken, int width, Place where, bool centred, int gap);

    // ---- settings (HKCU\Software\TheKOS\Bar, written by the toolbox; "Layout" by KosBar itself when the user drops a part) ----
    enum Parts : uint32_t { NowPlaying = 1, Cpu = 2, Memory = 4, Gpu = 8, Temperatures = 16, Batteries = 32, AllParts = 63, DefaultParts = NowPlaying | Cpu | Memory | Batteries };
    struct Settings
    {
        uint32_t Show = DefaultParts;
        bool AllMonitors = true;
        Place Where = Place::NearTray;
        bool Backdrop = false;
        bool CpuDrawing = false; // drawn by the processor instead of the GPU: only 1 turns it on
    };
    /// From the registry values as read (-1 = missing); anything out of range falls back to the default.
    Settings ReadSettings(int64_t parts, int64_t allMonitors, int64_t where, int64_t backdrop, int64_t cpuDrawing);

    // ---- the order of the parts and their side of the taskbar (the user drags a part on the taskbar; KosBar writes "Layout") ----
    /// Right = beside the notification area; Left = the left edge (centred icons) or right after the apps' buttons (left-aligned icons).
    enum class Side : uint8_t { Right, Left };
    struct Slot { uint32_t Part; Side Where; };
    /// Every part once, in the order shown (each side shows its own parts in this order).
    using Layout = std::vector<Slot>;
    constexpr int PartCount = 6;
    /// One hex digit per part, the first shown lowest: the part's number (1 = NowPlaying ... 6 = Batteries), plus 8 when on the left.
    constexpr uint32_t DefaultLayout = 0x654321;
    /// From the registry value as read (-1 = missing). Any program of this user can write it: anything but every part exactly once
    /// is the default. allLeft: the default has every part on the left (the older "Place" value asked for the left edge).
    Layout ReadLayout(int64_t value, bool allLeft);
    uint32_t PackLayout(const Layout& layout);
    /// The layout after dropping part on a side before another part of that side (0 = after the side's last part).
    Layout MovePart(Layout layout, uint32_t part, Side side, uint32_t before);

    /// A part as shown on a taskbar (left and right in the taskbar's coordinates), in the order shown.
    struct PartBox { uint32_t Part; Side Where; int Left, Right; };
    struct Drop { Side Where; uint32_t Before; };
    /// Where a part dragged to x would go: the side by the split (the middle of the centred icons, or of the free span after
    /// left-aligned ones), then before the first part of that side whose middle is right of x. The dragged part itself never counts.
    Drop DropAt(int x, int split, const std::vector<PartBox>& shown, uint32_t dragged);

    /// The left side's left edge, or NoRoom. Centred icons: PlaceX's LeftEdge. Left-aligned icons: right after the apps' buttons, and
    /// it gives way (NoRoom) when it would reach the right side (rightX = its left edge, NoRoom = it isn't shown) or the notification area.
    int PlaceLeft(const Box& bar, const Box& tray, const Box& tasks, const std::vector<Box>& taken, int width, bool centred, int gap, int rightX);

    /// The classic taskbar (the apps' buttons take all of it): the room each side asks of the buttons' width. Together they may take
    /// half of it at most: over that the left side gets none, and the right side none either if it alone is over half.
    void ClassicRoom(int width, int& left, int& right);

    // ---- every part where the user left it (the user drags a part anywhere on the taskbar; KosBar writes "Spot1" ... "Spot6") ----
    /// Where a part is wanted: its distance from one end of the run the parts may use (Left: the taskbar's left edge; Right: the
    /// notification area), in eighths of a DIP, so the same pixel comes back at every scale up to 500 % and the place holds when the
    /// resolution, the scale or the monitor changes. Left: to the part's left edge; Right: to its right edge. A part that grows (a
    /// longer title, another device) keeps the edge nearest its end.
    struct Spot { Side From = Side::Right; int Offset = 0; };
    constexpr int MaxOffset = 0xFFFF;
    /// A registry value as read (-1 = missing): the offset, plus 0x10000 on the left. Any program of this user can write it: anything
    /// else is no spot (false), and the part stays at its end (offset 0) on the side "Layout" gives it.
    bool ReadSpot(int64_t value, Spot& out);
    uint32_t PackSpot(const Spot& spot);
    /// A part's left edge for its spot. lo..hi: the run (the taskbar's left edge and the notification area, a gap inside each).
    int SpotX(const Spot& spot, int lo, int hi, int width, int dpi);
    /// The spot of a part shown at x: from the nearer end (the notification area when both are as near).
    Spot SpotAt(int x, int lo, int hi, int width, int dpi);

    /// A part to place: where its left edge is wanted, its width, and the end it belongs to.
    struct Want { int X, Width; Side From; };
    /// Places the parts, the first first, each at the free place nearest to where it is wanted (as near on both sides: the one towards
    /// its end): inside lo..hi, never over a blocked box (the Start button and the apps' buttons, another program's window; `gap` is
    /// kept from them) nor over a part placed before it (`between` is kept). So a part is pushed aside while something is in its
    /// place and is back when the place is free: where it is wanted never changes here. A part that fits nowhere gets NoRoom (it isn't
    /// shown); the ones after it are still placed.
    std::vector<int> Arrange(int lo, int hi, const std::vector<Box>& blocked, const std::vector<Want>& parts, int gap, int between);
    /// The order the parts are placed in (indices into spots, which are in Layout's order): the one the user holds first (held, -1 =
    /// none), then the nearest to its end first. As near: the right end's parts before the left end's, and in Layout's order from
    /// each end inwards (the last of Layout nearest the notification area, the first nearest the left edge), as the two sides were drawn.
    std::vector<int> PlaceOrder(const std::vector<Spot>& spots, int held);
    /// A classic taskbar, where the apps' buttons are one window that takes everything from the Start button to the notification
    /// area: the parts are placed as on Windows 11's taskbar (Arrange, the first first), but together they take half of the run at
    /// most (a part that would take them over it isn't shown; a narrower one after it still is), and the buttons get what is left
    /// in one piece: the widest stretch free of parts and of other programs' windows (blocked), the leftmost of two as wide.
    /// buttons: that stretch, Left to Right (gap is kept from a part or a blocked box, none from the run's two ends, which are
    /// lo - gap and hi + gap). So a part in the middle of the taskbar ends the buttons there: they are never under a part.
    std::vector<int> ArrangeClassic(int lo, int hi, const std::vector<Box>& blocked, std::vector<Want> parts, int gap, int between, Box& buttons);
    /// One entry of a classic taskbar's buttons' list as the list itself gives it (MSAA; another process's numbers): whether it is a
    /// button that is shown, and its box. Not one: an invisible entry (a group's own; state 0x8000), the empty slot the list ends
    /// with (role 59, "whitespace"), an entry without a width. The box is kept where no sum of its numbers overflows.
    bool ShownButton(long state, long role, long left, long top, long width, long height, Box& out);
    /// PackEnd, ClassicTurn, ClassicRoom and DropKeeps' classic rule are not used by KosBar.exe any more (a classic taskbar's
    /// parts go anywhere now, ArrangeClassic); they are kept with their tests.
    /// The classic taskbar has only its two ends: a side's parts side by side from its end inwards, in the order given. Their left edges.
    std::vector<int> PackEnd(int end, Side from, const std::vector<int>& widths, int between);
    /// A classic taskbar while a part is dragged: a part's turn at its end is by its middle (the held part's under the mouse, the
    /// others' where they were when the drag began), so the held part goes before another one when its middle passes that one's.
    /// The held part's end is the one its middle is nearer to (the notification area when as near); the others keep theirs.
    /// Offset here is that distance in pixels (under 0 past the end): it only orders the parts (PlaceOrder), it is never kept.
    Spot ClassicTurn(int x, int width, int lo, int hi, Side from, bool held);
    /// The drop: which parts' places are kept as their spots. before: each part's left edge when the drag began; now: as it is let
    /// go (NoRoom = not shown). The held part, and every part it pushed out of its place; one that is where it was keeps its spot
    /// (the apps' buttons may have it pushed aside, and it goes back when they leave). On a classic taskbar every part shown: side
    /// by side, a part's place is its turn among the others. Nothing when the held part has no room where it was let go.
    std::vector<bool> DropKeeps(const std::vector<int>& before, const std::vector<int>& now, int held, bool classic);
    /// While a part is dragged the others stay where they are: what the held part meets on its way. Part: another part (it may
    /// trade places with the held one); otherwise something blocked (the apps' buttons, another program's window), which never
    /// moves. Keep: the room kept from it (`between` from a part, `gap` from something blocked).
    struct Obstacle { int Left, Right, Keep; bool Part; };
    /// Where the held part goes, and the one part that traded places with it (Moved, an index into the obstacles; -1 = none) and
    /// that part's new left edge.
    struct Step { int X; int Moved = -1; int MovedX = 0; };
    /// The pointer's speed, in DIPs a second, from which a part that meets another passes it.
    constexpr int FastDips = 800;
    /// One move of a dragged part from last (its left edge now) towards wanted (under the mouse), inside lo..hi. Nothing ever
    /// covers another thing: meeting one slowly, the part stops against it on the side it came from; passing it fast (speed at
    /// fast or more, pixels a second either way), or once the mouse has taken it wholly past it, the part goes to its other side.
    /// When there is no room there (the next thing is right against it), a part it passes slides into the place the held part
    /// leaves and the held part takes that one's: the two trade places. Nothing else moves; something blocked is never traded.
    Step DragStep(int wanted, int last, int width, int lo, int hi, const std::vector<Obstacle>& others, int speed, int fast);
    /// The Start button and the apps' buttons on Windows 11's taskbar, from its windows. With centred icons the run is centred on the
    /// taskbar, and the window Windows keeps for the apps' buttons was seen two buttons short on a real PC: the run reaches from the
    /// Start button to its mirror image (or to that window's right edge, when it is further). A Start button at the taskbar's edge is
    /// not a centred run. Neither window: an empty box in the middle (centred) or at the left edge.
    Box TasksRun(const Box& bar, const Box& start, const Box& buttons, bool centred);

    // ---- what the mouse is over ----
    /// What a piece does on a click (0 = nothing) and the id it carries (a device).
    struct Target { uint32_t What, Id; };
    struct Run { int First, Last; };
    /// Pieces in a row that do the same on a click (a device's icon and its level, the cover and the title) are one thing to the
    /// mouse: one hover rectangle and one place to click, from the first piece to the last. A piece that does nothing is alone.
    std::vector<Run> Runs(const std::vector<Target>& pieces);

    // ---- text ----
    /// "72 %"-style battery line pieces and the CPU/memory readings are formatted by the drawing code; the title is one line:
    /// "Title — Artist", or the one that exists; empty when both are.
    std::wstring TitleLine(const std::wstring& title, const std::wstring& artist);

    /// Whether a window is the media app's (a click on the title brings it forward). app: the id the media session gives, which is
    /// what the program calls itself: "Spotify.exe", "Chrome", "MSEdge", a browser's "Name.Profile", a packaged "Family!App".
    /// It is the window's when it equals the window's own app id, its process's packaged app id, or its program file's name with or
    /// without ".exe" (letters' case doesn't count). An id that is none of these (Firefox's is a number) finds no window.
    /// Returns how: 2 by its process (the packaged id or the file), 1 only by the window's own id, 0 not the app's. A program can
    /// give its window any id, so a window that only says so comes forward when no window's process is the app's. A file's name
    /// is no proof either (any program may be called "Spotify.exe"): the order only prefers the likelier window, and all a wrong
    /// one gets is to be brought forward.
    int PlayerWindow(const std::wstring& app, const std::wstring& windowId, const std::wstring& processId, const std::wstring& image);

    /// A media app's id KosBar may open through shell:AppsFolder: a packaged app's "PackageFamilyName!AppId" and nothing else (letters,
    /// digits, '.', '-', '_' and one '!'; no path, no "..", at most 256 characters). Any app can name itself in a media session.
    bool PackagedAppId(const std::wstring& id);
}
