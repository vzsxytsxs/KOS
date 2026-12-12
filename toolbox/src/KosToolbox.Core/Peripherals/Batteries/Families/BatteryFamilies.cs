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
        EvisionBattery.Models, AjazzAj200Battery.Models, SonixFefcBattery.Models, VgnTurboBattery.Models, AirohaRaceBattery.Models,
        ArbiterBattery.Models, AstroBattery.Models, AtkBitmouseBattery.Models, HoltekBattery.Models, AtkMercuryBattery.Models,
        CbmouseBattery.Models, CompxBattery.Models, CoolerMasterBattery.Models, CorsairBragiBattery.Models, CrocirisBattery.Models,
        DareuTogranBattery.Models, DarkrimBattery.Models, LauncherBattery.Models, DexpBattery.Models, EndgameBattery.Models,
        KysonaBattery.Models, GloriousBattery.Models, EweadnBattery.Models, FinalmouseBattery.Models, FnaticBattery.Models, FractalBattery.Models,
        HecateBattery.Models, XiberiaBattery.Models, IchipBattery.Models, HyperXBattery.Models, JabraBattery.Models, JblBattery.Models,
        KeychronBattery.Models,
        LamzuBattery.Models, LogitechG321Battery.Models, LogitechG735Battery.Models, TelinkBattery.Models, MaonoBattery.Models,
        MchoseHubBattery.Models, MchoseA5Battery.Models, MchoseG3Battery.Models, MchoseHeadsetBattery.Models, BlkBattery.Models,
        MchoseKeyboardBattery.Models, MchoseModernBattery.Models, MotospeedBattery.Models, DeluxM800Battery.Models, MoondropBattery.Models,
        MsiBattery.Models, Ml903Battery.Models, NiceboyBattery.Models, NinjutsoTenBattery.Models,
        NuPhyBattery.Models, IpiPiaoBattery.Models, PlayStationLinkBattery.Models, PulsarSonixBattery.Models, PulsarB4Battery.Models,
        RaigorBattery.Models, RazerMediaTekBattery.Models, RazerAvneraBattery.Models, RoccatKoneProAirBattery.Models,
        RoccatKoneXpAirBattery.Models, RogBattery.Models, RoyalKludgeBattery.Models, ScyroxBattery.Models, SemicoBattery.Models,
        SinowealthBattery.Models,
        SonixBattery.Models, SonyInzoneBattery.Models, NordicStatusBattery.Models, SteelSeriesBattery.Models, VgnBattery.Models,
        WlMouseBattery.Models, ZebronicsBattery.Models, ZenithBattery.Models, ZowieBattery.Models, EightBitDoBattery.Models,
    }.SelectMany(m => m).ToArray();
}
