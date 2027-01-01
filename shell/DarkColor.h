// Dark mode's color rule (KosDark.cpp, DarkPaint.cpp): which color a color drawn by a light program becomes. By value, never by
// control. Pure functions, exported through DarkColorOf for the xUnit tests (DarkModeTests).
#pragma once
#include <windows.h>
#include <algorithm>
#include <cmath>

namespace dark
{
    constexpr COLORREF Back = RGB(32, 32, 32), Field = RGB(45, 45, 45), Hot = RGB(65, 65, 65), Text = RGB(240, 240, 240), Dim = RGB(150, 150, 150), Lines = RGB(90, 90, 90);

    inline int Bright(COLORREF c) { return (GetRValue(c) * 299 + GetGValue(c) * 587 + GetBValue(c) * 114) / 1000; }
    inline int Spread(COLORREF c)
    {
        const int r = GetRValue(c), g = GetGValue(c), b = GetBValue(c);
        return (std::max)({ r, g, b }) - (std::min)({ r, g, b });
    }

    /// Relative luminance (WCAG) and the contrast of two colors, 1 to 21.
    inline double Luminance(COLORREF c)
    {
        auto part = [](int v) { const double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : std::pow((s + 0.055) / 1.055, 2.4); };
        return 0.2126 * part(GetRValue(c)) + 0.7152 * part(GetGValue(c)) + 0.0722 * part(GetBValue(c));
    }
    inline double Contrast(COLORREF a, COLORREF b)
    {
        const double x = Luminance(a), y = Luminance(b);
        return ((std::max)(x, y) + 0.05) / ((std::min)(x, y) + 0.05);
    }

    inline COLORREF Mix(COLORREF a, COLORREF b, int percent) // percent of b
    {
        auto part = [&](int x, int y) { return x + (y - x) * percent / 100; };
        return RGB(part(GetRValue(a), GetRValue(b)), part(GetGValue(a), GetGValue(b)), part(GetBValue(a), GetBValue(b)));
    }

    /// Modern style: the color Windows marks a chosen row with, which becomes a gray. None while the style is Classic.
    inline COLORREF Chosen = CLR_INVALID;

    /// A background: light and nearly neutral, KOS's background; light with a color (a hover, a warning strip), that color dark.
    /// Anything darker (a selection, an image's own colors) stays.
    inline COLORREF Background(COLORREF c)
    {
        if (c == Chosen) return Hot;
        if (Bright(c) < 190) return c;
        if (Spread(c) <= 24) return Back;
        const int low = (std::min)({ GetRValue(c), GetGValue(c), GetBValue(c) });
        auto part = [&](int v) { return static_cast<int>(32 + (v - low) * 0.25); }; // the hue kept, on KOS's background
        return RGB(part(GetRValue(c)), part(GetGValue(c)), part(GetBValue(c)));
    }

    /// A wide area (a header strip, a gradient): as a background, and a middle tone without a strong color dark too, a little above it.
    inline COLORREF Surface(COLORREF c)
    {
        if (Bright(c) >= 190 || Bright(c) < 100 || Spread(c) > 64) return Background(c);
        const int low = (std::min)({ GetRValue(c), GetGValue(c), GetBValue(c) });
        auto part = [&](int v) { return static_cast<int>(54 + (v - low) * 0.25); };
        return RGB(part(GetRValue(c)), part(GetGValue(c)), part(GetBValue(c)));
    }

    /// Text: dark and nearly neutral, KOS's text; anything else lightened only as far as it needs to be read (4.5:1).
    inline COLORREF Foreground(COLORREF c)
    {
        if (Bright(c) < 91 && Spread(c) <= 40) return Text;
        for (int percent = 0; percent < 100; percent += 5)
            if (const auto lighter = Mix(c, RGB(255, 255, 255), percent); Contrast(lighter, Field) >= 4.5) return lighter;
        return Text;
    }

    /// A line or a frame: nearly neutral, light or dark, KOS's line color; a colored one stays.
    inline COLORREF Line(COLORREF c) { return Spread(c) <= 24 && (Bright(c) >= 128 || Bright(c) < 64) ? Lines : c; }

    /// A small picture's white ground (24 by 24 at most): the white that reaches its edge, when all four corners are. False: it has none.
    /// White inside the picture isn't ground.
    inline bool Ground(const DWORD* pixels, int w, int h, bool* ground)
    {
        auto white = [&](int i) { return (pixels[i] & 0xF0F0F0) == 0xF0F0F0; };
        if (w < 1 || h < 1 || w > 24 || h > 24 || !white(0) || !white(w - 1) || !white(w * (h - 1)) || !white(w * h - 1)) return false;
        int next[24 * 24], count = 0;
        for (int i = 0; i < w * h; i++) ground[i] = false;
        auto reach = [&](int i) { if (!ground[i] && white(i)) { ground[i] = true; next[count++] = i; } };
        for (int i = 0; i < w; i++) { reach(i); reach(w * (h - 1) + i); }
        for (int i = 0; i < h; i++) { reach(w * i); reach(w * i + w - 1); }
        for (int k = 0; k < count; k++)
        {
            const int i = next[k], column = i % w;
            if (column > 0) reach(i - 1);
            if (column < w - 1) reach(i + 1);
            if (i >= w) reach(i - w);
            if (i < w * (h - 1)) reach(i + w);
        }
        return true;
    }

    /// A pixel of a light theme's part: its lightness turned around, its hue kept (white 32, black 240).
    inline void Invert(BYTE& r, BYTE& g, BYTE& b)
    {
        const int sum = (std::max)({ r, g, b }) + (std::min)({ r, g, b }); // twice the lightness
        const int shift = 240 - sum * 208 / 510 - sum / 2;
        auto part = [&](int v) { return static_cast<BYTE>((std::clamp)(v + shift, 0, 255)); };
        r = part(r); g = part(g); b = part(b);
    }
}
