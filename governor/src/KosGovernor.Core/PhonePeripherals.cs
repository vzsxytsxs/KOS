using System.Security.Cryptography;
using System.Text;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Razer;
using KosToolbox.Core.Peripherals.Royuan;

namespace KosGovernor.Core;

/// <summary>A mouse, keyboard or dock KOS supports, as the phone sees it: what it has now and which of its settings the phone may change.</summary>
public sealed class PhonePeripheral
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public int? Dpi { get; set; }
    public int? DpiMin { get; set; }
    public int? DpiMax { get; set; }
    public int? DpiStep { get; set; }
    public int? PollingHz { get; set; }
    public int[]? PollingRates { get; set; }
    public int? Profile { get; set; }
    public int? Profiles { get; set; }
    /// <summary>"off", "static", "breathing", "spectrum" or "other" (an effect the phone can't set).</summary>
    public string? Effect { get; set; }
    public int? Color { get; set; }
    public int? Brightness { get; set; }
    /// <summary>The settings the phone may change on it: "dpi", "polling", "profile", "lighting", "brightness", and "dockBattery" (a
    /// dock: the Peripherals page's option that shows the mouse battery on it, 0 off or 1 on; not while gamemode's profile decides it).</summary>
    public string[] Settings { get; set; } = [];
    /// <summary>A dock showing the mouse's battery: its light is the engine's, not the phone's, until that is turned off.</summary>
    public bool DockBattery { get; set; }
    /// <summary>It didn't answer (asleep, unplugged): nothing else is known.</summary>
    public bool Asleep { get; set; }
    /// <summary>Its battery in % and whether it charges (wireless devices that report one).</summary>
    public int? Battery { get; set; }
    public bool? Charging { get; set; }
}

/// <summary>
/// Peripherals from the phone (docs/phone-api.md): the devices KOS already supports, through the same drivers and the same writes as the
/// toolbox's Peripherals page (<see cref="PeripheralDriver"/>; a value is checked against what the device just reported before it is
/// written, then read back). Nothing is read until the phone asks: no HID access while it doesn't. What gamemode changed on a device is
/// still journaled; gamemode off puts back only what is still as gamemode left it, so a value the phone changed meanwhile stays.
/// </summary>
public static class PhonePeripherals
{
    static readonly string[] Effects = ["off", "static", "breathing", "spectrum"];

    /// <summary>A stable id for the phone that names no path: the first 12 hex digits of the SHA-256 of the device's HID key.</summary>
    public static string IdOf(HidDevice device) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(device.Key)))[..12];

    /// <summary>The phone's view of a device after a read (null state: it didn't answer). <paramref name="dockBatteryOption"/>: a dock whose
    /// battery colors follow the Peripherals page's option, which the phone may turn on or off (gamemode's profile for the dock is the toolbox's).</summary>
    public static PhonePeripheral View(string id, string name, PeripheralKind kind, PeripheralState? s, IReadOnlySet<PeripheralSetting> writable, bool dockBattery,
        bool dockBatteryOption = false)
    {
        var p = new PhonePeripheral { Id = id, Name = name, Kind = kind.ToString().ToLowerInvariant(), DockBattery = dockBattery };
        if (dockBatteryOption) p.Settings = ["dockBattery"]; // even asleep: it writes the option, not the dock
        if (s is null) { p.Asleep = true; return p; }
        if (s.Dpi is { } dpi) (p.Dpi, p.DpiMin, p.DpiMax, p.DpiStep) = (dpi.X, dpi.Min, dpi.Max, dpi.Step);
        if (s.Polling is { } polling) (p.PollingHz, p.PollingRates) = (polling.Hz, polling.Supported.ToArray());
        (p.Profile, p.Profiles, p.Brightness) = (s.Profile, s.Profiles, s.Brightness);
        if (s.Battery is { Percent: { } percent }) (p.Battery, p.Charging) = (Math.Clamp(percent, 0, 100), s.Battery.Charging);
        if (s.Lighting is { } l) (p.Effect, p.Color) = (l.Effect == LightingEffect.Other ? "other" : Effects[(int)l.Effect], l.Color);
        var settings = new List<string>();
        if (writable.Contains(PeripheralSetting.Dpi) && s.Dpi is not null) settings.Add("dpi");
        if (writable.Contains(PeripheralSetting.PollingRate) && s.Polling is { Supported.Count: > 1 }) settings.Add("polling");
        if (writable.Contains(PeripheralSetting.Profile) && s is { Profile: not null, Profiles: > 1 }) settings.Add("profile");
        if (writable.Contains(PeripheralSetting.Lighting) && !dockBattery) settings.Add("lighting");
        if (writable.Contains(PeripheralSetting.Brightness) && s.Brightness is not null) settings.Add("brightness");
        p.Settings = [.. settings, .. p.Settings];
        return p;
    }

    /// <summary>
    /// Whether the phone may set <paramref name="setting"/> to <paramref name="value"/> on a device that just reported <paramref name="now"/>
    /// (the phone's view of it); null when it may, else why not. Lighting: <paramref name="value"/> is the effect (0 off, 1 static, 2
    /// breathing, 3 spectrum) and <paramref name="color"/> its 0xRRGGBB colour.
    /// </summary>
    public static string? Problem(PhonePeripheral now, string? setting, int? value, int? color)
    {
        if (setting == "dockBattery")
            return !now.Settings.Contains(setting) ? $"{now.Name}'s battery colors aren't the Peripherals page's option now" : value is not (0 or 1) ? "0 (off) or 1 (on)" : null;
        if (now.Asleep) return "the device didn't answer";
        if (setting is null || !now.Settings.Contains(setting)) return $"{setting ?? "(none)"} can't be changed on {now.Name} from the phone";
        if (value is not { } v) return "no value";
        return setting switch
        {
            "dpi" => v < now.DpiMin || v > now.DpiMax || now.DpiStep is > 0 && (v - now.DpiMin) % now.DpiStep != 0 ? $"DPI {v} isn't one {now.Name} takes ({now.DpiMin}-{now.DpiMax}, steps of {now.DpiStep})" : null,
            "polling" => now.PollingRates?.Contains(v) != true ? $"{v} Hz isn't a polling rate {now.Name} has" : null,
            "profile" => v < 1 || v > now.Profiles ? $"profile {v} isn't one of {now.Name}'s 1-{now.Profiles}" : null,
            "lighting" => v is < 0 or > 3 ? "not an effect the phone can set" : color is not (null or (>= 0 and <= 0xFFFFFF)) ? "not a colour" : null,
            "brightness" => v is < 0 or > 100 ? "brightness is 0 to 100 %" : null,
            _ => "not a setting",
        };
    }

    /// <summary>Writes one checked value the way the Peripherals page does (a keyboard's light through its own lit/brightness writes).</summary>
    public static void Write(PeripheralDriver d, string setting, int value, int? color, PhonePeripheral now)
    {
        switch (setting)
        {
            case "dpi": d.SetDpi(value, value); break;
            case "polling": d.SetPollingRate(value); break;
            case "profile": d.SetProfile(value); break;
            case "brightness": d.SetBrightness(value); break;
            case "lighting":
                var effect = (LightingEffect)value;
                var rgb = color ?? now.Color ?? 0x00FF00;
                if (d is RoyuanDriver r) { if (effect == LightingEffect.Off) r.SetBrightness(0); else r.SetLightingLit(effect, rgb); }
                else d.SetLighting(effect, rgb);
                break;
        }
    }

    /// <summary>Whether this device is a dock whose light shows the mouse's battery now (the engine's: the Peripherals page's option, or
    /// gamemode's profile for the dock while gamemode is on), as the engine's battery loop decides it.</summary>
    public static bool DockBatteryOn(PeripheralDriver d, GamemodePeripheral? config, bool gamemode) =>
        d is RazerDriver { IsDock: true } && config?.DockBatteryShown(d.Device.VendorId, d.Device.ProductId, gamemode) == true;

    /// <summary>A dock whose battery colors follow the option the phone may turn on or off: every Razer dock outside gamemode's own
    /// choice for it.</summary>
    public static bool DockBatteryOption(PeripheralDriver d, GamemodePeripheral? config, bool gamemode) =>
        d is RazerDriver { IsDock: true } && config?.DockBatteryFromGamemode(d.Device.VendorId, d.Device.ProductId, gamemode) != true;
}
