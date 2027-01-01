// KOS Shell's dark mode for Windows' own programs, File Explorer's dialogs and, by a switch of its own, the Open and Save windows of
// other programs. KOS Engine loads this DLL into such a program when it shows a window: a WH_CALLWNDPROC hook on that window's thread
// only (DarkHook, FileDialogHook), removed right after one message. Here the DLL asks the same rule the engine asked (DarkTarget.h),
// then:
// - the colors change as Windows' drawing functions paint them (DarkPaint.cpp, by the rule in DarkColor.h);
// - what isn't painted through those functions is done here, window by window as they are created (a WinEvent hook inside this process
//   only): title bars (DWM attribute 20), menu bars (the undocumented UAH messages), borders, scroll bars and tree and list views
//   (Windows' own dark themes), tabs, status bars, group boxes, disabled text and what user32 paints by itself;
// - in File Explorer only its dialogs (#32770), each when it's shown, and the windows inside them, and the pages of Control Panel its
//   folder windows show; in another program only the window the engine named. Their other windows, their app mode and the taskbar are left alone.
// With high contrast on nothing is touched. The pages some of them draw with the web page engine get a style
// sheet (DarkPage.cpp); pictures stay as they are.
// The DLL stays loaded until the program exits (its windows use it).
#include "DarkPaint.h"
#include "DarkColor.h"
#include "DarkTarget.h"
#include <windows.h>
#include <commctrl.h>
#include <uxtheme.h>
#include <dwmapi.h>
#include <psapi.h>
#include <richedit.h>
#include <shlobj.h>
#include <shdeprecated.h>
#include <shobjidl.h>
#include <algorithm>
#include <atomic>
#include <cstdio>
#include <initializer_list>

namespace
{
    using dark::Back, dark::Field, dark::Hot, dark::Text, dark::Dim, dark::Lines, dark::Mark;
    constexpr UINT_PTR FrameId = 0x4B4F5301, StatusId = 0x4B4F5302, EraseId = 0x4B4F5303, ListId = 0x4B4F5304, TabId = 0x4B4F5305, GroupId = 0x4B4F5306, ClassicId = 0x4B4F5309, EdgeId = 0x4B4F5307, StaticId = 0x4B4F5308, PageId = 0x4B4F530A;
    HBRUSH g_back, g_field, g_hot, g_lines, g_hair;
    std::atomic<bool> g_started{ false };
    enum class Scope { None, App, Dialogs, Files };
    HWND g_files; // another program: the Open or Save window KOS Engine named
    Scope g_scope = Scope::None;
    using AllowDarkFn = BOOL(WINAPI*)(HWND, BOOL);
    AllowDarkFn g_allowDark;

    // Sent to a window with a menu bar so it can draw the bar itself (undocumented; the layout used by every dark-menu-bar implementation).
    constexpr UINT WmUahDrawMenu = 0x91, WmUahDrawMenuItem = 0x92;
    struct UahMenu { HMENU Menu; HDC Dc; DWORD Flags; };
    union UahMenuItemMetrics { struct { DWORD cx, cy; } Bar[2]; struct { DWORD cx, cy; } Popup[4]; };
    struct UahMenuPopupMetrics { DWORD Cx[4]; DWORD UpdateMaxWidths : 2; };
    struct UahMenuItem { int Position; UahMenuItemMetrics Metrics; UahMenuPopupMetrics PopupMetrics; };
    struct UahDrawMenuItem { DRAWITEMSTRUCT Draw; UahMenu Menu; UahMenuItem Item; };

    bool Is(const wchar_t* cls, const wchar_t* name) { return CompareStringOrdinal(cls, -1, name, -1, TRUE) == CSTR_EQUAL; }

    /// What this process is (KOS Engine asked the same rule: hooked into anything else, the DLL does nothing).
    Scope Allowed()
    {
        wchar_t exe[MAX_PATH];
        const auto length = GetModuleFileNameW(nullptr, exe, MAX_PATH);
        if (length == 0 || length >= MAX_PATH || dark::IsSystem()) return Scope::None;
#ifdef KOS_SHELL_PROBE // test build: any program as File Explorer (its dialogs only), named so in its environment
        if (GetEnvironmentVariableW(L"KOS_DARK_DIALOGS", nullptr, 0)) return Scope::Dialogs;
#endif
        const auto target = dark::Decide(exe, GetCommandLineW());
        return target == dark::Program ? Scope::App : target == dark::ExplorerDialogs ? Scope::Dialogs : Scope::None;
    }

#ifdef KOS_SHELL_PROBE // test build: each step to %TEMP%\KosShell-probe.txt, opened per line so a crash keeps what came before it
    void Probe(const char* what, HWND h)
    {
        char path[MAX_PATH], cls[64] = {}, line[200];
        if (!GetTempPathA(MAX_PATH, path) || strcat_s(path, "KosShell-probe.txt") != 0) return;
        GetClassNameA(h, cls, 64);
        const int n = sprintf_s(line, "%lu/%lu %llu %s %p %s\r\n", GetCurrentProcessId(), GetCurrentThreadId(), GetTickCount64(), what, static_cast<void*>(h), cls);
        if (const auto file = CreateFileA(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, 0, nullptr); file != INVALID_HANDLE_VALUE)
        {
            DWORD written;
            if (n > 0) WriteFile(file, line, static_cast<DWORD>(n), &written, nullptr);
            CloseHandle(file);
        }
    }
#else
    void Probe(const char*, HWND) {}
#endif

    constexpr const wchar_t* Folder = L"CabinetWClass", * View = L"DUIViewWndClassName", * PageMark = L"KosShell.Page";

    /// A folder window's tab shows Control Panel or one of its pages: by the folder's own name, the same in every language. Asked only on
    /// the tab's own thread; no while it has no view yet.
    enum class Shown { Unknown, Folder, Panel };
    Shown ControlPanel(HWND tab)
    {
        static const auto named = reinterpret_cast<HRESULT(WINAPI*)(PCIDLIST_ABSOLUTE, SIGDN, PWSTR*)>(GetProcAddress(GetModuleHandleW(L"shell32.dll"), "SHGetNameFromIDList"));
        const auto given = reinterpret_cast<IUnknown*>(SendMessageW(tab, WM_USER + 7, 0, 0)); // WM_GETISHELLBROWSER: not ours to release
        IShellBrowser* browser = nullptr;
        IShellView* view = nullptr;
        IFolderView* shown = nullptr;
        IPersistFolder2* folder = nullptr;
        PIDLIST_ABSOLUTE path = nullptr;
        PWSTR name = nullptr;
        bool panel = false;
        if (named && given && SUCCEEDED(given->QueryInterface(&browser)) && SUCCEEDED(browser->QueryActiveShellView(&view)) && view && SUCCEEDED(view->QueryInterface(&shown))
            && SUCCEEDED(shown->GetFolder(IID_PPV_ARGS(&folder))) && SUCCEEDED(folder->GetCurFolder(&path)) && path && SUCCEEDED(named(path, SIGDN_DESKTOPABSOLUTEPARSING, &name)))
            for (const auto root : { L"::{26EE0668-A00A-44D7-9371-BEB064C98683}", L"::{21EC2020-3AEA-1069-A2DD-08002B30309D}" }) // by category, and all its items
                panel |= CompareStringOrdinal(name, (std::min)(lstrlenW(name), lstrlenW(root)), root, -1, TRUE) == CSTR_EQUAL;
        Probe(panel ? "control panel" : name ? "another folder" : "no folder yet", tab);
        const auto shownNow = panel ? Shown::Panel : name ? Shown::Folder : Shown::Unknown;
        CoTaskMemFree(name);
        CoTaskMemFree(path);
        for (const auto held : { static_cast<IUnknown*>(folder), static_cast<IUnknown*>(shown), static_cast<IUnknown*>(view), static_cast<IUnknown*>(browser) }) if (held) held->Release();
        return shownNow;
    }

    BOOL CALLBACK DarkenChild(HWND h, LPARAM);

    /// A tab makes its view's window before it says which folder it is: asked again every 30 ms, 0.6 s at most; four times in all when it
    /// named a folder, which may be the one it's leaving.
    thread_local HWND t_asked;
    thread_local int t_times;
    thread_local UINT_PTR t_later; // one at a time: several windows of a view ask at once
    void Later(HWND view, bool named)
    {
        if (view != t_asked) { t_asked = view; t_times = 0; }
        if (t_later || t_times >= 20) return;
        t_times += named ? 5 : 1;
        t_later = SetTimer(nullptr, 0, named ? 120 : 30, [](HWND, UINT, UINT_PTR timer, DWORD)
        {
            KillTimer(nullptr, timer);
            t_later = 0;
            if (IsWindow(t_asked) && !GetPropW(t_asked, Mark)) DarkenChild(t_asked, 0);
        });
    }

    /// The view of one of Control Panel's pages this window is in, asked again until it is one; then the windows it had already are taken too.
    HWND Page(HWND h)
    {
        wchar_t cls[32] = {};
        HWND view = nullptr;
        bool asks = false; // the windows that come and go with a folder: not every one inside them
        for (auto at = h; at; at = GetAncestor(at, GA_PARENT))
        {
            if (!GetClassNameW(at, cls, 32)) return nullptr;
            if (at == h) asks = Is(cls, View) || Is(cls, L"DirectUIHWND");
            if (Is(cls, View)) view = at;
            else if (Is(cls, L"ShellTabWindowClass"))
            {
                if (!view || GetPropW(view, PageMark)) return view;
                if (!asks || GetWindowThreadProcessId(at, nullptr) != GetCurrentThreadId()) return nullptr;
                if (const auto shown = ControlPanel(at); shown != Shown::Panel) { Later(view, shown == Shown::Folder); return nullptr; }
                if (!SetPropW(view, PageMark, reinterpret_cast<HANDLE>(1))) return nullptr;
                DarkenChild(view, 0);
                EnumChildWindows(view, DarkenChild, 0);
                RedrawWindow(view, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
                return view;
            }
        }
        return nullptr;
    }

    /// In File Explorer only Control Panel's pages, dialogs and what's inside them: a dialog once it's shown (before its first paint), then whatever is inside a dialog that's dark.
    bool InScope(HWND h)
    {
        if (g_scope == Scope::App) return true;
        if (g_scope == Scope::Files) return h == g_files || (GetAncestor(h, GA_ROOT) != h && GetPropW(GetAncestor(h, GA_ROOT), Mark));
        wchar_t cls[16] = {};
        const auto root = GetAncestor(h, GA_ROOT);
        if (!root || !GetClassNameW(root, cls, 16)) return false;
        if (root != h && Is(cls, Folder)) return Page(h) != nullptr;
        if (!Is(cls, L"#32770")) return false;
        return root == h ? IsWindowVisible(h) : GetPropW(root, Mark) != nullptr;
    }

    bool IsToolbar(HWND h)
    {
        wchar_t cls[32] = {};
        return h && GetClassNameW(h, cls, 32) && Is(cls, TOOLBARCLASSNAMEW);
    }

    /// A toolbar without images (the consoles' menu bar): its buttons are drawn here, light on dark, whatever the app drew.
    bool TextOnly(HWND toolbar) { return SendMessageW(toolbar, TB_GETIMAGELIST, 0, 0) == 0; }

    LRESULT DrawTextButton(NMTBCUSTOMDRAW& draw)
    {
        const auto toolbar = draw.nmcd.hdr.hwndFrom;
        wchar_t text[128] = {};
        const auto length = SendMessageW(toolbar, TB_GETBUTTONTEXTW, draw.nmcd.dwItemSpec, 0);
        if (length > 0 && length < 128) SendMessageW(toolbar, TB_GETBUTTONTEXTW, draw.nmcd.dwItemSpec, reinterpret_cast<LPARAM>(text));
        const auto state = draw.nmcd.uItemState;
        FillRect(draw.nmcd.hdc, &draw.nmcd.rc, state & (CDIS_HOT | CDIS_SELECTED | CDIS_CHECKED | CDIS_MARKED) ? g_hot : g_back);
        auto font = SelectObject(draw.nmcd.hdc, reinterpret_cast<HGDIOBJ>(SendMessageW(toolbar, WM_GETFONT, 0, 0)));
        // A console's maximized document has its menu under its icon (Performance Monitor): a button too narrow for its name.
        RECT words{};
        DrawTextW(draw.nmcd.hdc, text, -1, &words, DT_CALCRECT | DT_SINGLELINE);
        if (const auto client = words.right > draw.nmcd.rc.right - draw.nmcd.rc.left ? FindWindowExW(GetAncestor(toolbar, GA_ROOT), nullptr, L"MDIClient", nullptr) : nullptr)
        {
            const auto document = reinterpret_cast<HWND>(SendMessageW(client, WM_MDIGETACTIVE, 0, 0));
            auto icon = reinterpret_cast<HICON>(document ? SendMessageW(document, WM_GETICON, ICON_SMALL2, 0) : 0);
            if (!icon && document) icon = reinterpret_cast<HICON>(GetClassLongPtrW(document, GCLP_HICONSM));
            if (icon)
            {
                const auto& at = draw.nmcd.rc;
                const int size = GetSystemMetrics(SM_CXSMICON);
                DrawIconEx(draw.nmcd.hdc, (at.left + at.right - size) / 2, (at.top + at.bottom - size) / 2, icon, size, size, 0, nullptr, DI_NORMAL);
                SelectObject(draw.nmcd.hdc, font);
                return CDRF_SKIPDEFAULT;
            }
        }
        SetBkMode(draw.nmcd.hdc, TRANSPARENT);
        SetTextColor(draw.nmcd.hdc, state & CDIS_DISABLED ? Dim : Text);
        DrawTextW(draw.nmcd.hdc, text, -1, &draw.nmcd.rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE | (state & CDIS_SHOWKEYBOARDCUES ? 0 : DT_HIDEPREFIX));
        SelectObject(draw.nmcd.hdc, font);
        return CDRF_SKIPDEFAULT;
    }

    constexpr const wchar_t* Taken = L"KosShell.Taken";

    bool Named(HMODULE module, const wchar_t* name)
    {
        wchar_t path[MAX_PATH] = {};
        const auto file = GetModuleFileNameW(module, path, MAX_PATH) ? wcsrchr(path, L'\\') : nullptr;
        return file && Is(file + 1, name);
    }

    /// The window's messages through one of the functions below, unless the program itself has already put one of its own in front of
    /// the window's class: the management console does, on its frames, trees and lists, directly or under one of the common controls',
    /// and drops what its function needs while the window is being destroyed (Task Scheduler and Computer Management crashed as they
    /// closed). In other programs the common controls' own is only that (a property sheet), and goes with the rest. Never a window of
    /// ATL's: its function is in memory ATL frees with the window.
    void Subclass(HWND h, SUBCLASSPROC proc, UINT_PTR id, DWORD_PTR data = 0)
    {
        static const bool console = Named(nullptr, L"mmc.exe");
        wchar_t cls[8] = {};
        if (GetClassNameW(h, cls, 8) && (CompareStringOrdinal(cls, 4, L"ATL:", 4, TRUE) == CSTR_EQUAL || CompareStringOrdinal(cls, 5, L"AtlAx", 5, TRUE) == CSTR_EQUAL)) return;
        const auto now = GetWindowLongPtrW(h, GWLP_WNDPROC);
        HMODULE module = nullptr;
        if (!GetPropW(h, Taken) && now != static_cast<LONG_PTR>(GetClassLongPtrW(h, GCLP_WNDPROC))
            && GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, reinterpret_cast<LPCWSTR>(now), &module)
            && (module == GetModuleHandleW(nullptr) || (console && Named(module, L"comctl32.dll")))) return;
        if (SetWindowSubclass(h, proc, id, data)) SetPropW(h, Taken, reinterpret_cast<HANDLE>(1));
    }

    void Fill(HDC dc, HWND h, HBRUSH brush)
    {
        RECT rc;
        GetClientRect(h, &rc);
        FillRect(dc, &rc, brush);
    }

    /// A user32 message box, by its shape: only its text and icon (statics 0xFFFF and 20) and buttons with a result id.
    bool IsMessageBox(HWND h)
    {
        wchar_t own[8] = {};
        if (!GetDlgItem(h, 0xFFFF) || !GetClassNameW(h, own, 8) || !Is(own, L"#32770")) return false; // cheap, on every paint
        bool shape = true;
        EnumChildWindows(h, [](HWND child, LPARAM l) -> BOOL
        {
            wchar_t cls[16] = {};
            const auto id = GetDlgCtrlID(child);
            const bool fits = GetClassNameW(child, cls, 16)
                && ((Is(cls, WC_STATICW) && (id == 0xFFFF || id == 20)) || (Is(cls, WC_BUTTONW) && id >= IDOK && id <= IDCONTINUE));
            if (!fits) *reinterpret_cast<bool*>(l) = false;
            return fits;
        }, reinterpret_cast<LPARAM>(&shape));
        return shape;
    }

    /// Top-level windows, dialogs and the parents of plain controls: control colors, background, menu bar.
    LRESULT CALLBACK FrameProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (msg == WM_SETTINGCHANGE || msg == WM_THEMECHANGED)
        {
            dark::ReadContrast();
            if (dark::Modern()) dark::SetModern(true); // the accent color again
        }
        if (!dark::On() && msg != WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        switch (msg)
        {
        case WM_PAINT:
            // A message box's button band is painted by user32 itself in its light color (no import to replace): painted over
            // after it, around the controls (its text and icon are controls too).
            if (IsMessageBox(h))
            {
                const auto result = DefSubclassProc(h, msg, w, l);
                if (const auto dc = GetDCEx(h, nullptr, DCX_CACHE | DCX_CLIPCHILDREN))
                {
                    Fill(dc, h, g_back);
                    ReleaseDC(h, dc);
                }
                return result;
            }
            break;
        case WM_CTLCOLORDLG: case WM_CTLCOLORSTATIC: case WM_CTLCOLORBTN:
            SetTextColor(reinterpret_cast<HDC>(w), IsWindowEnabled(reinterpret_cast<HWND>(l)) ? Text : Dim);
            SetBkColor(reinterpret_cast<HDC>(w), Back);
            return reinterpret_cast<LRESULT>(g_back);
        case WM_CTLCOLOREDIT: case WM_CTLCOLORLISTBOX:
            SetTextColor(reinterpret_cast<HDC>(w), Text);
            SetBkColor(reinterpret_cast<HDC>(w), Field);
            return reinterpret_cast<LRESULT>(g_field);
        case WM_ERASEBKGND:
            // A dialog may draw more than a background here (Services' description): its own drawing comes out dark, and what Windows
            // fills for it takes the color answered to WM_CTLCOLORDLG.
            if (wchar_t cls[8] = {}; GetClassNameW(h, cls, 8) && Is(cls, L"#32770") && DefSubclassProc(h, msg, w, l)) return 1;
            Fill(reinterpret_cast<HDC>(w), h, g_back);
            return 1;
        case WM_NOTIFY:
            // Toolbar text (the consoles' menu bar is a toolbar): the app's own custom draw first, then light text over it.
            if (auto header = reinterpret_cast<NMHDR*>(l); header->code == NM_CUSTOMDRAW && IsToolbar(header->hwndFrom))
            {
                const auto result = DefSubclassProc(h, msg, w, l);
                auto draw = reinterpret_cast<NMTBCUSTOMDRAW*>(l);
                if (draw->nmcd.dwDrawStage == CDDS_PREPAINT) return result | CDRF_NOTIFYITEMDRAW;
                if (draw->nmcd.dwDrawStage != CDDS_ITEMPREPAINT) return result;
                if (TextOnly(header->hwndFrom)) return DrawTextButton(*draw);
                if (result & CDRF_SKIPDEFAULT) return result;
                draw->clrText = Text;
                draw->clrTextHighlight = Text;
                draw->clrBtnFace = Back;
                draw->clrHighlightHotTrack = Hot;
                return result | TBCDRF_USECDCOLORS | TBCDRF_HILITEHOTTRACK;
            }
            break;
        case WmUahDrawMenu:
        {
            if (reinterpret_cast<UahMenu*>(l)->Menu != GetMenu(h)) break; // a popup: Windows draws it dark itself
            MENUBARINFO bar{ sizeof bar };
            RECT window;
            if (!GetMenuBarInfo(h, OBJID_MENU, 0, &bar) || !GetWindowRect(h, &window)) break;
            OffsetRect(&bar.rcBar, -window.left, -window.top);
            FillRect(reinterpret_cast<UahMenu*>(l)->Dc, &bar.rcBar, g_back);
            return TRUE;
        }
        case WmUahDrawMenuItem:
        {
            auto item = reinterpret_cast<UahDrawMenuItem*>(l);
            if (item->Menu.Menu != GetMenu(h)) break;
            wchar_t text[256] = {};
            MENUITEMINFOW info{ sizeof info };
            info.fMask = MIIM_STRING;
            info.dwTypeData = text;
            info.cch = 255;
            GetMenuItemInfoW(item->Menu.Menu, item->Item.Position, TRUE, &info);
            const auto state = item->Draw.itemState;
            FillRect(item->Menu.Dc, &item->Draw.rcItem, state & (ODS_HOTLIGHT | ODS_SELECTED) ? g_hot : g_back);
            SetBkMode(item->Menu.Dc, TRANSPARENT);
            SetTextColor(item->Menu.Dc, state & (ODS_GRAYED | ODS_DISABLED) ? Dim : Text);
            DrawTextW(item->Menu.Dc, text, -1, &item->Draw.rcItem, DT_CENTER | DT_SINGLELINE | DT_VCENTER | (state & ODS_NOACCEL ? DT_HIDEPREFIX : 0));
            return TRUE;
        }
        case WM_NCPAINT: case WM_NCACTIVATE:
        {
            const auto result = DefSubclassProc(h, msg, w, l);
            // The light line Windows draws between the menu bar and the client area.
            MENUBARINFO bar{ sizeof bar };
            if (GetMenu(h) && GetMenuBarInfo(h, OBJID_MENU, 0, &bar))
            {
                RECT client, window;
                GetClientRect(h, &client);
                MapWindowPoints(h, nullptr, reinterpret_cast<POINT*>(&client), 2);
                GetWindowRect(h, &window);
                OffsetRect(&client, -window.left, -window.top);
                RECT line = client;
                line.bottom = line.top;
                line.top--;
                if (auto dc = GetWindowDC(h)) { FillRect(dc, &line, g_back); ReleaseDC(h, dc); }
            }
            return result;
        }
        case WM_NCDESTROY:
            RemoveWindowSubclass(h, FrameProc, FrameId);
            break;
        }
        return DefSubclassProc(h, msg, w, l);
    }

    /// The status bar draws its text with the system's dark text color: painted here, unless a part is owner-drawn (left as it is).
    LRESULT CALLBACK StatusProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (!dark::On() && msg != WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        if (msg == WM_PAINT || msg == WM_ERASEBKGND)
        {
            const bool simple = SendMessageW(h, SB_ISSIMPLE, 0, 0) != 0;
            const int parts = simple ? 1 : static_cast<int>(SendMessageW(h, SB_GETPARTS, 0, 0));
            bool ownerDrawn = false;
            for (int i = 0; i < parts && !ownerDrawn; i++)
                ownerDrawn = (HIWORD(SendMessageW(h, SB_GETTEXTLENGTHW, simple ? SB_SIMPLEID : i, 0)) & SBT_OWNERDRAW) != 0;
            if (!ownerDrawn)
            {
                if (msg == WM_ERASEBKGND) return 1;
                PAINTSTRUCT paint{};
                auto dc = BeginPaint(h, &paint);
                Fill(dc, h, g_back);
                auto font = SelectObject(dc, reinterpret_cast<HGDIOBJ>(SendMessageW(h, WM_GETFONT, 0, 0)));
                SetBkMode(dc, TRANSPARENT);
                SetTextColor(dc, Text);
                for (int i = 0; i < parts; i++)
                {
                    const WPARAM id = simple ? SB_SIMPLEID : i;
                    RECT rc;
                    if (simple) GetClientRect(h, &rc);
                    else if (!SendMessageW(h, SB_GETRECT, id, reinterpret_cast<LPARAM>(&rc))) continue;
                    wchar_t text[512] = {};
                    if (LOWORD(SendMessageW(h, SB_GETTEXTLENGTHW, id, 0)) < 512) SendMessageW(h, SB_GETTEXTW, id, reinterpret_cast<LPARAM>(text));
                    rc.left += 4;
                    rc.right -= 4;
                    DrawTextW(dc, text, -1, &rc, DT_SINGLELINE | DT_VCENTER | DT_END_ELLIPSIS | DT_NOPREFIX | (text[0] == L'\t' ? DT_CENTER : 0));
                }
                SelectObject(dc, font);
                EndPaint(h, &paint);
                return 0;
            }
        }
        else if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, StatusProc, StatusId);
        return DefSubclassProc(h, msg, w, l);
    }

    /// MDI client (the consoles' background).
    LRESULT CALLBACK EraseProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (!dark::On() && msg != WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        if (msg == WM_ERASEBKGND) { Fill(reinterpret_cast<HDC>(w), h, g_back); return 1; }
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, EraseProc, EraseId);
        return DefSubclassProc(h, msg, w, l);
    }

    /// A list view's header text: its dark theme keeps the text black, so it's set in the header's custom draw (sent to the list view).
    LRESULT CALLBACK ListProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (!dark::On() && msg != WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        if (msg == WM_NOTIFY)
            if (auto header = reinterpret_cast<NMHDR*>(l); header->code == NM_CUSTOMDRAW && header->hwndFrom == ListView_GetHeader(h))
            {
                auto draw = reinterpret_cast<NMCUSTOMDRAW*>(l);
                if (draw->dwDrawStage == CDDS_PREPAINT) return CDRF_NOTIFYITEMDRAW;
                if (draw->dwDrawStage == CDDS_ITEMPREPAINT) { SetTextColor(draw->hdc, Text); return CDRF_DODEFAULT; }
            }
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, ListProc, ListId);
        return DefSubclassProc(h, msg, w, l);
    }

    /// Tab controls (property sheets) have no dark theme: drawn here, light text on dark, the selected tab lighter.
    LRESULT CALLBACK TabProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (!dark::On() && msg != WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        if (msg == WM_ERASEBKGND) return 1;
        if (msg == WM_PAINT)
        {
            PAINTSTRUCT paint{};
            auto dc = BeginPaint(h, &paint);
            RECT client;
            GetClientRect(h, &client);
            FillRect(dc, &client, g_back);
            RECT body = client;
            SendMessageW(h, TCM_ADJUSTRECT, FALSE, reinterpret_cast<LPARAM>(&body));
            InflateRect(&body, 2, 2);
            const bool modern = dark::Modern();
            if (modern) body.bottom = body.top + 1;
            FrameRect(dc, &body, modern ? g_hair : g_lines);
            auto font = SelectObject(dc, reinterpret_cast<HGDIOBJ>(SendMessageW(h, WM_GETFONT, 0, 0)));
            SetBkMode(dc, TRANSPARENT);
            SetTextColor(dc, IsWindowEnabled(h) ? Text : Dim);
            const auto count = static_cast<int>(SendMessageW(h, TCM_GETITEMCOUNT, 0, 0));
            const auto selected = static_cast<int>(SendMessageW(h, TCM_GETCURSEL, 0, 0));
            for (int i = 0; i < count; i++)
            {
                RECT item;
                if (!SendMessageW(h, TCM_GETITEMRECT, i, reinterpret_cast<LPARAM>(&item))) continue;
                wchar_t text[128] = {};
                TCITEMW info{};
                info.mask = TCIF_TEXT;
                info.pszText = text;
                info.cchTextMax = 127;
                SendMessageW(h, TCM_GETITEMW, i, reinterpret_cast<LPARAM>(&info));
                if (modern)
                {
                    // Only the name, and the accent color under the one that's open.
                    SetTextColor(dc, IsWindowEnabled(h) ? i == selected ? Text : dark::modern::Quiet : Dim);
                    RECT words{};
                    DrawTextW(dc, text, -1, &words, DT_CALCRECT | DT_SINGLELINE | DT_HIDEPREFIX);
                    const int line = (std::max)(2, static_cast<int>(2 * dark::Scale(dc))), middle = (item.left + item.right) / 2;
                    if (i == selected)
                        dark::Put(dc, { middle - words.right / 2, item.bottom - line, middle + words.right / 2, item.bottom }, [&](dark::modern::Picture to)
                            { dark::modern::Box(to, 0, 0, to.w, to.h, line / 2.0, dark::Accent(), dark::Accent()); });
                    item.bottom -= line;
                }
                else
                {
                    FillRect(dc, &item, i == selected ? g_field : g_back);
                    FrameRect(dc, &item, g_lines);
                }
                DrawTextW(dc, text, -1, &item, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_HIDEPREFIX);
            }
            SelectObject(dc, font);
            EndPaint(h, &paint);
            return 0;
        }
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, TabProc, TabId);
        return DefSubclassProc(h, msg, w, l);
    }

    /// A group box's frame and title. Unthemed, Windows draws its frame with the light 3D system colors; drawn here, the frame in
    /// the line color with a gap for the title. Its inside is never painted: the controls it groups are its siblings, behind it.
    void PaintGroup(HWND h, HDC dc)
    {
        RECT rc;
        GetClientRect(h, &rc);
        wchar_t text[256] = {};
        GetWindowTextW(h, text, 256);
        const auto font = SelectObject(dc, reinterpret_cast<HGDIOBJ>(SendMessageW(h, WM_GETFONT, 0, 0)));
        TEXTMETRICW metrics{};
        GetTextMetricsW(dc, &metrics);
        const UINT prefix = SendMessageW(h, WM_QUERYUISTATE, 0, 0) & UISF_HIDEACCEL ? DT_HIDEPREFIX : 0;
        RECT title{ rc.left + 8, rc.top, rc.right - 8, rc.top + metrics.tmHeight };
        if (text[0]) DrawTextW(dc, text, -1, &title, DT_CALCRECT | DT_SINGLELINE | prefix);
        RECT frame = rc;
        frame.top += metrics.tmHeight / 2;
        if (dark::Modern()) dark::Put(dc, frame, [&](dark::modern::Picture to) { dark::modern::Box(to, 0, 0, to.w, to.h, 6 * dark::Scale(dc), dark::modern::None, dark::modern::Hair); });
        else FrameRect(dc, &frame, g_lines);
        if (text[0])
        {
            RECT gap{ title.left - 2, frame.top, (std::min)(title.right + 2, rc.right - 6), frame.top + 1 };
            FillRect(dc, &gap, g_back);
            title.right = (std::min)(title.right, rc.right - 8);
            SetBkMode(dc, TRANSPARENT);
            SetTextColor(dc, IsWindowEnabled(h) ? Text : Dim);
            DrawTextW(dc, text, -1, &title, DT_SINGLELINE | DT_END_ELLIPSIS | prefix);
        }
        SelectObject(dc, font);
    }

    LRESULT CALLBACK GroupProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (!dark::On() && msg != WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        if (msg == WM_ERASEBKGND) return 1;
        if (msg == WM_PAINT)
        {
            PAINTSTRUCT paint{};
            if (const auto dc = BeginPaint(h, &paint)) PaintGroup(h, dc);
            EndPaint(h, &paint);
            return 0;
        }
        if (msg == WM_SETTEXT || msg == WM_ENABLE || msg == WM_UPDATEUISTATE)
        {
            // Windows paints the title itself right away for these: the parent's background (a shorter title leaves none of the
            // old one) and the frame and title again over it.
            const auto result = DefSubclassProc(h, msg, w, l);
            RECT rc;
            if (const auto parent = GetParent(h); parent && GetWindowRect(h, &rc))
            {
                MapWindowPoints(nullptr, parent, reinterpret_cast<POINT*>(&rc), 2);
                RedrawWindow(parent, &rc, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
            }
            return result;
        }
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, GroupProc, GroupId);
        return DefSubclassProc(h, msg, w, l);
    }

    /// A control of a program without the common controls' newer version (the older Open window): Windows paints it from inside, in
    /// white and 3D grays no theme changes.
    bool Classic(HWND h) { return GetClassLongPtrW(h, GCLP_HMODULE) == reinterpret_cast<ULONG_PTR>(GetModuleHandleW(L"user32.dll")); }

    void Frame(HDC dc, const RECT& rc, COLORREF color)
    {
        const auto old = SetDCBrushColor(dc, color);
        FrameRect(dc, &rc, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        SetDCBrushColor(dc, old);
    }

    /// A glyph of Windows' own symbol font: 6 the arrow of a drop-down list, b a check mark.
    void Glyph(HDC dc, RECT rc, const wchar_t* glyph, COLORREF color)
    {
        const auto font = CreateFontW((std::min)(rc.right - rc.left, rc.bottom - rc.top), 0, 0, 0, FW_NORMAL, 0, 0, 0, SYMBOL_CHARSET, 0, 0, 0, 0, L"Marlett");
        const auto old = SelectObject(dc, font);
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, color);
        DrawTextW(dc, glyph, 1, &rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
        SelectObject(dc, old);
        DeleteObject(font);
    }

    void PaintClassicButton(HWND h, HDC dc)
    {
        RECT rc;
        GetClientRect(h, &rc);
        const auto style = GetWindowLongW(h, GWL_STYLE);
        const auto type = style & BS_TYPEMASK;
        const auto state = SendMessageW(h, BM_GETSTATE, 0, 0);
        const bool push = type == BS_PUSHBUTTON || type == BS_DEFPUSHBUTTON, enabled = IsWindowEnabled(h) != FALSE;
        const auto color = enabled ? Text : Dim;
        const UINT prefix = SendMessageW(h, WM_QUERYUISTATE, 0, 0) & UISF_HIDEACCEL ? DT_HIDEPREFIX : 0;
        wchar_t text[256] = {};
        GetWindowTextW(h, text, 256);
        const bool modern = dark::Modern();
        const dark::modern::State now{ enabled, (state & BST_HOT) != 0, (state & BST_PUSHED) != 0 };
        FillRect(dc, &rc, !push || modern ? g_back : state & BST_PUSHED ? g_hot : g_field);
        RECT words = rc;
        if (push && modern) dark::Put(dc, rc, [&](dark::modern::Picture to) { dark::modern::Push(to, now, type == BS_DEFPUSHBUTTON, dark::Accent(), dark::Scale(dc)); });
        else if (push) Frame(dc, rc, type == BS_DEFPUSHBUTTON || (state & BST_FOCUS) ? RGB(150, 150, 150) : Lines);
        else
        {
            const int size = (std::min)(MulDiv(13, GetDeviceCaps(dc, LOGPIXELSX), 96), static_cast<int>(rc.bottom));
            RECT box{ 0, (rc.bottom - size) / 2, size, (rc.bottom - size) / 2 + size };
            if (modern)
                dark::Put(dc, box, [&](dark::modern::Picture to)
                    { dark::modern::Check(to, state & BST_CHECKED ? dark::modern::Mark::Full : state & BST_INDETERMINATE ? dark::modern::Mark::Part : dark::modern::Mark::Empty, now, false, dark::Accent()); });
            else
            {
                FillRect(dc, &box, g_field);
                Frame(dc, box, enabled ? RGB(150, 150, 150) : Lines);
                if (state & (BST_CHECKED | BST_INDETERMINATE)) Glyph(dc, box, L"b", state & BST_CHECKED ? color : Dim);
            }
            words.left = size + 4;
        }
        const auto font = SelectObject(dc, reinterpret_cast<HGDIOBJ>(SendMessageW(h, WM_GETFONT, 0, 0)));
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, push && modern ? dark::modern::PushText(enabled, type == BS_DEFPUSHBUTTON, dark::Accent()) : color);
        DrawTextW(dc, text, -1, &words, DT_VCENTER | DT_SINGLELINE | prefix | (push ? DT_CENTER : DT_LEFT));
        if ((state & BST_FOCUS) && !(SendMessageW(h, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS))
        {
            if (push) InflateRect(&words, -3, -3);
            else DrawTextW(dc, text, -1, &words, DT_SINGLELINE | DT_CALCRECT | prefix), OffsetRect(&words, 0, (rc.bottom - words.bottom) / 2);
            SetBkColor(dc, Back);
            DrawFocusRect(dc, &words);
        }
        SelectObject(dc, font);
    }

    LRESULT CALLBACK ClassicProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR combo)
    {
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, ClassicProc, ClassicId);
        if (!dark::On() || msg == WM_NCDESTROY) return DefSubclassProc(h, msg, w, l); // high contrast: as Windows draws it
        if (!combo)
        {
            if (msg == WM_ERASEBKGND) return 1;
            if (msg == WM_PAINT)
            {
                PAINTSTRUCT paint{};
                if (const auto dc = BeginPaint(h, &paint)) PaintClassicButton(h, dc);
                EndPaint(h, &paint);
                return 0;
            }
            const auto result = DefSubclassProc(h, msg, w, l);
            // Windows paints these at once, in its own colors.
            if (msg == BM_SETSTATE || msg == BM_SETCHECK || msg == BM_SETSTYLE || msg == WM_SETTEXT || msg == WM_ENABLE || msg == WM_SETFOCUS || msg == WM_KILLFOCUS || msg == WM_UPDATEUISTATE
                || msg == WM_LBUTTONUP || msg == WM_KEYUP || msg == WM_CAPTURECHANGED) InvalidateRect(h, nullptr, FALSE);
            return result;
        }
        const auto result = DefSubclassProc(h, msg, w, l);
        if (msg == WM_PAINT || msg == WM_LBUTTONDOWN || msg == WM_LBUTTONUP || msg == WM_CAPTURECHANGED || msg == WM_ENABLE || msg == WM_SETFOCUS || msg == WM_KILLFOCUS)
        {
            COMBOBOXINFO info{ sizeof info };
            RECT rc;
            GetClientRect(h, &rc);
            if (const auto dc = GetComboBoxInfo(h, &info) ? GetDC(h) : nullptr)
            {
                Frame(dc, rc, Lines);
                InflateRect(&rc, -1, -1);
                Frame(dc, rc, Field);
                if (!IsRectEmpty(&info.rcButton))
                {
                    FillRect(dc, &info.rcButton, g_field);
                    Glyph(dc, info.rcButton, L"6", IsWindowEnabled(h) ? Text : Dim);
                }
                ReleaseDC(h, dc);
            }
        }
        return result;
    }

    /// A page of Control Panel draws into pictures of its own, now and then outside its painting (what moves or fades): while it answers a
    /// message, what it draws is its.
    LRESULT CALLBACK PageProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, PageProc, PageId);
        const auto before = dark::Inside(h);
        const auto result = DefSubclassProc(h, msg, w, l);
        dark::Inside(before);
        return result;
    }

    /// A window's sunken or raised border, which Windows draws outside the program's own painting, in white and gray.
    LRESULT CALLBACK EdgeProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        const auto result = DefSubclassProc(h, msg, w, l);
        if (dark::On() && (msg == WM_NCPAINT || (dark::Modern() && (msg == WM_SETFOCUS || msg == WM_KILLFOCUS || msg == WM_ENABLE)))) dark::Edge(h); // a field's lower line says it has the focus
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, EdgeProc, EdgeId);
        return result;
    }

    /// The static texts and lines Windows paints with its own 3D colors: disabled text (embossed in white) and etched lines.
    LRESULT CALLBACK StaticProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
    {
        const auto type = GetWindowLongW(h, GWL_STYLE) & SS_TYPEMASK;
        const bool etched = type == SS_ETCHEDHORZ || type == SS_ETCHEDVERT || type == SS_ETCHEDFRAME, text = type <= SS_RIGHT || type == SS_LEFTNOWORDWRAP;
        if (msg == WM_PAINT && dark::On() && (etched || (text && !IsWindowEnabled(h))))
        {
            PAINTSTRUCT paint{};
            RECT rc;
            GetClientRect(h, &rc);
            if (const auto dc = BeginPaint(h, &paint))
            {
                if (type == SS_ETCHEDFRAME) FrameRect(dc, &rc, g_lines);
                else if (etched)
                {
                    if (type == SS_ETCHEDHORZ) rc.bottom = rc.top + 1; else rc.right = rc.left + 1;
                    FillRect(dc, &rc, g_lines);
                }
                else
                {
                    wchar_t caption[1024] = {};
                    GetWindowTextW(h, caption, 1024);
                    FillRect(dc, &rc, g_back);
                    const auto font = SelectObject(dc, reinterpret_cast<HGDIOBJ>(SendMessageW(h, WM_GETFONT, 0, 0)));
                    SetBkMode(dc, TRANSPARENT);
                    SetTextColor(dc, Dim);
                    DrawTextW(dc, caption, -1, &rc, DT_EXPANDTABS | (type == SS_LEFTNOWORDWRAP ? 0 : DT_WORDBREAK) | (type == SS_CENTER ? DT_CENTER : type == SS_RIGHT ? DT_RIGHT : 0)
                        | (GetWindowLongW(h, GWL_STYLE) & SS_NOPREFIX ? DT_NOPREFIX : SendMessageW(h, WM_QUERYUISTATE, 0, 0) & UISF_HIDEACCEL ? DT_HIDEPREFIX : 0));
                    SelectObject(dc, font);
                }
            }
            EndPaint(h, &paint);
            return 0;
        }
        if (msg == WM_NCDESTROY) RemoveWindowSubclass(h, StaticProc, StaticId);
        return DefSubclassProc(h, msg, w, l);
    }

    /// A Windows Forms control (the managed snap-ins in consoles, e.g. Task Scheduler's task list and details: classes
    /// "WindowsForms10.<native class>.app..."), or a window inside one. Forms paints its panels, labels and check boxes itself with
    /// the system colors read through .NET, which this DLL doesn't reach: darkening only some of its controls left dark headers with
    /// black text and dark fields on white panels. Left light as a whole; a top-level form gets only the dark title bar.
    bool InWinForms(HWND h)
    {
        const auto desktop = GetDesktopWindow();
        for (auto w = h; w && w != desktop; w = GetAncestor(w, GA_PARENT))
        {
            wchar_t cls[16] = {};
            if (GetClassNameW(w, cls, 16) == 15 && CompareStringOrdinal(cls, 15, L"WindowsForms10.", 15, TRUE) == CSTR_EQUAL) return true;
        }
        return false;
    }

    /// Windows' drawing functions replaced, once. In File Explorer only when it first has something to darken: until then a folder
    /// window is drawn by Windows alone.
    bool Painting()
    {
        static const bool started = dark::StartPaint(g_scope == Scope::App ? dark::Reach::Program : g_scope == Scope::Dialogs ? dark::Reach::Dialogs : dark::Reach::FileDialogs);
        return started;
    }

    void ParentColors(HWND h)
    {
        if (auto parent = GetParent(h)) Subclass(parent, FrameProc, FrameId);
    }

    constexpr INT_PTR Textured = 2, WasDark = 4, InModern = 8;

    /// Once per window, on its own thread (subclassing works only there).
    void Darken(HWND h)
    {
        // A window shown by another thread (EVENT_OBJECT_SHOW runs there) or a child of another thread's: not marked, so its own
        // thread can still take it.
        if (!IsWindow(h) || GetWindowThreadProcessId(h, nullptr) != GetCurrentThreadId() || GetPropW(h, Mark) || !dark::On() || !InScope(h) || GetPropW(h, Mark) || !Painting()) return; // asked twice: InScope may have taken a whole page, this window with it
        // With what Undo puts back: a page's light texture, a title bar that was dark already (File Explorer's newer dialogs).
        BOOL was = FALSE;
        if (GetAncestor(h, GA_ROOT) == h) DwmGetWindowAttribute(h, 20, &was, sizeof was);
        SetPropW(h, Mark, reinterpret_cast<HANDLE>(static_cast<INT_PTR>(1 | (IsThemeDialogTextureEnabled(h) ? Textured : 0) | (was ? WasDark : 0) | (dark::Modern() ? InModern : 0))));
        Probe(IsWindowVisible(h) ? "darken (visible)" : "darken (hidden)", h);
        wchar_t cls[128] = {};
        // A task dialog's buttons and links sit in DirectUI, which draws the dialog's body light whatever its theme (text colors are
        // read when it's built): left as they are, so the dialog stays readable with only its title bar dark.
        if (const auto parent = GetParent(h); parent && GetClassNameW(parent, cls, 128) && Is(cls, L"CtrlNotifySink") && GetPropW(GetAncestor(h, GA_ROOT), Mark)) return;
        GetClassNameW(h, cls, 128);
        const bool top = GetAncestor(h, GA_ROOT) == h;
        if (InWinForms(h))
        {
            // Its text boxes and lists are Windows' own, which draw their text from inside Windows: the colors their parent answers.
            if (wcsstr(cls, L".EDIT.") || wcsstr(cls, L".LISTBOX.") || wcsstr(cls, L".COMBOBOX.")) ParentColors(h);
            // Forms asks Windows for its window procedure once, maybe before this DLL came: its borders are taken window by window.
            if (GetWindowLongW(h, GWL_EXSTYLE) & (WS_EX_CLIENTEDGE | WS_EX_STATICEDGE))
            {
                Subclass(h, EdgeProc, EdgeId);
                SetWindowPos(h, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            if (top)
            {
                BOOL dark = TRUE;
                DwmSetWindowAttribute(h, 20, &dark, sizeof dark);
                SetWindowPos(h, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            return;
        }
        if (g_scope == Scope::App && Is(cls, L"Internet Explorer_Server")) { dark::PageShown(h); return; }
        if (g_allowDark) g_allowDark(h, TRUE);
        if (GetWindowLongW(h, GWL_EXSTYLE) & (WS_EX_CLIENTEDGE | WS_EX_STATICEDGE)) Subclass(h, EdgeProc, EdgeId);
        if (top || Is(cls, L"#32770"))
        {
            EnableThemeDialogTexture(h, ETDT_DISABLE); // a property page's light tab texture, behind its controls' corners
            Subclass(h, FrameProc, FrameId);
            if (top)
            {
                BOOL dark = TRUE;
                DwmSetWindowAttribute(h, 20, &dark, sizeof dark); // DWMWA_USE_IMMERSIVE_DARK_MODE: the title bar
                SetWindowPos(h, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                // In File Explorer a dialog is taken when it's shown: the controls it created before are done now.
                if (g_scope != Scope::App) EnumChildWindows(h, DarkenChild, 0);
            }
        }
        else if (Is(cls, WC_TREEVIEWW))
        {
            SetWindowTheme(h, L"DarkMode_Explorer", nullptr);
            TreeView_SetBkColor(h, Back);
            TreeView_SetTextColor(h, Text);
            TreeView_SetLineColor(h, Lines);
            dark::Restyle(h); // dark mode back on: its boxes were given back when it went off
        }
        else if (Is(cls, WC_LISTVIEWW))
        {
            SetWindowTheme(h, L"DarkMode_Explorer", nullptr);
            ListView_SetBkColor(h, Back);
            ListView_SetTextBkColor(h, Back);
            ListView_SetTextColor(h, Text);
            dark::Restyle(h);
            Subclass(h, ListProc, ListId);
            if (auto header = ListView_GetHeader(h)) Darken(header);
        }
        else if (Is(cls, WC_HEADERW)) SetWindowTheme(h, L"DarkMode_ItemsView", nullptr);
        else if (Is(cls, WC_TABCONTROLW)) Subclass(h, TabProc, TabId);
        else if (Is(cls, STATUSCLASSNAMEW)) Subclass(h, StatusProc, StatusId);
        else if (Is(cls, L"MDIClient")) Subclass(h, EraseProc, EraseId);
        else if (Is(cls, REBARCLASSNAMEW))
        {
            SetWindowTheme(h, L"", L""); // the rebar's colors apply only unthemed
            SendMessageW(h, RB_SETBKCOLOR, 0, Back);
            SendMessageW(h, RB_SETTEXTCOLOR, 0, Text);
            // Its band borders (the light line between a console's menu bar and its toolbar) take its color scheme.
            COLORSCHEME scheme{ sizeof scheme, Back, Back };
            SendMessageW(h, RB_SETCOLORSCHEME, 0, reinterpret_cast<LPARAM>(&scheme));
        }
        else if (Is(cls, WC_EDITW) || Is(cls, WC_COMBOBOXW) || Is(cls, WC_LISTBOXW) || Is(cls, L"ComboLBox"))
        {
            // A multiline edit's own scroll bars take the Explorer theme's dark ones; the other fields the dark field theme.
            const bool multiline = Is(cls, WC_EDITW) && (GetWindowLongW(h, GWL_STYLE) & ES_MULTILINE);
            SetWindowTheme(h, multiline || Is(cls, WC_LISTBOXW) || Is(cls, L"ComboLBox") ? L"DarkMode_Explorer" : L"DarkMode_CFD", nullptr);
            ParentColors(h);
            if (Is(cls, WC_COMBOBOXW) && Classic(h)) Subclass(h, ClassicProc, ClassicId, 1);
        }
        else if (Is(cls, WC_BUTTONW))
        {
            const auto type = GetWindowLongW(h, GWL_STYLE) & BS_TYPEMASK;
            const bool drawn = (GetWindowLongW(h, GWL_STYLE) & (BS_ICON | BS_BITMAP | BS_MULTILINE | BS_PUSHLIKE | BS_LEFTTEXT)) == 0
                && (type == BS_PUSHBUTTON || type == BS_DEFPUSHBUTTON || type == BS_CHECKBOX || type == BS_AUTOCHECKBOX || type == BS_3STATE || type == BS_AUTO3STATE);
            if (drawn && Classic(h)) Subclass(h, ClassicProc, ClassicId);
            const bool push = type == BS_PUSHBUTTON || type == BS_DEFPUSHBUTTON || type == BS_SPLITBUTTON || type == BS_DEFSPLITBUTTON;
            // Push buttons have a dark theme; check boxes, radio buttons and group boxes take WM_CTLCOLOR* text colors only unthemed.
            if (push) SetWindowTheme(h, L"DarkMode_Explorer", nullptr);
            else SetWindowTheme(h, L"", L"");
            if (type == BS_GROUPBOX) Subclass(h, GroupProc, GroupId); // unthemed, its frame would be light
            ParentColors(h);
        }
        else if (Is(cls, TRACKBAR_CLASSW))
        {
            // Its background comes from its parent's WM_CTLCOLORSTATIC. Progress bars, up-down controls, date pickers and month
            // calendars are left as they are: the dark theme drew a white progress bar and changed nothing visible on the others.
            SetWindowTheme(h, L"DarkMode_Explorer", nullptr);
            ParentColors(h);
        }
        else if (Is(cls, TOOLBARCLASSNAMEW))
        {
            // Its notifications go to the window TB_SETPARENT named, which may not be its parent: read (set and put back) and subclass it.
            const auto target = reinterpret_cast<HWND>(SendMessageW(h, TB_SETPARENT, reinterpret_cast<WPARAM>(GetParent(h)), 0));
            if (target)
            {
                SendMessageW(h, TB_SETPARENT, reinterpret_cast<WPARAM>(target), 0);
                if (GetWindowThreadProcessId(target, nullptr) == GetCurrentThreadId() && InScope(target)) Subclass(target, FrameProc, FrameId);
            }
        }
        else if ((Is(cls, L"RICHEDIT50W") || Is(cls, L"RichEdit20W")))
        {
            // A rich edit keeps its own colors (Character Map's "Characters to copy"): the background, and the text from now on.
            SendMessageW(h, EM_SETBKGNDCOLOR, 0, Field);
            CHARFORMAT2W format{};
            format.cbSize = sizeof format;
            format.dwMask = CFM_COLOR;
            format.crTextColor = Text;
            SendMessageW(h, EM_SETCHARFORMAT, SCF_DEFAULT, reinterpret_cast<LPARAM>(&format));
            SendMessageW(h, EM_SETCHARFORMAT, SCF_ALL, reinterpret_cast<LPARAM>(&format));
        }
        else if (Is(cls, WC_STATICW))
        {
            Subclass(h, StaticProc, StaticId);
            ParentColors(h);
        }
        else if (Is(cls, WC_SCROLLBARW)) SetWindowTheme(h, L"DarkMode_Explorer", nullptr);
        else if (g_scope == Scope::Dialogs && Is(cls, L"DirectUIHWND") && !GetPropW(GetAncestor(h, GA_ROOT), Mark)) Subclass(h, PageProc, PageId);
        else return;
        InvalidateRect(h, nullptr, TRUE);
    }

    void CALLBACK OnWindowEvent(HWINEVENTHOOK, DWORD event, HWND h, LONG object, LONG child, DWORD, DWORD)
    {
        if (object != OBJID_WINDOW || child != CHILDID_SELF || !h) return;
        if (event == EVENT_OBJECT_DESTROY)
        {
            RemovePropW(h, Mark);
            RemovePropW(h, Taken);
            RemovePropW(h, PageMark);
            dark::Forget(h);
            if (h == g_files) g_files = nullptr; // the handle may be another window's next
        }
        else
        {
            if (event == EVENT_OBJECT_CREATE) dark::PatchNew(); // modules loaded since
            Darken(h);
        }
    }

    BOOL CALLBACK DarkenChild(HWND h, LPARAM) { Darken(h); return TRUE; }

    BOOL CALLBACK DarkenOpen(HWND h, LPARAM)
    {
        DWORD pid = 0;
        if (GetWindowThreadProcessId(h, &pid) == GetCurrentThreadId() && pid == GetCurrentProcessId() && !GetPropW(h, Mark))
        {
            Darken(h);
            EnumChildWindows(h, DarkenChild, 0);
            if (g_scope == Scope::Dialogs && !GetPropW(h, Mark)) return TRUE; // a folder window: its page's windows were asked to paint again one by one
            // A console's pane on a thread that is still loading can't paint yet: what the window shows meanwhile, white, is painted over,
            // its children too (they share one picture), and each paints itself when it can.
            if (const auto dc = g_scope == Scope::App ? GetDCEx(h, nullptr, DCX_CACHE) : nullptr)
            {
                Fill(dc, h, g_back);
                ReleaseDC(h, dc);
            }
            RedrawWindow(h, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
        }
        return TRUE;
    }

    /// The switch went off with the window open: what Darken gave it, back to Windows' own. The functions in front of its messages stay and
    /// pass everything on. shortcut: what the program itself keeps (pictures and GDI+ brushes it made meanwhile) and a theme of its own
    /// choosing come back when it's opened again; children of another thread's are left to that thread's windows.
    BOOL CALLBACK Undo(HWND h, LPARAM)
    {
        const auto mark = reinterpret_cast<INT_PTR>(GetPropW(h, Mark));
        if (!mark || GetWindowThreadProcessId(h, nullptr) != GetCurrentThreadId()) return TRUE;
        RemovePropW(h, Mark);
        RemovePropW(h, PageMark);
        wchar_t cls[32] = {};
        GetClassNameW(h, cls, 32);
        if (GetAncestor(h, GA_ROOT) == h)
        {
            BOOL dark = (mark & WasDark) != 0;
            DwmSetWindowAttribute(h, 20, &dark, sizeof dark);
        }
        if (Is(cls, L"Internet Explorer_Server")) { dark::PageShown(h); return TRUE; }
        if (InWinForms(h)) return TRUE;
        if (g_allowDark && !(mark & WasDark)) g_allowDark(h, FALSE);
        if (mark & Textured) EnableThemeDialogTexture(h, ETDT_ENABLETAB);
        for (const auto themed : { WC_TREEVIEWW, WC_LISTVIEWW, WC_HEADERW, WC_EDITW, WC_COMBOBOXW, WC_LISTBOXW, L"ComboLBox", WC_BUTTONW, TRACKBAR_CLASSW, WC_SCROLLBARW, REBARCLASSNAMEW })
            if (Is(cls, themed)) SetWindowTheme(h, nullptr, nullptr);
        const auto ground = GetSysColor(COLOR_WINDOW), face = GetSysColor(COLOR_BTNFACE);
        if (Is(cls, WC_TREEVIEWW))
        {
            TreeView_SetBkColor(h, -1);
            TreeView_SetTextColor(h, -1);
            TreeView_SetLineColor(h, CLR_DEFAULT);
        }
        else if (Is(cls, WC_LISTVIEWW))
        {
            ListView_SetBkColor(h, ground);
            ListView_SetTextBkColor(h, ground);
            ListView_SetTextColor(h, GetSysColor(COLOR_WINDOWTEXT));
        }
        else if (Is(cls, REBARCLASSNAMEW))
        {
            SendMessageW(h, RB_SETBKCOLOR, 0, face);
            SendMessageW(h, RB_SETTEXTCOLOR, 0, GetSysColor(COLOR_BTNTEXT));
            COLORSCHEME scheme{ sizeof scheme, CLR_DEFAULT, CLR_DEFAULT };
            SendMessageW(h, RB_SETCOLORSCHEME, 0, reinterpret_cast<LPARAM>(&scheme));
        }
        else if (Is(cls, L"RICHEDIT50W") || Is(cls, L"RichEdit20W"))
        {
            SendMessageW(h, EM_SETBKGNDCOLOR, TRUE, 0);
            CHARFORMAT2W format{};
            format.cbSize = sizeof format;
            format.dwMask = CFM_COLOR;
            format.dwEffects = CFE_AUTOCOLOR;
            SendMessageW(h, EM_SETCHARFORMAT, SCF_DEFAULT, reinterpret_cast<LPARAM>(&format));
            SendMessageW(h, EM_SETCHARFORMAT, SCF_ALL, reinterpret_cast<LPARAM>(&format));
        }
        dark::Restyle(h);
        return TRUE;
    }

    constexpr UINT Everything = RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN;

    /// Popup menus and scroll bars of one of Windows' own programs: dark or as Windows has them. uxtheme by ordinal (Windows 10 1903 and
    /// later): 135 SetPreferredAppMode, 104 RefreshImmersiveColorPolicyState, 136 FlushMenuThemes. File Explorer keeps its own app mode.
    void AppMode(int mode)
    {
        const auto ux = g_scope == Scope::App ? GetModuleHandleW(L"uxtheme.dll") : nullptr;
        if (!ux) return;
        using ModeFn = int(WINAPI*)(int);
        using VoidFn = void(WINAPI*)();
        if (auto setMode = reinterpret_cast<ModeFn>(GetProcAddress(ux, MAKEINTRESOURCEA(135)))) setMode(mode);
        if (auto refresh = reinterpret_cast<VoidFn>(GetProcAddress(ux, MAKEINTRESOURCEA(104)))) refresh();
        if (auto flush = reinterpret_cast<VoidFn>(GetProcAddress(ux, MAKEINTRESOURCEA(136)))) flush();
    }

    /// The switch went off (KOS Engine tells each thread that has a window): this thread's windows back to Windows' own look.
    void Stop()
    {
        if (!g_started || g_scope == Scope::Files) return;
        dark::SetOff(true);
        dark::ReadContrast();
        AppMode(0);
        EnumThreadWindows(GetCurrentThreadId(), [](HWND h, LPARAM) -> BOOL
        {
            Undo(h, 0);
            EnumChildWindows(h, Undo, 0);
            SetWindowPos(h, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            RedrawWindow(h, nullptr, nullptr, Everything);
            return TRUE;
        }, 0);
    }

    /// The other style, asked for while the program runs: this thread's windows that have the one before, again (KOS Engine tells each thread).
    void Restyle(bool modern)
    {
        if (dark::Modern() != modern) dark::SetModern(modern);
        EnumThreadWindows(GetCurrentThreadId(), [](HWND h, LPARAM) -> BOOL
        {
            const auto again = [](HWND window, LPARAM) -> BOOL
            {
                const auto mark = reinterpret_cast<INT_PTR>(GetPropW(window, Mark));
                if (!mark || ((mark & InModern) != 0) == dark::Modern() || GetWindowThreadProcessId(window, nullptr) != GetCurrentThreadId()) return TRUE;
                SetPropW(window, Mark, reinterpret_cast<HANDLE>(mark ^ InModern));
                dark::Restyle(window);
                RedrawWindow(window, nullptr, nullptr, Everything);
                return TRUE;
            };
            again(h, 0);
            EnumChildWindows(h, again, 0);
            return TRUE;
        }, 0);
    }

    void Start(Scope scope, bool modern)
    {
        if (scope == Scope::None) return;
        dark::SetOff(false);
        dark::ReadContrast();
        if (!dark::On()) return; // high contrast: nothing is touched
        if (g_started.exchange(true))
        {
            // Already here, asked again for a window: one shown while the first was being set up, on another thread, was missed.
            if (g_scope != scope) return;
            AppMode(2);
            Restyle(modern);
            EnumWindows(DarkenOpen, 0);
            return;
        }
        g_scope = scope;
        dark::SetModern(modern);
        // The app's windows keep using this code until they close: never unloaded (KOS Engine removes its hook right away).
        HMODULE self;
        if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN, reinterpret_cast<LPCWSTR>(&Start), &self)) return;
        g_back = CreateSolidBrush(Back);
        g_field = CreateSolidBrush(Field);
        g_hot = CreateSolidBrush(Hot);
        g_lines = CreateSolidBrush(Lines);
        g_hair = CreateSolidBrush(dark::modern::Hair);
        if (auto ux = LoadLibraryExW(L"uxtheme.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32)) g_allowDark = reinterpret_cast<AllowDarkFn>(GetProcAddress(ux, MAKEINTRESOURCEA(133))); // AllowDarkModeForWindow
        AppMode(2); // ForceDark
        if (g_scope != Scope::Dialogs && !Painting()) return;
        // New windows of this process, on whichever thread creates them (in context: the callback runs on that thread). Installed
        // from a thread of its own that never ends: Windows removes a hook when its thread exits, and in File Explorer the hooked
        // thread is the first dialog's, gone when that dialog closes.
        if (const auto ready = CreateEventW(nullptr, TRUE, FALSE, nullptr))
        {
            const auto owner = CreateThread(nullptr, 0, [](void* signal) -> DWORD
            {
                HMODULE module;
                GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, reinterpret_cast<LPCWSTR>(&OnWindowEvent), &module);
                SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_SHOW, module, OnWindowEvent, GetCurrentProcessId(), 0, WINEVENT_INCONTEXT);
                SetEvent(static_cast<HANDLE>(signal));
                Sleep(INFINITE);
                return 0;
            }, ready, 0, nullptr);
            // Windows created meanwhile on other threads would be missed. Not signalled in time: the thread still holds the event.
            if (!owner || WaitForSingleObject(ready, 2000) == WAIT_OBJECT_0) CloseHandle(ready);
            if (owner) CloseHandle(owner);
        }
        // The windows already open on this thread (the one KOS Engine hooked: the app's UI thread).
        Probe("open windows", nullptr);
        EnumWindows(DarkenOpen, 0);
    }
}

/// In the lParam of KOS Engine's WM_NULL (DarkApps.Style). 0 is an engine from before the styles: Classic.
enum class Style : LPARAM { Classic = 1, Modern = 2, Off = 3 };
constexpr WPARAM EngineMark = 0x4B4F53; // DarkApps.Mark: another program's WM_NULL to this thread isn't the engine's

/// KOS Engine's thread hook: its WM_NULL starts dark mode in this process (once), and later tells it the style or that it's off. Only that one: the hook also sees every message
/// the app sends its own windows, and starting in the middle of the app's setup darkened controls it hadn't finished (the ODBC
/// administrator crashed in odbccp32.dll). A message from another thread arrives only where the app takes messages.
extern "C" LRESULT CALLBACK DarkHook(int code, WPARAM w, LPARAM l)
{
    if (const auto message = reinterpret_cast<const CWPSTRUCT*>(l); code == HC_ACTION && message->message == WM_NULL && message->wParam == EngineMark)
    {
        if (static_cast<Style>(message->lParam) == Style::Off) Stop();
        else Start(Allowed(), static_cast<Style>(message->lParam) == Style::Modern);
    }
    return CallNextHookEx(nullptr, code, w, l);
}

/// The same for the Open or Save window of a program that isn't Windows': the window the message was sent to, and only that one.
extern "C" LRESULT CALLBACK FileDialogHook(int code, WPARAM w, LPARAM l)
{
    wchar_t cls[8] = {};
    if (const auto message = reinterpret_cast<const CWPSTRUCT*>(l); code == HC_ACTION && message->message == WM_NULL && message->wParam == EngineMark
        && GetClassNameW(message->hwnd, cls, 8) && Is(cls, L"#32770") && Allowed() == Scope::None && !dark::IsSystem())
    {
        g_files = message->hwnd;
        if (g_started)
        {
            dark::PatchNew();
            if (g_scope == Scope::Files) Restyle(static_cast<Style>(message->lParam) == Style::Modern);
            Darken(message->hwnd);
        }
        else Start(Scope::Files, static_cast<Style>(message->lParam) == Style::Modern);
        RedrawWindow(message->hwnd, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN);
    }
    return CallNextHookEx(nullptr, code, w, l);
}

/// KOS Engine asks this before it loads the DLL anywhere: 0 no, 1 one of Windows' own programs, 2 File Explorer (its dialogs and Control Panel's pages).
extern "C" int WINAPI DarkTarget(const wchar_t* exe, const wchar_t* commandLine) { return dark::Decide(exe, commandLine); }
