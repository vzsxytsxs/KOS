// KOS Tasks (KosTasks.exe): what is using the PC. This file is the window. The list is Windows' own virtual list (SysListView32 with
// LVS_OWNERDATA), drawn here but read and driven by screen readers and the keyboard as any Windows list; the tabs and buttons are
// Windows' buttons too. The readings are Sampler.cpp's, on a thread of their own, and everything that can be decided without a window
// (groups, tree, order, search, numbers as text) is TasksCore's, where the xUnit tests reach it.
// It asks for no elevation, opens no network connection, opens no other process and doesn't need KOS Engine.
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
#include <limits>
#include <mutex>
#include <queue>
#include <set>
#include <thread>
namespace Gdiplus { using std::max; using std::min; } // its header wants the macros NOMINMAX takes away
#include <gdiplus.h>
#include "Register.h"
#include "Text.h"

namespace
{
    using namespace KosTasks;
    namespace T = KosTasks::Text;

    constexpr UINT_PTR TimerAgain = 1;
    constexpr UINT WM_APP_SAMPLE = WM_APP + 1, WM_APP_FILE = WM_APP + 2, WM_APP_SHOW = WM_APP + 3;
    enum Id { IdProcesses = 100, IdPerformance, IdGrouped, IdTree, IdColumns, IdSearch, IdList, IdResources, IdDetail, IdStrip = 110, IdChart = 111, IdOptions, IdSortBy = 200, IdShow = 300, IdStyle = 400, IdTopmost = 410, IdSortNow, IdExpand, IdCollapse, IdExit };

    // ---------- the styles ----------

    enum class Style { Classic, Rounded, Compact, Count };
    /// Colors and measures of a style (0xBBGGRR; 96ths of an inch). Classic is always light, the other two follow Windows' app mode.
    struct Look
    {
        Style Is = Style::Classic;
        bool Dark = false;
        COLORREF Win = 0, Sheet = 0, Raise = 0, Control = 0, Hover = 0, Press = 0, Line = 0, Line2 = 0, Ink = 0, Muted = 0, Warn = 0, Accent = 0, OnAccent = 0, Group = 0;
        COLORREF Heat[5]{};
        COLORREF Graph[5]{}; // processor, memory, disk, network, graphics card
        int Row = 22, Text = 12, Radius = 0;
    } g_look;
    // the names the drawing uses: Win the window, Sheet the list, Raise the foot, Press the chosen row
    const COLORREF &Win = g_look.Win, &Sheet = g_look.Sheet, &Raise = g_look.Raise, &Control = g_look.Control, &Hover = g_look.Hover, &Press = g_look.Press, &Line = g_look.Line, &Line2 = g_look.Line2,
                   &Ink = g_look.Ink, &Muted = g_look.Muted, &Warn = g_look.Warn, &Accent = g_look.Accent;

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
        l.Dark = style != Style::Classic && WindowsIsDark();
        const auto set = [](COLORREF (&to)[5], COLORREF a, COLORREF b, COLORREF c, COLORREF d, COLORREF e) { to[0] = a; to[1] = b; to[2] = c; to[3] = d; to[4] = e; };
        if (style == Style::Classic)
        {
            l.Win = l.Raise = RGB(240, 240, 240); l.Sheet = l.Control = RGB(255, 255, 255); l.Hover = RGB(229, 243, 255); l.Press = RGB(204, 232, 255);
            l.Line = RGB(222, 222, 222); l.Line2 = RGB(172, 172, 172); l.Ink = RGB(0, 0, 0); l.Muted = RGB(96, 96, 96); l.Warn = RGB(157, 93, 0); l.Accent = RGB(0, 120, 215); l.OnAccent = RGB(255, 255, 255);
            l.Group = RGB(30, 50, 135);
            set(l.Heat, RGB(255, 247, 214), RGB(255, 239, 176), RGB(255, 225, 131), RGB(255, 196, 78), RGB(255, 166, 51));
            set(l.Graph, RGB(17, 125, 187), RGB(139, 18, 174), RGB(77, 166, 12), RGB(167, 79, 1), RGB(17, 125, 187));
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

    struct ColumnInfo { Column Is; const T::Pair* Name; int Width; bool Right; };
    const ColumnInfo Columns[] = {
        { Column::Name, &T::Name, 300, false }, { Column::Pid, &T::Pid, 70, true }, { Column::Cpu, &T::Cpu, 84, true }, { Column::Memory, &T::Memory, 104, true }, { Column::Gpu, &T::Gpu, 78, true },
        { Column::GpuMemory, &T::GpuMemory, 124, true }, { Column::Threads, &T::Threads, 78, true }, { Column::Handles, &T::Handles, 108, true }, { Column::User, &T::User, 130, false }, { Column::Path, &T::Path, 380, false } };
    constexpr DWORD DefaultColumns = 0b0000111101; // name, CPU, memory, GPU, GPU memory
    constexpr const wchar_t* SettingsKey = L"Software\\TheKOS\\Tasks";

    /// What was read from a program's file, on the thread that reads files.
    struct FileInfo { std::wstring Path, Title; HICON Icon = nullptr; };

    constexpr double Gap = std::numeric_limits<double>::quiet_NaN(); // a second nothing was read (minimized): the chart shows a break
    constexpr size_t Seconds = 60;
    struct Resource
    {
        std::wstring Key, Title, Subtitle, Now, Unit, Top; // Unit and Top: what the chart measures, and its highest line. Key: "cpu", "gpu:<luid>", "disk:<n>"...
        std::vector<double> History;
        double Max = 100;
        std::vector<std::pair<std::wstring, std::wstring>> Stats;
        bool Seen = false;
    };

    HINSTANCE g_instance;
    HWND g_window, g_list, g_header, g_search, g_resources, g_detail, g_strip, g_chart, g_tabs[2], g_views[2], g_columns, g_options;
    HFONT g_text, g_bold, g_small, g_big, g_huge, g_icons, g_rail;
    HBRUSH g_winBrush, g_sheetBrush, g_searchBrush;
    HMENU g_menus[3]; // the Classic style's: File, Options, View
    bool g_topmost = false;
    HIMAGELIST g_rowHeight;
    int g_dpi = 96;
    Sampler* g_sampler;
    ProcessList g_processes;
    std::unique_ptr<Sample> g_last;     // the newest reading; its processes move into the list when the list is on screen
    std::vector<Resource> g_resourceList;
    std::map<std::wstring, FileInfo> g_files; // by path
    std::vector<ColumnInfo> g_shown;
    DWORD g_columnMask = DefaultColumns;
    bool g_performance = false, g_paused = false, g_measured = false, g_applying = false, g_mouseOver = false, g_minimized = false;
    enum class Chosen { None, Process, Group } g_chosen = Chosen::None;
    Key g_chosenId;
    Group g_chosenGroup = Group::Apps;
    int g_hot = -1;                     // the row under the mouse
    std::wstring g_resource = L"cpu";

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

    // ---------- the programs' names and icons ----------

    std::wstring TitleOf(const std::wstring& path)
    {
        DWORD ignored = 0;
        const DWORD size = GetFileVersionInfoSizeExW(FILE_VER_GET_NEUTRAL, path.c_str(), &ignored);
        std::vector<uint8_t> info(size);
        struct { WORD Language, Page; }* translation = nullptr;
        wchar_t* text = nullptr;
        UINT length = 0;
        if (!size || !GetFileVersionInfoExW(FILE_VER_GET_NEUTRAL, path.c_str(), 0, size, info.data()) ||
            !VerQueryValueW(info.data(), L"\\VarFileInfo\\Translation", reinterpret_cast<void**>(&translation), &length) || length < sizeof *translation ||
            !VerQueryValueW(info.data(), Fmt(L"\\StringFileInfo\\%04x%04x\\FileDescription", translation->Language, translation->Page).c_str(), reinterpret_cast<void**>(&text), &length)) return L"";
        // any program writes what it likes there: a short single line, or its file's name is shown
        const size_t left = static_cast<size_t>(info.data() + info.size() - reinterpret_cast<const uint8_t*>(text)) / sizeof(wchar_t); // the length is the file's word
        std::wstring title(text, wcsnlen(text, (std::min)(static_cast<size_t>(length), left)));
        std::erase_if(title, Unshowable);
        const size_t first = title.find_first_not_of(L' ');
        return first == std::wstring::npos || title.size() > 80 ? L"" : title.substr(first);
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
            try { info.Title = TitleOf(path); }
            catch (const std::exception&) {} // a version resource too big for the memory: the file's name is shown
            if (FAILED(SHDefExtractIconW(path.c_str(), 0, 0, &info.Icon, nullptr, static_cast<UINT>(Px(16))))) info.Icon = nullptr;
            {
                const std::scoped_lock lock(g_work.Lock);
                g_work.Done.push(std::move(info));
            }
            PostMessageW(g_window, WM_APP_FILE, 0, 0); // it carries nothing: any program can post one
        }
    }

    /// The programs' own names into a reading, and a request for the files not seen yet (on this PC's drives only: a file on a
    /// network drive letter is left alone).
    void NamePrograms(std::vector<Process>& processes)
    {
        static std::map<wchar_t, bool> fixed;
        bool asked = false;
        for (Process& p : processes)
        {
            const auto [file, added] = g_files.try_emplace(p.Path);
            p.Title = file->second.Title;
            if (!added || !IsDrivePath(p.Path)) continue;
            const auto [drive, first] = fixed.try_emplace(p.Path[0]);
            if (first) drive->second = GetDriveTypeW(p.Path.substr(0, 3).c_str()) != DRIVE_REMOTE;
            if (!drive->second) continue;
            const std::scoped_lock lock(g_work.Lock);
            g_work.Wanted.push(p.Path);
            asked = true;
        }
        if (asked) g_work.Ready.notify_one();
        if (g_files.size() < 1000) return;
        // thousands of programs came and went: the ones not running give their icons back
        std::set<std::wstring> running;
        for (const Process& p : processes) running.insert(p.Path);
        std::erase_if(g_files, [&](const auto& file)
        {
            if (running.contains(file.first)) return false;
            if (file.second.Icon) DestroyIcon(file.second.Icon);
            return true;
        });
    }

    // ---------- the list ----------

    bool Focused(HWND window) { return GetFocus() == window; }
    bool ScreenReader() { BOOL on = FALSE; return SystemParametersInfoW(SPI_GETSCREENREADER, 0, &on, 0) && on; }

    /// The mouse is over the rows (not the header, not another window that covers them).
    bool MouseOverRows()
    {
        POINT at;
        RECT rows, header;
        if (g_performance || !GetCursorPos(&at) || WindowFromPoint(at) != g_list) return false;
        ScreenToClient(g_list, &at);
        GetClientRect(g_list, &rows);
        GetClientRect(g_header, &header);
        return at.y >= header.bottom && PtInRect(&rows, at);
    }

    /// The list holds still: only its numbers change. Never before the first numbers, which are what it is sorted by.
    bool Still() { return g_measured && (MouseOverRows() || (Focused(g_list) && ScreenReader())); }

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
        const auto* n = ChosenNode();
        std::wstring text = T::DetailNone();
        if (n)
        {
            text = n->Name + L"\n" + Fmt(T::DetailPid(), n->Id.Pid);
            if (!n->User.empty()) text += L"   " + n->User;
            text += L"   " + (n->Path.empty() ? std::wstring(T::DetailNoPath()) : Shown(n->Path));
            if (!n->Services.empty()) text += L"\n" + Fmt(T::DetailServices(), n->Services.c_str());
        }
        SetText(g_detail, text);
    }

    void ShowStrip()
    {
        std::wstring text = Fmt(T::CountProcesses(), static_cast<int>(g_processes.Nodes().size()));
        if (g_last && g_last->Error) text = Fmt(T::NoList(), g_last->Error);
        else if (g_paused) text += L"   \u00B7   " + std::wstring(T::Paused());
        else if (g_processes.Rows().empty()) text += L"   \u00B7   " + std::wstring(T::NothingFound());
        else if (g_measured && g_mouseOver) text += L"   \u00B7   " + (g_processes.Waiting() ? Fmt(T::StillNew(), static_cast<int>(g_processes.Waiting())) : std::wstring(T::Still()));
        else if (Focused(g_list) && ScreenReader()) text += L"   \u00B7   " + std::wstring(T::StillReader());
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

    std::wstring NameText(const Row& row)
    {
        std::wstring text = row.IsGroup ? GroupName(row.Of) : g_processes.Text(row, Column::Name);
        if (!row.IsGroup)
            if (const auto& services = g_processes.Nodes()[row.Node].Services; !services.empty()) text += L"  " + services;
        if (row.IsGroup || row.HasChildren) text += Fmt(L" (%d)", static_cast<int>(row.Count));
        return text;
    }

    /// A cell's words: the memory in MB, and a decimal comma where Portuguese has one.
    std::wstring Number(const Row& row, Column column)
    {
        if (column == Column::Memory || column == Column::GpuMemory) return FormatMegabytes(static_cast<uint64_t>(g_processes.Value(row, column)), T::Portuguese);
        std::wstring text = g_processes.Text(row, column);
        if (T::Portuguese && (column == Column::Cpu || column == Column::Gpu)) std::replace(text.begin(), text.end(), L'.', L',');
        return text;
    }

    /// What Windows' list says a cell is: what a screen reader reads. The state that is only drawn (open, closed) is said here.
    std::wstring CellText(const Row& row, Column column)
    {
        if (column != Column::Name) return Number(row, column);
        std::wstring text = NameText(row);
        if (!row.IsGroup && g_processes.Nodes()[row.Node].Ended) text += std::wstring(L", ") + T::Ended();
        if (!row.IsGroup && g_processes.Nodes()[row.Node].Suspended) text += std::wstring(L", ") + T::Suspended();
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
        SaveSetting(L"Columns", g_columnMask);
        SaveSetting(L"Sort", static_cast<DWORD>(g_processes.SortColumn()));
        SaveSetting(L"Descending", g_processes.Descending());
        SaveSetting(L"Tree", g_processes.CurrentView() == View::Tree);
        SaveSetting(L"Style", static_cast<DWORD>(g_look.Is));
        SaveSetting(L"Topmost", g_topmost);
        WINDOWPLACEMENT place{ sizeof place };
        if (GetWindowPlacement(g_window, &place)) RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"Window", REG_BINARY, &place, sizeof place);
    }

    void ReadSettings()
    {
        g_columnMask = (ReadSetting(L"Columns", DefaultColumns) & ((1u << static_cast<int>(Column::Count)) - 1)) | 1; // the name is always there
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
        for (const ColumnInfo& c : Columns)
        {
            if (!(g_columnMask & (1u << static_cast<int>(c.Is)))) continue;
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
            if (i) Item(menu, IdShow + i, (*c.Name)(), (g_columnMask & (1u << i)) != 0);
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

    /// The Classic style's menus are filled as they open, so their marks are always right.
    void FillMenu(HMENU menu)
    {
        if (!menu) return; // any program can send the message this comes from
        for (int i = 0; i < 3; i++)
        {
            if (menu != g_menus[i]) continue;
            while (DeleteMenu(menu, 0, MF_BYPOSITION)) {}
            if (i == 0) Item(menu, IdExit, T::Exit());
            else if (i == 1) FillOptions(menu);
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

    int Indent(const Row& row) { return Px(12) + Px(18) * (row.Depth + (row.IsGroup || g_processes.CurrentView() == View::Tree ? 0 : 1)); }

    void DrawRow(HDC dc, int index)
    {
        const auto& rows = g_processes.Rows();
        RECT all;
        if (index < 0 || index >= static_cast<int>(rows.size()) || !ListView_GetItemRect(g_list, index, &all, LVIR_BOUNDS)) return;
        const Row& row = rows[index];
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
                    const COLORREF heat = g_look.Heat[node->Ended ? 0 : Heat(c.Is, g_processes.Value(row, c.Is))];
                    Fill(dc, cell, chosen || index == g_hot ? Mix(heat, back, 50) : heat);
                }
                if (g_look.Is == Style::Classic) Fill(dc, { cell.left, cell.top, cell.left + 1, cell.bottom }, Line);
                if (row.IsGroup) continue;
                InflateRect(&cell, -Px(g_look.Is == Style::Classic ? 6 : 12), 0);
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
                if (file != g_files.end() && file->second.Icon) DrawIconEx(dc, part.left, top, file->second.Icon, size, size, 0, nullptr, DI_NORMAL);
                else Rounded(dc, { part.left, top, part.left + size, top + size }, g_look.Radius ? Px(3) : 0, Control, Line2);
                part.left += size + Px(8);
            }
            const std::wstring name = row.IsGroup ? GroupName(row.Of) : g_processes.Text(row, Column::Name);
            const HFONT font = !row.IsGroup ? g_text : g_look.Is == Style::Classic ? g_big : g_bold;
            Write(dc, name, part, font, row.IsGroup ? g_look.Group : ink);
            part.left += WidthOf(dc, name, font) + Px(6);
            std::wstring after = row.IsGroup || row.HasChildren ? Fmt(L"(%d)", static_cast<int>(row.Count)) : L"";
            if (node && !node->Services.empty()) after += (after.empty() ? L"" : L"  ") + node->Services;
            if (node && node->Ended) after += std::wstring(after.empty() ? L"" : L"  ") + T::Ended();
            else if (node && node->Suspended) after += std::wstring(after.empty() ? L"" : L"  ") + T::Suspended();
            if (part.left < part.right) Write(dc, after, part, row.IsGroup ? font : g_text, row.IsGroup ? g_look.Group : Muted);
        }
        if (ShowsFocus(g_list) && (ListView_GetItemState(g_list, index, LVIS_FOCUSED) & LVIS_FOCUSED)) Frame(dc, all, g_look.Is == Style::Classic ? Accent : Ink);
    }

    void DrawHeader(HDC dc, const RECT& r)
    {
        const bool classic = g_look.Is == Style::Classic;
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
            if (PtInRect(&cell, mouse)) Fill(dc, cell, Hover);
            if (classic || i) Fill(dc, { cell.left, classic ? cell.top : cell.top + Px(12), cell.left + (i ? 1 : 0), classic ? cell.bottom : cell.bottom - Px(10) }, Line);
            std::wstring total;
            if (g_last && g_measured)
            {
                const double memory = g_last->MemoryTotal ? 100.0 * static_cast<double>(g_last->MemoryTotal - g_last->MemoryAvailable) / static_cast<double>(g_last->MemoryTotal) : 0;
                if (is == Column::Cpu || is == Column::Memory || is == Column::Gpu) total = Fmt(L"%.0f%%", is == Column::Cpu ? g_last->Cpu : is == Column::Gpu ? g_last->Gpu() : memory);
            }
            // where it is sorted: a small arrow in the middle of the top edge
            if (on) Write(dc, g_processes.Descending() ? L"\uE70D" : L"\uE70E", { cell.left, cell.top + Px(1), cell.right, cell.top + Px(11) }, g_icons, Muted, DT_CENTER);
            InflateRect(&cell, -Px(classic ? 6 : 12), 0);
            const UINT align = g_shown[i].Right ? DT_RIGHT : DT_LEFT;
            RECT top = cell, bottom = cell;
            top.top += Px(8); top.bottom = top.top + Px(20);
            bottom.top = top.bottom; bottom.bottom -= Px(3);
            Write(dc, total, top, g_big, Ink, align);
            Write(dc, (*g_shown[i].Name)(), bottom, g_text, Muted, align);
        }
        Fill(dc, { r.left, r.bottom - 1, r.right, r.bottom }, Line);
    }

    /// A Windows button drawn in the style: a page's tab (Classic: a tab; the others: an item of the rail at the left), one of the two
    /// views, or a plain button.
    LRESULT DrawButton(const NMCUSTOMDRAW& draw)
    {
        if (draw.dwDrawStage != CDDS_PREPAINT) return CDRF_DODEFAULT;
        const HWND button = draw.hdr.hwndFrom;
        const int id = static_cast<int>(draw.hdr.idFrom);
        const bool tab = id == IdProcesses || id == IdPerformance, hot = (draw.uItemState & CDIS_HOT) != 0, on = Button_GetCheck(button) == BST_CHECKED;
        wchar_t text[64];
        GetWindowTextW(button, text, ARRAYSIZE(text));
        Buffered(draw.hdc, draw.rc, [&](HDC dc)
        {
            RECT r = draw.rc;
            Fill(dc, r, Win);
            if (tab && g_look.Is == Style::Classic)
            {
                // the chosen one stands a little higher and joins the page under it
                RECT box = r;
                if (!on) box.top += Px(2);
                Fill(dc, box, on ? Sheet : hot ? Hover : Win);
                Fill(dc, { box.left, box.top, box.right, box.top + 1 }, Line);
                Fill(dc, { box.left, box.top, box.left + 1, box.bottom }, Line);
                Fill(dc, { box.right - 1, box.top, box.right, box.bottom }, Line);
                if (!on) Fill(dc, { box.left, box.bottom - 1, box.right, box.bottom }, Line);
                Write(dc, text, box, g_text, Ink, DT_CENTER);
            }
            else if (tab)
            {
                if (on || hot) Rounded(dc, r, Px(g_look.Radius), on ? Control : Hover, on ? Control : Hover);
                const int middle = (r.top + r.bottom) / 2;
                if (on) Rounded(dc, { r.left, middle - Px(8), r.left + Px(3), middle + Px(8) }, Px(1), Accent, Accent);
                RECT icon{ r.left, r.top, r.left + Px(40), r.bottom };
                Write(dc, id == IdProcesses ? L"\uE8FD" : L"\uE9D9", icon, g_rail, on ? Accent : Ink, DT_CENTER);
                if (r.right - r.left > Px(48)) Write(dc, text, { icon.right + Px(4), r.top, r.right, r.bottom }, on ? g_bold : g_text, Ink);
            }
            else
            {
                Rounded(dc, r, Px(g_look.Radius), on ? Accent : hot ? Hover : Control, on ? Accent : Line);
                Write(dc, text, r, g_text, on ? g_look.OnAccent : Ink, DT_CENTER);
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
            Fill(dc, { r.left, r.top, r.right, r.top + 1 }, Line);
            r.top++;
            if (id == IdStrip) { r.right -= Px(12); Write(dc, text, r, g_small, g_paused ? Warn : Muted, DT_RIGHT); return; }
            // the process chosen: its name with its services after it, then its number, user and path
            r.left += Px(12);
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
    std::wstring GigaText(uint64_t bytes) { return Fmt(L"%.1f GB", static_cast<double>(bytes) / (1024.0 * 1024 * 1024)); }

    void Measure(const std::wstring& key, const std::wstring& title, const std::wstring& subtitle, double value, const std::wstring& now, const std::wstring& unit, const std::wstring& top, std::vector<std::pair<std::wstring, std::wstring>> stats)
    {
        auto found = std::find_if(g_resourceList.begin(), g_resourceList.end(), [&](const Resource& r) { return r.Key == key; });
        if (found == g_resourceList.end()) { g_resourceList.push_back({ key }); found = g_resourceList.end() - 1; }
        Resource& r = *found;
        r.Title = title; r.Subtitle = subtitle; r.Now = now; r.Unit = unit; r.Top = top; r.Stats = std::move(stats); r.Seen = true;
        r.History.push_back(value);
        if (r.History.size() > Seconds) r.History.erase(r.History.begin());
        if (key.starts_with(L"net:"))
        {
            // no top of its own: the next round number over the busiest second shown
            double most = 1e5;
            for (const double v : r.History) if (v > most) most = v;
            r.Max = std::pow(10, std::ceil(std::log10(most)));
            for (const double part : { 0.2, 0.5 }) if (most <= r.Max * part) { r.Max *= part; break; }
            r.Top = BitsText(r.Max);
        }
    }

    void MeasureAll(const Sample& s)
    {
        if (!s.Measured || s.Early) return;
        for (Resource& r : g_resourceList) r.Seen = false;
        const ULONGLONG up = GetTickCount64() / 1000;
        Measure(L"cpu", T::Cpu(), s.CpuName, s.Cpu, FormatPercent(s.Cpu), Fmt(T::PercentUse()), L"100%",
            { { T::Utilization(), FormatPercent(s.Cpu) }, { T::Speed(), s.Mhz > 0 ? Fmt(L"%.2f GHz", s.Mhz / 1000) : L"\u2013" }, { T::Processes(), std::to_wstring(s.Processes.size()) }, { T::Threads(), std::to_wstring(s.Threads) },
              { T::UpTime(), Fmt(L"%llu:%02llu:%02llu", up / 3600, up / 60 % 60, up % 60) } });
        const uint64_t used = s.MemoryTotal - s.MemoryAvailable;
        Measure(L"memory", T::Memory(), GigaText(s.MemoryTotal), s.MemoryTotal ? 100.0 * static_cast<double>(used) / static_cast<double>(s.MemoryTotal) : 0, GigaText(used), T::MemoryUse(), GigaText(s.MemoryTotal),
            { { T::InUse(), GigaText(used) }, { T::Available(), GigaText(s.MemoryAvailable) }, { T::Committed(), GigaText(s.Committed) + L" / " + GigaText(s.CommitLimit) }, { T::Cached(), GigaText(s.Cached) } });
        for (const GpuCard& c : s.Cards)
        {
            std::vector<std::pair<std::wstring, std::wstring>> stats{ { T::Utilization(), FormatPercent(c.Use) }, { T::GpuMemory(), GigaText(c.Used) + L" / " + GigaText(c.Memory) } };
            if (c.Celsius > 0) stats.emplace_back(T::Temperature(), Fmt(L"%.0f \u00B0C", c.Celsius));
            Measure(L"gpu:" + std::to_wstring(c.Luid), T::Gpu(), c.Name, c.Use, FormatPercent(c.Use), Fmt(T::PercentUse()), L"100%", std::move(stats));
        }
        for (const Disk& d : s.Disks)
            Measure(L"disk:" + std::to_wstring(d.Number), Fmt(T::DiskN(), d.Number) + (d.Letters.empty() ? L"" : L" (" + d.Letters + L")"), d.Model, d.Active, FormatPercent(d.Active), T::ActiveTime(), L"100%",
                { { T::ActiveTime(), FormatPercent(d.Active) }, { T::Read(), RateText(d.Read) }, { T::Write(), RateText(d.Write) }, { T::Response(), Fmt(L"%.1f ms", d.Response) } });
        for (const Network& n : s.Networks)
            Measure(L"net:" + std::to_wstring(n.Luid), n.Name, n.Adapter, n.Send + n.Receive, BitsText(n.Send + n.Receive), T::Throughput(), L"",
                { { T::Send(), BitsText(n.Send) }, { T::Receive(), BitsText(n.Receive) }, { T::LinkSpeed(), BitsText(n.Link) } });
        if (g_last && !s.Cards.empty()) std::erase_if(g_resourceList, [](const Resource& r) { return !r.Seen; }); // unplugged (never while the counters are only opening)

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
        if (g_performance)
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

    /// The last minute as a line, the newest second at the right edge; a second without a reading is a break in it. GDI+ smooths it: a
    /// few lines a second don't pay for the tens of megabytes a Direct2D device takes.
    void DrawHistory(HDC dc, const RECT& r, const Resource& resource, bool big)
    {
        static const bool started = [] { ULONG_PTR token; const Gdiplus::GdiplusStartupInput input; return Gdiplus::GdiplusStartup(&token, &input, nullptr) == Gdiplus::Ok; }();
        const COLORREF color = g_look.Graph[resource.Key == L"memory" ? 1 : resource.Key.starts_with(L"disk:") ? 2 : resource.Key.starts_with(L"net:") ? 3 : resource.Key.starts_with(L"gpu:") ? 4 : 0];
        const COLORREF paper = g_look.Dark ? Mix(Sheet, RGB(0, 0, 0), 30) : RGB(255, 255, 255);
        Rounded(dc, r, big ? Px(g_look.Radius) : g_look.Radius ? Px(3) : 0, paper, g_look.Is == Style::Classic ? color : Mix(paper, color, 60));
        if (!started) return;
        const auto width = static_cast<float>(r.right - r.left), height = static_cast<float>(r.bottom - r.top);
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
        const size_t span = big ? Seconds : Seconds / 2, count = (std::min)(resource.History.size(), span);
        const auto value = [&](size_t i) { return resource.History[resource.History.size() - count + i]; }; // from the oldest shown
        for (size_t i = 0; i < count;)
        {
            std::vector<Gdiplus::PointF> line;
            for (; i < count && !std::isnan(value(i)); i++)
                line.emplace_back(static_cast<float>(r.right) - static_cast<float>(count - 1 - i) * width / static_cast<float>(span - 1),
                                  static_cast<float>(r.bottom) - 2 - static_cast<float>(std::clamp(value(i) / resource.Max, 0.0, 1.0)) * (height - 4));
            if (line.size() > 1)
            {
                std::vector<Gdiplus::PointF> area = line;
                area.emplace_back(line.back().X, static_cast<float>(r.bottom));
                area.emplace_back(line.front().X, static_cast<float>(r.bottom));
                graphics.FillPolygon(&under, area.data(), static_cast<INT>(area.size()));
                graphics.DrawLines(&pen, line.data(), static_cast<INT>(line.size()));
            }
            if (line.empty()) i++; // a second without a reading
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
            if (g_look.Is != Style::Classic) InflateRect(&r, -Px(6), -Px(1));
            const bool focus = (item.itemState & ODS_FOCUS) && !(item.itemState & ODS_NOFOCUSRECT);
            if (item.itemState & ODS_SELECTED) Rounded(dc, r, Px(g_look.Radius), Press, focus ? Ink : Press);
            const RECT chart{ r.left + Px(8), r.top + Px(8), r.left + Px(72), r.bottom - Px(8) };
            DrawHistory(dc, chart, resource, false);
            RECT text{ chart.right + Px(10), chart.top, r.right - Px(6), (chart.top + chart.bottom) / 2 };
            Write(dc, resource.Title, text, g_look.Is == Style::Classic ? g_big : g_bold, Ink);
            OffsetRect(&text, 0, text.bottom - text.top);
            Write(dc, resource.Now, text, g_small, Muted);
        });
    }

    void DrawChart(HDC dc, RECT r)
    {
        Fill(dc, r, Sheet);
        const Resource* resource = ChosenResource();
        if (!resource) return;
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
        for (const auto& [name, value] : r->Stats) text += L". " + name + L": " + value;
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
        for (const HFONT font : { g_text, g_bold, g_small, g_big, g_huge, g_icons, g_rail }) if (font) DeleteObject(font);
        const bool classic = g_look.Is == Style::Classic;
        g_text = Font(g_look.Text, FW_NORMAL, L"Segoe UI");
        g_bold = Font(g_look.Text, FW_SEMIBOLD, L"Segoe UI");
        g_small = Font(12, FW_NORMAL, L"Segoe UI");
        g_big = Font(classic ? 16 : 15, classic ? FW_NORMAL : FW_SEMIBOLD, L"Segoe UI");
        g_huge = Font(classic ? 26 : 22, classic ? FW_NORMAL : FW_SEMIBOLD, L"Segoe UI");
        g_icons = Font(8, FW_NORMAL, L"Segoe MDL2 Assets", ANTIALIASED_QUALITY);
        g_rail = Font(16, FW_NORMAL, L"Segoe Fluent Icons", ANTIALIASED_QUALITY);
        for (const HWND child : { g_list, g_search, g_resources, g_detail, g_strip, g_tabs[0], g_tabs[1], g_views[0], g_views[1], g_columns, g_options }) SetWindowFont(child, g_text, FALSE);
        if (g_rowHeight) ImageList_Destroy(g_rowHeight);
        g_rowHeight = ImageList_Create(1, Px(g_look.Row), ILC_COLOR, 1, 1); // the way to give Windows' list a row height
        ListView_SetImageList(g_list, g_rowHeight, LVSIL_SMALL);
        ListBox_SetItemHeight(g_resources, 0, Px(58));
    }

    /// Where the search box's frame is (Classic: at the right of the tabs; Rounded: in the middle of a band of its own; Compact: in
    /// the middle of the only band), and where the page's card starts.
    struct Places { RECT Search, Sheet, Title; };
    int g_buttonsWidth; // the views, Columns and Options side by side
    int LeastWidth() { return g_look.Is == Style::Classic ? 560 : 820; }
    Places PlacesNow()
    {
        RECT c;
        GetClientRect(g_window, &c);
        const int width = c.right;
        if (g_look.Is == Style::Classic) return { { width - Px(232), Px(3), width - Px(6), Px(25) }, { 0, Px(28), c.right, c.bottom }, {} };
        const int box = (std::min)(Px(360), width * 34 / 100), middle = width / 2;
        if (g_look.Is == Style::Rounded) return { { middle - box / 2, Px(8), middle + box / 2, Px(40) }, { Px(188), Px(92), c.right - Px(8), c.bottom - Px(8) }, { Px(196), Px(50), Px(420), Px(84) } };
        // in the one band, the title at its left and the buttons at its right come first
        const int right = (std::min)(middle + box / 2 - Px(40), width - g_buttonsWidth - Px(24)), left = (std::max)(right - box, Px(200));
        return { { left, Px(11), right, Px(43) }, { Px(52), Px(54), c.right, c.bottom }, { Px(64), Px(8), Px(230), Px(46) } };
    }

    void Place()
    {
        const bool classic = g_look.Is == Style::Classic;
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
            int x = Px(4);
            for (const HWND tab : g_tabs) { const int w = width(tab, 16); put(tab, x, Px(4), w, places.Sheet.top - Px(4)); x += w; }
        }
        else
            for (int i = 0; i < 2; i++) put(g_tabs[i], Px(6), Px(g_look.Is == Style::Rounded ? 50 : 60) + i * Px(40), g_look.Is == Style::Rounded ? Px(174) : Px(40), Px(36));
        int x = places.Sheet.right - Px(g_look.Is == Style::Rounded ? 0 : 10);
        const int y = g_look.Is == Style::Rounded ? Px(52) : Px(12);
        for (const HWND button : { g_options, g_columns, g_views[1], g_views[0] }) { const int w = width(button, 22); x -= w; put(button, x, y, w, Px(30)); x -= Px(button == g_views[1] ? 4 : 8); }
        ReleaseDC(g_window, dc);
        RECT inner = places.Sheet;
        if (g_look.Is == Style::Rounded) InflateRect(&inner, -Px(1), -Px(4)); // inside the card's line and its round corners
        else if (!classic) { inner.left++; inner.top++; }
        const int foot = Px(classic ? 42 : 46), strip = (inner.right - inner.left) * 45 / 100;
        put(g_list, inner.left, inner.top, inner.right - inner.left, inner.bottom - inner.top - foot);
        put(g_detail, inner.left, inner.bottom - foot, inner.right - inner.left - strip, foot);
        put(g_strip, inner.right - strip, inner.bottom - foot, strip, foot);
        const int side = Px(classic ? 210 : 236);
        put(g_resources, inner.left, inner.top + Px(4), side, inner.bottom - inner.top - Px(8));
        put(g_chart, inner.left + side, inner.top, inner.right - inner.left - side, inner.bottom - inner.top);
        FitColumns();
        InvalidateRect(g_window, nullptr, FALSE);
    }

    void ShowPage(bool performance)
    {
        g_performance = performance;
        for (const HWND window : { g_list, g_strip, g_detail }) ShowWindow(window, performance ? SW_HIDE : SW_SHOW);
        for (const HWND window : { g_views[0], g_views[1], g_columns }) ShowWindow(window, performance || g_look.Is == Style::Classic ? SW_HIDE : SW_SHOW); // Classic has them in its menus
        ShowWindow(g_options, g_look.Is == Style::Classic ? SW_HIDE : SW_SHOW);
        for (const HWND window : { g_resources, g_chart }) ShowWindow(window, performance ? SW_SHOW : SW_HIDE);
        Button_SetCheck(g_tabs[0], performance ? BST_UNCHECKED : BST_CHECKED);
        Button_SetCheck(g_tabs[1], performance ? BST_CHECKED : BST_UNCHECKED);
        if (!performance) ApplyProcesses(false);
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
        const COLORREF caption = look.Is == Style::Classic ? 0xFFFFFFFF : Win; // 0xFFFFFFFF: Windows' own
        DwmSetWindowAttribute(g_window, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
        DwmSetWindowAttribute(g_window, DWMWA_CAPTION_COLOR, &caption, sizeof caption);
        const HMENU before = GetMenu(g_window);
        HMENU bar = nullptr;
        if (look.Is == Style::Classic)
        {
            bar = CreateMenu();
            const T::Pair* names[] = { &T::MenuFile, &T::MenuOptions, &T::MenuView };
            for (int i = 0; i < 3; i++) SubMenu(bar, g_menus[i] = CreatePopupMenu(), (*names[i])());
        }
        SetMenu(g_window, bar);
        if (before) DestroyMenu(before);
        if (!bar) for (HMENU& menu : g_menus) menu = nullptr;
        ListView_SetBkColor(g_list, Sheet);
        ListView_SetTextBkColor(g_list, Sheet);
        ListView_SetTextColor(g_list, Ink);
        for (const HWND window : { g_list, g_resources, g_search }) SetWindowTheme(window, look.Dark ? L"DarkMode_Explorer" : L"Explorer", nullptr);
        MakeFonts();
        MakeColumns();
        RECT now;
        GetWindowRect(g_window, &now);
        if (!IsZoomed(g_window) && !IsIconic(g_window) && now.right - now.left < Px(LeastWidth())) // a narrow window that was fine for Classic
            SetWindowPos(g_window, nullptr, 0, 0, Px(LeastWidth()), now.bottom - now.top, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        Place();
        ShowPage(g_performance);
        RedrawWindow(g_window, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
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
        if (!g_performance) ApplyProcesses(Still());
        g_measured = g_measured || g_last->Measured;
        if (!g_performance) InvalidateRect(g_header, nullptr, FALSE);
    }

    void CopyChosen()
    {
        const auto* n = ChosenNode();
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
                layout->pwpos->cy = Px(50);
                layout->prc->top = Px(50);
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
                    const int from = bounds.left + Indent(r) - Px(8), x = GET_X_LPARAM(lParam);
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
                break;
            default: break;
        }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    void ListKey(WORD key)
    {
        const int row = ListView_GetNextItem(g_list, -1, LVNI_FOCUSED);
        const auto& rows = g_processes.Rows();
        if (key == 'C' && GetKeyState(VK_CONTROL) < 0) { CopyChosen(); return; }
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
                    RECT names{};
                    GetClientRect(g_header, &names);
                    all.top = (std::max)(last.bottom, names.bottom);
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
        g_views[0] = Child(WC_BUTTONW, T::Grouped(), choice | WS_GROUP | WS_TABSTOP, IdGrouped);
        g_views[1] = Child(WC_BUTTONW, T::Tree(), choice, IdTree);
        g_columns = Child(WC_BUTTONW, T::Columns(), WS_VISIBLE | WS_GROUP | WS_TABSTOP | BS_PUSHBUTTON, IdColumns);
        g_options = Child(WC_BUTTONW, T::Options(), WS_VISIBLE | WS_GROUP | WS_TABSTOP | BS_PUSHBUTTON, IdOptions);
        g_strip = Child(WC_STATICW, L"", WS_VISIBLE | SS_LEFT | SS_NOPREFIX, IdStrip);
        g_list = Child(WC_LISTVIEWW, T::Processes(), WS_VISIBLE | WS_TABSTOP | WS_GROUP | LVS_REPORT | LVS_OWNERDATA | LVS_SINGLESEL | LVS_SHOWSELALWAYS, IdList);
        g_detail = Child(WC_STATICW, L"", WS_VISIBLE | SS_LEFT | SS_NOPREFIX, IdDetail);
        Child(WC_STATICW, T::Resources(), SS_LEFT, 0); // the same, for the list
        g_resources = Child(WC_LISTBOXW, T::Resources(), WS_TABSTOP | WS_GROUP | WS_VSCROLL | LBS_OWNERDRAWFIXED | LBS_HASSTRINGS | LBS_NOTIFY | LBS_NOINTEGRALHEIGHT, IdResources);
        g_chart = Child(L"KosTasksChart", L"", WS_TABSTOP | WS_GROUP, IdChart);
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
        if (g_look.Is != Style::Classic) Write(dc, g_performance ? T::Performance() : T::Processes(), places.Title, g_big, Ink);
        Rounded(dc, places.Search, Px(g_look.Radius) / 2, Control, Focused(g_search) ? Accent : g_look.Is == Style::Classic ? Line2 : Line);
        if (g_look.Is == Style::Rounded) Rounded(dc, places.Sheet, Px(g_look.Radius), Sheet, Line);
        else
        {
            Fill(dc, places.Sheet, Sheet);
            Fill(dc, { places.Sheet.left, places.Sheet.top - (g_look.Is == Style::Classic ? 1 : 0), places.Sheet.right, places.Sheet.top + (g_look.Is == Style::Classic ? 0 : 1) }, Line);
            if (g_look.Is == Style::Compact) Fill(dc, { places.Sheet.left, places.Sheet.top, places.Sheet.left + 1, places.Sheet.bottom }, Line);
        }
    }

    /// What a menu's item or a button asks for.
    void Command(int id)
    {
        if (id >= IdStyle && id < IdStyle + static_cast<int>(Style::Count)) { Wear(LookOf(static_cast<Style>(id - IdStyle))); return; }
        if (id > IdShow && id < IdShow + static_cast<int>(Column::Count)) { g_columnMask ^= 1u << (id - IdShow); MakeColumns(); return; }
        if (id >= IdSortBy && id < IdSortBy + static_cast<int>(Column::Count)) { SortBy(static_cast<Column>(id - IdSortBy)); return; }
        const auto below = [](HWND button) { RECT r; GetWindowRect(button, &r); return POINT{ r.left, r.bottom + Px(4) }; };
        switch (id)
        {
            case IdProcesses: case IdPerformance: if (g_performance != (id == IdPerformance)) ShowPage(id == IdPerformance); break;
            case IdGrouped: case IdTree:
            {
                const View view = id == IdTree ? View::Tree : View::Grouped;
                Button_SetCheck(g_views[0], view == View::Grouped ? BST_CHECKED : BST_UNCHECKED);
                Button_SetCheck(g_views[1], view == View::Tree ? BST_CHECKED : BST_UNCHECKED);
                if (view != g_processes.CurrentView()) { g_processes.SetView(view); ShowRows(); }
                break;
            }
            case IdColumns: PopUp(below(g_columns), FillColumns); break;
            case IdOptions:
                PopUp(below(g_options), [](HMENU menu)
                {
                    FillOptions(menu);
                    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
                    Item(menu, IdExpand, T::ExpandAll());
                    Item(menu, IdCollapse, T::CollapseAll());
                });
                break;
            case IdTopmost: g_topmost = !g_topmost; SetWindowPos(g_window, g_topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); break;
            case IdSortNow: g_processes.SetSort(g_processes.SortColumn(), g_processes.Descending()); ShowRows(); break;
            case IdExpand: case IdCollapse: g_processes.ExpandAll(id == IdExpand); ShowRows(); break;
            case IdExit: PostMessageW(g_window, WM_CLOSE, 0, 0); break;
            default: break;
        }
    }

    LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WM_CREATE: g_window = window; return 0;
            case WM_ERASEBKGND: return 1;
            case WM_PAINT: PaintWindow(window, PaintFrame); return 0;
            case WM_SIZE:
                if (!g_list) return 0;
                if (wParam == SIZE_MINIMIZED) { g_minimized = true; g_sampler->Pause(true); return 0; }
                if (g_sampler)
                {
                    if (g_minimized) for (Resource& r : g_resourceList) { r.History.push_back(Gap); if (r.History.size() > Seconds) r.History.erase(r.History.begin()); }
                    g_minimized = false;
                    g_sampler->Pause(false);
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
            case WM_GETMINMAXINFO: reinterpret_cast<MINMAXINFO*>(lParam)->ptMinTrackSize = { Px(LeastWidth()), Px(400) }; return 0;
            case WM_APP_SAMPLE: if (auto sample = g_sampler ? g_sampler->Take() : nullptr) TakeSample(std::move(sample)); return 0;
            case WM_APP_FILE:
            {
                const std::scoped_lock lock(g_work.Lock);
                for (; !g_work.Done.empty(); g_work.Done.pop())
                {
                    FileInfo& file = g_files[g_work.Done.front().Path];
                    if (file.Icon) DestroyIcon(file.Icon);
                    file = std::move(g_work.Done.front());
                }
                InvalidateRect(g_list, nullptr, FALSE);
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
                if (header->code == NM_CUSTOMDRAW) return DrawButton(*reinterpret_cast<const NMCUSTOMDRAW*>(lParam));
                return 0;
            }
            case WM_MEASUREITEM: reinterpret_cast<MEASUREITEMSTRUCT*>(lParam)->itemHeight = static_cast<UINT>(Px(58)); return TRUE;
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
                    if (g_performance && *text) ShowPage(false);
                    g_processes.SetFilter(text);
                    ShowRows();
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
            case WM_SETFOCUS: SetFocus(g_performance ? g_resources : g_list); return 0;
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
        if (control && message.wParam == 'F') { SetFocus(g_search); SendMessageW(g_search, EM_SETSEL, 0, -1); return true; }
        if (control && message.wParam == VK_TAB) { ShowPage(!g_performance); SetFocus(g_performance ? g_resources : g_list); return true; }
        if (message.wParam == VK_F5) { Command(IdSortNow); return true; }
        if (message.wParam == VK_DOWN && Focused(g_search) && !g_performance)
        {
            SetFocus(g_list);
            if (ListView_GetNextItem(g_list, -1, LVNI_SELECTED) < 0) ListView_SetItemState(g_list, 0, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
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
        if (Shortcut(message) || IsDialogMessageW(g_window, &message)) continue;
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 0;
}
