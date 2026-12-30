// Test only, built into KosBarCore.dll and never into KosBar.exe: two devices drawn the way KosBar.cpp's Paint draws them (icon, level,
// icon, level, with BarDraw.h's own functions on the widget's own kind of surface), so the xUnit test can measure the ink in the pixels.
#include "BarDraw.h"

using winrt::com_ptr;
using namespace KosBar;

/// Draws [icon of kindA][level][icon of kindB][level] and copies each pixel's ink out (one byte a pixel, top row first).
/// size: width, height in pixels. marks: where each of the four pieces begins and where the last ends, in pixels.
/// cpu: 1 = the software render target ("CpuDrawing"), 0 = the GPU's.
/// The fonts fall back as KosBar's do when a family isn't installed. Returns 1, or 0 when anything failed.
extern "C" __declspec(dllexport) int KosBarRenderDevices(const wchar_t* textFont, const wchar_t* iconFont, int dpi, int barHeight, int kindA, int kindB,
                                                          const wchar_t* level, int cpu, unsigned char* pixels, int capacity, int* size, int* marks)
{
    com_ptr<ID2D1Factory> d2d;
    com_ptr<IDWriteFactory> dw;
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, d2d.put())) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(dw.put())))) return 0;
    const float scale = dpi / 96.0f;
    const float height = std::max(24.0f, barHeight / scale - 4); // as Paint: the taskbar's height less 4
    const auto label = Format(dw.get(), HasFont(dw.get(), textFont) ? textFont : L"Segoe UI", 11);
    const auto icons = Format(dw.get(), HasFont(dw.get(), iconFont) ? iconFont : L"Segoe MDL2 Assets", 12);
    if (!label || !icons) return 0;
    const int width = static_cast<int>(std::ceil(260 * scale)), rows = static_cast<int>(std::ceil(height * scale));
    if (capacity < width * rows) return 0;
    const float middle = DigitsMiddle(d2d.get(), cpu != 0, dw.get(), label.get(), height, scale);
    const std::wstring text = level ? level : L"";
    const float textWidth = TextWidth(dw.get(), label.get(), text);
    float x = 8;
    const auto painted = Painted(d2d.get(), cpu != 0, width, rows, scale, [&](ID2D1RenderTarget* rt, ID2D1Brush* brush)
    {
        int mark = 0;
        for (const int kind : { kindA, kindB })
        {
            const auto icon = Device(d2d.get(), cpu != 0, dw.get(), GlyphFor(static_cast<Glyph>(kind)), icons.get(), scale);
            if (mark > 0) x += 4; // the room before a second device
            x = OnPixel(x, scale);
            marks[mark++] = static_cast<int>(std::lround(x * scale));
            DrawDeviceIcon(rt, icon, x, middle, scale, brush);
            x += DeviceIconWidth(icon, scale) + PieceGap;
            marks[mark++] = static_cast<int>(std::lround(x * scale));
            DrawLine(dw.get(), rt, text, label.get(), x, textWidth, height, brush);
            x += textWidth + PieceGap;
        }
        marks[mark] = static_cast<int>(std::ceil(x * scale));
    });
    if (painted.empty() || marks[4] > width) return 0;
    memcpy(pixels, painted.data(), painted.size());
    size[0] = width; size[1] = rows;
    return 1;
}
