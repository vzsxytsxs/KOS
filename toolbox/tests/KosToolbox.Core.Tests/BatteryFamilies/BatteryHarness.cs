using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// A HID collection driven by a script, on a virtual clock: every report sent (id at [0], padded as Windows pads it) goes to the script,
/// whose replies queue as feature or input reports; a read with nothing queued waits its whole timeout on the clock.
/// </summary>
sealed class ScriptedHid(HidCollection collection, Func<byte[], IEnumerable<byte[]>> script) : IHidTransport
{
    public static long Clock;
    public List<byte[]> Sent { get; } = new();
    readonly Queue<byte[]> _input = new(), _feature = new();
    public HidCollection Collection { get; } = collection;

    /// <summary>Input reports the device sends by itself (listen-only families).</summary>
    public void Push(params byte[][] reports) { foreach (var r in reports) _input.Enqueue(r); }

    void Send(byte[] report, Queue<byte[]> to) { Sent.Add(report); foreach (var r in script(report)) to.Enqueue(r); }
    public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => Send(HidBuffer.Build(reportId, payload, Collection.FeatureLength), _feature);
    public void SetFeature(byte reportId, ReadOnlySpan<byte> payload, int length) => Send(HidBuffer.Build(reportId, payload, length), _feature);
    public byte[] GetFeature(byte reportId) => _feature.Count > 0 ? _feature.Dequeue() : HidBuffer.Build(reportId, default, Collection.FeatureLength);
    public byte[] GetFeature(byte reportId, int length) => _feature.Count > 0 ? _feature.Dequeue() : HidBuffer.Build(reportId, default, length);
    public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = 500) => Send(HidBuffer.Build(reportId, payload, Collection.OutputLength), _input);
    public byte[]? Read(int timeoutMs = 500)
    {
        if (_input.Count > 0) { Clock += 1; return _input.Dequeue(); }
        Clock += timeoutMs;
        return null;
    }
    public byte[] GetInputReport(byte reportId)
    {
        Clock += 1;
        return _input.Count > 0 ? _input.Dequeue() : HidBuffer.Build(reportId, default, Collection.InputLength);
    }
    public void FlushQueue() => _input.Clear();
}

/// <summary>Claims a sample device through the registry and reads its battery over a <see cref="ScriptedHid"/>.</summary>
static class BatteryHarness
{
    public static HidCollection Col(ushort vid, ushort pid, string hw, ushort page, ushort usage, int input, int output, int feature, string? product = "Sample") =>
        new($@"\\?\hid#vid_{vid:x4}&pid_{pid:x4}&{hw}#8&1&0&0000#{{4d1e55b2-f16f-11cf-88cb-001111000030}}", vid, pid, 0x0100, page, usage,
            input, output, feature, product, Guid.Empty, false);

    public static HidDevice Device(params HidCollection[] collections) => new("battery-sample", collections);

    /// <summary>
    /// Claims <paramref name="device"/> with <see cref="PeripheralRegistry.Claim"/> (it must get a battery family with <paramref name="model"/>'s
    /// name), reads the battery once with <paramref name="script"/> answering, and returns it with what was sent and the virtual time it took.
    /// </summary>
    public static (PeripheralBattery? Battery, List<byte[]> Sent, long Ms) Read(HidDevice device, string model, Func<byte[], IEnumerable<byte[]>> script,
        params byte[][] pushed) => Read(device, model, null, script, pushed);

    /// <summary>As above, claimed from <paramref name="models"/> only (a family the registry doesn't list, such as Finalmouse's).</summary>
    public static (PeripheralBattery? Battery, List<byte[]> Sent, long Ms) Read(HidDevice device, string model, IEnumerable<VendorBatteryModel>? models,
        Func<byte[], IEnumerable<byte[]>> script, params byte[][] pushed)
    {
        var sent = new List<byte[]>();
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        PeripheralDriver.Opener = (c, _) =>
        {
            var t = new ScriptedHid(c, script);
            t.Push(pushed);
            return new Recorder(t, sent);
        };
        try
        {
            var driver = Assert.IsType<VendorBatteryDriver>(models is null ? PeripheralRegistry.Claim(device) : VendorBatteryDriver.Claim(device, models));
            Assert.Equal(model, driver.Model);
            var start = ScriptedHid.Clock;
            var battery = driver.ReadBattery();
            return (battery, sent, ScriptedHid.Clock - start);
        }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    /// <summary>Reads with no answer at all: no battery, and no longer than a silent device may take.</summary>
    public static void Silent(HidDevice device, string model, IEnumerable<VendorBatteryModel>? models = null)
    {
        var (battery, _, ms) = Read(device, model, models, _ => Array.Empty<byte[]>());
        Assert.True(battery is null || battery.Percent is null, "a silent device gives no level");
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    /// <summary>Script that answers every report sent with <paramref name="reply"/>(request).</summary>
    public static Func<byte[], IEnumerable<byte[]>> Each(Func<byte[], byte[]?> reply) => r => reply(r) is { } x ? new[] { x } : Array.Empty<byte[]>();

    public static byte[] Hex(string hex) => Convert.FromHexString(hex.Replace(" ", ""));

    /// <summary><paramref name="hex"/> padded with zeros to <paramref name="length"/> bytes.</summary>
    public static byte[] Hex(string hex, int length)
    {
        var b = Hex(hex);
        Array.Resize(ref b, length);
        return b;
    }

    sealed class Recorder(ScriptedHid inner, List<byte[]> log) : IHidTransport
    {
        public HidCollection Collection => inner.Collection;
        public void SetFeature(byte id, ReadOnlySpan<byte> p) { inner.SetFeature(id, p); log.Add(inner.Sent[^1]); }
        public void SetFeature(byte id, ReadOnlySpan<byte> p, int length) { inner.SetFeature(id, p, length); log.Add(inner.Sent[^1]); }
        public byte[] GetFeature(byte id) => inner.GetFeature(id);
        public byte[] GetFeature(byte id, int length) => inner.GetFeature(id, length);
        public void Write(byte id, ReadOnlySpan<byte> p, int t = 500) { inner.Write(id, p, t); log.Add(inner.Sent[^1]); }
        public byte[]? Read(int t = 500) => inner.Read(t);
        public byte[] GetInputReport(byte id) => inner.GetInputReport(id);
        public void FlushQueue() => inner.FlushQueue();
    }
}
