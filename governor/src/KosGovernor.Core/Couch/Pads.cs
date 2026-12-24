using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>A controller's buttons; the values are XInput's own bits, so a reading maps by a cast.</summary>
[Flags]
public enum PadButtons : ushort
{
    None = 0, Up = 0x1, Down = 0x2, Left = 0x4, Right = 0x8, Menu = 0x10, View = 0x20, LeftStick = 0x40, RightStick = 0x80,
    LB = 0x100, RB = 0x200, Guide = 0x400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000,
}

/// <summary>One reading of a controller: its buttons and the left stick (LY positive is up, as XInput gives it).</summary>
public readonly record struct PadState(PadButtons Buttons, short LX, short LY);

/// <summary>Where the couch reads controllers from; the tests give their own.</summary>
public interface IPadSource
{
    /// <summary>False: nothing connected in that slot (0..3).</summary>
    bool Read(int slot, out PadState state);
    /// <summary>-1 unknown / wired / not connected, 0 empty, 1 low, 2 medium, 3 full.</summary>
    int Battery(int slot);
    /// <summary>The battery from 0 to 100 when the controller says it that way; -1 when it doesn't.</summary>
    int Percent(int slot) => -1;
    /// <summary>Looks for controllers connected since the last look (every two seconds: the part that may take long).</summary>
    void Scan() { }
    /// <summary>The whole of the last reading (both sticks, the triggers, every button), for the controller test; null: none yet.</summary>
    KosToolbox.Core.Latency.PadSample? Sample(int slot) => null;
}

/// <summary>
/// The controllers through xinput1_4.dll. The state read is its export number 100, the only one that reports the logo button; where
/// that export is missing the documented XInputGetState is used (everything but the logo button, so the fallback combination is the way
/// in) and <see cref="GuideReadable"/> turns false.
/// </summary>
internal sealed class XInputPads : IPadSource
{
    [StructLayout(LayoutKind.Sequential)]
    struct State
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;
        public uint Reserved; // export 100 may write past the documented state; an oversized buffer is harmless, a short one is not
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BatteryInfo { public byte Type, Level; }

    // Windows' own xinput1_4.dll, from System32 only: the engine has administrator rights, and no other folder is looked in for it.
    [DllImport("xinput1_4.dll", EntryPoint = "#100"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern uint GetStateWithGuide(uint user, out State state);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern uint GetState(uint user, out State state);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint GetBattery(uint user, byte devType, out BatteryInfo info);

    static volatile bool _noDll, _noGuide;

    /// <summary>False once xinput1_4.dll couldn't be loaded: no controller can be read (the host logs it once).</summary>
    internal static bool Available => !_noDll;

    /// <summary>False once the logo button's export was missing (the host logs it once; the combination still works).</summary>
    public bool GuideReadable => !_noDll && !_noGuide;

    /// <summary>XInput's named bits (0x0800 has no button).</summary>
    const ushort Named = 0xF7FF;

    internal static PadState Map(ushort buttons, short lx, short ly) => new((PadButtons)(buttons & Named), lx, ly);

    /// <summary>Type 0 (disconnected), 1 (wired) and 0xFF (unknown) have no level; any other level than 0..3 is unknown too.</summary>
    internal static int BatteryLevel(byte type, byte level) => type is 0 or 1 or 0xFF || level > 3 ? -1 : level;

    public bool Read(int slot, out PadState state)
    {
        state = default;
        if (_noDll || slot is < 0 or > 3) return false;
        State s;
        try
        {
            uint result;
            if (!_noGuide)
                try { result = GetStateWithGuide((uint)slot, out s); }
                catch (EntryPointNotFoundException) { _noGuide = true; result = GetState((uint)slot, out s); }
            else result = GetState((uint)slot, out s);
            if (result != 0) return false; // ERROR_DEVICE_NOT_CONNECTED
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { _noDll = true; return false; }
        state = Map(s.Buttons, s.LX, s.LY);
        _last[slot] = s;
        return true;
    }

    readonly State?[] _last = new State?[4];

    public KosToolbox.Core.Latency.PadSample? Sample(int slot) => slot is >= 0 and <= 3 && _last[slot] is { } s
        ? KosToolbox.Core.Latency.ControllerTest.FromXInput(s.Buttons, s.LT, s.RT, s.LX, s.LY, s.RX, s.RY, 0) : null;

    public int Battery(int slot)
    {
        if (_noDll || slot is < 0 or > 3) return -1;
        try { return GetBattery((uint)slot, 0, out var b) == 0 ? BatteryLevel(b.Type, b.Level) : -1; }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return -1; }
    }
}
