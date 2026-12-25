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
#include <d2d1.h>
#include <d2d1helper.h>
#include <dwmapi.h>
#include <shellapi.h>
#include <shlobj.h>
#include <uxtheme.h>
#include <wrl/client.h>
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
#include "Register.h"
#include "Text.h"

namespace
{
    using Microsoft::WRL::ComPtr;
    using namespace KosTasks;
    namespace T = KosTasks::Text;

    constexpr UINT WM_APP_SAMPLE = WM_APP + 1, WM_APP_FILE = WM_APP + 2, WM_APP_SHOW = WM_APP + 3;
    enum Id { IdProcesses = 100, IdPerformance, IdGrouped, IdTree, IdColumns, IdSearch, IdList, IdResources, IdDetail, IdTotals, IdStrip, IdChart, IdSortBy = 200, IdShow = 300 };

    // the approved preview's colors (0xBBGGRR)
    constexpr COLORREF Win = RGB(8, 8, 10), Sheet = RGB(14, 14, 17), Raise = RGB(20, 20, 24), Control = RGB(24, 24, 28), Hover = RGB(28, 28, 33), Press = RGB(37, 37, 43),
                       Line = RGB(35, 35, 39), Line2 = RGB(53, 53, 60), Light = RGB(236, 236, 238), Muted = RGB(142, 142, 150), Warn = RGB(232, 180, 90), Accent = RGB(77, 163, 255);
    constexpr COLORREF HeatBack[] = { Sheet, RGB(20, 20, 23), RGB(27, 27, 30), RGB(37, 37, 40), RGB(50, 50, 53) };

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
        { Column::Name, &T::Name, 300, false }, { Column::Pid, &T::Pid, 70, true }, { Column::Cpu, &T::Cpu, 84, true }, { Column::Memory, &T::Memory, 96, true }, { Column::Gpu, &T::Gpu, 78, true },
        { Column::GpuMemory, &T::GpuMemory, 124, true }, { Column::Threads, &T::Threads, 78, true }, { Column::Handles, &T::Handles, 108, true }, { Column::User, &T::User, 130, false }, { Column::Path, &T::Path, 380, false } };
    constexpr DWORD DefaultColumns = 0b0000111111; // name, PID, CPU, memory, GPU, GPU memory
    constexpr const wchar_t* SettingsKey = L"Software\\TheKOS\\Tasks";

    /// What was read from a program's file, on the thread that reads files.
    struct FileInfo { std::wstring Path, Title; HICON Icon = nullptr; };

    constexpr double Gap = std::numeric_limits<double>::quiet_NaN(); // a second nothing was read (minimized): the chart shows a break
    constexpr size_t Seconds = 60;
    struct Resource
    {
        std::wstring Key, Title, Subtitle, Now; // Key: "cpu", "gpu:<luid>", "disk:<n>"...
        std::vector<double> History;
        double Max = 100;
        std::vector<std::pair<std::wstring, std::wstring>> Stats;
        bool Seen = false;
    };

    HINSTANCE g_instance;
    HWND g_window, g_list, g_header, g_search, g_resources, g_detail, g_totals, g_strip, g_chart, g_tabs[2], g_views[2], g_columns;
    HFONT g_text, g_bold, g_small, g_big, g_huge, g_icons;
    HBRUSH g_winBrush, g_sheetBrush, g_searchBrush;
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
    ComPtr<ID2D1Factory> g_d2d;
    ComPtr<ID2D1DCRenderTarget> g_target;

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

    /// What Windows' list says a cell is: what a screen reader reads. The state that is only drawn (open, closed) is said here.
    std::wstring CellText(const Row& row, Column column)
    {
        if (column != Column::Name) return g_processes.Text(row, column);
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
        WINDOWPLACEMENT place{ sizeof place };
        if (GetWindowPlacement(g_window, &place)) RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"Window", REG_BINARY, &place, sizeof place);
    }

    void ReadSettings()
    {
        g_columnMask = (ReadSetting(L"Columns", DefaultColumns) & ((1u << static_cast<int>(Column::Count)) - 1)) | 1; // the name is always there
        const DWORD sort = ReadSetting(L"Sort", static_cast<DWORD>(Column::Cpu));
        g_processes.SetSort(sort < static_cast<DWORD>(Column::Count) ? static_cast<Column>(sort) : Column::Cpu, ReadSetting(L"Descending", 1) != 0);
        g_processes.SetView(ReadSetting(L"Tree", 0) ? View::Tree : View::Grouped);
        wchar_t language[8] = L"";
        DWORD size = sizeof language;
        T::Portuguese = RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS", L"Language", RRF_RT_REG_SZ, nullptr, language, &size) == ERROR_SUCCESS && wcscmp(language, L"pt-BR") == 0;
    }

    // ---------- columns ----------

    /// The name takes the width the others leave. The scroll bar's place is always kept, so nothing moves when it comes or goes.
    void FitColumns()
    {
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

    void ColumnsMenu(POINT at)
    {
        const HMENU menu = CreatePopupMenu(), sort = CreatePopupMenu();
        for (const ColumnInfo& c : Columns)
        {
            const UINT i = static_cast<UINT>(c.Is);
            if (i) AppendMenuW(menu, MF_STRING | (g_columnMask & (1u << i) ? MF_CHECKED : 0), IdShow + i, (*c.Name)());
            AppendMenuW(sort, MF_STRING | (g_processes.SortColumn() == c.Is ? MF_CHECKED : 0), IdSortBy + i, (*c.Name)());
        }
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(sort), T::SortBy());
        const int chosen = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, at.x, at.y, 0, g_window, nullptr);
        DestroyMenu(menu);
        if (chosen >= IdShow) { g_columnMask ^= 1u << (chosen - IdShow); MakeColumns(); }
        else if (chosen >= IdSortBy) SortBy(static_cast<Column>(chosen - IdSortBy));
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
        const COLORREF ink = node && node->Ended ? Line2 : Light;
        Fill(dc, all, back);
        int x = all.left;
        for (const ColumnInfo& c : g_shown)
        {
            RECT cell{ x, all.top, x + ListView_GetColumnWidth(g_list, static_cast<int>(&c - g_shown.data())), all.bottom };
            x = cell.right;
            if (c.Is != Column::Name)
            {
                const int heat = row.IsGroup || (node && node->Ended) ? 0 : Heat(c.Is, g_processes.Value(row, c.Is));
                if (heat && !chosen && index != g_hot) Fill(dc, cell, HeatBack[heat]);
                InflateRect(&cell, -Px(12), 0);
                const bool quiet = row.IsGroup || c.Is == Column::Pid || c.Is == Column::User || c.Is == Column::Path;
                Write(dc, g_processes.Text(row, c.Is), cell, heat == 4 ? g_bold : g_text, node && node->Ended ? Line2 : quiet ? Muted : Light, c.Right ? DT_RIGHT : c.Is == Column::Path ? DT_LEFT | DT_PATH_ELLIPSIS : DT_LEFT);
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
                else Rounded(dc, { part.left, top, part.left + size, top + size }, Px(4), Control, Line2);
                part.left += size + Px(8);
            }
            const std::wstring name = row.IsGroup ? GroupName(row.Of) : g_processes.Text(row, Column::Name);
            const HFONT font = row.IsGroup ? g_bold : g_text;
            Write(dc, name, part, font, ink);
            part.left += WidthOf(dc, name, font) + Px(6);
            std::wstring after = row.IsGroup || row.HasChildren ? Fmt(L"(%d)", static_cast<int>(row.Count)) : L"";
            if (node && !node->Services.empty()) after += (after.empty() ? L"" : L"  ") + node->Services;
            if (node && node->Ended) after += std::wstring(after.empty() ? L"" : L"  ") + T::Ended();
            else if (node && node->Suspended) after += std::wstring(after.empty() ? L"" : L"  ") + T::Suspended();
            if (part.left < part.right) Write(dc, after, part, g_text, Muted);
        }
        if (chosen) Fill(dc, { all.left, all.top, all.left + Px(3), all.bottom }, Light);
        if (Focused(g_list) && (ListView_GetItemState(g_list, index, LVIS_FOCUSED) & LVIS_FOCUSED))
        {
            SetDCBrushColor(dc, Light);
            FrameRect(dc, &all, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        }
    }

    void DrawHeader(HDC dc, const RECT& r)
    {
        Fill(dc, r, Sheet);
        for (size_t i = 0; i < g_shown.size(); i++)
        {
            RECT cell;
            Header_GetItemRect(g_header, static_cast<int>(i), &cell);
            InflateRect(&cell, -Px(12), 0);
            const bool on = g_shown[i].Is == g_processes.SortColumn();
            std::wstring total;
            if (g_last && g_measured)
                total = g_shown[i].Is == Column::Cpu ? FormatPercent(g_last->Cpu) : g_shown[i].Is == Column::Gpu ? FormatPercent(g_last->Gpu())
                      : g_shown[i].Is == Column::Memory && g_last->MemoryTotal ? Fmt(L"%.0f%%", 100.0 * static_cast<double>(g_last->MemoryTotal - g_last->MemoryAvailable) / static_cast<double>(g_last->MemoryTotal)) : L"";
            const UINT align = g_shown[i].Right ? DT_RIGHT : DT_LEFT;
            RECT top = cell, bottom = cell;
            top.top += Px(6); top.bottom = top.top + Px(20);
            bottom.top = top.bottom; bottom.bottom -= Px(4);
            Write(dc, total, top, g_big, Light, align);
            std::wstring name = (*g_shown[i].Name)();
            if (on) name += g_processes.Descending() ? L" \u2193" : L" \u2191";
            Write(dc, name, bottom, on ? g_bold : g_text, on ? Light : Muted, align);
        }
        Fill(dc, { r.left, r.bottom - 1, r.right, r.bottom }, Line);
    }

    /// A Windows button drawn as the preview's: a tab (a mark under the chosen one), one of two joined choices, or a plain button.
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
            if (tab)
            {
                Write(dc, text, r, g_text, on || hot ? Light : Muted, DT_CENTER);
                const int middle = (r.left + r.right) / 2;
                if (on) Rounded(dc, { middle - Px(9), r.bottom - Px(3), middle + Px(9), r.bottom }, Px(1), Accent, Accent);
            }
            else
            {
                Rounded(dc, r, Px(8), on ? Light : hot ? Hover : Control, on ? Light : Line2);
                Write(dc, text, r, on ? g_bold : g_text, on ? Win : hot ? Light : Muted, DT_CENTER);
            }
            if ((draw.uItemState & CDIS_FOCUS) && !(SendMessageW(button, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS))
            {
                InflateRect(&r, -Px(3), -Px(3));
                if (tab) r.bottom -= Px(3);
                SetDCBrushColor(dc, on && !tab ? Win : Light);
                FrameRect(dc, &r, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            }
        });
        return CDRF_SKIPDEFAULT;
    }

    void DrawStatic(const DRAWITEMSTRUCT& item)
    {
        wchar_t text[1024];
        GetWindowTextW(item.hwndItem, text, ARRAYSIZE(text));
        Buffered(item.hDC, item.rcItem, [&](HDC dc)
        {
            RECT r = item.rcItem;
            Fill(dc, r, item.CtlID == IdTotals ? Win : item.CtlID == IdDetail ? Raise : Sheet);
            if (item.CtlID == IdTotals) Write(dc, text, r, g_bold, Light, DT_RIGHT);
            else if (item.CtlID == IdStrip) Write(dc, text, r, g_small, g_paused ? Warn : Muted);
            else
            {
                Fill(dc, { r.left, r.top, r.right, r.top + 1 }, Line);
                InflateRect(&r, -Px(14), -Px(8));
                const std::wstring all = text;
                size_t at = 0;
                for (int line = 0; line < 3 && at != std::wstring::npos; line++)
                {
                    const size_t end = all.find(L'\n', at);
                    RECT row{ r.left, r.top + line * Px(20), r.right, r.top + (line + 1) * Px(20) };
                    const bool title = line == 0 && end != std::wstring::npos;
                    Write(dc, all.substr(at, end == std::wstring::npos ? end : end - at), row, title ? g_big : g_text, title ? Light : Muted);
                    at = end == std::wstring::npos ? end : end + 1;
                }
            }
        });
    }

    // ---------- performance ----------

    std::wstring BitsText(double bits) { return bits >= 1e9 ? Fmt(L"%.1f Gbps", bits / 1e9) : bits >= 1e6 ? Fmt(L"%.1f Mbps", bits / 1e6) : Fmt(L"%.0f Kbps", bits / 1e3); }
    std::wstring RateText(double bytes) { return bytes >= 1048576 ? Fmt(L"%.1f MB/s", bytes / 1048576) : Fmt(L"%.0f KB/s", bytes / 1024); }
    std::wstring GigaText(uint64_t bytes) { return Fmt(L"%.1f GB", static_cast<double>(bytes) / (1024.0 * 1024 * 1024)); }

    void Measure(const std::wstring& key, const std::wstring& title, const std::wstring& subtitle, double value, const std::wstring& now, std::vector<std::pair<std::wstring, std::wstring>> stats)
    {
        auto found = std::find_if(g_resourceList.begin(), g_resourceList.end(), [&](const Resource& r) { return r.Key == key; });
        if (found == g_resourceList.end()) { g_resourceList.push_back({ key }); found = g_resourceList.end() - 1; }
        Resource& r = *found;
        r.Title = title; r.Subtitle = subtitle; r.Now = now; r.Stats = std::move(stats); r.Seen = true;
        r.History.push_back(value);
        if (r.History.size() > Seconds) r.History.erase(r.History.begin());
        if (key.starts_with(L"net:"))
        {
            // no top of its own: the next round number over the busiest second shown
            double most = 1e5;
            for (const double v : r.History) if (v > most) most = v;
            r.Max = std::pow(10, std::ceil(std::log10(most)));
            for (const double part : { 0.2, 0.5 }) if (most <= r.Max * part) { r.Max *= part; break; }
        }
    }

    void MeasureAll(const Sample& s)
    {
        if (!s.Measured) return;
        for (Resource& r : g_resourceList) r.Seen = false;
        const ULONGLONG up = GetTickCount64() / 1000;
        Measure(L"cpu", T::Cpu(), s.CpuName, s.Cpu, FormatPercent(s.Cpu),
            { { T::Speed(), s.Mhz > 0 ? Fmt(L"%.2f GHz", s.Mhz / 1000) : L"\u2013" }, { T::Processes(), std::to_wstring(s.Processes.size()) }, { T::Threads(), std::to_wstring(s.Threads) },
              { T::UpTime(), Fmt(L"%llu:%02llu:%02llu", up / 3600, up / 60 % 60, up % 60) } });
        const uint64_t used = s.MemoryTotal - s.MemoryAvailable;
        Measure(L"memory", T::Memory(), GigaText(s.MemoryTotal), s.MemoryTotal ? 100.0 * static_cast<double>(used) / static_cast<double>(s.MemoryTotal) : 0, GigaText(used),
            { { T::InUse(), GigaText(used) }, { T::Available(), GigaText(s.MemoryAvailable) }, { T::Committed(), GigaText(s.Committed) + L" / " + GigaText(s.CommitLimit) }, { T::Cached(), GigaText(s.Cached) } });
        for (const GpuCard& c : s.Cards)
        {
            std::vector<std::pair<std::wstring, std::wstring>> stats{ { T::GpuMemory(), GigaText(c.Used) + L" / " + GigaText(c.Memory) } };
            if (c.Celsius > 0) stats.emplace_back(T::Temperature(), Fmt(L"%.0f \u00B0C", c.Celsius));
            Measure(L"gpu:" + std::to_wstring(c.Luid), T::Gpu(), c.Name, c.Use, FormatPercent(c.Use), std::move(stats));
        }
        for (const Disk& d : s.Disks)
            Measure(L"disk:" + std::to_wstring(d.Number), Fmt(T::DiskN(), d.Number) + (d.Letters.empty() ? L"" : L" (" + d.Letters + L")"), d.Model, d.Active, FormatPercent(d.Active),
                { { T::ActiveTime(), FormatPercent(d.Active) }, { T::Read(), RateText(d.Read) }, { T::Write(), RateText(d.Write) }, { T::Response(), Fmt(L"%.1f ms", d.Response) } });
        for (const Network& n : s.Networks)
            Measure(L"net:" + std::to_wstring(n.Luid), n.Name, n.Adapter, n.Send + n.Receive, BitsText(n.Send + n.Receive),
                { { T::Send(), BitsText(n.Send) }, { T::Receive(), BitsText(n.Receive) }, { T::LinkSpeed(), BitsText(n.Link) } });
        if (g_last && !s.Cards.empty()) std::erase_if(g_resourceList, [](const Resource& r) { return !r.Seen; }); // unplugged (never while the counters are only opening)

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

    /// The last minute as a line, the newest second at the right edge; a second without a reading is a break in it.
    /// (Drawn by the processor: a few lines a second don't pay for a graphics device's memory.)
    void DrawHistory(HDC dc, const RECT& r, const Resource& resource, bool big)
    {
        if (!g_d2d && FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, g_d2d.GetAddressOf()))) return;
        const auto properties = D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_SOFTWARE, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE), 96, 96);
        if (!g_target && FAILED(g_d2d->CreateDCRenderTarget(&properties, &g_target))) return;
        ComPtr<ID2D1SolidColorBrush> brush;
        if (FAILED(g_target->BindDC(dc, &r)) || FAILED(g_target->CreateSolidColorBrush(D2D1::ColorF(0xECECEE), &brush))) return;
        const auto width = static_cast<float>(r.right - r.left), height = static_cast<float>(r.bottom - r.top);
        g_target->BeginDraw();
        g_target->Clear(D2D1::ColorF(big ? 0x0E0E11 : 0x0B0B0E));
        const auto box = D2D1::RoundedRect({ 0.5f, 0.5f, width - 0.5f, height - 0.5f }, static_cast<float>(Px(big ? 10 : 4)), static_cast<float>(Px(big ? 10 : 4)));
        brush->SetColor(D2D1::ColorF(0x0B0B0E));
        g_target->FillRoundedRectangle(box, brush.Get());
        brush->SetColor(D2D1::ColorF(0x1C1C21));
        if (big) for (const float part : { 0.25f, 0.5f, 0.75f }) g_target->DrawLine({ 1, std::round(height * part) + 0.5f }, { width - 1, std::round(height * part) + 0.5f }, brush.Get());
        const size_t span = big ? Seconds : Seconds / 2, count = (std::min)(resource.History.size(), span);
        const auto point = [&](size_t i) // i: from the oldest shown
        {
            const double value = resource.History[resource.History.size() - count + i];
            return D2D1::Point2F(width - static_cast<float>(count - 1 - i) * width / static_cast<float>(span - 1), (height - 2) - static_cast<float>(std::clamp(value / resource.Max, 0.0, 1.0)) * (height - 4));
        };
        for (size_t i = 0; i < count;)
        {
            if (std::isnan(resource.History[resource.History.size() - count + i])) { i++; continue; }
            size_t end = i;
            while (end + 1 < count && !std::isnan(resource.History[resource.History.size() - count + end + 1])) end++;
            ComPtr<ID2D1PathGeometry> line, area;
            for (const bool fill : { true, false })
            {
                auto& geometry = fill ? area : line;
                ComPtr<ID2D1GeometrySink> sink;
                if (FAILED(g_d2d->CreatePathGeometry(&geometry)) || FAILED(geometry->Open(&sink))) continue;
                sink->BeginFigure(point(i), fill ? D2D1_FIGURE_BEGIN_FILLED : D2D1_FIGURE_BEGIN_HOLLOW);
                for (size_t k = i + 1; k <= end; k++) sink->AddLine(point(k));
                if (fill) { sink->AddLine({ point(end).x, height - 1 }); sink->AddLine({ point(i).x, height - 1 }); }
                sink->EndFigure(fill ? D2D1_FIGURE_END_CLOSED : D2D1_FIGURE_END_OPEN);
                sink->Close();
                brush->SetColor(D2D1::ColorF(0xECECEE, fill ? 0.06f : 1));
                if (fill) g_target->FillGeometry(geometry.Get(), brush.Get());
                else g_target->DrawGeometry(geometry.Get(), brush.Get(), big ? 1.6f * static_cast<float>(g_dpi) / 96 : 1.2f);
            }
            i = end + 1;
        }
        brush->SetColor(D2D1::ColorF(0x232327));
        g_target->DrawRoundedRectangle(box, brush.Get());
        if (g_target->EndDraw() == D2DERR_RECREATE_TARGET) g_target.Reset(); // the graphics device went away: made again at the next second
    }

    void DrawResource(const DRAWITEMSTRUCT& item)
    {
        if (item.itemID >= g_resourceList.size()) return;
        const Resource& resource = g_resourceList[item.itemID];
        Buffered(item.hDC, item.rcItem, [&](HDC dc)
        {
            RECT r = item.rcItem;
            Fill(dc, r, Sheet);
            InflateRect(&r, -Px(6), -Px(1));
            if (item.itemState & ODS_SELECTED) Rounded(dc, r, Px(8), Press, (item.itemState & ODS_FOCUS) ? Light : Press);
            const RECT chart{ r.left + Px(8), r.top + Px(8), r.left + Px(72), r.bottom - Px(8) };
            DrawHistory(dc, chart, resource, false);
            RECT text{ chart.right + Px(10), chart.top, r.right - Px(6), (chart.top + chart.bottom) / 2 };
            Write(dc, resource.Title, text, g_bold, Light);
            OffsetRect(&text, 0, text.bottom - text.top);
            Write(dc, resource.Now, text, g_small, Muted);
        });
    }

    void DrawChart(HDC dc, RECT r)
    {
        Fill(dc, r, Sheet);
        const Resource* resource = ChosenResource();
        if (!resource) return;
        const bool focus = Focused(g_chart);
        if (focus) { SetDCBrushColor(dc, Light); FrameRect(dc, &r, static_cast<HBRUSH>(GetStockObject(DC_BRUSH))); }
        InflateRect(&r, -Px(20), -Px(16));
        RECT top{ r.left, r.top, r.right, r.top + Px(30) };
        Write(dc, resource->Now, top, g_huge, Light, DT_RIGHT);
        top.right -= WidthOf(dc, resource->Now, g_huge) + Px(12);
        Write(dc, resource->Title, top, g_huge, Light);
        top.left += WidthOf(dc, resource->Title, g_huge) + Px(12);
        if (top.left < top.right) Write(dc, resource->Subtitle, top, g_text, Muted);
        const int stats = Px(62), caption = Px(22);
        const RECT chart{ r.left, top.bottom + Px(12), r.right, (std::max)(top.bottom + Px(80), (std::min)(r.bottom - stats - caption - Px(8), top.bottom + Px(420))) };
        DrawHistory(dc, chart, *resource, true);
        RECT under{ r.left, chart.bottom, r.right, chart.bottom + caption };
        Write(dc, T::LastMinute(), under, g_small, Muted);
        if (resource->Key.starts_with(L"net:")) Write(dc, BitsText(resource->Max), under, g_small, Muted, DT_RIGHT); // the chart's top
        const int count = static_cast<int>(resource->Stats.size()), space = Px(10), width = (static_cast<int>(r.right - r.left) - space * 3) / 4;
        for (int i = 0; i < count; i++)
        {
            const RECT box{ r.left + i * (width + space), under.bottom + Px(4), r.left + i * (width + space) + width, under.bottom + Px(4) + stats };
            Rounded(dc, box, Px(10), Raise, Line);
            RECT line{ box.left + Px(12), box.top + Px(9), box.right - Px(8), box.top + Px(27) };
            Write(dc, resource->Stats[i].first, line, g_small, Muted);
            OffsetRect(&line, 0, Px(21));
            Write(dc, resource->Stats[i].second, line, g_big, Light);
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

    HFONT Font(int size, int weight, const wchar_t* family) { return CreateFontW(-Px(size), 0, 0, 0, weight, 0, 0, 0, DEFAULT_CHARSET, 0, 0, CLEARTYPE_QUALITY, 0, family); }

    void MakeFonts()
    {
        for (const HFONT font : { g_text, g_bold, g_small, g_big, g_huge, g_icons }) if (font) DeleteObject(font);
        g_text = Font(13, FW_NORMAL, L"Segoe UI");
        g_bold = Font(13, FW_SEMIBOLD, L"Segoe UI");
        g_small = Font(12, FW_NORMAL, L"Segoe UI");
        g_big = Font(15, FW_SEMIBOLD, L"Segoe UI");
        g_huge = Font(22, FW_SEMIBOLD, L"Segoe UI");
        g_icons = Font(9, FW_NORMAL, L"Segoe Fluent Icons");
        for (const HWND child : { g_list, g_search, g_resources, g_detail, g_totals, g_strip, g_tabs[0], g_tabs[1], g_views[0], g_views[1], g_columns }) SetWindowFont(child, g_text, FALSE);
        if (g_rowHeight) ImageList_Destroy(g_rowHeight);
        g_rowHeight = ImageList_Create(1, Px(28), ILC_COLOR, 1, 1); // the way to give Windows' list a row height
        ListView_SetImageList(g_list, g_rowHeight, LVSIL_SMALL);
        ListBox_SetItemHeight(g_resources, 0, Px(58));
    }

    void Place()
    {
        RECT c;
        GetClientRect(g_window, &c);
        HDC dc = GetDC(g_window);
        const auto width = [&](HWND button, int space) { wchar_t text[64]; GetWindowTextW(button, text, ARRAYSIZE(text)); return WidthOf(dc, text, g_bold) + Px(space); };
        const int edge = Px(14), tabs = Px(50), tabHeight = Px(34), sheet = Px(92), bottom = c.bottom - Px(9);
        const RECT inner{ Px(9), sheet + Px(1), c.right - Px(9), bottom };
        const auto put = [](HWND window, int x, int y, int w, int h) { SetWindowPos(window, nullptr, x, y, (std::max)(w, 0), (std::max)(h, 0), SWP_NOZORDER | SWP_NOACTIVATE); };
        put(g_search, edge + Px(130), Px(18), Px(300), Px(20));
        put(g_totals, edge + Px(450), Px(12), c.right - edge * 2 - Px(450), Px(32));
        int x = edge - Px(4);
        for (const HWND tab : g_tabs) { const int w = width(tab, 24); put(tab, x, tabs, w, tabHeight); x += w; }
        x = c.right - edge;
        for (const HWND button : { g_columns, g_views[1], g_views[0] }) { const int w = width(button, 26); x -= w; put(button, x, tabs + Px(3), w, Px(28)); x -= Px(button == g_columns ? 10 : 4); }
        ReleaseDC(g_window, dc);
        const int strip = Px(30), detail = Px(78);
        put(g_strip, inner.left + Px(14), inner.top, inner.right - inner.left - Px(28), strip);
        put(g_list, inner.left, inner.top + strip, inner.right - inner.left, inner.bottom - inner.top - strip - detail);
        put(g_detail, inner.left, inner.bottom - detail, inner.right - inner.left, detail);
        put(g_resources, inner.left, inner.top + Px(8), Px(240), inner.bottom - inner.top - Px(16));
        put(g_chart, inner.left + Px(248), inner.top, inner.right - inner.left - Px(248), inner.bottom - inner.top);
        FitColumns();
        InvalidateRect(g_window, nullptr, FALSE);
    }

    void ShowPage(bool performance)
    {
        g_performance = performance;
        for (const HWND window : { g_list, g_strip, g_detail, g_views[0], g_views[1], g_columns }) ShowWindow(window, performance ? SW_HIDE : SW_SHOW);
        for (const HWND window : { g_resources, g_chart }) ShowWindow(window, performance ? SW_SHOW : SW_HIDE);
        Button_SetCheck(g_tabs[0], performance ? BST_UNCHECKED : BST_CHECKED);
        Button_SetCheck(g_tabs[1], performance ? BST_CHECKED : BST_UNCHECKED);
        if (!performance) ApplyProcesses(false);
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
        const Sample& s = *g_last;
        if (g_measured)
            SetText(g_totals, std::wstring(T::Cpu()) + L"  " + FormatPercent(s.Cpu) + L"      " + T::Memory() + L"  " + GigaText(s.MemoryTotal - s.MemoryAvailable) + L"      " + T::Gpu() + L"  " + FormatPercent(s.Gpu()));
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
            case HDM_LAYOUT: // two lines: the total and the name
            {
                const auto* layout = reinterpret_cast<const HDLAYOUT*>(lParam);
                const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
                layout->pwpos->cy = Px(50);
                layout->prc->top = Px(50);
                return result;
            }
            default: return DefSubclassProc(window, message, wParam, lParam);
        }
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
                if (reinterpret_cast<HWND>(wParam) == g_header) { ColumnsMenu({ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) }); return 0; }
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
        g_search = Child(WC_EDITW, L"", WS_VISIBLE | WS_TABSTOP | ES_AUTOHSCROLL, IdSearch);
        SendMessageW(g_search, EM_SETCUEBANNER, TRUE, reinterpret_cast<LPARAM>(T::Search()));
        SendMessageW(g_search, EM_SETLIMITTEXT, 200, 0);
        constexpr DWORD choice = WS_VISIBLE | BS_AUTORADIOBUTTON | BS_PUSHLIKE;
        g_tabs[0] = Child(WC_BUTTONW, T::Processes(), choice | WS_GROUP | WS_TABSTOP, IdProcesses);
        g_tabs[1] = Child(WC_BUTTONW, T::Performance(), choice, IdPerformance);
        g_views[0] = Child(WC_BUTTONW, T::Grouped(), choice | WS_GROUP | WS_TABSTOP, IdGrouped);
        g_views[1] = Child(WC_BUTTONW, T::Tree(), choice, IdTree);
        g_columns = Child(WC_BUTTONW, T::Columns(), WS_VISIBLE | WS_GROUP | WS_TABSTOP | BS_PUSHBUTTON, IdColumns);
        g_totals = Child(WC_STATICW, L"", WS_VISIBLE | SS_OWNERDRAW, IdTotals);
        g_strip = Child(WC_STATICW, L"", WS_VISIBLE | SS_OWNERDRAW, IdStrip);
        g_list = Child(WC_LISTVIEWW, T::Processes(), WS_VISIBLE | WS_TABSTOP | WS_GROUP | LVS_REPORT | LVS_OWNERDATA | LVS_SINGLESEL | LVS_SHOWSELALWAYS, IdList);
        g_detail = Child(WC_STATICW, L"", WS_VISIBLE | SS_OWNERDRAW, IdDetail);
        g_resources = Child(WC_LISTBOXW, T::Resources(), WS_TABSTOP | WS_GROUP | WS_VSCROLL | LBS_OWNERDRAWFIXED | LBS_HASSTRINGS | LBS_NOTIFY | LBS_NOINTEGRALHEIGHT, IdResources);
        g_chart = Child(L"KosTasksChart", L"", WS_TABSTOP | WS_GROUP, IdChart);
        g_header = ListView_GetHeader(g_list);
        ListView_SetExtendedListViewStyle(g_list, LVS_EX_DOUBLEBUFFER | LVS_EX_FULLROWSELECT);
        ListView_SetBkColor(g_list, Sheet);
        ListView_SetTextBkColor(g_list, Sheet);
        ListView_SetTextColor(g_list, Light);
        SetWindowLongPtrW(g_header, GWL_STYLE, GetWindowLongPtrW(g_header, GWL_STYLE) | HDS_NOSIZING);
        SetWindowSubclass(g_header, HeaderProc, 1, 0);
        SetWindowSubclass(g_list, ListProc, 1, 0);
        for (const HWND window : { g_list, g_resources, g_search }) SetWindowTheme(window, L"DarkMode_Explorer", nullptr);
        Button_SetCheck(g_tabs[0], BST_CHECKED);
        Button_SetCheck(g_views[g_processes.CurrentView() == View::Tree ? 1 : 0], BST_CHECKED);
    }

    void PaintFrame(HDC dc, const RECT& r)
    {
        Fill(dc, r, Win);
        RECT brand{ Px(14), Px(12), Px(140), Px(44) };
        Write(dc, T::AppName(), brand, g_big, Light);
        Rounded(dc, { Px(14) + Px(120), Px(12), Px(14) + Px(440), Px(44) }, Px(8), RGB(13, 13, 16), Focused(g_search) ? Muted : Line);
        Rounded(dc, { Px(8), Px(92), r.right - Px(8), r.bottom - Px(8) }, Px(4), Sheet, Line);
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
            case WM_GETMINMAXINFO: reinterpret_cast<MINMAXINFO*>(lParam)->ptMinTrackSize = { Px(820), Px(480) }; return 0;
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
            case WM_DRAWITEM:
            {
                const auto& item = *reinterpret_cast<const DRAWITEMSTRUCT*>(lParam);
                if (item.CtlID == IdResources) DrawResource(item); else DrawStatic(item);
                return TRUE;
            }
            case WM_CTLCOLOREDIT:
                SetTextColor(reinterpret_cast<HDC>(wParam), Light);
                SetBkColor(reinterpret_cast<HDC>(wParam), RGB(13, 13, 16));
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
                }
                if (id == IDCANCEL && Focused(g_search)) SetWindowTextW(g_search, L"");
                if (id == IdResources && code == LBN_SELCHANGE)
                {
                    const int at = ListBox_GetCurSel(g_resources);
                    if (at >= 0 && at < static_cast<int>(g_resourceList.size())) g_resource = g_resourceList[at].Key;
                    InvalidateRect(g_chart, nullptr, FALSE);
                }
                if (code != BN_CLICKED || !lParam) return 0;
                if (id == IdProcesses || id == IdPerformance) { if (g_performance != (id == IdPerformance)) ShowPage(id == IdPerformance); }
                else if (id == IdGrouped || id == IdTree)
                {
                    const View view = id == IdTree ? View::Tree : View::Grouped;
                    if (view != g_processes.CurrentView()) { g_processes.SetView(view); ShowRows(); }
                }
                else if (id == IdColumns)
                {
                    RECT r;
                    GetWindowRect(g_columns, &r);
                    ColumnsMenu({ r.left, r.bottom + Px(4) });
                }
                return 0;
            }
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
        if (message.wParam == VK_F5) { g_processes.SetSort(g_processes.SortColumn(), g_processes.Descending()); ShowRows(); return true; }
        if (message.wParam == VK_DOWN && Focused(g_search) && !g_performance)
        {
            SetFocus(g_list);
            if (ListView_GetNextItem(g_list, -1, LVNI_SELECTED) < 0) ListView_SetItemState(g_list, 0, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
            return true;
        }
        return false;
    }

    /// Dark menus and scroll bars: the same uxtheme functions (by number, Windows 10 1903 and later) as KosDark.cpp uses.
    void AllowDark()
    {
        const HMODULE theme = GetModuleHandleW(L"uxtheme.dll");
        using ModeFn = int(WINAPI*)(int);
        if (const auto mode = theme ? reinterpret_cast<ModeFn>(reinterpret_cast<void*>(GetProcAddress(theme, MAKEINTRESOURCEA(135)))) : nullptr) mode(2); // ForceDark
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
            AllowSetForegroundWindow(pid);
            // only a window of this same program counts: another program's with its name would keep KOS Tasks from ever opening
            if (SameProgram(pid) && PostMessageW(open, WM_APP_SHOW, 0, 0)) return 0;
        }

    ReadSettings();
    AllowDark();
    BufferedPaintInit();
    const INITCOMMONCONTROLSEX controls{ sizeof controls, ICC_LISTVIEW_CLASSES | ICC_STANDARD_CLASSES };
    InitCommonControlsEx(&controls);
    g_winBrush = CreateSolidBrush(Win);
    g_sheetBrush = CreateSolidBrush(Sheet);
    g_searchBrush = CreateSolidBrush(RGB(13, 13, 16));
    WNDCLASSEXW windowClass{ sizeof windowClass };
    windowClass.lpfnWndProc = WindowProc;
    windowClass.hInstance = instance;
    windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    windowClass.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    windowClass.hbrBackground = g_winBrush;
    windowClass.lpszClassName = L"KosTasks";
    WNDCLASSEXW chartClass{ sizeof chartClass };
    chartClass.lpfnWndProc = ChartProc;
    chartClass.hInstance = instance;
    chartClass.hCursor = windowClass.hCursor;
    chartClass.lpszClassName = L"KosTasksChart";
    if (!RegisterClassExW(&windowClass) || !RegisterClassExW(&chartClass)) return 1;
    if (!CreateWindowExW(0, windowClass.lpszClassName, T::AppName(), WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN, CW_USEDEFAULT, CW_USEDEFAULT, 0, 0, nullptr, nullptr, instance, nullptr)) return 1;
    g_dpi = static_cast<int>(GetDpiForWindow(g_window));
    const BOOL dark = TRUE;
    DwmSetWindowAttribute(g_window, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
    DwmSetWindowAttribute(g_window, DWMWA_CAPTION_COLOR, &Win, sizeof Win);

    Sampler sampler;
    g_sampler = &sampler;
    wchar_t folder[MAX_PATH] = L"";
    if (GetWindowsDirectoryW(folder, ARRAYSIZE(folder))) g_processes.SetWindowsFolder(folder);
    MakeChildren();
    MakeFonts();
    MakeColumns();
    SetWindowPos(g_window, nullptr, 0, 0, Px(1180), Px(780), SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    Place();
    TakeSample(sampler.First()); // the whole list is in the first frame; the numbers that need two readings follow
    ShowDetail();
    ShowFirst(show);
    SetFocus(g_list);
    UpdateWindow(g_window);
    std::thread(ReadFiles).detach();
    sampler.Start(g_window, WM_APP_SAMPLE);

    MSG message;
    while (GetMessageW(&message, nullptr, 0, 0) > 0)
    {
        if (Shortcut(message) || IsDialogMessageW(g_window, &message)) continue;
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 0;
}
