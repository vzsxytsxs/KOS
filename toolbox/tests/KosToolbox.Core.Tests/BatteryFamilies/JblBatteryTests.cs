using System.ComponentModel;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class JblBatteryTests
{
    /// <summary>
    /// JBL's reads don't fit <see cref="ScriptedHid"/>: HIDV1 only gets feature reports (nothing is sent to script), and HIDV3's set feature
    /// is answered with an input report. This fake answers gets from a table and queues <c>onSetFeature</c>'s replies as input.
    /// </summary>
    sealed class JblHid(HidCollection c, Dictionary<byte, byte[]> features, Func<byte[], byte[][]>? onSetFeature = null, bool shortReadsFail = false) : IHidTransport
    {
        readonly Queue<byte[]> _input = new();
        public List<byte[]> Sent { get; } = new();
        public List<(byte Id, int Length)> Gets { get; } = new();
        public HidCollection Collection => c;
        public void SetFeature(byte id, ReadOnlySpan<byte> p)
        {
            var report = HidBuffer.Build(id, p, c.FeatureLength);
            Sent.Add(report);
            foreach (var r in onSetFeature?.Invoke(report) ?? Array.Empty<byte[]>()) _input.Enqueue(r);
        }
        public byte[] GetFeature(byte id) => Get(id, c.FeatureLength);
        public byte[] GetFeature(byte id, int length)
        {
            if (shortReadsFail && length < c.FeatureLength) { Gets.Add((id, length)); throw new Win32Exception(87); }
            return Get(id, length);
        }
        byte[] Get(byte id, int length)
        {
            Gets.Add((id, length));
            var r = features.TryGetValue(id, out var v) ? v : HidBuffer.Build(id, default, length);
            return r.Length >= length ? r[..length] : r;
        }
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) => throw new InvalidOperationException("JBL reads send no output report");
        public byte[]? Read(int t = 500)
        {
            if (_input.Count > 0) { ScriptedHid.Clock += 1; return _input.Dequeue(); }
            ScriptedHid.Clock += t;
            return null;
        }
        public byte[] GetInputReport(byte id) => throw new InvalidOperationException();
        public void FlushQueue() => _input.Clear();
    }

    static PeripheralBattery? ReadThrough(HidDevice d, string model, JblHid hid, out long ms)
    {
        PeripheralDriver.Delay = x => ScriptedHid.Clock += x;
        BatteryIo.Now = () => ScriptedHid.Clock;
        PeripheralDriver.Opener = (_, _) => hid;
        try
        {
            var driver = Assert.IsType<VendorBatteryDriver>(PeripheralRegistry.Claim(d));
            Assert.Equal(model, driver.Model);
            var start = ScriptedHid.Clock;
            var b = driver.ReadBattery();
            ms = ScriptedHid.Clock - start;
            return b;
        }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    // HIDV1 (tests/jbl_quantum810_driver_test.cpp): feature 68 → 01 linked, feature 49 → percent.
    static readonly HidCollection Q810 = Col(0x0ECB, 0x2069, "mi_05", 0xFF13, 0x0001, 2, 62, 64);

    static Dictionary<byte, byte[]> V1(byte link, byte level) => new() { [0x68] = new byte[] { 0x68, link }, [0x49] = new byte[] { 0x49, level } };

    [Fact]
    public void Hidv1_DecodesTheSourceSamples()
    {
        Assert.Equal((byte)0x4B, JblBattery.Hidv1Value(new byte[] { 0x49, 0x4B }, 0x49));
        Assert.Null(JblBattery.Hidv1Value(new byte[] { 0x68, 0x01 }, 0x49)); // the previous id's answer
        var hid = new JblHid(Q810, V1(0x01, 0x4B));
        Assert.Equal(new PeripheralBattery(75, null), ReadThrough(Device(Q810), "JBL Quantum 810 Wireless", hid, out _));
        Assert.Equal(new (byte, int)[] { (0x68, 2), (0x49, 2) }, hid.Gets);
        Assert.Equal(new PeripheralBattery(100, null), ReadThrough(Device(Q810), "JBL Quantum 810 Wireless", new JblHid(Q810, V1(0x01, 0x64)), out _));
        Assert.Null(ReadThrough(Device(Q810), "JBL Quantum 810 Wireless", new JblHid(Q810, V1(0x01, 0x65)), out _));
        foreach (var link in new byte[] { 0x00, 0x02, 0xFF })
        {
            hid = new JblHid(Q810, V1(link, 0x4B));
            Assert.Null(ReadThrough(Device(Q810), "JBL Quantum 810 Wireless", hid, out _));
            Assert.DoesNotContain(hid.Gets, g => g.Id == 0x49); // battery not asked
        }
    }

    [Fact]
    public void Hidv1_Quantum800_FallsBackToTheFullLengthReport()
    {
        var q800 = Col(0x0ECB, 0x203E, "mi_05", 0xFF00, 0x0001, 64, 64, 64);
        var full = new Dictionary<byte, byte[]> { [0x68] = Hex("68 01", 64), [0x49] = Hex("49 3C", 64) };
        var hid = new JblHid(q800, full, shortReadsFail: true);
        Assert.Equal(new PeripheralBattery(60, null), ReadThrough(Device(q800), "JBL Quantum 800", hid, out _));
        Assert.Contains((0x49, 64), hid.Gets.Select(g => ((int)g.Id, g.Length)));
    }

    [Fact]
    public void Hidv1_OtherInterface_IsNotClaimed() =>
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x0ECB, 0x2069, "mi_03", 0xFF13, 0x0001, 2, 62, 64))) is VendorBatteryDriver);

    // HIDV3: no source test; reply DERIVED from jbl.cpp's layout: 86 00 DD 01 00 01 00 <len> <status> 0D 00 <size> <value>.
    static readonly HidCollection Q650 = Col(0x0ECB, 0x2125, "mi_04", 0xFF12, 0x0001, 64, 64, 64);
    static readonly byte[] InfoRequest = Hex("88 00 DD 01 00 01 00 02 00 0D 00", 64);

    [Fact]
    public void Hidv3_SendsTheInfoRequest_AndDecodesTheReply()
    {
        Assert.Equal(new PeripheralBattery(89, true), JblBattery.DecodeInfo(0xD9));
        Assert.Equal(new PeripheralBattery(89, false), JblBattery.DecodeInfo(0x59));
        Assert.Null(JblBattery.DecodeInfo(0x65));
        Assert.Null(JblBattery.IsInfoReply(Hex("86 00 DD 01 00 01 00 05 00 00 00 0D 00 00 00 D9", 64))); // empty value
        Assert.False(JblBattery.IsInfoReply(Hex("86 00 DD 01 00 01 00 05 00 00 80 0D 00 01 00 D9", 64))); // error status
        var hid = new JblHid(Q650, new(), r => r.SequenceEqual(InfoRequest)
            ? new[] { Hex("87 00 00", 64), Hex("86 00 DD 01 00 01 00 05 00 00 00 0D 00 01 00 D9", 64) }
            : Array.Empty<byte[]>());
        Assert.Equal(new PeripheralBattery(89, true), ReadThrough(Device(Q650), "JBL Quantum 650 Wireless", hid, out _));
        Assert.Equal(InfoRequest, Assert.Single(hid.Sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Assert.Null(ReadThrough(Device(Q650), "JBL Quantum 650 Wireless", new JblHid(Q650, new()), out var ms));
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
        Assert.Null(ReadThrough(Device(Q810), "JBL Quantum 810 Wireless", new JblHid(Q810, new()), out ms));
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }
}
