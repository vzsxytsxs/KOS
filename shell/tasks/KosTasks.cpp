// KOS Tasks (KosTasks.exe): what is using the PC. This file is the window. The list is Windows' own virtual list (SysListView32 with
// LVS_OWNERDATA), drawn here but read and driven by screen readers and the keyboard as any Windows list; the tabs and buttons are
// Windows' buttons too. The readings are Sampler.cpp's, on a thread of their own, and everything that can be decided without a window
// (groups, tree, order, search, numbers as text) is TasksCore's, where the xUnit tests reach it.
// It asks for no elevation, opens no network connection and doesn't need KOS Engine.
// It opens another process only for what the user asks of it (Actions.cpp), and starts Windows' Resource Monitor when its button is pressed.
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#include "Sampler.h" // windows.h, the way it needs it
#include <windowsx.h>
#include <commctrl.h>
#include <dwmapi.h>
#include <shellapi.h>
#include <shlobj.h>
#include <uxtheme.h>
#include <algorithm>
#include <cmath>
#include <condition_variable>
#include <cstdarg>
#include <cwchar>
#include <mutex>
#include <queue>
#include <set>
#include <thread>
#include <utility>
namespace Gdiplus { using std::max; using std::min; } // its header wants the macros NOMINMAX takes away
#include <gdiplus.h>
#include "Actions.h"
#include "Details.h"
#include "Register.h"
#include "Startup.h"
#include "Text.h"

namespace
{
    using namespace KosTasks;
    namespace T = KosTasks::Text;

    constexpr UINT_PTR TimerAgain = 1;
    constexpr UINT WM_APP_SAMPLE = WM_APP + 1, WM_APP_FILE = WM_APP + 2, WM_APP_SHOW = WM_APP + 3, WM_APP_STARTUP = WM_APP + 4;
    enum Id { IdProcesses = 100, IdPerformance, IdGrouped, IdTree, IdColumns, IdSearch, IdList, IdResources, IdDetail, IdStrip = 110, IdChart = 111, IdOptions, IdSortBy = 200, IdShow = 300, IdStyle = 400, IdTopmost = 410, IdSortNow, IdExpand, IdCollapse, IdExit, IdFewer, IdMonitor, IdStartupTab, IdDetailsTab, IdAct, IdDetailList, IdStartupList, IdTicks, IdRestartAdmin, IdFields, IdHideField,
              IdActEnd = 450, IdActTree, IdActSuspend, IdActResume, IdActAffinity, IdActEfficient, IdActDetails, IdActFolder, IdActSearch, IdActProperties, IdActCopy, IdActToggleStartup, IdActLast = IdActToggleStartup, IdActExpand, IdPriority = 500 };
    enum class Page { Processes, Performance, Startup, Details, Count };
    constexpr int Pages = static_cast<int>(Page::Count), PageIds[Pages] = { IdProcesses, IdPerformance, IdStartupTab, IdDetailsTab };

    // ---------- the styles ----------

    enum class Style { Classic, Rounded, Compact, Count };
    /// Colors and measures of a style (0xBBGGRR; 96ths of an inch). Classic is always black, the other two follow Windows' app mode.
    struct Look
    {
        Style Is = Style::Classic;
        bool Dark = false;
        COLORREF Win = 0, Sheet = 0, Raise = 0, Control = 0, Hover = 0, Press = 0, Line = 0, Line2 = 0, Ink = 0, Muted = 0, Warn = 0, Accent = 0, OnAccent = 0, Group = 0;
        COLORREF Heat[5]{}, HeatGroup = 0, HeatLine = 0, Quiet = 0; // Classic's: a group's cells, the lines between cells, a chosen row without the keyboard
        COLORREF Graph[5]{}; // processor, memory, disk, network, graphics card
        int Row = 22, Text = 12, Radius = 0;
    } g_look;
    // the names the drawing uses: Win the window, Sheet the list, Raise the foot, Press the chosen row
    const COLORREF &Win = g_look.Win, &Sheet = g_look.Sheet, &Raise = g_look.Raise, &Control = g_look.Control, &Hover = g_look.Hover, &Press = g_look.Press, &Line = g_look.Line, &Line2 = g_look.Line2,
                   &Ink = g_look.Ink, &Muted = g_look.Muted, &Warn = g_look.Warn, &Accent = g_look.Accent;

    bool Classic() { return g_look.Is == Style::Classic; }

    COLORREF Mix(COLORREF a, COLORREF b, int percent) // percent of b
    {
        const auto part = [&](int x, int y) { return static_cast<BYTE>((x * (100 - percent) + y * percent) / 100); };
        return RGB(part(GetRValue(a), GetRValue(b)), part(GetGValue(a), GetGValue(b)), part(GetBValue(a), GetBValue(b)));
    }

    bool WindowsIsDark()
    {
        DWORD light = 1, size = sizeof light;
        return RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", L"AppsUseLightTheme", RRF_RT_REG_DWORD, nullptr, &light, &size) == ERROR_SUCCESS && !light;
    }

    Look LookOf(Style style)
    {
        Look l;
        l.Is = style;
        l.Dark = style == Style::Classic || WindowsIsDark();
        const auto set = [](COLORREF (&to)[5], COLORREF a, COLORREF b, COLORREF c, COLORREF d, COLORREF e) { to[0] = a; to[1] = b; to[2] = c; to[3] = d; to[4] = e; };
        if (style == Style::Classic)
        {
            l.Row = 27; // and the one Windows' list adds: 28
            l.Win = l.Sheet = l.Raise = RGB(0, 0, 0); l.Control = RGB(24, 24, 24); l.Hover = RGB(26, 44, 62); l.Press = RGB(14, 66, 106); l.Quiet = RGB(60, 60, 60);
            l.Line = RGB(62, 62, 62); l.Line2 = RGB(104, 104, 104); l.Ink = RGB(255, 255, 255); l.Muted = RGB(168, 168, 168); l.Warn = RGB(252, 200, 96); l.Accent = RGB(102, 178, 255); l.OnAccent = RGB(0, 0, 0);
            l.Group = RGB(120, 170, 255);
            set(l.Heat, RGB(46, 39, 14), RGB(68, 57, 18), RGB(98, 75, 16), RGB(138, 92, 10), RGB(166, 100, 0));
            l.HeatGroup = RGB(26, 22, 8); l.HeatLine = RGB(84, 70, 30);
            set(l.Graph, RGB(30, 144, 212), RGB(178, 72, 214), RGB(98, 184, 36), RGB(214, 112, 24), RGB(30, 144, 212));
            return l;
        }
        const bool rounded = style == Style::Rounded;
        l.Text = 13; l.Row = rounded ? 32 : 27; l.Radius = rounded ? 8 : 5;
        if (l.Dark)
        {
            l.Win = rounded ? RGB(32, 32, 32) : RGB(19, 19, 20); l.Sheet = rounded ? RGB(40, 40, 40) : RGB(27, 27, 28); l.Raise = rounded ? RGB(44, 44, 44) : RGB(23, 23, 24);
            l.Control = RGB(50, 50, 51); l.Hover = rounded ? RGB(52, 52, 52) : RGB(39, 39, 41); l.Press = rounded ? RGB(63, 67, 72) : RGB(43, 59, 76); l.Line = rounded ? RGB(56, 56, 56) : RGB(43, 43, 45);
            l.Line2 = RGB(88, 88, 90); l.Ink = RGB(250, 250, 250); l.Muted = RGB(178, 178, 180); l.Warn = RGB(252, 200, 96); l.Accent = rounded ? RGB(96, 205, 255) : RGB(110, 176, 240); l.OnAccent = RGB(0, 0, 0);
            if (rounded) set(l.Heat, RGB(37, 47, 56), RGB(36, 59, 77), RGB(36, 74, 102), RGB(37, 93, 134), RGB(38, 117, 172));
            else set(l.Heat, RGB(41, 38, 30), RGB(62, 53, 28), RGB(97, 72, 25), RGB(135, 88, 22), RGB(172, 99, 21));
        }
        else
        {
            l.Win = rounded ? RGB(243, 243, 243) : RGB(246, 246, 247); l.Sheet = rounded ? RGB(251, 251, 251) : RGB(255, 255, 255); l.Raise = rounded ? RGB(247, 247, 247) : RGB(249, 249, 250);
            l.Control = RGB(254, 254, 254); l.Hover = RGB(236, 238, 240); l.Press = rounded ? RGB(222, 232, 243) : RGB(210, 227, 244); l.Line = RGB(228, 228, 230);
            l.Line2 = RGB(192, 192, 196); l.Ink = RGB(26, 26, 27); l.Muted = RGB(94, 94, 98); l.Warn = RGB(157, 93, 0); l.Accent = rounded ? RGB(0, 95, 184) : RGB(28, 104, 180); l.OnAccent = RGB(255, 255, 255);
            if (rounded) set(l.Heat, RGB(233, 243, 251), RGB(214, 233, 248), RGB(184, 217, 243), RGB(146, 197, 236), RGB(102, 173, 226));
            else set(l.Heat, RGB(255, 251, 238), RGB(255, 241, 204), RGB(255, 220, 146), RGB(255, 187, 88), RGB(246, 146, 54));
        }
        l.Group = l.Ink;
        if (rounded) set(l.Graph, RGB(30, 120, 180), RGB(104, 88, 196), RGB(58, 140, 92), RGB(176, 92, 58), RGB(150, 74, 150));
        else set(l.Graph, RGB(26, 128, 160), RGB(142, 92, 196), RGB(84, 150, 60), RGB(204, 118, 40), RGB(188, 72, 120));
        if (l.Dark) for (COLORREF& c : l.Graph) c = Mix(c, RGB(255, 255, 255), 35);
        return l;
    }

    std::wstring Fmt(const wchar_t* format, ...)
    {
        wchar_t text[1024];
        va_list args;
        va_start(args, format);
        _vsnwprintf_s(text, _TRUNCATE, format, args);
        va_end(args);
        return text;
    }

    // ---------- state ----------

    struct ColumnInfo { Column Is; const T::Pair* Name; int Width; bool Right; int Classic; /* its width in that style */ };
    const ColumnInfo Columns[] = {
        { Column::Name, &T::Name, 300, false, 234 }, { Column::Status, &T::Status, 118, false, 118 }, { Column::Pid, &T::Pid, 70, true, 50 }, { Column::Cpu, &T::Cpu, 84, true, 73 }, { Column::Memory, &T::Memory, 104, true, 73 }, { Column::Gpu, &T::Gpu, 78, true, 73 },
        { Column::GpuMemory, &T::GpuMemory, 124, true, 98 }, { Column::Threads, &T::Threads, 78, true, 62 }, { Column::Handles, &T::Handles, 108, true, 92 }, { Column::User, &T::User, 130, false, 110 }, { Column::Path, &T::Path, 380, false, 380 } };
    constexpr DWORD DefaultColumns = 0b0000111101; // name, CPU, memory, GPU, GPU memory
    constexpr DWORD ClassicColumns = DefaultColumns | 1u << static_cast<int>(Column::Status);
    constexpr const wchar_t* SettingsKey = L"Software\\TheKOS\\Tasks";

    /// What was read from a program's file, on the thread that reads files.
    struct FileInfo { std::wstring Path, Title, Company, Architecture; HICON Icon = nullptr; };

    constexpr size_t Seconds = 60;
    /// One of the Classic style's large numbers; Mark: the line of the chart it is about (1 solid, 2 dashed).
    struct Stat { std::wstring Name, Value; int Mark = 0; };
    struct Resource
    {
        std::wstring Key, Title, Subtitle, Now, Unit, Top; // Unit and Top: what the chart measures, and its highest line. Key: "cpu", "gpu:<luid>", "disk:<n>"...
        std::vector<double> History;
        double Max = 100;
        std::vector<std::pair<std::wstring, std::wstring>> Stats;
        bool Seen = false;
        // the Classic style's page: the line under the name in the side list, the numbers in rows, the pairs at their right, and a second
        // chart (or, for a network adapter, the two lines of its only one)
        std::wstring Side, Number, Title2, Top2; // Number: a graphics card's "GPU 0"
        std::vector<std::vector<Stat>> Rows;
        std::vector<std::pair<std::wstring, std::wstring>> Pairs;
        std::vector<double> Solid, Dashed;
        double Max2 = 100;
        std::vector<double> Parts; // shares of the memory, for its bar
        unsigned Tick = 0;         // the grid moves with the line
    };

    HINSTANCE g_instance;
    HWND g_window, g_list, g_header, g_search, g_resources, g_detail, g_strip, g_chart, g_tabs[Pages], g_views[2], g_columns, g_options, g_fewer, g_monitor, g_act;
    HFONT g_text, g_bold, g_small, g_big, g_huge, g_icons, g_rail, g_value, g_caption;
    HBRUSH g_winBrush, g_sheetBrush, g_searchBrush;
    HMENU g_menus[3]; // the Classic style's: File, Options, View
    HMENU g_bar;
    bool g_topmost = false, g_simple = false; // simple: Classic's "Fewer details", the apps alone in a small window
    WINDOWPLACEMENT g_full{};                 // where the whole window was before that
    HIMAGELIST g_rowHeight, g_tableHeight;
    int g_dpi = 96;
    Sampler* g_sampler;
    ProcessList g_processes;
    std::unique_ptr<Sample> g_last;     // the newest reading; its processes move into the list when the list is on screen
    std::vector<Resource> g_resourceList;
    std::map<std::wstring, FileInfo> g_files; // by path
    std::vector<ColumnInfo> g_shown;
    DWORD g_masks[2] = { DefaultColumns, ClassicColumns }; // the columns shown: Classic's are its own
    DWORD& ColumnMask() { return g_masks[Classic()]; }
    bool ShowsColumn(Column c) { return !g_simple && (ColumnMask() & (1u << static_cast<int>(c))) != 0; }
    Page g_page = Page::Processes;
    bool g_paused = false, g_measured = false, g_applying = false, g_mouseOver = false, g_minimized = false;
    enum class Chosen { None, Process, Group } g_chosen = Chosen::None;
    Key g_chosenId;
    Group g_chosenGroup = Group::Apps;
    int g_hot = -1;                     // the row under the mouse
    std::wstring g_resource = L"cpu";

    // ---------- the Details and Startup pages' state (Pages.inl) ----------

    struct FieldInfo { Field Is; const T::Pair* Name; int Width; };
    const FieldInfo Fields[] = {
        { Field::Name, &T::Name, 180 }, { Field::Pid, &T::Pid, 50 }, { Field::Status, &T::Status, 76 }, { Field::User, &T::User, 80 }, { Field::Cpu, &T::Cpu, 40 }, { Field::Memory, &T::FMemory, 112 }, { Field::Description, &T::FDescription, 230 },
        { Field::Session, &T::FSession, 70 }, { Field::Parent, &T::FParent, 74 }, { Field::CpuTime, &T::FCpuTime, 70 }, { Field::Cycles, &T::FCycles, 120 }, { Field::WorkingSet, &T::FWorkingSet, 116 }, { Field::PeakWorkingSet, &T::FPeakWorkingSet, 110 },
        { Field::WorkingSetDelta, &T::FWorkingSetDelta, 110 }, { Field::MemoryDelta, &T::FMemoryDelta, 120 }, { Field::SharedMemory, &T::FShared, 100 }, { Field::Commit, &T::FCommit, 90 }, { Field::Paged, &T::PagedPool, 80 }, { Field::Nonpaged, &T::NonpagedPool, 90 },
        { Field::Virtual, &T::FVirtual, 110 }, { Field::PageFaults, &T::FPageFaults, 90 }, { Field::PageFaultDelta, &T::FPageFaultDelta, 70 }, { Field::HardFaults, &T::FHardFaults, 80 }, { Field::Priority, &T::FPriority, 90 }, { Field::Handles, &T::Handles, 80 },
        { Field::Threads, &T::Threads, 60 }, { Field::PeakThreads, &T::FPeakThreads, 84 }, { Field::Switches, &T::FSwitches, 110 }, { Field::SwitchDelta, &T::FSwitchDelta, 130 }, { Field::Reads, &T::FReads, 80 }, { Field::Writes, &T::FWrites, 80 },
        { Field::Others, &T::FOthers, 80 }, { Field::ReadBytes, &T::FReadBytes, 110 }, { Field::WriteBytes, &T::FWriteBytes, 110 }, { Field::OtherBytes, &T::FOtherBytes, 110 }, { Field::ReadDelta, &T::FReadDelta, 100 }, { Field::WriteDelta, &T::FWriteDelta, 100 },
        { Field::Gpu, &T::Gpu, 40 }, { Field::GpuMemory, &T::GpuMemory, 100 }, { Field::Started, &T::FStarted, 120 }, { Field::Architecture, &T::FArchitecture, 80 }, { Field::Company, &T::FCompany, 160 }, { Field::Services, &T::FServices, 160 }, { Field::Path, &T::FPath, 340 } };
    const FieldInfo& InfoOf(Field f) { return *std::find_if(std::begin(Fields), std::end(Fields), [f](const FieldInfo& i) { return i.Is == f; }); }

    /// A column of the Details page, in the order on screen; its width in 96ths of an inch, as the user left it.
    struct FieldColumn { BYTE Is; BYTE Unused; WORD Width; };
    std::vector<FieldColumn> g_fields;

    struct Table { HWND List = nullptr, Header = nullptr; int Hot = -1; } g_detailTable, g_startupTable;
    DetailList g_details;
    std::vector<StartupItem> g_startup;
    bool g_startupRead = false, g_startupAsked = false;
    int g_startupSort = 0;
    bool g_startupDown = false;
    struct StartupWork { std::mutex Lock; std::vector<StartupItem> Items; };
    StartupWork& g_startupWork = *new StartupWork(); // never destroyed: its thread may outlive the window

    // Pages.inl's, used before it
    const Process* ChosenProcess();
    const StartupItem* ChosenStartup();
    void ShowActButton();
    void SaveFields();
    void ReadFields();
    void ApplyDetails(bool still, bool fresh = false);
    void AskStartup();
    int TableHeaderHeight();
    void ReadTableColumns();
    void MakeTableColumns(Table& t);
    std::wstring Plain(const wchar_t* menuText);
    void ShowPage(Page page);
    void CopyChosen();
    void SaveSettings();
    void Act(int id);
    HWND Child(const wchar_t* type, const wchar_t* text, DWORD style, int id);
    HWND CurrentList() { return g_page == Page::Details ? g_detailTable.List : g_page == Page::Startup ? g_startupTable.List : g_page == Page::Performance ? g_resources : g_list; }
    /// The End task button, or the Delete key.
    void PressAct() { if (IsWindowEnabled(g_act)) PostMessageW(g_window, WM_COMMAND, IdAct, 0); }

    /// Shared with the thread that reads files. Never destroyed: that thread may be waiting for a slow file when the app ends.
    struct FileWork
    {
        std::mutex Lock;
        std::condition_variable Ready;
        std::queue<std::wstring> Wanted;
        std::queue<FileInfo> Done;
    };
    FileWork& g_work = *new FileWork();

    int Px(int units) { return MulDiv(units, g_dpi, 96); }
    int HeaderHeight() { return g_simple ? 0 : Px(Classic() ? 44 : 50); }
    int ResourceHeight() { return Px(Classic() ? 60 : 58); }

    // ---------- the programs' names and icons ----------

    /// What a program's version information says under a name ("FileDescription"): what any program writes there, cleaned.
    std::wstring VersionText(const std::wstring& path, const wchar_t* key)
    {
        DWORD ignored = 0;
        const DWORD size = GetFileVersionInfoSizeExW(FILE_VER_GET_NEUTRAL, path.c_str(), &ignored);
        std::vector<uint8_t> info(size);
        struct { WORD Language, Page; }* translation = nullptr;
        wchar_t* text = nullptr;
        UINT length = 0;
        if (!size || !GetFileVersionInfoExW(FILE_VER_GET_NEUTRAL, path.c_str(), 0, size, info.data()) ||
            !VerQueryValueW(info.data(), L"\\VarFileInfo\\Translation", reinterpret_cast<void**>(&translation), &length) || length < sizeof *translation ||
            !VerQueryValueW(info.data(), Fmt(L"\\StringFileInfo\\%04x%04x\\%s", translation->Language, translation->Page, key).c_str(), reinterpret_cast<void**>(&text), &length)) return L"";
        // any program writes what it likes there: a short single line, or its file's name is shown
        const size_t left = static_cast<size_t>(info.data() + info.size() - reinterpret_cast<const uint8_t*>(text)) / sizeof(wchar_t); // the length is the file's word
        std::wstring title(text, wcsnlen(text, (std::min)(static_cast<size_t>(length), left)));
        std::erase_if(title, Unshowable);
        const size_t first = title.find_first_not_of(L' ');
        return first == std::wstring::npos || title.size() > 80 ? L"" : title.substr(first);
    }

    /// "x64", "x86" or "ARM64", from the file's header; empty when it can't be read.
    std::wstring ArchitectureOf(const std::wstring& path)
    {
        const HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (file == INVALID_HANDLE_VALUE) return L"";
        IMAGE_DOS_HEADER dos{};
        struct { DWORD Signature; WORD Machine; } pe{};
        DWORD read = 0;
        const bool ok = ReadFile(file, &dos, sizeof dos, &read, nullptr) && read == sizeof dos && dos.e_magic == IMAGE_DOS_SIGNATURE && dos.e_lfanew > 0 && SetFilePointer(file, dos.e_lfanew, nullptr, FILE_BEGIN) != INVALID_SET_FILE_POINTER &&
                        ReadFile(file, &pe, 6, &read, nullptr) && read == 6 && pe.Signature == IMAGE_NT_SIGNATURE;
        CloseHandle(file);
        return !ok ? L"" : pe.Machine == IMAGE_FILE_MACHINE_AMD64 ? L"x64" : pe.Machine == IMAGE_FILE_MACHINE_I386 ? L"x86" : pe.Machine == IMAGE_FILE_MACHINE_ARM64 ? L"ARM64" : L"";
    }

    /// Reads files one at a time, so one that doesn't answer never holds the window or the numbers.
    void ReadFiles()
    {
        CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE);
        SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
        for (;;)
        {
            std::wstring path;
            {
                std::unique_lock lock(g_work.Lock);
                g_work.Ready.wait(lock, [] { return !g_work.Wanted.empty(); });
                path = std::move(g_work.Wanted.front());
                g_work.Wanted.pop();
            }
            FileInfo info{ path };
            try { info.Title = VersionText(path, L"FileDescription"); info.Company = VersionText(path, L"CompanyName"); info.Architecture = ArchitectureOf(path); }
            catch (const std::exception&) {} // a version resource too big for the memory: the file's name is shown
            if (FAILED(SHDefExtractIconW(path.c_str(), 0, 0, &info.Icon, nullptr, static_cast<UINT>(Px(16))))) info.Icon = nullptr;
            {
                const std::scoped_lock lock(g_work.Lock);
                g_work.Done.push(std::move(info));
            }
            PostMessageW(g_window, WM_APP_FILE, 0, 0); // it carries nothing: any program can post one
        }
    }

    /// What is known of a program's file; asked for when it wasn't seen yet (on this PC's drives only: a file on a network drive
    /// letter is left alone). Nothing for what has no path.
    const FileInfo* FileOf(const std::wstring& path)
    {
        static std::map<wchar_t, bool> fixed;
        if (path.empty()) return nullptr;
        const auto [file, added] = g_files.try_emplace(path);
        if (!added || !IsDrivePath(path)) return &file->second;
        const auto [drive, first] = fixed.try_emplace(path[0]);
        if (first) drive->second = GetDriveTypeW(path.substr(0, 3).c_str()) != DRIVE_REMOTE;
        if (!drive->second) return &file->second;
        {
            const std::scoped_lock lock(g_work.Lock);
            g_work.Wanted.push(path);
        }
        g_work.Ready.notify_one();
        return &file->second;
    }

    /// The programs' own names into a reading.
    void NamePrograms(std::vector<Process>& processes)
    {
        for (Process& p : processes)
        {
            const FileInfo* file = FileOf(p.Path);
            if (!file) continue;
            p.Description = file->Title; p.Company = file->Company; p.Architecture = file->Architecture;
            p.Title = !p.Services.empty() && CompareStringOrdinal(p.Name.c_str(), -1, L"svchost.exe", -1, TRUE) == CSTR_EQUAL ? Fmt(T::ServiceHost(), p.Services.c_str()) : file->Title;
        }
        if (g_files.size() < 1000) return;
        // thousands of programs came and went: the ones not running give their icons back
        std::set<std::wstring> running;
        for (const Process& p : processes) running.insert(p.Path);
        for (const StartupItem& s : g_startup) running.insert(s.Path);
        std::erase_if(g_files, [&](const auto& file)
        {
            if (running.contains(file.first)) return false;
            if (file.second.Icon) DestroyIcon(file.second.Icon);
            return true;
        });
    }

    /// What a program without an icon of its own gets: Windows' icon for any program, asked of Windows.
    HICON NoIcon()
    {
        static HICON icon;
        static int size;
        if (icon && size == Px(16)) return icon;
        if (icon) DestroyIcon(icon);
        icon = nullptr;
        size = Px(16);
        SHSTOCKICONINFO info{ sizeof info };
        if (FAILED(SHGetStockIconInfo(SIID_APPLICATION, SHGSI_ICONLOCATION, &info)) || SHDefExtractIconW(info.szPath, info.iIcon, 0, &icon, nullptr, static_cast<UINT>(size)) != S_OK) icon = CopyIcon(LoadIconW(nullptr, IDI_APPLICATION));
        return icon;
    }

    // ---------- the list ----------

    bool Focused(HWND window) { return GetFocus() == window; }
    bool ScreenReader() { BOOL on = FALSE; return SystemParametersInfoW(SPI_GETSCREENREADER, 0, &on, 0) && on; }

    /// The mouse is over the rows (not the header, not another window that covers them).
    bool MouseOverRows()
    {
        POINT at;
        RECT rows;
        const HWND list = CurrentList();
        if (g_page == Page::Performance || !GetCursorPos(&at) || WindowFromPoint(at) != list) return false;
        ScreenToClient(list, &at);
        GetClientRect(list, &rows);
        return at.y >= (list == g_list ? HeaderHeight() : TableHeaderHeight()) && PtInRect(&rows, at);
    }

    /// The list holds still: only its numbers change. Never before the first numbers, which are what it is sorted by.
    bool Still() { return g_measured && (MouseOverRows() || (Focused(CurrentList()) && ScreenReader())); }

    void SetText(HWND window, const std::wstring& text)
    {
        wchar_t now[1024];
        GetWindowTextW(window, now, ARRAYSIZE(now));
        if (text == now) return;
        SetWindowTextW(window, text.c_str());
        InvalidateRect(window, nullptr, FALSE);
    }

    const ProcessList::Node* ChosenNode()
    {
        if (g_chosen == Chosen::Process) for (const auto& n : g_processes.Nodes()) if (n.Id == g_chosenId) return &n;
        return nullptr;
    }

    void ShowDetail()
    {
        const Process* n = ChosenProcess();
        std::wstring text = g_page == Page::Startup ? T::DetailNoneStartup() : T::DetailNone();
        if (const StartupItem* s = g_page == Page::Startup ? ChosenStartup() : nullptr) text = s->Name + L"\n" + (s->Path.empty() ? Shown(s->Command) : Shown(s->Path));
        if (n)
        {
            text = n->Name + L"\n" + Fmt(T::DetailPid(), n->Id.Pid);
            if (!n->User.empty()) text += L"   " + n->User;
            text += L"   " + (n->Path.empty() ? std::wstring(T::DetailNoPath()) : Shown(n->Path));
            if (!n->Services.empty()) text += L"\n" + Fmt(T::DetailServices(), n->Services.c_str());
        }
        SetText(g_detail, text);
        ShowActButton();
    }

    void ShowStrip()
    {
        if (g_page == Page::Startup)
        {
            const auto on = std::count_if(g_startup.begin(), g_startup.end(), [](const StartupItem& s) { return s.On; });
            SetText(g_strip, g_startupRead ? Fmt(T::CountStartup(), static_cast<int>(g_startup.size()), static_cast<int>(on)) : std::wstring(T::Loading()));
            return;
        }
        const bool details = g_page == Page::Details;
        const size_t waiting = details ? g_details.Waiting() : g_processes.Waiting();
        std::wstring text = Fmt(T::CountProcesses(), static_cast<int>(details ? g_details.All() - (g_details.All() ? 1 : 0) : g_processes.Nodes().size()));
        if (g_last && g_last->Error) text = Fmt(T::NoList(), g_last->Error);
        else if (g_paused) text += L"   \u00B7   " + std::wstring(T::Paused());
        else if (details ? g_details.Count() == 0 : g_processes.Rows().empty()) text += L"   \u00B7   " + std::wstring(T::NothingFound());
        else if (g_measured && g_mouseOver) text += L"   \u00B7   " + (waiting ? Fmt(T::StillNew(), static_cast<int>(waiting)) : std::wstring(T::Still()));
        else if (Focused(CurrentList()) && ScreenReader()) text += L"   \u00B7   " + std::wstring(T::StillReader());
        SetText(g_strip, text);
    }

    void RedrawRows()
    {
        const int top = ListView_GetTopIndex(g_list);
        ListView_RedrawItems(g_list, top, top + ListView_GetCountPerPage(g_list) + 1);
    }

    /// After the rows changed: their count, and the chosen row wherever it is now (without scrolling to it).
    void ShowRows()
    {
        g_applying = true;
        const int count = static_cast<int>(g_processes.Rows().size());
        if (ListView_GetItemCount(g_list) != count) ListView_SetItemCountEx(g_list, count, LVSICF_NOINVALIDATEALL | LVSICF_NOSCROLL);
        const int row = g_chosen == Chosen::Process ? g_processes.RowOf(g_chosenId) : g_chosen == Chosen::Group ? g_processes.RowOf(g_chosenGroup) : -1;
        if (ListView_GetNextItem(g_list, -1, LVNI_SELECTED) != row)
        {
            ListView_SetItemState(g_list, -1, 0, LVIS_SELECTED);
            if (row >= 0) ListView_SetItemState(g_list, row, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
        }
        g_applying = false;
        InvalidateRect(g_list, nullptr, FALSE);
        ShowStrip();
    }

    /// The newest reading into the list.
    void ApplyProcesses(bool still)
    {
        if (!g_last || g_last->Processes.empty()) return;
        NamePrograms(g_last->Processes);
        g_processes.Update(std::move(g_last->Processes), still);
        g_last->Processes.clear();
        if (g_chosen == Chosen::Process && !ChosenNode()) g_chosen = Chosen::None;
        if (still) { RedrawRows(); ShowStrip(); }
        else ShowRows();
        ShowDetail();
    }

    void Choose(int row)
    {
        const auto& rows = g_processes.Rows();
        g_chosen = row < 0 || row >= static_cast<int>(rows.size()) ? Chosen::None : rows[row].IsGroup ? Chosen::Group : Chosen::Process;
        if (g_chosen == Chosen::Group) g_chosenGroup = rows[row].Of;
        if (g_chosen == Chosen::Process) g_chosenId = g_processes.Nodes()[rows[row].Node].Id;
        ShowDetail();
    }

    void ToggleRow(int row)
    {
        if (row < 0 || row >= static_cast<int>(g_processes.Rows().size())) return;
        g_processes.Toggle(static_cast<size_t>(row));
        ShowRows();
    }

    void SortBy(Column column)
    {
        const bool text = column == Column::Name || column == Column::User || column == Column::Path || column == Column::Pid;
        g_processes.SetSort(column, g_processes.SortColumn() == column ? !g_processes.Descending() : !text);
        ShowRows();
        InvalidateRect(g_header, nullptr, FALSE);
    }

    const wchar_t* GroupName(Group group) { return group == Group::Apps ? T::Apps() : group == Group::Background ? T::Background() : T::Windows(); }

    /// A service host's name already says its services.
    bool InTitle(const Process& p) { return !p.Services.empty() && p.Title.ends_with(p.Services); }

    std::wstring NameText(const Row& row)
    {
        std::wstring text = row.IsGroup ? GroupName(row.Of) : g_processes.Text(row, Column::Name);
        if (!row.IsGroup && !InTitle(g_processes.Nodes()[row.Node]))
            if (const auto& services = g_processes.Nodes()[row.Node].Services; !services.empty()) text += L"  " + services;
        if (row.IsGroup || row.HasChildren) text += Fmt(L" (%d)", static_cast<int>(row.Count));
        return text;
    }

    /// A cell's words: the memory in MB, and a decimal comma where Portuguese has one.
    std::wstring Number(const Row& row, Column column)
    {
        if (column == Column::GpuMemory && Classic() && g_processes.Value(row, column) == 0) return L"0 MB";
        if (column == Column::Memory || column == Column::GpuMemory) return FormatMegabytes(static_cast<uint64_t>(g_processes.Value(row, column)), T::Portuguese);
        if (column == Column::Status) { if (row.IsGroup) return L""; const auto& n = g_processes.Nodes()[row.Node]; return n.Ended ? T::StatusEnded() : n.Suspended ? T::StatusSuspended() : L""; }
        std::wstring text = g_processes.Text(row, column);
        if (T::Portuguese && (column == Column::Cpu || column == Column::Gpu)) std::replace(text.begin(), text.end(), L'.', L',');
        return text;
    }

    /// What Windows' list says a cell is: what a screen reader reads. The state that is only drawn (open, closed) is said here.
    std::wstring CellText(const Row& row, Column column)
    {
        if (column != Column::Name) return Number(row, column);
        std::wstring text = NameText(row);
        const bool said = row.IsGroup || ShowsColumn(Column::Status); // a column of its own says it
        if (!said && g_processes.Nodes()[row.Node].Ended) text += std::wstring(L", ") + T::Ended();
        if (!said && g_processes.Nodes()[row.Node].Suspended) text += std::wstring(L", ") + T::Suspended();
        if (row.HasChildren) text += std::wstring(L", ") + (row.Open ? T::Opened() : T::Closed());
        if (row.Depth > 0) text += L", " + Fmt(T::Level(), row.Depth + 1);
        return text;
    }

    // ---------- settings ----------

    DWORD ReadSetting(const wchar_t* name, DWORD otherwise)
    {
        DWORD value = 0, size = sizeof value;
        return RegGetValueW(HKEY_CURRENT_USER, SettingsKey, name, RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS ? value : otherwise;
    }
    void SaveSetting(const wchar_t* name, DWORD value) { RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, name, REG_DWORD, &value, sizeof value); }

    void SaveSettings()
    {
        SaveFields();
        SaveSetting(L"Columns", g_masks[0]);
        SaveSetting(L"ClassicColumns", g_masks[1]);
        SaveSetting(L"Sort", static_cast<DWORD>(g_processes.SortColumn()));
        SaveSetting(L"Descending", g_processes.Descending());
        SaveSetting(L"Tree", g_processes.CurrentView() == View::Tree);
        SaveSetting(L"Style", static_cast<DWORD>(g_look.Is));
        SaveSetting(L"Topmost", g_topmost);
        WINDOWPLACEMENT place{ sizeof place };
        if (g_simple) place = g_full;
        if (g_simple || GetWindowPlacement(g_window, &place)) RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"Window", REG_BINARY, &place, sizeof place);
    }

    void ReadSettings()
    {
        const wchar_t* names[] = { L"Columns", L"ClassicColumns" };
        for (int i = 0; i < 2; i++) g_masks[i] = (ReadSetting(names[i], g_masks[i]) & ((1u << static_cast<int>(Column::Count)) - 1)) | 1; // the name is always there
        g_masks[0] &= ~(1u << static_cast<int>(Column::Status)); // Classic's alone
        ReadFields();
        const DWORD sort = ReadSetting(L"Sort", static_cast<DWORD>(Column::Cpu));
        g_processes.SetSort(sort < static_cast<DWORD>(Column::Count) ? static_cast<Column>(sort) : Column::Cpu, ReadSetting(L"Descending", 1) != 0);
        g_processes.SetView(ReadSetting(L"Tree", 0) ? View::Tree : View::Grouped);
        const DWORD style = ReadSetting(L"Style", 0);
        g_look = LookOf(style < static_cast<DWORD>(Style::Count) ? static_cast<Style>(style) : Style::Classic);
        g_topmost = ReadSetting(L"Topmost", 0) != 0;
        g_processes.OpenGroups();
        wchar_t language[8] = L"";
        DWORD size = sizeof language;
        T::Portuguese = RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS", L"Language", RRF_RT_REG_SZ, nullptr, language, &size) == ERROR_SUCCESS && wcscmp(language, L"pt-BR") == 0;
    }

    // ---------- columns ----------

    /// The name takes the width the others leave. The scroll bar's place is always kept, so nothing moves when it comes or goes.
    void FitColumns()
    {
        if (g_shown.empty()) return; // the window takes its size before it has columns
        RECT r;
        GetWindowRect(g_list, &r);
        r.right -= r.left + GetSystemMetricsForDpi(SM_CXVSCROLL, static_cast<UINT>(g_dpi));
        int others = 0;
        for (size_t i = 1; i < g_shown.size(); i++) others += Px(g_shown[i].Width);
        ListView_SetColumnWidth(g_list, 0, (std::max)(Px(g_shown[0].Width), static_cast<int>(r.right) - others));
        for (size_t i = 1; i < g_shown.size(); i++) ListView_SetColumnWidth(g_list, static_cast<int>(i), Px(g_shown[i].Width));
        InvalidateRect(g_header, nullptr, FALSE);
    }

    void MakeColumns()
    {
        SendMessageW(g_list, WM_SETREDRAW, FALSE, 0);
        while (ListView_DeleteColumn(g_list, 0)) {}
        g_shown.clear();
        for (ColumnInfo c : Columns)
        {
            if (Classic()) c.Width = c.Classic;
            if (!ShowsColumn(c.Is) && c.Is != Column::Name) continue;
            LVCOLUMNW column{ LVCF_TEXT | LVCF_WIDTH | LVCF_FMT, c.Right ? LVCFMT_RIGHT : LVCFMT_LEFT, Px(c.Width), const_cast<wchar_t*>((*c.Name)()) };
            ListView_InsertColumn(g_list, static_cast<int>(g_shown.size()), &column);
            g_shown.push_back(c);
        }
        FitColumns();
        SendMessageW(g_list, WM_SETREDRAW, TRUE, 0);
        InvalidateRect(g_list, nullptr, TRUE);
    }

    void Item(HMENU menu, UINT id, const wchar_t* text, bool checked = false) { AppendMenuW(menu, MF_STRING | (checked ? MF_CHECKED : 0), id, text); }
    void SubMenu(HMENU menu, HMENU inside, const wchar_t* text) { AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(inside), text); }

    void FillColumns(HMENU menu)
    {
        const HMENU sort = CreatePopupMenu();
        for (const ColumnInfo& c : Columns)
        {
            const UINT i = static_cast<UINT>(c.Is);
            if (c.Is == Column::Status && !Classic()) continue; // the others say it after the name
            if (i) Item(menu, IdShow + i, (*c.Name)(), ShowsColumn(c.Is));
            Item(sort, IdSortBy + i, (*c.Name)(), g_processes.SortColumn() == c.Is);
        }
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        SubMenu(menu, sort, T::SortBy());
    }

    void FillOptions(HMENU menu)
    {
        const HMENU style = CreatePopupMenu();
        const T::Pair* names[] = { &T::StyleClassic, &T::StyleRounded, &T::StyleCompact };
        for (UINT i = 0; i < ARRAYSIZE(names); i++) Item(style, IdStyle + i, (*names[i])());
        CheckMenuRadioItem(style, 0, ARRAYSIZE(names) - 1, static_cast<UINT>(g_look.Is), MF_BYPOSITION);
        Item(menu, IdTopmost, T::AlwaysOnTop(), g_topmost);
        SubMenu(menu, style, T::Style());
    }

    void FillView(HMENU menu)
    {
        const bool tree = g_processes.CurrentView() == View::Tree;
        const HMENU columns = CreatePopupMenu();
        FillColumns(columns);
        Item(menu, IdSortNow, T::SortNow());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        Item(menu, IdGrouped, T::Grouped());
        Item(menu, IdTree, T::Tree());
        CheckMenuRadioItem(menu, IdGrouped, IdTree, tree ? IdTree : IdGrouped, MF_BYCOMMAND);
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        Item(menu, IdExpand, T::ExpandAll());
        Item(menu, IdCollapse, T::CollapseAll());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        SubMenu(menu, columns, T::Columns());
    }

    void AdminItem(HMENU menu)
    {
        if (IsElevated()) return;
        Item(menu, IdRestartAdmin, T::RestartAdmin());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
    }

    /// The Classic style's menus are filled as they open, so their marks are always right.
    void FillMenu(HMENU menu)
    {
        if (!menu) return; // any program can send the message this comes from
        for (int i = 0; i < 3; i++)
        {
            if (menu != g_menus[i]) continue;
            while (DeleteMenu(menu, 0, MF_BYPOSITION)) {}
            if (i == 0) { AdminItem(menu); Item(menu, IdExit, T::Exit()); }
            else if (i == 1) FillOptions(menu);
            else if (g_page == Page::Details) Item(menu, IdFields, T::SelectColumns());
            else FillView(menu);
        }
    }

    void PopUp(POINT at, void (*fill)(HMENU))
    {
        const HMENU menu = CreatePopupMenu();
        fill(menu);
        TrackPopupMenu(menu, TPM_RIGHTBUTTON, at.x, at.y, 0, g_window, nullptr); // what is chosen comes as WM_COMMAND
        DestroyMenu(menu);
    }

    // ---------- drawing ----------

    void Fill(HDC dc, const RECT& r, COLORREF color)
    {
        SetBkColor(dc, color);
        ExtTextOutW(dc, 0, 0, ETO_OPAQUE, &r, nullptr, 0, nullptr);
    }

    void Rounded(HDC dc, const RECT& r, int radius, COLORREF fill, COLORREF line)
    {
        SelectObject(dc, GetStockObject(DC_BRUSH)); SelectObject(dc, GetStockObject(DC_PEN));
        SetDCBrushColor(dc, fill); SetDCPenColor(dc, line);
        RoundRect(dc, r.left, r.top, r.right, r.bottom, radius * 2, radius * 2);
    }

    void Write(HDC dc, const std::wstring& text, RECT r, HFONT font, COLORREF color, UINT format = DT_LEFT)
    {
        SelectObject(dc, font);
        SetTextColor(dc, color);
        SetBkMode(dc, TRANSPARENT);
        DrawTextW(dc, text.c_str(), static_cast<int>(text.size()), &r, format | DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX | DT_END_ELLIPSIS);
    }

    int WidthOf(HDC dc, const std::wstring& text, HFONT font)
    {
        SIZE size{};
        SelectObject(dc, font);
        GetTextExtentPoint32W(dc, text.c_str(), static_cast<int>(text.size()), &size);
        return size.cx;
    }

    /// Draws through a bitmap, so nothing blinks.
    template <typename F> void Buffered(HDC dc, const RECT& r, F draw)
    {
        HDC memory = nullptr;
        const HPAINTBUFFER buffer = BeginBufferedPaint(dc, &r, BPBF_COMPATIBLEBITMAP, nullptr, &memory);
        draw(buffer ? memory : dc);
        if (buffer) EndBufferedPaint(buffer, TRUE);
    }

    template <typename F> void PaintWindow(HWND window, F draw)
    {
        PAINTSTRUCT paint;
        RECT r;
        BeginPaint(window, &paint);
        GetClientRect(window, &r);
        Buffered(paint.hdc, r, [&](HDC dc) { draw(dc, r); });
        EndPaint(window, &paint);
    }

    /// The keyboard's frame shows once the keyboard is used, as everywhere in Windows.
    bool ShowsFocus(HWND window) { return Focused(window) && !(SendMessageW(window, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS); }
    void Frame(HDC dc, const RECT& r, COLORREF color)
    {
        SetDCBrushColor(dc, color);
        FrameRect(dc, &r, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    }

    /// A row's little arrow: where it starts.
    int Indent(const Row& row);
    int ArrowAt(const Row& row) { return Classic() ? Px(5) + Px(18) * row.Depth : Indent(row) - Px(4); }
    int Indent(const Row& row) { return Px(12) + Px(18) * (row.Depth + (row.IsGroup || g_processes.CurrentView() == View::Tree ? 0 : 1)); }

    bool Measured(Column c) { return c == Column::Cpu || c == Column::Memory || c == Column::Gpu || c == Column::GpuMemory; }

    /// A line of text with its top at y; right: ending at x.
    void Put(HDC dc, const std::wstring& text, int x, int y, HFONT font, COLORREF color, bool right = false)
    {
        SelectObject(dc, font);
        SetTextColor(dc, color);
        SetBkMode(dc, TRANSPARENT);
        SetTextAlign(dc, right ? TA_RIGHT : TA_LEFT);
        ExtTextOutW(dc, x, y, 0, nullptr, text.c_str(), static_cast<UINT>(text.size()), nullptr);
        SetTextAlign(dc, TA_LEFT);
    }

    void DrawClassicRow(HDC dc, int index, const Row& row, const RECT& all)
    {
        const ProcessList::Node* node = row.IsGroup ? nullptr : &g_processes.Nodes()[row.Node];
        const bool chosen = ListView_GetItemState(g_list, index, LVIS_SELECTED) != 0, hot = index == g_hot && !row.IsGroup;
        const COLORREF back = chosen ? Focused(g_list) ? Press : g_look.Quiet : hot ? Hover : Sheet, ink = node && node->Ended ? Line2 : Ink;
        Fill(dc, all, back);
        int x = all.left;
        for (size_t i = 0; i < g_shown.size(); i++)
        {
            const Column is = g_shown[i].Is;
            RECT cell{ x, all.top, x + ListView_GetColumnWidth(g_list, static_cast<int>(i)), all.bottom };
            x = cell.right;
            if (Measured(is))
            {
                const COLORREF heat = row.IsGroup ? g_look.HeatGroup : g_look.Heat[node->Ended ? 0 : ClassicHeat(is, g_processes.Value(row, is))];
                Fill(dc, cell, chosen || hot ? Mix(heat, back, 70) : heat);
            }
            if (Measured(is) || (i + 1 < g_shown.size() && Measured(g_shown[i + 1].Is))) Fill(dc, { cell.right - 1, cell.top, cell.right, cell.bottom }, g_look.HeatLine);
            if (is != Column::Name)
            {
                InflateRect(&cell, -Px(6), 0);
                if (node) Write(dc, Number(row, is), cell, g_text, ink, g_shown[i].Right ? DT_RIGHT : is == Column::Path ? DT_LEFT | DT_PATH_ELLIPSIS : DT_LEFT);
                continue;
            }
            cell.right -= Px(6);
            RECT part = cell;
            if (!node)
            {
                part.left += Px(10);
                const std::wstring name = NameText(row);
                Write(dc, name, part, g_big, g_look.Group);
                part.left += WidthOf(dc, name, g_big) + Px(6);
                if (row.HasChildren && (!row.Open || index == g_hot) && part.left < part.right) Write(dc, row.Open ? L"\uE70D" : L"\uE76C", part, g_icons, g_look.Group);
                continue;
            }
            part.left += g_simple ? Px(4) - Px(14) : ArrowAt(row);
            part.right = part.left + Px(14);
            if (row.HasChildren) Write(dc, row.Open ? L"\uE70D" : L"\uE76C", part, g_icons, Muted, DT_CENTER);
            part.left += Px(23); part.right = cell.right;
            const auto file = g_files.find(node->Path);
            const int size = Px(16), top = (all.top + all.bottom - size) / 2;
            DrawIconEx(dc, part.left, top, file != g_files.end() && file->second.Icon ? file->second.Icon : NoIcon(), size, size, 0, nullptr, DI_NORMAL);
            part.left += size + Px(6);
            std::wstring name = g_processes.Text(row, Column::Name), after = InTitle(*node) ? L"" : node->Services;
            if (row.HasChildren) name += Fmt(L" (%d)", static_cast<int>(row.Count));
            if (!ShowsColumn(Column::Status) && (node->Ended || node->Suspended)) after += std::wstring(after.empty() ? L"" : L"  ") + (node->Ended ? T::Ended() : T::Suspended());
            Write(dc, name, part, g_text, ink);
            part.left += WidthOf(dc, name, g_text) + Px(8);
            if (part.left < part.right) Write(dc, after, part, g_text, Muted);
        }
        if (ShowsFocus(g_list) && (ListView_GetItemState(g_list, index, LVIS_FOCUSED) & LVIS_FOCUSED)) Frame(dc, all, Accent);
    }

    void DrawRow(HDC dc, int index)
    {
        const auto& rows = g_processes.Rows();
        RECT all;
        if (index < 0 || index >= static_cast<int>(rows.size()) || !ListView_GetItemRect(g_list, index, &all, LVIR_BOUNDS)) return;
        const Row& row = rows[index];
        if (Classic()) { DrawClassicRow(dc, index, row, all); return; }
        const ProcessList::Node* node = row.IsGroup ? nullptr : &g_processes.Nodes()[row.Node];
        const bool chosen = ListView_GetItemState(g_list, index, LVIS_SELECTED) != 0;
        const COLORREF back = chosen ? Press : index == g_hot ? Hover : Sheet;
        const COLORREF ink = node && node->Ended ? Line2 : Ink;
        Fill(dc, all, back);
        int x = all.left;
        for (const ColumnInfo& c : g_shown)
        {
            RECT cell{ x, all.top, x + ListView_GetColumnWidth(g_list, static_cast<int>(&c - g_shown.data())), all.bottom };
            x = cell.right;
            if (c.Is != Column::Name)
            {
                const bool measured = c.Is == Column::Cpu || c.Is == Column::Memory || c.Is == Column::Gpu || c.Is == Column::GpuMemory;
                if (measured && !row.IsGroup)
                {
                    // the busier, the stronger; the chosen row and the one under the mouse show through it
                    const double value = g_processes.Value(row, c.Is);
                    const COLORREF heat = g_look.Heat[node->Ended ? 0 : Heat(c.Is, value)];
                    Fill(dc, cell, chosen || index == g_hot ? Mix(heat, back, 50) : heat);
                }
                if (row.IsGroup) continue;
                InflateRect(&cell, -Px(12), 0);
                const bool quiet = c.Is == Column::User || c.Is == Column::Path;
                Write(dc, Number(row, c.Is), cell, g_text, node->Ended ? Line2 : quiet ? Muted : Ink, c.Right ? DT_RIGHT : c.Is == Column::Path ? DT_LEFT | DT_PATH_ELLIPSIS : DT_LEFT);
                continue;
            }
            cell.right -= Px(8);
            RECT part = cell;
            part.left += Indent(row) - Px(4);
            part.right = part.left + Px(14);
            if (row.HasChildren) Write(dc, row.Open ? L"\uE70D" : L"\uE76C", part, g_icons, Muted);
            part.left += Px(18); part.right = cell.right;
            if (node)
            {
                const auto file = g_files.find(node->Path);
                const int size = Px(16), top = (all.top + all.bottom - size) / 2;
                DrawIconEx(dc, part.left, top, file != g_files.end() && file->second.Icon ? file->second.Icon : NoIcon(), size, size, 0, nullptr, DI_NORMAL);
                part.left += size + Px(8);
            }
            const std::wstring name = row.IsGroup ? GroupName(row.Of) : g_processes.Text(row, Column::Name);
            const HFONT font = !row.IsGroup ? g_text : g_bold;
            Write(dc, name, part, font, row.IsGroup ? g_look.Group : ink);
            part.left += WidthOf(dc, name, font) + Px(6);
            std::wstring after = row.IsGroup || row.HasChildren ? Fmt(L"(%d)", static_cast<int>(row.Count)) : L"";
            if (node && !node->Services.empty() && !InTitle(*node)) after += (after.empty() ? L"" : L"  ") + node->Services;
            if (node && node->Ended) after += std::wstring(after.empty() ? L"" : L"  ") + T::Ended();
            else if (node && node->Suspended) after += std::wstring(after.empty() ? L"" : L"  ") + T::Suspended();
            if (part.left < part.right) Write(dc, after, part, row.IsGroup ? font : g_text, row.IsGroup ? g_look.Group : Muted);
        }
        if (ShowsFocus(g_list) && (ListView_GetItemState(g_list, index, LVIS_FOCUSED) & LVIS_FOCUSED)) Frame(dc, all, Ink);
    }

    void DrawHeader(HDC dc, const RECT& r)
    {
        const bool classic = Classic();
        Fill(dc, r, Sheet);
        POINT mouse;
        GetCursorPos(&mouse);
        ScreenToClient(g_header, &mouse);
        for (size_t i = 0; i < g_shown.size(); i++)
        {
            RECT cell;
            Header_GetItemRect(g_header, static_cast<int>(i), &cell);
            const Column is = g_shown[i].Is;
            const bool on = is == g_processes.SortColumn();
            const bool hot = PtInRect(&cell, mouse) != FALSE;
            if (hot) Fill(dc, cell, Hover);
            if (!classic && i) Fill(dc, { cell.left, cell.top + Px(12), cell.left + 1, cell.bottom - Px(10) }, Line);
            std::wstring total;
            double use = 0;
            if (g_last && g_measured)
            {
                const double memory = g_last->MemoryTotal ? 100.0 * static_cast<double>(g_last->MemoryTotal - g_last->MemoryAvailable) / static_cast<double>(g_last->MemoryTotal) : 0;
                if (is == Column::Cpu || is == Column::Memory || is == Column::Gpu) total = Fmt(L"%.0f%%", use = is == Column::Cpu ? g_last->Cpu : is == Column::Gpu ? g_last->Gpu() : memory);
            }
            if (classic)
            {
                // nearly all of it in use: the name's cell turns red
                if (use >= 90 && !hot) for (LONG y = cell.top; y < cell.bottom; y++) Fill(dc, { cell.left, y, cell.right, y + 1 }, Mix(RGB(48, 18, 10), RGB(116, 40, 20), static_cast<int>(100 * (y - cell.top) / (cell.bottom - cell.top))));
                Fill(dc, { cell.right - 1, cell.top + Px(2), cell.right, cell.bottom }, Line);
                const bool right = g_shown[i].Right;
                if (on) Write(dc, g_processes.Descending() ? L"\uE70D" : L"\uE70E", { cell.left, cell.top + Px(2), right ? cell.left + Px(24) : cell.right, cell.top + Px(12) }, g_icons, Muted, DT_CENTER);
                const int x = right ? cell.right - Px(6) : cell.left + Px(6);
                Put(dc, total, x, cell.top, g_big, Ink, right);
                RECT name{ cell.left + Px(6), cell.top + Px(24), cell.right - Px(6), cell.top + Px(40) };
                Write(dc, (*g_shown[i].Name)(), name, g_text, Muted, right ? DT_RIGHT : DT_LEFT);
                continue;
            }
            // where it is sorted: a small arrow in the middle of the top edge
            if (on) Write(dc, g_processes.Descending() ? L"\uE70D" : L"\uE70E", { cell.left, cell.top + Px(1), cell.right, cell.top + Px(11) }, g_icons, Muted, DT_CENTER);
            InflateRect(&cell, -Px(12), 0);
            const UINT align = g_shown[i].Right ? DT_RIGHT : DT_LEFT;
            RECT top = cell, bottom = cell;
            top.top += Px(8); top.bottom = top.top + Px(20);
            bottom.top = top.bottom; bottom.bottom -= Px(3);
            Write(dc, total, top, g_big, Ink, align);
            Write(dc, (*g_shown[i].Name)(), bottom, g_text, Muted, align);
        }
        Fill(dc, { r.left, r.bottom - 1, r.right, r.bottom }, classic ? Line2 : Line);
    }

    /// GDI+ smooths the few curves and lines there are; it starts with the first of them.
    bool Smoothing()
    {
        static const bool started = [] { ULONG_PTR token; const Gdiplus::GdiplusStartupInput input; return Gdiplus::GdiplusStartup(&token, &input, nullptr) == Gdiplus::Ok; }();
        return started;
    }

    /// A Windows button drawn in the style: a page's tab (Classic: a tab; the others: an item of the rail at the left), one of the two
    /// views, or a plain button.
    LRESULT DrawButton(const NMCUSTOMDRAW& draw)
    {
        if (draw.dwDrawStage != CDDS_PREPAINT) return CDRF_DODEFAULT;
        const HWND button = draw.hdr.hwndFrom;
        const int id = static_cast<int>(draw.hdr.idFrom);
        const int page = static_cast<int>(std::find(std::begin(PageIds), std::end(PageIds), id) - std::begin(PageIds));
        const bool tab = page < Pages, hot = (draw.uItemState & CDIS_HOT) != 0, off = (draw.uItemState & CDIS_DISABLED) != 0, on = Button_GetCheck(button) == BST_CHECKED;
        wchar_t text[64];
        GetWindowTextW(button, text, ARRAYSIZE(text));
        Buffered(draw.hdc, draw.rc, [&](HDC dc)
        {
            RECT r = draw.rc;
            Fill(dc, r, Win);
            if (tab && Classic())
            {
                // the chosen one is a little larger (Place) and joins the page under it
                Fill(dc, r, on ? Sheet : hot ? Hover : g_look.Control);
                Fill(dc, { r.left, r.top, r.right, r.top + 1 }, Line);
                if (on || page == 0) Fill(dc, { r.left, r.top, r.left + 1, r.bottom }, Line);
                if (on || page + 1 != static_cast<int>(g_page)) Fill(dc, { r.right - 1, r.top, r.right, r.bottom }, Line);
                if (!on) Fill(dc, { r.left, r.bottom - 1, r.right, r.bottom }, Line);
                Put(dc, text, r.left + Px(on ? 8 : page == static_cast<int>(g_page) + 1 ? 4 : 6), r.top + Px(3), g_text, Ink);
            }
            else if (id == IdFewer || id == IdMonitor)
            {
                const int middle = (r.top + r.bottom) / 2, size = Px(id == IdFewer ? 19 : 16), left = r.left + Px(4);
                if (Smoothing())
                {
                    Gdiplus::Graphics graphics(dc);
                    graphics.SetSmoothingMode(Gdiplus::SmoothingModeAntiAlias);
                    const auto pen = [](COLORREF c, float width) { return Gdiplus::Pen(Gdiplus::Color(255, GetRValue(c), GetGValue(c), GetBValue(c)), width * static_cast<float>(g_dpi) / 96); };
                    const float x = static_cast<float>(left) + 0.5f, y = static_cast<float>(middle - size / 2 - (id == IdFewer ? Px(2) : 0)) + 0.5f, wide = static_cast<float>(size - 1), unit = wide / 18;
                    const Gdiplus::Pen ring = pen(hot ? Ink : Muted, 1);
                    graphics.DrawEllipse(&ring, x, y, wide, wide);
                    if (id == IdFewer)
                    {
                        const float up = g_simple ? -1.0f : 1.0f, cx = x + wide / 2, cy = y + wide / 2;
                        const Gdiplus::PointF arrow[] = { { cx - 4 * unit, cy + 2 * unit * up }, { cx, cy - 2 * unit * up }, { cx + 4 * unit, cy + 2 * unit * up } };
                        graphics.DrawLines(&ring, arrow, 3);
                    }
                    else // a gauge
                    {
                        const Gdiplus::Pen needle = pen(g_look.Graph[3], 2);
                        graphics.DrawLine(&needle, x + 5 * unit, y + 5 * unit, x + 11 * unit, y + 12 * unit);
                    }
                }
                Put(dc, text, r.left + Px(id == IdFewer ? 30 : 26), middle - Px(8), g_text, id == IdMonitor ? Accent : Ink);
            }
            else if (tab)
            {
                if (on || hot) Rounded(dc, r, Px(g_look.Radius), on ? Control : Hover, on ? Control : Hover);
                const int middle = (r.top + r.bottom) / 2;
                if (on) Rounded(dc, { r.left, middle - Px(8), r.left + Px(3), middle + Px(8) }, Px(1), Accent, Accent);
                RECT icon{ r.left, r.top, r.left + Px(40), r.bottom };
                const wchar_t* const icons[Pages] = { L"\uE8FD", L"\uE9D9", L"\uE7E8", L"\uE8A5" };
                Write(dc, icons[page], icon, g_rail, on ? Accent : Ink, DT_CENTER);
                if (r.right - r.left > Px(48)) Write(dc, text, { icon.right + Px(4), r.top, r.right, r.bottom }, on ? g_bold : g_text, Ink);
            }
            else if (id == IdAct && Classic())
            {
                Fill(dc, r, off ? RGB(30, 30, 30) : hot ? Press : RGB(51, 51, 51));
                Frame(dc, r, off ? Line : hot ? Accent : RGB(112, 112, 112));
                Write(dc, text, r, g_text, off ? Line2 : Ink, DT_CENTER);
            }
            else
            {
                Rounded(dc, r, Px(g_look.Radius), on ? Accent : hot ? Hover : Control, on ? Accent : Line);
                Write(dc, text, r, g_text, on ? g_look.OnAccent : off ? Line2 : Ink, DT_CENTER);
            }
            if (ShowsFocus(button))
            {
                InflateRect(&r, -Px(3), -Px(3));
                Frame(dc, r, on && !tab ? g_look.OnAccent : Ink);
            }
        });
        return CDRF_SKIPDEFAULT;
    }

    /// The texts: Windows' plain ones, so a screen reader calls them texts (an owner-drawn one is an image to it), painted here.
    LRESULT CALLBACK TextProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR id, DWORD_PTR)
    {
        if (message == WM_ERASEBKGND) return 1;
        if (message == WM_SETTEXT) return DefWindowProcW(window, message, wParam, lParam); // kept, without the static's own light painting at once
        if (message != WM_PAINT) return DefSubclassProc(window, message, wParam, lParam);
        wchar_t text[1024];
        GetWindowTextW(window, text, ARRAYSIZE(text));
        PaintWindow(window, [&](HDC dc, RECT r)
        {
            Fill(dc, r, Raise);
            if (!Classic()) Fill(dc, { r.left, r.top, r.right, r.top + 1 }, Line); // Classic's goes across the window (PaintFrame)
            r.top++;
            if (id == IdStrip) { r.right -= Px(12); Write(dc, text, r, g_small, g_paused ? Warn : Muted, DT_RIGHT); return; }
            // the process chosen: its name with its services after it, then its number, user and path
            r.left += Px(Classic() ? 0 : 12);
            const std::wstring all = text;
            const size_t first = all.find(L'\n'), second = first == std::wstring::npos ? first : all.find(L'\n', first + 1);
            if (first == std::wstring::npos) { Write(dc, all, r, g_text, Muted); return; }
            const int middle = (r.top + r.bottom) / 2;
            RECT top{ r.left, r.top + Px(3), r.right, middle }, bottom{ r.left, middle, r.right, r.bottom - Px(3) };
            Write(dc, all.substr(0, first), top, g_bold, Ink);
            if (second != std::wstring::npos)
            {
                top.left += WidthOf(dc, all.substr(0, first), g_bold) + Px(10);
                Write(dc, all.substr(second + 1), top, g_text, Muted);
            }
            Write(dc, all.substr(first + 1, second == std::wstring::npos ? second : second - first - 1), bottom, g_text, Muted, DT_PATH_ELLIPSIS);
        });
        return 0;
    }

    // ---------- performance ----------

    std::wstring BitsText(double bits) { return bits >= 1e9 ? Fmt(L"%.1f Gbps", bits / 1e9) : bits >= 1e6 ? Fmt(L"%.1f Mbps", bits / 1e6) : Fmt(L"%.0f Kbps", bits / 1e3); }
    std::wstring RateText(double bytes) { return bytes >= 1048576 ? Fmt(L"%.1f MB/s", bytes / 1048576) : Fmt(L"%.0f KB/s", bytes / 1024); }
    /// Three figures at most, in the unit that suits it.
    std::wstring SizeText(uint64_t bytes)
    {
        double value = static_cast<double>(bytes) / 1024;
        const wchar_t* units[] = { L"KB", L"MB", L"GB", L"TB" };
        size_t unit = 0;
        for (; value >= 1000 && unit + 1 < ARRAYSIZE(units); unit++) value /= 1024;
        return Fmt(value < 10 && unit ? L"%.1f %s" : L"%.0f %s", value, units[unit]);
    }
    std::wstring GigaText(uint64_t bytes) { return Fmt(L"%.1f GB", static_cast<double>(bytes) / (1024.0 * 1024 * 1024)); }

    /// The next round number over the busiest second shown (steps: 1, 2, 5, 10...), from least up.
    double RoundTop(const std::vector<double>& a, const std::vector<double>& b, double least)
    {
        for (const auto* line : { &a, &b }) for (const double v : *line) least = (std::max)(least, v);
        const double top = std::pow(10, std::ceil(std::log10(least)));
        for (const double part : { 0.2, 0.5 }) if (least <= top * part) return top * part;
        return top;
    }

    void Add(std::vector<double>& line, double value)
    {
        line.push_back(value);
        if (line.size() > Seconds) line.erase(line.begin());
    }

    Resource& Measure(const std::wstring& key, const std::wstring& title, const std::wstring& subtitle, double value, const std::wstring& now, const std::wstring& unit, const std::wstring& top, std::vector<std::pair<std::wstring, std::wstring>> stats)
    {
        auto found = std::find_if(g_resourceList.begin(), g_resourceList.end(), [&](const Resource& r) { return r.Key == key; });
        if (found == g_resourceList.end()) { g_resourceList.push_back({ key }); found = g_resourceList.end() - 1; }
        Resource& r = *found;
        r.Title = title; r.Subtitle = subtitle; r.Now = now; r.Unit = unit; r.Top = top; r.Stats = std::move(stats); r.Seen = true;
        r.Tick++;
        Add(r.History, value);
        if (key.starts_with(L"net:")) r.Top = BitsText(r.Max = RoundTop(r.History, {}, 1e5)); // no top of its own
        return r;
    }

    void MeasureAll(const Sample& s)
    {
        if (!s.Measured || s.Early) return;
        for (Resource& r : g_resourceList) r.Seen = false;
        const ULONGLONG up = GetTickCount64() / 1000;
        const auto percent = [](double value) { return Fmt(L"%.0f%%", value); };
        const std::wstring none = L"\u2013", speed = s.Mhz > 0 ? Fmt(L"%.2f GHz", s.Mhz / 1000) : none, uptime = Fmt(L"%llu:%02llu:%02llu:%02llu", up / 86400, up / 3600 % 24, up / 60 % 60, up % 60);
        Resource& cpu = Measure(L"cpu", T::Cpu(), s.CpuName, s.Cpu, FormatPercent(s.Cpu), Fmt(T::PercentUse()), L"100%",
            { { T::Utilization(), FormatPercent(s.Cpu) }, { T::Speed(), s.Mhz > 0 ? Fmt(L"%.2f GHz", s.Mhz / 1000) : L"\u2013" }, { T::Processes(), std::to_wstring(s.Count) }, { T::Threads(), std::to_wstring(s.Threads) },
              { T::UpTime(), Fmt(L"%llu:%02llu:%02llu", up / 3600, up / 60 % 60, up % 60) } });
        const Machine& pc = s.Pc;
        cpu.Side = percent(s.Cpu) + L"  " + speed;
        cpu.Rows = { { { T::Utilization(), percent(s.Cpu) }, { T::Speed(), speed } }, { { T::Processes(), std::to_wstring(s.Count) }, { T::Threads(), std::to_wstring(s.Threads) }, { T::Handles(), std::to_wstring(s.Handles) } }, { { T::UpTime(), uptime } } };
        cpu.Pairs = { { T::BaseSpeed(), Fmt(L"%.2f GHz", pc.BaseMhz / 1000) }, { T::Sockets(), std::to_wstring(pc.Sockets) }, { T::Cores(), std::to_wstring(pc.Cores) }, { T::Logical(), std::to_wstring(pc.Logical) }, { T::Virtualization(), pc.Virtualization ? T::Enabled() : T::Disabled() } };
        for (int i = 0; i < 3; i++) if (pc.Cache[i]) cpu.Pairs.emplace_back(Fmt(T::CacheN(), i + 1), SizeText(pc.Cache[i]));
        const uint64_t used = s.MemoryTotal - s.MemoryAvailable;
        Resource& memory = Measure(L"memory", T::Memory(), GigaText(s.MemoryTotal), s.MemoryTotal ? 100.0 * static_cast<double>(used) / static_cast<double>(s.MemoryTotal) : 0, GigaText(used), T::MemoryUse(), GigaText(s.MemoryTotal),
            { { T::InUse(), GigaText(used) }, { T::Available(), GigaText(s.MemoryAvailable) }, { T::Committed(), GigaText(s.Committed) + L" / " + GigaText(s.CommitLimit) }, { T::Cached(), GigaText(s.Cached) } });
        const std::wstring total = GigaText(s.MemoryTotal), kind = pc.Installed ? GigaText(pc.Installed) : total;
        const auto bare = [](std::wstring text) { return text.substr(0, text.find(L' ')); }; // "7.8/15.9 GB"
        memory.Subtitle = kind + (pc.Modules.Type.empty() ? L"" : L" " + pc.Modules.Type);
        memory.Side = bare(GigaText(used)) + L"/" + total + Fmt(L" (%.0f%%)", s.MemoryTotal ? 100.0 * static_cast<double>(used) / static_cast<double>(s.MemoryTotal) : 0);
        memory.Rows = { { { T::InUse(), GigaText(used) }, { T::Available(), GigaText(s.MemoryAvailable) } }, { { T::Committed(), bare(GigaText(s.Committed)) + L"/" + GigaText(s.CommitLimit) }, { T::Cached(), GigaText(s.Cached) } }, { { T::PagedPool(), SizeText(s.Paged) }, { T::NonpagedPool(), SizeText(s.Nonpaged) } } };
        memory.Pairs.clear();
        if (pc.Modules.Speed) memory.Pairs.emplace_back(T::MemorySpeed(), Fmt(L"%d MT/s", pc.Modules.Speed));
        if (pc.Modules.Slots) memory.Pairs.emplace_back(T::Slots(), Fmt(T::SlotsOf(), pc.Modules.Used, pc.Modules.Slots));
        if (!pc.Modules.Form.empty()) memory.Pairs.emplace_back(T::FormFactor(), pc.Modules.Form);
        if (pc.Installed > s.MemoryTotal) memory.Pairs.emplace_back(T::Reserved(), SizeText(pc.Installed - s.MemoryTotal));
        memory.Title2 = T::Composition();
        if (s.MemoryTotal)
        {
            // in use, changed and not written yet, kept in case it is wanted again, free
            const double all = static_cast<double>(s.MemoryTotal), changed = static_cast<double>((std::min)(s.Modified, used)), unused = static_cast<double>((std::min)(s.Free, s.MemoryAvailable));
            memory.Parts = { (static_cast<double>(used) - changed) / all, changed / all, (static_cast<double>(s.MemoryAvailable) - unused) / all, unused / all };
        }
        int card = 0;
        for (const GpuCard& c : s.Counted ? s.Cards : std::vector<GpuCard>()) // no answer from the counters is not a card at rest
        {
            std::vector<std::pair<std::wstring, std::wstring>> stats{ { T::Utilization(), FormatPercent(c.Use) }, { T::GpuMemory(), GigaText(c.Used) + L" / " + GigaText(c.Memory) } };
            if (c.Celsius > 0) stats.emplace_back(T::Temperature(), Fmt(L"%.0f \u00B0C", c.Celsius));
            Resource& r = Measure(L"gpu:" + std::to_wstring(c.Luid), T::Gpu(), c.Name, c.Use, FormatPercent(c.Use), Fmt(T::PercentUse()), L"100%", std::move(stats));
            r.Side = percent(c.Use) + (c.Celsius > 0 ? Fmt(L"  (%.0f \u00B0C)", c.Celsius) : L"");
            r.Number = Fmt(T::GpuN(), card++);
            r.Rows = { { { T::Utilization(), percent(c.Use) }, { T::DedicatedNow(), bare(GigaText(c.Used)) + L"/" + GigaText(c.Memory) } } };
            if (c.Celsius > 0) r.Rows.push_back({ { T::Temperature(), Fmt(L"%.0f \u00B0C", c.Celsius) } });
            r.Title2 = T::DedicatedMemory(); r.Top2 = GigaText(c.Memory); r.Max2 = (std::max)(1.0, static_cast<double>(c.Memory));
            Add(r.Solid, static_cast<double>(c.Used));
        }
        for (const Disk& d : s.Disks)
        {
            Resource& r = Measure(L"disk:" + std::to_wstring(d.Number), Fmt(T::DiskN(), d.Number) + (d.Letters.empty() ? L"" : L" (" + d.Letters + L")"), d.Model, d.Active, FormatPercent(d.Active), T::ActiveTime(), L"100%",
                { { T::ActiveTime(), FormatPercent(d.Active) }, { T::Read(), RateText(d.Read) }, { T::Write(), RateText(d.Write) }, { T::Response(), Fmt(L"%.1f ms", d.Response) } });
            r.Side = percent(d.Active);
            r.Rows = { { { T::ActiveTime(), percent(d.Active) }, { T::AverageResponse(), Fmt(L"%.1f ms", d.Response) } }, { { T::ReadSpeed(), RateText(d.Read), 1 }, { T::WriteSpeed(), RateText(d.Write), 2 } } };
            r.Pairs = { { T::Capacity(), SizeText(d.Capacity) }, { T::SystemDisk(), d.System ? T::Yes() : T::No() } };
            if (d.Formatted) r.Pairs.insert(r.Pairs.begin() + 1, { T::Formatted(), SizeText(d.Formatted) });
            if (!d.Type.empty()) r.Pairs.emplace_back(T::DiskType(), d.Type);
            Add(r.Solid, d.Read); Add(r.Dashed, d.Write);
            constexpr double Kilo = 1024;
            r.Max2 = RoundTop(r.Solid, r.Dashed, 100 * Kilo);
            r.Max2 = r.Max2 < 1000 * Kilo ? std::ceil(r.Max2 / Kilo / 100) * 100 * Kilo : std::ceil(r.Max2 / Kilo / Kilo) * Kilo * Kilo; // round in its own unit
            r.Title2 = T::TransferRate(); r.Top2 = RateText(r.Max2);
        }
        for (const Network& n : s.Networks)
        {
            Resource& r = Measure(L"net:" + std::to_wstring(n.Luid), n.Name, n.Adapter, n.Send + n.Receive, BitsText(n.Send + n.Receive), T::Throughput(), L"",
                { { T::Send(), BitsText(n.Send) }, { T::Receive(), BitsText(n.Receive) }, { T::LinkSpeed(), BitsText(n.Link) } });
            r.Side = std::wstring(T::SideSend()) + L" " + BitsText(n.Send) + L"  " + T::SideReceive() + L" " + BitsText(n.Receive);
            r.Rows = { { { T::Send(), BitsText(n.Send), 2 } }, { { T::Receive(), BitsText(n.Receive), 1 } } };
            r.Pairs = { { T::AdapterName(), n.Name } };
            if (!n.Type.empty()) r.Pairs.emplace_back(T::ConnectionType(), n.Type);
            if (!n.V4.empty()) r.Pairs.emplace_back(Fmt(T::Address(), 4), n.V4);
            if (!n.V6.empty()) r.Pairs.emplace_back(Fmt(T::Address(), 6), n.V6);
            Add(r.Solid, n.Receive); Add(r.Dashed, n.Send);
        }
        if (s.Counted) std::erase_if(g_resourceList, [](const Resource& r) { return !r.Seen; }); // unplugged (never while the counters don't answer)

        const auto rank = [](const Resource& r) { return r.Key == L"cpu" ? 0 : r.Key == L"memory" ? 1 : r.Key.starts_with(L"disk:") ? 2 : r.Key.starts_with(L"net:") ? 3 : 4; };
        std::stable_sort(g_resourceList.begin(), g_resourceList.end(), [&](const Resource& a, const Resource& b) { return rank(a) < rank(b); });

        // the side list: rebuilt only when what is in it changed
        const int count = ListBox_GetCount(g_resources);
        bool same = count == static_cast<int>(g_resourceList.size());
        for (int i = 0; same && i < count; i++)
        {
            wchar_t text[300] = L"";
            if (ListBox_GetTextLen(g_resources, i) < static_cast<int>(ARRAYSIZE(text))) ListBox_GetText(g_resources, i, text);
            same = g_resourceList[i].Title == text;
        }
        if (!same)
        {
            SetWindowRedraw(g_resources, FALSE);
            ListBox_ResetContent(g_resources);
            int chosen = 0;
            for (size_t i = 0; i < g_resourceList.size(); i++)
            {
                ListBox_AddString(g_resources, g_resourceList[i].Title.c_str());
                if (g_resourceList[i].Key == g_resource) chosen = static_cast<int>(i);
            }
            ListBox_SetCurSel(g_resources, chosen);
            g_resource = g_resourceList[chosen].Key;
            SetWindowRedraw(g_resources, TRUE);
        }
        if (g_page == Page::Performance)
        {
            InvalidateRect(g_resources, nullptr, FALSE);
            InvalidateRect(g_chart, nullptr, FALSE);
        }
    }

    const Resource* ChosenResource()
    {
        for (const Resource& r : g_resourceList) if (r.Key == g_resource) return &r;
        return nullptr;
    }

    COLORREF ColorOf(const Resource& r) { return g_look.Graph[r.Key == L"memory" ? 1 : r.Key.starts_with(L"disk:") ? 2 : r.Key.starts_with(L"net:") ? 3 : r.Key.starts_with(L"gpu:") ? 4 : 0]; }

    /// The last minute as a line, the newest second at the right edge. GDI+ smooths it: a
    /// few lines a second don't pay for the tens of megabytes a Direct2D device takes. under: what fills the space below it, or nothing.
    void DrawLine(Gdiplus::Graphics& graphics, const RECT& r, const std::vector<double>& history, double max, size_t span, const Gdiplus::Pen& pen, const Gdiplus::Brush* under, float inset)
    {
        const auto width = static_cast<float>(r.right - r.left), height = static_cast<float>(r.bottom - r.top);
        const size_t count = (std::min)(history.size(), span);
        const auto value = [&](size_t i) { return history[history.size() - count + i]; }; // from the oldest shown
        if (count < 2) return;
        std::vector<Gdiplus::PointF> line;
        for (size_t i = 0; i < count; i++)
            line.emplace_back(static_cast<float>(r.right) - static_cast<float>(count - 1 - i) * width / static_cast<float>(span - 1),
                              static_cast<float>(r.bottom) - inset - static_cast<float>(std::clamp(value(i) / max, 0.0, 1.0)) * (height - 2 * inset));
        if (under)
        {
            std::vector<Gdiplus::PointF> area = line;
            area.emplace_back(line.back().X, static_cast<float>(r.bottom));
            area.emplace_back(line.front().X, static_cast<float>(r.bottom));
            graphics.FillPolygon(under, area.data(), static_cast<INT>(area.size()));
        }
        graphics.DrawLines(&pen, line.data(), static_cast<INT>(line.size()));
    }

    void DrawHistory(HDC dc, const RECT& r, const Resource& resource, bool big)
    {
        const COLORREF color = ColorOf(resource);
        const COLORREF paper = g_look.Dark ? Mix(Sheet, RGB(0, 0, 0), 30) : RGB(255, 255, 255);
        Rounded(dc, r, big ? Px(g_look.Radius) : g_look.Radius ? Px(3) : 0, paper, Mix(paper, color, 60));
        if (!Smoothing()) return;
        if (big)
        {
            const COLORREF grid = Mix(paper, color, g_look.Dark ? 18 : 15);
            for (int i = 1; i < 10; i++) { const LONG y = r.top + (r.bottom - r.top) * i / 10; Fill(dc, { r.left + 1, y, r.right - 1, y + 1 }, grid); }
            for (int i = 1; i < 20; i++) { const LONG x = r.left + (r.right - r.left) * i / 20; Fill(dc, { x, r.top + 1, x + 1, r.bottom - 1 }, grid); }
        }
        Gdiplus::Graphics graphics(dc);
        graphics.SetSmoothingMode(Gdiplus::SmoothingModeAntiAlias);
        graphics.SetClip(Gdiplus::Rect(r.left + 1, r.top + 1, r.right - r.left - 2, r.bottom - r.top - 2));
        const Gdiplus::Pen pen(Gdiplus::Color(255, GetRValue(color), GetGValue(color), GetBValue(color)), big ? 1.6f * static_cast<float>(g_dpi) / 96 : 1.2f);
        const Gdiplus::SolidBrush under(Gdiplus::Color(g_look.Dark ? 60 : 38, GetRValue(color), GetGValue(color), GetBValue(color)));
        DrawLine(graphics, r, resource.History, resource.Max, big ? Seconds : Seconds / 2, pen, &under, 2);
    }

    // the Classic style's page: every place is measured, in 96ths of an inch

    /// A chart: its frame, the grid that moves with the line (big), and one or two lines (dashed: sent, written).
    void DrawClassicHistory(HDC dc, const RECT& r, COLORREF color, const std::vector<double>& solid, const std::vector<double>* dashed, double max, unsigned tick, bool big)
    {
        Fill(dc, r, Sheet);
        const LONG wide = r.right - r.left - 1, high = r.bottom - r.top - 1;
        const COLORREF grid = Mix(Sheet, color, 24);
        if (big)
        {
            for (int i = 1; i < 10; i++) { const LONG y = r.top + high * i / 10; Fill(dc, { r.left, y, r.right, y + 1 }, grid); }
            for (int i = 0; i < 20; i++) { const LONG x = r.left + wide * (i * 3 + 2 - static_cast<int>(tick % 3)) / 60; Fill(dc, { x, r.top, x + 1, r.bottom }, grid); }
        }
        if (Smoothing())
        {
            Gdiplus::Graphics graphics(dc);
            graphics.SetSmoothingMode(Gdiplus::SmoothingModeAntiAlias);
            graphics.SetClip(Gdiplus::Rect(r.left, r.top, wide + 1, high + 1));
            const Gdiplus::Color c(255, GetRValue(color), GetGValue(color), GetBValue(color));
            const float width = static_cast<float>(g_dpi) / 96;
            Gdiplus::Pen pen(c, width), broken(c, width);
            const Gdiplus::REAL dash[] = { 3, 2 };
            broken.SetDashPattern(dash, 2);
            const Gdiplus::SolidBrush under(Gdiplus::Color(44, c.GetR(), c.GetG(), c.GetB()));
            const RECT inside{ r.left, r.top, r.right - 1, r.bottom - 1 };
            DrawLine(graphics, inside, solid, max, Seconds, pen, &under, 0);
            if (dashed) DrawLine(graphics, inside, *dashed, max, Seconds, broken, nullptr, 0);
        }
        Frame(dc, r, color);
    }

    void DrawClassicResource(HDC dc, const RECT& r, const Resource& resource, UINT state)
    {
        if (state & ODS_SELECTED) Fill(dc, r, state & ODS_FOCUS ? Press : g_look.Quiet);
        else if (state & ODS_HOTLIGHT) Fill(dc, r, Hover);
        const bool net = !resource.Dashed.empty() && resource.Title2.empty();
        const RECT chart{ r.left + Px(10), r.top + Px(10), r.left + Px(70), r.top + Px(50) };
        DrawClassicHistory(dc, chart, ColorOf(resource), net ? resource.Solid : resource.History, net ? &resource.Dashed : nullptr, resource.Max, 0, false);
        RECT text{ r.left + Px(80), r.top + Px(5), r.right - Px(4), r.top + Px(27) };
        Write(dc, resource.Number.empty() ? resource.Title : resource.Number, text, g_big, Ink);
        text.top = r.top + Px(26); text.bottom = r.top + Px(42);
        Write(dc, resource.Side, text, g_text, Ink);
        if ((state & ODS_FOCUS) && !(state & ODS_NOFOCUSRECT)) Frame(dc, r, Ink);
    }

    void DrawClassicChart(HDC dc, const RECT& page, const Resource& resource)
    {
        const COLORREF color = ColorOf(resource);
        const int left = page.left + Px(26), right = page.right - Px(24), rows = static_cast<int>(resource.Rows.size());
        // a short window keeps the numbers and gives up the second chart
        const auto roomFor = [&](int more) { return page.bottom - Px(37) - rows * Px(51) - more; };
        const int wanted = !resource.Parts.empty() ? Px(90) : !resource.Title2.empty() ? Px(104) : 0;
        const bool roomy = roomFor(wanted) >= page.top + Px(135), net = !resource.Dashed.empty() && resource.Title2.empty(), second = roomy && wanted, bar = second && !resource.Parts.empty();
        if (ShowsFocus(g_chart)) Frame(dc, page, Accent);
        const std::wstring& title = resource.Number.empty() ? resource.Title : resource.Number;
        Put(dc, title, left - Px(2), page.top + Px(15), g_huge, Ink);
        const RECT what{ left + WidthOf(dc, title, g_huge) + Px(16), page.top + Px(29), right, page.top + Px(51) };
        if (what.left < what.right) Write(dc, resource.Subtitle, what, g_big, Ink, DT_RIGHT);
        Put(dc, resource.Unit, left, page.top + Px(58), g_caption, Muted);
        Put(dc, resource.Top, right, page.top + Px(58), g_caption, Muted, true);

        // from the bottom up: the numbers, the second chart, and the first takes the rest
        RECT chart{ left, page.top + Px(74), right, (std::max)(page.top + Px(135), roomFor(second ? wanted : 0)) };
        DrawClassicHistory(dc, chart, color, net ? resource.Solid : resource.History, net ? &resource.Dashed : nullptr, resource.Max, resource.Tick, true);
        const auto time = [&](int y) { Put(dc, T::LastMinute(), left, y, g_caption, Muted); Put(dc, L"0", right, y, g_caption, Muted, true); };
        time(chart.bottom + Px(2));
        int bottom = chart.bottom;
        if (second)
        {
            Put(dc, resource.Title2, left, bottom + Px(20), g_caption, Muted);
            Put(dc, resource.Top2, right, bottom + Px(20), g_caption, Muted, true);
            const RECT box{ left, bottom + Px(bar ? 39 : 37), right, bottom + Px(bar ? 91 : 104) };
            bottom = box.bottom;
            if (!bar) { DrawClassicHistory(dc, box, color, resource.Solid, resource.Dashed.empty() ? nullptr : &resource.Dashed, resource.Max2, resource.Tick, true); time(bottom + Px(2)); }
            else
            {
                Fill(dc, box, Sheet);
                const COLORREF inside[] = { Mix(Sheet, color, 22), Mix(Sheet, color, 38), Sheet, Sheet };
                double at = 0;
                for (size_t i = 0; i < resource.Parts.size(); i++)
                {
                    const LONG from = box.left + static_cast<LONG>(at * (box.right - box.left)), to = box.left + static_cast<LONG>((at += resource.Parts[i]) * (box.right - box.left));
                    Fill(dc, { from, box.top, to, box.bottom }, inside[i]);
                    if (i) Fill(dc, { from, box.top, from + 1, box.bottom }, Mix(Sheet, color, 60));
                }
                Frame(dc, box, color);
            }
        }

        // the large numbers, each as wide as it needs, and the pairs at the right of the widest row
        const int numbers = bottom + Px(bar ? 24 : 25);
        int most = left;
        for (int i = 0; i < rows; i++)
        {
            int x = left;
            const int y = numbers + i * Px(51);
            for (const Stat& stat : resource.Rows[i])
            {
                if (stat.Mark == 1) Fill(dc, { x, y + Px(4), x + Px(2), y + Px(44) }, color);
                for (int dash = 0; stat.Mark == 2 && dash < 7; dash++) Fill(dc, { x, y + Px(4 + dash * 6), x + Px(2), y + Px(7 + dash * 6) }, color);
                const int in = stat.Mark ? Px(8) : 0;
                Put(dc, stat.Name, x + in, y, g_text, Muted);
                Put(dc, stat.Value, x + in, y + Px(15), g_value, Ink);
                x += in + (std::max)(WidthOf(dc, stat.Name, g_text), WidthOf(dc, stat.Value, g_value));
                most = (std::max)(most, x);
                x += Px(20);
            }
        }
        int names = 0;
        for (const auto& [name, value] : resource.Pairs) names = (std::max)(names, WidthOf(dc, name, g_text));
        const bool fits = most + Px(12) + names + Px(14) + Px(48) <= right; // a narrow window has no room for them
        for (size_t i = 0; fits && i < resource.Pairs.size(); i++)
        {
            const int y = numbers + static_cast<int>(i) * Px(18), x = most + Px(12);
            Put(dc, resource.Pairs[i].first, x, y, g_text, Muted);
            const RECT value{ x + names + Px(14), y, right, y + Px(16) };
            if (value.left < value.right) Write(dc, resource.Pairs[i].second, value, g_text, Ink);
        }
    }

    void DrawResource(const DRAWITEMSTRUCT& item)
    {
        if (item.itemID >= g_resourceList.size()) return;
        const Resource& resource = g_resourceList[item.itemID];
        Buffered(item.hDC, item.rcItem, [&](HDC dc)
        {
            RECT r = item.rcItem;
            Fill(dc, r, Sheet);
            if (Classic()) { DrawClassicResource(dc, r, resource, item.itemState); return; }
            InflateRect(&r, -Px(6), -Px(1));
            const bool focus = (item.itemState & ODS_FOCUS) && !(item.itemState & ODS_NOFOCUSRECT);
            if (item.itemState & ODS_SELECTED) Rounded(dc, r, Px(g_look.Radius), Press, focus ? Ink : Press);
            const RECT chart{ r.left + Px(8), r.top + Px(8), r.left + Px(72), r.bottom - Px(8) };
            DrawHistory(dc, chart, resource, false);
            RECT text{ chart.right + Px(10), chart.top, r.right - Px(6), (chart.top + chart.bottom) / 2 };
            Write(dc, resource.Title, text, g_bold, Ink);
            OffsetRect(&text, 0, text.bottom - text.top);
            Write(dc, resource.Now, text, g_small, Muted);
        });
    }

    void DrawChart(HDC dc, RECT r)
    {
        Fill(dc, r, Sheet);
        const Resource* resource = ChosenResource();
        if (!resource) return;
        if (Classic()) { DrawClassicChart(dc, r, *resource); return; }
        if (ShowsFocus(g_chart)) Frame(dc, r, Ink);
        InflateRect(&r, -Px(20), -Px(12));
        // the name at the left, what it is at the right, then what is measured and its highest line
        RECT top{ r.left, r.top, r.right, r.top + Px(34) };
        Write(dc, resource->Title, top, g_huge, Ink);
        top.left += WidthOf(dc, resource->Title, g_huge) + Px(24);
        if (top.left < top.right) Write(dc, resource->Subtitle, top, g_big, Ink, DT_RIGHT);
        const RECT above{ r.left, top.bottom + Px(4), r.right, top.bottom + Px(22) };
        Write(dc, resource->Unit, above, g_small, Muted);
        Write(dc, resource->Top, above, g_small, Muted, DT_RIGHT);
        const int stats = Px(52), caption = Px(20), count = static_cast<int>(resource->Stats.size());
        const int across = (std::max)(1, static_cast<int>(r.right - r.left) / Px(150)), lines = (count + across - 1) / across;
        const RECT chart{ r.left, above.bottom + Px(2), r.right, (std::max)(above.bottom + Px(80), r.bottom - lines * stats - caption - Px(4)) };
        DrawHistory(dc, chart, *resource, true);
        const RECT under{ r.left, chart.bottom, r.right, chart.bottom + caption };
        Write(dc, T::LastMinute(), under, g_small, Muted);
        Write(dc, L"0", under, g_small, Muted, DT_RIGHT);
        for (int i = 0; i < count; i++)
        {
            RECT line{ r.left + i % across * Px(150), under.bottom + Px(4) + i / across * stats, 0, 0 };
            line.right = line.left + Px(144); line.bottom = line.top + Px(18);
            Write(dc, resource->Stats[i].first, line, g_small, Muted);
            line.top = line.bottom; line.bottom += Px(24);
            Write(dc, resource->Stats[i].second, line, g_big, Ink);
        }
    }

    /// The chart's page in words, for a screen reader: asked for when it is read, so it is always the current second.
    std::wstring ChartText()
    {
        const Resource* r = ChosenResource();
        if (!r) return L"";
        std::wstring text = r->Title + L", " + r->Subtitle + L", " + r->Now;
        if (Classic())
        {
            for (const auto& row : r->Rows) for (const Stat& stat : row) text += L". " + stat.Name + L": " + stat.Value;
            for (const auto& [name, value] : r->Pairs) text += L". " + name + L" " + value;
        }
        else for (const auto& [name, value] : r->Stats) text += L". " + name + L": " + value;
        return text;
    }

    LRESULT CALLBACK ChartProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WM_ERASEBKGND: return 1;
            case WM_PAINT: PaintWindow(window, DrawChart); return 0;
            case WM_SETFOCUS: case WM_KILLFOCUS: InvalidateRect(window, nullptr, FALSE); return 0;
            case WM_LBUTTONDOWN: SetFocus(window); return 0;
            case WM_GETTEXTLENGTH: return static_cast<LRESULT>(ChartText().size());
            case WM_GETTEXT:
            {
                if (!wParam) return 0;
                wcsncpy_s(reinterpret_cast<wchar_t*>(lParam), wParam, ChartText().c_str(), _TRUNCATE);
                return static_cast<LRESULT>(wcslen(reinterpret_cast<const wchar_t*>(lParam)));
            }
            default: return DefWindowProcW(window, message, wParam, lParam);
        }
    }

    // ---------- the window ----------

    HFONT Font(int size, int weight, const wchar_t* family, DWORD quality = CLEARTYPE_QUALITY) { return CreateFontW(-Px(size), 0, 0, 0, weight, 0, 0, 0, DEFAULT_CHARSET, 0, 0, quality, 0, family); }

    void MakeFonts()
    {
        for (const HFONT font : { g_text, g_bold, g_small, g_big, g_huge, g_icons, g_rail, g_value, g_caption }) if (font) DeleteObject(font);
        const bool classic = g_look.Is == Style::Classic;
        g_text = Font(g_look.Text, FW_NORMAL, L"Segoe UI");
        g_bold = Font(g_look.Text, FW_SEMIBOLD, L"Segoe UI");
        g_small = Font(12, FW_NORMAL, L"Segoe UI");
        g_big = Font(classic ? 16 : 15, classic ? FW_NORMAL : FW_SEMIBOLD, L"Segoe UI");
        g_huge = Font(classic ? 28 : 22, classic ? FW_NORMAL : FW_SEMIBOLD, L"Segoe UI");
        g_value = Font(20, FW_NORMAL, L"Segoe UI");
        g_caption = Font(11, FW_NORMAL, L"Segoe UI");
        g_icons = Font(8, FW_NORMAL, L"Segoe MDL2 Assets", ANTIALIASED_QUALITY);
        g_rail = Font(16, FW_NORMAL, L"Segoe Fluent Icons", ANTIALIASED_QUALITY);
        for (const HWND child : { g_list, g_search, g_resources, g_detail, g_strip, g_tabs[0], g_tabs[1], g_tabs[2], g_tabs[3], g_views[0], g_views[1], g_columns, g_options, g_fewer, g_monitor, g_act, g_detailTable.List, g_startupTable.List }) SetWindowFont(child, g_text, FALSE);
        if (g_rowHeight) ImageList_Destroy(g_rowHeight);
        g_rowHeight = ImageList_Create(1, Px(g_look.Row), ILC_COLOR, 1, 1); // the way to give Windows' list a row height
        ListView_SetImageList(g_list, g_rowHeight, LVSIL_SMALL);
        const HIMAGELIST before = g_tableHeight;
        g_tableHeight = ImageList_Create(1, Px(Classic() ? 18 : 25), ILC_COLOR, 1, 1);
        for (const Table* t : { &g_detailTable, &g_startupTable }) ListView_SetImageList(t->List, g_tableHeight, LVSIL_SMALL);
        if (before) ImageList_Destroy(before);
        ListBox_SetItemHeight(g_resources, 0, ResourceHeight());
    }

    /// Where the search box's frame is (Classic: at the right of the tabs; Rounded: in the middle of a band of its own; Compact: in
    /// the middle of the only band), and where the page's card starts.
    struct Places { RECT Search, Sheet, Title; };
    int g_buttonsWidth; // the views, Columns and Options side by side
    int LeastWidth() { return g_simple ? 300 : g_look.Is == Style::Classic ? 560 : 820; }
    int LeastHeight() { return g_simple ? 200 : Classic() ? 460 : 400; } // Classic: the processor's page whole
    Places PlacesNow()
    {
        RECT c;
        GetClientRect(g_window, &c);
        const int width = c.right;
        if (g_look.Is == Style::Classic) return { { width - Px(232), Px(2), width - Px(6), Px(22) }, { 0, Px(25), c.right, c.bottom }, {} };
        const int box = (std::min)(Px(360), width * 34 / 100), middle = width / 2;
        if (g_look.Is == Style::Rounded) return { { middle - box / 2, Px(8), middle + box / 2, Px(40) }, { Px(188), Px(92), c.right - Px(8), c.bottom - Px(8) }, { Px(196), Px(50), Px(420), Px(84) } };
        // in the one band, the title at its left and the buttons at its right come first
        const int right = (std::min)(middle + box / 2 - Px(40), width - g_buttonsWidth - Px(24)), left = (std::max)(right - box, Px(200));
        return { { left, Px(11), right, Px(43) }, { Px(52), Px(54), c.right, c.bottom }, { Px(64), Px(8), Px(230), Px(46) } };
    }

    /// Classic: the tabs, the list or the page between them and the foot, and the foot (48 high under its line).
    int g_footLine; // where the line between "Fewer details" and what is at its right is
    template <typename F> void PlaceClassic(HDC dc, F put)
    {
        RECT c;
        GetClientRect(g_window, &c);
        const auto width = [&](HWND button) { wchar_t text[64]; GetWindowTextW(button, text, ARRAYSIZE(text)); return WidthOf(dc, text, g_text); };
        // the chosen tab is two pixels larger at each side, over the other's edge
        int edge = Px(2);
        const int top = Px(4), bottom = Px(25), chosen = static_cast<int>(g_page);
        for (int i = 0; i < Pages; i++)
        {
            const int end = edge + width(g_tabs[i]) + Px(12);
            if (i == chosen) put(g_tabs[i], edge - Px(2), Px(2), end - edge + Px(4), bottom - Px(2));
            else { const int from = i == chosen + 1 ? edge + Px(2) : edge; put(g_tabs[i], from, top, (i + 1 == chosen ? end - Px(2) : end) - from, bottom - top); }
            edge = end;
        }
        const int foot = c.bottom - Px(48), list = g_simple ? Px(12) : Px(38);
        put(g_list, Px(1), list, c.right - Px(1), foot - 1 - list);
        const int fewer = width(g_fewer) + Px(34), monitor = width(g_monitor) + Px(30);
        put(g_fewer, Px(4), foot + Px(9), fewer, Px(30));
        g_footLine = Px(4) + fewer + Px(4);
        put(g_monitor, g_footLine + Px(5), foot + Px(9), monitor, Px(30));
        const int act = (std::max)(Px(83), width(g_act) + Px(20)), end = c.right - Px(9) - act; // where Windows' own has "End task"
        put(g_act, end, foot + Px(13), act, Px(21));
        const int from = g_footLine + Px(10), strip = (end - from) * 45 / 100;
        put(g_detail, from, foot + Px(4), end - strip - from, Px(40));
        put(g_strip, end - strip, foot + Px(4), strip, Px(40));
        for (const Table* t : { &g_detailTable, &g_startupTable }) put(t->List, Px(1), Px(38), c.right - Px(1), foot - 1 - Px(38));
        put(g_resources, Px(4), Px(37), Px(207), foot - Px(37) - Px(1));
        put(g_chart, Px(212), Px(25), c.right - Px(212), foot - Px(25)); // from the tabs' line down: its places are measured from there
    }

    void Place()
    {
        const bool classic = Classic();
        const HDC dc = GetDC(g_window);
        const auto width = [&](HWND button, int space) { wchar_t text[64]; GetWindowTextW(button, text, ARRAYSIZE(text)); return WidthOf(dc, text, g_bold) + Px(space); };
        g_buttonsWidth = Px(20);
        for (const HWND button : { g_options, g_columns, g_views[1], g_views[0] }) g_buttonsWidth += width(button, 22);
        const Places places = PlacesNow();
        const auto put = [](HWND window, int x, int y, int w, int h) { SetWindowPos(window, nullptr, x, y, (std::max)(w, 0), (std::max)(h, 0), SWP_NOZORDER | SWP_NOACTIVATE); };
        const RECT& s = places.Search;
        const int line = Px(g_look.Text + 6);
        put(g_search, s.left + Px(8), (s.top + s.bottom - line) / 2, s.right - s.left - Px(16), line);
        if (classic)
        {
            PlaceClassic(dc, put);
            ReleaseDC(g_window, dc);
            FitColumns();
            InvalidateRect(g_window, nullptr, FALSE);
            return;
        }
        else
            for (int i = 0; i < Pages; i++) put(g_tabs[i], Px(6), Px(g_look.Is == Style::Rounded ? 50 : 60) + i * Px(40), g_look.Is == Style::Rounded ? Px(174) : Px(40), Px(36));
        int x = places.Sheet.right - Px(g_look.Is == Style::Rounded ? 0 : 10);
        const int y = g_look.Is == Style::Rounded ? Px(52) : Px(12);
        for (const HWND button : { g_options, g_columns, g_views[1], g_views[0] }) { const int w = width(button, 22); x -= w; put(button, x, y, w, Px(30)); x -= Px(button == g_views[1] ? 4 : 8); }
        ReleaseDC(g_window, dc);
        RECT inner = places.Sheet;
        if (g_look.Is == Style::Rounded) InflateRect(&inner, -Px(1), -Px(4)); // inside the card's line and its round corners
        else { inner.left++; inner.top++; }
        const int foot = Px(46), strip = (inner.right - inner.left) * 45 / 100;
        put(g_list, inner.left, inner.top, inner.right - inner.left, inner.bottom - inner.top - foot);
        for (const Table* t : { &g_detailTable, &g_startupTable }) put(t->List, inner.left, inner.top, inner.right - inner.left, inner.bottom - inner.top - foot);
        put(g_detail, inner.left, inner.bottom - foot, inner.right - inner.left - strip, foot);
        put(g_strip, inner.right - strip, inner.bottom - foot, strip, foot);
        const int side = Px(236);
        put(g_resources, inner.left, inner.top + Px(4), side, inner.bottom - inner.top - Px(8));
        put(g_chart, inner.left + side, inner.top, inner.right - inner.left - side, inner.bottom - inner.top);
        FitColumns();
        InvalidateRect(g_window, nullptr, FALSE);
    }

    void ShowPage(Page page)
    {
        g_page = page;
        const auto show = [](bool shown, std::initializer_list<HWND> windows) { for (const HWND window : windows) ShowWindow(window, shown ? SW_SHOW : SW_HIDE); };
        const bool classic = Classic(), processes = page == Page::Processes, performance = page == Page::Performance;
        show(processes, { g_list });
        show(page == Page::Details, { g_detailTable.List });
        show(page == Page::Startup, { g_startupTable.List });
        show(!performance && !g_simple, { g_strip, g_detail });
        show(processes && !classic, { g_views[0], g_views[1] }); // Classic has them in its menus
        show((processes || page == Page::Details) && !classic, { g_columns });
        show(!classic, { g_options });
        show(performance, { g_resources, g_chart });
        show(!g_simple, { g_tabs[0], g_tabs[1], g_tabs[2], g_tabs[3], g_search });
        show(classic, { g_fewer });
        show(classic && performance, { g_monitor });
        show(classic && !performance && !g_simple, { g_act });
        for (int i = 0; i < Pages; i++) Button_SetCheck(g_tabs[i], i == static_cast<int>(page) ? BST_CHECKED : BST_UNCHECKED);
        if (classic) Place(); // its chosen tab is the larger one
        g_mouseOver = false;
        if (processes) ApplyProcesses(false);
        if (page == Page::Details) ApplyDetails(false);
        if (page == Page::Startup && g_measured) AskStartup(); // as it is now
        ShowStrip();
        ShowDetail();
        InvalidateRect(g_window, nullptr, FALSE); // the page's title
    }

    /// Dark or light menus and scroll bars: the same uxtheme functions (by number, Windows 10 1903 and later) as KosDark.cpp uses.
    void SetAppMode(bool dark)
    {
        const HMODULE theme = GetModuleHandleW(L"uxtheme.dll");
        using ModeFn = int(WINAPI*)(int);
        using FlushFn = void(WINAPI*)();
        const auto find = [&](int number) { return theme ? reinterpret_cast<void*>(GetProcAddress(theme, MAKEINTRESOURCEA(number))) : nullptr; };
        if (const auto mode = reinterpret_cast<ModeFn>(find(135))) mode(dark ? 2 : 3); // ForceDark, ForceLight
        if (const auto flush = reinterpret_cast<FlushFn>(find(136))) flush();
    }

    /// Puts a style on the window, at the start and whenever it is changed.
    void Wear(const Look& look)
    {
        g_look = look;
        SetAppMode(look.Dark);
        for (const HBRUSH brush : { g_winBrush, g_sheetBrush, g_searchBrush }) if (brush) DeleteObject(brush);
        g_winBrush = CreateSolidBrush(Win);
        g_sheetBrush = CreateSolidBrush(Sheet);
        g_searchBrush = CreateSolidBrush(Control);
        const BOOL dark = look.Dark;
        const COLORREF caption = Win;
        DwmSetWindowAttribute(g_window, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
        DwmSetWindowAttribute(g_window, DWMWA_CAPTION_COLOR, &caption, sizeof caption);
        const HMENU before = GetMenu(g_window);
        HMENU bar = nullptr;
        if (Classic())
        {
            bar = CreateMenu();
            const T::Pair* names[] = { &T::MenuFile, &T::MenuOptions, &T::MenuView };
            for (int i = 0; i < 3; i++) SubMenu(bar, g_menus[i] = CreatePopupMenu(), (*names[i])());
        }
        g_bar = bar;
        SetMenu(g_window, bar);
        if (before) DestroyMenu(before);
        if (!bar) for (HMENU& menu : g_menus) menu = nullptr;
        ListView_SetBkColor(g_list, Sheet);
        ListView_SetTextBkColor(g_list, Sheet);
        ListView_SetTextColor(g_list, Ink);
        for (const Table* t : { &g_detailTable, &g_startupTable }) { ListView_SetBkColor(t->List, Sheet); ListView_SetTextBkColor(t->List, Sheet); ListView_SetTextColor(t->List, Ink); }
        for (const HWND window : { g_list, g_resources, g_search, g_detailTable.List, g_startupTable.List }) SetWindowTheme(window, look.Dark ? L"DarkMode_Explorer" : L"Explorer", nullptr);
        MakeFonts();
        MakeColumns();
        ReadTableColumns();
        for (Table* t : { &g_detailTable, &g_startupTable }) MakeTableColumns(*t);
        RECT now;
        GetWindowRect(g_window, &now);
        if (!IsZoomed(g_window) && !IsIconic(g_window) && (now.right - now.left < Px(LeastWidth()) || now.bottom - now.top < Px(LeastHeight()))) // a small window that was fine for the style before
            SetWindowPos(g_window, nullptr, 0, 0, (std::max)(now.right - now.left, static_cast<LONG>(Px(LeastWidth()))), (std::max)(now.bottom - now.top, static_cast<LONG>(Px(LeastHeight()))), SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        Place();
        ShowPage(g_page);
        RedrawWindow(g_window, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
    }

    /// "Fewer details": the apps' names alone, in a small window, and back.
    void SetSimple(bool simple)
    {
        if (simple == g_simple) return;
        if (simple)
        {
            g_full.length = sizeof g_full;
            GetWindowPlacement(g_window, &g_full);
            SetWindowTextW(g_search, L"");
            if (g_page != Page::Processes) ShowPage(Page::Processes);
        }
        g_simple = simple;
        SetWindowTextW(g_fewer, simple ? T::More() : T::Fewer());
        const LONG_PTR style = GetWindowLongPtrW(g_list, GWL_STYLE);
        SetWindowLongPtrW(g_list, GWL_STYLE, simple ? style | LVS_NOCOLUMNHEADER : style & ~static_cast<LONG_PTR>(LVS_NOCOLUMNHEADER));
        SetMenu(g_window, simple ? nullptr : g_bar);
        g_processes.SetSimple(simple);
        MakeColumns();
        if (simple)
        {
            WINDOWPLACEMENT place = g_full;
            place.showCmd = SW_SHOWNORMAL;
            place.rcNormalPosition.right = place.rcNormalPosition.left + Px(380);
            place.rcNormalPosition.bottom = place.rcNormalPosition.top + Px(420);
            SetWindowPlacement(g_window, &place);
        }
        else SetWindowPlacement(g_window, &g_full);
        ShowRows();
        ShowPage(Page::Processes);
        SetFocus(g_list);
        RedrawWindow(g_window, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
    }

    /// Windows' own Resource Monitor, from Windows' folder. It asks for an administrator itself.
    void OpenResourceMonitor()
    {
        wchar_t system[MAX_PATH] = L"";
        if (!GetSystemDirectoryW(system, ARRAYSIZE(system))) return;
        const std::wstring exe = std::wstring(system) + L"\\resmon.exe";
        STARTUPINFOW start{ sizeof start };
        PROCESS_INFORMATION made{};
        // directly first: as an administrator, the way through the shell would follow what any program of the user set for .exe files
        if (CreateProcessW(exe.c_str(), nullptr, nullptr, nullptr, FALSE, 0, nullptr, system, &start, &made)) { CloseHandle(made.hThread); CloseHandle(made.hProcess); }
        else if (GetLastError() == ERROR_ELEVATION_REQUIRED) ShellExecuteW(g_window, nullptr, exe.c_str(), nullptr, system, SW_SHOWNORMAL);
    }

    void SetPaused(bool paused)
    {
        if (g_paused == paused) return;
        g_paused = paused;
        ShowStrip();
        InvalidateRect(g_strip, nullptr, FALSE);
    }

    void TakeSample(std::unique_ptr<Sample> sample)
    {
        if (g_paused && (GetForegroundWindow() != g_window || GetAsyncKeyState(VK_CONTROL) >= 0)) SetPaused(false); // the key went up somewhere else
        if (g_paused) return;
        if (sample->Processes.empty() && g_last) sample->Processes = std::move(g_last->Processes);
        g_last = std::move(sample);
        MeasureAll(*g_last);
        g_mouseOver = MouseOverRows();
        if (g_last->Error) ShowStrip();
        if (g_page == Page::Processes && !g_last->Light) ApplyProcesses(Still());
        if (g_page == Page::Details && !g_last->Light) ApplyDetails(Still(), true);
        if (g_last->Measured && !g_measured) AskStartup(); // the processes are on screen with their numbers: now the rest
        g_measured = g_measured || g_last->Measured;
        if (g_page == Page::Processes) InvalidateRect(g_header, nullptr, FALSE);
    }

    void CopyChosen()
    {
        const Process* n = ChosenProcess();
        if (!n || !OpenClipboard(g_window)) return;
        const std::wstring text = n->Name + L"\t" + std::to_wstring(n->Id.Pid) + L"\t" + Shown(n->Path) + (n->Services.empty() ? L"" : L"\t" + n->Services);
        EmptyClipboard();
        const HGLOBAL memory = GlobalAlloc(GMEM_MOVEABLE, (text.size() + 1) * sizeof(wchar_t));
        void* to = memory ? GlobalLock(memory) : nullptr;
        if (to)
        {
            memcpy(to, text.c_str(), (text.size() + 1) * sizeof(wchar_t));
            GlobalUnlock(memory);
        }
        if (memory && (!to || !SetClipboardData(CF_UNICODETEXT, memory))) GlobalFree(memory);
        CloseClipboard();
    }

    LRESULT CALLBACK HeaderProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
    {
        switch (message)
        {
            case WM_ERASEBKGND: return 1;
            case WM_PAINT: PaintWindow(window, DrawHeader); return 0;
            case WM_MOUSEMOVE:
            {
                TRACKMOUSEEVENT track{ sizeof track, TME_LEAVE, window, 0 };
                TrackMouseEvent(&track);
                InvalidateRect(window, nullptr, FALSE);
                break;
            }
            case WM_MOUSELEAVE: InvalidateRect(window, nullptr, FALSE); break;
            case HDM_LAYOUT: // two lines: the total and the name
            {
                const auto* layout = reinterpret_cast<const HDLAYOUT*>(lParam);
                const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
                if (g_simple) return result; // hidden
                layout->pwpos->cy = HeaderHeight();
                layout->prc->top = HeaderHeight();
                return result;
            }
            default: break;
        }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    /// The search box's hint. Windows' own is one fixed gray, hard to read on a dark box.
    LRESULT CALLBACK SearchProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
    {
        const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
        if (message == WM_PAINT && GetWindowTextLengthW(window) == 0)
        {
            RECT r;
            GetClientRect(window, &r);
            const HDC dc = GetDC(window);
            r.left += Px(1);
            Write(dc, T::Search(), r, g_text, Muted);
            ReleaseDC(window, dc);
        }
        return result;
    }

#include "Pages.inl"

    void SetHot(int row)
    {
        if (row == g_hot) return;
        const int before = g_hot;
        g_hot = row;
        for (const int i : { before, row }) if (i >= 0) ListView_RedrawItems(g_list, i, i);
    }

    LRESULT CALLBACK ListProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
    {
        switch (message)
        {
            case WM_MOUSEMOVE:
            {
                TRACKMOUSEEVENT track{ sizeof track, TME_LEAVE, window, 0 };
                TrackMouseEvent(&track);
                LVHITTESTINFO hit{ { GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) } };
                SetHot(ListView_HitTest(window, &hit));
                if (!g_mouseOver) { g_mouseOver = true; ShowStrip(); }
                return 0; // Windows' own hot tracking isn't used
            }
            case WM_MOUSELEAVE:
                SetHot(-1);
                g_mouseOver = false;
                // the order catches up as soon as the mouse is gone: with what is already known, then with each new reading
                if (!Still() && !g_paused) { g_processes.SetSort(g_processes.SortColumn(), g_processes.Descending()); ShowRows(); }
                else ShowStrip();
                return 0;
            case WM_LBUTTONDOWN: case WM_LBUTTONDBLCLK:
            {
                LVHITTESTINFO hit{ { GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) } };
                const int row = ListView_SubItemHitTest(window, &hit);
                if (row >= 0 && row < static_cast<int>(g_processes.Rows().size()))
                {
                    const Row& r = g_processes.Rows()[row];
                    RECT bounds;
                    ListView_GetItemRect(window, row, &bounds, LVIR_BOUNDS);
                    const int from = bounds.left + ArrowAt(r) - Px(4), x = GET_X_LPARAM(lParam);
                    if (r.HasChildren && (r.IsGroup || message == WM_LBUTTONDBLCLK || (x >= from && x < from + Px(24))))
                    {
                        SetFocus(window);
                        ListView_SetItemState(window, row, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
                        ToggleRow(row);
                        return 0;
                    }
                }
                break;
            }
            case WM_SETFOCUS: case WM_KILLFOCUS:
            {
                const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
                InvalidateRect(window, nullptr, FALSE);
                return result;
            }
            case WM_CONTEXTMENU:
                if (reinterpret_cast<HWND>(wParam) == g_header) { PopUp({ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) }, FillColumns); return 0; }
                RowMenu({ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) });
                return 0;
            default: break;
        }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    void ListKey(WORD key)
    {
        const int row = ListView_GetNextItem(g_list, -1, LVNI_FOCUSED);
        const auto& rows = g_processes.Rows();
        if (key == 'C' && GetKeyState(VK_CONTROL) < 0) { CopyChosen(); return; }
        if (key == VK_DELETE) { PressAct(); return; }
        if (row < 0 || row >= static_cast<int>(rows.size())) return;
        const Row& r = rows[row];
        if (key == VK_RETURN || (key == VK_LEFT && r.Open) || (key == VK_RIGHT && !r.Open)) { ToggleRow(row); return; }
        if (key != VK_LEFT || r.IsGroup) return;
        // left on a row that is closed or has nothing in it: up to the one it is in
        int up = row - 1;
        while (up >= 0 && !(rows[up].IsGroup || rows[up].Depth < r.Depth)) up--;
        if (up < 0) return;
        ListView_SetItemState(g_list, up, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
        ListView_EnsureVisible(g_list, up, FALSE);
    }

    LRESULT ListNotify(NMHDR* header)
    {
        const auto& rows = g_processes.Rows();
        switch (header->code)
        {
            case LVN_GETDISPINFOW:
            {
                LVITEMW& item = reinterpret_cast<NMLVDISPINFOW*>(header)->item;
                if (!(item.mask & LVIF_TEXT) || item.iItem < 0 || item.iItem >= static_cast<int>(rows.size()) || item.iSubItem >= static_cast<int>(g_shown.size())) return 0;
                wcsncpy_s(item.pszText, static_cast<size_t>(item.cchTextMax), CellText(rows[item.iItem], g_shown[item.iSubItem].Is).c_str(), _TRUNCATE);
                return 0;
            }
            case LVN_ODFINDITEMW: // letters typed on the list: the next row whose name starts with them
            {
                const auto* find = reinterpret_cast<const NMLVFINDITEMW*>(header);
                const int count = static_cast<int>(rows.size());
                if (!(find->lvfi.flags & (LVFI_STRING | LVFI_PARTIAL)) || !find->lvfi.psz) return -1;
                const int length = static_cast<int>(wcslen(find->lvfi.psz));
                for (int i = 0; i < count; i++)
                {
                    const int at = (find->iStart + i) % count;
                    const std::wstring name = CellText(rows[at], Column::Name);
                    if (static_cast<int>(name.size()) >= length && CompareStringOrdinal(name.c_str(), length, find->lvfi.psz, length, TRUE) == CSTR_EQUAL) return at;
                }
                return -1;
            }
            case LVN_ITEMCHANGED:
            {
                const auto* change = reinterpret_cast<const NMLISTVIEW*>(header);
                if (!g_applying && change->iItem >= 0 && (change->uNewState & LVIS_SELECTED)) Choose(change->iItem);
                return 0;
            }
            case LVN_COLUMNCLICK: SortBy(g_shown[reinterpret_cast<const NMLISTVIEW*>(header)->iSubItem].Is); return 0;
            case LVN_KEYDOWN: ListKey(reinterpret_cast<const NMLVKEYDOWN*>(header)->wVKey); return 0;
            case NM_CUSTOMDRAW:
            {
                const auto* draw = reinterpret_cast<const NMLVCUSTOMDRAW*>(header);
                if (draw->nmcd.dwDrawStage == CDDS_PREPAINT) return CDRF_NOTIFYITEMDRAW | CDRF_NOTIFYPOSTPAINT;
                if (draw->nmcd.dwDrawStage == CDDS_POSTPAINT)
                {
                    // Windows' dark theme draws the columns' lines down the empty part
                    RECT all, last{};
                    GetClientRect(g_list, &all);
                    if (!rows.empty() && !ListView_GetItemRect(g_list, static_cast<int>(rows.size()) - 1, &last, LVIR_BOUNDS)) return CDRF_DODEFAULT;
                    all.top = (std::max)(last.bottom, static_cast<LONG>(HeaderHeight()));
                    if (all.top < all.bottom) Fill(draw->nmcd.hdc, all, Sheet);
                    return CDRF_DODEFAULT;
                }
                if (draw->nmcd.dwDrawStage != CDDS_ITEMPREPAINT) return CDRF_DODEFAULT;
                DrawRow(draw->nmcd.hdc, static_cast<int>(draw->nmcd.dwItemSpec));
                return CDRF_SKIPDEFAULT;
            }
            default: return 0;
        }
    }

    HWND Child(const wchar_t* type, const wchar_t* text, DWORD style, int id)
    {
        return CreateWindowExW(0, type, text, WS_CHILD | WS_CLIPSIBLINGS | style, 0, 0, 0, 0, g_window, reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)), g_instance, nullptr);
    }

    void MakeChildren()
    {
        // in the order Tab goes through them
        Child(WC_STATICW, T::Search(), SS_LEFT | SS_NOPREFIX, 0); // never shown: a screen reader names a box after the text before it
        g_search = Child(WC_EDITW, L"", WS_VISIBLE | WS_TABSTOP | ES_AUTOHSCROLL, IdSearch);
        SetWindowSubclass(g_search, SearchProc, 1, 0);
        SendMessageW(g_search, EM_SETLIMITTEXT, 200, 0);
        constexpr DWORD choice = WS_VISIBLE | BS_AUTORADIOBUTTON | BS_PUSHLIKE;
        g_tabs[0] = Child(WC_BUTTONW, T::Processes(), choice | WS_GROUP | WS_TABSTOP, IdProcesses);
        g_tabs[1] = Child(WC_BUTTONW, T::Performance(), choice, IdPerformance);
        g_tabs[2] = Child(WC_BUTTONW, T::Startup(), choice, IdStartupTab);
        g_tabs[3] = Child(WC_BUTTONW, T::Details(), choice, IdDetailsTab);
        g_views[0] = Child(WC_BUTTONW, T::Grouped(), choice | WS_GROUP | WS_TABSTOP, IdGrouped);
        g_views[1] = Child(WC_BUTTONW, T::Tree(), choice, IdTree);
        g_columns = Child(WC_BUTTONW, T::Columns(), WS_VISIBLE | WS_GROUP | WS_TABSTOP | BS_PUSHBUTTON, IdColumns);
        g_options = Child(WC_BUTTONW, T::Options(), WS_VISIBLE | WS_GROUP | WS_TABSTOP | BS_PUSHBUTTON, IdOptions);
        g_strip = Child(WC_STATICW, L"", WS_VISIBLE | SS_LEFT | SS_NOPREFIX, IdStrip);
        g_list = Child(WC_LISTVIEWW, T::Processes(), WS_VISIBLE | WS_TABSTOP | WS_GROUP | LVS_REPORT | LVS_OWNERDATA | LVS_SINGLESEL | LVS_SHOWSELALWAYS, IdList);
        MakeTable(g_startupTable, T::Startup(), IdStartupList);
        MakeTable(g_detailTable, T::Details(), IdDetailList);
        g_detail = Child(WC_STATICW, L"", WS_VISIBLE | SS_LEFT | SS_NOPREFIX, IdDetail);
        Child(WC_STATICW, T::Resources(), SS_LEFT, 0); // the same, for the list
        g_resources = Child(WC_LISTBOXW, T::Resources(), WS_TABSTOP | WS_GROUP | WS_VSCROLL | LBS_OWNERDRAWFIXED | LBS_HASSTRINGS | LBS_NOTIFY | LBS_NOINTEGRALHEIGHT, IdResources);
        g_chart = Child(L"KosTasksChart", L"", WS_TABSTOP | WS_GROUP, IdChart);
        g_fewer = Child(WC_BUTTONW, T::Fewer(), WS_TABSTOP | WS_GROUP | BS_PUSHBUTTON, IdFewer);
        g_monitor = Child(WC_BUTTONW, T::ResourceMonitor(), WS_TABSTOP | WS_GROUP | BS_PUSHBUTTON, IdMonitor);
        g_act = Child(WC_BUTTONW, Plain(T::ActEnd()).c_str(), WS_TABSTOP | WS_GROUP | BS_PUSHBUTTON | WS_DISABLED, IdAct);
        g_header = ListView_GetHeader(g_list);
        ListView_SetExtendedListViewStyle(g_list, LVS_EX_DOUBLEBUFFER | LVS_EX_FULLROWSELECT);
        SetWindowLongPtrW(g_header, GWL_STYLE, GetWindowLongPtrW(g_header, GWL_STYLE) | HDS_NOSIZING);
        SetWindowSubclass(g_header, HeaderProc, 1, 0);
        SetWindowSubclass(g_list, ListProc, 1, 0);
        for (const HWND text : { g_strip, g_detail }) SetWindowSubclass(text, TextProc, static_cast<UINT_PTR>(GetDlgCtrlID(text)), 0);
        Button_SetCheck(g_tabs[0], BST_CHECKED);
        Button_SetCheck(g_views[g_processes.CurrentView() == View::Tree ? 1 : 0], BST_CHECKED);
    }

    void PaintFrame(HDC dc, const RECT& r)
    {
        const Places places = PlacesNow();
        Fill(dc, r, Win);
        if (Classic())
        {
            const LONG foot = r.bottom - Px(48);
            if (!g_simple)
            {
                Fill(dc, { 0, Px(25) - 1, r.right, Px(25) }, Line);
                Rounded(dc, places.Search, 0, Control, Focused(g_search) ? Accent : Line);
            }
            if (g_page != Page::Performance) Fill(dc, { 0, foot - 1, r.right, foot }, Line2);
            else Fill(dc, { Px(211), Px(47), Px(211) + 1, foot - Px(5) }, Line);
            if (!g_simple) Fill(dc, { g_footLine, foot + Px(16), g_footLine + 1, foot + Px(30) }, Line);
            return;
        }
        const T::Pair* const titles[Pages] = { &T::Processes, &T::Performance, &T::Startup, &T::Details };
        Write(dc, (*titles[static_cast<int>(g_page)])(), places.Title, g_big, Ink);
        Rounded(dc, places.Search, Px(g_look.Radius) / 2, Control, Focused(g_search) ? Accent : Line);
        if (g_look.Is == Style::Rounded) Rounded(dc, places.Sheet, Px(g_look.Radius), Sheet, Line);
        else
        {
            Fill(dc, places.Sheet, Sheet);
            Fill(dc, { places.Sheet.left, places.Sheet.top, places.Sheet.right, places.Sheet.top + 1 }, Line);
            Fill(dc, { places.Sheet.left, places.Sheet.top, places.Sheet.left + 1, places.Sheet.bottom }, Line);
        }
    }

    /// What a menu's item or a button asks for.
    void Command(int id)
    {
        if ((id >= IdActEnd && id <= IdActLast) || (id >= IdPriority && id < IdPriority + 6)) { Act(id); return; }
        if (id >= IdStyle && id < IdStyle + static_cast<int>(Style::Count)) { Wear(LookOf(static_cast<Style>(id - IdStyle))); return; }
        if (id > IdShow && id < IdShow + static_cast<int>(Column::Count)) { ColumnMask() ^= 1u << (id - IdShow); MakeColumns(); return; }
        if (id >= IdSortBy && id < IdSortBy + static_cast<int>(Column::Count)) { SortBy(static_cast<Column>(id - IdSortBy)); return; }
        const auto below = [](HWND button) { RECT r; GetWindowRect(button, &r); return POINT{ r.left, r.bottom + Px(4) }; };
        switch (id)
        {
            case IdProcesses: case IdPerformance: case IdStartupTab: case IdDetailsTab:
                if (const Page page = static_cast<Page>(std::find(std::begin(PageIds), std::end(PageIds), id) - std::begin(PageIds)); page != g_page) ShowPage(page);
                break;
            case IdGrouped: case IdTree:
            {
                const View view = id == IdTree ? View::Tree : View::Grouped;
                Button_SetCheck(g_views[0], view == View::Grouped ? BST_CHECKED : BST_UNCHECKED);
                Button_SetCheck(g_views[1], view == View::Tree ? BST_CHECKED : BST_UNCHECKED);
                if (view != g_processes.CurrentView()) { g_processes.SetView(view); ShowRows(); }
                break;
            }
            case IdColumns: if (g_page == Page::Details) { ChooseFields(); break; } PopUp(below(g_columns), FillColumns); break;
            case IdOptions:
                PopUp(below(g_options), [](HMENU menu)
                {
                    FillOptions(menu);
                    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
                    Item(menu, IdExpand, T::ExpandAll());
                    Item(menu, IdCollapse, T::CollapseAll());
                    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
                    AdminItem(menu);
                });
                break;
            case IdTopmost: g_topmost = !g_topmost; SetWindowPos(g_window, g_topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); break;
            case IdSortNow: g_processes.SetSort(g_processes.SortColumn(), g_processes.Descending()); ShowRows(); break;
            case IdExpand: case IdCollapse: g_processes.ExpandAll(id == IdExpand); ShowRows(); break;
            case IdFewer: SetSimple(!g_simple); break;
            case IdMonitor: OpenResourceMonitor(); break;
            case IdFields: ChooseFields(); break;
            case IdHideField: HideField(); break;
            case IdRestartAdmin: RestartAsAdministrator(); break;
            case IdActExpand: ToggleRow(ListView_GetNextItem(g_list, -1, LVNI_SELECTED)); break;
            case IdAct:
                if (g_page == Page::Startup) { ToggleStartup(); break; }
                if (!CanAct()) break;
                g_target = std::make_unique<Process>(*ChosenProcess());
                Act(IdActEnd);
                break;
            case IdExit: PostMessageW(g_window, WM_CLOSE, 0, 0); break;
            default: break;
        }
    }

    // The menu bar in black. Windows has no public way to color one: its theme asks the window to paint the bar and each item with these
    // messages, on every Windows since Vista, before it does it itself. If they ever stop coming, the bar is only light again.
    constexpr UINT MenuBarMessage = 0x0091, MenuItemMessage = 0x0092; // WM_UAHDRAWMENU, WM_UAHDRAWMENUITEM
    struct MenuBarDraw { HMENU Menu; HDC Dc; DWORD Flags; };
    struct MenuItemDraw { DRAWITEMSTRUCT Item; MenuBarDraw Bar; int Position; };

    bool DrawMenuBarPart(UINT message, LPARAM lParam)
    {
        // Windows leaves what it says on this thread's stack; an address another program sent is not there (a posted one: the message loop)
        ULONG_PTR low = 0, high = 0;
        GetCurrentThreadStackLimits(&low, &high);
        low = reinterpret_cast<ULONG_PTR>(&low); // what is below this function's own part may not even be there to read
        const auto at = static_cast<ULONG_PTR>(lParam);
        if (!g_bar || at < low || at >= high || high - at < sizeof(MenuItemDraw)) return false;
        MENUBARINFO info{ sizeof info };
        RECT window;
        if (!GetMenuBarInfo(g_window, OBJID_MENU, 0, &info) || !GetWindowRect(g_window, &window)) return false;
        if (message == MenuBarMessage)
        {
            RECT bar = info.rcBar;
            OffsetRect(&bar, -window.left, -window.top);
            Fill(reinterpret_cast<const MenuBarDraw*>(lParam)->Dc, bar, Win);
            return true;
        }
        const auto& draw = *reinterpret_cast<const MenuItemDraw*>(lParam);
        wchar_t text[64] = L"";
        if (!GetMenuStringW(g_bar, static_cast<UINT>(draw.Position), text, ARRAYSIZE(text), MF_BYPOSITION)) return false;
        const HDC dc = draw.Bar.Dc;
        RECT r = draw.Item.rcItem;
        const bool lit = (draw.Item.itemState & (ODS_HOTLIGHT | ODS_SELECTED)) != 0;
        Fill(dc, r, lit ? Press : Win);
        const HGDIOBJ before = SelectObject(dc, g_text);
        SetTextColor(dc, draw.Item.itemState & ODS_INACTIVE ? Muted : Ink);
        SetBkMode(dc, TRANSPARENT);
        DrawTextW(dc, text, -1, &r, DT_CENTER | DT_VCENTER | DT_SINGLELINE | (draw.Item.itemState & ODS_NOACCEL ? DT_HIDEPREFIX : 0));
        SelectObject(dc, before);
        return true;
    }

    /// The light line Windows leaves between the bar and the page.
    void DrawMenuLine()
    {
        MENUBARINFO info{ sizeof info };
        RECT window;
        if (!g_bar || g_simple || !GetMenuBarInfo(g_window, OBJID_MENU, 0, &info) || !GetWindowRect(g_window, &window)) return;
        const HDC dc = GetWindowDC(g_window);
        const RECT& bar = info.rcBar;
        Fill(dc, { bar.left - window.left, bar.bottom - window.top, bar.right - window.left, bar.bottom - window.top + 1 }, Mix(Win, Line, 60));
        ReleaseDC(g_window, dc);
    }

    LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WM_CREATE: g_window = window; return 0;
            case MenuBarMessage: case MenuItemMessage: return DrawMenuBarPart(message, lParam) ? 0 : DefWindowProcW(window, message, wParam, lParam);
            case WM_NCPAINT: case WM_NCACTIVATE:
            {
                const LRESULT result = DefWindowProcW(window, message, wParam, lParam);
                DrawMenuLine();
                return result;
            }
            case WM_ERASEBKGND: return 1;
            case WM_PAINT: PaintWindow(window, PaintFrame); return 0;
            case WM_SIZE:
                if (!g_list) return 0;
                if (wParam == SIZE_MINIMIZED) { g_minimized = true; g_sampler->Light(true); return 0; }
                if (g_sampler)
                {
                    g_minimized = false;
                    g_sampler->Light(false);
                }
                Place();
                return 0;
            case WM_DPICHANGED:
            {
                g_dpi = HIWORD(wParam);
                MakeFonts();
                {
                    // the icons again at the new size; the names stay
                    const std::scoped_lock lock(g_work.Lock);
                    for (const auto& [path, file] : g_files) if (file.Icon) g_work.Wanted.push(path);
                }
                g_work.Ready.notify_one();
                const RECT* r = reinterpret_cast<const RECT*>(lParam);
                SetWindowPos(window, nullptr, r->left, r->top, r->right - r->left, r->bottom - r->top, SWP_NOZORDER | SWP_NOACTIVATE);
                Place();
                return 0;
            }
            case WM_GETMINMAXINFO: reinterpret_cast<MINMAXINFO*>(lParam)->ptMinTrackSize = { Px(LeastWidth()), Px(LeastHeight()) }; return 0;
            case WM_APP_SAMPLE: if (auto sample = g_sampler ? g_sampler->Take() : nullptr) TakeSample(std::move(sample)); return 0;
            case WM_APP_STARTUP: TakeStartup(); return 0;
            case WM_APP_FILE:
            {
                const std::scoped_lock lock(g_work.Lock);
                for (; !g_work.Done.empty(); g_work.Done.pop())
                {
                    FileInfo& file = g_files[g_work.Done.front().Path];
                    if (file.Icon) DestroyIcon(file.Icon);
                    file = std::move(g_work.Done.front());
                }
                InvalidateRect(CurrentList(), nullptr, FALSE);
                return 0;
            }
            case WM_APP_SHOW: // a second KosTasks.exe: this window comes to the front instead
                if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
                SetForegroundWindow(window);
                return 0;
            case WM_NOTIFY:
            {
                auto* header = reinterpret_cast<NMHDR*>(lParam);
                if (header->hwndFrom == g_list) return ListNotify(header);
                for (Table* t : { &g_detailTable, &g_startupTable }) if (header->hwndFrom == t->List) return TableNotify(*t, header);
                if (header->code == NM_CUSTOMDRAW) return DrawButton(*reinterpret_cast<const NMCUSTOMDRAW*>(lParam));
                return 0;
            }
            case WM_MEASUREITEM: reinterpret_cast<MEASUREITEMSTRUCT*>(lParam)->itemHeight = static_cast<UINT>(ResourceHeight()); return TRUE;
            case WM_DRAWITEM: DrawResource(*reinterpret_cast<const DRAWITEMSTRUCT*>(lParam)); return TRUE;
            case WM_CTLCOLOREDIT:
                SetTextColor(reinterpret_cast<HDC>(wParam), Ink);
                SetBkColor(reinterpret_cast<HDC>(wParam), Control);
                return reinterpret_cast<LRESULT>(g_searchBrush);
            case WM_CTLCOLORLISTBOX: return reinterpret_cast<LRESULT>(g_sheetBrush);
            case WM_CTLCOLORBTN: return reinterpret_cast<LRESULT>(g_winBrush);
            case WM_COMMAND:
            {
                const int id = LOWORD(wParam), code = HIWORD(wParam);
                if (id == IdSearch && (code == EN_SETFOCUS || code == EN_KILLFOCUS)) InvalidateRect(window, nullptr, FALSE);
                if (id == IdSearch && code == EN_CHANGE)
                {
                    wchar_t text[201];
                    GetWindowTextW(g_search, text, ARRAYSIZE(text));
                    if ((g_page == Page::Performance || g_page == Page::Startup) && *text) ShowPage(Page::Processes);
                    g_processes.SetFilter(text);
                    g_details.SetFilter(text);
                    ShowRows();
                    ShowTable(g_detailTable);
                    InvalidateRect(g_search, nullptr, TRUE); // the hint comes or goes
                }
                if (id == IDCANCEL && Focused(g_search)) SetWindowTextW(g_search, L"");
                if (id == IdResources && code == LBN_SELCHANGE)
                {
                    const int at = ListBox_GetCurSel(g_resources);
                    if (at >= 0 && at < static_cast<int>(g_resourceList.size())) g_resource = g_resourceList[at].Key;
                    InvalidateRect(g_chart, nullptr, FALSE);
                }
                if (code == BN_CLICKED && g_list) Command(id); // a button, or a menu's item (its code is 0 too)
                return 0;
            }
            case WM_INITMENUPOPUP: FillMenu(reinterpret_cast<HMENU>(wParam)); return 0;
            case WM_TIMER: if (wParam == TimerAgain && g_sampler) { KillTimer(window, TimerAgain); g_sampler->Soon(); } return 0;
            case WM_SETTINGCHANGE: // Windows' apps went dark or light
                if (lParam && wcscmp(reinterpret_cast<const wchar_t*>(lParam), L"ImmersiveColorSet") == 0 && g_list && LookOf(g_look.Is).Dark != g_look.Dark) Wear(LookOf(g_look.Is));
                return 0;
            case WM_ACTIVATE: if (LOWORD(wParam) == WA_INACTIVE) SetPaused(false); return 0;
            case WM_SETFOCUS: SetFocus(CurrentList()); return 0;
            case WM_CLOSE: SaveSettings(); DestroyWindow(window); return 0;
            case WM_ENDSESSION: if (wParam) SaveSettings(); return 0;
            case WM_DESTROY: PostQuitMessage(0); return 0;
            default: return DefWindowProcW(window, message, wParam, lParam);
        }
    }

    /// The keys that work anywhere in the window. True: taken.
    bool Shortcut(const MSG& message)
    {
        if (message.message == WM_KEYUP && message.wParam == VK_CONTROL) { SetPaused(false); return false; }
        if (message.message != WM_KEYDOWN) return false;
        const bool control = GetKeyState(VK_CONTROL) < 0;
        if (message.wParam == VK_CONTROL) { SetPaused(true); return false; }
        if (message.wParam == VK_RETURN && Focused(g_list)) { ListKey(VK_RETURN); return true; }
        if (g_simple) return false; // no search, no pages
        if (control && message.wParam == 'F') { SetFocus(g_search); SendMessageW(g_search, EM_SETSEL, 0, -1); return true; }
        if (control && message.wParam == VK_TAB) { ShowPage(static_cast<Page>((static_cast<int>(g_page) + (GetKeyState(VK_SHIFT) < 0 ? Pages - 1 : 1)) % Pages)); SetFocus(CurrentList()); return true; }
        if (message.wParam == VK_F5) { Command(IdSortNow); return true; }
        if (message.wParam == VK_DOWN && Focused(g_search) && (g_page == Page::Processes || g_page == Page::Details))
        {
            const HWND list = CurrentList();
            SetFocus(list);
            if (ListView_GetNextItem(list, -1, LVNI_SELECTED) < 0) ListView_SetItemState(list, 0, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
            return true;
        }
        return false;
    }

    /// Windows says a window appeared: the list is read at once, and again when a program that shows its window before naming it has done
    /// so, instead of the program waiting among the background ones. Windows calls this here, in this process: nothing of ours goes
    /// into another program.
    void CALLBACK WindowAppeared(HWINEVENTHOOK, DWORD, HWND window, LONG object, LONG child, DWORD, DWORD)
    {
        if (object != OBJID_WINDOW || child != CHILDID_SELF || g_minimized || GetAncestor(window, GA_ROOT) != window || (GetWindowLongPtrW(window, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) || GetWindow(window, GW_OWNER)) return;
        static Burst burst;
        if (!burst.Allow(GetTickCount64())) return;
        g_sampler->Soon();
        SetTimer(g_window, TimerAgain, 400, nullptr);
    }

    void ShowFirst(int show)
    {
        WINDOWPLACEMENT place{};
        DWORD size = sizeof place;
        if (RegGetValueW(HKEY_CURRENT_USER, SettingsKey, L"Window", RRF_RT_REG_BINARY, nullptr, &place, &size) == ERROR_SUCCESS && size == sizeof place && place.length == sizeof place &&
            MonitorFromRect(&place.rcNormalPosition, MONITOR_DEFAULTTONULL))
        {
            place.flags = 0;
            place.showCmd = show == SW_SHOWMINIMIZED || show == SW_SHOWMINNOACTIVE ? static_cast<UINT>(show) : place.showCmd == SW_SHOWMAXIMIZED ? SW_SHOWMAXIMIZED : SW_SHOWNORMAL;
            SetWindowPlacement(g_window, &place);
        }
        else ShowWindow(g_window, show);
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int show)
{
    // first of all: nothing loaded later may come from the folder the exe is in (it may be Downloads)
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    g_instance = instance;
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE))) return 1;
    // KOS Setup, the KOS image's first boot and /publish, as an administrator: the Start menu shortcut (Register.h)
    if (const int verb = KosTasks::Verb(GetCommandLineW()))
    {
        wchar_t exe[MAX_PATH * 2] = L"";
        PWSTR programs = nullptr;
        const DWORD length = GetModuleFileNameW(nullptr, exe, ARRAYSIZE(exe));
        bool ok = length > 0 && length < ARRAYSIZE(exe) && SUCCEEDED(SHGetKnownFolderPath(FOLDERID_CommonPrograms, 0, nullptr, &programs));
        if (ok) ok = verb == 1 ? Register(exe, programs) : Unregister(programs);
        CoTaskMemFree(programs);
        return ok ? 0 : 1;
    }
    if (wcsstr(GetCommandLineW(), L" --again")) for (int i = 0; i < 50 && FindWindowW(L"KosTasks", nullptr); i++) Sleep(100); // "Restart as administrator": the one before is closing
    CreateMutexW(nullptr, FALSE, L"Local\\KosTasks");
    if (GetLastError() == ERROR_ALREADY_EXISTS || GetLastError() == ERROR_ACCESS_DENIED)
        if (const HWND open = FindWindowW(L"KosTasks", nullptr))
        {
            DWORD pid = 0;
            GetWindowThreadProcessId(open, &pid);
            // only a window of this same program counts: another program's with its name would keep KOS Tasks from ever opening
            if (SameProgram(pid))
            {
                AllowSetForegroundWindow(pid);
                if (PostMessageW(open, WM_APP_SHOW, 0, 0)) return 0;
            }
        }

    ReadSettings();
    SetAppMode(g_look.Dark);
    BufferedPaintInit();
    const INITCOMMONCONTROLSEX controls{ sizeof controls, ICC_LISTVIEW_CLASSES | ICC_STANDARD_CLASSES };
    InitCommonControlsEx(&controls);
    WNDCLASSEXW windowClass{ sizeof windowClass };
    windowClass.lpfnWndProc = WindowProc;
    windowClass.hInstance = instance;
    windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    windowClass.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    windowClass.lpszClassName = L"KosTasks";
    WNDCLASSEXW chartClass{ sizeof chartClass };
    chartClass.lpfnWndProc = ChartProc;
    chartClass.hInstance = instance;
    chartClass.hCursor = windowClass.hCursor;
    chartClass.lpszClassName = L"KosTasksChart";
    if (!RegisterClassExW(&windowClass) || !RegisterClassExW(&chartClass)) return 1;
    if (!CreateWindowExW(0, windowClass.lpszClassName, T::AppName(), WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN, CW_USEDEFAULT, CW_USEDEFAULT, 0, 0, nullptr, nullptr, instance, nullptr)) return 1;
    g_dpi = static_cast<int>(GetDpiForWindow(g_window));

    Sampler sampler;
    g_sampler = &sampler;
    wchar_t folder[MAX_PATH] = L"";
    if (GetWindowsDirectoryW(folder, ARRAYSIZE(folder))) g_processes.SetWindowsFolder(folder);
    MakeChildren();
    // where Windows puts it, but whole on the screen: at a high scale the usual size can be taller than that
    MONITORINFO monitor{ sizeof monitor };
    RECT put;
    GetWindowRect(g_window, &put);
    GetMonitorInfoW(MonitorFromWindow(g_window, MONITOR_DEFAULTTONEAREST), &monitor);
    const RECT& work = monitor.rcWork;
    const int wide = (std::min)(Px(960), static_cast<int>(work.right - work.left)), high = (std::min)(Px(740), static_cast<int>(work.bottom - work.top));
    SetWindowPos(g_window, g_topmost ? HWND_TOPMOST : HWND_TOP, (std::min)(put.left, work.right - wide), (std::min)(put.top, work.bottom - high), wide, high, SWP_NOACTIVATE);
    Wear(g_look);
    TakeSample(sampler.First()); // the whole list is in the first frame; the numbers that need two readings follow
    ShowDetail();
    ShowFirst(show);
    SetFocus(g_list);
    UpdateWindow(g_window);
    std::thread(ReadFiles).detach();
    sampler.Start(g_window, WM_APP_SAMPLE);
    for (const DWORD what : { EVENT_OBJECT_SHOW, EVENT_OBJECT_UNCLOAKED }) SetWinEventHook(what, what, nullptr, WindowAppeared, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

    MSG message;
    while (GetMessageW(&message, nullptr, 0, 0) > 0)
    {
        if (message.message == MenuBarMessage || message.message == MenuItemMessage) continue; // only ever sent, by Windows: a posted one is another program's
        if (Shortcut(message) || IsDialogMessageW(g_window, &message)) continue;
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 0;
}
