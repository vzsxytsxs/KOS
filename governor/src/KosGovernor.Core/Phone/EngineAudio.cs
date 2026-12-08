using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace KosGovernor.Core;

public sealed record AudioOutput(string Id, string Name, bool Default);
public sealed record AudioApp(string Id, string Name, int Volume, bool Muted);
public sealed record AudioNow(int Volume, bool Muted, AudioOutput[] Outputs, AudioApp[] Apps);

public interface IEngineAudio
{
    /// The default output's volume (0-100) and mute, the active outputs, the programs playing sound now on the default output (at most 24).
    AudioNow Read();
    /// app null = the default output. Null when done; else "audio-unknown" (no such id now) or "audio-failed".
    string? SetVolume(string? app, int value);
    string? SetMute(string? app, bool muted);
    /// Makes that output the default for every role (console, multimedia, communications), as Windows' sound settings do.
    string? SetDefault(string outputId);
}

/// <summary>
/// Windows' sound for the phone API: the render endpoints (IMMDeviceEnumerator, IAudioEndpointVolume), the default output's sessions
/// (IAudioSessionManager2, ISimpleAudioVolume) and the default output (IPolicyConfig, as the Sound settings and the toolbox's AudioDevices).
/// The engine is Native AOT without built-in COM, so the interfaces are called through their vtables (slots from the Windows SDK headers).
/// Ids are hashes: no endpoint id or program path leaves the PC.
/// </summary>
public sealed unsafe class EngineAudio : IEngineAudio
{
    public const int MaxApps = 24;
    internal const string SystemSoundsName = "System sounds";

    public AudioNow Read()
    {
        try { return Com(ReadNow); }
        catch (Exception e) when (e is COMException or InvalidOperationException) { return new AudioNow(0, false, [], []); }
    }

    public string? SetVolume(string? app, int value) => Set(app,
        v => ((delegate* unmanaged<nint, float, Guid*, int>)Slot(v, 7))(v, Scalar(value), null),   // IAudioEndpointVolume.SetMasterVolumeLevelScalar
        s => ((delegate* unmanaged<nint, float, Guid*, int>)Slot(s, 3))(s, Scalar(value), null));  // ISimpleAudioVolume.SetMasterVolume

    public string? SetMute(string? app, bool muted) => Set(app,
        v => ((delegate* unmanaged<nint, int, Guid*, int>)Slot(v, 14))(v, muted ? 1 : 0, null),    // IAudioEndpointVolume.SetMute
        s => ((delegate* unmanaged<nint, int, Guid*, int>)Slot(s, 5))(s, muted ? 1 : 0, null));    // ISimpleAudioVolume.SetMute

    public string? SetDefault(string outputId)
    {
        try
        {
            return Com(() =>
            {
                var endpoint = Outputs(0).Where(o => o.Hashed == outputId).Select(o => o.Endpoint).FirstOrDefault();
                if (endpoint is null) return "audio-unknown";
                var policy = Create(PolicyConfigClass, IPolicyConfig);
                try
                {
                    fixed (char* id = endpoint)
                        for (var role = 0; role <= 2; role++) // console, multimedia, communications
                            Check(((delegate* unmanaged<nint, char*, int, int>)Slot(policy, 13))(policy, id, role)); // IPolicyConfig.SetDefaultEndpoint
                }
                finally { Release(policy); }
                return null;
            });
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { return "audio-failed"; }
    }

    // ---------- pure parts (tested) ----------

    /// <summary>The first 12 hex digits (lowercase) of the SHA-256 of the UTF-8 text.</summary>
    internal static string Id(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12].ToLowerInvariant();

    internal static string AppId(string imagePath) => Id(imagePath.ToLowerInvariant());

    internal static readonly string SystemSoundsId = Id("system");

    /// <summary>The session's own name when it has one that isn't a resource reference ("@dll,-id"), else the program's file name.</summary>
    internal static string AppName(string? displayName, string imagePath) =>
        !string.IsNullOrWhiteSpace(displayName) && !displayName.StartsWith('@') ? displayName : Path.GetFileNameWithoutExtension(imagePath);

    internal static float Scalar(int percent) => Math.Clamp(percent, 0, 100) / 100f;

    internal static int Percent(float scalar) => (int)Math.Round(Math.Clamp(scalar, 0f, 1f) * 100, MidpointRounding.AwayFromZero);

    /// <summary>One entry per program (its first session), at most <see cref="MaxApps"/>.</summary>
    /// <summary>The instant replay's own process: its capture of the sound is a session too, but it plays nothing.</summary>
    internal static bool IsOwnCapture(string imagePath) => Path.GetFileName(imagePath).Equals("KosReplay.exe", StringComparison.OrdinalIgnoreCase);

    internal static AudioApp[] Distinct(IEnumerable<AudioApp> apps) => apps.DistinctBy(a => a.Id).Take(MaxApps).ToArray();

    // ---------- reading ----------

    static AudioNow ReadNow()
    {
        var enumerator = Create(MMDeviceEnumeratorClass, IMMDeviceEnumerator);
        try
        {
            var device = DefaultOutput(enumerator);
            if (device == 0) return new AudioNow(0, false, Outputs(enumerator).Select(o => new AudioOutput(o.Hashed, o.Name, false)).ToArray(), []);
            try
            {
                var defaultId = DeviceId(device);
                var (volume, muted) = (0, false);
                WithEndpointVolume(device, v =>
                {
                    float level;
                    int mute;
                    Check(((delegate* unmanaged<nint, float*, int>)Slot(v, 9))(v, &level)); // GetMasterVolumeLevelScalar
                    Check(((delegate* unmanaged<nint, int*, int>)Slot(v, 15))(v, &mute));   // GetMute
                    (volume, muted) = (Percent(level), mute != 0);
                });
                var outputs = Outputs(enumerator).Select(o => new AudioOutput(o.Hashed, o.Name, o.Endpoint == defaultId)).ToArray();
                var apps = new List<AudioApp>();
                Sessions(device, (id, name, s) =>
                {
                    float level;
                    int mute;
                    if (((delegate* unmanaged<nint, float*, int>)Slot(s, 4))(s, &level) < 0 || ((delegate* unmanaged<nint, int*, int>)Slot(s, 6))(s, &mute) < 0) return;
                    apps.Add(new AudioApp(id, name, Percent(level), mute != 0));
                });
                return new AudioNow(volume, muted, outputs, Distinct(apps));
            }
            finally { Release(device); }
        }
        finally { Release(enumerator); }
    }

    /// <summary>The active render endpoints: Windows' id, its hash, the friendly name. Opens its own enumerator when given none.</summary>
    static List<(string Endpoint, string Hashed, string Name)> Outputs(nint enumerator)
    {
        var own = enumerator == 0;
        if (own) enumerator = Create(MMDeviceEnumeratorClass, IMMDeviceEnumerator);
        var found = new List<(string, string, string)>();
        nint collection = 0;
        try
        {
            Check(((delegate* unmanaged<nint, int, uint, nint*, int>)Slot(enumerator, 3))(enumerator, 0, 1, &collection)); // EnumAudioEndpoints(eRender, ACTIVE)
            uint count;
            Check(((delegate* unmanaged<nint, uint*, int>)Slot(collection, 3))(collection, &count));
            for (uint i = 0; i < count; i++)
            {
                nint device = 0;
                if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(collection, 4))(collection, i, &device) < 0) continue;
                try
                {
                    var id = DeviceId(device);
                    found.Add((id, Id(id), FriendlyName(device) ?? id));
                }
                catch (COMException) { } // removed while enumerating
                finally { Release(device); }
            }
        }
        finally
        {
            Release(collection);
            if (own) Release(enumerator);
        }
        return found;
    }

    /// <summary>The default render endpoint (console role), or 0 when the PC has none.</summary>
    static nint DefaultOutput(nint enumerator)
    {
        nint device = 0;
        var hr = ((delegate* unmanaged<nint, int, int, nint*, int>)Slot(enumerator, 4))(enumerator, 0, 0, &device); // GetDefaultAudioEndpoint(eRender, eConsole)
        if (hr == ENotFound) return 0;
        Check(hr);
        return device;
    }

    /// <summary>
    /// Each active session on the device with its id, name and ISimpleAudioVolume (released after the callback).
    /// Sessions whose program path can't be read (protected processes) are skipped: their id comes from the path.
    /// </summary>
    static void Sessions(nint device, Action<string, string, nint> each)
    {
        nint manager = 0, sessions = 0;
        try
        {
            var iid = IAudioSessionManager2;
            Check(((delegate* unmanaged<nint, Guid*, uint, nint, nint*, int>)Slot(device, 3))(device, &iid, ClsctxAll, 0, &manager)); // IMMDevice.Activate
            Check(((delegate* unmanaged<nint, nint*, int>)Slot(manager, 5))(manager, &sessions)); // GetSessionEnumerator
            int count;
            Check(((delegate* unmanaged<nint, int*, int>)Slot(sessions, 3))(sessions, &count));
            for (var i = 0; i < count; i++)
            {
                nint control = 0, control2 = 0, simple = 0;
                try
                {
                    if (((delegate* unmanaged<nint, int, nint*, int>)Slot(sessions, 4))(sessions, i, &control) < 0) continue;
                    int state;
                    if (((delegate* unmanaged<nint, int*, int>)Slot(control, 3))(control, &state) < 0 || state != 1) continue; // AudioSessionStateActive
                    if (QueryInterface(control, IAudioSessionControl2, out control2) < 0 || QueryInterface(control, ISimpleAudioVolume, out simple) < 0) continue;
                    string id, name;
                    if (((delegate* unmanaged<nint, int>)Slot(control2, 15))(control2) == 0) (id, name) = (SystemSoundsId, SystemSoundsName); // IsSystemSoundsSession: S_OK = yes, S_FALSE = no
                    else
                    {
                        uint pid;
                        if (((delegate* unmanaged<nint, uint*, int>)Slot(control2, 14))(control2, &pid) < 0) continue; // GetProcessId
                        if (ProcessControl.ImagePath((int)pid) is not { } path || IsOwnCapture(path)) continue;
                        char* display = null;
                        string? shown = null;
                        if (((delegate* unmanaged<nint, char**, int>)Slot(control, 4))(control, &display) >= 0 && display != null) // GetDisplayName
                        {
                            shown = new string(display);
                            Marshal.FreeCoTaskMem((nint)display);
                        }
                        (id, name) = (AppId(path), AppName(shown, path));
                    }
                    each(id, name, simple);
                }
                finally { Release(simple); Release(control2); Release(control); }
            }
        }
        finally { Release(sessions); Release(manager); }
    }

    // ---------- writing ----------

    /// <summary>The default output's endpoint volume (app null) or every active session of that program.</summary>
    static string? Set(string? app, Func<nint, int> onEndpoint, Func<nint, int> onSession)
    {
        try
        {
            return Com(() =>
            {
                var enumerator = Create(MMDeviceEnumeratorClass, IMMDeviceEnumerator);
                try
                {
                    var device = DefaultOutput(enumerator);
                    if (device == 0) return app is null ? "audio-failed" : "audio-unknown";
                    try
                    {
                        if (app is null)
                        {
                            WithEndpointVolume(device, v => Check(onEndpoint(v)));
                            return null;
                        }
                        var (matched, failed) = (0, 0);
                        Sessions(device, (id, _, s) =>
                        {
                            if (id != app) return;
                            matched++;
                            if (onSession(s) < 0) failed++;
                        });
                        return matched == 0 ? "audio-unknown" : failed > 0 ? "audio-failed" : null;
                    }
                    finally { Release(device); }
                }
                finally { Release(enumerator); }
            });
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { return "audio-failed"; }
    }

    // ---------- COM helpers ----------

    static readonly Guid MMDeviceEnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    static readonly Guid IMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    static readonly Guid IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    static readonly Guid IAudioSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
    static readonly Guid IAudioSessionControl2 = new("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d");
    static readonly Guid ISimpleAudioVolume = new("87CE5498-68D6-44E5-9215-6DA47EF883D8");
    static readonly Guid PolicyConfigClass = new("870af99c-171d-4f9e-af0d-e63df40c2bc9");
    static readonly Guid IPolicyConfig = new("f8679f50-850a-41cf-9c72-430f290290c8"); // the Sound settings' own interface, Windows 10+ IID
    static readonly PropertyKey FriendlyNameKey = new() { Fmtid = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 }; // PKEY_Device_FriendlyName

    const uint ClsctxAll = 23;
    const int ENotFound = unchecked((int)0x80070490), RpcEChangedMode = unchecked((int)0x80010106);

    /// <summary>
    /// Runs the work with COM initialized on this thread: the phone's connection threads are plain background threads. A thread that already
    /// is STA (RPC_E_CHANGED_MODE) keeps it: the audio objects work in either apartment.
    /// </summary>
    static T Com<T>(Func<T> work)
    {
        var hr = CoInitializeEx(0, 0); // COINIT_MULTITHREADED
        if (hr < 0 && hr != RpcEChangedMode) throw new COMException("COM initialization failed.", hr);
        try { return work(); }
        finally { if (hr >= 0) CoUninitialize(); }
    }

    static void* Slot(nint p, int index) => (*(void***)p)[index];

    static void Release(nint p)
    {
        if (p != 0) ((delegate* unmanaged<nint, uint>)Slot(p, 2))(p);
    }

    static int QueryInterface(nint p, Guid iid, out nint o)
    {
        nint found = 0;
        var hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(p, 0))(p, &iid, &found);
        o = found;
        return hr;
    }

    static nint Create(Guid clsid, Guid iid)
    {
        Check(CoCreateInstance(&clsid, 0, 1, &iid, out var o)); // CLSCTX_INPROC_SERVER
        return o;
    }

    static void Check(int hr)
    {
        if (hr < 0) throw new COMException("Audio call failed.", hr);
    }

    static string DeviceId(nint device)
    {
        char* id = null;
        Check(((delegate* unmanaged<nint, char**, int>)Slot(device, 5))(device, &id)); // IMMDevice.GetId
        try { return new string(id); }
        finally { Marshal.FreeCoTaskMem((nint)id); }
    }

    static string? FriendlyName(nint device)
    {
        nint store = 0;
        if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(device, 4))(device, 0, &store) < 0) return null; // OpenPropertyStore(STGM_READ)
        try
        {
            var key = FriendlyNameKey;
            PropVariant v;
            if (((delegate* unmanaged<nint, PropertyKey*, PropVariant*, int>)Slot(store, 5))(store, &key, &v) < 0) return null; // GetValue
            try { return v.Type == 31 && v.P1 != 0 ? new string((char*)v.P1) : null; } // VT_LPWSTR
            finally { PropVariantClear(&v); }
        }
        finally { Release(store); }
    }

    static void WithEndpointVolume(nint device, Action<nint> work)
    {
        var iid = IAudioEndpointVolume;
        nint volume = 0;
        Check(((delegate* unmanaged<nint, Guid*, uint, nint, nint*, int>)Slot(device, 3))(device, &iid, ClsctxAll, 0, &volume)); // IMMDevice.Activate
        try { work(volume); }
        finally { Release(volume); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Fmtid; public uint Pid; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint P1; [FieldOffset(16)] public nint P2; }

    [DllImport("ole32.dll")] static extern int CoInitializeEx(nint reserved, uint flags);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, out nint o);
    [DllImport("ole32.dll")] static extern int PropVariantClear(PropVariant* v);
}
