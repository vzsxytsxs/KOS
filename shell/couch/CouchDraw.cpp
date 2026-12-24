#include <windows.h>
#include <d2d1.h>
#include <d2d1helper.h>
#include <dwrite_1.h>
#include <wincodec.h>
#include <shobjidl_core.h>
#undef GetCurrentTime
#include <winrt/base.h>
#include <algorithm>
#include <cmath>
#include <condition_variable>
#include <cwctype>
#include <map>
#include <mutex>
#include <thread>
#include <tuple>
#include "CouchDraw.h"
#include "Text.h"
#include "TextExtras.h"
#include "../start/StartCore.h"
#include "../media/Theme.h"

using winrt::com_ptr;
using namespace KosMedia::Theme;

namespace KosCouch
{
    bool LocalFile(const std::wstring& path, std::initializer_list<const wchar_t*> extensions, unsigned long long under)
    {
        const auto local = [](const std::wstring& p) { return !p.empty() && KosStart::LocalPath(p) == p && GetDriveTypeW((p.substr(0, 2) + L"\\").c_str()) != DRIVE_REMOTE; };
        if (!local(path)) return false;
        const auto dot = path.find_last_of(L'.');
        if (dot == std::wstring::npos || std::none_of(extensions.begin(), extensions.end(), [&](const wchar_t* e) { return _wcsicmp(path.c_str() + dot, e) == 0; })) return false;
        // Where the path really ends, its links followed: a link in a capture folder may lead to another PC (a share), and what
        // is shown is read from this PC's own disks only. A link that stays on this PC is followed as before. The size is asked of
        // the open file too: a link's own is 0, whatever it leads to. (A folder doesn't open this way.)
        // shortcut: this open follows such a link once itself (a connection is made, nothing is read), and the file can change
        // between this check and its reader's open; hand the readers this handle if a link ever matters more.
        const HANDLE file = CreateFileW(path.c_str(), FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (file == INVALID_HANDLE_VALUE) return false;
        FILE_STANDARD_INFO info{};
        wchar_t end[MAX_PATH + 8]{};
        const bool known = GetFileInformationByHandleEx(file, FileStandardInfo, &info, sizeof info) != 0;
        const DWORD length = GetFinalPathNameByHandleW(file, end, ARRAYSIZE(end), VOLUME_NAME_DOS);
        CloseHandle(file);
        return known && !info.Directory && static_cast<unsigned long long>(info.EndOfFile.QuadPart) < under
            && length > 4 && length < ARRAYSIZE(end) && wcsncmp(end, L"\\\\?\\", 4) == 0 && local(end + 4);
    }

    namespace
    {
        // The preview's other colors: its two lines, its secondary text over pictures, the notice's surface and a block's surface.
        constexpr unsigned Line = 0x26262A, Line2 = 0x35353C, Soft = 0xC9C9CF, Card = 0x111114, Block = 0x0D0D0F, White = 0xFFFFFF, Black = 0x000000;
        constexpr auto Normal = DWRITE_FONT_WEIGHT_NORMAL, SemiBold = DWRITE_FONT_WEIGHT_SEMI_BOLD, Bold = DWRITE_FONT_WEIGHT_BOLD, ExtraBold = DWRITE_FONT_WEIGHT_EXTRA_BOLD;
        enum class Face { Text, Display, Icon };

        D2D1_COLOR_F C(unsigned rgb, float alpha = 1) { return D2D1::ColorF(rgb, alpha); }
        /// A color part of the way from one to another: the first at 0, the second at 1.
        unsigned Mix(unsigned from, unsigned to, float part)
        {
            const auto channel = [&](int shift)
            {
                const float a = static_cast<float>(from >> shift & 0xFF), b = static_cast<float>(to >> shift & 0xFF);
                return static_cast<unsigned>(a + (b - a) * part + 0.5f) << shift;
            };
            return channel(16) | channel(8) | channel(0);
        }

        bool HasFont(IDWriteFactory* dw, const wchar_t* family)
        {
            com_ptr<IDWriteFontCollection> fonts;
            UINT32 index = 0; BOOL exists = FALSE;
            return SUCCEEDED(dw->GetSystemFontCollection(fonts.put())) && SUCCEEDED(fonts->FindFamilyName(family, &index, &exists)) && exists;
        }

        /// A picture couch mode may open, as KOS Start checks a cover: a picture's extension, under the engine's 4 MB cap.
        bool LocalPicture(const std::wstring& path) { return LocalFile(path, { L".jpg", L".jpeg", L".png" }, 4ull << 20); }

        /// The middle of a picture in the shape of w x h: what fills a box of that shape without being stretched. Null when it failed.
        com_ptr<IWICBitmapSource> Middle(IWICImagingFactory* wic, IWICBitmapSource* source, UINT sw, UINT sh, int w, int h)
        {
            UINT cw = sw, ch = static_cast<UINT>(static_cast<unsigned long long>(sw) * h / w);
            if (ch > sh) { ch = sh; cw = static_cast<UINT>(static_cast<unsigned long long>(sh) * w / h); }
            cw = (std::max)(1u, cw); ch = (std::max)(1u, ch);
            const WICRect middle{ static_cast<INT>((sw - cw) / 2), static_cast<INT>((sh - ch) / 2), static_cast<INT>(cw), static_cast<INT>(ch) };
            com_ptr<IWICBitmapClipper> clipper;
            com_ptr<IWICBitmapSource> cut;
            if (SUCCEEDED(wic->CreateBitmapClipper(clipper.put())) && SUCCEEDED(clipper->Initialize(source, &middle))) cut = clipper;
            return cut;
        }

        /// A picture's pixels, premultiplied BGRA, W x H; no Data when the file gave none.
        struct Pixels { std::vector<BYTE> Data; int W = 0, H = 0; };

        /// A capture's thumbnail, w x h pixels; empty when the file gives none. From the file alone, on any thread (wic is that
        /// thread's): a screenshot's own middle (a full-screen PNG or BMP is far over a cover's 4 MB); a clip's from the picture
        /// Windows keeps for the file (the one Explorer shows), so no video is opened here. whole (the viewer's): the picture
        /// uncut, as large as fits inside w x h, so one of its sides may be shorter. Never decoded to more than was asked for.
        Pixels Thumbnail(IWICImagingFactory* wic, const std::wstring& path, bool clip, int w, int h, bool whole = false)
        {
            Pixels made;
            auto& pixels = made.Data;
            com_ptr<IWICBitmapSource> source;
            if (!wic || w <= 0 || h <= 0 || w > 4096 || h > 4096) return made;
            if (clip)
            {
                com_ptr<IShellItemImageFactory> item;
                com_ptr<IWICBitmap> bitmap;
                HBITMAP picture = nullptr;
                const int side = (std::max)(w, h);
                if (!LocalFile(path, { L".mp4" }, ~0ull) || FAILED(SHCreateItemFromParsingName(path.c_str(), nullptr, IID_PPV_ARGS(item.put())))
                    || FAILED(item->GetImage({ side, side }, SIIGBF_THUMBNAILONLY | SIIGBF_BIGGERSIZEOK, &picture))) return made;
                const auto copied = wic->CreateBitmapFromHBITMAP(picture, nullptr, WICBitmapIgnoreAlpha, bitmap.put());
                DeleteObject(picture);
                if (FAILED(copied)) return made;
                source = bitmap;
            }
            else
            {
                com_ptr<IWICBitmapDecoder> decoder;
                com_ptr<IWICBitmapFrameDecode> frame;
                if (!LocalFile(path, { L".png", L".bmp" }, 64ull << 20)
                    || FAILED(wic->CreateDecoderFromFilename(path.c_str(), nullptr, GENERIC_READ, WICDecodeMetadataCacheOnDemand, decoder.put()))
                    || FAILED(decoder->GetFrame(0, frame.put()))) return made;
                source = frame;
            }
            UINT sw = 0, sh = 0;
            com_ptr<IWICBitmapScaler> scaler;
            com_ptr<IWICFormatConverter> converter;
            if (FAILED(source->GetSize(&sw, &sh)) || !sw || !sh || sw > 16384 || sh > 16384) return made;
            if (whole)
            {
                const double fit = (std::min)(static_cast<double>(w) / sw, static_cast<double>(h) / sh);
                w = std::clamp(static_cast<int>(sw * fit + 0.5), 1, w);
                h = std::clamp(static_cast<int>(sh * fit + 0.5), 1, h);
            }
            const auto middle = whole ? source : Middle(wic, source.get(), sw, sh, w, h);
            if (!middle || FAILED(wic->CreateBitmapScaler(scaler.put())) || FAILED(scaler->Initialize(middle.get(), w, h, WICBitmapInterpolationModeFant))
                || FAILED(wic->CreateFormatConverter(converter.put()))
                || FAILED(converter->Initialize(scaler.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom))) return made;
            pixels.resize(static_cast<size_t>(w) * h * 4);
            if (FAILED(converter->CopyPixels(nullptr, w * 4, static_cast<UINT>(pixels.size()), pixels.data()))) pixels.clear();
            made.W = w;
            made.H = h;
            return made;
        }

        /// The thumbnails made away from the window's thread (a full-screen PNG takes a moment, and Windows may have to read a clip):
        /// what the screen wants now, the one being made, and those made and not yet collected (empty: the file gave none).
        struct Shelf
        {
            struct Want { std::wstring Key, Path; bool Clip; int W, H; bool Whole = false; };
            std::mutex Lock;
            std::condition_variable Wake;
            std::vector<Want> Wanted;
            std::wstring Doing;
            std::map<std::wstring, Pixels> Made;
            /// Called on the thumbnails' thread, with Lock held, when one is made.
            std::function<void()> Ready;
            bool Stop = false;
        };

        /// The thumbnails' thread. It holds the shelf itself: the painter lets go of it without waiting (Windows may be slow with a file).
        void Work(std::shared_ptr<Shelf> shelf)
        {
            const auto com = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE);
            {
                com_ptr<IWICImagingFactory> wic;
                CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put()));
                std::unique_lock held(shelf->Lock);
                for (;;)
                {
                    shelf->Wake.wait(held, [&] { return shelf->Stop || !shelf->Wanted.empty(); });
                    if (shelf->Stop) break;
                    const auto want = shelf->Wanted.front();
                    shelf->Wanted.erase(shelf->Wanted.begin());
                    shelf->Doing = want.Key;
                    held.unlock();
                    auto pixels = Thumbnail(wic.get(), want.Path, want.Clip, want.W, want.H, want.Whole);
                    held.lock();
                    shelf->Doing.clear();
                    if (shelf->Made.size() >= 32) shelf->Made.clear(); // nobody came for them (the tab was left): the next look asks again
                    shelf->Made[want.Key] = std::move(pixels);
                    if (shelf->Ready) shelf->Ready();
                }
            }
            if (SUCCEEDED(com)) CoUninitialize();
        }

        /// A game's own color when it has no picture: from its id, always the same, dark enough for light text.
        unsigned Tint(const std::wstring& id)
        {
            unsigned hash = 2166136261u;
            for (const auto ch : id) hash = (hash ^ static_cast<unsigned>(towlower(ch))) * 16777619u;
            const float hue = static_cast<float>(hash % 360) / 60, chroma = 0.26f, low = 0.10f; // HSL with a low lightness
            const float x = chroma * (1 - std::fabs(std::fmod(hue, 2.0f) - 1));
            float r = 0, g = 0, b = 0;
            switch (static_cast<int>(hue))
            {
            case 0: r = chroma; g = x; break;
            case 1: r = x; g = chroma; break;
            case 2: g = chroma; b = x; break;
            case 3: g = x; b = chroma; break;
            case 4: r = x; b = chroma; break;
            default: r = chroma; b = x; break;
            }
            const auto byte = [&](float v) { return static_cast<unsigned>((v + low) * 255 + 0.5f); };
            return byte(r) << 16 | byte(g) << 8 | byte(b);
        }

        std::wstring Upper(std::wstring text)
        {
            if (!text.empty()) CharUpperBuffW(text.data(), static_cast<DWORD>(text.size()));
            return text;
        }
    }

    struct Painter::Impl
    {
        com_ptr<ID2D1Factory> d2d;
        com_ptr<IDWriteFactory> dw;
        com_ptr<IWICImagingFactory> wic;
        const wchar_t* families[3]{ L"Segoe UI", L"Segoe UI", L"Segoe MDL2 Assets" };
        /// The target the brush and the pictures belong to.
        ID2D1RenderTarget* rt = nullptr;
        com_ptr<ID2D1SolidColorBrush> brush;
        /// Lines with round ends and corners (the PlayStation buttons' shapes).
        com_ptr<ID2D1StrokeStyle> round;
        std::map<std::tuple<int, int, int>, com_ptr<IDWriteTextFormat>> formats;
        std::map<IDWriteTextFormat*, com_ptr<IDWriteInlineObject>> ellipses;
        std::map<std::wstring, com_ptr<ID2D1Bitmap>> bitmaps;
        std::map<std::wstring, bool> portrait;
        std::map<std::wstring, std::wstring> wides;
        /// The captures' thumbnails of this target (a null one: the file gave none) and the drawing each was last in.
        struct Kept { com_ptr<ID2D1Bitmap> Bitmap; unsigned Frame = 0; };
        std::map<std::wstring, Kept> thumbs;
        unsigned drawing = 0;
        /// The screenshot the viewer shows (of this target; null: the file gave none) and what it is of. One at a time: each is a
        /// screen's worth of pixels.
        com_ptr<ID2D1Bitmap> shown;
        std::wstring shownKey;
        /// Null: the thumbnails are made as they are drawn (the tests' PNG), not on their own thread.
        std::shared_ptr<Shelf> shelf;
        const Scene* scene = nullptr;
        std::vector<Box>* boxes = nullptr;
        /// Pixels per unit, and the screen's width in units (1920 on a 16:9 screen).
        float scale = 1, width = 1920;
        /// The scene's own transform, and the one in use: the same, but for what is sliding in (Coming).
        D2D1::Matrix3x2F whole, base;

        // ---------- primitives ----------
        ID2D1SolidColorBrush* Brush(unsigned rgb, float alpha = 1)
        {
            brush->SetColor(C(rgb, alpha));
            return brush.get();
        }
        void Fill(const D2D1_RECT_F& r, unsigned rgb, float alpha = 1, float radius = 0)
        {
            if (radius > 0) rt->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), Brush(rgb, alpha));
            else rt->FillRectangle(r, Brush(rgb, alpha));
        }
        /// A CSS border: inside the box.
        void Border(const D2D1_RECT_F& r, unsigned rgb, float alpha, float radius, float w)
        {
            const float in = (std::max)(0.0f, radius - w / 2);
            rt->DrawRoundedRectangle(D2D1::RoundedRect({ r.left + w / 2, r.top + w / 2, r.right - w / 2, r.bottom - w / 2 }, in, in), Brush(rgb, alpha), w);
        }
        /// A CSS "box-shadow: 0 0 0 w": a ring outside the box.
        void Ring(const D2D1_RECT_F& r, unsigned rgb, float alpha, float radius, float w)
        {
            rt->DrawRoundedRectangle(D2D1::RoundedRect({ r.left - w / 2, r.top - w / 2, r.right + w / 2, r.bottom + w / 2 }, radius + w / 2, radius + w / 2), Brush(rgb, alpha), w);
        }
        /// A CSS blurred shadow, near enough: black boxes growing outward, each a little of the whole.
        void Shadow(const D2D1_RECT_F& r, float radius, float down, float blur, float alpha)
        {
            if (alpha <= 0) return;
            const int steps = (std::max)(12, static_cast<int>(blur / 2.5f)); // close enough together that no step shows
            const float each = 1 - std::pow(1 - alpha, 1.0f / steps);
            for (int i = 0; i < steps; i++)
            {
                const float grow = blur * ((i + 0.5f) / steps - 0.5f);
                Fill({ r.left - grow, r.top - grow + down, r.right + grow, r.bottom + grow + down }, Black, each, (std::max)(0.0f, radius + grow));
            }
        }
        /// A linear gradient between two points; the stops' positions run from the first to the second.
        void Gradient(const D2D1_RECT_F& r, D2D1_POINT_2F from, D2D1_POINT_2F to, std::initializer_list<D2D1_GRADIENT_STOP> stops, float radius = 0)
        {
            com_ptr<ID2D1GradientStopCollection> collection;
            com_ptr<ID2D1LinearGradientBrush> gradient;
            if (FAILED(rt->CreateGradientStopCollection(stops.begin(), static_cast<UINT32>(stops.size()), collection.put()))
                || FAILED(rt->CreateLinearGradientBrush(D2D1::LinearGradientBrushProperties(from, to), collection.get(), gradient.put()))) return;
            if (radius > 0) rt->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), gradient.get());
            else rt->FillRectangle(r, gradient.get());
        }
        void Down(const D2D1_RECT_F& r, std::initializer_list<D2D1_GRADIENT_STOP> stops, float radius = 0) { Gradient(r, { r.left, r.top }, { r.left, r.bottom }, stops, radius); }
        void Across(const D2D1_RECT_F& r, std::initializer_list<D2D1_GRADIENT_STOP> stops, float radius = 0) { Gradient(r, { r.left, r.top }, { r.right, r.top }, stops, radius); }
        /// A game's color running into the dark, as the preview's "165deg" (down and a little to the right).
        void TintFill(const Game& g, const D2D1_RECT_F& r, float radius, float alpha = 1)
        {
            const float w = r.right - r.left;
            Gradient(r, { r.left + w * 0.35f, r.top }, { r.left + w * 0.65f, r.bottom }, { { 0, C(Tint(g.Id), alpha) }, { 1, C(Dark, alpha) } }, radius);
        }

        void Mark(Part part, int index, const D2D1_RECT_F& r, bool focus)
        {
            if (boxes) boxes->push_back({ part, index, r.left * scale, r.top * scale, r.right * scale, r.bottom * scale, focus });
        }
        int Px(float units) const { return (std::max)(1, static_cast<int>(units * scale + 0.5f)); }

        // ---------- what moves ----------
        float At(Moved move) const { return scene->Moves[static_cast<int>(move)]; }
        /// How far the mark of a thing in focus has come in. Only what has the focus now follows the move: with a notice open that
        /// is the notice's button, and what the notice covers keeps its mark whole.
        float Lit(Part part) const { return (scene->S->Note != Notice::None) == (part == Part::NoticeButton) ? At(Moved::Focus) : 1; }
        /// Draws what comes in with a move: fading in, from that many units below its place (above it, with a negative number),
        /// fast first. What the mouse can press is marked where it will be (Mark doesn't follow the slide).
        template <class Draw> void Coming(Moved move, float from, Draw draw)
        {
            const float at = At(move), left = 1 - at;
            if (at < 1)
            {
                base = D2D1::Matrix3x2F::Translation(0, from * left * left * left) * whole;
                rt->SetTransform(base);
                rt->PushLayer(D2D1::LayerParameters(D2D1::InfiniteRect(), nullptr, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE, D2D1::IdentityMatrix(), at), nullptr);
            }
            draw();
            if (at < 1)
            {
                rt->PopLayer();
                base = whole;
                rt->SetTransform(base);
            }
        }

        // ---------- text ----------
        IDWriteTextFormat* Format(Face face, float size, DWRITE_FONT_WEIGHT weight)
        {
            auto& format = formats[{ static_cast<int>(face), static_cast<int>(size * 10), static_cast<int>(weight) }];
            if (!format && SUCCEEDED(dw->CreateTextFormat(families[static_cast<int>(face)], nullptr, weight, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"", format.put()))
                && face == Face::Icon)
            {
                format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
                format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            }
            return format.get();
        }

        struct Laid { com_ptr<IDWriteTextLayout> Layout; float Width = 0, Height = 0; };
        /// Text laid out as CSS lays a line box out: lines of `line` high (1.3 of the size when 0) with the text in their middle. With a
        /// width it is cut with "..." there; with more than one line it wraps first and is cut at the last line.
        Laid Lay(const std::wstring& text, Face face, float size, DWRITE_FONT_WEIGHT weight, float line = 0, float maxWidth = 0, int lines = 1, float spacing = 0)
        {
            Laid laid;
            const auto format = Format(face, size, weight);
            if (line <= 0) line = size * 1.3f;
            if (!format || FAILED(dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), format, maxWidth > 0 ? maxWidth : 8000.0f, lines * line + 1, laid.Layout.put()))) return laid;
            laid.Layout->SetWordWrapping(lines > 1 ? DWRITE_WORD_WRAPPING_WRAP : DWRITE_WORD_WRAPPING_NO_WRAP);
            laid.Layout->SetLineSpacing(DWRITE_LINE_SPACING_METHOD_UNIFORM, line, line / 2 + size * 0.414f); // Segoe UI's ascent and descent around the middle
            if (maxWidth > 0)
            {
                auto& sign = ellipses[format];
                if (!sign) dw->CreateEllipsisTrimmingSign(format, sign.put());
                const DWRITE_TRIMMING trimming{ DWRITE_TRIMMING_GRANULARITY_CHARACTER, 0, 0 };
                laid.Layout->SetTrimming(&trimming, sign.get());
            }
            if (spacing != 0)
                if (const auto spaced = laid.Layout.try_as<IDWriteTextLayout1>()) spaced->SetCharacterSpacing(0, spacing, 0, { 0, static_cast<UINT32>(text.size()) });
            DWRITE_TEXT_METRICS m{};
            laid.Layout->GetMetrics(&m);
            laid.Width = m.widthIncludingTrailingWhitespace;
            laid.Height = m.height;
            return laid;
        }
        void Put(const Laid& laid, float x, float y, unsigned rgb, float alpha = 1)
        {
            if (laid.Layout) rt->DrawTextLayout({ x, y }, laid.Layout.get(), Brush(rgb, alpha), D2D1_DRAW_TEXT_OPTIONS_CLIP);
        }
        void Icon(wchar_t glyph, float cx, float cy, float size, unsigned rgb, float alpha = 1)
        {
            if (const auto format = Format(Face::Icon, size, Normal)) rt->DrawText(&glyph, 1, format, { cx - size, cy - size, cx + size, cy + size }, Brush(rgb, alpha));
        }

        // ---------- pictures ----------
        /// A picture file as a bitmap of w x h pixels: its middle in that shape, or (soft) the whole of it blurred to a few colors
        /// that run into each other, for a glow. Made once; null when the file can't be used.
        ID2D1Bitmap* Image(const std::wstring& path, int w, int h, bool soft = false)
        {
            if (path.empty()) return nullptr;
            const auto key = path + L"|" + std::to_wstring(w) + L"x" + std::to_wstring(h) + (soft ? L"s" : L"");
            if (const auto it = bitmaps.find(key); it != bitmaps.end()) return it->second.get();
            if (bitmaps.size() >= 400) bitmaps.clear(); // a very large library scrolled to its end: start over rather than keep every cover
            return (bitmaps[key] = Decode(path, w, h, soft)).get();
        }
        com_ptr<ID2D1Bitmap> Decode(const std::wstring& path, int w, int h, bool soft)
        {
            com_ptr<ID2D1Bitmap> bitmap;
            com_ptr<IWICBitmapDecoder> decoder;
            com_ptr<IWICBitmapFrameDecode> frame;
            com_ptr<IWICBitmapSource> source;
            com_ptr<IWICFormatConverter> converter;
            UINT sw = 0, sh = 0;
            if (!wic || w <= 0 || h <= 0 || !LocalPicture(path)
                || FAILED(wic->CreateDecoderFromFilename(path.c_str(), nullptr, GENERIC_READ, WICDecodeMetadataCacheOnDemand, decoder.put()))
                || FAILED(decoder->GetFrame(0, frame.put())) || FAILED(frame->GetSize(&sw, &sh)) || !sw || !sh || sw > 8192 || sh > 8192) return bitmap;
            portrait[path] = sh * 4ull >= sw * 5ull;
            source.copy_from(frame.get());
            if (!soft && !(source = Middle(wic.get(), frame.get(), sw, sh, w, h))) return bitmap;
            // soft: down to 16 x 9 (what a wide blur leaves of a picture), then up smoothly so stretching it shows no squares
            const UINT sizes[2][2] = { { soft ? 16u : static_cast<UINT>(w), soft ? 9u : static_cast<UINT>(h) }, { 320, 180 } };
            for (int i = 0; i < (soft ? 2 : 1); i++)
            {
                com_ptr<IWICBitmapScaler> scaler;
                if (FAILED(wic->CreateBitmapScaler(scaler.put())) || FAILED(scaler->Initialize(source.get(), sizes[i][0], sizes[i][1], i ? WICBitmapInterpolationModeCubic : WICBitmapInterpolationModeFant))) return bitmap;
                if (soft && i == 0) // kept in memory: the second pass reads it many times
                {
                    com_ptr<IWICBitmap> held;
                    if (FAILED(wic->CreateBitmapFromSource(scaler.get(), WICBitmapCacheOnLoad, held.put()))) return bitmap;
                    source.copy_from(held.get());
                }
                else source.copy_from(scaler.get());
            }
            if (SUCCEEDED(wic->CreateFormatConverter(converter.put()))
                && SUCCEEDED(converter->Initialize(source.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)))
                rt->CreateBitmapFromWicBitmap(converter.get(), nullptr, bitmap.put());
            return bitmap;
        }
        /// A capture's thumbnail of w x h pixels; null while it is being made, and when the file gives none.
        ID2D1Bitmap* Thumb(const Capture& c, int w, int h)
        {
            const auto key = c.Path + L"|" + std::to_wstring(w) + L"x" + std::to_wstring(h);
            auto it = thumbs.find(key);
            if (it == thumbs.end())
            {
                Pixels pixels;
                if (!shelf) pixels = Thumbnail(wic.get(), c.Path, c.Clip, w, h);
                else
                {
                    std::lock_guard held(shelf->Lock);
                    const auto made = shelf->Made.find(key);
                    if (made == shelf->Made.end())
                    {
                        if (shelf->Doing != key) shelf->Wanted.push_back({ key, c.Path, c.Clip, w, h });
                        return nullptr;
                    }
                    pixels = std::move(made->second);
                    shelf->Made.erase(made);
                }
                it = thumbs.emplace(key, Kept{}).first;
                MakeBitmap(pixels, it->second.Bitmap);
            }
            it->second.Frame = drawing;
            return it->second.Bitmap.get();
        }
        void MakeBitmap(const Pixels& pixels, com_ptr<ID2D1Bitmap>& bitmap)
        {
            bitmap = nullptr;
            if (!pixels.Data.empty())
                rt->CreateBitmap(D2D1::SizeU(pixels.W, pixels.H), pixels.Data.data(), pixels.W * 4, D2D1::BitmapProperties(D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED)), bitmap.put());
        }
        /// The viewer's screenshot, whole and as large as fits the screen (4096 pixels a side at most); null while it is being
        /// made (waiting) and when the file gives none.
        ID2D1Bitmap* Whole(const Capture& c, bool& waiting)
        {
            const float cap = (std::min)(1.0f, 4096 / (std::max)(scene->Width, scene->Height));
            const int w = Px(width * cap), h = Px(1080 * cap);
            const auto key = c.Path + L"|" + std::to_wstring(w) + L"x" + std::to_wstring(h) + L"|whole";
            waiting = false;
            if (key == shownKey) return shown.get();
            Pixels pixels;
            if (!shelf) pixels = Thumbnail(wic.get(), c.Path, false, w, h, true);
            else
            {
                std::lock_guard held(shelf->Lock);
                std::erase_if(shelf->Made, [&](const auto& made) { return made.first != key && made.first.ends_with(L"|whole"); }); // one that was passed by
                const auto made = shelf->Made.find(key);
                if (made == shelf->Made.end())
                {
                    shelf->Wanted.clear(); // what the screen showed before isn't wanted now
                    if (shelf->Doing != key) shelf->Wanted.push_back({ key, c.Path, false, w, h, true });
                    shelf->Wake.notify_one();
                    waiting = true;
                    return nullptr;
                }
                pixels = std::move(made->second);
                shelf->Made.erase(made);
            }
            shownKey = key;
            MakeBitmap(pixels, shown);
            return shown.get();
        }
        /// A bitmap filling a box, rounded when asked.
        void Picture(ID2D1Bitmap* bitmap, const D2D1_RECT_F& r, float radius, float alpha = 1)
        {
            if (radius <= 0) { rt->DrawBitmap(bitmap, r, alpha, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR); return; }
            const auto size = bitmap->GetSize();
            com_ptr<ID2D1BitmapBrush> picture;
            if (FAILED(rt->CreateBitmapBrush(bitmap, picture.put()))) return;
            picture->SetTransform(D2D1::Matrix3x2F::Scale((r.right - r.left) / size.width, (r.bottom - r.top) / size.height) * D2D1::Matrix3x2F::Translation(r.left, r.top));
            picture->SetOpacity(alpha);
            rt->FillRoundedRectangle(D2D1::RoundedRect(r, radius, radius), picture.get());
        }
        /// The wide picture Steam keeps for a game ("library_hero.jpg"): beside the cover, or in a folder of its own next to the
        /// cover's folder (Steam's newer layout names each picture's folder by 40 hex digits). Empty when there is none.
        const std::wstring& Wide(const std::wstring& cover)
        {
            if (const auto it = wides.find(cover); it != wides.end()) return it->second;
            auto& wide = wides[cover];
            const auto slash = cover.find_last_of(L'\\');
            if (slash == std::wstring::npos || !LocalPicture(cover)) return wide;
            const auto folder = cover.substr(0, slash);
            const auto beside = folder + L"\\library_hero.jpg";
            if (LocalPicture(beside)) return wide = beside;
            const auto up = folder.find_last_of(L'\\');
            if (up == std::wstring::npos || folder.size() - up - 1 != 40) return wide;
            WIN32_FIND_DATAW found{};
            const auto parent = folder.substr(0, up);
            const auto find = FindFirstFileExW((parent + L"\\*").c_str(), FindExInfoBasic, &found, FindExSearchLimitToDirectories, nullptr, 0);
            if (find == INVALID_HANDLE_VALUE) return wide;
            for (int seen = 0; seen < 64 && wide.empty(); seen++)
            {
                if ((found.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && wcslen(found.cFileName) == 40)
                    if (const auto there = parent + L"\\" + found.cFileName + L"\\library_hero.jpg"; LocalPicture(there)) wide = there;
                if (!FindNextFileW(find, &found)) break;
            }
            FindClose(find);
            return wide;
        }
        /// A game's picture as a glow over a box: its cover blurred to a few colors, or its own color when it has none.
        void Wash(const Game& g, const D2D1_RECT_F& r, float alpha, float radius = 0)
        {
            if (const auto soft = Image(g.Cover, 320, 180, true)) Picture(soft, r, radius, alpha);
            else TintFill(g, r, radius, alpha);
        }

        // ---------- the pieces ----------
        /// A game's cover in a box: the picture when it is upright; a wide picture or none gets the game's name written over it, as
        /// the preview's covers have it.
        void Cover(const Game& g, const D2D1_RECT_F& r, float radius, float titleSize, float inset, float borderAlpha)
        {
            const float w = r.right - r.left, h = r.bottom - r.top;
            const auto art = Image(g.Cover, Px(w), Px(h));
            if (art)
            {
                Picture(art, r, radius);
                if (!portrait[g.Cover]) Down({ r.left, r.top + h * 0.3f, r.right, r.bottom }, { { 0, C(Dark, 0) }, { 1, C(Dark, 0.9f) } }, radius);
            }
            else TintFill(g, r, radius);
            if (!art || !portrait[g.Cover])
            {
                const auto name = Lay(Upper(g.Name), Face::Display, titleSize, ExtraBold, titleSize * 1.02f, w - 2 * inset, 4, titleSize * 0.01f);
                Put(name, r.left + inset, r.bottom - inset - name.Height + 2, Black, 0.5f);
                Put(name, r.left + inset, r.bottom - inset - name.Height, Light);
            }
            Border(r, White, borderAlpha, radius, 1);
        }

        /// One of the preview's ".act" buttons; returns its width.
        float Button(float x, float y, wchar_t icon, const wchar_t* text, bool primary, bool focus, Part part, int index)
        {
            const auto label = Lay(text, Face::Text, 22, SemiBold);
            const float w = 30 + 22 + 12 + label.Width + 30;
            const D2D1_RECT_F r{ x, y, x + w, y + 62 };
            const float lit = Lit(part);
            if (focus) Ring(r, White, (primary ? 0.333f : 0.188f) * lit, 8, 4);
            Fill(r, primary ? Light : White, primary ? 1 : 0.102f, 8);
            if (focus) Border(r, Light, lit, 8, 2);
            Icon(icon, x + 30 + 11, y + 31, 22, primary ? Black : Light);
            Put(label, x + 30 + 22 + 12, y + (62 - label.Height) / 2, primary ? Black : Light);
            Mark(part, index, r, focus);
            return w;
        }

        /// A shoulder button's sign ("LB"); returns its width.
        float Shoulder(const wchar_t* text, float x, float mid, bool draw = true)
        {
            const auto label = Lay(text, Face::Text, 14, Bold);
            const float w = (std::max)(44.0f, label.Width + 20);
            if (!draw) return w;
            Border({ x, mid - 15, x + w, mid + 15 }, S3, 1, 8, 2);
            Put(label, x + (w - label.Width) / 2, mid - label.Height / 2, Light);
            return w;
        }
        bool PlayStation() const { return scene->S->Icons == Pad::PlayStation; }
        /// A round button's sign: its letter and the logo button's icon, or a PlayStation controller's own (Cross, Circle, Square,
        /// Triangle, drawn: no font has to have them; "PS").
        void Round(Glyph what, float x, float mid)
        {
            const float cx = x + 17;
            rt->DrawEllipse(D2D1::Ellipse({ cx, mid }, 16, 16), Brush(S3), 2);
            const bool ps = PlayStation();
            if (what == Glyph::Logo && !ps) { Icon(0xE7FC, cx, mid, 16, Light); return; }
            if (ps && what != Glyph::Logo)
            {
                const auto line = [&](float x0, float y0, float x1, float y1) { rt->DrawLine({ cx + x0, mid + y0 }, { cx + x1, mid + y1 }, Brush(Light), 2, round.get()); };
                switch (what)
                {
                case Glyph::A: line(-5, -5, 5, 5); line(-5, 5, 5, -5); break;
                case Glyph::B: rt->DrawEllipse(D2D1::Ellipse({ cx, mid }, 6, 6), Brush(Light), 2); break;
                case Glyph::X: rt->DrawRectangle({ cx - 5.5f, mid - 5.5f, cx + 5.5f, mid + 5.5f }, Brush(Light), 2); break;
                default: line(0, -6.5f, 6.5f, 4.5f); line(6.5f, 4.5f, -6.5f, 4.5f); line(-6.5f, 4.5f, 0, -6.5f); break;
                }
                return;
            }
            const auto label = Lay(what == Glyph::Logo ? L"PS" : what == Glyph::A ? L"A" : what == Glyph::B ? L"B" : what == Glyph::X ? L"X" : L"Y", Face::Text,
                what == Glyph::Logo ? 12.0f : 16.0f, Bold);
            Put(label, cx - label.Width / 2, mid - label.Height / 2, Light);
        }
        /// One hint of the foot; returns its width.
        float HintAt(const Hint& hint, float x, float mid, bool draw)
        {
            const auto label = Lay(hint.Text, Face::Text, 20, Normal);
            float w = 34;
            if (hint.What == Glyph::Tabs)
            {
                const float lb = Shoulder(PlayStation() ? L"L1" : L"LB", x, mid, draw);
                w = lb + 10 + Shoulder(PlayStation() ? L"R1" : L"RB", x + lb + 10, mid, draw);
            }
            else if (draw) Round(hint.What, x, mid);
            if (draw) Put(label, x + w + 10, mid - label.Height / 2, Soft);
            return w + 10 + label.Width;
        }

        std::wstring ProfileOf(const State& s, const Game& g)
        {
            return !g.Profile.empty() ? g.Profile : s.Profiles.empty() ? std::wstring() : s.Profiles[s.Profile];
        }

        /// The glow behind the games and the controls: the picture of the game in focus (Behind), under the preview's shade. While
        /// it changes, the one it was goes as the new one comes.
        void Backdrop(const State& s)
        {
            const float came = At(Moved::Tint);
            const D2D1_RECT_F glow{ -0.1f * width, -200, 1.1f * width, 800 };
            if (const auto was = came < 1 && scene->GlowFrom > 0 ? Find(s, scene->BehindFrom) : nullptr) Wash(*was, glow, scene->GlowFrom * (1 - came));
            if (const auto g = Behind(s)) Wash(*g, glow, Glow(s) * came);
            Down({ 0, 0, width, 1080 }, { { 0, C(Dark, 0) }, { 420.0f / 1080, C(Dark, 0.6f) }, { 820.0f / 1080, C(Dark, 1) }, { 1, C(Dark, 1) } });
        }

        void TopBar(const State& s)
        {
            const float mid = 36 + 32;
            float x = Margin;
            const auto brand = Lay(L"KOS", Face::Display, 30, Bold, 0, 0, 1, 1.2f);
            Put(brand, x, mid - brand.Height / 2, Light);
            x += brand.Width + 18 + 22;
            x += Shoulder(PlayStation() ? L"L1" : L"LB", x, mid) + 22;
            const wchar_t* const tabs[] = { Text::TabGames(), Text::TabControls(), Text::TabCaptures() };
            for (int i = 0; i < 3; i++)
            {
                const bool on = i == (s.On == Screen::Controls ? 1 : s.On == Screen::Captures ? 2 : 0);
                const auto label = Lay(tabs[i], Face::Display, 26, SemiBold);
                const D2D1_RECT_F r{ x, mid - 26.9f, x + label.Width + 32, mid + 26.9f };
                Put(label, x + 16, mid - label.Height / 2, on ? Light : S3);
                if (on) Fill({ r.left + 16, r.bottom - 3, r.right - 16, r.bottom }, Light, 1, 1.5f);
                Mark(Part::Tab, i, r, on);
                x = r.right + 22;
            }
            Shoulder(PlayStation() ? L"R1" : L"RB", x, mid);
            const auto status = [&](wchar_t icon, const std::wstring& text, float right)
            {
                const auto label = Lay(text, Face::Text, 20, Normal);
                float left = right - label.Width;
                Put(label, left, mid - label.Height / 2, Soft);
                if (icon) { left -= 8 + 22; Icon(icon, left + 11, mid, 22, Soft); }
                return left;
            };
            float right = status(0, scene->Clock, width - Margin) - 30;
            right = status(0xE7FC, s.Gamemode ? Text::GamemodeOn() : Text::GamemodeOff(), right) - 30;
            static const wchar_t levels[] = { 0xE850, 0xE853, 0xE856, 0xE83F };
            const wchar_t* const names[] = { Text::BatteryEmpty(), Text::BatteryLow(), Text::BatteryMedium(), Text::BatteryFull() };
            if (s.Percent >= 0)
            {
                wchar_t text[48];
                swprintf_s(text, Text::BatteryPercent(), s.Percent);
                status(s.Percent >= 100 ? levels[3] : static_cast<wchar_t>(0xE850 + s.Percent / 10), text, right); // the icons' ten steps
            }
            else if (s.Battery >= 0 && s.Battery <= 3) status(levels[s.Battery], names[s.Battery], right);
        }

        void Foot(const State& s)
        {
            const float top = 1080 - 88, mid = top + 44;
            Down({ 0, top, width, 1080 }, { { 0, C(Dark, 0) }, { 0.45f, C(Dark, 0.933f) }, { 1, C(Dark, 0.933f) } });
            const auto hints = Hints(s);
            size_t gap = 0;
            while (gap < hints.size() && hints[gap].What != Glyph::Gap) gap++;
            float x = Margin;
            for (size_t i = 0; i < gap; i++) x += HintAt(hints[i], x, mid, true) + 34;
            float after = 0;
            for (size_t i = gap + 1; i < hints.size(); i++) after += HintAt(hints[i], 0, mid, false) + (i + 1 < hints.size() ? 34 : 0);
            x = width - Margin - after;
            for (size_t i = gap + 1; i < hints.size(); i++) x += HintAt(hints[i], x, mid, true) + 34;
        }

        void Hero(const State& s, float top)
        {
            const auto g = HeroGame(s);
            if (!g) return;
            const D2D1_RECT_F r{ Margin, top, width - Margin, top + HeroHeight };
            const float w = r.right - r.left, left = r.left + 56;
            if (const auto wide = Image(Wide(g->Cover), Px(w), Px(HeroHeight))) Picture(wide, r, 14);
            else Wash(*g, r, 1, 14);
            Across(r, { { 0, C(Dark, 0.949f) }, { 0.4f, C(Dark, 0.69f) }, { 0.75f, C(Dark, 0.063f) }, { 1, C(Dark, 0.063f) } }, 14);
            Border(r, Line, 1, 14, 1);
            Put(Lay(s.Running ? Text::PlayingNow() : Text::Continue(), Face::Text, 20, Normal), left, top + 56, Soft);
            Put(Lay(g->Name, Face::Display, 64, Bold, 67.2f, w * 0.6f - 56, 1, -0.64f), left, top + 92, Light);
            std::vector<std::wstring> meta{ Store(g->Launcher) };
            wchar_t text[160]{};
            if (s.Running)
            {
                if (s.Since > 0 && scene->Now >= s.Since)
                {
                    swprintf_s(text, Text::RunningFor(), Duration(static_cast<int>((scene->Now - s.Since) / 60)).c_str());
                    meta.push_back(text);
                }
                if (const auto profile = ProfileOf(s, *g); !profile.empty())
                {
                    swprintf_s(text, Text::GamemodeProfile(), profile.c_str());
                    meta.push_back(text);
                }
            }
            else
            {
                auto when = When(g->LastPlayed, scene->Now, scene->Offset);
                CharLowerBuffW(when.data(), 1); // inside a sentence: "last played yesterday, 23:10"
                swprintf_s(text, Text::LastPlayedLine(), when.c_str());
                meta.push_back(text);
            }
            float x = left;
            for (const auto& m : meta)
            {
                if (m.empty()) continue;
                const auto laid = Lay(m, Face::Text, 21, Normal);
                Put(laid, x, top + 173.2f, Soft);
                x += laid.Width + 26;
            }
            const float y = top + HeroHeight - 48 - 62;
            const bool in = s.In == Zone::Hero;
            const float first = Button(left, y, 0xE768, s.Running ? Text::BackToGame() : Text::Play(), true, in && s.Hi == 0, Part::HeroButton, 0);
            if (s.Running) Button(left + first + 16, y, 0xE711, Text::CloseGame(), false, in && s.Hi == 1, Part::HeroButton, 1);
        }

        void FilterRow(const State& s, float top)
        {
            const auto filters = Filters(s);
            float x = Margin;
            for (int i = 0; i < static_cast<int>(filters.size()); i++)
            {
                const auto& key = filters[i];
                const bool star = key == FavoritesFilter, search = key == SearchFilter, focus = s.In == Zone::Filters && s.Fi == i;
                const bool on = search ? s.Typing || !s.Query.empty() : key == s.Filter && s.Query.empty();
                const wchar_t icon = static_cast<wchar_t>(star ? 0xE734 : search ? 0xE721 : 0);
                // the search's chip holds its text (its end, when long) and, open, a caret
                std::wstring typed = s.Query.size() > 32 ? L"\x2026" + s.Query.substr(s.Query.size() - 31) : s.Query;
                if (s.Typing) typed += L"|";
                const auto label = Lay(key.empty() ? std::wstring(Text::FilterAll()) : star ? std::wstring(Text::FilterFavorites())
                    : search ? (typed.empty() ? std::wstring(Text::Search()) : typed) : key == HiddenFilter ? std::wstring(Text::FilterHidden()) : key, Face::Text, 20, SemiBold);
                const float w = 24 + (icon ? 30 : 0) + label.Width + 24;
                const D2D1_RECT_F r{ x, top, x + w, top + FilterHeight };
                Fill(r, on ? Light : S1, 1, 8);
                if (focus) Border(r, Light, Lit(Part::Filter), 8, 2);
                if (focus && on) Ring(r, White, 0.333f * Lit(Part::Filter), 8, 4); // the light border can't be seen on the chosen filter's light box
                if (icon) Icon(icon, x + 24 + 10, top + FilterHeight / 2, 20, on ? Black : Soft);
                Put(label, x + 24 + (icon ? 30 : 0), top + (FilterHeight - label.Height) / 2, on ? Black : Soft);
                Mark(Part::Filter, i, r, focus);
                x += w + 12;
            }
            if (s.Typing && !s.Keys)
            {
                const auto hint = Lay(Text::TypeHint(), Face::Text, 19, Normal);
                if (x + 8 + hint.Width <= width - Margin) Put(hint, x + 8, top + (FilterHeight - hint.Height) / 2, S3); // a full row of stores leaves no room
            }
        }

        void Cell(const State& s, const Game& g, int index, float x, float y, bool focus)
        {
            const D2D1_RECT_F r{ x, y, x + CoverWidth, y + CoverHeight };
            const float grown = focus ? Lit(Part::Cover) : 0;
            if (grown > 0)
            {
                const float k = 1 + 0.07f * grown;
                rt->SetTransform(D2D1::Matrix3x2F::Scale(k, k, { x + CoverWidth / 2, y + CoverHeight / 2 }) * base);
                Shadow(r, 10, 24, 50, 0.8f * grown);
            }
            Cover(g, r, 10, 25, 14, 0.078f);
            if (IsFavorite(s, g.Id))
            {
                Icon(0xE735, r.right - 10 - 10, r.top + 10 + 11, 20, Black, 0.6f);
                Icon(0xE735, r.right - 10 - 10, r.top + 10 + 10, 20, White);
            }
            if (grown > 0)
            {
                Ring(r, Light, grown, 10, 4);
                rt->SetTransform(base);
            }
            Put(Lay(Store(g.Launcher), Face::Text, 19, focus ? SemiBold : Normal, 26, CoverWidth), x, y + CoverHeight + 14, focus ? Light : S3);
            Mark(Part::Cover, index, r, focus);
        }

        /// The keyboard on the screen, over the foot: Done is the last key. A click between its keys reaches nothing under it.
        void Keyboard(const State& s)
        {
            constexpr float key = 86, tall = 60, gap = 8, pad = 20, wide = 10 * key + 9 * gap, high = 5 * tall + 4 * gap;
            const float left = (width - wide) / 2, top = 1080 - 96 - high - 2 * pad;
            const D2D1_RECT_F panel{ left - pad, top, left + wide + pad, top + high + 2 * pad };
            Fill(panel, S1, 1, 16);
            Mark(Part::Key, -1, panel, false);
            for (int i = 0; i < KeyCount; i++)
            {
                const int from = i < CharKeys ? i % 10 : ActionColumns[i - CharKeys], to = i < CharKeys ? from + 1 : ActionColumns[i - CharKeys + 1];
                const float x = left + from * (key + gap), y = top + pad + (i / 10) * (tall + gap);
                const D2D1_RECT_F r{ x, y, x + (to - from) * (key + gap) - gap, y + tall };
                const bool focus = s.Key == i;
                Fill(r, focus ? Light : S2, 1, 8);
                const std::wstring text = i < CharKeys ? std::wstring(1, KeyRows[s.Abc][i / 10][i % 10])
                    : i == KeyOrder ? std::wstring(s.Abc ? L"QWERTY" : L"ABC") : i == KeySpace ? Text::HintSpace() : i == KeyErase ? Text::HintErase() : Text::HintDone();
                const auto label = Lay(text, Face::Text, 24, SemiBold);
                Put(label, x + (r.right - x - label.Width) / 2, y + (tall - label.Height) / 2, focus ? Black : Soft);
                Mark(Part::Key, i, r, focus);
            }
        }

        void Games(const State& s)
        {
            const auto list = List(s);
            const int count = static_cast<int>(list.size()), cols = (std::max)(1, s.Cols);
            float y = MainTop - scene->Scroll;
            // Nothing of the page is drawn behind the top bar; from the third row on, nor the cut row above the one before the focus.
            const bool deep = s.In == Zone::Grid && s.Gi / cols >= 2;
            rt->PushAxisAlignedClip({ 0, deep ? 180.0f : 108.0f, width, 1080 }, D2D1_ANTIALIAS_MODE_ALIASED);
            if (HeroOn(s))
            {
                Hero(s, y);
                y += HeroHeight + BlockGap;
            }
            FilterRow(s, y);
            y += FilterHeight + BlockGap;
            if (!count) Put(Lay(s.Query.empty() ? Text::NoGames() : Text::NoMatch(), Face::Text, 22, Normal), Margin, y + 40, S3);
            const int focus = s.In == Zone::Grid ? s.Gi : -1;
            const auto cell = [&](int k)
            {
                const float top = y + (k / cols) * RowPitch;
                if (top + RowPitch > 0 && top < 1080) Cell(s, s.Games[list[k]], k, Margin + (k % cols) * (CoverWidth + ColumnGap), top, k == focus);
            };
            for (int k = 0; k < count; k++) if (k != focus) cell(k);
            if (focus >= 0 && focus < count) cell(focus); // last: its shadow and ring lie over its neighbours
            rt->PopAxisAlignedClip();
            if (s.Keys) Keyboard(s);
        }

        void Detail(const State& s)
        {
            const auto g = Find(s, s.Detail);
            if (!g) return;
            Wash(*g, { -60, -60, width + 60, 1140 }, 0.55f);
            // from above the screen: while the page slides in from a little lower, the shade still reaches the top
            Across({ 0, -20, width, 1080 }, { { 0, C(Dark, 1) }, { 0.45f, C(Dark, 0.85f) }, { 1, C(Dark, 0.5f) } });
            const D2D1_RECT_F cover{ 120, 170, 540, 800 };
            Shadow(cover, 14, 30, 80, 0.8f);
            Cover(*g, cover, 14, 48, 28, 0.094f);
            const float x = 620, w = width - x - 120;
            float y = 190 - scene->Scroll;
            const auto title = Lay(g->Name, Face::Display, 80, Bold, 81.6f, w, 2, -0.8f);
            Put(title, x, y, Light);
            y += title.Height + 18;
            std::vector<std::pair<const wchar_t*, std::wstring>> rows{ { Text::RowStore(), Store(g->Launcher) },
                { Text::RowLastPlayed(), When(g->LastPlayed, scene->Now, scene->Offset) }, { Text::RowProfile(), ProfileOf(s, *g) } };
            if (g->Minutes > 0) rows.push_back({ Text::RowTimePlayed(), Duration(g->Minutes) }); // no session in the history: no line
            float labels = 0;
            for (const auto& row : rows) labels = (std::max)(labels, Lay(row.first, Face::Text, 24, Normal).Width);
            for (const auto& row : rows)
            {
                Put(Lay(row.first, Face::Text, 24, Normal), x, y, S3);
                Put(Lay(row.second, Face::Text, 24, Normal, 0, w - labels - 34), x + labels + 34, y, Light);
                y += 31.2f + 14;
            }
            y += 50 - 14;
            const bool now = s.Running && Find(s, s.Now.Id) == g, favorite = IsFavorite(s, g->Id);
            const float first = Button(x, y, 0xE768, now ? Text::BackToGame() : Text::Play(), true, s.Di == 0, Part::PageButton, 0);
            const float second = Button(x + first + 18, y, favorite ? 0xE735 : 0xE734, favorite ? Text::Unfavorite() : Text::Favorite(), false, s.Di == 1, Part::PageButton, 1);
            const bool hidden = IsHidden(s, g->Id);
            Button(x + first + 18 + second + 18, y, hidden ? 0xE7B3 : 0xED1A, hidden ? Text::Unhide() : Text::Hide(), false, s.Di == 2, Part::PageButton, 2);
            if (!PageOn(s)) return; // its rows come when the engine has said them
            y += 62 + 34;
            const float rw = (std::min)(w, 940.0f);
            const wchar_t* const names[SheetSettings] = { Text::RowFpsLimit(), Text::RowGpuProfile(), Text::RowHdr(), Text::RowVibrance(), Text::RowLight() };
            for (int i = 0; i < SheetSettings; i++, y += SheetRow) PageRow(s, SheetFps + i, names[i], SettingText(s, i), x, y, rw, SettingGrey(s, i));
            PageRow(s, SheetCaptures, Text::RowCaptures(), {}, x, y, rw, false);
            y += SheetRow + 20;
            Put(Lay(s.Page.Sessions.empty() ? Text::NoSessions() : Text::SessionsTitle(), Face::Text, 21, Normal, 0, rw - 40), x + 20, y, S3);
            y += 40;
            for (int i = 0; i < static_cast<int>(s.Page.Sessions.size()); i++, y += SheetRow)
                if (y < 1080 && y + SheetRow > 0) PageRow(s, SheetSessions + i, SessionText(s.Page.Sessions[i], scene->Offset), {}, x, y, rw, false);
        }

        /// A row of the game's page: its name, and a setting's value at its right, between the arrows that change it; a grey one
        /// says why instead, with no arrows.
        void PageRow(const State& s, int index, const std::wstring& name, const std::wstring& value, float x, float y, float w, bool grey)
        {
            const bool focus = s.Di == index;
            const D2D1_RECT_F r{ x, y, x + w, y + SheetRow - 6 };
            const float mid = y + (SheetRow - 6) / 2, room = value.empty() ? w - 40 : 250;
            if (focus)
            {
                Fill(r, S2, Lit(Part::PageButton), 9);
                Border(r, Light, Lit(Part::PageButton), 9, 2);
            }
            const auto label = Lay(name, Face::Text, 22, Normal, 0, room);
            Put(label, x + 20, mid - label.Height / 2, Light);
            if (grey)
            {
                const auto why = Lay(value, Face::Text, 20, Normal, 0, w - 40 - room - 18);
                Put(why, r.right - 20 - why.Width, mid - why.Height / 2, S3);
            }
            else if (!value.empty()) Pick(r.right - 20, mid, value, w - 40 - room - 18, true, false);
            Mark(Part::PageButton, index, r, focus);
        }

        void Switch(float right, float mid, bool on)
        {
            const D2D1_RECT_F r{ right - 58, mid - 15, right, mid + 15 };
            Fill(r, on ? Light : S2, 1, 15);
            if (!on) Border(r, Line2, 1, 15, 1);
            rt->FillEllipse(D2D1::Ellipse({ r.left + (on ? 42.0f : 14.0f), mid }, 10, 10), Brush(on ? Dark : S3));
        }
        /// A value changed with left and right: its name between two arrows, ending at `right`. Without the arrows: nothing to
        /// choose from (the name stays where it is with them). Taken: the arrows are lit, each on a card, as buttons to press.
        void Pick(float right, float mid, const std::wstring& value, float room, bool arrows, bool held)
        {
            const auto label = Lay(value, Face::Text, 23, Normal, 0, (std::max)(40.0f, room - 60));
            const float x = right - 16 - 14 - label.Width;
            Put(label, x, mid - label.Height / 2, Soft);
            if (!arrows) return;
            const float cx[] = { right - 8, x - 14 - 8 };
            if (held) for (const float c : cx) Fill({ c - 13, mid - 15, c + 13, mid + 15 }, Light, 1, 6);
            Icon(0xE76C, cx[0], mid, 16, held ? Dark : S3);
            Icon(0xE76B, cx[1], mid, 16, held ? Dark : S3);
        }
        void ControlRow(const State& s, Control control, const wchar_t* name, float x, float y, float w)
        {
            const bool focus = s.Ci == static_cast<int>(control), held = focus && s.Held, steps = Steps(s, control);
            const D2D1_RECT_F r{ x, y, x + w, y + 68 };
            const float mid = y + 34, right = r.right - 20, room = w - 40 - 270 - 18;
            if (focus)
            {
                Fill(r, S2, Lit(Part::Control), 9);
                Border(r, Light, Lit(Part::Control), 9, 2);
            }
            const auto label = Lay(name, Face::Text, 23, Normal, 0, 270);
            Put(label, x + 20, mid - label.Height / 2, Light);
            if (control == Control::Volume)
            {
                const float track = right - 300, at = track + 3.0f * s.Volume;
                Fill({ track, mid - 3, right, mid + 3 }, S2, 1, 3);
                if (s.Volume > 0) Fill({ track, mid - 3, at, mid + 3 }, Light, 1, 3);
                // Taken: the knob grows and gets a ring, as one held.
                if (held) rt->DrawEllipse(D2D1::Ellipse({ at, mid }, 17, 17), Brush(Light), 2); // inside the row at 100 %, clear of the number at 0 %
                rt->FillEllipse(D2D1::Ellipse({ at, mid }, held ? 12.0f : 10.0f, held ? 12.0f : 10.0f), Brush(Light));
                const auto value = Lay(s.Muted ? std::wstring(Text::Muted()) : std::to_wstring(s.Volume) + L"%", Face::Text, 23, Normal);
                Put(value, track - 16 - 10 - value.Width, mid - value.Height / 2, Soft);
            }
            else if (control == Control::Mute) Switch(right, mid, s.Muted);
            else if (control == Control::Gamemode) Switch(right, mid, s.Gamemode);
            // With nothing else to choose (one output, one profile, one screen connected): no arrows, and A takes nothing.
            else if (control == Control::Output) Pick(right, mid, s.Outputs.empty() ? std::wstring() : s.Outputs[s.Out].Name, room, steps, held);
            else if (control == Control::Profile) Pick(right, mid, s.Profiles.empty() ? std::wstring() : s.Profiles[s.Profile], room, steps, held);
            else if (control == Control::Where)
                Pick(right, mid, s.Where == 1 ? Text::WhereExtend() : s.Where == 2 ? Text::WhereDuplicate() : Text::WhereOne(), room, steps, held);
            else if (control == Control::Sounds) Switch(right, mid, s.Sounds);
            else if (control == Control::OpenSound) Pick(right, mid, s.OpenDeep ? Text::OpenSoundOther() : Text::OpenSoundDefault(), room, steps, held);
            // TV mode: on or off once a TV is chosen; its setup row shows the TV chosen; the notices' row how many there are
            else if (control == Control::Tv) { if (s.TvConfigured) Switch(right, mid, s.Tv); else Pick(right, mid, Text::TvNotSetUp(), room, false, false); }
            else if (control == Control::TvSetup)
                Pick(right, mid, s.TvScreen >= 0 && s.TvScreen < static_cast<int>(s.TvScreens.size()) ? s.TvScreens[s.TvScreen] : std::wstring(), room, false, false);
            else if (control == Control::Alerts)
            {
                wchar_t count[16]{};
                swprintf_s(count, Text::AlertsCount(), static_cast<int>(s.Alerts.size()));
                Pick(right, mid, s.Alerts.empty() ? Text::AlertsNone() : count, room, false, false);
            }
            else if (control == Control::Pads) Icon(0xE76C, right - 8, mid, 16, S3); // opens the controllers' card
            else if (s.Hdr >= 0) Switch(right, mid, s.Hdr == 1);
            else Pick(right, mid, Text::NotAvailable(), room, false, false); // this screen has no HDR
            Mark(Part::Control, static_cast<int>(control), r, focus);
        }
        void Tile(const State& s, Control control, wchar_t icon, const wchar_t* name, const D2D1_RECT_F& r, bool wide)
        {
            const bool focus = s.Ci == static_cast<int>(control);
            const float cx = (r.left + r.right) / 2, cy = (r.top + r.bottom) / 2;
            const float lit = focus ? Lit(Part::Control) : 0;
            Fill(r, Mix(S1, S2, lit), 1, 10); // one fill of the color between: two, one over the other, would change the round corners' edge
            if (focus) Border(r, Light, lit, 10, 2);
            const auto label = Lay(name, Face::Text, 21, Normal, 0, r.right - r.left - (wide ? 80 : 16));
            if (wide)
            {
                const float x = cx - (24 + 12 + label.Width) / 2;
                Icon(icon, x + 12, cy, 24, Light);
                Put(label, x + 36, cy - label.Height / 2, Light);
            }
            else
            {
                const float top = cy - (30 + 12 + label.Height) / 2;
                Icon(icon, cx, top + 15, 30, Light);
                Put(label, cx - label.Width / 2, top + 42, Light);
            }
            Mark(Part::Control, static_cast<int>(control), r, focus);
        }
        void BlockAt(const D2D1_RECT_F& r, wchar_t icon, const wchar_t* title)
        {
            Fill(r, Block, 0.949f, 14);
            Border(r, Line, 1, 14, 1);
            const auto label = Lay(title, Face::Text, 19, SemiBold);
            Icon(icon, r.left + 27 + 9.5f, r.top + 19 + label.Height / 2, 19, S3);
            Put(label, r.left + 27 + 19 + 10, r.top + 19, S3);
        }
        void Controls(const State& s)
        {
            const float column = (width - 2 * Margin - 26) / 2, head = 24.7f + 12, top = MainTop, second = Margin + column + 26;
            // The Sound block has five rows; the second row of blocks is as tall as Display's four (TV mode's two, phase 26d).
            const float rowsHigh = 19 + head + 5 * 68 + 15, tilesHigh = 19 + head + 4 * 68 + 15, inner = column - 38;
            BlockAt({ Margin, top, Margin + column, top + rowsHigh }, 0xE767, Text::BlockSound());
            BlockAt({ second, top, second + column, top + rowsHigh }, 0xE7FC, Text::BlockGame()); // as tall as its neighbour, as a grid row is
            float y = top + 19 + head;
            ControlRow(s, Control::Volume, Text::Volume(), Margin + 19, y, inner);
            ControlRow(s, Control::Mute, Text::Mute(), Margin + 19, y + 68, inner);
            ControlRow(s, Control::Output, Text::Output(), Margin + 19, y + 136, inner);
            ControlRow(s, Control::Sounds, Text::MenuSounds(), Margin + 19, y + 204, inner);
            ControlRow(s, Control::OpenSound, Text::OpenSound(), Margin + 19, y + 272, inner);
            ControlRow(s, Control::Gamemode, Text::Gamemode(), second + 19, y, inner);
            ControlRow(s, Control::Profile, Text::Profile(), second + 19, y + 68, inner);
            ControlRow(s, Control::Alerts, Text::AlertsRow(), second + 19, y + 136, inner);
            ControlRow(s, Control::Pads, Text::PadsRow(), second + 19, y + 204, inner);
            // The second row, as the preview's grid lays its four blocks: Display at the left, as tall as Power beside it.
            const float below = top + rowsHigh + 26, tile = (inner - 36) / 4;
            BlockAt({ Margin, below, Margin + column, below + tilesHigh }, 0xE7F4, Text::BlockDisplay());
            BlockAt({ second, below, second + column, below + tilesHigh }, 0xE7E8, Text::BlockPower());
            y = below + 19 + head;
            ControlRow(s, Control::Where, Text::Where(), Margin + 19, y, inner);
            ControlRow(s, Control::Hdr, Text::Hdr(), Margin + 19, y + 68, inner);
            ControlRow(s, Control::Tv, Text::TvMode(), Margin + 19, y + 136, inner);
            ControlRow(s, Control::TvSetup, Text::TvSetUp(), Margin + 19, y + 204, inner);
            const struct { Control What; wchar_t Icon; const wchar_t* Name; } tiles[] = { { Control::Sleep, 0xE708, Text::Sleep() },
                { Control::Restart, 0xE72C, Text::Restart() }, { Control::Shutdown, 0xE7E8, Text::Shutdown() }, { Control::Lock, 0xE72E, Text::Lock() } };
            for (int i = 0; i < 4; i++)
            {
                const float x = second + 19 + i * (tile + 12);
                Tile(s, tiles[i].What, tiles[i].Icon, tiles[i].Name, { x, y, x + tile, y + 120 }, false);
            }
            Tile(s, Control::Desktop, 0xE737, Text::Desktop(), { second + 19, y + 132, second + 19 + inner, y + 202 }, true);
        }

        /// The clips and the screenshots, the newest first: each one's picture (its middle, in the tile's shape), what it is at the
        /// bottom left and a clip's length at the bottom right. The tiles share the screen's width, CaptureCols a row.
        void Captures(const State& s)
        {
            const int count = static_cast<int>(s.Captures.size()), cols = (std::max)(1, s.CaptureCols);
            const float y = MainTop - scene->Scroll, tile = (width - 2 * Margin - (cols - 1) * CaptureGap) / cols;
            drawing++;
            if (shelf) { std::lock_guard held(shelf->Lock); shelf->Wanted.clear(); } // what the screen showed before isn't wanted now
            // Nothing of the page is drawn behind the top bar; from the third row on, nor the cut row above the one before the focus.
            const float clip = s.Ki / cols >= 2 ? 180.0f : 108.0f;
            rt->PushAxisAlignedClip({ 0, clip, width, 1080 }, D2D1_ANTIALIAS_MODE_ALIASED);
            std::wstring note = count ? Text::CapturesNote() : Text::NoCaptures();
            if (s.FromPage) // a game's, from its page: whose they are, and which session's
            {
                const auto game = Find(s, s.Detail);
                note = game ? game->Name : std::wstring();
                if (s.PageSession >= 0 && s.PageSession < static_cast<int>(s.Page.Sessions.size())) note += L"  \u00B7  " + SessionText(s.Page.Sessions[s.PageSession], scene->Offset);
                if (!count) note += std::wstring(L"  \u00B7  ") + Text::NoCapturesHere();
            }
            Put(Lay(note, Face::Text, 21, Normal, 0, width - 2 * Margin), Margin, y, S3);
            for (int k = 0; k < count; k++)
            {
                const float left = Margin + (k % cols) * (tile + CaptureGap), top = y + CaptureTop - MainTop + (k / cols) * (CaptureHeight + CaptureGap);
                if (top + CaptureHeight <= clip || top >= 1080) continue;
                const auto& c = s.Captures[k];
                const D2D1_RECT_F r{ left, top, left + tile, top + CaptureHeight };
                const bool focus = k == s.Ki;
                if (focus) Ring(r, White, 0.188f * Lit(Part::Capture), 10, 4);
                Fill(r, Block, 1, 10);
                if (const auto picture = Thumb(c, Px(tile), Px(CaptureHeight))) Picture(picture, r, 10);
                if (focus) Border(r, Light, Lit(Part::Capture), 10, 2);
                Icon(c.Clip ? 0xE714 : 0xEB9F, r.left + 14 + 11, r.bottom - 14 - 11 + 1, 22, Black, 0.6f); // a shade: the picture may be light
                Icon(c.Clip ? 0xE714 : 0xEB9F, r.left + 14 + 11, r.bottom - 14 - 11, 22, Light);
                if (const auto length = ClipLength(c.Seconds); c.Clip && !length.empty())
                {
                    const auto label = Lay(length, Face::Text, 18, Normal);
                    const D2D1_RECT_F box{ r.right - 14 - label.Width - 18, r.bottom - 14 - label.Height - 6, r.right - 14, r.bottom - 14 };
                    Fill(box, Black, 0.733f, 6);
                    Put(label, box.left + 9, box.top + 3, Light);
                }
                Mark(Part::Capture, k, r, focus);
            }
            rt->PopAxisAlignedClip();
            if (thumbs.size() > 48) std::erase_if(thumbs, [&](const auto& kept) { return kept.second.Frame != drawing; }); // those of rows scrolled away
            if (shelf) shelf->Wake.notify_one();
        }

        /// A card in the notice's place, as wide as one, with its title and text; returns the card and where its content starts.
        D2D1_RECT_F CardAt(const wchar_t* title, wchar_t icon, const wchar_t* text, float contentHigh, float& y)
        {
            const float w = 900, x = (width - w) / 2, left = x + 35;
            const auto heading = Lay(title, Face::Display, 30, Bold);
            const auto body = Lay(text, Face::Text, 22, Normal, 28.6f, w - 70, 6);
            const float h = 31 + heading.Height + 8 + body.Height + 24 + contentHigh + 31;
            y = 1080 - 120 - h;
            const D2D1_RECT_F r{ x, y, x + w, y + h };
            Shadow(r, 14, 30, 80, 0.93f);
            Fill(r, Card, 1, 14);
            Border(r, Line2, 1, 14, 1);
            y += 31;
            Icon(icon, left + 14, y + heading.Height / 2, 28, Light);
            Put(heading, left + 28 + 14, y, Light);
            y += heading.Height + 8;
            Put(body, left, y, Soft);
            y += body.Height + 24;
            return r;
        }

        /// TV mode's setup: the TV, the sound and HDR, each changed with left and right, then Save and Cancel.
        void TvSetupNote(const State& s)
        {
            float y = 0;
            const auto r = CardAt(Text::TvSetupTitle(), 0xE7F4, Text::TvSetupText(), 3 * 68 + 20 + 62, y);
            const float x = r.left + 20, w = r.right - r.left - 40;
            const std::wstring screen = s.TvScreens.empty() ? Text::TvNoScreen() : s.TvScreen < 0 ? L"\u2014" : s.TvScreens[s.TvScreen];
            const std::wstring sound = s.TvOutput < 0 || s.TvOutput >= static_cast<int>(s.Outputs.size()) ? Text::TvLeaveSound() : s.Outputs[s.TvOutput].Name;
            const std::wstring hdr = s.TvHdr == 1 ? Text::TvHdrOn() : s.TvHdr == 0 ? Text::TvHdrOff() : Text::TvHdrAsIs();
            const struct { const wchar_t* Name; const std::wstring& Value; } rows[] = { { Text::TvScreen(), screen }, { Text::TvSound(), sound }, { Text::TvHdr(), hdr } };
            for (int i = 0; i < 3; i++)
            {
                const D2D1_RECT_F row{ x, y, x + w, y + 68 };
                const bool focus = s.Ti == i;
                if (focus) { Fill(row, S2, Lit(Part::NoticeButton), 9); Border(row, Light, Lit(Part::NoticeButton), 9, 2); }
                const auto label = Lay(rows[i].Name, Face::Text, 23, Normal, 0, 270);
                Put(label, x + 20, y + 34 - label.Height / 2, Light);
                Pick(row.right - 20, y + 34, rows[i].Value, w - 330, i != 0 || s.TvScreens.size() > 1 || s.TvScreen < 0, focus);
                Mark(Part::NoticeButton, i, row, focus);
                y += 68;
            }
            y += 20;
            const float first = Button(r.left + 35, y, 0xE74E, Text::TvSave(), true, s.Ti == 3, Part::NoticeButton, 3);
            Button(r.left + 35 + first + 16, y, 0xE711, Text::TvCancel(), false, s.Ti == 4, Part::NoticeButton, 4);
        }

        /// The notices' list, the newest first (as many as fit); A or B closes it.
        void AlertsNote(const State& s)
        {
            const int rows = (std::min)(8, static_cast<int>(s.Alerts.size()));
            float y = 0;
            const auto r = CardAt(Text::AlertsTitle(), 0xEA8F, s.Alerts.empty() ? Text::AlertsEmpty() : L"", rows * 40.0f + (rows ? 16 : 0) + 62, y);
            for (int i = 0; i < rows; i++)
            {
                const auto line = Lay(AlertText(s.Alerts[i]), Face::Text, 22, Normal, 0, r.right - r.left - 110);
                Icon(s.Alerts[i].Kind == AlertKind::Battery ? 0xEBA0 : s.Alerts[i].Kind == AlertKind::Crash ? 0xE783 : 0xE896, r.left + 35 + 11, y + 20, 22, Soft);
                Put(line, r.left + 35 + 22 + 14, y + 20 - line.Height / 2, Light);
                y += 40;
            }
            if (rows) y += 16;
            Button(r.left + 35, y, 0xE711, Text::AlertsClose(), true, true, Part::NoticeButton, 0);
        }

        /// A row of a card: its name, lit when in focus; returns its box.
        D2D1_RECT_F CardRow(const wchar_t* name, float x, float y, float w, float h, bool focus, int index)
        {
            const D2D1_RECT_F row{ x, y, x + w, y + h };
            if (focus) { Fill(row, S2, Lit(Part::NoticeButton), 9); Border(row, Light, Lit(Part::NoticeButton), 9, 2); }
            const auto label = Lay(name, Face::Text, 23, Normal, 0, w - 40 - 320);
            Put(label, x + 20, y + h / 2 - label.Height / 2, Light);
            Mark(Part::NoticeButton, index, row, focus);
            return row;
        }

        /// The controllers' card: the light bar's mode and its one color (changed with left and right), the test and Steam's
        /// overlay.
        void PadsNote(const State& s)
        {
            float y = 0;
            const auto r = CardAt(Text::PadsTitle(), 0xE7FC, Text::PadsText(), 4 * 68 + 20 + 62, y);
            const float x = r.left + 20, w = r.right - r.left - 40;
            const wchar_t* const modes[LightModeCount] = { Text::LightOwn(), Text::LightFixed(), Text::LightBattery(), Text::LightGame(), Text::LightOff() }; // by the mode's number
            const wchar_t* const names[] = { Text::LightBar(), Text::LightColor(), Text::PadTestRow(), Text::OverlayRow() };
            const wchar_t* const overlay = s.Overlay == 1 ? Text::OverlayOn() : s.Overlay == 0 ? Text::OverlayOff() : s.Overlay == OverlayClosed ? Text::OverlayClosedRow()
                : s.Overlay == OverlayBusy ? Text::OverlayBusyRow() : Text::OverlayUnknownRow();
            for (int i = 0; i < 4; i++, y += 68)
            {
                const auto row = CardRow(names[i], x, y, w, 68, s.Pi == i, i);
                const float mid = y + 34;
                if (i == 0) Pick(row.right - 20, mid, modes[s.Light], 300, true, s.Pi == 0);
                else if (i == 1 && s.Light == LightOneColor) // the one color: its name, and the color itself beside it
                {
                    Pick(row.right - 20 - 44, mid, LightColorName(s.LightColor), 260, true, s.Pi == 1);
                    rt->FillEllipse(D2D1::Ellipse({ row.right - 20 - 14, mid }, 12, 12), Brush(LightColors[s.LightColor]));
                }
                else if (i == 1) Pick(row.right - 20, mid, L"\u2014", 300, false, false); // no color to choose in the other modes
                else if (i == 3) Pick(row.right - 20, mid, overlay, 300, false, false);
                else Icon(0xE76C, row.right - 28, mid, 16, S3);
            }
            y += 20;
            Button(r.left + 35, y, 0xE711, Text::AlertsClose(), true, s.Pi == 4, Part::NoticeButton, 4);
        }

        /// The controller test: where each stick is (and, once measured, the dead zone suggested for it as a ring and its rest in
        /// numbers), how far each trigger is pressed, and every button: lit while down, outlined once it was seen down.
        void PadTestNote(const State& s)
        {
            const auto& t = s.Test;
            const bool ps = s.Icons == Pad::PlayStation;
            float y = 0;
            const auto r = CardAt(Text::PadTestTitle(), 0xE7FC, t.Live ? Text::PadTestText() : Text::PadTestWaiting(), 348, y);
            const float left = r.left + 35, radius = 80, top = y + 30;
            const struct { int X, Y; const int* Rest; const wchar_t* Name; } sticks[] = { { t.Lx, t.Ly, t.Rest, Text::PadLeftStick() }, { t.Rx, t.Ry, t.Rest + 4, Text::PadRightStick() } };
            for (int i = 0; i < 2; i++)
            {
                const float cx = left + radius + i * 300.0f, cy = top + radius;
                Put(Lay(sticks[i].Name, Face::Text, 18, Normal), cx - radius, y, S3);
                rt->DrawEllipse(D2D1::Ellipse({ cx, cy }, radius, radius), Brush(Line2), 2);
                if (t.Rested && sticks[i].Rest[3] > 0)
                    rt->DrawEllipse(D2D1::Ellipse({ cx, cy }, radius * sticks[i].Rest[3] / 1000.0f, radius * sticks[i].Rest[3] / 1000.0f), Brush(S3), 1);
                rt->FillEllipse(D2D1::Ellipse({ cx + radius * sticks[i].X / 1000.0f, cy - radius * sticks[i].Y / 1000.0f }, 7, 7), Brush(Light));
                wchar_t rest[120]{};
                if (t.Rested) swprintf_s(rest, Text::PadRest(), sticks[i].Rest[2] / 1000.0, sticks[i].Rest[3] / 1000.0);
                if (t.Live) Put(Lay(t.Rested ? rest : Text::PadMeasuring(), Face::Text, 18, Normal, 0, 280), cx - radius, cy + radius + 10, Soft);
            }
            const int triggers[] = { t.L2, t.R2 };
            for (int i = 0; i < 2; i++)
            {
                const float bx = left + 640 + i * 80.0f, high = 2 * radius;
                Put(Lay(i ? (ps ? L"R2" : L"RT") : (ps ? L"L2" : L"LT"), Face::Text, 18, Normal), bx, y, S3);
                Fill({ bx, top, bx + 30, top + high }, S2, 1, 6);
                if (triggers[i] > 0) Fill({ bx, top + high * (1 - triggers[i] / 1000.0f), bx + 30, top + high }, Light, 1, 6);
                Put(Lay(std::to_wstring(triggers[i] / 10) + L"%", Face::Text, 18, Normal), bx, top + high + 10, Soft);
            }
            // the buttons, by the names on the controller in use, in the order of the test's bits
            static const wchar_t* const xbox[] = { L"\u2191", L"\u2193", L"\u2190", L"\u2192", L"A", L"B", L"X", L"Y", L"LB", L"RB", L"View", L"Menu", L"LS", L"RS", L"Home" };
            static const wchar_t* const play[] = { L"\u2191", L"\u2193", L"\u2190", L"\u2192", L"\u2715", L"\u25CB", L"\u25A1", L"\u25B3", L"L1", L"R1", L"Share", L"Options", L"L3", L"R3",
                L"PS", L"Pad", L"Mute" };
            const int count = static_cast<int>(ps ? std::size(play) : std::size(xbox));
            float cx = left, cy = top + 2 * radius + 52;
            for (int i = 0; i < count; i++)
            {
                const auto label = Lay(ps ? play[i] : xbox[i], Face::Text, 17, SemiBold);
                const float cw = (std::max)(44.0f, label.Width + 24);
                if (cx + cw > r.right - 35) { cx = left; cy += 40; }
                const D2D1_RECT_F chip{ cx, cy, cx + cw, cy + 32 };
                const bool down = (t.Buttons >> i & 1) != 0, seen = (t.Seen >> i & 1) != 0;
                Fill(chip, down ? Light : S2, 1, 6);
                if (seen && !down) Border(chip, Light, 1, 6, 2);
                Put(label, cx + (cw - label.Width) / 2, cy + (32 - label.Height) / 2, down ? Dark : seen ? Light : S3);
                cx += cw + 8;
            }
        }

        /// A notice in the bottom right corner: no focus, nothing to press; it goes by itself.
        void Corner(const std::wstring& text)
        {
            const auto laid = Lay(text, Face::Text, 21, Normal, 27.3f, 560, 3);
            const float w = laid.Width + 46 + 34, h = (std::max)(laid.Height, 24.0f) + 30, x = width - Margin - w, y = 1080 - 120 - h;
            const D2D1_RECT_F r{ x, y, x + w, y + h };
            Shadow(r, 10, 20, 50, 0.8f);
            Fill(r, Card, 1, 10);
            Border(r, Line2, 1, 10, 1);
            Icon(0xEA8F, x + 23 + 11, y + h / 2, 22, Soft);
            Put(laid, x + 23 + 34, y + 15, Light);
        }

        /// One capture over the whole screen, on black. A screenshot: the whole of it, as large as fits, never cut (the hints lie
        /// over its foot). A clip is the window's to play, above ViewBottom: here only how far it has played, under that line.
        /// One that can't be shown says so.
        void Viewer(const State& s)
        {
            Fill({ 0, 0, width, 1080 }, Black);
            if (s.Ki < 0 || s.Ki >= static_cast<int>(s.Captures.size())) return;
            const auto& c = s.Captures[s.Ki];
            bool failed = c.Clip && s.Clip.Failed;
            if (!c.Clip)
            {
                bool waiting = false;
                if (const auto picture = Whole(c, waiting))
                {
                    const auto size = picture->GetSize();
                    const float fit = (std::min)(width / size.width, 1080 / size.height), w = size.width * fit, h = size.height * fit;
                    rt->DrawBitmap(picture, { (width - w) / 2, (1080 - h) / 2, (width + w) / 2, (1080 + h) / 2 }, 1, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR);
                }
                else failed = !waiting;
            }
            else if (!failed)
            {
                const float y = ViewBottom + 16, right = width - Margin;
                const auto time = Lay(ClipLength(s.Clip.At) + (s.Clip.Length > 0 ? L" / " + ClipLength(s.Clip.Length) : L""), Face::Text, 18, Normal);
                const float end = right - time.Width - 18;
                Fill({ Margin, y - 2, end, y + 2 }, Line2, 1, 2);
                if (s.Clip.Length > 0 && s.Clip.At > 0)
                    Fill({ Margin, y - 2, Margin + (end - Margin) * (std::min)(1.0f, static_cast<float>(s.Clip.At) / s.Clip.Length), y + 2 }, Light, 1, 2);
                Put(time, right - time.Width, y - time.Height / 2, Soft);
            }
            if (failed)
            {
                const auto text = Lay(Text::ViewerFailed(), Face::Text, 24, Normal);
                Put(text, (width - text.Width) / 2, 540 - text.Height / 2, S3);
            }
        }

        void Note(const State& s)
        {
            if (s.Note == Notice::TvSetup) { TvSetupNote(s); return; }
            if (s.Note == Notice::Alerts) { AlertsNote(s); return; }
            if (s.Note == Notice::Pads) { PadsNote(s); return; }
            if (s.Note == Notice::PadTest) { PadTestNote(s); return; }
            const bool bar = s.Note == Notice::GameBar, display = s.Note == Notice::Display, overlay = s.Note == Notice::SteamOverlay;
            const bool turnOn = s.Overlay == 0; // the overlay's question is about the other state
            const float w = 900, x = (width - w) / 2, left = x + 35;
            wchar_t count[200]{}; // the Display notice's text says the seconds left
            if (display) swprintf_s(count, Text::DisplayText(), s.Seconds);
            const auto title = Lay(overlay ? (turnOn ? Text::OverlayOnTitle() : Text::OverlayOffTitle()) : display ? Text::DisplayTitle() : bar ? Text::GameBarTitle() : Text::StuckTitle(), Face::Display, 30, Bold);
            const auto body = Lay(overlay ? (turnOn ? Text::OverlayOnText() : Text::OverlayOffText()) : display ? count : bar ? Text::GameBarText() : Text::StuckText(), Face::Text, 22, Normal, 28.6f, w - 70, 6);
            const float h = 31 + title.Height + 8 + body.Height + 24 + 62 + 31;
            float y = 1080 - 120 - h;
            const D2D1_RECT_F r{ x, y, x + w, y + h };
            Shadow(r, 14, 30, 80, 0.93f);
            Fill(r, Card, 1, 14);
            Border(r, Line2, 1, 14, 1);
            y += 31;
            Icon(overlay ? 0xE7FC : display ? 0xE7F4 : 0xE7BA, left + 14, y + title.Height / 2, 28, Light);
            Put(title, left + 28 + 14, y, Light);
            y += title.Height + 8;
            Put(body, left, y, Soft);
            y += body.Height + 24;
            // The Game Bar's: the recommended button is the light one. The game that didn't close: waiting is, never "Force". The
            // switch of screens: keeping is (what A answers), and going back needs no press at all. Steam's overlay: cancelling
            // is (Steam isn't closed by a press made in a hurry).
            const bool second = bar || overlay;
            const float first = Button(left, y, display || overlay ? 0xE73E : bar ? 0xE711 : 0xE823,
                overlay ? Text::OverlayYes() : display ? Text::DisplayKeep() : bar ? Text::GameBarClose() : Text::StuckWait(), !second, s.Ni == 0, Part::NoticeButton, 0);
            Button(left + first + 16, y, overlay ? 0xE711 : display ? 0xE72B : bar ? 0xE74D : 0xE711,
                overlay ? Text::TvCancel() : display ? Text::DisplayBackNow() : bar ? Text::GameBarRemove() : Text::StuckForce(), second, s.Ni == 1, Part::NoticeButton, 1);
        }

        void Toast(const std::wstring& text)
        {
            const auto laid = Lay(text, Face::Text, 21, Normal, 27.3f, (std::min)(1200.0f, width - 200), 4);
            const float w = laid.Width + 46, h = laid.Height + 30, x = (width - w) / 2, y = 120;
            const D2D1_RECT_F r{ x, y, x + w, y + h };
            Shadow(r, 10, 20, 50, 0.8f);
            Fill(r, Card, 1, 10);
            Border(r, Line2, 1, 10, 1);
            Put(laid, x + 23, y + 15, Light);
        }

        void Paint(const Scene& sc, std::vector<Box>* out)
        {
            scene = &sc;
            boxes = out;
            if (boxes) boxes->clear();
            const State& s = *sc.S;
            scale = sc.Height / 1080;
            width = sc.Width / scale;
            whole = D2D1::Matrix3x2F::Scale(scale, scale);
            // Play was pressed: the scene comes a little closer as it goes dark.
            if (sc.Leaving > 0) whole = whole * D2D1::Matrix3x2F::Scale(1 + 0.04f * sc.Leaving, 1 + 0.04f * sc.Leaving, { sc.Width / 2, sc.Height / 2 });
            base = whole;
            rt->SetTransform(base);
            rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
            rt->Clear(C(Dark));
            // A page comes in under the top bar and the foot, which stay; the glow behind the tabs changes by itself (Backdrop).
            // A game's page and the viewer have neither the glow nor the top bar.
            const bool page = s.On == Screen::Detail || s.On == Screen::Viewer;
            if (s.On != Screen::Viewer) { shown = nullptr; shownKey.clear(); } // the viewer's picture goes with the viewer
            if (!page) Backdrop(s);
            Coming(Moved::Page, 18, [&]
            {
                if (s.On == Screen::Detail) Detail(s);
                else if (s.On == Screen::Viewer) Viewer(s);
                else if (s.On == Screen::Games) Games(s);
                else if (s.On == Screen::Captures) Captures(s);
                else Controls(s);
            });
            if (!page) TopBar(s);
            Foot(s);
            if (s.Note != Notice::None) Coming(Moved::Note, 24, [&] { Note(s); });
            if (!sc.Toast.empty()) Coming(Moved::Toast, -12, [&] { Toast(sc.Toast); });
            if (!sc.Corner.empty()) Corner(sc.Corner);
            if (sc.Dim > 0) Fill({ 0, 0, width, 1080 }, Dark, 0.85f * sc.Dim); // idle: the window darkens over itself (never the screen's own brightness)
            // Couch mode opening comes out of the dark; after Play the scene goes into it.
            if (const float dark = (std::max)(1 - At(Moved::Open), sc.Leaving); dark > 0) Fill({ 0, 0, width, 1080 }, Dark, dark);
            rt->SetTransform(D2D1::Matrix3x2F::Identity());
        }
    };

    Painter::Painter() : impl_(std::make_unique<Impl>())
    {
        auto& i = *impl_;
        D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, i.d2d.put());
        if (i.d2d) i.d2d->CreateStrokeStyle(D2D1::StrokeStyleProperties(D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_LINE_JOIN_ROUND), nullptr, 0, i.round.put());
        DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(i.dw.put()));
        CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(i.wic.put()));
        if (!i.dw) return;
        if (HasFont(i.dw.get(), L"Segoe UI Variable Text")) i.families[0] = L"Segoe UI Variable Text";
        if (HasFont(i.dw.get(), L"Segoe UI Variable Display")) i.families[1] = L"Segoe UI Variable Display";
        if (HasFont(i.dw.get(), L"Segoe Fluent Icons")) i.families[2] = L"Segoe Fluent Icons";
    }

    Painter::~Painter()
    {
        if (!impl_->shelf) return;
        std::lock_guard held(impl_->shelf->Lock);
        impl_->shelf->Stop = true;
        impl_->shelf->Ready = nullptr;
        impl_->shelf->Wake.notify_one();
    }

    void Painter::Loaded(std::function<void()> ready)
    {
        if (impl_->shelf) return;
        impl_->shelf = std::make_shared<Shelf>();
        impl_->shelf->Ready = std::move(ready);
        std::thread(Work, impl_->shelf).detach();
    }

    ID2D1Factory* Painter::Factory() const { return impl_->d2d.get(); }

    void Painter::Draw(ID2D1RenderTarget* target, const Scene& scene, std::vector<Box>* boxes)
    {
        auto& i = *impl_;
        if (!target || !scene.S || !i.dw || scene.Height <= 0) return;
        if (i.rt != target)
        {
            Drop();
            i.rt = target;
            target->CreateSolidColorBrush(C(Dark), i.brush.put());
        }
        if (i.brush) i.Paint(scene, boxes);
    }

    void Painter::Drop()
    {
        impl_->bitmaps.clear();
        impl_->thumbs.clear();
        impl_->shown = nullptr;
        impl_->shownKey.clear();
        impl_->brush = nullptr;
        impl_->rt = nullptr;
    }

    bool Painter::Png(const Scene& scene, const std::wstring& path, std::vector<Box>* boxes)
    {
        auto& i = *impl_;
        const UINT w = static_cast<UINT>(scene.Width), h = static_cast<UINT>(scene.Height);
        com_ptr<IWICBitmap> bitmap;
        com_ptr<ID2D1RenderTarget> target;
        if (!i.d2d || !i.wic || !w || !h || w > 8192 || h > 8192
            || FAILED(i.wic->CreateBitmap(w, h, GUID_WICPixelFormat32bppPBGRA, WICBitmapCacheOnLoad, bitmap.put()))
            || FAILED(i.d2d->CreateWicBitmapRenderTarget(bitmap.get(), D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_SOFTWARE,
                D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED), 96, 96), target.put()))) return false;
        target->BeginDraw();
        Draw(target.get(), scene, boxes);
        const bool drawn = SUCCEEDED(target->EndDraw());
        Drop(); // its pictures belong to the target that goes away here
        target = nullptr;
        com_ptr<IWICStream> stream;
        com_ptr<IWICBitmapEncoder> encoder;
        com_ptr<IWICBitmapFrameEncode> frame;
        WICPixelFormatGUID format = GUID_WICPixelFormat32bppBGRA;
        return drawn && SUCCEEDED(i.wic->CreateStream(stream.put())) && SUCCEEDED(stream->InitializeFromFilename(path.c_str(), GENERIC_WRITE))
            && SUCCEEDED(i.wic->CreateEncoder(GUID_ContainerFormatPng, nullptr, encoder.put())) && SUCCEEDED(encoder->Initialize(stream.get(), WICBitmapEncoderNoCache))
            && SUCCEEDED(encoder->CreateNewFrame(frame.put(), nullptr)) && SUCCEEDED(frame->Initialize(nullptr)) && SUCCEEDED(frame->SetSize(w, h))
            && SUCCEEDED(frame->SetPixelFormat(&format)) && SUCCEEDED(frame->WriteSource(bitmap.get(), nullptr)) && SUCCEEDED(frame->Commit()) && SUCCEEDED(encoder->Commit());
    }
}
