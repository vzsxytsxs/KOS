using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Gamemode's light bar on a DualShock 4 over Bluetooth (report 11), simulated: gamemode on sends the chosen color at the chosen
/// brightness, gamemode off puts back the color the page had, as it showed.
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
        // Report 11 after its id: R G B at [7..9], so at [8..10] with the id
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) { Assert.Equal(0x11, id); colors.Add(p[7] << 16 | p[8] << 8 | p[9]); }
        public byte[]? Read(int t = 500) { var r = new byte[78]; (r[0], r[32]) = (0x11, 0x07); return r; } // the full report, battery in it
        public byte[] GetInputReport(byte id) => throw new NotSupportedException();
        public void FlushQueue() { }
    }

    GamemodePeripheralState? _state;

    [Fact]
    public void Gamemode_sends_the_light_bar_at_its_brightness_and_puts_back_what_showed()
    {
        var colors = new List<int>();
        var old = PeripheralDriver.Opener;
        PeripheralDriver.Opener = (c, _) => new Pad(c, colors);
        try
        {
            var col = new HidCollection("ds4-bt-gamemode", 0x054C, 0x09CC, 0x0100, 0x01, 0x05, 78, 78, 41, "Wireless Controller", null, true);
            var d = PlayStationDriver.Claim(new HidDevice("ds4", [col]))!;
            var entry = new GamemodePeripheralEntry { VendorId = 0x054C, ProductId = 0x09CC, Name = "DualShock 4",
                LightBar = 0x0080FF, LightBarBrightness = 50, LightBarAfter = 0x112233 };
            var host = new GamemodePeripheralHost(drivers: () => [d], load: () => new GamemodePeripheral { Devices = [entry] },
                loadState: () => _state, saveState: s => _state = s, saveConfig: _ => { });
            host.Switch(true);
            Assert.Equal(0x004080, colors[^1]); // 0080FF at 50 %
            Assert.Equal(50, d.Read().Brightness); // the color stays as chosen, the brightness apart
            Assert.Equal(0x0080FF, d.Read().Lighting?.Color);
            host.Switch(false);
            Assert.Equal(0x112233, colors[^1]); // as it showed on the page: at 100 %
            Assert.Null(_state);
        }
        finally { PeripheralDriver.Opener = old; }
    }
}
