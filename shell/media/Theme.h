#pragma once
// The colors KOS Photos and KOS Video draw with: KOS's two colors (dark, light) and three shades, the same values KOS Start uses
// (shell\start\KosStart.cpp). 0xRRGGBB, as D2D1::ColorF takes them.
namespace KosMedia::Theme
{
    constexpr unsigned Dark = 0x0A0A0B;  // the window
    constexpr unsigned Light = 0xF2F2F2; // text and glyphs
    constexpr unsigned S1 = 0x151517;    // a surface over the window (bars, panels, the notice)
    constexpr unsigned S2 = 0x222226;    // hover, focus, a pressed or chosen button
    constexpr unsigned S3 = 0x8C8C93;    // secondary text, a disabled button
}
