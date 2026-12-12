namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The battery-only families added in phase 19 (decision 0059): one file per family under Families\, each a pure codec of its reply
/// bytes and the models it reads, matched by exact VID and PID and the collection the source uses. Protocol facts from Wireless Battery
/// (github.com/krisgfx9/Wireless-Device-Battery-Monitor, GPL-3.0) at 1f964ae12d515db57d58ed150707927ab30bf7b9: IDs, report ids,
/// offsets and request bytes only, no code. Every request is a read; a family whose read needs a write, a serial port, the vendor app
/// closed or an estimate is not here.
/// </summary>
public static class BatteryFamilies
{
    public static readonly IReadOnlyList<VendorBatteryModel> All = new[]
    {
        VaxeeBattery.Models,
    }.SelectMany(m => m).ToArray();
}
