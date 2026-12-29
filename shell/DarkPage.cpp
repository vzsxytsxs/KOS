// Dark mode's part for the pages Windows' own programs draw with their web page engine (Services' description pane, Performance
// Monitor's overview): the engine paints by itself, through no function DarkPaint.cpp can take, so the page gets a style sheet, as
// any page may have. Only pages kept inside a DLL (res://), and only in Windows' own programs. High contrast
// turned on while a page is open changes it back when it is next opened.
#include "DarkPaint.h"
#include <windows.h>
#include <mshtml.h>
#include <oleacc.h>

namespace
{
    constexpr const wchar_t* Name = L"kos-dark";
    constexpr const wchar_t* Css =
        L"html,body,div,span,p,table,tbody,tr,td,th,ul,ol,li,h1,h2,h3,h4,h5,font,b,strong,label,fieldset,legend"
        L"{background-color:#202020 !important;background-image:none !important;color:#f0f0f0 !important;border-color:#5a5a5a !important;filter:none !important}"
        L"a,a span,a font{color:#6cb8ff !important}"
        L"html,body,div{scrollbar-face-color:#5a5a5a;scrollbar-arrow-color:#f0f0f0;scrollbar-track-color:#202020;scrollbar-shadow-color:#202020;"
        L"scrollbar-highlight-color:#202020;scrollbar-3dlight-color:#202020;scrollbar-darkshadow-color:#202020}";

    template <typename T>
    struct Held // released at the end of its scope
    {
        T* p = nullptr;
        ~Held() { if (p) p->Release(); }
        T* operator->() const { return p; }
        explicit operator bool() const { return p != nullptr; }
    };
    struct Text
    {
        BSTR s = nullptr;
        ~Text() { SysFreeString(s); }
        bool Is(const wchar_t* to) const { return s && CompareStringOrdinal(s, -1, to, -1, TRUE) == CSTR_EQUAL; }
    };

    /// False while the page is still loading (a style sheet given then is lost).
    bool Style(HWND page)
    {
        static const auto asked = RegisterWindowMessageW(L"WM_HTML_GETOBJECT");
        static const auto library = LoadLibraryExW(L"oleacc.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        static const auto from = library ? reinterpret_cast<LPFNOBJECTFROMLRESULT>(GetProcAddress(library, "ObjectFromLresult")) : nullptr;
        DWORD_PTR answer = 0;
        Held<IHTMLDocument2> document;
        if (!from || !SendMessageTimeoutW(page, asked, 0, 0, SMTO_ABORTIFHUNG, 500, &answer) || !answer
            || FAILED(from(static_cast<LRESULT>(answer), __uuidof(IHTMLDocument2), 0, reinterpret_cast<void**>(&document.p))) || !document) return false;
        Text url, state;
        if (FAILED(document->get_readyState(&state.s)) || !state.Is(L"complete")) return false;
        if (FAILED(document->get_URL(&url.s)) || !url.s || SysStringLen(url.s) < 6 || CompareStringOrdinal(url.s, 6, L"res://", 6, TRUE) != CSTR_EQUAL) return true; // not Windows' own page
        Held<IHTMLStyleSheetsCollection> sheets;
        long count = 0;
        if (FAILED(document->get_styleSheets(&sheets.p)) || !sheets || FAILED(sheets->get_length(&count)) || count > 30) return true;
        for (long i = 0; i < count; i++)
        {
            VARIANT index{}, item{};
            index.vt = VT_I4;
            index.lVal = i;
            if (FAILED(sheets->item(&index, &item))) continue;
            Held<IHTMLStyleSheet> sheet;
            Text title;
            const bool own = item.vt == VT_DISPATCH && item.pdispVal && SUCCEEDED(item.pdispVal->QueryInterface(&sheet.p)) && SUCCEEDED(sheet->get_title(&title.s)) && title.Is(Name);
            VariantClear(&item);
            if (own) return true;
        }
        Held<IHTMLStyleSheet> sheet;
        Text none{ SysAllocString(L"") }, css{ SysAllocString(Css) }, title{ SysAllocString(Name) };
        if (SUCCEEDED(document->createStyleSheet(none.s, -1, &sheet.p)) && sheet && SUCCEEDED(sheet->put_title(title.s))) sheet->put_cssText(css.s);
        return true;
    }

    /// This thread's pages waiting for their style sheet, never given while the page is painting; one still loading is asked again.
    struct Waiting { HWND page; int asked; };
    thread_local Waiting t_pages[8];
    thread_local UINT_PTR t_timer;
    constexpr int MaxAsked = 100; // 20 s

    void CALLBACK OnTimer(HWND, UINT, UINT_PTR timer, DWORD)
    {
        KillTimer(nullptr, timer);
        t_timer = 0;
        bool again = false;
        for (auto& waiting : t_pages)
            if (const auto h = waiting.page)
            {
                if (!IsWindow(h) || !dark::On() || Style(h) || ++waiting.asked >= MaxAsked) waiting = {};
                else again = true;
            }
        if (again && !t_timer) t_timer = SetTimer(nullptr, 0, 200, OnTimer);
    }
}

namespace dark
{
    void PageShown(HWND h)
    {
        for (auto& waiting : t_pages) if (waiting.page == h) return;
        for (auto& waiting : t_pages)
            if (!waiting.page)
            {
                waiting = { h, 0 };
                if (!t_timer) t_timer = SetTimer(nullptr, 0, USER_TIMER_MINIMUM, OnTimer);
                return;
            }
    }
}
