using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Gamemode's light bar on a DualShock 4 over Bluetooth (report 11) and a DualSense on its cable (report 02), simulated: gamemode on sends
/// the chosen color at the chosen brightness, gamemode off puts back the color the page had, as it showed.
/// </summary>
[Collection("PeripheralDriver statics")]
public sealed class PlayStationGamemodeTests
{
    sealed class Pad(HidCollection c, List<int> colors) : IHidTransport
    {
        public HidCollection Collection => c;
        public void SetFeature(byte id, ReadOnlySpan<byte> p) => throw new InvalidOperationException();
        public void SetFeature(byte id, ReadOnlySpan<byte> p, int length) => throw new InvalidOperationException();
        public byte[] GetFeature(byte id) => new byte[41];
        public byte[] GetFeature(byte id, int length) => new byte[length];
        // DualShock 4 report 11 (after its id): R G B at [7..9]. DualSense report 02: R G B at [44..46] of the colour report (light bar
        // flag 0x04 at [1]); the setup report before it carries no colour.
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500)
        {
            if (id == 0x11) colors.Add(p[7] << 16 | p[8] << 8 | p[9]);
            else if (id == 0x02) { if (p[1] == 0x04) colors.Add(p[44] << 16 | p[45] << 8 | p[46]); }
            else Assert.Fail($"report {id:X2}");
        }
        public byte[]? Read(int t = 500)
        {
            var r = new byte[c.InputLength];
            if (c.Bluetooth) (r[0], r[32]) = (0x11, 0x07); // the DualShock 4's full report, battery in it
            else (r[0], r[53]) = (0x01, 0x14);             // the DualSense's on its cable
            return r;
        }
        public byte[] GetInputReport(byte id) => throw new NotSupportedException();
        public void FlushQueue() { }
    }

    GamemodePeripheralState? _state;

    [Theory]
    [InlineData((ushort)0x09CC, true)]  // DualShock 4 over Bluetooth
    [InlineData((ushort)0x0CE6, false)] // DualSense on its cable
    public void Gamemode_sends_the_light_bar_at_its_brightness_and_puts_back_what_showed(ushort pid, bool bluetooth)
    {
        var colors = new List<int>();
        var old = PeripheralDriver.Opener;
        PeripheralDriver.Opener = (c, _) => new Pad(c, colors);
        try
        {
            var col = new HidCollection($"pad-gamemode-{pid:x4}", 0x054C, pid, 0x0100, 0x01, 0x05, bluetooth ? 78 : 64, bluetooth ? 78 : 48, 41,
                "Wireless Controller", null, bluetooth);
            var d = PlayStationDriver.Claim(new HidDevice(col.Path, [col]))!;
            var entry = new GamemodePeripheralEntry { VendorId = 0x054C, ProductId = pid, Name = d.Model,
                LightBar = 0x0080FF, LightBarBrightness = 50, LightBarAfter = 0x112233 };
            var host = new GamemodePeripheralHost(drivers: () => [d], load: () => new GamemodePeripheral { Devices = [entry] },
                loadState: () => _state, saveState: s => _state = s, saveConfig: _ => { });
            host.Switch(true);
            Assert.Equal(0x004080, colors[^1]); // 0080FF at 50 %
            Assert.Equal(50, d.Read().Brightness); // the color stays as chosen, the brightness apart
            Assert.Equal(0x0080FF, d.Read().Lighting?.Color);
            host.Switch(false);
            Assert.Equal(0x112233, colors[^1]); // as it showed on the page, sent at 100 %
            // The engine's own record (its phone view) is that color at 100 %: see the shortcut note in PeripheralHost.Before
            Assert.Equal((0x112233, 100), (d.Read().Lighting?.Color, d.Read().Brightness));
            Assert.Null(_state);
        }
        finally { PeripheralDriver.Opener = old; }
    }
}
