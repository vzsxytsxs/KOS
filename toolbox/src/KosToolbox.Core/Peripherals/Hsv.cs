namespace KosToolbox.Core.Peripherals;

/// <summary>
/// A color as hue (0-360), saturation and value (0-1): the color picker's marks. The RGB is what a device gets; HSV only places the
/// marks, and every RGB comes back from its HSV unchanged.
/// </summary>
public readonly record struct Hsv(double H, double S, double V)
{
    public int ToRgb()
    {
        var h = (H % 360 + 360) % 360 / 60;
        double v = Math.Clamp(V, 0, 1), c = v * Math.Clamp(S, 0, 1), x = c * (1 - Math.Abs(h % 2 - 1)), m = v - c;
        var (r, g, b) = (int)h switch { 0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x), 3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x) };
        static int Byte(double d) => (int)Math.Round(d * 255);
        return Byte(r + m) << 16 | Byte(g + m) << 8 | Byte(b + m);
    }

    /// <summary>The HSV of 0xRRGGBB. A grey has no hue and black no saturation either: those come from <paramref name="keep"/> (the marks stay put).</summary>
    public static Hsv FromRgb(int rgb, Hsv? keep = null)
    {
        double r = (rgb >> 16 & 0xFF) / 255.0, g = (rgb >> 8 & 0xFF) / 255.0, b = (rgb & 0xFF) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        var h = d == 0 ? keep?.H ?? 0 : max == r ? 60 * ((g - b) / d) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return new(h < 0 ? h + 360 : h, max == 0 ? keep?.S ?? 0 : d / max, max);
    }

    /// <summary>#RRGGBB (the # is optional) as 0xRRGGBB; null for anything else.</summary>
    public static int? ParseHex(string? s) => s?.Trim().TrimStart('#') is { Length: 6 } h
        && int.TryParse(h, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    public static string Hex(int rgb) => $"#{rgb & 0xFFFFFF:X6}";
}
