// Dark mode's drawing: Windows' drawing functions are replaced in this process by ones that change the color as it is painted.
// No code of Windows or of the program is changed, only pointers: the import tables of the loaded modules (delay-loaded slots too) and, in Windows' own programs,
// the export tables of the drawing DLLs, so modules loaded later and GetProcAddress get the same functions (through small jumps written to
// a page of this DLL's own, never writable and executable at once). What is recolored is
// decided by value (DarkColor.h) and only for a screen DC: printing, metafiles, one-bit masks and copied images stay as they are.
#include "DarkPaint.h"
#include "DarkColor.h"
#include <uxtheme.h>
#include <commctrl.h>
#include <vssym32.h>
#include <usp10.h>
#include <winternl.h>
#include <psapi.h>
#include <atomic>
#include <initializer_list>

namespace dark
{
    const wchar_t* const Mark = L"KosShell.Dark";
}

namespace
{
    using namespace dark;
    Reach g_reach;
    std::atomic<bool> g_on{ false }, g_off{ false }, g_dirty{ false }, g_modern{ false };
    std::atomic<COLORREF> g_accent{ RGB(76, 160, 240) };
    thread_local HWND t_painting; // the window between BeginPaint and EndPaint: whose memory DCs these are
    thread_local HWND t_inside; // one of Control Panel's pages answering a message: whose they are outside a painting

    thread_local int t_theme; // inside a part that is recolored as a whole: what Windows draws it with is left alone

    bool Marked(HWND h)
    {
        const auto root = h ? GetAncestor(h, GA_ROOT) : nullptr;
        return root && (GetPropW(root, Mark) || GetPropW(h, Mark)); // itself: a page of Control Panel in a folder window
    }

    /// A DC whose drawing is recolored.
    bool Dark(HDC dc)
    {
        if (!g_on.load(std::memory_order_relaxed) || !dc || t_theme) return false;
        const auto type = GetObjectType(dc);
        if (type != OBJ_DC && type != OBJ_MEMDC) return false;
        if (GetDeviceCaps(dc, TECHNOLOGY) != DT_RASDISPLAY) return false;
        if (type == OBJ_MEMDC)
        {
            BITMAP bitmap{};
            if (GetObjectW(GetCurrentObject(dc, OBJ_BITMAP), sizeof bitmap, &bitmap) && bitmap.bmBitsPixel == 1) return false; // a mask
            return g_reach == Reach::Program || Marked(t_painting ? t_painting : t_inside);
        }
        return g_reach == Reach::Program || Marked(WindowFromDC(dc));
    }

    /// What is being drawn is one of Control Panel's pages in a folder window.
    bool InPage()
    {
        const auto owner = t_painting ? t_painting : t_inside;
        return g_reach == Reach::Dialogs && owner && GetPropW(owner, Mark) && !GetPropW(GetAncestor(owner, GA_ROOT), Mark);
    }

    bool SolidBrush(HDC dc, HBRUSH brush, COLORREF& color)
    {
        if (reinterpret_cast<ULONG_PTR>(brush) - 1 <= COLOR_MENUBAR) { color = GetSysColor(static_cast<int>(reinterpret_cast<ULONG_PTR>(brush)) - 1); return true; }
        if (brush == GetStockObject(DC_BRUSH)) { color = GetDCBrushColor(dc); return true; }
        LOGBRUSH log{};
        if (!GetObjectW(brush, sizeof log, &log) || log.lbStyle != BS_SOLID) return false;
        color = log.lbColor;
        return true;
    }

    /// The DC's brush and pen in dark colors while one function draws.
    struct Tools
    {
        HDC dc = nullptr;
        HGDIOBJ brush = nullptr, pen = nullptr;
        COLORREF brushColor = 0, back = CLR_INVALID;
        HPEN made = nullptr;
        Tools(HDC target, bool fill, bool line)
        {
            if (!Dark(target)) return;
            dc = target;
            COLORREF color;
            if (fill)
            {
                const auto current = static_cast<HBRUSH>(GetCurrentObject(dc, OBJ_BRUSH));
                if (SolidBrush(dc, current, color) && Background(color) != color)
                {
                    brush = SelectObject(dc, GetStockObject(DC_BRUSH));
                    brushColor = SetDCBrushColor(dc, Background(color));
                }
                // Slanted lines (the strip over Performance Monitor's graph): the space between them takes the DC's background color.
                else if (LOGBRUSH hatch{}; GetObjectW(current, sizeof hatch, &hatch) && hatch.lbStyle == BS_HATCHED) back = SetBkColor(dc, Background(GetBkColor(dc)));
            }
            LOGPEN log{};
            if (line && GetObjectW(GetCurrentObject(dc, OBJ_PEN), sizeof log, &log) == sizeof log && log.lopnStyle <= PS_DASHDOTDOT)
                if (const auto to = Line(log.lopnColor); to != log.lopnColor && (made = CreatePen(log.lopnStyle, log.lopnWidth.x, to)) != nullptr) pen = SelectObject(dc, made);
        }
        ~Tools()
        {
            if (brush) { SetDCBrushColor(dc, brushColor); SelectObject(dc, brush); }
            if (back != CLR_INVALID) SetBkColor(dc, back);
            if (pen) SelectObject(dc, pen);
            if (made) DeleteObject(made);
        }
        Tools(const Tools&) = delete;
        Tools& operator=(const Tools&) = delete;
    };

    /// The DC's text colors dark while one function draws text. SetTextColor itself is left alone: programs also use it for masks.
    struct Colors
    {
        HDC dc = nullptr;
        COLORREF text = 0, back = 0;
        /// line: the text's box is one or two pixels thin, a line drawn as a filled box without text.
        explicit Colors(HDC target, bool line = false)
        {
            if (!Dark(target)) return;
            dc = target;
            text = SetTextColor(dc, Foreground(GetTextColor(dc)));
            const auto now = GetBkColor(dc);
            back = SetBkColor(dc, line && Bright(now) < 190 ? Line(now) : Surface(now)); // the strip under a header's text is one (Event Viewer)
        }
        ~Colors() { if (dc) { SetTextColor(dc, text); SetBkColor(dc, back); } }
        Colors(const Colors&) = delete;
        Colors& operator=(const Colors&) = delete;
    };

    // ---- the replacements: each calls Windows' function as it was found at the start (real::), never by its name. Another program's
    // DLL that patches import tables patches this module's too, and its replacement comes back here: the two would call each other
    // until the stack ends (File Explorer, 2026-12-30). Not covered: a DLL that changed Windows' export tables before the start. ----

    void* Original(const char* name);
    /// Windows' function as it was found at the start. usp10 and msimg32 only pass these on to gdi32, which they ask for late: by then
    /// they get the replacement, and calling them by name from it would never end.
    template <typename Function>
    Function* Real(Function*, const char* name) { return reinterpret_cast<Function*>(Original(name)); }

    namespace real
    {
#define REAL(name) struct name##Found { operator decltype(&::name)() const { static const auto found = reinterpret_cast<decltype(&::name)>(Original(#name)); return found; } }; constexpr name##Found name;
        REAL(BeginPaint) REAL(EndPaint) REAL(FillRect) REAL(FrameRect) REAL(DrawEdge) REAL(DrawTextW) REAL(DrawTextA) REAL(DrawTextExW)
        REAL(DrawTextExA) REAL(DrawStateW) REAL(DrawFrameControl) REAL(PatBlt) REAL(BitBlt) REAL(StretchBlt) REAL(Rectangle) REAL(RoundRect) REAL(LineTo) REAL(Polygon)
        REAL(FillRgn) REAL(PaintRgn) REAL(Polyline) REAL(PolylineTo) REAL(ExtTextOutW) REAL(ExtTextOutA) REAL(TextOutW) REAL(TextOutA)
        REAL(DefWindowProcW) REAL(DefWindowProcA) REAL(DefFrameProcW) REAL(DefMDIChildProcW) REAL(DrawThemeBackground) REAL(DrawThemeBackgroundEx)
        REAL(DrawThemeEdge) REAL(DrawThemeText) REAL(DrawThemeTextEx)
#undef REAL
    }

    void Page(HWND h)
    {
        wchar_t cls[32] = {};
        if (g_reach == Reach::Program && On() && GetClassNameW(h, cls, 32) && wcscmp(cls, L"Internet Explorer_Server") == 0) PageShown(h);
    }

    /// At least a header strip's size: a legend's square or a bar keeps its color.
    bool Wide(int w, int h) { return w >= 64 && h >= 12; }

    void Boxes(HWND h, bool own = false);
    /// ATL's window for a control that isn't there yet (the middle pane of Task Scheduler and Event Viewer while .NET loads): it says its
    /// background is erased, paints nothing, and Windows leaves that part white as its painting begins. From here, never by subclassing it: ATL
    /// puts its window's function in memory it frees.
    void Host(HWND h, HDC dc, const RECT& rect)
    {
        wchar_t cls[16] = {};
        if (g_reach != Reach::Program || !On() || !dc || !GetClassNameW(h, cls, 16) || CompareStringOrdinal(cls, 4, L"ATL:", 4, TRUE) != CSTR_EQUAL
            || !GetClassNameW(GetParent(h), cls, 16) || CompareStringOrdinal(cls, 8, L"AtlAxWin", 8, TRUE) != CSTR_EQUAL) return;
        const auto old = SetDCBrushColor(dc, Back);
        real::FillRect(dc, &rect, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        SetDCBrushColor(dc, old);
    }
    // A page paints its controls in the middle of its own painting: after them the page goes on.
    thread_local HWND t_paintings[8];
    thread_local int t_deep;
    void Began(HWND h)
    {
        if (t_deep == 8) { MoveMemory(t_paintings, t_paintings + 1, sizeof t_paintings - sizeof *t_paintings); t_deep--; }
        t_paintings[t_deep++] = t_painting = h;
    }
    void Ended(HWND h)
    {
        for (int i = t_deep - 1; i >= 0; i--) if (t_paintings[i] == h) { t_deep = i; break; }
        while (t_deep && !IsWindow(t_paintings[t_deep - 1])) t_deep--; // gone while it painted
        t_painting = t_deep ? t_paintings[t_deep - 1] : nullptr;
    }

    HDC WINAPI HookBeginPaint(HWND h, LPPAINTSTRUCT paint) { Boxes(h); const auto dc = real::BeginPaint(h, paint); Began(h); Host(h, dc, paint->rcPaint); Page(h); return dc; }
    BOOL WINAPI HookEndPaint(HWND h, const PAINTSTRUCT* paint) { Ended(h); return real::EndPaint(h, paint); }

    int WINAPI HookFillRect(HDC dc, const RECT* rect, HBRUSH brush)
    {
        // Slanted lines (Disk Management's selected partition): the space between them takes the DC's background color.
        if (LOGBRUSH log{}; rect && Dark(dc) && GetObjectW(brush, sizeof log, &log) && log.lbStyle == BS_HATCHED)
        {
            const auto back = SetBkColor(dc, Background(GetBkColor(dc)));
            const auto result = real::FillRect(dc, rect, brush);
            SetBkColor(dc, back);
            return result;
        }
        COLORREF color;
        if (rect && Dark(dc) && SolidBrush(dc, brush, color))
        {
            const auto to = Wide(rect->right - rect->left, rect->bottom - rect->top) ? Surface(color) : Background(color);
            if (to == color) return real::FillRect(dc, rect, brush);
            const auto old = SetDCBrushColor(dc, to);
            const auto result = real::FillRect(dc, rect, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            SetDCBrushColor(dc, old);
            return result;
        }
        return real::FillRect(dc, rect, brush);
    }

    int WINAPI HookFrameRect(HDC dc, const RECT* rect, HBRUSH brush)
    {
        COLORREF color;
        if (rect && Dark(dc) && SolidBrush(dc, brush, color) && Line(color) != color)
        {
            const auto old = SetDCBrushColor(dc, Line(color));
            const auto result = real::FrameRect(dc, rect, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            SetDCBrushColor(dc, old);
            return result;
        }
        return real::FrameRect(dc, rect, brush);
    }

    BOOL WINAPI HookDrawEdge(HDC dc, LPRECT rect, UINT edge, UINT flags)
    {
        if (!rect || !Dark(dc)) return real::DrawEdge(dc, rect, edge, flags);
        // One flat line on the asked sides instead of the light 3D ones; the rectangle comes back as DrawEdge leaves it.
        const RECT r = *rect;
        const auto old = SetDCBrushColor(dc, Lines);
        const auto brush = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
        const int width = ((edge & BDR_OUTER) ? 1 : 0) + ((edge & BDR_INNER) ? 1 : 0);
        auto side = [&](UINT flag, RECT part, int dx, int dy)
        {
            if (!(flags & flag) || (flags & BF_DIAGONAL)) return;
            real::FillRect(dc, &part, brush);
            if (width < 2) return;
            OffsetRect(&part, dx, dy); // the edge's second line, painted light before dark mode came
            SetDCBrushColor(dc, Back);
            real::FillRect(dc, &part, brush);
            SetDCBrushColor(dc, Lines);
        };
        side(BF_LEFT, { r.left, r.top, r.left + 1, r.bottom }, 1, 0);
        side(BF_TOP, { r.left, r.top, r.right, r.top + 1 }, 0, 1);
        side(BF_RIGHT, { r.right - 1, r.top, r.right, r.bottom }, -1, 0);
        side(BF_BOTTOM, { r.left, r.bottom - 1, r.right, r.bottom }, 0, -1);
        if (width == 2 && (flags & BF_RECT) == BF_RECT && !(flags & BF_DIAGONAL)) real::FrameRect(dc, &r, brush); // the corners the second lines crossed
        RECT inner{ r.left + (flags & BF_LEFT ? width : 0), r.top + (flags & BF_TOP ? width : 0), r.right - (flags & BF_RIGHT ? width : 0), r.bottom - (flags & BF_BOTTOM ? width : 0) };
        if (flags & BF_MIDDLE) { SetDCBrushColor(dc, Back); real::FillRect(dc, &inner, brush); }
        if (flags & BF_ADJUST) *rect = inner;
        SetDCBrushColor(dc, old);
        return TRUE;
    }

    BOOL WINAPI HookPatBlt(HDC dc, int x, int y, int w, int h, DWORD rop) { Tools tools(rop == PATCOPY ? dc : nullptr, true, false); return real::PatBlt(dc, x, y, w, h, rop); }
    BOOL WINAPI HookRectangle(HDC dc, int l, int t, int r, int b) { Tools tools(dc, true, true); return real::Rectangle(dc, l, t, r, b); }
    BOOL WINAPI HookRoundRect(HDC dc, int l, int t, int r, int b, int w, int h) { Tools tools(dc, true, true); return real::RoundRect(dc, l, t, r, b, w, h); }
    BOOL WINAPI HookLineTo(HDC dc, int x, int y) { Tools tools(dc, false, true); return real::LineTo(dc, x, y); }
    BOOL WINAPI HookPolygon(HDC dc, const POINT* points, int count) { Tools tools(dc, true, true); return real::Polygon(dc, points, count); }
    BOOL WINAPI HookPolyline(HDC dc, const POINT* points, int count) { Tools tools(dc, false, true); return real::Polyline(dc, points, count); }
    BOOL WINAPI HookPolylineTo(HDC dc, const POINT* points, DWORD count) { Tools tools(dc, false, true); return real::PolylineTo(dc, points, count); }

    BOOL WINAPI HookFillRgn(HDC dc, HRGN region, HBRUSH brush)
    {
        COLORREF color;
        if (!Dark(dc) || !SolidBrush(dc, brush, color) || Background(color) == color) return real::FillRgn(dc, region, brush);
        const auto old = SetDCBrushColor(dc, Background(color));
        const auto result = real::FillRgn(dc, region, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        SetDCBrushColor(dc, old);
        return result;
    }
    BOOL WINAPI HookPaintRgn(HDC dc, HRGN region) { Tools tools(dc, true, false); return real::PaintRgn(dc, region); }

    BOOL WINAPI HookGradientFill(HDC dc, PTRIVERTEX vertices, ULONG count, PVOID mesh, ULONG meshes, ULONG mode)
    {
        if (!vertices || count > 64 || !Dark(dc)) return Real(&GradientFill, "GdiGradientFill")(dc, vertices, count, mesh, meshes, mode);
        TRIVERTEX copy[64];
        for (ULONG i = 0; i < count; i++)
        {
            copy[i] = vertices[i];
            const auto to = Surface(RGB(copy[i].Red >> 8, copy[i].Green >> 8, copy[i].Blue >> 8));
            copy[i].Red = static_cast<COLOR16>(GetRValue(to) << 8);
            copy[i].Green = static_cast<COLOR16>(GetGValue(to) << 8);
            copy[i].Blue = static_cast<COLOR16>(GetBValue(to) << 8);
        }
        return Real(&GradientFill, "GdiGradientFill")(dc, copy, count, mesh, meshes, mode);
    }

    BOOL WINAPI HookExtTextOutW(HDC dc, int x, int y, UINT o, const RECT* r, LPCWSTR s, UINT n, const INT* d) { Colors colors(dc, r && n == 0 && (o & ETO_OPAQUE) && (r->right - r->left <= 2 || r->bottom - r->top <= 2)); return real::ExtTextOutW(dc, x, y, o, r, s, n, d); }
    BOOL WINAPI HookExtTextOutA(HDC dc, int x, int y, UINT o, const RECT* r, LPCSTR s, UINT n, const INT* d) { Colors colors(dc); return real::ExtTextOutA(dc, x, y, o, r, s, n, d); }
    BOOL WINAPI HookTextOutW(HDC dc, int x, int y, LPCWSTR s, int n) { Colors colors(dc); return real::TextOutW(dc, x, y, s, n); }
    BOOL WINAPI HookTextOutA(HDC dc, int x, int y, LPCSTR s, int n) { Colors colors(dc); return real::TextOutA(dc, x, y, s, n); }
    int WINAPI HookDrawTextW(HDC dc, LPCWSTR s, int n, LPRECT r, UINT f) { Colors colors(f & DT_CALCRECT ? nullptr : dc); return real::DrawTextW(dc, s, n, r, f); }
    int WINAPI HookDrawTextA(HDC dc, LPCSTR s, int n, LPRECT r, UINT f) { Colors colors(f & DT_CALCRECT ? nullptr : dc); return real::DrawTextA(dc, s, n, r, f); }
    int WINAPI HookDrawTextExW(HDC dc, LPWSTR s, int n, LPRECT r, UINT f, LPDRAWTEXTPARAMS p) { Colors colors(f & DT_CALCRECT ? nullptr : dc); return real::DrawTextExW(dc, s, n, r, f, p); }
    int WINAPI HookDrawTextExA(HDC dc, LPSTR s, int n, LPRECT r, UINT f, LPDRAWTEXTPARAMS p) { Colors colors(f & DT_CALCRECT ? nullptr : dc); return real::DrawTextExA(dc, s, n, r, f, p); }
    HRESULT WINAPI HookScriptTextOut(const HDC dc, SCRIPT_CACHE* c, int x, int y, UINT o, const RECT* r, const SCRIPT_ANALYSIS* a, const WCHAR* q, int z, const WORD* g, int n, const int* v, const int* j, const GOFFSET* f)
    {
        Colors colors(dc);
        return Real(&ScriptTextOut, "ScriptTextOut")(dc, c, x, y, o, r, a, q, z, g, n, v, j, f);
    }
    // An edit control's line: analysed for a DC, then drawn without naming it again.
    thread_local SCRIPT_STRING_ANALYSIS t_line;
    thread_local HDC t_lineDc;
    HRESULT WINAPI HookScriptStringAnalyse(HDC dc, const void* text, int length, int glyphs, int charset, DWORD flags, int width, SCRIPT_CONTROL* control, SCRIPT_STATE* state, const int* dx, SCRIPT_TABDEF* tabs, const BYTE* classes, SCRIPT_STRING_ANALYSIS* line)
    {
        const auto result = Real(&ScriptStringAnalyse, "ScriptStringAnalyse")(dc, text, length, glyphs, charset, flags, width, control, state, dx, tabs, classes, line);
        if (SUCCEEDED(result) && line) { t_line = *line; t_lineDc = dc; }
        return result;
    }
    HRESULT WINAPI HookScriptStringOut(SCRIPT_STRING_ANALYSIS line, int x, int y, UINT options, const RECT* rect, int from, int to, BOOL disabled)
    {
        Colors colors(line && line == t_line ? t_lineDc : nullptr);
        return Real(&ScriptStringOut, "ScriptStringOut")(line, x, y, options, rect, from, to, disabled);
    }

    /// A window that leaves its background to Windows: its class's brush, dark.
    bool Erased(HWND h, UINT message, WPARAM w)
    {
        COLORREF color;
        RECT rect;
        const auto dc = reinterpret_cast<HDC>(w);
        if (message != WM_ERASEBKGND || !On() || (g_reach != Reach::Program && !Marked(h))) return false;
        const auto brush = reinterpret_cast<HBRUSH>(GetClassLongPtrW(h, GCLP_HBRBACKGROUND));
        if (!brush || !Dark(dc) || !SolidBrush(dc, brush, color) || Background(color) == color || !GetClientRect(h, &rect)) return false;
        const auto old = SetDCBrushColor(dc, Background(color));
        real::FillRect(dc, &rect, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        SetDCBrushColor(dc, old);
        return true;
    }
    /// Whatever Windows does with the message, then its border over.
    template <typename Call>
    LRESULT Default(HWND h, UINT m, WPARAM w, Call call)
    {
        if (Erased(h, m, w)) return 1;
        const auto result = call();
        if (m == WM_NCPAINT && On() && (g_reach == Reach::Program || Marked(h))) Edge(h);
        return result;
    }
    LRESULT WINAPI HookDefWindowProcW(HWND h, UINT m, WPARAM w, LPARAM l) { return Default(h, m, w, [&] { return real::DefWindowProcW(h, m, w, l); }); }
    LRESULT WINAPI HookDefWindowProcA(HWND h, UINT m, WPARAM w, LPARAM l) { return Default(h, m, w, [&] { return real::DefWindowProcA(h, m, w, l); }); }
    LRESULT WINAPI HookDefFrameProcW(HWND h, HWND c, UINT m, WPARAM w, LPARAM l) { return Default(h, m, w, [&] { return real::DefFrameProcW(h, c, m, w, l); }); }
    LRESULT WINAPI HookDefMDIChildProcW(HWND h, UINT m, WPARAM w, LPARAM l)
    {
        // A maximized child's title bar is outside the frame, but for a thin light line Windows leaves when it's activated: -1, not painted.
        if (m == WM_NCACTIVATE && On() && IsZoomed(h)) l = -1;
        return Default(h, m, w, [&] { return real::DefMDIChildProcW(h, m, w, l); });
    }

    BOOL WINAPI HookDrawStateW(HDC dc, HBRUSH b, DRAWSTATEPROC p, LPARAM l, WPARAM w, int x, int y, int cx, int cy, UINT f)
    {
        // Disabled text is drawn by Windows embossed in white over gray: here plain, dim.
        if ((f & DSS_DISABLED) && ((f & 0xF) == DST_TEXT || (f & 0xF) == DST_PREFIXTEXT) && l && Dark(dc))
        {
            const auto text = SetTextColor(dc, Dim);
            const auto mode = SetBkMode(dc, TRANSPARENT);
            RECT rect{ x, y, x + (cx ? cx : 4096), y + (cy ? cy : 4096) };
            real::DrawTextW(dc, reinterpret_cast<LPCWSTR>(l), w ? static_cast<int>(w) : -1, &rect, DT_SINGLELINE | ((f & 0xF) == DST_TEXT ? DT_NOPREFIX : 0));
            SetBkMode(dc, mode);
            SetTextColor(dc, text);
            return TRUE;
        }
        // A disabled check box's text on two lines: drawn by the control's own function, twice, the first in white.
        if ((f & DSS_DISABLED) && (f & 0xF) == DST_COMPLEX && p && Dark(dc))
        {
            const auto saved = SaveDC(dc); // whatever the function leaves chosen stays out of the program's DC, as with Windows' own
            SetTextColor(dc, Dim);
            SetBkMode(dc, TRANSPARENT);
            OffsetViewportOrgEx(dc, x, y, nullptr);
            const auto result = p(dc, l, w, cx, cy);
            if (saved) RestoreDC(dc, saved);
            return result;
        }
        Colors colors(dc);
        return real::DrawStateW(dc, b, p, l, w, x, y, cx, cy, f);
    }

    // ---- theme parts ----

    /// Runs a drawing over a copy of what is there and turns around the lightness of what it drew when it came out light (or, for
    /// a small part such as an arrow, dark). A part that Windows already draws dark is left as it is, but for its outline (a button, a
    /// field), no brighter than outline. 0: no outline; negative: all of it is a line.
    template <typename Draw>
    HRESULT Recolor(HDC dc, const RECT& area, Draw draw, bool opaque = false, int outline = 0)
    {
        RECT box = area, clip;
        if (GetClipBox(dc, &clip) != ERROR && !IntersectRect(&box, &area, &clip)) return S_OK;
        const int w = box.right - box.left, h = box.bottom - box.top;
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return draw(dc);
        BITMAPINFO info{ { sizeof(BITMAPINFOHEADER), w, -h, 1, 32, BI_RGB } };
        void* bits = nullptr;
        const auto memory = CreateCompatibleDC(dc);
        const auto bitmap = memory ? CreateDIBSection(memory, &info, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
        const auto before = bitmap ? static_cast<DWORD*>(HeapAlloc(GetProcessHeap(), 0, static_cast<SIZE_T>(w) * h * 4)) : nullptr;
        if (!before)
        {
            if (bitmap) DeleteObject(bitmap);
            if (memory) DeleteDC(memory);
            return draw(dc);
        }
        const auto old = SelectObject(memory, bitmap);
        // Reading a window's pixels back waits for the desktop's composition, for every part of every control: there the part is drawn
        // over KOS's background instead, and only the pixels it touched are put on the window.
        // So is one of Control Panel's pages: what it draws on is white already, and white over it would be no change.
        const bool window = GetObjectType(dc) == OBJ_DC || InPage();
        if (!window) real::BitBlt(memory, 0, 0, w, h, dc, box.left, box.top, SRCCOPY);
        GdiFlush();
        if (window) for (SIZE_T i = 0; i < static_cast<SIZE_T>(w) * h; i++) static_cast<DWORD*>(bits)[i] = opaque ? 0x00010203 : Back; // Back is a gray: the same in either order; opaque: a color no pixel has, so all of them count
        const auto pixels = static_cast<DWORD*>(bits);
        const SIZE_T count = static_cast<SIZE_T>(w) * h;
        for (SIZE_T i = 0; i < count; i++) before[i] = pixels[i] & 0xFFFFFF;
        SetViewportOrgEx(memory, -box.left, -box.top, nullptr);
        const auto result = draw(memory);
        SetViewportOrgEx(memory, 0, 0, nullptr);
        GdiFlush();
        SIZE_T changed = 0, bright = 0;
        for (SIZE_T i = 0; i < count; i++)
            if (const auto p = pixels[i] & 0xFFFFFF; p == before[i]) before[i] = 0;
            else { before[i] = 1; changed++; bright += Bright(RGB(p >> 16 & 255, p >> 8 & 255, p & 255)); }
        if (changed)
        {
            const bool light = bright / changed >= 110, whole = changed * 2 > count;
            if (light && changed * 8 < count && w > 40 && h > 24) // only a frame (a group box), light
            {
                for (SIZE_T i = 0; i < count; i++)
                    if (before[i]) pixels[i] = Lines; // a gray: the same in either order
            }
            else if (light == whole)
                for (SIZE_T i = 0; i < count; i++)
                    if (before[i])
                    {
                        const auto p = reinterpret_cast<BYTE*>(pixels + i); // B, G, R, A
                        const auto color = RGB(p[2], p[1], p[0]);
                        if (Spread(color) <= 80) Invert(p[2], p[1], p[0]); // a strong color (a progress bar) stays
                    }
            if (outline)
            {
                // The brightest gray comes down to the outline's and the ones between it and the inside by as much, so round corners stay smooth.
                // A part that is all line has no inside: each of its grays comes down.
                const auto gray = [&](SIZE_T i) { const auto p = pixels[i]; const auto color = RGB(p >> 16 & 255, p >> 8 & 255, p & 255); return before[i] && Spread(color) <= 24 ? Bright(color) : 0; };
                const int most = std::abs(outline), inside = outline < 0 ? 0 : (std::min)((std::max)(gray(static_cast<SIZE_T>(h / 2) * w + w / 2), static_cast<int>(GetRValue(Back))), most);
                int peak = 0;
                for (SIZE_T i = 0; i < count; i++) peak = (std::max)(peak, gray(i));
                if (peak > most)
                    for (SIZE_T i = 0; i < count; i++)
                        if (const int now = gray(i); now > (outline < 0 ? most : inside))
                        {
                            const int to = outline < 0 ? most : inside + (now - inside) * (most - inside) / (peak - inside);
                            pixels[i] = RGB(to, to, to);
                        }
            }
            if (window)
            {
                for (SIZE_T i = 0; i < count; i++) pixels[i] = before[i] ? pixels[i] | 0xFF000000 : 0;
                GdiAlphaBlend(dc, box.left, box.top, w, h, memory, 0, 0, w, h, { AC_SRC_OVER, 0, 255, AC_SRC_ALPHA });
            }
            else real::BitBlt(dc, box.left, box.top, w, h, memory, 0, 0, SRCCOPY);
        }
        HeapFree(GetProcessHeap(), 0, before);
        SelectObject(memory, old);
        DeleteObject(bitmap);
        DeleteDC(memory);
        return result;
    }

    template <typename Draw>
    HRESULT Themed(HDC dc, const RECT* rect, const RECT* clip, Draw draw, bool opaque = false, int outline = 0)
    {
        RECT area;
        if (!rect || !Dark(dc) || (GetLayout(dc) & LAYOUT_RTL)) return draw(dc);
        if (!clip || !IntersectRect(&area, rect, clip)) area = *rect;
        t_theme++;
        const auto result = Recolor(dc, area, draw, opaque, outline);
        t_theme--;
        return result;
    }

    /// Whether the control being drawn is of this class.
    bool In(HDC dc, const wchar_t* name)
    {
        wchar_t cls[24] = {};
        const auto h = t_painting ? t_painting : WindowFromDC(dc);
        return h && GetClassNameW(h, cls, 24) && CompareStringOrdinal(cls, -1, name, -1, TRUE) == CSTR_EQUAL;
    }

    /// A progress bar's moving parts are drawn see-through over one another in strong colors: Windows' own. Its trough isn't.
    bool Moving(HDC dc, int part) { return part != PP_BAR && part != PP_TRANSPARENTBAR && In(dc, L"msctls_progress32"); }

    /// A list's or a tree's pictures as Windows made them (premultiplied ARGB, one after the other), kept with the window.
    struct Kept { LRESULT images; int count, w, h; DWORD changed; DWORD pixels[1]; }; // changed: a bit for each one that isn't Windows' now
    constexpr const wchar_t* StateBoxes = L"KosShell.Boxes", * OwnBoxes = L"KosShell.OwnBoxes";

    /// What one of those pictures is, by its pixels over KOS's background: an empty check box (Dark: dark already, made while dark mode was
    /// drawing), a full one, one for a part, or none.
    enum class Kind { Other, Empty, Dark, Full, Part };
    Kind Seen(const DWORD* pixels, int w, int h, bool own, RECT& box)
    {
        int changed = 0, bright = 0, white = 0, strong = 0;
        RECT mark{};
        box = {};
        for (int k = 0; k < w * h; k++)
            if (const auto p = pixels[k] & 0xFFFFFF; p != Back)
            {
                const RECT at{ k % w, k / w, k % w + 1, k / w + 1 };
                const auto color = RGB(p >> 16 & 255, p >> 8 & 255, p & 255);
                UnionRect(&box, &box, &at);
                changed++;
                bright += Bright(color);
                strong += Spread(color) > 80;
                white += (p & 0xF0F0F0) == 0xF0F0F0;
                if (Bright(color) >= 150) UnionRect(&mark, &mark, &at); // a check's edges are smooth: few of its pixels are white
            }
        if (!changed) return Kind::Other;
        const bool square = std::abs((box.right - box.left) - (box.bottom - box.top)) <= 1;
        if (bright / changed >= 110) return own && (white * 10 < changed * 6 || !square) ? Kind::Other : Kind::Empty; // an icon, a white page
        if (!square) return Kind::Other;
        if (strong * 2 < changed)
        {
            if (own) return Kind::Other;
            for (int y = box.top + 3; y < box.bottom - 3; y++) // empty only when nothing at all is inside it
                for (int x = box.left + 3; x < box.right - 3; x++)
                    if (const auto p = pixels[y * w + x]; Bright(RGB(p >> 16 & 255, p >> 8 & 255, p & 255)) >= 70) return Kind::Other;
            return Kind::Dark;
        }
        return mark.bottom - mark.top <= (std::max)(2, h * 3 / 16) ? Kind::Part : Kind::Full;
    }

    /// Those pictures in the style of now, or as Windows made them while dark mode is off.
    void Draw(HWND h, Kept& kept, bool own)
    {
        const auto put = reinterpret_cast<BOOL(WINAPI*)(LRESULT, int, HBITMAP, HBITMAP)>(GetProcAddress(reinterpret_cast<HMODULE>(GetClassLongPtrW(h, GCLP_HMODULE)), "ImageList_Replace"));
        const int w = kept.w, size = w * kept.h;
        BITMAPINFO info{ { sizeof(BITMAPINFOHEADER), w, -kept.h, 1, 32, BI_RGB } };
        DWORD* pixels = nullptr;
        const auto bitmap = put && size ? CreateDIBSection(nullptr, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0) : nullptr;
        if (!bitmap) return;
        Kind kinds[16];
        RECT boxes[16];
        const auto over = [&](int i)
        {
            for (int k = 0; k < size; k++)
            {
                const auto p = kept.pixels[i * size + k];
                const auto part = [&](int shift) { return ((p >> shift & 255) + 32 * (255 - (p >> 24)) / 255) << shift; }; // 32: KOS's background
                pixels[k] = part(16) | part(8) | part(0);
            }
        };
        bool empty = false;
        for (int i = 0; i < kept.count; i++) { over(i); kinds[i] = Seen(pixels, w, kept.h, own, boxes[i]); empty |= kinds[i] == Kind::Empty; }
        t_theme++;
        for (int i = 0; i < kept.count; i++)
        {
            const bool modern = Modern() && kinds[i] != Kind::Other && (empty || !own), changes = On() && (modern || kinds[i] == Kind::Empty);
            if (!changes && !(kept.changed & 1u << i)) continue;
            if (!changes) CopyMemory(pixels, kept.pixels + i * size, static_cast<SIZE_T>(size) * 4);
            else if (modern)
            {
                DWORD drawn[64 * 64];
                const auto& box = boxes[i];
                const int bw = box.right - box.left, bh = box.bottom - box.top;
                ZeroMemory(drawn, static_cast<SIZE_T>(bw) * bh * 4);
                modern::Check({ drawn, bw, bh }, kinds[i] == Kind::Empty || kinds[i] == Kind::Dark ? modern::Mark::Empty : kinds[i] == Kind::Part ? modern::Mark::Part : modern::Mark::Full, {}, false, g_accent);
                ZeroMemory(pixels, static_cast<SIZE_T>(size) * 4);
                for (int y = 0; y < bh; y++)
                    for (int x = 0; x < bw; x++)
                        if (const auto p = drawn[y * bw + x])
                        {
                            const auto part = [&](int shift) { return ((p >> shift & 255) + 32 * (255 - (p >> 24)) / 255) << shift; };
                            pixels[(box.top + y) * w + box.left + x] = 0xFF000000 | part(16) | part(8) | part(0);
                        }
            }
            else
            {
                over(i);
                for (int k = 0; k < size; k++)
                {
                    const auto p = reinterpret_cast<BYTE*>(pixels + k); // B, G, R, A
                    if ((pixels[k] & 0xFFFFFF) == Back) { pixels[k] = 0; continue; }
                    if (Spread(RGB(p[2], p[1], p[0])) <= 80) Invert(p[2], p[1], p[0]);
                    p[3] = 255;
                }
            }
            put(kept.images, i, bitmap, nullptr);
            kept.changed = changes ? kept.changed | 1u << i : kept.changed & ~(1u << i);
        }
        t_theme--;
        DeleteObject(bitmap);
    }

    /// The pictures a list or a tree has now. 0: none, or another control.
    LRESULT Images(HWND h, bool own)
    {
        wchar_t cls[32] = {};
        if (!GetClassNameW(h, cls, 32)) return 0;
        if (wcscmp(cls, WC_LISTVIEWW) == 0) return own ? 0 : SendMessageW(h, LVM_GETIMAGELIST, LVSIL_STATE, 0);
        return wcscmp(cls, WC_TREEVIEWW) == 0 ? SendMessageW(h, TVM_GETIMAGELIST, own ? TVSIL_NORMAL : TVSIL_STATE, 0) : 0;
    }

    /// A list's or a tree's check boxes are pictures Windows made once, light: changed in place, each set once.
    /// shortcut: high contrast turned on with the window open leaves them dark until it's opened again; pictures two windows share are
    /// turned twice, their outline dark again. Keep the lists done per process when either is seen.
    void Boxes(HWND h, bool own)
    {
        const auto Done = own ? OwnBoxes : StateBoxes;
        wchar_t cls[32] = {};
        if (!On() || g_reach != Reach::Program || !GetClassNameW(h, cls, 32)) return;
        const bool list = wcscmp(cls, WC_LISTVIEWW) == 0;
        if (!list && wcscmp(cls, WC_TREEVIEWW) != 0) return;
        if (!list && !own) Boxes(h, true); // Performance Options keeps its boxes with the tree's icons
        const auto images = Images(h, own);
        const auto before = static_cast<Kept*>(GetPropW(h, Done));
        if (!images || (before && before->images == images)) return;
        // The functions of the comctl32 that made the control: a process can have two, and their picture lists differ.
        const auto module = reinterpret_cast<HMODULE>(GetClassLongPtrW(h, GCLP_HMODULE));
        const auto counted = reinterpret_cast<int(WINAPI*)(LRESULT)>(GetProcAddress(module, "ImageList_GetImageCount"));
        const auto sized = reinterpret_cast<BOOL(WINAPI*)(LRESULT, int*, int*)>(GetProcAddress(module, "ImageList_GetIconSize"));
        const auto drawn = reinterpret_cast<BOOL(WINAPI*)(LRESULT, int, HDC, int, int, UINT)>(GetProcAddress(module, "ImageList_Draw"));
        int w = 0, height = 0;
        if (!counted || !sized || !drawn || !sized(images, &w, &height) || w < 8 || height < 8 || w > 64 || height > 64) return;
        int count = counted(images);
        if (own && count > 16) count = 0; // icons, the shell's own set among them
        count = (std::clamp)(count, 0, 16);
        const int size = w * height;
        const auto kept = static_cast<Kept*>(HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(Kept) + static_cast<SIZE_T>(count) * size * 4));
        if (!kept) return;
        kept->images = images;
        kept->w = w;
        kept->h = height;
        // Each drawn over black and over white: the two say how much of a pixel is the picture's.
        BITMAPINFO info{ { sizeof(BITMAPINFOHEADER), w * 2, -height, 1, 32, BI_RGB } };
        DWORD* pixels = nullptr;
        const auto memory = count ? CreateCompatibleDC(nullptr) : nullptr;
        if (const auto bitmap = memory ? CreateDIBSection(memory, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0) : nullptr)
        {
            t_theme++;
            const auto old = SelectObject(memory, bitmap);
            for (; kept->count < count; kept->count++)
            {
                for (int k = 0; k < size * 2; k++) pixels[k] = k % (w * 2) < w ? 0 : 0xFFFFFF;
                drawn(images, kept->count, memory, 0, 0, 1); // ILD_TRANSPARENT
                drawn(images, kept->count, memory, w, 0, 1);
                GdiFlush();
                for (int k = 0; k < size; k++)
                {
                    const auto black = pixels[k / w * w * 2 + k % w] & 0xFFFFFF, white = pixels[k / w * w * 2 + k % w + w] & 0xFFFFFF;
                    const int share = 255 - (std::clamp)(static_cast<int>(white >> 8 & 255) - static_cast<int>(black >> 8 & 255), 0, 255);
                    kept->pixels[kept->count * size + k] = share ? static_cast<DWORD>(share) << 24 | black : 0;
                }
            }
            SelectObject(memory, old);
            DeleteObject(bitmap);
            t_theme--;
        }
        if (memory) DeleteDC(memory);
        if (!SetPropW(h, Done, kept)) { HeapFree(GetProcessHeap(), 0, kept); return; }
        if (before) HeapFree(GetProcessHeap(), 0, before);
        Draw(h, *kept, own);
    }

    /// How bright the outline of a push button or a combo box may be: Windows' dark theme draws it nearly white. The default button and
    /// the field with the focus stay the brightest. 0: another part, as it is.
    int Outline(HDC dc, int part, int state)
    {
        if (part == BP_PUSHBUTTON && In(dc, WC_BUTTONW)) return state == PBS_DEFAULTED || state == PBS_DEFAULTED_ANIMATING ? 150 : state == PBS_HOT ? 120 : GetRValue(Lines);
        if (part == TP_SEPARATOR && In(dc, TOOLBARCLASSNAMEW)) return -GetRValue(Lines); // all of it is a line
        if ((part == CP_BORDER || part == CP_READONLY) && In(dc, WC_COMBOBOXW)) return part == CP_BORDER && state == CBB_FOCUSED ? 150 : state == CBXS_HOT ? 120 : GetRValue(Lines);
        return 0;
    }

    /// The management console's divider (Disk Management), kept as a long thin picture. Every other picture is copied as it is.
    bool Divider(HDC dc, int w, int h, DWORD rop)
    {
        static const bool console = []
        {
            wchar_t path[MAX_PATH] = {};
            const auto file = GetModuleFileNameW(nullptr, path, MAX_PATH) ? wcsrchr(path, L'\\') : nullptr;
            return file && _wcsicmp(file + 1, L"mmc.exe") == 0;
        }();
        wchar_t cls[16] = {};
        return console && rop == SRCCOPY && w >= 200 && h >= 3 && h <= 12 && GetObjectType(dc) == OBJ_DC && GetClassNameW(WindowFromDC(dc), cls, 16) && wcscmp(cls, L"AfxWnd42u") == 0;
    }
    /// A small picture kept on a white ground (a task's clock, the font's mark in Character Map): the white that reaches its edge gives
    /// way to what is already painted there. White inside the picture stays, and so does a picture without that ground.
    /// Only while a control paints: a picture being prepared for later is copied as it is. A window's pixels aren't read back (it waits for
    /// the desktop's composition): there the ground becomes KOS's background.
    bool Grounded(HDC dc, int x, int y, int w, int h, HDC from, int fromX, int fromY, DWORD rop)
    {
        if (rop != SRCCOPY || w < 8 || h < 8 || w > 24 || h > 24 || !t_painting || !Dark(dc) || GetObjectType(from) != OBJ_MEMDC) return false;
        if (BITMAP source{}; !GetObjectW(GetCurrentObject(from, OBJ_BITMAP), sizeof source, &source) || source.bmBitsPixel == 1) return false; // a mask: colored by the DC it goes to
        BITMAPINFO info{ { sizeof(BITMAPINFOHEADER), w, -h * 2, 1, 32, BI_RGB } };
        DWORD* pixels = nullptr; // the picture, then what is there
        const auto memory = CreateCompatibleDC(dc);
        const auto bitmap = memory ? CreateDIBSection(memory, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0) : nullptr;
        bool done = false;
        if (bitmap)
        {
            const auto old = SelectObject(memory, bitmap);
            real::BitBlt(memory, 0, 0, w, h, from, fromX, fromY, SRCCOPY);
            if (GetObjectType(dc) == OBJ_MEMDC) real::BitBlt(memory, 0, h, w, h, dc, x, y, SRCCOPY);
            else for (int i = w * h; i < w * h * 2; i++) pixels[i] = Back;
            GdiFlush();
            // Modern style: a picture kept on the color of a chosen row (the font's mark in Character Map) goes gray with the row.
            if (const DWORD chosen = GetRValue(Chosen) << 16 | GetGValue(Chosen) << 8 | GetBValue(Chosen); Modern() && (pixels[0] & 0xFFFFFF) == chosen && (pixels[w * h - 1] & 0xFFFFFF) == chosen)
            {
                for (int i = 0; i < w * h; i++) if ((pixels[i] & 0xFFFFFF) == chosen) pixels[i] = Hot; // a gray: the same in either order
                done = real::BitBlt(dc, x, y, w, h, memory, 0, 0, SRCCOPY) != FALSE;
            }
            else if (bool ground[24 * 24]; Ground(pixels, w, h, ground))
            {
                for (int i = 0; i < w * h; i++)
                    if (ground[i])
                    {
                        const auto p = pixels[w * h + i];
                        pixels[i] = Bright(RGB(p >> 16 & 255, p >> 8 & 255, p & 255)) < 190 ? p : Back;
                    }
                done = real::BitBlt(dc, x, y, w, h, memory, 0, 0, SRCCOPY) != FALSE;
            }
            SelectObject(memory, old);
            DeleteObject(bitmap);
        }
        if (memory) DeleteDC(memory);
        return done;
    }

    BOOL WINAPI HookBitBlt(HDC dc, int x, int y, int w, int h, HDC from, int fromX, int fromY, DWORD rop)
    {
        if (Grounded(dc, x, y, w, h, from, fromX, fromY, rop)) return TRUE;
        if (!Divider(dc, w, h, rop)) return real::BitBlt(dc, x, y, w, h, from, fromX, fromY, rop);
        const RECT rect{ x, y, x + w, y + h };
        return Themed(dc, &rect, nullptr, [&](HDC to) { return real::BitBlt(to, x, y, w, h, from, fromX, fromY, rop) ? S_OK : E_FAIL; }, true) == S_OK;
    }

    /// Whether the button being painted is the one Enter presses: its state says only hot or pressed while it is.
    bool DefaultButton(HDC dc, int state)
    {
        const auto type = GetWindowLongW(t_painting ? t_painting : WindowFromDC(dc), GWL_STYLE) & BS_TYPEMASK;
        return state == PBS_DEFAULTED || state == PBS_DEFAULTED_ANIMATING || type == BS_DEFPUSHBUTTON;
    }

    /// Modern style: the part drawn here instead of by Windows. False: one of those it leaves as in Classic.
    bool Drawn(HDC dc, int part, int state, const RECT* rect)
    {
        if (!Modern() || !rect || !Dark(dc)) return false;
        const double scale = Scale(dc);
        const auto chevron = [&](bool enabled)
        {
            Put(dc, *rect, [&](modern::Picture to)
            {
                const double x = to.w / 2.0, y = to.h / 2.0, a = 4 * scale;
                const double points[][2] = { { x - a, y - a / 2 }, { x, y + a / 2 }, { x + a, y - a / 2 } };
                modern::Stroke(to, points, 3, 1.3 * scale, enabled ? Text : modern::Off);
            });
        };
        if (part == BP_PUSHBUTTON && In(dc, WC_BUTTONW))
        {
            Put(dc, *rect, [&](modern::Picture to) { modern::Push(to, { state != PBS_DISABLED, state == PBS_HOT, state == PBS_PRESSED }, DefaultButton(dc, state), g_accent, scale); });
            return true;
        }
        if (In(dc, WC_COMBOBOXW))
        {
            if (part == CP_BORDER) Put(dc, *rect, [&](modern::Picture to) { modern::Entry(to, state == CBB_FOCUSED, state != CBB_DISABLED, g_accent, scale); });
            else if (part == CP_READONLY) Put(dc, *rect, [&](modern::Picture to) { modern::Push(to, { state != CBRO_DISABLED, state == CBRO_HOT, state == CBRO_PRESSED }, false, g_accent, scale); });
            else if (part == CP_DROPDOWNBUTTON || part == CP_DROPDOWNBUTTONRIGHT || part == CP_DROPDOWNBUTTONLEFT) chevron(state != CBXSR_DISABLED);
            else return false;
            return true;
        }
        if (part >= TKP_TRACK && part <= TKP_THUMBRIGHT && In(dc, TRACKBAR_CLASSW))
        {
            const auto slider = t_painting ? t_painting : WindowFromDC(dc);
            const auto color = IsWindowEnabled(slider) ? g_accent.load() : modern::Off;
            if (part == TKP_TRACK || part == TKP_TRACKVERT)
            {
                RECT thumb{};
                SendMessageW(slider, TBM_GETTHUMBRECT, 0, reinterpret_cast<LPARAM>(&thumb));
                Put(dc, *rect, [&](modern::Picture to)
                {
                    const double half = (std::max)(1.5 * scale, 1.0);
                    if (part == TKP_TRACK)
                    {
                        const double y = to.h / 2.0;
                        modern::Box(to, 0, y - half, to.w, y + half, half, modern::Off, modern::Off);
                        if (const int at = (thumb.left + thumb.right) / 2 - rect->left; at > 0) modern::Box(to, 0, y - half, at, y + half, half, color, color);
                    }
                    else modern::Box(to, to.w / 2.0 - half, 0, to.w / 2.0 + half, to.h, half, modern::Off, modern::Off);
                });
            }
            else Put(dc, *rect, [&](modern::Picture to)
            {
                const double size = (std::min)(to.w, to.h), l = (to.w - size) / 2, t = (to.h - size) / 2, in = size * (state == TUS_HOT || state == TUS_PRESSED ? 0.16 : 0.22);
                modern::Box(to, l, t, l + size, t + size, size, modern::Knob, modern::Knob);
                modern::Box(to, l + in, t + in, l + size - in, t + size - in, size, color, color);
            });
            return true;
        }
        return false;
    }

    HRESULT WINAPI HookDrawThemeBackground(HTHEME theme, HDC dc, int part, int state, const RECT* rect, const RECT* clip)
    {
        if (Drawn(dc, part, state, rect)) return S_OK;
        if (Moving(dc, part)) return real::DrawThemeBackground(theme, dc, part, state, rect, clip);
        return Themed(dc, rect, clip, [&](HDC to) { return real::DrawThemeBackground(theme, to, part, state, rect, clip); }, false, Outline(dc, part, state));
    }
    HRESULT WINAPI HookDrawThemeBackgroundEx(HTHEME theme, HDC dc, int part, int state, const RECT* rect, const DTBGOPTS* options)
    {
        if (Drawn(dc, part, state, rect)) return S_OK;
        if (Moving(dc, part)) return real::DrawThemeBackgroundEx(theme, dc, part, state, rect, options);
        return Themed(dc, rect, options && (options->dwFlags & DTBG_CLIPRECT) ? &options->rcClip : nullptr, [&](HDC to) { return real::DrawThemeBackgroundEx(theme, to, part, state, rect, options); }, false, Outline(dc, part, state));
    }
    /// The strips of a page of Control Panel (the links at its left, the top of its first page) are a picture without anything on it,
    /// stretched: light all over, KOS's background instead. Any other picture is drawn as it is.
    bool Plain(HDC dc, int w, int h, HDC from, int x, int y, int fromW, int fromH, DWORD rop)
    {
        constexpr int Side = 8;
        if (rop != SRCCOPY || !InPage() || !Wide(w, h) || fromW < 1 || fromH < 1 || !Dark(dc)) return false;
        BITMAPINFO info{ { sizeof(BITMAPINFOHEADER), Side, -Side, 1, 32, BI_RGB } };
        DWORD* pixels = nullptr;
        const auto memory = CreateCompatibleDC(dc);
        const auto bitmap = memory ? CreateDIBSection(memory, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0) : nullptr;
        bool plain = bitmap != nullptr;
        if (bitmap)
        {
            const auto old = SelectObject(memory, bitmap);
            SetStretchBltMode(memory, COLORONCOLOR);
            plain = real::StretchBlt(memory, 0, 0, Side, Side, from, x, y, fromW, fromH, SRCCOPY) != FALSE;
            GdiFlush();
            for (int i = 0; i < Side * Side && plain; i++) plain = Background(RGB(pixels[i] >> 16 & 255, pixels[i] >> 8 & 255, pixels[i] & 255)) == Back;
            SelectObject(memory, old);
            DeleteObject(bitmap);
        }
        if (memory) DeleteDC(memory);
        return plain;
    }
    BOOL WINAPI HookStretchBlt(HDC dc, int x, int y, int w, int h, HDC from, int fromX, int fromY, int fromW, int fromH, DWORD rop)
    {
        if (!Plain(dc, w, h, from, fromX, fromY, fromW, fromH, rop)) return real::StretchBlt(dc, x, y, w, h, from, fromX, fromY, fromW, fromH, rop);
        const RECT rect{ x, y, x + w, y + h };
        const auto old = SetDCBrushColor(dc, Back);
        real::FillRect(dc, &rect, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        SetDCBrushColor(dc, old);
        return TRUE;
    }

    HRESULT WINAPI HookDrawThemeEdge(HTHEME theme, HDC dc, int part, int state, const RECT* rect, UINT edge, UINT flags, RECT* content)
    {
        return Themed(dc, rect, nullptr, [&](HDC to) { return real::DrawThemeEdge(theme, to, part, state, rect, edge, flags, content); });
    }

    /// Check boxes, radio buttons and scroll arrows without a theme: Windows draws them with glyphs of a font, light and dark.
    BOOL WINAPI HookDrawFrameControl(HDC dc, LPRECT rect, UINT type, UINT state)
    {
        if (const auto kind = state & 0x1F; Modern() && rect && type == DFC_BUTTON && (kind == DFCS_BUTTONCHECK || kind == DFCS_BUTTONRADIO || kind == DFCS_BUTTON3STATE) && Dark(dc))
        {
            const int size = (std::min)(rect->right - rect->left, rect->bottom - rect->top), x = (rect->left + rect->right - size) / 2, y = (rect->top + rect->bottom - size) / 2;
            const auto mark = !(state & DFCS_CHECKED) ? modern::Mark::Empty : kind == DFCS_BUTTON3STATE ? modern::Mark::Part : modern::Mark::Full;
            Put(dc, { x, y, x + size, y + size }, [&](modern::Picture to) { modern::Check(to, mark, { !(state & DFCS_INACTIVE), (state & DFCS_HOT) != 0, (state & DFCS_PUSHED) != 0 }, kind == DFCS_BUTTONRADIO, g_accent); });
            return TRUE;
        }
        return Themed(dc, rect, nullptr, [&](HDC to) { return real::DrawFrameControl(to, rect, type, state) ? S_OK : E_FAIL; }) == S_OK;
    }

    HRESULT WINAPI HookDrawThemeTextEx(HTHEME theme, HDC dc, int part, int state, LPCWSTR text, int length, DWORD flags, LPRECT rect, const DTTOPTS* options)
    {
        if ((flags & DT_CALCRECT) || !Dark(dc)) return real::DrawThemeTextEx(theme, dc, part, state, text, length, flags, rect, options);
        DTTOPTS dark{ sizeof dark };
        if (options) CopyMemory(&dark, options, (std::min)(static_cast<DWORD>(sizeof dark), options->dwSize));
        dark.dwSize = sizeof dark;
        COLORREF color = RGB(0, 0, 0);
        if (dark.dwFlags & DTT_TEXTCOLOR) color = dark.crText;
        else if (FAILED(GetThemeColor(theme, part, state, (dark.dwFlags & DTT_COLORPROP) ? dark.iColorPropId : TMT_TEXTCOLOR, &color))) color = GetTextColor(dc);
        dark.dwFlags = (dark.dwFlags & ~DTT_COLORPROP) | DTT_TEXTCOLOR;
        // Windows' dark theme writes a disabled button nearly as bright as an enabled one (25H2).
        const bool button = part == BP_PUSHBUTTON && In(dc, WC_BUTTONW);
        dark.crText = button && Modern() ? modern::PushText(state != PBS_DISABLED, DefaultButton(dc, state), g_accent) : button && state == PBS_DISABLED ? Dim : Foreground(color);
        dark.dwFlags &= ~DTT_GLOWSIZE; // a white glow, made for dark text on glass
        t_theme++; // Windows draws it black on white first, as a mask
        const auto result = real::DrawThemeTextEx(theme, dc, part, state, text, length, flags, rect, &dark);
        t_theme--;
        return result;
    }
    HRESULT WINAPI HookDrawThemeText(HTHEME theme, HDC dc, int part, int state, LPCWSTR text, int length, DWORD flags, DWORD, LPCRECT rect)
    {
        if (!rect || !Dark(dc)) return real::DrawThemeText(theme, dc, part, state, text, length, flags, 0, rect);
        RECT copy = *rect;
        return HookDrawThemeTextEx(theme, dc, part, state, text, length, flags & ~DT_CALCRECT, &copy, nullptr);
    }

    // ---- GDI+ (the snap-ins' panes, Resource Monitor): it draws by itself, so its brushes and pens get the color when they're made.
    // Loaded late or never: Windows' function is known only then (Original). Only in Windows' own programs: no DC says whose window it is. ----

    template <typename... Args>
    int Plus(const char* name, Args... args) { return reinterpret_cast<int(WINAPI*)(Args...)>(Original(name))(args...); }
    DWORD Argb(DWORD color, COLORREF(*rule)(COLORREF))
    {
        if (!On() || g_reach != Reach::Program || !(color >> 24)) return color;
        const auto to = rule(RGB(color >> 16 & 255, color >> 8 & 255, color & 255));
        return (color & 0xFF000000) | GetRValue(to) << 16 | GetGValue(to) << 8 | GetBValue(to);
    }
    COLORREF Solid(COLORREF c) { return Bright(c) >= 190 ? Background(c) : Bright(c) < 91 && Spread(c) <= 40 ? Text : c; } // text and shapes share brushes
    int WINAPI HookGdipCreateSolidFill(DWORD c, void** b) { return Plus("GdipCreateSolidFill", Argb(c, Solid), b); }
    int WINAPI HookGdipSetSolidFillColor(void* b, DWORD c) { return Plus("GdipSetSolidFillColor", b, Argb(c, Solid)); }
    int WINAPI HookGdipCreatePen1(DWORD c, float w, int u, void** p) { return Plus("GdipCreatePen1", Argb(c, Line), w, u, p); }
    int WINAPI HookGdipSetPenColor(void* p, DWORD c) { return Plus("GdipSetPenColor", p, Argb(c, Line)); }
    int WINAPI HookGdipGraphicsClear(void* g, DWORD c) { return Plus("GdipGraphicsClear", g, Argb(c, Background)); }
    int WINAPI HookGdipCreateLineBrush(const void* a, const void* z, DWORD c, DWORD d, int w, void** b) { return Plus("GdipCreateLineBrush", a, z, Argb(c, Surface), Argb(d, Surface), w, b); }
    int WINAPI HookGdipCreateLineBrushI(const void* a, const void* z, DWORD c, DWORD d, int w, void** b) { return Plus("GdipCreateLineBrushI", a, z, Argb(c, Surface), Argb(d, Surface), w, b); }
    int WINAPI HookGdipCreateLineBrushFromRect(const void* r, DWORD c, DWORD d, int m, int w, void** b) { return Plus("GdipCreateLineBrushFromRect", r, Argb(c, Surface), Argb(d, Surface), m, w, b); }
    int WINAPI HookGdipCreateLineBrushFromRectI(const void* r, DWORD c, DWORD d, int m, int w, void** b) { return Plus("GdipCreateLineBrushFromRectI", r, Argb(c, Surface), Argb(d, Surface), m, w, b); }
    int WINAPI HookGdipCreateLineBrushFromRectWithAngle(const void* r, DWORD c, DWORD d, float a, BOOL s, int w, void** b) { return Plus("GdipCreateLineBrushFromRectWithAngle", r, Argb(c, Surface), Argb(d, Surface), a, s, w, b); }
    int WINAPI HookGdipCreateLineBrushFromRectWithAngleI(const void* r, DWORD c, DWORD d, float a, BOOL s, int w, void** b) { return Plus("GdipCreateLineBrushFromRectWithAngleI", r, Argb(c, Surface), Argb(d, Surface), a, s, w, b); }
    /// A solid brush doesn't say what it is for (text, a strip) until it fills.
    template <typename Draw>
    int Filled(void* brush, float w, float h, Draw draw)
    {
        DWORD color = 0, to = 0;
        int type = -1;
        const auto kind = reinterpret_cast<int(WINAPI*)(void*, int*)>(Original("GdipGetBrushType"));
        const auto read = reinterpret_cast<int(WINAPI*)(void*, DWORD*)>(Original("GdipGetSolidFillColor"));
        if (!On() || !kind || !read || !Original("GdipDeleteBrush") || !Wide(static_cast<int>(w), static_cast<int>(h)) || kind(brush, &type) != 0 || type != 0 // BrushTypeSolidColor
            || read(brush, &color) != 0 || (to = Argb(color, Surface)) == color) return draw(brush);
        void* other = nullptr; // never the program's own brush changed: another thread may be using it
        if (Plus("GdipCreateSolidFill", to, &other) != 0 || !other) return draw(brush);
        const auto result = draw(other);
        Plus("GdipDeleteBrush", other);
        return result;
    }
    int WINAPI HookGdipFillRectangle(void* g, void* b, float x, float y, float w, float h) { return Filled(b, w, h, [&](void* with) { return Plus("GdipFillRectangle", g, with, x, y, w, h); }); }
    int WINAPI HookGdipFillRectangleI(void* g, void* b, int x, int y, int w, int h) { return Filled(b, static_cast<float>(w), static_cast<float>(h), [&](void* with) { return Plus("GdipFillRectangleI", g, with, x, y, w, h); }); }

    // ---- the table and the patching ----

    struct Hook { const wchar_t* dll; const char* name; void* to; void* from[2]; };
#define HOOK(dll, name) { L##dll, #name, reinterpret_cast<void*>(&Hook##name), {} }
    Hook g_hooks[] =
    {
        HOOK("user32.dll", BeginPaint), HOOK("user32.dll", EndPaint), HOOK("user32.dll", FillRect), HOOK("user32.dll", FrameRect),
        HOOK("user32.dll", DrawEdge), HOOK("user32.dll", DrawTextW), HOOK("user32.dll", DrawTextA), HOOK("user32.dll", DrawTextExW),
        HOOK("user32.dll", DrawTextExA), HOOK("user32.dll", DrawStateW), HOOK("user32.dll", DrawFrameControl),
        HOOK("gdi32.dll", PatBlt), HOOK("gdi32.dll", BitBlt), HOOK("gdi32.dll", StretchBlt), HOOK("gdi32.dll", Rectangle), HOOK("gdi32.dll", RoundRect), HOOK("gdi32.dll", LineTo), HOOK("gdi32.dll", Polygon), HOOK("gdi32.dll", FillRgn), HOOK("gdi32.dll", PaintRgn), HOOK("gdi32.dll", Polyline),
        HOOK("gdi32.dll", PolylineTo), HOOK("gdi32.dll", ExtTextOutW), HOOK("gdi32.dll", ExtTextOutA), HOOK("gdi32.dll", TextOutW), HOOK("gdi32.dll", TextOutA),
        HOOK("gdi32.dll", ScriptTextOut), HOOK("gdi32.dll", ScriptStringAnalyse), HOOK("gdi32.dll", ScriptStringOut),
        HOOK("user32.dll", DefWindowProcW), HOOK("user32.dll", DefWindowProcA), HOOK("user32.dll", DefFrameProcW), HOOK("user32.dll", DefMDIChildProcW),
        { L"msimg32.dll", "GradientFill", reinterpret_cast<void*>(&HookGradientFill), {} }, { L"gdi32.dll", "GdiGradientFill", reinterpret_cast<void*>(&HookGradientFill), {} },
        HOOK("uxtheme.dll", DrawThemeBackground), HOOK("uxtheme.dll", DrawThemeBackgroundEx), HOOK("uxtheme.dll", DrawThemeEdge),
        HOOK("uxtheme.dll", DrawThemeText), HOOK("uxtheme.dll", DrawThemeTextEx),
        HOOK("gdiplus.dll", GdipCreateSolidFill), HOOK("gdiplus.dll", GdipSetSolidFillColor), HOOK("gdiplus.dll", GdipCreatePen1), HOOK("gdiplus.dll", GdipSetPenColor),
        HOOK("gdiplus.dll", GdipGraphicsClear), HOOK("gdiplus.dll", GdipCreateLineBrush), HOOK("gdiplus.dll", GdipCreateLineBrushI),
        HOOK("gdiplus.dll", GdipCreateLineBrushFromRect), HOOK("gdiplus.dll", GdipCreateLineBrushFromRectI),
        HOOK("gdiplus.dll", GdipCreateLineBrushFromRectWithAngle), HOOK("gdiplus.dll", GdipCreateLineBrushFromRectWithAngleI),
        HOOK("gdiplus.dll", GdipFillRectangle), HOOK("gdiplus.dll", GdipFillRectangleI),
        { L"gdiplus.dll", "GdipGetBrushType", nullptr, {} }, { L"gdiplus.dll", "GdipGetSolidFillColor", nullptr, {} },
        { L"gdiplus.dll", "GdipDeleteBrush", nullptr, {} }, // only called
    };
#undef HOOK

    void* Replacement(void* function)
    {
        for (const auto& hook : g_hooks)
            if (hook.to && hook.from[0] && (function == hook.from[0] || function == hook.from[1])) return hook.to;
        return nullptr;
    }
    /// By name, for a function of this DLL only (another DLL may export a "Rectangle" of its own). An API set names Windows' DLLs.
    void* Replacement(const char* name, const wchar_t* dll)
    {
        for (const auto& hook : g_hooks)
            if (hook.from[0] && strcmp(hook.name, name) == 0) // found: its DLL is loaded and stays
                return CompareStringOrdinal(dll, -1, hook.dll, -1, TRUE) == CSTR_EQUAL ? hook.to : nullptr;
        return nullptr;
    }
    void* Delayed(const char* name, const char* from)
    {
        wchar_t dll[64] = {};
        if (!MultiByteToWideChar(CP_ACP, 0, from, -1, dll, 64)) return nullptr;
        const bool set = CompareStringOrdinal(dll, 11, L"api-ms-win-", 11, TRUE) == CSTR_EQUAL || CompareStringOrdinal(dll, 11, L"ext-ms-win-", 11, TRUE) == CSTR_EQUAL;
        for (const auto& hook : g_hooks)
            if (hook.from[0] && wcscmp(hook.dll, L"gdiplus.dll") != 0 && strcmp(hook.name, name) == 0) // a program can have two copies of GDI+: by address only
                return set || CompareStringOrdinal(dll, -1, hook.dll, -1, TRUE) == CSTR_EQUAL ? hook.to : nullptr;
        return nullptr;
    }
    void* Original(const char* name)
    {
        for (const auto& hook : g_hooks)
            if (strcmp(hook.name, name) == 0) return hook.from[0];
        return nullptr;
    }

    /// The page's protection is put back: Internet Properties' own delay loading ends the program when it finds its table left writable.
    /// A page the loader has just made writable is written and left to it. shortcut: a delay-load on another thread that starts between
    /// our look and our putting it back would fault (microseconds, once per function replaced); stopping the threads meanwhile, if it's ever seen.
    template <typename T>
    void Write(T* slot, T value)
    {
        MEMORY_BASIC_INFORMATION page;
        if (!VirtualQuery(slot, &page, sizeof page)) return;
        // Never a page that is writable and executable at once.
        if (page.Protect & (PAGE_EXECUTE | PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY)) return;
        const bool readOnly = !(page.Protect & (PAGE_READWRITE | PAGE_WRITECOPY));
        DWORD old = 0;
        if (readOnly && !VirtualProtect(slot, sizeof *slot, PAGE_READWRITE, &old)) return;
        if constexpr (sizeof(T) == 8) InterlockedExchange64(reinterpret_cast<LONG64*>(slot), reinterpret_cast<LONG64>(value));
        else InterlockedExchange(reinterpret_cast<LONG*>(slot), static_cast<LONG>(value));
        if (readOnly) VirtualProtect(slot, sizeof *slot, old, &old);
    }

    const IMAGE_NT_HEADERS* Headers(HMODULE module)
    {
        const auto base = reinterpret_cast<BYTE*>(module);
        const auto dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
        if (dos->e_magic != IMAGE_DOS_SIGNATURE) return nullptr;
        const auto nt = reinterpret_cast<const IMAGE_NT_HEADERS*>(base + dos->e_lfanew);
        return nt->Signature == IMAGE_NT_SIGNATURE && nt->OptionalHeader.Magic == IMAGE_NT_OPTIONAL_HDR_MAGIC
            && nt->OptionalHeader.NumberOfRvaAndSizes > IMAGE_DIRECTORY_ENTRY_DELAY_IMPORT ? nt : nullptr;
    }

    void PatchImports(HMODULE module)
    {
        const auto base = reinterpret_cast<BYTE*>(module);
        const auto nt = Headers(module);
        if (!nt) return;
        const auto& iat = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IAT];
        if (iat.VirtualAddress)
            for (auto slot = reinterpret_cast<void**>(base + iat.VirtualAddress), end = slot + iat.Size / sizeof(void*); slot < end; slot++)
                if (*slot)
                    if (const auto to = Replacement(*slot)) Write(slot, to);
        const auto& delay = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_DELAY_IMPORT];
        if (delay.VirtualAddress)
            for (auto d = reinterpret_cast<const IMAGE_DELAYLOAD_DESCRIPTOR*>(base + delay.VirtualAddress); d->DllNameRVA; d++)
            {
                if (!d->Attributes.RvaBased) continue;
                auto slot = reinterpret_cast<void**>(base + d->ImportAddressTableRVA);
                for (auto name = reinterpret_cast<const IMAGE_THUNK_DATA*>(base + d->ImportNameTableRVA); name->u1.AddressOfData; name++, slot++)
                {
                    // By name: a slot not used yet still points at its loader stub.
                    const auto to = IMAGE_SNAP_BY_ORDINAL(name->u1.Ordinal) ? nullptr
                        : Delayed(reinterpret_cast<const IMAGE_IMPORT_BY_NAME*>(base + name->u1.AddressOfData)->Name, reinterpret_cast<const char*>(base + d->DllNameRVA));
                    if (const auto found = to ? to : Replacement(*slot); found && *slot != found) Write(slot, found);
                }
            }
    }

    /// A few bytes that jump to a function, within the 4 GB after a module that its export table can name.
    BYTE* Near(HMODULE module, SIZE_T size)
    {
        using AllocFn = PVOID(WINAPI*)(HANDLE, PVOID, SIZE_T, ULONG, ULONG, MEM_EXTENDED_PARAMETER*, ULONG);
        const auto kernel = GetModuleHandleW(L"kernelbase.dll");
        const auto alloc = kernel ? reinterpret_cast<AllocFn>(GetProcAddress(kernel, "VirtualAlloc2")) : nullptr;
        if (!alloc) return nullptr;
        SYSTEM_INFO system;
        GetSystemInfo(&system);
        const auto base = reinterpret_cast<ULONG_PTR>(module), top = reinterpret_cast<ULONG_PTR>(system.lpMaximumApplicationAddress);
        MEM_ADDRESS_REQUIREMENTS where{};
        where.LowestStartingAddress = reinterpret_cast<PVOID>((base + 0xFFFF) & ~static_cast<ULONG_PTR>(0xFFFF));
        where.HighestEndingAddress = reinterpret_cast<PVOID>((std::min)(((base + 0xFFFF0000) & ~static_cast<ULONG_PTR>(0xFFFF)) - 1, top));
        MEM_EXTENDED_PARAMETER parameter{};
        parameter.Type = MemExtendedParameterAddressRequirements;
        parameter.Pointer = &where;
        return static_cast<BYTE*>(alloc(GetCurrentProcess(), nullptr, size, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE, &parameter, 1));
    }

    /// The module's exports of these functions lead here from now on: GetProcAddress and modules loaded later.
    void PatchExports(const wchar_t* dll)
    {
        const auto module = GetModuleHandleW(dll);
        const auto nt = module ? Headers(module) : nullptr;
        if (!nt) return;
        const auto base = reinterpret_cast<BYTE*>(module);
        const auto& entry = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT];
        if (!entry.VirtualAddress) return;
        const auto exports = reinterpret_cast<const IMAGE_EXPORT_DIRECTORY*>(base + entry.VirtualAddress);
        const auto names = reinterpret_cast<const DWORD*>(base + exports->AddressOfNames);
        const auto ordinals = reinterpret_cast<const WORD*>(base + exports->AddressOfNameOrdinals);
        const auto functions = reinterpret_cast<DWORD*>(base + exports->AddressOfFunctions);
        constexpr SIZE_T Stub = 16;
        const auto stubs = Near(module, Stub * _countof(g_hooks));
        if (!stubs) return; // import tables only
        struct { DWORD* slot; DWORD rva; } found[_countof(g_hooks)];
        int count = 0;
        for (DWORD i = 0; i < exports->NumberOfNames && count < static_cast<int>(_countof(g_hooks)); i++)
        {
            const auto to = Replacement(reinterpret_cast<const char*>(base + names[i]), dll);
            const auto slot = functions + ordinals[i];
            // A forwarded export is text, not code: the DLL it names is patched itself. But for DefWindowProc, which leads into ntdll (never
            // patched) and which Windows Forms asks for by name.
            const bool forwarded = *slot >= entry.VirtualAddress && *slot < entry.VirtualAddress + entry.Size;
            if (!to || (forwarded && strncmp(reinterpret_cast<const char*>(base + names[i]), "DefWindowProc", 13) != 0)) continue;
            const auto stub = stubs + Stub * count;
            const BYTE jump[] = { 0xFF, 0x25, 0, 0, 0, 0 }; // jmp [rip]
            CopyMemory(stub, jump, sizeof jump);
            CopyMemory(stub + sizeof jump, &to, sizeof to);
            found[count++] = { slot, static_cast<DWORD>(stub - base) };
        }
        DWORD old;
        if (!VirtualProtect(stubs, Stub * _countof(g_hooks), PAGE_EXECUTE_READ, &old)) { VirtualFree(stubs, 0, MEM_RELEASE); return; } // no code of our own allowed here
        FlushInstructionCache(GetCurrentProcess(), stubs, Stub * _countof(g_hooks));
        for (int i = 0; i < count; i++) Write(found[i].slot, found[i].rva);
    }

    /// The loader can make a table read-only between our check and our write: our write faults and the slot is taken at the next pass. A module with malformed headers ends here too.
    void PatchHeld(HMODULE module)
    {
        __try { PatchImports(module); }
        __except (GetExceptionCode() == EXCEPTION_ACCESS_VIOLATION ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH)
        {
            static std::atomic<int> faults{ 0 }; // a module that can never be read doesn't bring a pass with every window
            if (++faults < 20) g_dirty = true;
        }
    }

    bool InWindows(HMODULE module)
    {
        wchar_t path[MAX_PATH], windows[MAX_PATH];
        const DWORD n = GetModuleFileNameW(module, path, MAX_PATH), w = GetSystemWindowsDirectoryW(windows, MAX_PATH);
        return n > w && n < MAX_PATH && w > 0 && w < MAX_PATH && path[w] == L'\\' && CompareStringOrdinal(path, w, windows, w, TRUE) == CSTR_EQUAL;
    }

    /// The drawing DLLs that pass a call on to one another (gdi32's functions are jumps into gdi32full): patched, a replacement calling
    /// Windows' function would come back to itself.
    bool PassesOn(HMODULE module)
    {
        for (const auto dll : { L"gdi32.dll", L"gdi32full.dll", L"msimg32.dll", L"usp10.dll" })
            if (module == GetModuleHandleW(dll)) return true;
        return false;
    }

    /// GDI+ once the program has loaded it (kept from then on: the replacements call it).
    void FindGdiPlus()
    {
        static bool found = false;
        HMODULE plus;
        if (found || g_reach != Reach::Program || !GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN, L"gdiplus.dll", &plus)) return;
        found = true;
        for (auto& hook : g_hooks)
            if (wcscmp(hook.dll, L"gdiplus.dll") == 0) hook.from[0] = hook.from[1] = reinterpret_cast<void*>(GetProcAddress(plus, hook.name));
        PatchExports(L"gdiplus.dll");
    }

    /// One pass at a time; each module held while it's read, so one unloaded meanwhile is skipped rather than read freed.
    void PatchAll()
    {
        static SRWLOCK lock = SRWLOCK_INIT;
        HMODULE modules[1024], self;
        DWORD bytes = 0;
        if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, reinterpret_cast<LPCWSTR>(&PatchAll), &self)) return;
        if (!TryAcquireSRWLockExclusive(&lock)) return;
        g_dirty = false;
        FindGdiPlus();
        if (K32EnumProcessModules(GetCurrentProcess(), modules, sizeof modules, &bytes))
            for (DWORD i = 0; i < bytes / sizeof(HMODULE) && i < 1024; i++)
                if (HMODULE held; modules[i] != self && GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(modules[i]), &held))
                {
                    if (held == modules[i] && !PassesOn(held) && (g_reach != Reach::FileDialogs || InWindows(held))) PatchHeld(held);
                    FreeLibrary(held);
                }
        ReleaseSRWLockExclusive(&lock);
    }

    /// Runs under the loader's lock, before the new module's imports are filled in: only a mark, the next window does the pass.
    void CALLBACK OnModule(ULONG reason, const void*, void*) { if (reason == 1) g_dirty = true; } // LDR_DLL_NOTIFICATION_REASON_LOADED
}

namespace dark
{
    // By name, not real::, which isn't there yet if this runs while another thread is still in StartPaint; a replacement it reaches ends in real::.
    void Edge(HWND h)
    {
        const auto style = GetWindowLongW(h, GWL_EXSTYLE);
        if (!(style & (WS_EX_CLIENTEDGE | WS_EX_STATICEDGE)) || GetAncestor(h, GA_ROOT) == h) return;
        const auto dc = GetWindowDC(h);
        if (!dc) return;
        RECT rc;
        GetWindowRect(h, &rc);
        OffsetRect(&rc, -rc.left, -rc.top);
        if (wchar_t cls[16] = {}; Modern() && (style & WS_EX_CLIENTEDGE) && GetClassNameW(h, cls, 16))
        {
            // Only the border itself: what is inside it is the window's own.
            RECT client;
            POINT at{};
            GetWindowRect(h, &client);
            ClientToScreen(h, &at);
            const int x = at.x - client.left, y = at.y - client.top;
            GetClientRect(h, &client);
            OffsetRect(&client, x, y);
            // Scroll bars are drawn by Windows: the border around them too.
            const int right = (std::max)(static_cast<int>(rc.right) - x, static_cast<int>(client.right)), bottom = (std::max)(static_cast<int>(rc.bottom) - y, static_cast<int>(client.bottom));
            ExcludeClipRect(dc, x, y, right, bottom);
            const auto before = SetDCBrushColor(dc, Back);
            FillRect(dc, &rc, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            SetDCBrushColor(dc, before);
            const double scale = Scale(dc);
            const bool entry = CompareStringOrdinal(cls, -1, WC_EDITW, -1, TRUE) == CSTR_EQUAL && !(GetWindowLongW(h, GWL_STYLE) & ES_MULTILINE);
            if (entry) Put(dc, rc, [&](modern::Picture to) { modern::Entry(to, GetFocus() == h, IsWindowEnabled(h) != FALSE, g_accent, scale); });
            else
            {
                // Its four sides, each as wide as the round corner: a list can fill the screen.
                const int wide = static_cast<int>(4 * scale) + 1;
                for (const RECT& side : { RECT{ 0, 0, rc.right, wide }, RECT{ 0, rc.bottom - wide, rc.right, rc.bottom }, RECT{ 0, wide, wide, rc.bottom - wide }, RECT{ rc.right - wide, wide, rc.right, rc.bottom - wide } })
                    Put(dc, side, [&](modern::Picture to) { modern::Box(to, -side.left, -side.top, rc.right - side.left, rc.bottom - side.top, 4 * scale, Back, modern::Hair); });
            }
            ReleaseDC(h, dc);
            return;
        }
        const auto old = SetDCBrushColor(dc, Lines);
        FrameRect(dc, &rc, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        if (style & WS_EX_CLIENTEDGE)
        {
            SetDCBrushColor(dc, Back);
            InflateRect(&rc, -1, -1);
            FrameRect(dc, &rc, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        }
        SetDCBrushColor(dc, old);
        ReleaseDC(h, dc);
    }

    void SetOff(bool off) { g_off = off; }

    void Restyle(HWND h)
    {
        for (const bool own : { false, true })
            if (const auto kept = static_cast<Kept*>(GetPropW(h, own ? OwnBoxes : StateBoxes)))
            {
                // The program may have changed or freed its pictures while dark mode was off: then nothing is theirs any more.
                if (Images(h, own) == kept->images) Draw(h, *kept, own);
                else if (RemovePropW(h, own ? OwnBoxes : StateBoxes)) HeapFree(GetProcessHeap(), 0, kept);
            }
    }
    void Forget(HWND h)
    {
        for (const auto name : { StateBoxes, OwnBoxes })
            if (const auto kept = RemovePropW(h, name)) HeapFree(GetProcessHeap(), 0, kept);
    }

    bool Modern() { return g_modern.load(std::memory_order_relaxed); }
    COLORREF Accent() { return g_accent; }
    void ReadAccent()
    {
        // Windows keeps eight shades of the accent color, lightest first: the second is the one its dark windows use.
        BYTE shades[32];
        DWORD size = sizeof shades;
        auto accent = g_accent.load();
        if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Accent", L"AccentPalette", RRF_RT_REG_BINARY, nullptr, shades, &size) == ERROR_SUCCESS && size == sizeof shades)
            accent = RGB(shades[4], shades[5], shades[6]);
        for (int times = 0; times < 20 && Contrast(accent, Back) < 4.5; times++) accent = Mix(accent, RGB(255, 255, 255), 10);
        g_accent = accent;
    }
    void SetModern(bool modern)
    {
        if (modern) ReadAccent();
        Chosen = modern ? GetSysColor(COLOR_HIGHLIGHT) : CLR_INVALID;
        g_modern = modern;
    }

    HWND Inside(HWND h) { const auto before = t_inside; t_inside = h; return before; }

    bool On() { return g_on.load(std::memory_order_relaxed); }

    void ReadContrast()
    {
        HIGHCONTRASTW contrast{ sizeof contrast };
        g_on = !g_off && !(SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof contrast, &contrast, 0) && (contrast.dwFlags & HCF_HIGHCONTRASTON));
#ifdef KOS_SHELL_PROBE // test build: as if it were on
        if (GetEnvironmentVariableW(L"KOS_DARK_CONTRAST", nullptr, 0)) g_on = false;
#endif
    }

    void PatchNew() { if (g_dirty) PatchAll(); }

    bool StartPaint(Reach reach)
    {
        g_reach = reach;
        for (auto& hook : g_hooks)
        {
            if (wcscmp(hook.dll, L"gdiplus.dll") == 0) continue;
            const auto dll = LoadLibraryExW(hook.dll, nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32); // kept: the replacements call it
            hook.from[0] = dll ? reinterpret_cast<void*>(GetProcAddress(dll, hook.name)) : nullptr;
            if (!hook.from[0]) return false;
            // gdi32's functions live in gdi32full, which an API set can name directly.
            if (const auto full = GetModuleHandleW(L"gdi32full.dll"); full && hook.dll[0] == L'g') hook.from[1] = reinterpret_cast<void*>(GetProcAddress(full, hook.name));
            if (!hook.from[1]) hook.from[1] = hook.from[0];
        }
        using RegisterFn = LONG(NTAPI*)(ULONG, void(CALLBACK*)(ULONG, const void*, void*), void*, void**);
        void* cookie;
        if (const auto ntdll = GetModuleHandleW(L"ntdll.dll"))
            if (const auto notify = reinterpret_cast<RegisterFn>(GetProcAddress(ntdll, "LdrRegisterDllNotification"))) notify(0, OnModule, nullptr, &cookie);
        PatchAll();
        // Not gdi32full: gdi32 asks it for some functions only when they are first used, and would get the replacement that called it.
        if (reach == Reach::Program)
            for (const auto dll : { L"user32.dll", L"gdi32.dll", L"msimg32.dll", L"uxtheme.dll" }) PatchExports(dll);
        return true;
    }
}

/// For the tests: a small picture's white ground.
extern "C" BOOL WINAPI DarkGroundOf(const DWORD* pixels, int w, int h, bool* ground) { return dark::Ground(pixels, w, h, ground); }

/// For the tests: the color rule. kind 0 background, 1 text, 2 line, 3 a pixel of a theme part, 4 a wide area.
extern "C" DWORD WINAPI DarkColorOf(int kind, DWORD color)
{
    if (kind == 3)
    {
        BYTE r = GetRValue(color), g = GetGValue(color), b = GetBValue(color);
        dark::Invert(r, g, b);
        return RGB(r, g, b);
    }
    if (kind == 4) return dark::Surface(color);
    return kind == 0 ? dark::Background(color) : kind == 1 ? dark::Foreground(color) : dark::Line(color);
}

/// For the tests: what a list's check box picture is. 0 none, 1 empty, 2 empty and dark already, 3 full, 4 a part.
extern "C" int WINAPI DarkBoxOf(const DWORD* pixels, int w, int h, BOOL own)
{
    RECT box;
    return static_cast<int>(Seen(pixels, w, h, own != FALSE, box));
}

/// For the tests: a shape of the Modern style, premultiplied ARGB. kind 0 a push button, 1 the default one, 2 an empty check box, 3 a full one,
/// 4 one for a part, 5 a chosen radio button, 6 a field, 7 a field with the focus. Returns the color of a button's text or a box's mark.
extern "C" DWORD WINAPI DarkShapeOf(int kind, DWORD accent, int w, int h, DWORD* pixels)
{
    using namespace dark::modern;
    const Picture to{ pixels, w, h };
    if (kind <= 1) { Push(to, {}, kind == 1, accent, 1); return PushText(true, kind == 1, accent); }
    if (kind <= 5) Check(to, kind == 2 ? Mark::Empty : kind == 4 ? Mark::Part : Mark::Full, {}, kind == 5, accent);
    else Entry(to, kind == 7, true, accent, 1);
    return Ink(accent);
}
