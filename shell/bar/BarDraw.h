// KOS Bar: how its text and a device's icon are sized and placed. Shared by KosBar.cpp (the widget) and BarDrawTest.cpp (the test DLL
// draws the same pieces the same way and the xUnit test measures the ink in the pixels).
#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <d2d1.h>
#include <dwrite.h>
#include <algorithm>
#include <climits>
#include <cmath>
#include <map>
#include <string>
#include <vector>
#include <winrt/base.h>
#include "BarCore.h"

namespace KosBar
{
    constexpr float DeviceInk = 12;                // a device icon's larger ink side, in DIPs
    constexpr float IconBefore = 3, IconAfter = 2; // room in the icon's piece before and after its ink
    constexpr float PieceGap = 4;                  // between two pieces

    inline const wchar_t* GlyphFor(Glyph kind)
    {
        switch (kind)
        {
        case Glyph::Mouse: return L"\uE962";
        case Glyph::Headset: return L"\uE7F6";
        case Glyph::Keyboard: return L"\uE765";
        case Glyph::Controller: return L"\uE7FC";
        default: return L"\uE83F";
        }
    }

    inline bool HasFont(IDWriteFactory* dw, const wchar_t* family)
    {
        winrt::com_ptr<IDWriteFontCollection> fonts;
        UINT32 index = 0; BOOL exists = FALSE;
        return SUCCEEDED(dw->GetSystemFontCollection(fonts.put())) && SUCCEEDED(fonts->FindFamilyName(family, &index, &exists)) && exists;
    }

    inline winrt::com_ptr<IDWriteTextFormat> Format(IDWriteFactory* dw, const std::wstring& family, float size)
    {
        winrt::com_ptr<IDWriteTextFormat> f;
        dw->CreateTextFormat(family.c_str(), nullptr, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"", f.put());
        if (f)
        {
            f->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
            f->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        }
        return f;
    }

    inline float TextWidth(IDWriteFactory* dw, IDWriteTextFormat* f, const std::wstring& text, float max = 4096)
    {
        winrt::com_ptr<IDWriteTextLayout> layout;
        DWRITE_TEXT_METRICS m{};
        if (!f || FAILED(dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), f, max, 100, layout.put())) || FAILED(layout->GetMetrics(&m))) return 0;
        return std::min(max, m.widthIncludingTrailingWhitespace);
    }

    /// One line of text in its piece: centred in the height by the font's line, ending in an ellipsis when it doesn't fit; never wraps.
    inline void DrawLine(IDWriteFactory* dw, ID2D1RenderTarget* rt, const std::wstring& text, IDWriteTextFormat* font, float x, float width, float height, ID2D1Brush* brush)
    {
        winrt::com_ptr<IDWriteTextLayout> layout;
        if (FAILED(dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), font, width, height, layout.put()))) return;
        winrt::com_ptr<IDWriteInlineObject> ellipsis;
        dw->CreateEllipsisTrimmingSign(font, ellipsis.put());
        const DWRITE_TRIMMING trimming{ DWRITE_TRIMMING_GRANULARITY_CHARACTER, 0, 0 };
        layout->SetTrimming(&trimming, ellipsis.get());
        rt->DrawTextLayout(D2D1::Point2F(x, 0), layout.get(), brush, D2D1_DRAW_TEXT_OPTIONS_CLIP);
    }

    /// A glyph laid out, with its ink by the font's numbers. Each glyph sits differently in the font's box (the mouse high and to the
    /// left, the headset low), so an icon is placed by its ink and never by that box.
    struct IconInk
    {
        winrt::com_ptr<IDWriteTextLayout> Layout;
        float Left = 0, Top = 0;     // from the layout's origin to the ink's corner
        float Width = 0, Height = 0; // the ink
    };

    /// ink > 0: sized until the ink's larger side is that many DIPs, so every device looks the same size.
    inline IconInk SizeIcon(IDWriteFactory* dw, const std::wstring& glyph, IDWriteTextFormat* font, float ink)
    {
        constexpr float Room = 64;
        IconInk icon;
        const DWRITE_TEXT_RANGE all{ 0, static_cast<UINT32>(glyph.size()) };
        if (!font || FAILED(dw->CreateTextLayout(glyph.c_str(), all.length, font, Room, Room, icon.Layout.put()))) return {};
        icon.Layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
        DWRITE_OVERHANG_METRICS over{}; // how far the ink goes past the layout's box on each side (negative: inside it)
        if (FAILED(icon.Layout->GetOverhangMetrics(&over))) return {};
        float w = Room + over.left + over.right, h = Room + over.top + over.bottom;
        if (ink > 0 && w > 0 && h > 0)
        {
            icon.Layout->SetFontSize(std::clamp(font->GetFontSize() * ink / std::max(w, h), 8.0f, 18.0f), all);
            if (FAILED(icon.Layout->GetOverhangMetrics(&over))) return {};
            w = Room + over.left + over.right; h = Room + over.top + over.bottom;
        }
        icon.Left = -over.left; icon.Top = -over.top; icon.Width = w; icon.Height = h;
        return icon;
    }

    // ---- the ink as Direct2D really paints it ----

    constexpr BYTE Faint = 12; // of 255: a pixel with no more ink than this isn't seen and doesn't count

    /// The kind of render target KOS Bar draws with: the GPU's, or Direct2D's software one (the "CpuDrawing" setting), which loads no video driver.
    inline D2D1_RENDER_TARGET_PROPERTIES TargetKind(bool cpu)
    {
        return D2D1::RenderTargetProperties(cpu ? D2D1_RENDER_TARGET_TYPE_SOFTWARE : D2D1_RENDER_TARGET_TYPE_DEFAULT, D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
    }

    /// What draw paints on a surface like the widget's (grayscale text, white on clear), as each pixel's ink: width x height pixels,
    /// top row first. Empty when it couldn't be painted.
    template <class Draw> std::vector<BYTE> Painted(ID2D1Factory* d2d, bool cpu, int width, int height, float scale, Draw draw)
    {
        std::vector<BYTE> ink;
        const auto dc = CreateCompatibleDC(nullptr);
        const BITMAPINFO bi{ { sizeof(BITMAPINFOHEADER), width, -height, 1, 32, BI_RGB } };
        void* bits = nullptr;
        const auto dib = dc ? CreateDIBSection(dc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
        if (dib)
        {
            const auto old = SelectObject(dc, dib);
            { // the render target goes before its picture does
                const auto props = TargetKind(cpu);
                winrt::com_ptr<ID2D1DCRenderTarget> rt;
                winrt::com_ptr<ID2D1SolidColorBrush> white;
                const RECT all{ 0, 0, width, height };
                if (SUCCEEDED(d2d->CreateDCRenderTarget(&props, rt.put())) && SUCCEEDED(rt->BindDC(dc, &all)))
                {
                    rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
                    rt->SetDpi(96 * scale, 96 * scale);
                    rt->BeginDraw();
                    rt->Clear(D2D1::ColorF(0, 0, 0, 0));
                    if (SUCCEEDED(rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), white.put()))) draw(rt.get(), white.get());
                    if (SUCCEEDED(rt->EndDraw()) && white)
                    {
                        GdiFlush();
                        ink.resize(static_cast<size_t>(width) * height);
                        for (size_t i = 0; i < ink.size(); i++) ink[i] = static_cast<const BYTE*>(bits)[i * 4 + 3];
                    }
                }
            }
            SelectObject(dc, old);
            DeleteObject(dib);
        }
        if (dc) DeleteDC(dc);
        return ink;
    }

    /// The ink in a picture from Painted, in pixels: its box, and Middle, the row its weight is on (the mean of its rows, each counted
    /// by the ink it holds). The eye puts a small icon's middle there and not at the middle of its box: the headset's weight is low in
    /// its box (the ear pieces) and the mouse's high, and with their boxes on the same rows the mouse looks high. Width 0: no ink.
    struct Ink { int Left = 0, Top = 0, Width = 0, Height = 0; float Middle = 0; };

    inline Ink InkIn(const std::vector<BYTE>& painted, int width, int height)
    {
        int left = INT_MAX, top = INT_MAX, right = -1, bottom = -1;
        double all = 0, byRow = 0;
        if (painted.size() == static_cast<size_t>(width) * height)
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (const BYTE v = painted[static_cast<size_t>(y) * width + x]; v > Faint)
                    {
                        left = std::min(left, x); right = std::max(right, x); top = std::min(top, y); bottom = std::max(bottom, y);
                        all += v; byRow += v * (y + 0.5);
                    }
        if (right < 0) return {};
        return { left, top, right - left + 1, bottom - top + 1, static_cast<float>(byRow / all) };
    }

    /// The middle of a digit's ink in a line DrawLine draws in that height. The device icons go by it: the middle of the height is
    /// about a pixel higher, and an icon there looks high. Measured once for each font, height and scale.
    inline float DigitsMiddle(ID2D1Factory* d2d, bool cpu, IDWriteFactory* dw, IDWriteTextFormat* font, float height, float scale)
    {
        wchar_t family[64]{};
        if (!font || FAILED(font->GetFontFamilyName(family, 64))) return height / 2;
        static thread_local std::map<std::wstring, float> known;
        const auto key = family + std::to_wstring(font->GetFontSize()) + L'|' + std::to_wstring(height) + L'|' + std::to_wstring(scale) + (cpu ? L"|cpu" : L"");
        if (const auto found = known.find(key); found != known.end()) return found->second;
        const int width = static_cast<int>(std::ceil(40 * scale)), rows = static_cast<int>(std::ceil(height * scale));
        const auto ink = InkIn(Painted(d2d, cpu, width, rows, scale, [&](ID2D1RenderTarget* rt, ID2D1Brush* brush) { DrawLine(dw, rt, L"0", font, 4, 32, height, brush); }), width, rows);
        return ink.Width > 0 ? known[key] = ink.Middle / scale : height / 2;
    }

    /// A device's icon: the glyph sized, and its ink where Direct2D paints it with the layout drawn at At (the font's numbers are a
    /// faint column or row off for some glyphs, and say nothing of the ink's weight). Measured once for each font, glyph and scale.
    struct DeviceIcon
    {
        winrt::com_ptr<IDWriteTextLayout> Layout;
        D2D1_POINT_2F At{};
        Ink Seen;
    };

    inline DeviceIcon Device(ID2D1Factory* d2d, bool cpu, IDWriteFactory* dw, const std::wstring& glyph, IDWriteTextFormat* font, float scale)
    {
        constexpr int Room = 4; // pixels around the glyph in the picture it is measured in
        const auto sized = SizeIcon(dw, glyph, font, DeviceInk);
        DeviceIcon icon{ sized.Layout, { Room / scale - sized.Left, Room / scale - sized.Top } };
        wchar_t family[64]{};
        if (!icon.Layout || FAILED(font->GetFontFamilyName(family, 64))) return {};
        static thread_local std::map<std::wstring, Ink> known;
        const auto key = family + glyph + std::to_wstring(scale) + (cpu ? L"|cpu" : L"");
        if (const auto found = known.find(key); found != known.end()) { icon.Seen = found->second; return icon; }
        const int width = static_cast<int>(std::ceil(sized.Width * scale)) + 2 * Room, height = static_cast<int>(std::ceil(sized.Height * scale)) + 2 * Room;
        icon.Seen = InkIn(Painted(d2d, cpu, width, height, scale, [&](ID2D1RenderTarget* rt, ID2D1Brush* brush)
            { rt->DrawTextLayout(icon.At, icon.Layout.get(), brush, D2D1_DRAW_TEXT_OPTIONS_NO_SNAP); }), width, height);
        if (icon.Seen.Width > 0) known[key] = icon.Seen;
        else icon.Seen = { Room, Room, width - 2 * Room, height - 2 * Room, height / 2.0f }; // couldn't be painted: the font's numbers, the box's middle
        return icon;
    }

    /// A device icon's piece: its ink with the same room around it for every glyph, so a narrow icon (the mouse) ends the same
    /// distance before its level as a wide one (the headset).
    inline float DeviceIconWidth(const DeviceIcon& icon, float scale) { return (std::round(IconBefore * scale) + icon.Seen.Width + std::round(IconAfter * scale)) / scale; }

    /// A device icon's piece begins on a whole pixel.
    inline float OnPixel(float x, float scale) { return std::ceil(x * scale - 0.01f) / scale; }

    /// The icon in its piece at x: the ink begins IconBefore in, on the lowest rows that leave its weight on middle or above it (an
    /// eighth of a pixel below still counts as on it). Not the nearest rows: the mouse's weight falls almost exactly between two, a
    /// hair would decide, and on the lower ones its box hangs under the digits'. It is moved whole pixels from where it was measured,
    /// so it is painted the same.
    inline void DrawDeviceIcon(ID2D1RenderTarget* rt, const DeviceIcon& icon, float x, float middle, float scale, ID2D1Brush* brush)
    {
        if (!icon.Layout) return;
        const float left = std::round(x * scale) + std::round(IconBefore * scale);
        const float top = std::floor(middle * scale - (icon.Seen.Middle - icon.Seen.Top) + 0.125f);
        // NO_SNAP: Direct2D would move the glyph to put its baseline on a pixel, and the ink off the pixels chosen here.
        rt->DrawTextLayout(D2D1::Point2F(icon.At.x + (left - icon.Seen.Left) / scale, icon.At.y + (top - icon.Seen.Top) / scale), icon.Layout.get(), brush, D2D1_DRAW_TEXT_OPTIONS_NO_SNAP);
    }
}
