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
    };
    /// From the registry values as read (-1 = missing); anything out of range falls back to the default.
    Settings ReadSettings(int64_t parts, int64_t allMonitors, int64_t where, int64_t backdrop);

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
    bool PlayerWindow(const std::wstring& app, const std::wstring& windowId, const std::wstring& processId, const std::wstring& image);

    /// A media app's id KosBar may open through shell:AppsFolder: a packaged app's "PackageFamilyName!AppId" and nothing else (letters,
    /// digits, '.', '-', '_' and one '!'; no path, no "..", at most 256 characters). Any app can name itself in a media session.
    bool PackagedAppId(const std::wstring& id);
}
