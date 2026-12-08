using KosToolbox.Core.Text;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using KosToolbox.Core.Peripherals.Hid;
using Microsoft.Win32.SafeHandles;

namespace KosToolbox.Core.Latency;

/// <summary>A controller the test can read: an XInput slot (Xbox pads) or a HID gamepad/joystick collection. The path is never shown or logged.</summary>
public sealed record PadDevice(string Name, PadKind Kind, int XInputSlot = -1, string? Path = null, bool Bluetooth = false);

/// <summary>
/// The controllers connected now and their reports, read only: XInput state and HID input reports, opened for reading alone. Nothing is
/// sent to a pad (no feature or output report), so its mode, lights and rumble stay as they are.
/// </summary>
public static class Gamepads
{
    public static List<PadDevice> List()
    {
        var list = new List<PadDevice>();
        for (var slot = 0; slot < 4; slot++)
            if (PadNative.XInputGetState(slot, out _) == 0) list.Add(new PadDevice(Txt.PadXbox(slot + 1), PadKind.XInput, slot));
        foreach (var c in HidDevices.Collections())
        {
            if (c.UsagePage != 0x01 || c.Usage is not (0x04 or 0x05) || c.InputLength == 0) continue;
            // XInput pads also have a HID collection ("IG_" in the path, Microsoft's documented marker): read once, through XInput
            if (c.Path.Contains("IG_", StringComparison.OrdinalIgnoreCase)) continue;
            var kind = ControllerTest.KindOf(c.VendorId, c.ProductId);
            var name = c.Product ?? kind switch { PadKind.DualShock4 => "DualShock 4", PadKind.DualSense => "DualSense", _ => Txt.PadController($"{c.VendorId:X4}:{c.ProductId:X4}") };
            list.Add(new PadDevice(c.Bluetooth ? $"{name} (Bluetooth)" : name, kind, Path: c.Path, Bluetooth: c.Bluetooth));
        }
        return list;
    }
}

/// <summary>
/// Reads one controller on its own thread until disposed, stamping each report with the performance counter as it arrives. XInput has no
/// report to wait for, so its state is polled continuously and a sample is taken when the packet number changes (one core busy while it reads).
/// </summary>
public sealed class PadReader : IDisposable
{
    readonly PadDevice _device;
    readonly Action<PadSample> _sample;
    readonly Action<string> _failed;
    readonly Thread _thread;
    volatile bool _stop;

    public PadReader(PadDevice device, Action<PadSample> sample, Action<string> failed)
    {
        (_device, _sample, _failed) = (device, sample, failed);
        _thread = new Thread(Run) { IsBackground = true, Name = "KOS controller test", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop = true;
        if (Thread.CurrentThread != _thread) _thread.Join(2000);
    }

    void Run()
    {
        try
        {
            if (_device.Kind == PadKind.XInput) PollXInput();
            else ReadHid();
        }
        catch (Exception ex) when (!_stop) { _failed(ex.Message); }
        catch (Exception) { } // stopping: a read cut short is expected
    }

    static double Ms(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

    void PollXInput()
    {
        var start = Stopwatch.GetTimestamp();
        uint last = 0;
        var first = true;
        while (!_stop)
        {
            if (PadNative.XInputGetState(_device.XInputSlot, out var s) != 0) throw new InvalidOperationException("The controller was disconnected.");
            if (first || s.Packet != last)
            {
                _sample(ControllerTest.FromXInput(s.Buttons, s.LeftTrigger, s.RightTrigger, s.ThumbLX, s.ThumbLY, s.ThumbRX, s.ThumbRY, Ms(start)));
                (last, first) = (s.Packet, false);
            }
            Thread.SpinWait(200); // well under 0.1 ms between polls: the stamps stay finer than any pad's report interval
        }
    }

    void ReadHid()
    {
        using var handle = PadNative.OpenForReading(_device.Path!);
        using var generic = _device.Kind == PadKind.Generic ? new GenericPad(handle) : null;
        var buffer = new byte[PadNative.InputLength(handle)];
        var start = Stopwatch.GetTimestamp();
        while (!_stop)
        {
            var count = HidHandle.Transfer(handle, buffer, write: false, 200);
            if (count <= 0) continue; // no report in 200 ms: an idle pad that reports on change only
            var ms = Ms(start);
            var sample = generic is not null ? generic.Parse(buffer, count, ms) : ControllerTest.ParsePlayStation(_device.Kind, buffer.AsSpan(0, count), ms);
            if (sample is { } s) _sample(s);
        }
    }
}

/// <summary>
/// A gamepad read through its HID descriptor (hid.dll parses the report): left stick X/Y, right stick Z/Rz (or Rx/Ry when there is no Z/Rz),
/// triggers on whatever of Rx/Ry/Z is left, the hat switch and the button page. Which axis is which is the common layout, not a promise.
/// </summary>
sealed class GenericPad : IDisposable
{
    const ushort Desktop = 0x01, ButtonPage = 0x09, X = 0x30, Y = 0x31, Z = 0x32, Rx = 0x33, Ry = 0x34, Rz = 0x35, HatSwitch = 0x39;
    readonly IntPtr _preparsed;
    readonly Dictionary<ushort, (long Min, long Max, int Bits)> _axes = new();
    readonly ushort? _rightX, _rightY, _leftTrigger, _rightTrigger;

    public GenericPad(SafeFileHandle handle)
    {
        if (!PadNative.HidD_GetPreparsedData(handle, out _preparsed)) throw new InvalidOperationException("Windows gave no report descriptor for this controller.");
        foreach (var cap in PadNative.ValueCaps(_preparsed))
            if (cap.UsagePage == Desktop && !_axes.ContainsKey(cap.Usage)) _axes[cap.Usage] = (cap.Min, cap.Max, cap.Bits);
        var zRz = _axes.ContainsKey(Z) && _axes.ContainsKey(Rz);
        (_rightX, _rightY) = zRz ? (Z, Rz) : _axes.ContainsKey(Rx) && _axes.ContainsKey(Ry) ? (Rx, Ry) : ((ushort?)null, (ushort?)null);
        (_leftTrigger, _rightTrigger) = zRz ? (Have(Rx), Have(Ry)) : (Have(Z), (ushort?)null);
    }

    ushort? Have(ushort usage) => _axes.ContainsKey(usage) ? usage : null;

    long? Raw(ushort usage, byte[] report, int length)
    {
        if (!_axes.TryGetValue(usage, out var a) || PadNative.HidP_GetUsageValue(0, Desktop, 0, usage, out var v, _preparsed, report, (uint)length) != PadNative.StatusSuccess) return null;
        // a signed range comes back as the field's raw bits
        return a.Min < 0 && a.Bits is > 0 and < 32 && (v & (1u << (a.Bits - 1))) != 0 ? v - (1L << a.Bits) : v;
    }

    (long Min, long Max) Range(ushort usage)
    {
        var (min, max, bits) = _axes[usage];
        // descriptors that declare 0..255 in one signed byte read as 0..-1: the field's unsigned range is meant
        return max < min && bits is > 0 and < 32 ? (0, (1L << bits) - 1) : (min, max);
    }

    double AxisOf(ushort? usage, byte[] r, int n, bool flip = false) =>
        usage is { } u && Raw(u, r, n) is { } v ? ControllerTest.Normalize(v, Range(u).Min, Range(u).Max, flip) : 0;

    double TriggerOf(ushort? usage, byte[] r, int n) =>
        usage is { } u && Raw(u, r, n) is { } v ? ControllerTest.NormalizeTrigger(v, Range(u).Min, Range(u).Max) : 0;

    public PadSample? Parse(byte[] report, int length, double ms)
    {
        var buttons = PadButtons.None;
        if (_axes.ContainsKey(HatSwitch) && Raw(HatSwitch, report, length) is { } hat) buttons |= ControllerTest.Hat((int)(hat - _axes[HatSwitch].Min));
        var usages = new ushort[64];
        var count = (uint)usages.Length;
        if (PadNative.HidP_GetUsages(0, ButtonPage, 0, usages, ref count, _preparsed, report, (uint)length) == PadNative.StatusSuccess)
            for (var i = 0; i < count; i++)
                if (usages[i] is >= 1 and <= 15) buttons |= (PadButtons)((uint)PadButtons.Extra << (usages[i] - 1));
        return new PadSample(ms, AxisOf(X, report, length), AxisOf(Y, report, length, flip: true), AxisOf(_rightX, report, length), AxisOf(_rightY, report, length, flip: true),
            TriggerOf(_leftTrigger, report, length), TriggerOf(_rightTrigger, report, length), buttons);
    }

    public void Dispose() => PadNative.HidD_FreePreparsedData(_preparsed);
}

/// <summary>xinput1_4.dll and the hid.dll parsing calls, blittable signatures only (AOT).</summary>
static class PadNative
{
    public const int StatusSuccess = 0x00110000;
    const int ValueCapsSize = 72;

    [StructLayout(LayoutKind.Sequential)]
    public struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    public static extern int XInputGetState(int slot, out XInputState state);

    /// <summary>Read access only, overlapped: input reports, never feature or output reports.</summary>
    public static SafeFileHandle OpenForReading(string path) => HidNative.Open(path, HidNative.GenericRead, HidNative.FlagOverlapped);

    public static int InputLength(SafeFileHandle handle) => HidNative.ReadCaps(handle).InputLength;

    /// <summary>The input value fields of the descriptor: usage page, usage (or the first of a range), logical range and bit size.</summary>
    public static IEnumerable<(ushort UsagePage, ushort Usage, long Min, long Max, int Bits)> ValueCaps(IntPtr preparsed)
    {
        ushort count = 64;
        var raw = new byte[count * ValueCapsSize];
        if (HidP_GetValueCaps(0, raw, ref count, preparsed) != StatusSuccess) yield break;
        for (var i = 0; i < count; i++)
        {
            var c = raw.AsSpan(i * ValueCapsSize, ValueCapsSize);
            // HIDP_VALUE_CAPS: UsagePage @0, BitSize @18, LogicalMin @40, LogicalMax @44, Range.UsageMin / NotRange.Usage @56
            yield return (BinaryPrimitives.ReadUInt16LittleEndian(c), BinaryPrimitives.ReadUInt16LittleEndian(c[56..]),
                BinaryPrimitives.ReadInt32LittleEndian(c[40..]), BinaryPrimitives.ReadInt32LittleEndian(c[44..]), BinaryPrimitives.ReadUInt16LittleEndian(c[18..]));
        }
    }

    [DllImport("hid.dll", SetLastError = true)]
    public static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);

    [DllImport("hid.dll")]
    public static extern bool HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll")]
    static extern int HidP_GetValueCaps(int reportType, [Out] byte[] caps, ref ushort length, IntPtr preparsed);

    [DllImport("hid.dll")]
    public static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection, ushort usage, out uint value, IntPtr preparsed, byte[] report, uint length);

    [DllImport("hid.dll")]
    public static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection, [Out] ushort[] usages, ref uint length, IntPtr preparsed, byte[] report, uint reportLength);
}
