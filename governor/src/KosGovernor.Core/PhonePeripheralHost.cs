using KosToolbox.Core.Peripherals;

namespace KosGovernor.Core;

/// <summary>
/// The phone's peripherals on the engine: the supported devices are found and read only when the phone asks (its Devices tab), one request
/// at a time; a change is checked against what the device just reported (<see cref="PhonePeripherals.Problem"/>), written as the Peripherals
/// page writes it, and read back.
/// </summary>
internal static class PhonePeripheralHost
{
    static readonly object Gate = new();

    public static PhonePeripheral[] List()
    {
        lock (Gate)
        {
            var config = DockConfig();
            return GamemodePeripheralHost.Drivers().Where(d => !d.BatteryOnly).Select(d => View(d, config)).ToArray();
        }
    }

    /// <summary>Null when written and read back (<paramref name="now"/>: the device after it); else the error for the phone.</summary>
    public static string? Set(string id, string setting, int value, int? color, out PhonePeripheral? now)
    {
        now = null;
        lock (Gate)
        {
            var d = GamemodePeripheralHost.Drivers().FirstOrDefault(x => !x.BatteryOnly && PhonePeripherals.IdOf(x.Device) == id);
            if (d is null) return "device-unknown";
            var before = View(d, DockConfig());
            if (PhonePeripherals.Problem(before, setting, value, color) is { } problem)
            {
                Log.Warn($"Phone API: {setting} = {value} on {before.Name} refused: {problem}");
                return "device-refused";
            }
            try { PhonePeripherals.Write(d, setting, value, color, before); }
            catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException or NotSupportedException or InvalidOperationException)
            {
                Log.Warn($"Phone API: writing {setting} on {before.Name} failed: {ex.Message}");
                return "device-failed";
            }
            now = View(d, DockConfig());
            Log.Info($"Phone API: {setting} set to {value} on {before.Name}.");
            return null;
        }
    }

    static PhonePeripheral View(PeripheralDriver d, GamemodePeripheral? config)
    {
        PeripheralState? s;
        try { s = d.Read() is { } read && read.Battery?.Asleep != true ? read : null; }
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException) { s = null; }
        return PhonePeripherals.View(PhonePeripherals.IdOf(d.Device), d.Model ?? s?.Name ?? d.Device.Product ?? "Device", d.Kind, s, d.Writable, PhonePeripherals.DockBatteryOn(d, config));
    }

    static GamemodePeripheral? DockConfig()
    {
        try { return GamemodePeripheral.Load(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException) { return null; }
    }
}
