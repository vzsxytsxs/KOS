// The drawing mode's marks, drawn in software onto the picture's pixels: a port of the screenshot editor's ShotDrawing.cs (the same
// discs along a Bresenham line, the same mask that colors each pixel once), with each size multiplied by the mark's scale, plus
// the eraser (a wide white pen) and the text (Windows' text drawing onto a copy of the pixels under it).
#include "PhotosCore.h"
#include <windows.h>
#include <algorithm>
#include <climits>
#include <cmath>
#include <cstdlib>
#include <initializer_list>
#include <cstring>
#include <new>

namespace KosPhotos
{
    Rect Rect::Intersect(const Rect& o) const { return { (std::max)(Left, o.Left), (std::max)(Top, o.Top), (std::min)(Right, o.Right), (std::min)(Bottom, o.Bottom) }; }
    Rect Rect::Union(const Rect& o) const
    {
        if (Empty()) return o;
        if (o.Empty()) return *this;
        return { (std::min)(Left, o.Left), (std::min)(Top, o.Top), (std::max)(Right, o.Right), (std::max)(Bottom, o.Bottom) };
    }

    int Scaled(int base, float scale)
    {
        if (!(scale >= 1)) scale = 1;           // also a NaN
        if (scale > 4096) scale = 4096;
        return (std::max)(1, static_cast<int>(std::lround(base * static_cast<double>(scale))));
    }

    int Thickness(Tool tool, float scale)
    {
        return Scaled(tool == Tool::Marker ? MarkerWidth : tool == Tool::Eraser ? EraserWidth : LineWidth, scale);
    }

    float MarkScale(int pictureWidth, int pictureHeight, int viewWidth, int viewHeight)
    {
        if (pictureWidth <= 0 || pictureHeight <= 0 || viewWidth <= 0 || viewHeight <= 0) return 1;
        const float scale = (std::max)(static_cast<float>(pictureWidth) / viewWidth, static_cast<float>(pictureHeight) / viewHeight);
        return scale > 1 ? scale : 1;
    }

    Point Head(Point from, Point tip, int side, int length)
    {
        const double pi = 3.14159265358979323846;
        const double angle = std::atan2(static_cast<double>(tip.Y) - from.Y, static_cast<double>(tip.X) - from.X) + pi + side * 25 * pi / 180;
        // .NET's Math.Round is to the nearest even; nearbyint is too (the default rounding mode), so the two heads land on the same pixel
        return { static_cast<int>(std::nearbyint(tip.X + length * std::cos(angle))), static_cast<int>(std::nearbyint(tip.Y + length * std::sin(angle))) };
    }

    namespace
    {
        Rect Bounds(const std::vector<Point>& points, int margin)
        {
            long long l = INT_MAX, t = INT_MAX, r = INT_MIN, b = INT_MIN;
            for (const Point& p : points) { l = (std::min<long long>)(l, p.X); t = (std::min<long long>)(t, p.Y); r = (std::max<long long>)(r, p.X); b = (std::max<long long>)(b, p.Y); }
            const auto clamp = [](long long v) { return static_cast<int>((std::max<long long>)(INT_MIN / 2, (std::min<long long>)(INT_MAX / 2, v))); };
            return { clamp(l - margin), clamp(t - margin), clamp(r + margin + 1), clamp(b + margin + 1) };
        }

        /// Which pixels of an area a mark covers, so each is colored once: Apply colors the pixels covered since its last call.
        class Mask
        {
        public:
            Mask(int width, Rect area) : _width(width), _area(area), _on(static_cast<size_t>(area.Width()) * static_cast<size_t>(area.Height())) {}

            void Disc(int cx, int cy, int r)
            {
                const long long limit = static_cast<long long>(r) * r + r;
                const long long top = (std::max)(static_cast<long long>(_area.Top), static_cast<long long>(cy) - r);
                const long long bottom = (std::min)(static_cast<long long>(_area.Bottom) - 1, static_cast<long long>(cy) + r);
                const long long left = (std::max)(static_cast<long long>(_area.Left), static_cast<long long>(cx) - r);
                const long long right = (std::min)(static_cast<long long>(_area.Right) - 1, static_cast<long long>(cx) + r);
                for (long long y = top; y <= bottom; y++)
                    for (long long x = left; x <= right; x++)
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= limit)
                        {
                            const size_t k = static_cast<size_t>(y - _area.Top) * static_cast<size_t>(_area.Width()) + static_cast<size_t>(x - _area.Left);
                            if (_on[k]) continue;
                            _on[k] = 1;
                            _fresh.push_back(static_cast<size_t>(y) * static_cast<size_t>(_width) + static_cast<size_t>(x));
                        }
            }

            /// Bresenham, a disc at each step.
            void Line(Point a, Point b, int thick)
            {
                const int r = (std::max)(0, thick / 2);
                long long x = a.X, y = a.Y;
                const long long dx = std::llabs(static_cast<long long>(b.X) - a.X), dy = -std::llabs(static_cast<long long>(b.Y) - a.Y);
                const int sx = a.X < b.X ? 1 : -1, sy = a.Y < b.Y ? 1 : -1;
                long long err = dx + dy;
                for (int guard = 0; guard < 200000; guard++)
                {
                    Disc(static_cast<int>(x), static_cast<int>(y), r);
                    if (x == b.X && y == b.Y) break;
                    const long long e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x += sx; }
                    if (e2 <= dx) { err += dx; y += sy; }
                }
            }

            void Apply(uint32_t* px, uint32_t rgb, uint8_t alpha)
            {
                const int cr = (rgb >> 16) & 0xFF, cg = (rgb >> 8) & 0xFF, cb = rgb & 0xFF;
                for (const size_t i : _fresh)
                {
                    const uint32_t o = px[i];
                    const int r = Blend((o >> 16) & 0xFF, cr, alpha), g = Blend((o >> 8) & 0xFF, cg, alpha), b = Blend(o & 0xFF, cb, alpha);
                    px[i] = 0xFF000000u | static_cast<uint32_t>(r) << 16 | static_cast<uint32_t>(g) << 8 | static_cast<uint32_t>(b);
                }
                _fresh.clear();
            }

        private:
            static int Blend(int under, int over, int alpha) { return (under * (255 - alpha) + over * alpha + 127) / 255; }
            int _width;
            Rect _area;
            std::vector<uint8_t> _on;
            std::vector<size_t> _fresh;
        };

        bool Stroke(Tool tool) { return tool == Tool::Pen || tool == Tool::Marker || tool == Tool::Eraser; }
        uint32_t ColorOf(Tool tool, uint32_t color) { return tool == Tool::Eraser ? EraserColor : color & 0xFFFFFF; }
        uint8_t AlphaOf(Tool tool) { return tool == Tool::Marker ? MarkerAlpha : static_cast<uint8_t>(255); }

        /// Text, with Windows' own text drawing: onto a copy of the pixels under it, copied back where the text put ink.
        Rect DrawWords(uint32_t* pixels, int width, int height, const Mark& m)
        {
            if (m.Text.empty() || m.Points.empty()) return {};
            const Point at = m.Points[0];
            if (at.X < 0 || at.Y < 0 || at.X >= width || at.Y >= height) return {};
            const HDC dc = CreateCompatibleDC(nullptr);
            if (!dc) return {};
            Rect changed;
            const HFONT font = CreateFontW(-Scaled(TextHeight, m.Scale), 0, 0, 0, 600, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, L"Segoe UI");
            const HGDIOBJ oldFont = SelectObject(dc, font);
            // wrapped at the picture's right edge and cut at its bottom, as the screenshot editor wraps at its selection's
            RECT measure{ 0, 0, width - at.X, 0 };
            DrawTextW(dc, m.Text.c_str(), static_cast<int>(m.Text.size()), &measure, DT_WORDBREAK | DT_CALCRECT | DT_NOPREFIX);
            const int w = (std::min)(width - at.X, (std::max)(1, static_cast<int>(measure.right))), h = (std::min)(height - at.Y, (std::max)(1, static_cast<int>(measure.bottom)));
            BITMAPINFO info{};
            info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
            info.bmiHeader.biWidth = w; info.bmiHeader.biHeight = -h; info.bmiHeader.biPlanes = 1; info.bmiHeader.biBitCount = 32;
            void* bits = nullptr;
            const HBITMAP dib = CreateDIBSection(dc, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
            if (dib && bits)
            {
                const HGDIOBJ oldBitmap = SelectObject(dc, dib);
                auto* copy = static_cast<uint32_t*>(bits);
                for (int y = 0; y < h; y++) memcpy(copy + static_cast<size_t>(y) * w, pixels + static_cast<size_t>(at.Y + y) * width + at.X, static_cast<size_t>(w) * 4);
                SetBkMode(dc, TRANSPARENT);
                SetTextColor(dc, RGB((m.Color >> 16) & 0xFF, (m.Color >> 8) & 0xFF, m.Color & 0xFF));
                RECT r{ 0, 0, w, h };
                DrawTextW(dc, m.Text.c_str(), static_cast<int>(m.Text.size()), &r, DT_WORDBREAK | DT_NOPREFIX);
                GdiFlush();
                for (int y = 0; y < h; y++)
                {
                    uint32_t* row = pixels + static_cast<size_t>(at.Y + y) * width + at.X;
                    const uint32_t* drawn = copy + static_cast<size_t>(y) * w;
                    for (int x = 0; x < w; x++)
                        if ((drawn[x] & 0xFFFFFF) != (row[x] & 0xFFFFFF)) row[x] = 0xFF000000u | (drawn[x] & 0xFFFFFF); // GDI leaves the alpha byte at 0 where it writes
                }
                changed = { at.X, at.Y, at.X + w, at.Y + h };
                SelectObject(dc, oldBitmap);
            }
            if (dib) DeleteObject(dib);
            SelectObject(dc, oldFont);
            DeleteObject(font);
            DeleteDC(dc);
            return changed;
        }
    }

    Rect Draw(uint32_t* pixels, int width, int height, const Mark& m)
    {
        if (!pixels || width <= 0 || height <= 0 || m.Tool == Tool::None || m.Points.empty()) return {};
        if (m.Tool == Tool::Text) return DrawWords(pixels, width, height, m);
        const int thick = Thickness(m.Tool, m.Scale), head = Scaled(ArrowHead, m.Scale);
        // the mask covers the mark, not the whole picture: a big photo with many marks would allocate a photo-sized mask per mark
        const Rect area = Rect{ 0, 0, width, height }.Intersect(Bounds(m.Points, thick / 2 + head + 1));
        if (area.Empty()) return {};
        Mask mask(width, area);
        const auto& p = m.Points;
        switch (m.Tool)
        {
            case Tool::Pen: case Tool::Marker: case Tool::Eraser:
                if (p.size() == 1) mask.Disc(p[0].X, p[0].Y, thick / 2);
                for (size_t i = 1; i < p.size(); i++) mask.Line(p[i - 1], p[i], thick);
                break;
            case Tool::Line:
                mask.Line(p.front(), p.back(), thick);
                break;
            case Tool::Arrow:
                mask.Line(p.front(), p.back(), thick);
                for (const int side : { -1, 1 }) mask.Line(p.back(), Head(p.front(), p.back(), side, head), thick);
                break;
            case Tool::Rectangle:
            {
                const int l = (std::min)(p.front().X, p.back().X), t = (std::min)(p.front().Y, p.back().Y), r = (std::max)(p.front().X, p.back().X), b = (std::max)(p.front().Y, p.back().Y);
                mask.Line({ l, t }, { r, t }, thick); mask.Line({ r, t }, { r, b }, thick); mask.Line({ r, b }, { l, b }, thick); mask.Line({ l, b }, { l, t }, thick);
                break;
            }
            default: break;
        }
        mask.Apply(pixels, ColorOf(m.Tool, m.Color), AlphaOf(m.Tool));
        return area;
    }

    struct LiveStroke::State
    {
        Mask Covered;
        Rect Area;
        uint32_t Color;
        int Radius;
        uint8_t Alpha;
        bool Started = false;
        Point Last{};
    };

    LiveStroke::LiveStroke(int width, int height, Tool tool, uint32_t color, float scale)
        : _state(new State{ Mask(width, Rect{ 0, 0, width, height }), Rect{ 0, 0, width, height }, ColorOf(tool, color), Thickness(Stroke(tool) ? tool : Tool::Pen, scale) / 2, AlphaOf(tool) })
    {
    }
    LiveStroke::~LiveStroke() { delete _state; }

    Rect LiveStroke::Add(uint32_t* pixels, Point p)
    {
        State& s = *_state;
        const Point from = s.Started ? s.Last : p;
        if (s.Started) s.Covered.Line(from, p, s.Radius * 2); else s.Covered.Disc(p.X, p.Y, s.Radius);
        s.Started = true;
        s.Last = p;
        s.Covered.Apply(pixels, s.Color, s.Alpha);
        const std::vector<Point> two{ from, p };
        return Bounds(two, s.Radius + 1).Intersect(s.Area);
    }

    bool Canvas::Start(const uint32_t* pixels, int width, int height)
    {
        Clear();
        if (!pixels || width <= 0 || height <= 0) return false;
        const size_t count = static_cast<size_t>(width) * static_cast<size_t>(height);
        try
        {
            _original.assign(pixels, pixels + count);
            _work.assign(pixels, pixels + count);
        }
        catch (const std::bad_alloc&) { Clear(); return false; }
        _width = width; _height = height;
        return true;
    }

    void Canvas::Clear()
    {
        _width = _height = 0;
        std::vector<uint32_t>().swap(_original);
        std::vector<uint32_t>().swap(_work);
        _marks.clear();
    }

    Rect Canvas::Add(Mark mark, bool drawn)
    {
        if (Empty() || mark.Tool == Tool::None || mark.Points.empty()) return {};
        const Rect changed = drawn ? Rect{} : Draw(_work.data(), _width, _height, mark);
        _marks.push_back(std::move(mark));
        return changed;
    }

    bool Canvas::Undo()
    {
        if (_marks.empty()) return false;
        _marks.pop_back();
        Redraw();
        return true;
    }

    void Canvas::Redraw()
    {
        if (Empty()) return;
        memcpy(_work.data(), _original.data(), _original.size() * sizeof(uint32_t));
        for (const Mark& m : _marks) Draw(_work.data(), _width, _height, m);
    }
}

#ifdef KOS_PHOTOS_EXPORTS // the tests' functions: KosPhotosCore.dll only, never KosPhotos.exe (shell\build.cmd)
namespace
{
    KosPhotos::Mark MakeMark(int tool, unsigned color, const int* xy, int count, float scale, const wchar_t* text)
    {
        KosPhotos::Mark m;
        m.Tool = tool >= 0 && tool <= static_cast<int>(KosPhotos::Tool::Eraser) ? static_cast<KosPhotos::Tool>(tool) : KosPhotos::Tool::None;
        m.Color = color;
        m.Scale = scale;
        if (text) m.Text = text;
        for (int i = 0; xy && i < count; i++) m.Points.push_back({ xy[i * 2], xy[i * 2 + 1] });
        return m;
    }
}

extern "C" int KosPhotosDrawMark(unsigned* pixels, int width, int height, int tool, unsigned color, const int* xy, int count, float scale, const wchar_t* text)
{
    const auto r = KosPhotos::Draw(pixels, width, height, MakeMark(tool, color, xy, count, scale, text));
    return r.Empty() ? 0 : r.Width() * r.Height();
}

extern "C" void KosPhotosLiveStroke(unsigned* pixels, int width, int height, int tool, unsigned color, const int* xy, int count, float scale)
{
    KosPhotos::LiveStroke live(width, height, static_cast<KosPhotos::Tool>(tool), color, scale);
    for (int i = 0; i < count; i++) live.Add(pixels, { xy[i * 2], xy[i * 2 + 1] });
}

extern "C" void KosPhotosHead(int fromX, int fromY, int tipX, int tipY, int side, int length, int* out)
{
    const auto p = KosPhotos::Head({ fromX, fromY }, { tipX, tipY }, side, length);
    out[0] = p.X; out[1] = p.Y;
}

extern "C" int KosPhotosThickness(int tool, float scale) { return KosPhotos::Thickness(static_cast<KosPhotos::Tool>(tool), scale); }
extern "C" float KosPhotosMarkScale(int pictureWidth, int pictureHeight, int viewWidth, int viewHeight) { return KosPhotos::MarkScale(pictureWidth, pictureHeight, viewWidth, viewHeight); }

extern "C" void* KosPhotosCanvasNew(const unsigned* pixels, int width, int height)
{
    auto* canvas = new (std::nothrow) KosPhotos::Canvas();
    if (canvas && !canvas->Start(pixels, width, height)) { delete canvas; canvas = nullptr; }
    return canvas;
}
extern "C" void KosPhotosCanvasAdd(void* canvas, int tool, unsigned color, const int* xy, int count, float scale, const wchar_t* text)
{
    static_cast<KosPhotos::Canvas*>(canvas)->Add(MakeMark(tool, color, xy, count, scale, text));
}
extern "C" int KosPhotosCanvasUndo(void* canvas) { return static_cast<KosPhotos::Canvas*>(canvas)->Undo() ? 1 : 0; }
extern "C" int KosPhotosCanvasMarks(void* canvas) { return static_cast<int>(static_cast<KosPhotos::Canvas*>(canvas)->Marks().size()); }
extern "C" void KosPhotosCanvasCopy(void* canvas, unsigned* pixels)
{
    auto* c = static_cast<KosPhotos::Canvas*>(canvas);
    memcpy(pixels, c->Pixels(), static_cast<size_t>(c->Width()) * c->Height() * 4);
}
extern "C" void KosPhotosCanvasFree(void* canvas) { delete static_cast<KosPhotos::Canvas*>(canvas); }
#endif
