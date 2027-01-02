// Dark mode's Modern style: the shapes of its buttons, boxes and fields, with smooth edges. Each pixel's share comes from its distance
// to the shape, so one function serves every size and scale. Pure functions, exported through DarkShapeOf for the xUnit tests
// (DarkModeTests); DarkPaint.cpp and KosDark.cpp put them on the screen in place of Windows' own.
#pragma once
#include "DarkColor.h"

namespace dark::modern
{
    constexpr COLORREF Button = RGB(55, 55, 55), ButtonEdge = RGB(68, 68, 68), Hair = RGB(58, 58, 58), Ring = RGB(150, 150, 150), Knob = RGB(62, 62, 62), Off = RGB(80, 80, 80), Quiet = RGB(165, 165, 165), None = CLR_INVALID;

    struct Picture { DWORD* pixels; int w, h; }; // premultiplied ARGB, from the top

    inline double Share(double distance) { return (std::clamp)(0.5 - distance, 0.0, 1.0); }

    /// One color over a pixel, by its share (0 to 1).
    inline void Over(DWORD& pixel, COLORREF color, double share)
    {
        auto part = [&](int shift, int value) { return static_cast<DWORD>((pixel >> shift & 255) * (1 - share) + value * share + 0.5) << shift; };
        pixel = part(24, 255) | part(16, GetRValue(color)) | part(8, GetGValue(color)) | part(0, GetBValue(color));
    }

    /// Distance of a point to a rounded box's outline; inside it is negative.
    inline double Distance(double x, double y, double l, double t, double r, double b, double radius)
    {
        const double dx = std::abs(x - (l + r) / 2) - (r - l) / 2 + radius, dy = std::abs(y - (t + b) / 2) - (b - t) / 2 + radius;
        return std::hypot((std::max)(dx, 0.0), (std::max)(dy, 0.0)) + (std::min)((std::max)(dx, dy), 0.0) - radius;
    }

    /// A rounded box with an outline of that width inside it. fill None: only the outline.
    inline void Box(Picture to, double l, double t, double r, double b, double radius, COLORREF fill, COLORREF edge, double line = 1)
    {
        radius = (std::min)({ radius, (r - l) / 2, (b - t) / 2 });
        for (int y = 0; y < to.h; y++)
            for (int x = 0; x < to.w; x++)
            {
                const double d = Distance(x + 0.5, y + 0.5, l, t, r, b, radius), whole = Share(d), inner = Share(d + line);
                if (whole <= 0) continue;
                auto& pixel = to.pixels[y * to.w + x];
                if (fill != None) { Over(pixel, edge, whole); if (inner > 0) Over(pixel, fill, inner); }
                else if (whole > inner) Over(pixel, edge, whole - inner);
            }
    }

    /// A line through points, round at its ends.
    inline void Stroke(Picture to, const double (*points)[2], int count, double width, COLORREF color)
    {
        for (int y = 0; y < to.h; y++)
            for (int x = 0; x < to.w; x++)
            {
                double nearest = 1e9;
                for (int i = 0; i + 1 < count; i++)
                {
                    const double ax = points[i][0], ay = points[i][1], bx = points[i + 1][0] - ax, by = points[i + 1][1] - ay, px = x + 0.5 - ax, py = y + 0.5 - ay;
                    const double at = (std::clamp)((px * bx + py * by) / (bx * bx + by * by), 0.0, 1.0);
                    nearest = (std::min)(nearest, std::hypot(px - bx * at, py - by * at));
                }
                if (const double share = Share(nearest - width / 2); share > 0) Over(to.pixels[y * to.w + x], color, share);
            }
    }

    /// Text or a mark on the accent color: dark or light, whichever reads better.
    inline COLORREF Ink(COLORREF accent) { return Contrast(accent, RGB(12, 12, 12)) >= Contrast(accent, RGB(255, 255, 255)) ? RGB(12, 12, 12) : RGB(255, 255, 255); }

    enum class Mark { Empty, Full, Part };
    struct State { bool enabled = true, hot = false, pressed = false; };

    /// A check box (round: a radio button) filling the picture.
    inline void Check(Picture to, Mark mark, State state, bool round, COLORREF accent)
    {
        const double s = to.w / 13.0;
        const bool on = mark != Mark::Empty;
        const auto base = on ? (state.enabled ? accent : Off) : Field;
        const auto fill = state.pressed ? Mix(base, Back, 25) : state.hot ? Mix(base, on ? Back : RGB(255, 255, 255), 10) : base;
        Box(to, 0, 0, to.w, to.h, round ? to.w / 2.0 : 4 * s, fill, on ? fill : state.enabled ? Ring : Off, (std::max)(1.0, s));
        const auto ink = state.enabled ? Ink(accent) : Ring;
        if (round && on) Box(to, 4 * s, 4 * s, to.w - 4 * s, to.h - 4 * s, to.w, ink, ink);
        else if (mark == Mark::Part) Box(to, 3.5 * s, 5.5 * s, to.w - 3.5 * s, 7.5 * s, s, ink, ink);
        else if (on)
        {
            const double tick[][2] = { { 3.4 * s, 6.8 * s }, { 5.6 * s, 9 * s }, { 9.6 * s, 4.4 * s } };
            Stroke(to, tick, 3, 1.5 * s, ink);
        }
    }

    /// A push button. accent: the one Enter presses.
    inline void Push(Picture to, State state, bool isDefault, COLORREF accent, double scale)
    {
        const auto base = isDefault ? accent : Button;
        const auto fill = !state.enabled ? RGB(40, 40, 40) : state.pressed ? Mix(base, Back, 25) : state.hot ? Mix(base, isDefault ? Back : RGB(255, 255, 255), 10) : base;
        Box(to, 0, 0, to.w, to.h, 5 * scale, fill, !state.enabled ? RGB(50, 50, 50) : isDefault ? fill : state.hot ? Mix(ButtonEdge, RGB(255, 255, 255), 10) : ButtonEdge);
    }
    inline COLORREF PushText(bool enabled, bool isDefault, COLORREF accent) { return !enabled ? RGB(110, 110, 110) : isDefault ? Ink(accent) : Text; }

    /// A text field: its lower line says whether it has the focus.
    inline void Entry(Picture to, bool focus, bool enabled, COLORREF accent, double scale)
    {
        Box(to, 0, 0, to.w, to.h, 4 * scale, enabled ? Field : RGB(40, 40, 40), enabled ? ButtonEdge : RGB(50, 50, 50));
        const double line = focus ? 2 * scale : 1;
        if (enabled) for (int y = (std::max)(0, static_cast<int>(to.h - line)); y < to.h; y++)
            for (int x = static_cast<int>(3 * scale); x < to.w - static_cast<int>(3 * scale); x++) Over(to.pixels[y * to.w + x], focus ? accent : Ring, 1);
    }
}
