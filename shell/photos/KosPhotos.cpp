// KOS Photos (KosPhotos.exe): the photo viewer. One window drawn with Direct2D; Windows' codecs decode (PhotosCore's Codec.cpp), and
// everything that can be decided without a window (what a file carries, the marks' pixels, the view's arithmetic) is PhotosCore's,
// where the xUnit tests reach it. This file is the window: opening (argument, drop, Ctrl+O), the folder's next and previous,
// zoom and pan, the drawing mode's bar and mouse, the info panel with "remove all metadata", and saving through shell\media.
// It opens no network connection and asks for no elevation. Nothing asks "are you sure?": what a button did goes to the notice.
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <shellapi.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <shlguid.h>
#include <servprov.h>
#include <exdisp.h>
#include <dwmapi.h>
#include <commctrl.h>
#include <d2d1_1.h>
#include <d2d1helper.h>
#include <dwrite.h>
#include <winrt/base.h>
#include <algorithm>
#include <cmath>
#include <cstdarg>
#include <cwchar>
#include <memory>
#include <new>
#include <string>
#include <thread>
#include <vector>
#include "PhotosCore.h"
#include "Register.h"
#include "Text.h"
#include "..\media\Save.h"
#include "..\media\Theme.h"
#include "..\media\Toast.h"
#include "..\media\Token.h"

namespace
{
    using winrt::com_ptr;
    using namespace KosPhotos;
    namespace T = KosPhotos::Text;
    namespace Theme = KosMedia::Theme;

    constexpr UINT WM_APP_DECODED = WM_APP + 1, WM_APP_LIST = WM_APP + 2;
    constexpr UINT_PTR TimerToast = 1, TimerFrame = 2, TimerTip = 3, TimerClose = 4;

    // ---------- small things ----------

    std::wstring Fmt(const wchar_t* format, ...)
    {
        wchar_t text[1024];
        va_list args;
        va_start(args, format);
        _vsnwprintf_s(text, _TRUNCATE, format, args);
        va_end(args);
        return text;
    }

    std::wstring NameOf(const std::wstring& path)
    {
        const size_t slash = path.find_last_of(L"\\/");
        return slash == std::wstring::npos ? path : path.substr(slash + 1);
    }

    std::wstring FolderOf(const std::wstring& path)
    {
        const size_t slash = path.find_last_of(L"\\/");
        return slash == std::wstring::npos ? L"" : path.substr(0, slash);
    }

    std::wstring ExtensionOf(const std::wstring& path)
    {
        const std::wstring name = NameOf(path);
        const size_t dot = name.find_last_of(L'.');
        return dot == std::wstring::npos || dot == 0 ? L"" : name.substr(dot);
    }

    bool SamePath(const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_EQUAL; }

    /// KOS's language (UiLanguage): HKCU\Software\TheKOS, Language exactly "pt-BR" is Portuguese; absent, unreadable or anything else
    /// is English (never Windows' language).
    void ReadLanguage()
    {
        wchar_t v[8] = L"";
        DWORD size = sizeof v;
        T::Portuguese = RegGetValueW(HKEY_CURRENT_USER, L"Software\\TheKOS", L"Language", RRF_RT_REG_SZ, nullptr, v, &size) == ERROR_SUCCESS && wcscmp(v, L"pt-BR") == 0;
    }

    // ---------- state ----------

    /// The file on screen.
    struct Shown
    {
        std::wstring Path;
        std::shared_ptr<const std::vector<uint8_t>> Bytes; // the whole file (the full decode on another thread shares it)
        MetaReport Meta;
        Picture Pic;              // as stored: the orientation is applied when it is drawn
        OpenError Error = OpenError::None;
        int FullWidth = 0, FullHeight = 0; // the stored picture's size (Pic is smaller while Preview)
        bool Preview = false;     // Pic is the quick smaller decode; the full one is on its way
        int Turns = 0;            // quarter turns made here, on top of the file's orientation
    };

    enum Id
    {
        IdNone = -1, IdOpen, IdPrevious, IdNext, IdFit, IdReal, IdRotate, IdDraw, IdInfo, IdCopy, IdFolder, IdDelete, IdFull,
        IdPen, IdLine, IdArrow, IdRectangle, IdMarker, IdText, IdEraser, IdColor, /* six of them */ IdUndo = IdColor + 6, IdSaveCopy, IdReplace, IdDone,
        IdStripCopy, IdStripReplace, IdWithoutAdmin,
    };

    struct Button
    {
        int Id = IdNone;
        D2D1_RECT_F Rect{};
        std::wstring Label;  // a glyph of the icon font, or words
        std::wstring Tip;
        bool Words = false, Enabled = true, On = false, Primary = false;
        int Swatch = -1;     // a palette color instead of a label
    };

    HWND g_window, g_tip;
    com_ptr<ID2D1Factory> g_d2d;
    com_ptr<ID2D1DCRenderTarget> g_target; // bound to the window's DC at every paint
    com_ptr<ID2D1DeviceContext> g_context; // the same target, for its better scaling; null where Windows doesn't give one
    com_ptr<ID2D1SolidColorBrush> g_brush;
    com_ptr<IDWriteFactory> g_dw;
    com_ptr<IDWriteTextFormat> g_text, g_small, g_bold, g_icons, g_notice;
    float g_scale = 1; // pixels per design unit (the window's DPI / 96); the target's units are pixels

    Shown g_shown;
    unsigned g_generation = 0;         // goes up with each file opened: a decode that arrives for an older one is dropped
    std::vector<std::wstring> g_list;  // the folder's pictures, in order
    std::wstring g_listFolder;
    struct Tile { com_ptr<ID2D1Bitmap> Bitmap; int X, Y, Width, Height; };
    std::vector<Tile> g_tiles;
    bool g_tilesFailed = false;
    std::unique_ptr<Animation> g_animation;

    View g_view;
    bool g_fit = true;                 // the picture follows the window's size until the user zooms or pans
    bool g_info = false, g_fullScreen = false, g_closing = false;
    WINDOWPLACEMENT g_placement{ sizeof(WINDOWPLACEMENT) };
    float g_infoScroll = 0, g_infoHeight = 0;
    bool g_withoutAdmin = false;       // the option "open without administrator rights" (media\Token.h), as it is saved

    // the drawing mode
    Canvas g_canvas;                   // not empty: the picture on screen is the canvas (orientation already applied)
    bool g_drawing = false, g_unsaved = false;
    Tool g_tool = Tool::Pen;
    int g_color = 0;
    std::unique_ptr<LiveStroke> g_stroke;
    Mark g_mark;                       // the mark being made (a stroke's points, a shape's two corners, the text being typed)
    bool g_dragging = false, g_typing = false;

    std::vector<Button> g_buttons;
    int g_hover = IdNone, g_pressed = IdNone, g_tipFor = IdNone;
    int g_focus = IdNone; // the button Tab is on
    bool g_panning = false;
    POINT g_panFrom{};
    KosMedia::Toast g_toast;

    // ---------- layout ----------

    float Px(float units) { return std::round(units * g_scale); }
    D2D1_SIZE_F Client()
    {
        RECT r;
        GetClientRect(g_window, &r);
        return { static_cast<float>(r.right), static_cast<float>(r.bottom) };
    }
    float BarHeight() { return g_fullScreen ? 0 : Px(48); }
    float PanelWidth() { return g_info && !g_fullScreen ? (std::min)(Px(320), Client().width / 2) : 0; }
    /// Where the picture goes: under the bar, left of the info panel.
    D2D1_RECT_F Viewport()
    {
        const auto c = Client();
        return { 0, BarHeight(), (std::max)(1.0f, c.width - PanelWidth()), (std::max)(BarHeight() + 1, c.height) };
    }

    bool HasPicture() { return g_shown.Error == OpenError::None && !g_shown.Pic.Pixels.empty() || !g_canvas.Empty(); }
    /// The orientation the stored pixels are drawn with: the file's, turned by the user; none once the canvas holds them turned.
    int Orientation() { return g_canvas.Empty() ? ComposeOrientation(g_shown.Meta.Orientation, g_shown.Turns) : 1; }
    void PictureSize(int& width, int& height)
    {
        if (!g_canvas.Empty()) { width = g_canvas.Width(); height = g_canvas.Height(); }
        else OrientedSize(Orientation(), g_shown.FullWidth, g_shown.FullHeight, width, height);
    }

    void Repaint() { InvalidateRect(g_window, nullptr, FALSE); }

    void Notice(std::wstring text, bool error = false)
    {
        g_toast.Show(std::move(text), error);
        SetTimer(g_window, TimerToast, 250, nullptr);
        Repaint();
    }

    void Refit()
    {
        int w, h;
        PictureSize(w, h);
        const auto v = Viewport();
        g_view = g_fit ? FitView(w, h, v.right - v.left, v.bottom - v.top) : Clamp(g_view, w, h, v.right - v.left, v.bottom - v.top);
    }

    void ZoomBy(float factor, float atX, float atY)
    {
        if (!HasPicture()) return;
        int w, h;
        PictureSize(w, h);
        const auto v = Viewport();
        g_view = ZoomAt(g_view, factor, atX - v.left, atY - v.top, w, h, v.right - v.left, v.bottom - v.top);
        // back at the fit: the picture follows the window again
        g_fit = g_view.Scale == FitView(w, h, v.right - v.left, v.bottom - v.top).Scale;
        Repaint();
    }

    // ---------- the picture's bitmaps ----------

    struct Source { const uint32_t* Pixels; int Width, Height; };
    Source Pixels()
    {
        if (!g_canvas.Empty()) return { g_canvas.Pixels(), g_canvas.Width(), g_canvas.Height() };
        return { g_shown.Pic.Pixels.data(), g_shown.Pic.Width, g_shown.Pic.Height };
    }

    /// The pixels as bitmaps of the size the graphics card takes: one for nearly every photo, a grid for a very long panorama.
    void MakeTiles()
    {
        g_tiles.clear();
        g_tilesFailed = false;
        const Source s = Pixels();
        if (!g_target || !s.Pixels || s.Width <= 0 || s.Height <= 0) return;
        const int most = static_cast<int>((std::min)(g_target->GetMaximumBitmapSize(), 16384u));
        const auto properties = D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
        for (int y = 0; y < s.Height; y += most)
            for (int x = 0; x < s.Width; x += most)
            {
                Tile tile{ nullptr, x, y, (std::min)(most, s.Width - x), (std::min)(most, s.Height - y) };
                if (FAILED(g_target->CreateBitmap(D2D1::SizeU(tile.Width, tile.Height), s.Pixels + static_cast<size_t>(y) * s.Width + x, static_cast<UINT32>(s.Width) * 4, properties, tile.Bitmap.put())))
                {
                    g_tiles.clear(); // no video memory for it: the window says so instead of showing a part
                    g_tilesFailed = true;
                    return;
                }
                g_tiles.push_back(std::move(tile));
            }
    }

    /// Copies a changed rectangle of the pixels into the bitmaps.
    void UpdateTiles(Rect changed)
    {
        const Source s = Pixels();
        changed = changed.Intersect({ 0, 0, s.Width, s.Height });
        if (changed.Empty()) return;
        for (const Tile& tile : g_tiles)
        {
            const Rect part = changed.Intersect({ tile.X, tile.Y, tile.X + tile.Width, tile.Y + tile.Height });
            if (part.Empty()) continue;
            const D2D1_RECT_U to{ static_cast<UINT32>(part.Left - tile.X), static_cast<UINT32>(part.Top - tile.Y), static_cast<UINT32>(part.Right - tile.X), static_cast<UINT32>(part.Bottom - tile.Y) };
            tile.Bitmap->CopyFromMemory(&to, s.Pixels + static_cast<size_t>(part.Top) * s.Width + part.Left, static_cast<UINT32>(s.Width) * 4);
        }
        Repaint();
    }

    // ---------- opening ----------

    void SetTitle()
    {
        SetWindowTextW(g_window, g_shown.Path.empty() ? T::AppName() : Fmt(T::TitleWithFile(), NameOf(g_shown.Path).c_str()).c_str());
    }

    void StopAnimation()
    {
        KillTimer(g_window, TimerFrame);
        g_animation.reset();
    }

    /// Takes the drawing off: the canvas, the stroke in progress, the text being typed. say: the notice that it wasn't saved.
    void DropDrawing(bool say)
    {
        if (say && g_unsaved && !g_canvas.Empty()) Notice(Fmt(T::Discarded(), NameOf(g_shown.Path).c_str()));
        g_canvas.Clear();
        g_stroke.reset();
        g_mark = {};
        g_drawing = g_unsaved = g_dragging = g_typing = false;
    }

    struct Decoded { Picture Pic; OpenError Error; };

    /// Decodes the picture again from the file's bytes still in memory (after the canvas, which took its place, is gone).
    void DecodeAgain()
    {
        if (!g_shown.Bytes) return;
        g_shown.Error = Decode(g_shown.Bytes->data(), g_shown.Bytes->size(), 0, g_shown.Pic);
        g_shown.Preview = false;
        MakeTiles();
    }

    void OpenFile(const std::wstring& path, bool sameFolder = false)
    {
        DropDrawing(true);
        StopAnimation();
        const unsigned generation = ++g_generation;
        g_shown = {};
        g_shown.Path = path;
        g_infoScroll = 0;
        auto bytes = std::make_shared<std::vector<uint8_t>>();
        g_shown.Error = ReadWhole(path, *bytes);
        if (g_shown.Error == OpenError::None)
        {
            g_shown.Bytes = bytes;
            g_shown.Meta = Scan(bytes->data(), bytes->size());
            const auto v = Viewport();
            const int want = static_cast<int>((std::max)(v.right - v.left, v.bottom - v.top));
            if (g_shown.Meta.Format == Format::Jpeg && DecodePreview(bytes->data(), bytes->size(), want, want, g_shown.Pic, g_shown.FullWidth, g_shown.FullHeight))
            {
                // a big JPEG: a quick smaller decode is on screen at once, and the whole picture follows from another thread
                g_shown.Preview = true;
                std::thread([bytes, generation, window = g_window]
                {
                    const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
                    auto* decoded = new (std::nothrow) Decoded();
                    if (decoded) decoded->Error = Decode(bytes->data(), bytes->size(), 0, decoded->Pic);
                    if (SUCCEEDED(com)) CoUninitialize();
                    if (!decoded || !PostMessageW(window, WM_APP_DECODED, generation, reinterpret_cast<LPARAM>(decoded))) delete decoded;
                }).detach();
            }
            else
            {
                g_shown.Error = Decode(bytes->data(), bytes->size(), 0, g_shown.Pic);
                g_shown.FullWidth = g_shown.Pic.Width; g_shown.FullHeight = g_shown.Pic.Height;
                if (g_shown.Error == OpenError::None && g_shown.Meta.Format == Format::Gif && g_shown.Pic.Frames > 1)
                {
                    auto animation = std::make_unique<Animation>();
                    const unsigned delay = animation->Open(bytes->data(), bytes->size()) ? animation->Next() : 0;
                    if (delay)
                    {
                        // the animation's own canvas is the picture: a frame alone may be a part of it
                        try
                        {
                            g_shown.Pic.Pixels.assign(animation->Pixels(), animation->Pixels() + static_cast<size_t>(animation->Width()) * animation->Height());
                            g_shown.Pic.Width = g_shown.FullWidth = animation->Width(); g_shown.Pic.Height = g_shown.FullHeight = animation->Height();
                            g_shown.Pic.Alpha = true;
                            g_animation = std::move(animation);
                            SetTimer(g_window, TimerFrame, delay, nullptr);
                        }
                        catch (const std::bad_alloc&) { }
                    }
                }
            }
        }
        g_fit = true;
        MakeTiles();
        Refit();
        SetTitle();
        if (!sameFolder || g_list.empty()) PostMessageW(g_window, WM_APP_LIST, 0, 0); // after the first paint: listing a big folder takes a moment
        Repaint();
    }

    std::wstring ErrorText()
    {
        const wchar_t* format = FormatName(g_shown.Meta.Format);
        switch (g_shown.Error)
        {
            case OpenError::NotFound: return T::ErrNotFound();
            case OpenError::Denied: return T::ErrDenied();
            case OpenError::Empty: return T::ErrEmpty();
            case OpenError::TooBigFile: return T::ErrTooBigFile();
            case OpenError::NoCodec: return g_shown.Meta.Format == Format::Unknown ? T::ErrNoCodec() : Fmt(T::ErrNoCodecFormat(), format);
            case OpenError::Damaged: return Fmt(T::ErrDamaged(), static_cast<unsigned long>(g_shown.Pic.Code));
            case OpenError::TooManyPixels: return Fmt(T::ErrTooManyPixels(), g_shown.Pic.Width, g_shown.Pic.Height);
            case OpenError::NoMemory: return T::ErrNoMemory();
            case OpenError::Failed: return T::ErrFailed();
            default: return g_tilesFailed ? T::ErrNoMemory() : L"";
        }
    }

    // ---------- the folder ----------

    /// The folder's files in the order its open Explorer window shows them (its sorting, whatever it is); empty when no Explorer
    /// window shows that folder, or Explorer doesn't answer.
    std::vector<std::wstring> ExplorerOrder(const std::wstring& folder)
    {
        std::vector<std::wstring> files;
        com_ptr<IShellWindows> windows;
        long count = 0;
        if (FAILED(CoCreateInstance(CLSID_ShellWindows, nullptr, CLSCTX_ALL, IID_PPV_ARGS(windows.put()))) || FAILED(windows->get_Count(&count))) return files;
        for (long i = 0; i < count && files.empty(); i++)
        {
            VARIANT index;
            VariantInit(&index);
            index.vt = VT_I4; index.lVal = i;
            com_ptr<IDispatch> window;
            com_ptr<IShellBrowser> browser;
            com_ptr<IShellView> view;
            com_ptr<IPersistFolder2> persist;
            com_ptr<IShellFolder> shellFolder;
            if (FAILED(windows->Item(index, window.put())) || !window) continue;
            const auto provider = window.try_as<IServiceProvider>();
            if (!provider || FAILED(provider->QueryService(SID_STopLevelBrowser, IID_PPV_ARGS(browser.put()))) || FAILED(browser->QueryActiveShellView(view.put()))) continue;
            const auto folderView = view.try_as<IFolderView>();
            if (!folderView || FAILED(folderView->GetFolder(IID_PPV_ARGS(persist.put()))) || FAILED(folderView->GetFolder(IID_PPV_ARGS(shellFolder.put())))) continue;
            PIDLIST_ABSOLUTE pidl = nullptr;
            wchar_t path[MAX_PATH] = L"";
            if (FAILED(persist->GetCurFolder(&pidl)) || !pidl) continue;
            const bool same = SHGetPathFromIDListW(pidl, path) && SamePath(path, folder);
            CoTaskMemFree(pidl);
            int items = 0;
            if (!same || FAILED(folderView->ItemCount(SVGIO_ALLVIEW, &items)) || items > 20000) continue; // shortcut: a folder that big is listed by name, upgrade if people browse such folders sorted another way
            for (int k = 0; k < items; k++)
            {
                PITEMID_CHILD child = nullptr;
                STRRET name{};
                wchar_t full[MAX_PATH * 2] = L"";
                if (FAILED(folderView->Item(k, &child)) || !child) continue;
                if (SUCCEEDED(shellFolder->GetDisplayNameOf(child, SHGDN_FORPARSING, &name)) && SUCCEEDED(StrRetToBufW(&name, child, full, ARRAYSIZE(full))) && ListedExtension(full) &&
                    !(GetFileAttributesW(full) & FILE_ATTRIBUTE_DIRECTORY))
                    files.push_back(full);
                CoTaskMemFree(child);
            }
        }
        return files;
    }

    /// The folder's pictures: in its Explorer window's order when there is one showing the picture, else by name the way Explorer sorts names.
    void BuildList()
    {
        g_list.clear();
        g_listFolder = FolderOf(g_shown.Path);
        if (g_listFolder.empty()) return;
        try
        {
            g_list = ExplorerOrder(g_listFolder);
            const auto here = [](const std::wstring& f) { return SamePath(f, g_shown.Path); };
            if (std::none_of(g_list.begin(), g_list.end(), here))
            {
                g_list.clear();
                WIN32_FIND_DATAW found;
                const HANDLE find = FindFirstFileExW((g_listFolder + L"\\*").c_str(), FindExInfoBasic, &found, FindExSearchNameMatch, nullptr, FIND_FIRST_EX_LARGE_FETCH);
                if (find != INVALID_HANDLE_VALUE)
                {
                    do if (!(found.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && ListedExtension(found.cFileName)) g_list.push_back(g_listFolder + L"\\" + found.cFileName);
                    while (FindNextFileW(find, &found));
                    FindClose(find);
                }
                std::sort(g_list.begin(), g_list.end(), [](const std::wstring& a, const std::wstring& b) { return StrCmpLogicalW(a.c_str(), b.c_str()) < 0; });
                if (std::none_of(g_list.begin(), g_list.end(), here)) g_list.push_back(g_shown.Path); // a picture under a name the list doesn't take: still a place to come back to
            }
        }
        catch (const std::bad_alloc&) { g_list.clear(); }
    }

    int ListIndex()
    {
        for (size_t i = 0; i < g_list.size(); i++) if (SamePath(g_list[i], g_shown.Path)) return static_cast<int>(i);
        return -1;
    }

    void Step(int by)
    {
        if (g_shown.Path.empty()) return;
        if (g_list.empty() || !SamePath(g_listFolder, FolderOf(g_shown.Path))) BuildList();
        const int at = ListIndex(), count = static_cast<int>(g_list.size());
        if (at < 0 || count < 2) return;
        OpenFile(g_list[static_cast<size_t>(((at + by) % count + count) % count)], true);
    }

    // ---------- what the buttons do ----------

    void OpenDialog()
    {
        com_ptr<IFileOpenDialog> dialog;
        com_ptr<IShellItem> item;
        if (FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_ALL, IID_PPV_ARGS(dialog.put())))) return;
        std::wstring pattern;
        for (const auto& extension : Extensions()) pattern += (pattern.empty() ? L"*" : L";*") + extension;
        const COMDLG_FILTERSPEC filters[] = { { T::OpenFilter(), pattern.c_str() }, { T::AllFiles(), L"*.*" } };
        dialog->SetFileTypes(ARRAYSIZE(filters), filters);
        PWSTR path = nullptr;
        if (SUCCEEDED(dialog->Show(g_window)) && SUCCEEDED(dialog->GetResult(item.put())) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
        {
            const std::wstring chosen = path;
            CoTaskMemFree(path);
            OpenFile(chosen);
        }
    }

    /// The picture as it is on screen (turned, with the drawing), for the clipboard. False when there is no memory for the copy.
    bool Upright(Picture& out)
    {
        try
        {
            if (!g_canvas.Empty())
            {
                out.Width = g_canvas.Width(); out.Height = g_canvas.Height();
                out.Pixels.assign(g_canvas.Pixels(), g_canvas.Pixels() + static_cast<size_t>(out.Width) * out.Height);
                return true;
            }
            out = g_shown.Pic;
            return Orient(out, Orientation());
        }
        catch (const std::bad_alloc&) { return false; }
    }

    void CopyPicture()
    {
        Picture p;
        if (!HasPicture() || g_shown.Preview || !Upright(p)) { if (HasPicture()) Notice(T::CopyFailed(), true); return; }
        const size_t bytes = p.Pixels.size() * 4;
        const HGLOBAL memory = GlobalAlloc(GMEM_MOVEABLE, sizeof(BITMAPINFOHEADER) + bytes);
        auto* header = memory ? static_cast<BITMAPINFOHEADER*>(GlobalLock(memory)) : nullptr;
        bool ok = false;
        if (header)
        {
            *header = {};
            header->biSize = sizeof(BITMAPINFOHEADER);
            header->biWidth = p.Width; header->biHeight = p.Height; header->biPlanes = 1; header->biBitCount = 32;
            auto* to = reinterpret_cast<uint32_t*>(header + 1);
            for (int y = 0; y < p.Height; y++) // bottom row first; what is see-through goes over white (this format has no transparency)
            {
                const uint32_t* from = p.Pixels.data() + static_cast<size_t>(p.Height - 1 - y) * p.Width;
                for (int x = 0; x < p.Width; x++)
                {
                    const uint32_t c = from[x], rest = 255 - (c >> 24);
                    *to++ = rest == 0 ? c : 0xFF000000u | (((c >> 16) & 0xFF) + rest) << 16 | (((c >> 8) & 0xFF) + rest) << 8 | ((c & 0xFF) + rest);
                }
            }
            GlobalUnlock(memory);
            if (OpenClipboard(g_window))
            {
                EmptyClipboard();
                ok = SetClipboardData(CF_DIB, memory) != nullptr;
                CloseClipboard();
            }
        }
        if (!ok && memory) GlobalFree(memory);
        Notice(ok ? T::Copied() : T::CopyFailed(), !ok);
    }

    void ShowInFolder()
    {
        if (g_shown.Path.empty()) return;
        if (const PIDLIST_ABSOLUTE pidl = ILCreateFromPathW(g_shown.Path.c_str()))
        {
            SHOpenFolderAndSelectItems(pidl, 0, nullptr, 0);
            ILFree(pidl);
        }
    }

    /// Refuses a delete that Windows wouldn't send to the Recycle Bin (a drive without one, a file too big for it): without it,
    /// a delete nobody is asked about would be a permanent one.
    struct RecycleOnly : winrt::implements<RecycleOnly, IFileOperationProgressSink>
    {
        HRESULT __stdcall PreDeleteItem(DWORD flags, IShellItem*) noexcept override { return flags & TSF_DELETE_RECYCLE_IF_POSSIBLE ? S_OK : E_ABORT; }
        HRESULT __stdcall StartOperations() noexcept override { return S_OK; }
        HRESULT __stdcall FinishOperations(HRESULT) noexcept override { return S_OK; }
        HRESULT __stdcall PreRenameItem(DWORD, IShellItem*, LPCWSTR) noexcept override { return S_OK; }
        HRESULT __stdcall PostRenameItem(DWORD, IShellItem*, LPCWSTR, HRESULT, IShellItem*) noexcept override { return S_OK; }
        HRESULT __stdcall PreMoveItem(DWORD, IShellItem*, IShellItem*, LPCWSTR) noexcept override { return S_OK; }
        HRESULT __stdcall PostMoveItem(DWORD, IShellItem*, IShellItem*, LPCWSTR, HRESULT, IShellItem*) noexcept override { return S_OK; }
        HRESULT __stdcall PreCopyItem(DWORD, IShellItem*, IShellItem*, LPCWSTR) noexcept override { return S_OK; }
        HRESULT __stdcall PostCopyItem(DWORD, IShellItem*, IShellItem*, LPCWSTR, HRESULT, IShellItem*) noexcept override { return S_OK; }
        HRESULT __stdcall PostDeleteItem(DWORD, IShellItem*, HRESULT, IShellItem*) noexcept override { return S_OK; }
        HRESULT __stdcall PreNewItem(DWORD, IShellItem*, LPCWSTR) noexcept override { return S_OK; }
        HRESULT __stdcall PostNewItem(DWORD, IShellItem*, LPCWSTR, LPCWSTR, DWORD, HRESULT, IShellItem*) noexcept override { return S_OK; }
        HRESULT __stdcall UpdateProgress(UINT, UINT) noexcept override { return S_OK; }
        HRESULT __stdcall ResetTimer() noexcept override { return S_OK; }
        HRESULT __stdcall PauseTimer() noexcept override { return S_OK; }
        HRESULT __stdcall ResumeTimer() noexcept override { return S_OK; }
    };

    /// To the Recycle Bin, or not at all (RecycleOnly): true only when the file is gone from its folder.
    bool Recycle(const std::wstring& path)
    {
        com_ptr<IFileOperation> operation;
        com_ptr<IShellItem> item;
        const auto recycleOnly = winrt::make<RecycleOnly>();
        BOOL aborted = FALSE;
        return SUCCEEDED(CoCreateInstance(CLSID_FileOperation, nullptr, CLSCTX_ALL, IID_PPV_ARGS(operation.put()))) &&
               SUCCEEDED(operation->SetOperationFlags(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOFX_RECYCLEONDELETE | FOFX_EARLYFAILURE)) &&
               SUCCEEDED(operation->SetOwnerWindow(g_window)) &&
               SUCCEEDED(SHCreateItemFromParsingName(path.c_str(), nullptr, IID_PPV_ARGS(item.put()))) &&
               SUCCEEDED(operation->DeleteItem(item.get(), recycleOnly.get())) && SUCCEEDED(operation->PerformOperations()) &&
               SUCCEEDED(operation->GetAnyOperationsAborted(&aborted)) && !aborted && GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES;
    }

    void DeleteShown()
    {
        if (g_shown.Path.empty() || g_shown.Error == OpenError::NotFound) return;
        const std::wstring path = g_shown.Path, name = NameOf(path);
        if (g_list.empty()) BuildList();
        const int at = ListIndex();
        StopAnimation(); // nothing of ours holds the file, but the animation's frames come from its bytes in memory: stop before it goes
        if (!Recycle(path)) { Notice(Fmt(T::RecycleFailed(), name.c_str()), true); return; }
        DropDrawing(false);
        if (at >= 0) g_list.erase(g_list.begin() + at);
        if (!g_list.empty()) OpenFile(g_list[static_cast<size_t>((std::min)(at < 0 ? 0 : at, static_cast<int>(g_list.size()) - 1))], true);
        else
        {
            ++g_generation;
            g_shown = {};
            g_tiles.clear();
            SetTitle();
        }
        Notice(Fmt(T::Recycled(), name.c_str()));
    }

    void ToggleFullScreen()
    {
        g_fullScreen = !g_fullScreen;
        if (g_fullScreen)
        {
            MONITORINFO monitor{ sizeof monitor };
            GetWindowPlacement(g_window, &g_placement);
            GetMonitorInfoW(MonitorFromWindow(g_window, MONITOR_DEFAULTTONEAREST), &monitor);
            SetWindowLongW(g_window, GWL_STYLE, WS_POPUP | WS_VISIBLE);
            SetWindowPos(g_window, HWND_TOP, monitor.rcMonitor.left, monitor.rcMonitor.top, monitor.rcMonitor.right - monitor.rcMonitor.left, monitor.rcMonitor.bottom - monitor.rcMonitor.top, SWP_FRAMECHANGED);
        }
        else
        {
            SetWindowLongW(g_window, GWL_STYLE, WS_OVERLAPPEDWINDOW | WS_VISIBLE);
            SetWindowPlacement(g_window, &g_placement);
            SetWindowPos(g_window, nullptr, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }
        Refit();
        Repaint();
    }

    void Rotate()
    {
        if (!HasPicture() || g_unsaved) return;
        if (!g_canvas.Empty()) { DropDrawing(false); DecodeAgain(); } // an untouched canvas: back to the stored picture, which can be turned
        g_shown.Turns = (g_shown.Turns + 1) % 4;
        g_fit = true;
        Refit();
        Repaint();
    }

    // ---------- the drawing mode ----------

    float MarkScaleNow()
    {
        const auto v = Viewport();
        return MarkScale(g_canvas.Width(), g_canvas.Height(), static_cast<int>(v.right - v.left), static_cast<int>(v.bottom - v.top));
    }

    void CommitText()
    {
        if (g_typing && !g_mark.Text.empty())
        {
            UpdateTiles(g_canvas.Add(g_mark));
            g_unsaved = true;
        }
        g_typing = false;
        g_mark = {};
        Repaint();
    }

    void EnterDrawing()
    {
        if (!HasPicture() || g_shown.Preview) return;
        if (g_canvas.Empty())
        {
            // the canvas takes the picture's place, turned the way it is shown: two copies of it (as it was, and with the marks)
            Picture p;
            int w, h;
            PictureSize(w, h);
            if (static_cast<uint64_t>(w) * h > MaxDrawPixels) { Notice(T::DrawTooBig(), true); return; }
            StopAnimation();
            if (!Upright(p) || !g_canvas.Start(p.Pixels.data(), p.Width, p.Height)) { g_canvas.Clear(); Notice(T::DrawNoMemory(), true); return; }
            std::vector<uint32_t>().swap(g_shown.Pic.Pixels);
            MakeTiles();
        }
        g_drawing = true;
        g_info = false;
        Refit();
        Repaint();
    }

    void LeaveDrawing()
    {
        CommitText();
        g_stroke.reset();
        g_dragging = false;
        g_drawing = false;
        if (g_canvas.Marks().empty()) { DropDrawing(false); DecodeAgain(); } // nothing was drawn: the stored picture again
        Refit();
        Repaint();
    }

    void UndoMark()
    {
        if (g_typing) { g_typing = false; g_mark = {}; Repaint(); return; }
        if (!g_canvas.Undo()) return;
        g_unsaved = !g_canvas.Marks().empty();
        UpdateTiles({ 0, 0, g_canvas.Width(), g_canvas.Height() });
    }

    /// A point of the window as a pixel of the picture.
    Point ToPicture(int x, int y)
    {
        const auto v = Viewport();
        return { static_cast<int>(std::floor((x - v.left - g_view.X) / g_view.Scale)), static_cast<int>(std::floor((y - v.top - g_view.Y) / g_view.Scale)) };
    }

    void DrawDown(int x, int y)
    {
        const Point p = ToPicture(x, y);
        if (g_tool == Tool::Text)
        {
            CommitText(); // a click elsewhere keeps what was typed and starts another
            g_mark = {};
            g_mark.Tool = Tool::Text; g_mark.Color = Palette[g_color]; g_mark.Scale = MarkScaleNow();
            g_mark.Points = { p };
            g_typing = true;
            Repaint();
            return;
        }
        g_mark = {};
        g_mark.Tool = g_tool; g_mark.Color = Palette[g_color]; g_mark.Scale = MarkScaleNow();
        g_mark.Points = { p };
        g_dragging = true;
        SetCapture(g_window);
        if (g_tool == Tool::Pen || g_tool == Tool::Marker || g_tool == Tool::Eraser)
        {
            try
            {
                g_stroke = std::make_unique<LiveStroke>(g_canvas.Width(), g_canvas.Height(), g_tool, g_mark.Color, g_mark.Scale);
                UpdateTiles(g_stroke->Add(g_canvas.Pixels(), p));
            }
            catch (const std::bad_alloc&) { g_stroke.reset(); g_dragging = false; ReleaseCapture(); Notice(T::DrawNoMemory(), true); }
        }
    }

    void DrawMove(int x, int y)
    {
        const Point p = ToPicture(x, y);
        if (g_mark.Points.empty() || (g_mark.Points.back().X == p.X && g_mark.Points.back().Y == p.Y)) return;
        try
        {
            if (g_stroke) { g_mark.Points.push_back(p); UpdateTiles(g_stroke->Add(g_canvas.Pixels(), p)); }
            else
            {
                // a shape is two corners: the picture gets it when the button goes up, the window shows it meanwhile
                g_mark.Points.resize(1);
                g_mark.Points.push_back(p);
                Repaint();
            }
        }
        catch (const std::bad_alloc&) { }
    }

    void DrawUp()
    {
        if (!g_dragging) return;
        g_dragging = false;
        ReleaseCapture();
        if (g_stroke) { g_canvas.Add(g_mark, true); g_stroke.reset(); }
        else if (g_mark.Points.size() == 2) UpdateTiles(g_canvas.Add(g_mark));
        else { g_mark = {}; Repaint(); return; } // a click without a drag draws no shape
        g_mark = {};
        g_unsaved = true;
        Repaint();
    }

    // ---------- saving ----------

    void SaveFailed(const KosMedia::SaveResult& result)
    {
        Notice(result.Error == KosMedia::SaveError::Write ? Fmt(T::SaveFailedWrite(), result.Code)
             : result.Error == KosMedia::SaveError::Verify ? std::wstring(T::SaveFailedVerify()) : Fmt(T::SaveFailedMove(), result.Code), true);
    }

    /// The file's bytes and what they carry, read again from the disk after a save that replaced it.
    bool ReadAgain(const std::wstring& path)
    {
        auto bytes = std::make_shared<std::vector<uint8_t>>();
        if (ReadWhole(path, *bytes) != OpenError::None) return false;
        g_shown.Meta = Scan(bytes->data(), bytes->size());
        g_shown.Bytes = bytes;
        return true;
    }

    /// Saves the picture with its drawing: a copy beside the original (the main button), or over the original. In the original's
    /// format when Windows writes it whole, else as a PNG copy. The file is new: the color profile is all it has of the original.
    void SaveDrawing(bool replace)
    {
        CommitText();
        if (g_canvas.Empty() || !g_shown.Bytes) return;
        bool same = false;
        const SaveFormat format = SaveFormatFor(g_shown.Meta.Format, same);
        if (replace && !same) return;
        // as in StripMetadata below: a file that keeps a name ending that isn't a picture's is not written (a BMP's pixels are stored
        // as they are, so a program hidden in them would survive the save and lose its download mark)
        if (same && !ListedExtension(g_shown.Path)) { Notice(T::StripNotAPictureName(), true); return; }
        const int w = g_canvas.Width(), h = g_canvas.Height();
        std::vector<uint8_t> data;
        if (!Encode(g_canvas.Pixels(), w, h, g_shown.Pic.Alpha, format, g_shown.Bytes->data(), g_shown.Bytes->size(), data)) { Notice(T::SaveFailedEncode(), true); return; }
        const auto write = [&](const std::wstring& path, const std::wstring&) { return KosMedia::WriteNew(path, data.data(), data.size()); };
        // what is on the disk is what was encoded, it opens at the same size, and it carries no metadata
        const auto verify = [&](const std::wstring& path)
        {
            std::vector<uint8_t> back;
            Picture p;
            return ReadWhole(path, back) == OpenError::None && back == data && Decode(back.data(), back.size(), 0, p) == OpenError::None && p.Width == w && p.Height == h &&
                   !Scan(back.data(), back.size()).Removable();
        };
        const std::wstring original = g_shown.Path, extension = same ? ExtensionOf(original) : SaveExtension(format);
        const auto result = replace ? KosMedia::Replace(original, write, verify) : KosMedia::SaveCopy(original, T::SuffixEdited(), extension, write, verify);
        if (!result.Ok()) { SaveFailed(result); return; }
        g_unsaved = false;
        const std::wstring name = NameOf(result.Path);
        if (replace)
        {
            // the file is now the drawing: it is opened again as any file
            g_canvas.Clear();
            const bool drawing = g_drawing;
            OpenFile(original, true);
            if (drawing) EnterDrawing();
            Notice(Fmt(T::Replaced(), name.c_str()));
        }
        else
        {
            g_list.clear(); // the copy is in the folder now: the list is made again when it is needed
            Notice(Fmt(same ? T::SavedAs() : T::SavedDrawingAsPng(), name.c_str()));
        }
    }

    /// "Remove all metadata": the file without it (the picture's own bytes untouched), as a copy or over the original; then the
    /// file is read again from the disk and the notice says what that found.
    void StripMetadata(bool replace)
    {
        if (!g_shown.Bytes) return;
        // The result keeps the file's name ending and has no download mark (Zone.Identifier): a picture's bytes under a program's
        // name (".hta") would come out as a program Windows no longer warns about.
        if (!ListedExtension(g_shown.Path)) { Notice(T::StripNotAPictureName(), true); return; }
        std::vector<uint8_t> clean;
        if (Strip(g_shown.Bytes->data(), g_shown.Bytes->size(), clean) != StripResult::Ok) return; // the buttons are off then, with the reason beside them
        const auto write = [&](const std::wstring& path, const std::wstring&) { return KosMedia::WriteNew(path, clean.data(), clean.size()); };
        const auto verify = [&](const std::wstring& path)
        {
            std::vector<uint8_t> back;
            return ReadWhole(path, back) == OpenError::None && back == clean && !Scan(back.data(), back.size()).Removable();
        };
        const std::wstring original = g_shown.Path;
        const auto result = replace ? KosMedia::Replace(original, write, verify) : KosMedia::SaveCopy(original, T::SuffixNoMetadata(), ExtensionOf(original), write, verify);
        if (!result.Ok()) { SaveFailed(result); return; }
        // read again, from the disk, by the same code that reads any file: anything left is an error
        const std::wstring name = NameOf(result.Path);
        std::vector<uint8_t> again;
        MetaReport found;
        const bool read = ReadWhole(result.Path, again) == OpenError::None;
        if (read) found = Scan(again.data(), again.size());
        std::wstring left;
        for (const auto& item : found.Items) if (!item.Kept) left += (left.empty() ? L"" : L", ") + std::wstring(KindName(item.Kind));
        if (!read || found.Support != Support::Yes || again != clean) left = L"?";
        if (!left.empty()) Notice(Fmt(T::StrippedLeft(), name.c_str(), left.c_str()), true);
        else if (KosMedia::HasExtraStreams(result.Path)) Notice(Fmt(T::StrippedStream(), name.c_str()), true);
        else Notice(Fmt(T::StrippedClean(), name.c_str()));
        if (replace) ReadAgain(original); // the same picture: only what the panel lists changed
        else g_list.clear();
        Repaint();
    }

    // ---------- painting ----------

    void Fill(const D2D1_RECT_F& r, unsigned color, float radius = 0)
    {
        g_brush->SetColor(D2D1::ColorF(color));
        if (radius > 0) g_target->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), g_brush.get());
        else g_target->FillRectangle(r, g_brush.get());
    }

    void Words(const std::wstring& text, IDWriteTextFormat* format, const D2D1_RECT_F& r, unsigned color, DWRITE_TEXT_ALIGNMENT align = DWRITE_TEXT_ALIGNMENT_LEADING)
    {
        format->SetTextAlignment(align);
        g_brush->SetColor(D2D1::ColorF(color));
        g_target->DrawTextW(text.c_str(), static_cast<UINT32>(text.size()), format, r, g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP);
    }

    D2D1_SIZE_F Measure(const std::wstring& text, IDWriteTextFormat* format, float width)
    {
        com_ptr<IDWriteTextLayout> layout;
        DWRITE_TEXT_METRICS m{};
        if (SUCCEEDED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), format, width, 10000, layout.put()))) layout->GetMetrics(&m);
        return { std::ceil(m.widthIncludingTrailingWhitespace), std::ceil(m.height) };
    }

    /// Wrapped text; returns its height.
    float Paragraph(const std::wstring& text, IDWriteTextFormat* format, float x, float y, float width, unsigned color)
    {
        format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        const float height = Measure(text, format, width).height;
        Words(text, format, { x, y, x + width, y + height }, color);
        return height;
    }

    com_ptr<IDWriteTextFormat> Font(const wchar_t* family, float size, DWRITE_FONT_WEIGHT weight, bool centered = false)
    {
        com_ptr<IDWriteTextFormat> format;
        g_dw->CreateTextFormat(family, nullptr, weight, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"en-us", format.put());
        if (format && centered) { format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER); format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER); }
        return format;
    }

    void MakeFonts()
    {
        g_scale = GetDpiForWindow(g_window) / 96.0f;
        com_ptr<IDWriteFontCollection> fonts;
        UINT32 index = 0;
        BOOL fluent = FALSE;
        if (SUCCEEDED(g_dw->GetSystemFontCollection(fonts.put()))) fonts->FindFamilyName(L"Segoe Fluent Icons", &index, &fluent);
        g_text = Font(L"Segoe UI Variable Text", 14 * g_scale, DWRITE_FONT_WEIGHT_REGULAR);
        g_small = Font(L"Segoe UI Variable Text", 12 * g_scale, DWRITE_FONT_WEIGHT_REGULAR);
        g_bold = Font(L"Segoe UI Variable Text", 14 * g_scale, DWRITE_FONT_WEIGHT_BOLD);
        g_icons = Font(fluent ? L"Segoe Fluent Icons" : L"Segoe MDL2 Assets", 16 * g_scale, DWRITE_FONT_WEIGHT_REGULAR, true);
        g_notice = Font(L"Segoe UI Variable Text", 14, DWRITE_FONT_WEIGHT_REGULAR); // the notice is drawn in design units, scaled as a whole
        for (auto* format : { g_text.get(), g_small.get(), g_bold.get() }) if (format) format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
    }

    bool MakeTarget()
    {
        if (g_target) return true;
        // A target that draws through the window's DC, as KOS Start's and the bar's do: one that presents to the window by itself
        // (ID2D1HwndRenderTarget) shows nothing while Windows calls the window occluded (the monitor off, some remote sessions).
        const auto properties = D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_DEFAULT, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE), 96, 96);
        if (FAILED(g_d2d->CreateDCRenderTarget(&properties, g_target.put()))) return false;
        g_context = g_target.try_as<ID2D1DeviceContext>();
        g_target->CreateSolidColorBrush(D2D1::ColorF(Theme::Light), g_brush.put());
        MakeTiles();
        return g_brush != nullptr;
    }

    Button& Add(int id, const wchar_t* label, const wchar_t* tip, float& x, float y, float width, float height)
    {
        Button b;
        b.Id = id; b.Label = label; b.Tip = tip;
        b.Rect = { x, y, x + width, y + height };
        x += width + Px(4);
        g_buttons.push_back(std::move(b));
        return g_buttons.back();
    }

    Button& AddWords(int id, const wchar_t* label, const wchar_t* tip, float& x, float y, float height)
    {
        Button& b = Add(id, label, tip, x, y, Measure(label, g_text.get(), 4000).width + Px(24), height);
        b.Words = true;
        return b;
    }

    /// The reason "remove all metadata" is off for this file; empty when it can be done.
    std::wstring StripReason()
    {
        const MetaReport& m = g_shown.Meta;
        const wchar_t* format = FormatName(m.Format);
        switch (m.Support)
        {
            case Support::Yes: return m.Removable() ? L"" : T::StripNothing();
            case Support::NoMetadata: return Fmt(T::StripNoMetadata(), format);
            case Support::Damaged: return T::StripDamaged();
            default: return m.Format == Format::Jpeg || m.Format == Format::Png || m.Format == Format::Gif || m.Format == Format::Webp ? std::wstring(T::StripOddFile())
                          : m.Format == Format::Unknown ? std::wstring(T::StripOddFile()) : Fmt(T::StripUnsupported(), format);
        }
    }

    /// Where every button is, for this paint and for the mouse until the next one.
    void Layout()
    {
        g_buttons.clear();
        if (g_fullScreen) return;
        const float size = Px(36), y = Px(6);
        float x = Px(8);
        const bool picture = HasPicture(), whole = picture && !g_shown.Preview;
        if (g_drawing)
        {
            const struct { int Id; Tool Tool; const wchar_t* Glyph; const wchar_t* Tip; } tools[] = {
                { IdPen, Tool::Pen, L"\uE70F", T::Pen() }, { IdLine, Tool::Line, L"\uE738", T::Line() }, { IdArrow, Tool::Arrow, L"\uE72A", T::Arrow() }, { IdRectangle, Tool::Rectangle, L"\uE739", T::Rectangle() },
                { IdMarker, Tool::Marker, L"\uE7E6", T::Marker() }, { IdText, Tool::Text, L"\uE8D2", T::TextTool() }, { IdEraser, Tool::Eraser, L"\uE75C", T::Eraser() } };
            for (const auto& t : tools) Add(t.Id, t.Glyph, t.Tip, x, y, size, size).On = g_tool == t.Tool;
            x += Px(8);
            for (int i = 0; i < 6; i++)
            {
                Button& b = Add(IdColor + i, L"", T::Color(), x, y, Px(28), size);
                b.Swatch = i; b.On = g_color == i;
            }
            x += Px(8);
            Add(IdUndo, L"\uE7A7", T::Undo(), x, y, size, size).Enabled = g_typing || !g_canvas.Marks().empty();
            x += Px(8);
            bool same = false;
            SaveFormatFor(g_shown.Meta.Format, same);
            const bool marks = !g_canvas.Marks().empty() || (g_typing && !g_mark.Text.empty());
            Button& copy = AddWords(IdSaveCopy, T::SaveCopy(), T::SaveCopyTip(), x, y, size);
            copy.Primary = true; copy.Enabled = marks;
            Button& replace = AddWords(IdReplace, T::Replace(), same ? T::Replace() : T::ReplaceOffFormat(), x, y, size);
            replace.Enabled = marks && same;
            AddWords(IdDone, T::Done(), T::DoneTip(), x, y, size);
            return;
        }
        Add(IdOpen, L"\uE8E5", T::Open(), x, y, size, size);
        Add(IdPrevious, L"\uE76B", T::Previous(), x, y, size, size).Enabled = !g_shown.Path.empty();
        Add(IdNext, L"\uE76C", T::Next(), x, y, size, size).Enabled = !g_shown.Path.empty();
        x += Px(8);
        Add(IdFit, L"\uE9A6", T::Fit(), x, y, size, size).Enabled = picture;
        Button& real = Add(IdReal, L"1:1", T::RealSize(), x, y, size, size);
        real.Words = true; real.Enabled = picture;
        Add(IdRotate, L"\uE7AD", g_unsaved ? T::RotateOff() : T::Rotate(), x, y, size, size).Enabled = picture && !g_unsaved;
        x += Px(8);
        Add(IdDraw, L"\uE70F", T::DrawMode(), x, y, size, size).Enabled = whole;
        Add(IdInfo, L"\uE946", T::Info(), x, y, size, size).On = g_info;
        x += Px(8);
        Add(IdCopy, L"\uE8C8", T::Copy(), x, y, size, size).Enabled = whole;
        Add(IdFolder, L"\uE838", T::ShowInFolder(), x, y, size, size).Enabled = !g_shown.Path.empty();
        Add(IdDelete, L"\uE74D", T::Delete(), x, y, size, size).Enabled = !g_shown.Path.empty() && g_shown.Error != OpenError::NotFound;
        x += Px(8);
        Add(IdFull, L"\uE740", T::FullScreen(), x, y, size, size);
    }

    void PaintButtons()
    {
        for (const Button& b : g_buttons)
        {
            const bool hot = b.Enabled && (g_hover == b.Id || g_pressed == b.Id);
            if (b.Swatch >= 0)
            {
                // a color: a square of it, with a frame when it is the chosen one
                const float cx = (b.Rect.left + b.Rect.right) / 2, cy = (b.Rect.top + b.Rect.bottom) / 2, half = Px(9);
                if (b.On || hot) Fill({ cx - half - Px(4), cy - half - Px(4), cx + half + Px(4), cy + half + Px(4) }, b.On ? Theme::Light : Theme::S2, Px(6));
                if (b.On) Fill({ cx - half - Px(2), cy - half - Px(2), cx + half + Px(2), cy + half + Px(2) }, Theme::S1, Px(5));
                Fill({ cx - half, cy - half, cx + half, cy + half }, Palette[b.Swatch], Px(4));
                continue;
            }
            const unsigned back = b.Primary && b.Enabled ? Theme::Light : (hot || b.On) ? Theme::S2 : b.Words && b.Id != IdReal ? Theme::S2 : Theme::S1;
            if (b.Primary || hot || b.On || (b.Words && b.Id != IdReal)) Fill(b.Rect, back, Px(6));
            if (b.Primary && hot) { g_brush->SetColor(D2D1::ColorF(Theme::Dark, 0.12f)); g_target->FillRoundedRectangle(D2D1::RoundedRect(b.Rect, Px(6), Px(6)), g_brush.get()); }
            const unsigned ink = !b.Enabled ? Theme::S3 : b.Primary ? Theme::Dark : Theme::Light;
            if (b.Words)
            {
                const float h = Measure(b.Label, g_text.get(), 4000).height;
                Words(b.Label, g_text.get(), { b.Rect.left, (b.Rect.top + b.Rect.bottom - h) / 2, b.Rect.right, b.Rect.bottom }, ink, DWRITE_TEXT_ALIGNMENT_CENTER);
            }
            else Words(b.Label, g_icons.get(), b.Rect, ink, DWRITE_TEXT_ALIGNMENT_CENTER);
        }
        // the keyboard's frame, a little outside the button so it shows around the light one too
        for (const Button& b : g_buttons)
            if (b.Id == g_focus && b.Enabled)
            {
                g_brush->SetColor(D2D1::ColorF(Theme::Light));
                g_target->DrawRoundedRectangle(D2D1::RoundedRect({ b.Rect.left - Px(3), b.Rect.top - Px(3), b.Rect.right + Px(3), b.Rect.bottom + Px(3) }, Px(8), Px(8)), g_brush.get(), Px(2));
            }
    }

    std::wstring Bytes(uint64_t bytes)
    {
        if (bytes < 1024) return Fmt(T::InfoBytes(), std::to_wstring(bytes).c_str());
        return bytes < 1024 * 1024 ? Fmt(T::InfoKB(), bytes / 1024.0) : Fmt(T::InfoMB(), bytes / (1024.0 * 1024.0));
    }

    /// One line of the metadata list: what it is, and what the file says.
    void MetaLine(const MetaItem& item, std::wstring& label, std::wstring& value)
    {
        const T::Pair* names[] = { &T::MetaExif, &T::MetaCamera, &T::MetaDate, &T::MetaGps, &T::MetaSoftware, &T::MetaAuthor, &T::MetaThumbnail, &T::MetaOrientation, &T::MetaProfile,
                                   &T::MetaXmp, &T::MetaIptc, &T::MetaComment, &T::MetaText, &T::MetaTime, &T::MetaTrailing, &T::MetaOther };
        label = (*names[static_cast<int>(item.Kind)])();
        if (item.Kept) label = Fmt(T::MetaStays(), label.c_str());
        value = item.Kind == MetaKind::Exif && !item.Value.empty() ? Fmt(T::MetaExifFields(), item.Value.c_str())
              : item.Kind == MetaKind::Gps && item.Value.empty() ? std::wstring(T::MetaGpsPresent()) : item.Value;
        if (item.Bytes > 0) value += (value.empty() ? L"" : L" \u00B7 ") + Bytes(item.Bytes);
    }

    void PaintPanel()
    {
        const float width = PanelWidth();
        if (width <= 0) return;
        const auto c = Client();
        const float left = c.width - width, top = BarHeight(), pad = Px(16), inner = width - pad * 2;
        Fill({ left, top, c.width, c.height }, Theme::S1);
        g_target->PushAxisAlignedClip({ left, top, c.width, c.height }, D2D1_ANTIALIAS_MODE_ALIASED);
        float y = top + pad - g_infoScroll;
        const auto row = [&](const wchar_t* label, const std::wstring& value)
        {
            y += Paragraph(label, g_small.get(), left + pad, y, inner, Theme::S3) + Px(2);
            y += Paragraph(value, g_text.get(), left + pad, y, inner, Theme::Light) + Px(10);
        };
        y += Paragraph(T::InfoTitle(), g_bold.get(), left + pad, y, inner, Theme::Light) + Px(12);
        if (!g_shown.Path.empty())
        {
            row(T::InfoName(), NameOf(g_shown.Path));
            row(T::InfoFolder(), FolderOf(g_shown.Path));
            if (g_shown.FullWidth > 0)
            {
                int w, h;
                OrientedSize(ComposeOrientation(g_shown.Meta.Orientation, g_shown.Turns), g_shown.FullWidth, g_shown.FullHeight, w, h);
                row(T::InfoSize(), Fmt(T::InfoPixels(), w, h));
            }
            if (g_shown.Bytes)
            {
                const wchar_t* format = FormatName(g_shown.Meta.Format);
                row(T::InfoFormat(), g_animation ? Fmt(T::InfoFrames(), format, g_animation->Frames()) : std::wstring(format));
                row(T::InfoFile(), Bytes(g_shown.Bytes->size()));
                y += Px(6);
                y += Paragraph(T::Metadata(), g_bold.get(), left + pad, y, inner, Theme::Light) + Px(10);
                // the two buttons, or the reason there are none
                const std::wstring reason = StripReason();
                if (reason.empty())
                {
                    float x = left + pad;
                    Button& copy = AddWords(IdStripCopy, T::StripCopy(), T::StripCopy(), x, y, Px(36));
                    copy.Primary = true;
                    copy.Rect.right = left + pad + inner;
                    y += Px(36) + Px(8);
                    x = left + pad;
                    AddWords(IdStripReplace, T::StripReplace(), T::StripReplace(), x, y, Px(36)).Rect.right = left + pad + inner;
                    y += Px(36) + Px(10);
                    y += Paragraph(T::StripKeeps(), g_small.get(), left + pad, y, inner, Theme::S3) + Px(14);
                }
                else y += Paragraph(reason, g_small.get(), left + pad, y, inner, Theme::S3) + Px(14);
                if (g_shown.Meta.Items.empty() && g_shown.Meta.Support != Support::Damaged) y += Paragraph(T::MetaNone(), g_text.get(), left + pad, y, inner, Theme::S3) + Px(10);
                for (const MetaItem& item : g_shown.Meta.Items)
                {
                    std::wstring label, value;
                    MetaLine(item, label, value);
                    y += Paragraph(label, g_small.get(), left + pad, y, inner, Theme::S3) + Px(2);
                    if (!value.empty()) y += Paragraph(value, g_text.get(), left + pad, y, inner, Theme::Light);
                    y += Px(10);
                }
                if (g_shown.Meta.MoreItems > 0) y += Paragraph(Fmt(T::MetaMore(), static_cast<unsigned>(g_shown.Meta.MoreItems)), g_small.get(), left + pad, y, inner, Theme::S3) + Px(10);
            }
        }
        // the app's one option, under whatever the file had to say
        y += Px(6);
        y += Paragraph(T::Options(), g_bold.get(), left + pad, y, inner, Theme::Light) + Px(10);
        float x = left + pad;
        const wchar_t* option = g_withoutAdmin ? T::WithoutAdminOn() : T::WithoutAdminOff();
        Button& withoutAdmin = AddWords(IdWithoutAdmin, option, option, x, y, Px(36));
        withoutAdmin.On = g_withoutAdmin;
        withoutAdmin.Rect.right = left + pad + inner;
        y += Px(36) + Px(10);
        y += Paragraph(T::WithoutAdminNote(), g_small.get(), left + pad, y, inner, Theme::S3) + Px(14);
        g_infoHeight = y + g_infoScroll - top + pad;
        g_target->PopAxisAlignedClip();
    }

    void PaintPicture()
    {
        const auto v = Viewport();
        const Source s = Pixels();
        if (g_tiles.empty() || s.Width <= 0) return;
        int w, h;
        PictureSize(w, h);
        float m[6];
        const int orientation = Orientation();
        int storedW = w, storedH = h;
        if (orientation >= 5) std::swap(storedW, storedH);
        OrientMatrix(orientation, storedW, storedH, m);
        // the bitmap's pixels (a smaller copy while the whole picture decodes) to the stored picture's, turned, then to the window
        const auto transform = D2D1::Matrix3x2F::Scale(static_cast<float>(storedW) / s.Width, static_cast<float>(storedH) / s.Height) * D2D1::Matrix3x2F(m[0], m[1], m[2], m[3], m[4], m[5]) *
                               D2D1::Matrix3x2F::Scale(g_view.Scale, g_view.Scale) * D2D1::Matrix3x2F::Translation(v.left + std::round(g_view.X), v.top + std::round(g_view.Y));
        g_target->PushAxisAlignedClip(v, D2D1_ANTIALIAS_MODE_ALIASED);
        if (g_shown.Pic.Alpha) Fill({ v.left + g_view.X, v.top + g_view.Y, v.left + g_view.X + w * g_view.Scale, v.top + g_view.Y + h * g_view.Scale }, Theme::S2); // what is see-through shows this
        g_target->SetTransform(transform);
        const float shown = g_view.Scale * storedW / s.Width; // window pixels per bitmap pixel
        for (const Tile& tile : g_tiles)
        {
            const D2D1_RECT_F to{ static_cast<float>(tile.X), static_cast<float>(tile.Y), static_cast<float>(tile.X + tile.Width), static_cast<float>(tile.Y + tile.Height) };
            // made smaller: every pixel counts in the result; at its own size or a little over: smooth; well over: the pixels themselves
            if (g_context) g_context->DrawBitmap(tile.Bitmap.get(), &to, 1, shown < 1 ? D2D1_INTERPOLATION_MODE_HIGH_QUALITY_CUBIC : shown >= 4 ? D2D1_INTERPOLATION_MODE_NEAREST_NEIGHBOR : D2D1_INTERPOLATION_MODE_LINEAR);
            else g_target->DrawBitmap(tile.Bitmap.get(), to, 1, shown >= 4 ? D2D1_BITMAP_INTERPOLATION_MODE_NEAREST_NEIGHBOR : D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
        }
        g_target->SetTransform(D2D1::Matrix3x2F::Scale(g_view.Scale, g_view.Scale) * D2D1::Matrix3x2F::Translation(v.left + std::round(g_view.X), v.top + std::round(g_view.Y)));
        if (g_drawing && !g_mark.Points.empty())
        {
            // what isn't in the picture's pixels yet: the shape being dragged, the text being typed (the picture gets them when they are done)
            const float thick = static_cast<float>(Thickness(g_mark.Tool, g_mark.Scale));
            const auto at = [](Point p) { return D2D1::Point2F(p.X + 0.5f, p.Y + 0.5f); };
            g_brush->SetColor(D2D1::ColorF(g_mark.Color));
            const Point a = g_mark.Points.front(), b = g_mark.Points.back();
            if (g_dragging && !g_stroke && g_mark.Points.size() == 2)
            {
                if (g_mark.Tool == Tool::Rectangle)
                    g_target->DrawRectangle({ (std::min)(a.X, b.X) + 0.5f, (std::min)(a.Y, b.Y) + 0.5f, (std::max)(a.X, b.X) + 0.5f, (std::max)(a.Y, b.Y) + 0.5f }, g_brush.get(), thick);
                else g_target->DrawLine(at(a), at(b), g_brush.get(), thick);
                if (g_mark.Tool == Tool::Arrow)
                    for (const int side : { -1, 1 }) g_target->DrawLine(at(b), at(Head(a, b, side, Scaled(ArrowHead, g_mark.Scale))), g_brush.get(), thick);
            }
            else if (g_typing)
            {
                const auto font = Font(L"Segoe UI", static_cast<float>(Scaled(TextHeight, g_mark.Scale)), DWRITE_FONT_WEIGHT_SEMI_BOLD);
                const std::wstring text = g_mark.Text + L"|";
                if (font) g_target->DrawTextW(text.c_str(), static_cast<UINT32>(text.size()), font.get(), { static_cast<float>(a.X), static_cast<float>(a.Y), static_cast<float>(w), static_cast<float>(h) }, g_brush.get(), D2D1_DRAW_TEXT_OPTIONS_CLIP);
            }
        }
        g_target->SetTransform(D2D1::Matrix3x2F::Identity());
        g_target->PopAxisAlignedClip();
    }

    void Paint(HDC dc)
    {
        RECT all;
        GetClientRect(g_window, &all);
        if (!MakeTarget() || FAILED(g_target->BindDC(dc, &all))) return;
        g_target->BeginDraw();
        g_target->Clear(D2D1::ColorF(Theme::Dark));
        const auto c = Client();
        const auto v = Viewport();
        Layout();
        if (HasPicture()) PaintPicture();
        if (!HasPicture() || g_tiles.empty())
        {
            const std::wstring text = g_shown.Path.empty() ? std::wstring(T::Empty()) : ErrorText();
            const float width = (std::min)(Px(520), v.right - v.left - Px(32));
            const auto size = Measure(text, g_text.get(), width);
            Words(text, g_text.get(), { (v.left + v.right - width) / 2, (v.top + v.bottom - size.height) / 2, (v.left + v.right + width) / 2, v.bottom }, g_shown.Path.empty() ? Theme::S3 : Theme::Light, DWRITE_TEXT_ALIGNMENT_CENTER);
        }
        if (!g_fullScreen)
        {
            Fill({ 0, 0, c.width, BarHeight() }, Theme::S1);
            PaintPanel();
            PaintButtons();
            const int at = ListIndex();
            if (!g_drawing && at >= 0 && g_list.size() > 1)
            {
                const float right = c.width - Px(16), from = g_buttons.empty() ? 0 : g_buttons.back().Rect.right + Px(8);
                const std::wstring position = Fmt(T::Position(), at + 1, static_cast<int>(g_list.size()));
                const float h = Measure(position, g_small.get(), 4000).height;
                if (right > from) Words(position, g_small.get(), { from, (BarHeight() - h) / 2, right, BarHeight() }, Theme::S3, DWRITE_TEXT_ALIGNMENT_TRAILING);
            }
        }
        if (g_toast.Visible())
        {
            g_target->SetTransform(D2D1::Matrix3x2F::Scale(g_scale, g_scale));
            KosMedia::DrawToast(g_target.get(), g_dw.get(), g_notice.get(), g_brush.get(), g_toast, { c.width / g_scale, c.height / g_scale });
            g_target->SetTransform(D2D1::Matrix3x2F::Identity());
        }
        if (g_target->EndDraw() == D2DERR_RECREATE_TARGET)
        {
            // the graphics device went away (a driver update, a remote session): everything made on it is made again at the next paint
            g_tiles.clear();
            g_brush = nullptr; g_context = nullptr; g_target = nullptr;
            Repaint();
        }
    }

    // ---------- input ----------

    int ButtonAt(int x, int y)
    {
        for (const Button& b : g_buttons)
            if (x >= b.Rect.left && x < b.Rect.right && y >= b.Rect.top && y < b.Rect.bottom) return b.Enabled ? b.Id : IdNone;
        return IdNone;
    }

    const Button* ButtonOf(int id, bool evenDisabled = false)
    {
        for (const Button& b : g_buttons) if (b.Id == id && (b.Enabled || evenDisabled)) return &b;
        return nullptr;
    }

    void HideTip()
    {
        KillTimer(g_window, TimerTip);
        TOOLINFOW tool{ sizeof tool, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_window, reinterpret_cast<UINT_PTR>(g_window) };
        SendMessageW(g_tip, TTM_TRACKACTIVATE, FALSE, reinterpret_cast<LPARAM>(&tool));
        g_tipFor = IdNone;
    }

    /// The tip of the button under the mouse, disabled ones too (a disabled button's tip says why).
    void ShowTip()
    {
        POINT mouse;
        GetCursorPos(&mouse);
        ScreenToClient(g_window, &mouse);
        for (const Button& b : g_buttons)
            if (mouse.x >= b.Rect.left && mouse.x < b.Rect.right && mouse.y >= b.Rect.top && mouse.y < b.Rect.bottom && !b.Tip.empty())
            {
                TOOLINFOW tool{ sizeof tool, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_window, reinterpret_cast<UINT_PTR>(g_window) };
                std::wstring tip = b.Tip;
                tool.lpszText = tip.data();
                POINT under{ static_cast<LONG>(b.Rect.left), static_cast<LONG>(b.Rect.bottom + Px(6)) };
                ClientToScreen(g_window, &under);
                SendMessageW(g_tip, TTM_SETMAXTIPWIDTH, 0, static_cast<LPARAM>(Px(360)));
                SendMessageW(g_tip, TTM_UPDATETIPTEXTW, 0, reinterpret_cast<LPARAM>(&tool));
                SendMessageW(g_tip, TTM_TRACKPOSITION, 0, MAKELPARAM(under.x, under.y));
                SendMessageW(g_tip, TTM_TRACKACTIVATE, TRUE, reinterpret_cast<LPARAM>(&tool));
                g_tipFor = b.Id;
                return;
            }
    }

    void Press(int id)
    {
        if (id >= IdColor && id < IdColor + 6)
        {
            g_color = id - IdColor;
            if (g_typing) g_mark.Color = Palette[g_color];
            Repaint();
            return;
        }
        const auto tool = [](Tool t) { if (g_tool != t) CommitText(); g_tool = t; Repaint(); };
        switch (id)
        {
            case IdOpen: OpenDialog(); break;
            case IdPrevious: Step(-1); break;
            case IdNext: Step(1); break;
            case IdFit: g_fit = true; Refit(); Repaint(); break;
            case IdReal:
            {
                const auto v = Viewport();
                if (HasPicture()) ZoomBy(1 / g_view.Scale, (v.left + v.right) / 2, (v.top + v.bottom) / 2);
                break;
            }
            case IdRotate: Rotate(); break;
            case IdDraw: if (g_drawing) LeaveDrawing(); else EnterDrawing(); break;
            case IdInfo: g_info = !g_info; Refit(); Repaint(); break;
            case IdCopy: CopyPicture(); break;
            case IdFolder: ShowInFolder(); break;
            case IdDelete: DeleteShown(); break;
            case IdFull: ToggleFullScreen(); break;
            case IdPen: tool(Tool::Pen); break;
            case IdLine: tool(Tool::Line); break;
            case IdArrow: tool(Tool::Arrow); break;
            case IdRectangle: tool(Tool::Rectangle); break;
            case IdMarker: tool(Tool::Marker); break;
            case IdText: tool(Tool::Text); break;
            case IdEraser: tool(Tool::Eraser); break;
            case IdUndo: UndoMark(); break;
            case IdSaveCopy: SaveDrawing(false); break;
            case IdReplace: SaveDrawing(true); break;
            case IdDone: LeaveDrawing(); break;
            case IdStripCopy: StripMetadata(false); break;
            case IdStripReplace: StripMetadata(true); break;
            case IdWithoutAdmin: if (KosMedia::SetOpenWithoutAdmin(!g_withoutAdmin)) g_withoutAdmin = !g_withoutAdmin; Repaint(); break;
            default: break;
        }
    }

    bool InViewport(int x, int y)
    {
        const auto v = Viewport();
        return x >= v.left && x < v.right && y >= v.top && y < v.bottom;
    }

    /// Tab and Shift+Tab: the next button that can be pressed gets the keyboard's frame (Enter or Space presses it).
    void FocusNext(int step)
    {
        const int count = static_cast<int>(g_buttons.size());
        int at = -1;
        for (int i = 0; i < count; i++) if (g_buttons[i].Id == g_focus) at = i;
        if (at < 0 && step < 0) at = 0;
        for (int i = 1; i <= count; i++)
        {
            const Button& b = g_buttons[((at + step * i) % count + count) % count];
            if (!b.Enabled) continue;
            g_focus = b.Id;
            // a button of the info panel that is scrolled out of sight comes into it
            if (b.Rect.bottom > Client().height) g_infoScroll += b.Rect.bottom - Client().height + Px(16);
            else if (b.Id >= IdStripCopy && b.Rect.top < BarHeight()) g_infoScroll = (std::max)(0.0f, g_infoScroll - (BarHeight() - b.Rect.top) - Px(16));
            Repaint();
            return;
        }
    }

    void Key(WPARAM key)
    {
        const bool control = GetKeyState(VK_CONTROL) < 0;
        if (g_typing)
        {
            // while text is typed the keys are the text's (letters arrive as WM_CHAR)
            if (key == VK_RETURN) CommitText();
            else if (key == VK_ESCAPE) { g_typing = false; g_mark = {}; Repaint(); }
            return;
        }
        const auto press = [](int id) { if (ButtonOf(id)) Press(id); };
        switch (key)
        {
            case VK_ESCAPE: if (g_drawing) LeaveDrawing(); else if (g_fullScreen) ToggleFullScreen(); break;
            case VK_F11: ToggleFullScreen(); break;
            case VK_TAB: FocusNext(GetKeyState(VK_SHIFT) < 0 ? -1 : 1); break;
            case VK_RETURN: case VK_SPACE: press(g_focus); break;
            case 'O': if (control && !g_drawing) OpenDialog(); break;
            case 'Z': if (control && g_drawing) UndoMark(); break;
            case 'S': if (control && g_drawing) press(IdSaveCopy); break;
            case 'C':
                if (control) { if (HasPicture() && !g_shown.Preview) CopyPicture(); }
                else if (g_drawing) Press(IdColor + (g_color + 1) % 6); // the next color
                break;
            case '0': case VK_NUMPAD0: g_fit = true; Refit(); Repaint(); break;
            case '1': case VK_NUMPAD1: Press(IdReal); break;
            default:
                if (g_drawing)
                {
                    // the tools' keys (the tips name them); the viewer's keys (Del, the arrows) do nothing here
                    const int tools[][2] = { { 'P', IdPen }, { 'L', IdLine }, { 'A', IdArrow }, { 'R', IdRectangle }, { 'M', IdMarker }, { 'T', IdText }, { 'E', IdEraser } };
                    for (const auto& tool : tools) if (key == static_cast<WPARAM>(tool[0]) && !control) Press(tool[1]);
                    break;
                }
                switch (key)
                {
                    case VK_LEFT: Step(-1); break;
                    case VK_RIGHT: Step(1); break;
                    case VK_DELETE: DeleteShown(); break;
                    case 'R': Rotate(); break;
                    case 'D': press(IdDraw); break;
                    case 'I': g_info = !g_info; Refit(); Repaint(); break;
                    default: break;
                }
        }
    }

    LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        if (g_closing && message != WM_TIMER && message != WM_PAINT && message != WM_DESTROY) return DefWindowProcW(window, message, wParam, lParam);
        const int x = GET_X_LPARAM(lParam), y = GET_Y_LPARAM(lParam);
        switch (message)
        {
            case WM_PAINT:
            {
                PAINTSTRUCT paint;
                BeginPaint(window, &paint);
                Paint(paint.hdc);
                EndPaint(window, &paint);
                return 0;
            }
            case WM_ERASEBKGND: return 1;
            case WM_SIZE:
                Refit();
                Repaint();
                return 0;
            case WM_DPICHANGED:
            {
                const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
                MakeFonts();
                SetWindowPos(window, nullptr, suggested->left, suggested->top, suggested->right - suggested->left, suggested->bottom - suggested->top, SWP_NOZORDER | SWP_NOACTIVATE);
                return 0;
            }
            case WM_GETMINMAXINFO:
                reinterpret_cast<MINMAXINFO*>(lParam)->ptMinTrackSize = { static_cast<LONG>(Px(560)), static_cast<LONG>(Px(400)) };
                return 0;
            case WM_TIMER:
                if (wParam == TimerToast) { if (!g_toast.Visible()) { KillTimer(window, TimerToast); Repaint(); } }
                else if (wParam == TimerTip) { KillTimer(window, TimerTip); ShowTip(); }
                else if (wParam == TimerClose) DestroyWindow(window);
                else if (wParam == TimerFrame && g_animation)
                {
                    const unsigned delay = g_animation->Next();
                    if (!delay || g_shown.Pic.Pixels.size() != static_cast<size_t>(g_animation->Width()) * g_animation->Height()) { KillTimer(window, TimerFrame); return 0; }
                    memcpy(g_shown.Pic.Pixels.data(), g_animation->Pixels(), g_shown.Pic.Pixels.size() * 4);
                    UpdateTiles({ 0, 0, g_shown.Pic.Width, g_shown.Pic.Height });
                    SetTimer(window, TimerFrame, delay, nullptr);
                }
                return 0;
            case WM_APP_DECODED:
            {
                std::unique_ptr<Decoded> decoded(reinterpret_cast<Decoded*>(lParam));
                if (wParam != g_generation || !g_shown.Preview) return 0; // for a file that isn't on screen anymore
                g_shown.Preview = false;
                g_shown.Error = decoded->Error;
                g_shown.Pic = std::move(decoded->Pic);
                if (g_shown.Error != OpenError::None) std::vector<uint32_t>().swap(g_shown.Pic.Pixels);
                MakeTiles();
                Refit();
                Repaint();
                return 0;
            }
            case WM_APP_LIST: BuildList(); Repaint(); return 0;
            case WM_DROPFILES:
            {
                wchar_t path[MAX_PATH * 2];
                const HDROP drop = reinterpret_cast<HDROP>(wParam);
                if (DragQueryFileW(drop, 0, path, ARRAYSIZE(path))) OpenFile(path);
                DragFinish(drop);
                SetForegroundWindow(window);
                return 0;
            }
            case WM_MOUSEMOVE:
            {
                TRACKMOUSEEVENT track{ sizeof track, TME_LEAVE, window, 0 };
                TrackMouseEvent(&track);
                if (g_panning)
                {
                    g_view.X += x - g_panFrom.x; g_view.Y += y - g_panFrom.y;
                    g_panFrom = { x, y };
                    g_fit = false;
                    Refit();
                    Repaint();
                    return 0;
                }
                if (g_dragging) { DrawMove(x, y); return 0; }
                const int over = ButtonAt(x, y);
                if (over != g_hover) { g_hover = over; Repaint(); }
                // the tip follows the button under the mouse, disabled or not
                int under = IdNone;
                for (const Button& b : g_buttons) if (x >= b.Rect.left && x < b.Rect.right && y >= b.Rect.top && y < b.Rect.bottom) under = b.Id;
                if (under != g_tipFor) { HideTip(); if (under != IdNone) { g_tipFor = under; SetTimer(window, TimerTip, 500, nullptr); } }
                return 0;
            }
            case WM_MOUSELEAVE:
                HideTip();
                if (g_hover != IdNone) { g_hover = IdNone; Repaint(); }
                return 0;
            case WM_LBUTTONDOWN:
                HideTip();
                SetFocus(window);
                g_focus = IdNone; // the frame is the keyboard's
                g_pressed = ButtonAt(x, y);
                if (g_pressed != IdNone) { SetCapture(window); Repaint(); return 0; }
                if (!InViewport(x, y) || !HasPicture()) return 0;
                if (g_drawing) DrawDown(x, y);
                else { g_panning = true; g_panFrom = { x, y }; SetCapture(window); }
                return 0;
            case WM_RBUTTONDOWN: case WM_MBUTTONDOWN:
                // in the drawing mode the left button draws: the other two move the picture
                if (InViewport(x, y) && HasPicture() && !g_dragging) { g_panning = true; g_panFrom = { x, y }; SetCapture(window); }
                return 0;
            case WM_RBUTTONUP: case WM_MBUTTONUP:
                if (g_panning) { g_panning = false; ReleaseCapture(); }
                return 0;
            case WM_LBUTTONUP:
                if (g_pressed != IdNone)
                {
                    const int pressed = g_pressed;
                    g_pressed = IdNone;
                    ReleaseCapture();
                    Repaint();
                    if (ButtonAt(x, y) == pressed) Press(pressed);
                    return 0;
                }
                if (g_panning) { g_panning = false; ReleaseCapture(); }
                DrawUp();
                return 0;
            case WM_CAPTURECHANGED:
                g_panning = false;
                if (g_dragging && reinterpret_cast<HWND>(lParam) != window) DrawUp();
                return 0;
            case WM_LBUTTONDBLCLK:
                if (!g_drawing && InViewport(x, y) && HasPicture() && ButtonAt(x, y) == IdNone)
                {
                    // between the fit and the real size, around the point clicked
                    if (g_view.Scale < 1) ZoomBy(1 / g_view.Scale, static_cast<float>(x), static_cast<float>(y));
                    else { g_fit = true; Refit(); Repaint(); }
                }
                return 0;
            case WM_MOUSEWHEEL:
            {
                POINT at{ x, y };
                ScreenToClient(window, &at);
                const float notches = GET_WHEEL_DELTA_WPARAM(wParam) / static_cast<float>(WHEEL_DELTA);
                if (PanelWidth() > 0 && at.x >= Client().width - PanelWidth())
                {
                    g_infoScroll = (std::max)(0.0f, (std::min)(g_infoScroll - notches * Px(60), g_infoHeight - (Client().height - BarHeight())));
                    Repaint();
                }
                else if (InViewport(at.x, at.y)) ZoomBy(std::pow(1.2f, notches), static_cast<float>(at.x), static_cast<float>(at.y));
                return 0;
            }
            case WM_CHAR:
                if (g_typing)
                {
                    if (wParam == VK_BACK) { if (!g_mark.Text.empty()) g_mark.Text.pop_back(); }
                    else if (wParam >= 0x20 && wParam != 0x7F && g_mark.Text.size() < 2000) g_mark.Text.push_back(static_cast<wchar_t>(wParam));
                    Repaint();
                }
                return 0;
            case WM_KEYDOWN:
                if (wParam == VK_DELETE && (lParam & (1 << 30))) return 0; // Del held down: one file, not the folder
                Key(wParam);
                return 0;
            case WM_CLOSE:
                if (g_unsaved && !g_canvas.Empty())
                {
                    // nothing asks: the notice says the drawing is gone, stays a moment, and the window closes
                    g_closing = true;
                    Notice(Fmt(T::Discarded(), NameOf(g_shown.Path).c_str()));
                    SetTimer(window, TimerClose, 1500, nullptr);
                    return 0;
                }
                DestroyWindow(window);
                return 0;
            case WM_DESTROY: PostQuitMessage(0); return 0;
            default: return DefWindowProcW(window, message, wParam, lParam);
        }
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int show)
{
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE))) return 1;
    // KOS Setup, the KOS image's first boot and /publish, as an administrator: tell Windows what KOS Photos opens, or take that back
    // (Register.h). Without the rights nothing is asked for: it fails, and the exit code says so.
    if (const int verb = KosPhotos::Verb(GetCommandLineW())) // --register or --unregister, read as arguments (Register.h says why)
    {
        wchar_t exe[MAX_PATH * 2] = L"";
        PWSTR programs = nullptr;
        const DWORD length = GetModuleFileNameW(nullptr, exe, ARRAYSIZE(exe));
        bool ok = length > 0 && length < ARRAYSIZE(exe) && SUCCEEDED(SHGetKnownFolderPath(FOLDERID_CommonPrograms, 0, nullptr, &programs));
        if (ok) ok = verb == 1 ? Register(HKEY_LOCAL_MACHINE, exe, programs) : Unregister(HKEY_LOCAL_MACHINE, programs);
        CoTaskMemFree(programs);
        return ok ? 0 : 1;
    }
    // The option, off unless the user turned it on: the app starts again without administrator rights and that process opens the file.
    if (KosMedia::LeaveAdmin()) return 0;
    g_withoutAdmin = KosMedia::OpenWithoutAdmin();
    ReadLanguage();
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, g_d2d.put())) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(g_dw.put())))) return 1;

    WNDCLASSEXW windowClass{ sizeof windowClass };
    windowClass.style = CS_DBLCLKS;
    windowClass.lpfnWndProc = WindowProc;
    windowClass.hInstance = instance;
    windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    windowClass.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    windowClass.hbrBackground = static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));
    windowClass.lpszClassName = L"KosPhotos";
    if (!RegisterClassExW(&windowClass)) return 1;
    g_window = CreateWindowExW(WS_EX_ACCEPTFILES, windowClass.lpszClassName, T::AppName(), WS_OVERLAPPEDWINDOW, CW_USEDEFAULT, CW_USEDEFAULT, 0, 0, nullptr, nullptr, instance, nullptr);
    if (!g_window) return 1;
    const BOOL dark = TRUE;
    DwmSetWindowAttribute(g_window, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
    MakeFonts();
    SetWindowPos(g_window, nullptr, 0, 0, static_cast<int>(Px(1100)), static_cast<int>(Px(760)), SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    g_tip = CreateWindowExW(WS_EX_TOPMOST, TOOLTIPS_CLASSW, nullptr, TTS_NOPREFIX | TTS_ALWAYSTIP, 0, 0, 0, 0, g_window, nullptr, instance, nullptr);
    TOOLINFOW tool{ sizeof tool, TTF_IDISHWND | TTF_TRACK | TTF_ABSOLUTE, g_window, reinterpret_cast<UINT_PTR>(g_window) };
    wchar_t none[] = L"";
    tool.lpszText = none;
    SendMessageW(g_tip, TTM_ADDTOOLW, 0, reinterpret_cast<LPARAM>(&tool));

    // the picture to open: the first argument (Explorer's "Open with" and a double click pass the file's path)
    int count = 0;
    if (wchar_t** arguments = CommandLineToArgvW(GetCommandLineW(), &count))
    {
        if (count > 1 && arguments[1][0])
        {
            wchar_t full[MAX_PATH * 2] = L"";
            const DWORD length = GetFullPathNameW(arguments[1], ARRAYSIZE(full), full, nullptr);
            OpenFile(length > 0 && length < ARRAYSIZE(full) ? full : arguments[1]);
        }
        LocalFree(arguments);
    }
    ShowWindow(g_window, show);

    MSG message;
    while (GetMessageW(&message, nullptr, 0, 0) > 0)
    {
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 0;
}
