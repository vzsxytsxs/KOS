// Test host: drives KosEqApo.dll the way the audio engine does (class factory, Initialize with a device collection naming the
// endpoint, LockForProcess with float stereo at 48 kHz, APOProcess on buffers) and checks what comes out. Nothing is
// registered: the DLL is loaded from its folder. The settings files for the fake endpoints (a playback one, and a recording one for
// KOS Mic) are created and deleted again. Run it elevated: files the DLL accepts must be owned by Administrators (an elevated
// process's default owner).

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <aclapi.h>
#include <initguid.h>
#include <mmdeviceapi.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <ks.h>
#include <ksmedia.h>
#include <chrono>
#include <cmath>
#include <limits>
#include <cstdio>
#include <string>
#include <vector>
#include "Leveler.h"

DEFINE_GUID(CLSID_KosEqApo, 0x610c4861, 0xeb61, 0x417d, 0xa6, 0x53, 0x45, 0xb0, 0x3d, 0x49, 0x31, 0x23);
static const wchar_t* EndpointId = L"{0.0.0.00000000}.{6b05e7a1-0000-4c6f-9a11-000000000042}";
static const wchar_t* MicEndpointId = L"{0.0.1.00000000}.{6b05e7a1-0000-4c6f-9a11-000000000043}";
static int failures;

static void Check(bool ok, const char* what)
{
    printf("%s %s\n", ok ? "PASS" : "FAIL", what);
    if (!ok) failures++;
}

// Just enough of a device and a collection for Initialize to read the endpoint id.
struct FakeDevice : IMMDevice
{
    const wchar_t* deviceId;
    explicit FakeDevice(const wchar_t* id) : deviceId(id) {}
    STDMETHODIMP QueryInterface(REFIID, void** out) override { *out = nullptr; return E_NOINTERFACE; }
    STDMETHODIMP_(ULONG) AddRef() override { return 2; }
    STDMETHODIMP_(ULONG) Release() override { return 1; }
    STDMETHODIMP Activate(REFIID, DWORD, PROPVARIANT*, void**) override { return E_NOTIMPL; }
    STDMETHODIMP OpenPropertyStore(DWORD, IPropertyStore**) override { return E_NOTIMPL; }
    STDMETHODIMP GetId(LPWSTR* id) override
    {
        size_t bytes = (wcslen(deviceId) + 1) * sizeof(wchar_t);
        *id = static_cast<LPWSTR>(CoTaskMemAlloc(bytes));
        memcpy(*id, deviceId, bytes);
        return S_OK;
    }
    STDMETHODIMP GetState(DWORD* state) override { *state = DEVICE_STATE_ACTIVE; return S_OK; }
};

// As the audio engine passes it: the driver's topology device first, the endpoint always last.
struct FakeCollection : IMMDeviceCollection
{
    FakeDevice topology{ L"{2}.topology-of-the-driver" }, endpoint;
    explicit FakeCollection(const wchar_t* id = EndpointId) : endpoint(id) {}
    STDMETHODIMP QueryInterface(REFIID, void** out) override { *out = nullptr; return E_NOINTERFACE; }
    STDMETHODIMP_(ULONG) AddRef() override { return 2; }
    STDMETHODIMP_(ULONG) Release() override { return 1; }
    STDMETHODIMP GetCount(UINT* count) override { *count = 2; return S_OK; }
    STDMETHODIMP Item(UINT index, IMMDevice** out) override { if (index > 1) return E_INVALIDARG; *out = index == 0 ? &topology : &endpoint; return S_OK; }
};

// A media type holding one uncompressed format (the engine passes its own; the SDK's helper library needs ATL).
struct MediaType : IAudioMediaType
{
    UNCOMPRESSEDAUDIOFORMAT format;
    explicit MediaType(const UNCOMPRESSEDAUDIOFORMAT& f) : format(f) {}
    STDMETHODIMP QueryInterface(REFIID iid, void** out) override
    {
        if (iid == __uuidof(IUnknown) || iid == __uuidof(IAudioMediaType)) { *out = this; return S_OK; }
        *out = nullptr;
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return 2; }
    STDMETHODIMP_(ULONG) Release() override { return 1; }
    STDMETHODIMP IsCompressedFormat(BOOL* compressed) override { *compressed = FALSE; return S_OK; }
    STDMETHODIMP IsEqual(IAudioMediaType*, DWORD*) override { return E_NOTIMPL; }
    STDMETHODIMP_(const WAVEFORMATEX*) GetAudioFormat() override { return nullptr; }
    STDMETHODIMP GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* f) override { *f = format; return S_OK; }
};

// The audio engine creates each APO aggregated: its own outer object, holding the APO's inner IUnknown.
struct Outer : IUnknown
{
    IUnknown* inner = nullptr;
    ULONG refs = 1;
    STDMETHODIMP QueryInterface(REFIID iid, void** out) override
    {
        if (iid == __uuidof(IUnknown)) { *out = this; AddRef(); return S_OK; }
        return inner ? inner->QueryInterface(iid, out) : E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return ++refs; }
    STDMETHODIMP_(ULONG) Release() override { return --refs; }
};

static std::wstring SettingsPath(const wchar_t* guid = L"6b05e7a1-0000-4c6f-9a11-000000000042")
{
    wchar_t data[MAX_PATH];
    GetEnvironmentVariableW(L"ProgramData", data, MAX_PATH);
    return std::wstring(data) + L"\\TheKOS\\Audio\\Eq\\" + guid + L".eq";
}

static void WriteSettings(const char* text, const wchar_t* path = nullptr)
{
    FILE* f = nullptr;
    _wfopen_s(&f, path ? path : SettingsPath().c_str(), L"wb");
    if (f) { fputs(text, f); fclose(f); }
}

// The DLL's status line for a fake endpoint (in this process's TEMP, as audiodg's is in its own); ".level" for the meter's file.
static std::string Status(const wchar_t* guid = L"6b05e7a1-0000-4c6f-9a11-000000000042", const wchar_t* extension = L".txt")
{
    wchar_t temp[MAX_PATH];
    GetTempPathW(MAX_PATH, temp);
    FILE* f = nullptr;
    std::string text;
    if (_wfopen_s(&f, (std::wstring(temp) + L"KosEqApo-" + guid + extension).c_str(), L"rb") == 0 && f)
    {
        char line[200] = {};
        if (fgets(line, sizeof line, f)) text = line;
        fclose(f);
    }
    return text;
}

// Replaces the settings with a file this user owns (not Administrators): what a standard user could plant if a folder let them.
static bool PlantUserOwned(const char* text)
{
    std::wstring tmp = SettingsPath() + L".tmp";
    WriteSettings(text, tmp.c_str());
    HANDLE token = nullptr;
    BYTE buffer[256];
    DWORD size = 0;
    bool ok = OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token) && GetTokenInformation(token, TokenUser, buffer, sizeof buffer, &size);
    if (token) CloseHandle(token);
    ok = ok && SetNamedSecurityInfoW(const_cast<wchar_t*>(tmp.c_str()), SE_FILE_OBJECT, OWNER_SECURITY_INFORMATION,
        reinterpret_cast<TOKEN_USER*>(buffer)->User.Sid, nullptr, nullptr, nullptr) == ERROR_SUCCESS;
    return ok && MoveFileExW(tmp.c_str(), SettingsPath().c_str(), MOVEFILE_REPLACE_EXISTING);
}

static double Db(double power) { return 10 * std::log10(power > 1e-30 ? power : 1e-30); }

// The leveler on its own (Leveler.h, the code the DLL runs): stereo 48 kHz in 10 ms buffers. Returns the output's level (dB RMS)
// over the last 2 s; peak gets the highest output sample.
static double LevelSignal(const kos::LevelerParams& p, double seconds, double& peak, double (*signal)(long long frame))
{
    kos::LevelerState s;
    std::vector<float> buffer(480 * 2);
    long long frame = 0, total = static_cast<long long>(seconds * 48000), tail = total - 2 * 48000;
    double sum = 0;
    long long counted = 0;
    peak = 0;
    while (frame < total)
    {
        for (int i = 0; i < 480; i++) buffer[2 * i] = buffer[2 * i + 1] = static_cast<float>(signal(frame + i));
        kos::Level(p, s, buffer.data(), 480, 2);
        for (int i = 0; i < 480; i++, frame++)
        {
            peak = std::fmax(peak, std::fabs(buffer[2 * i]));
            if (frame >= tail) { sum += buffer[2 * i] * buffer[2 * i]; counted++; }
        }
    }
    return Db(sum / counted);
}

static double Sine(long long frame, double rmsDb) { return std::sqrt(2.0) * std::pow(10.0, rmsDb / 20) * std::sin(2 * 3.14159265358979323846 * 1000 * frame / 48000); }

static void LevelerChecks()
{
    auto p = kos::LevelerDesign(-20, 48000);
    double peak = 0, ceiling = std::pow(10.0, kos::LevelerCeilingDb / 20) * (1 + 1e-6);
    double level = LevelSignal(p, 20, peak, [](long long f) { return Sine(f, -30); });
    printf("     leveler -20 dB, a -30 dB sine: %.2f dB after 20 s\n", level);
    Check(std::fabs(level - (-20)) < 1, "the leveler brings a quiet sine to its target");
    level = LevelSignal(p, 20, peak, [](long long f) { return Sine(f, -45); });
    printf("     a -45 dB sine: %.2f dB\n", level);
    Check(level < -45 + kos::LevelerMaxBoostDb + 0.1 && level > -45 + kos::LevelerMaxBoostDb - 1, "and raises a very quiet one by at most +12 dB");
    level = LevelSignal(p, 20, peak, [](long long f) { return Sine(f, -6); });
    printf("     a -6 dB sine: %.2f dB, peak %.4f\n", level, peak);
    Check(level < -17 && peak <= ceiling, "a loud sine is lowered, never above the ceiling");
    LevelSignal(p, 10, peak, [](long long f) { return f < 5 * 48000 ? Sine(f, -40) : Sine(f, 0) * 3; });
    printf("     quiet, then +12 dBFS peaks at once: peak %.4f\n", peak);
    Check(peak <= ceiling, "a sudden loud burst after a quiet part never goes above the ceiling (-1 dBFS)");
    level = LevelSignal(p, 10, peak, [](long long) { return 0.0; });
    Check(peak == 0, "silence stays silent");
    // Noise at -70 dB RMS (a quiet noise floor): never boosted.
    level = LevelSignal(p, 20, peak, [](long long f) {
        unsigned x = static_cast<unsigned>(f) * 2654435761u;
        x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
        return std::sqrt(3.0) * std::pow(10.0, -70 / 20.0) * (x / 2147483648.0 - 1);
    });
    printf("     -70 dB noise: %.2f dB\n", level);
    Check(level < -69.5, "a noise floor below the gate isn't raised");
}

// Cost: `ApoHost bench [seconds]` plays that much (default 60 s) of stereo 48 kHz through the DLL with ten bands, the leveler off
// and on, three rounds each, and prints the best of each. Run it on an idle PC; the checks run first.
static void Bench(IAudioProcessingObjectRT* rt, APO_CONNECTION_PROPERTY& pin, std::vector<float>& buffer, double seconds, UINT32 frames)
{
    const char* bands = "preamp -3\npeak 31 2 1.4\npeak 62 2 1.4\npeak 125 2 1.4\npeak 250 2 1.4\npeak 500 2 1.4\npeak 1000 2 1.4\npeak 2000 2 1.4\npeak 4000 2 1.4\npeak 8000 2 1.4\npeak 16000 2 1.4\n";
    std::vector<float> source(48000 * 2); // one second of a tone mix with a little noise, looped
    for (size_t i = 0; i < source.size() / 2; i++)
    {
        double t = i / 48000.0;
        source[2 * i] = source[2 * i + 1] = static_cast<float>(0.1 * std::sin(2 * 3.14159265358979323846 * 110 * t) + 0.05 * std::sin(2 * 3.14159265358979323846 * 1870 * t) + 0.01 * ((i * 7919 % 1000) / 500.0 - 1));
    }
    APO_CONNECTION_PROPERTY* pins[] = { &pin };
    long long buffers = static_cast<long long>(seconds * 48000 / frames);
    for (int leveler = 0; leveler < 2; leveler++)
    {
        std::string text = std::string(bands) + (leveler ? "leveler -20\n" : "");
        WriteSettings(text.c_str());
        Sleep(1200);
        printf("     status: %s", Status().c_str());
        double best = 1e300;
        for (int round = 0; round < 3; round++)
        {
            size_t at = 0;
            auto start = std::chrono::steady_clock::now();
            for (long long b = 0; b < buffers; b++)
            {
                memcpy(buffer.data(), source.data() + at, sizeof(float) * frames * 2);
                at = (at + frames * 2) % source.size();
                pin.u32ValidFrameCount = frames; pin.u32BufferFlags = BUFFER_VALID;
                rt->APOProcess(1, pins, 1, pins);
            }
            best = std::fmin(best, std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count());
        }
        double samples = static_cast<double>(buffers) * frames * 2;
        printf("BENCH 10 bands, leveler %s: %.0f s of stereo 48 kHz in %.3f s: %.2f ns per sample, %.3f %% of one core\n",
            leveler ? "on " : "off", seconds, best, best * 1e9 / samples, 100 * best / (buffers * frames / 48000.0));
    }
}

// One more instance of the DLL, initialized for `id` and locked for float `channels` x `frames` at `rate`, as the audio engine does.
struct Instance
{
    IAudioProcessingObject* apo = nullptr;
    IAudioProcessingObjectRT* rt = nullptr;
    IAudioProcessingObjectConfiguration* config = nullptr;
    FakeCollection devices;
    UNCOMPRESSEDAUDIOFORMAT format;
    MediaType media;
    std::vector<float> buffer;
    APO_CONNECTION_PROPERTY pin;
    Instance(HRESULT(STDAPICALLTYPE* getClass)(REFCLSID, REFIID, void**), const wchar_t* id, float rate, UINT32 channels, UINT32 frames)
        : devices(id), format{ KSDATAFORMAT_SUBTYPE_IEEE_FLOAT, channels, 4, 32, rate, static_cast<DWORD>(channels == 1 ? KSAUDIO_SPEAKER_MONO : KSAUDIO_SPEAKER_STEREO) },
          media(format), buffer(static_cast<size_t>(frames) * channels), pin{ reinterpret_cast<UINT_PTR>(buffer.data()), frames, BUFFER_VALID, APO_CONNECTION_PROPERTY_SIGNATURE }
    {
        IClassFactory* factory = nullptr;
        if (FAILED(getClass(CLSID_KosEqApo, __uuidof(IClassFactory), reinterpret_cast<void**>(&factory)))) return;
        factory->CreateInstance(nullptr, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&apo));
        factory->Release();
        if (!apo) return;
        apo->QueryInterface(__uuidof(IAudioProcessingObjectRT), reinterpret_cast<void**>(&rt));
        apo->QueryInterface(__uuidof(IAudioProcessingObjectConfiguration), reinterpret_cast<void**>(&config));
        APOInitSystemEffects2 init = {};
        init.APOInit.cbSize = sizeof init;
        init.APOInit.clsid = CLSID_KosEqApo;
        init.pDeviceCollection = &devices;
        apo->Initialize(sizeof init, reinterpret_cast<BYTE*>(&init));
        APO_CONNECTION_DESCRIPTOR in = { APO_CONNECTION_BUFFER_TYPE_EXTERNAL, reinterpret_cast<UINT_PTR>(buffer.data()), frames, &media, APO_CONNECTION_DESCRIPTOR_SIGNATURE };
        APO_CONNECTION_DESCRIPTOR out = in;
        APO_CONNECTION_DESCRIPTOR* ins[] = { &in };
        APO_CONNECTION_DESCRIPTOR* outs[] = { &out };
        HRESULT hr = config->LockForProcess(1, ins, 1, outs);
        if (FAILED(hr)) { printf("     LockForProcess: 0x%08lX\n", hr); config->Release(); rt->Release(); apo->Release(); apo = nullptr; }
    }
    ~Instance()
    {
        if (!apo) return;
        config->UnlockForProcess();
        config->Release();
        rt->Release();
        apo->Release();
    }
    // A format change while the stream lives, as the audio engine does it: the same instance unlocked and locked again.
    bool Relock(float rate, UINT32 channels, UINT32 frames)
    {
        config->UnlockForProcess();
        format.fFramesPerSecond = rate;
        format.dwSamplesPerFrame = channels;
        format.dwChannelMask = channels == 1 ? KSAUDIO_SPEAKER_MONO : KSAUDIO_SPEAKER_STEREO;
        media.format = format;
        buffer.assign(static_cast<size_t>(frames) * channels, 0.0f);
        pin.pBuffer = reinterpret_cast<UINT_PTR>(buffer.data());
        APO_CONNECTION_DESCRIPTOR in = { APO_CONNECTION_BUFFER_TYPE_EXTERNAL, reinterpret_cast<UINT_PTR>(buffer.data()), frames, &media, APO_CONNECTION_DESCRIPTOR_SIGNATURE };
        APO_CONNECTION_DESCRIPTOR out = in;
        APO_CONNECTION_DESCRIPTOR* ins[] = { &in };
        APO_CONNECTION_DESCRIPTOR* outs[] = { &out };
        return SUCCEEDED(config->LockForProcess(1, ins, 1, outs));
    }
    // One buffer in place: the input is what's in `buffer`.
    void Process()
    {
        APO_CONNECTION_PROPERTY* pins[] = { &pin };
        pin.u32ValidFrameCount = static_cast<UINT32>(buffer.size() * 1 / format.dwSamplesPerFrame);
        pin.u32BufferFlags = BUFFER_VALID;
        rt->APOProcess(1, pins, 1, pins);
    }
};

// KOS Mic on a recording device: the equalizer the same as on a playback one, noise suppression and the gate after their lines,
// the delay reported, the meter's file only while asked for; on a playback device their lines do nothing.
static void MicChecks(HRESULT(STDAPICALLTYPE* getClass)(REFCLSID, REFIID, void**), IAudioProcessingObjectRT* playRt, APO_CONNECTION_PROPERTY& playPin, std::vector<float>& playBuffer)
{
    const wchar_t* micGuid = L"6b05e7a1-0000-4c6f-9a11-000000000043";
    const char* curve = "preamp -3\npeak 1000 6 1\nlowshelf 120 4 0.7\nhighpass 80 0 0.7\n";
    WriteSettings(curve);
    WriteSettings(curve, SettingsPath(micGuid).c_str());
    {
        Instance mic(getClass, MicEndpointId, 48000, 2, 480);
        Check(mic.apo != nullptr, "an instance for a recording device, locked");
        if (!mic.apo) return;
        Sleep(1200);
        // The same input through both: the playback device's equalizer and the recording device's give the same samples.
        APO_CONNECTION_PROPERTY* pins[] = { &playPin };
        bool same = true;
        for (int block = 0; block < 100; block++)
        {
            for (UINT32 i = 0; i < 480 * 2; i++)
                mic.buffer[i] = playBuffer[i] = static_cast<float>(0.3 * std::sin(0.002 * (block * 960 + i) * (1 + i % 5)) + 0.05 * std::sin(0.31 * (block * 960 + i)));
            playPin.u32ValidFrameCount = 480; playPin.u32BufferFlags = BUFFER_VALID;
            playRt->APOProcess(1, pins, 1, pins);
            mic.Process();
            for (UINT32 i = 0; i < 480 * 2; i++) same &= mic.buffer[i] == playBuffer[i];
        }
        printf("     recording device status: %s", Status(micGuid).c_str());
        Check(same, "the microphone's equalizer gives the same samples as the playback one's for the same curve");
        HNSTIME latency = -1;
        Check(SUCCEEDED(mic.apo->GetLatency(&latency)) && latency == 0, "no delay reported while noise suppression is off");

        // Noise suppression and the gate: steady noise at -30 dBFS fades out; the status names both; 20 ms reported at 48 kHz.
        WriteSettings("denoise 100\ngate -50 5 200 150\n", SettingsPath(micGuid).c_str());
        Sleep(1200);
        std::string status = Status(micGuid);
        printf("     status: %s", status.c_str());
        Check(status.find("noise suppression 100 %") != std::string::npos && status.find("gate -50 dB") != std::string::npos, "the status names noise suppression and the gate");
        unsigned x = 12345;
        double inSum = 0, outSum = 0;
        bool finite = true;
        for (int block = 0; block < 300; block++)
        {
            std::vector<float> original(480 * 2);
            for (UINT32 i = 0; i < 480; i++)
            {
                x = x * 1664525u + 1013904223u;
                float v = static_cast<float>(0.0316 * 1.732 * (x / 2147483648.0 - 1)); // white noise, -30 dB RMS
                original[2 * i] = original[2 * i + 1] = mic.buffer[2 * i] = mic.buffer[2 * i + 1] = v;
            }
            mic.Process();
            for (float v : mic.buffer) finite &= std::isfinite(v) != 0;
            if (block < 200) continue;
            for (UINT32 i = 0; i < 960; i++) { inSum += original[i] * original[i]; outSum += mic.buffer[i] * mic.buffer[i]; }
        }
        printf("     steady white noise: %.1f dB after 2 s with noise suppression and the gate\n", Db(outSum / 960 / 100) - Db(inSum / 960 / 100));
        Check(finite && Db(outSum) - Db(inSum) < -40, "steady noise goes");
        Check(SUCCEEDED(mic.apo->GetLatency(&latency)) && latency == 200000, "the 20 ms delay is reported while it runs");

        // The meter: written only while KOS Toolbox asks for it (meter.on, touched lately).
        wchar_t data[MAX_PATH], temp[MAX_PATH];
        GetEnvironmentVariableW(L"ProgramData", data, MAX_PATH);
        GetTempPathW(MAX_PATH, temp);
        std::wstring marker = std::wstring(data) + L"\\TheKOS\\Audio\\meter.on", level = std::wstring(temp) + L"KosEqApo-" + micGuid + L".level";
        DeleteFileW(level.c_str());
        Sleep(400);
        Check(GetFileAttributesW(level.c_str()) == INVALID_FILE_ATTRIBUTES, "no meter file while nobody asks for it");
        WriteSettings("", marker.c_str());
        Sleep(400);
        std::string meter = Status(micGuid, L".level");
        printf("     meter: %s", meter.c_str());
        Check(meter.rfind("level ", 0) == 0 && meter.find("closed") != std::string::npos, "the meter's file while asked for: the level, the gate closed on quiet noise");
        DeleteFileW(marker.c_str());
        DeleteFileW(level.c_str());

        // The playback device ignores the mic lines: bit for bit what it gives without them.
        WriteSettings("denoise 100\ngate -20 5 200 150\n");
        Sleep(1200);
        bool untouched = true;
        for (int block = 0; block < 20; block++)
        {
            std::vector<float> original(480 * 2);
            for (UINT32 i = 0; i < 960; i++) original[i] = playBuffer[i] = static_cast<float>(0.01 * std::sin(0.01 * (block * 960 + i)));
            playPin.u32ValidFrameCount = 480; playPin.u32BufferFlags = BUFFER_VALID;
            playRt->APOProcess(1, pins, 1, pins);
            for (UINT32 i = 0; i < 960; i++) untouched &= playBuffer[i] == original[i];
        }
        Check(untouched && Status().find("noise suppression") == std::string::npos, "a playback device ignores the mic lines");
    }
    {
        // 44.1 kHz mono in 441-frame buffers (a common USB microphone): suppression through the resampler, about 21 ms reported.
        WriteSettings("denoise 90\n", SettingsPath(micGuid).c_str());
        Instance mic(getClass, MicEndpointId, 44100, 1, 441);
        Check(mic.apo != nullptr, "a 44.1 kHz mono recording device, locked");
        if (mic.apo)
        {
            for (int block = 0; block < 50; block++)
            {
                for (UINT32 i = 0; i < 441; i++) mic.buffer[i] = static_cast<float>(0.1 * std::sin(2 * 3.14159265358979323846 * 440 * (block * 441 + i) / 44100.0));
                mic.Process();
            }
            HNSTIME latency = 0;
            mic.apo->GetLatency(&latency);
            printf("     44.1 kHz: %.2f ms reported, status %s", latency / 10000.0, Status(micGuid).c_str());
            Check(latency > 200000 && latency < 225000, "at 44.1 kHz the delay reported is 20 to 22.5 ms");

            // The device's format changes under the same instance (16 kHz mono, then 48 kHz stereo): the mic part's memory and state are
            // set up again for each, steady noise still goes, the delay follows the rate.
            unsigned seed = 12345;
            auto noise = [&seed] { seed = seed * 1664525u + 1013904223u; return static_cast<float>((seed >> 8) / 16777216.0 - 0.5) * 0.2f; };
            auto steadyNoiseDb = [&](UINT32 frames, int blocks) {
                double in = 0, out = 0;
                for (int block = 0; block < blocks; block++)
                {
                    std::vector<float> x(mic.buffer.size());
                    for (auto& v : x) v = noise();
                    mic.buffer = x;
                    mic.Process();
                    if (block >= blocks / 2)
                        for (size_t i = 0; i < x.size(); i++) { in += x[i] * x[i]; out += mic.buffer[i] * mic.buffer[i]; }
                }
                (void)frames;
                return 10 * std::log10((out + 1e-20) / in);
            };
            bool relocked = mic.Relock(16000, 1, 160);
            Check(relocked, "the same instance locks again at 16 kHz mono");
            if (relocked)
            {
                double db = steadyNoiseDb(160, 400);
                mic.apo->GetLatency(&latency);
                printf("     after the change to 16 kHz: noise %.1f dB, %.2f ms reported\n", db, latency / 10000.0);
                Check(db < -20 && latency > 210000 && latency < 230000, "after a change to 16 kHz noise still goes and about 22 ms is reported");
            }
            relocked = mic.Relock(48000, 2, 480);
            Check(relocked, "and again at 48 kHz stereo");
            if (relocked)
            {
                double db = steadyNoiseDb(480, 400);
                mic.apo->GetLatency(&latency);
                printf("     after the change to 48 kHz: noise %.1f dB, %.2f ms reported\n", db, latency / 10000.0);
                Check(db < -20 && latency == 200000, "after a change to 48 kHz noise still goes and 20 ms is reported");
            }

            // New settings while the stream runs: the effect rereads them and runs the mic part with them (from its start again).
            WriteSettings("denoise 50\ngate -40 5 200 150\n", SettingsPath(micGuid).c_str());
            Sleep(1500);
            double db = steadyNoiseDb(480, 100);
            std::string status = Status(micGuid);
            printf("     new settings: noise %.1f dB, status %s", db, status.c_str());
            Check(status.find("noise suppression 50 %") != std::string::npos && status.find("gate -40") != std::string::npos && db > -10,
                  "new settings while the stream runs are taken (50 %: much less noise removed)");

            // A NaN from the driver: it reaches RNNoise's output 20 ms later, and that buffer goes out as it came; from then on every buffer
            // passes untouched (the gate would change them otherwise), the status says so once, no delay is reported; new settings start
            // it again.
            auto sine = [&](int block) {
                for (size_t i = 0; i < mic.buffer.size(); i++) mic.buffer[i] = static_cast<float>(0.05 * std::sin(0.01 * (block * 960.0 + i)));
            };
            sine(0);
            mic.buffer[7] = std::numeric_limits<float>::quiet_NaN();
            mic.Process();
            bool finite = true;
            for (int block = 1; block <= 4; block++)
            {
                sine(block);
                mic.Process();
                for (float v : mic.buffer) finite = finite && std::isfinite(v);
            }
            sine(5);
            std::vector<float> before = mic.buffer;
            mic.Process();
            bool same = std::memcmp(before.data(), mic.buffer.data(), sizeof(float) * before.size()) == 0;
            Sleep(400);
            mic.apo->GetLatency(&latency);
            status = Status(micGuid);
            printf("     after a NaN: status %s", status.c_str());
            Check(finite && same && status.find("failed") == 0 && latency == 0,
                  "after a NaN nothing non-finite goes out, the buffers pass as they came, the status says failed, no delay is reported");
            WriteSettings("denoise 90\n", SettingsPath(micGuid).c_str());
            Sleep(1500);
            db = steadyNoiseDb(480, 100);
            status = Status(micGuid);
            Check(status.find("applied") == 0 && db < -10, "new settings after the failure start the mic part again");
        }
    }
    DeleteFileW(SettingsPath(micGuid).c_str());
    WriteSettings("");
}

int main(int argc, char** argv)
{
    const UINT32 Frames = 480, Channels = 2;
    const float Rate = 48000;
    double benchSeconds = argc > 1 && _stricmp(argv[1], "bench") == 0 ? (argc > 2 ? atof(argv[2]) : 60) : 0;
    LevelerChecks();
    wchar_t self[MAX_PATH];
    GetModuleFileNameW(nullptr, self, MAX_PATH);
    *wcsrchr(self, L'\\') = 0;
    std::wstring dllPath = std::wstring(self) + L"\\KosEqApo.dll";
    HMODULE dll = LoadLibraryW(dllPath.c_str());
    Check(dll != nullptr, "the DLL loads");
    if (!dll) return 1;
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);

    // The settings folder: created for the test only if it isn't there, removed again afterwards.
    wchar_t data[MAX_PATH];
    GetEnvironmentVariableW(L"ProgramData", data, MAX_PATH);
    std::wstring audio = std::wstring(data) + L"\\TheKOS\\Audio", eq = audio + L"\\Eq";
    bool madeAudio = CreateDirectoryW(audio.c_str(), nullptr) != 0, madeEq = CreateDirectoryW(eq.c_str(), nullptr) != 0;
    WriteSettings("# test\npeak 1000 6 1\n");

    auto getClass = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(dll, "DllGetClassObject"));
    IClassFactory* factory = nullptr;
    Check(getClass && SUCCEEDED(getClass(CLSID_KosEqApo, __uuidof(IClassFactory), reinterpret_cast<void**>(&factory))), "class factory");
    IAudioProcessingObject* apo = nullptr;
    Check(factory && SUCCEEDED(factory->CreateInstance(nullptr, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&apo))), "an instance");
    if (!apo) return 1;
    {
        Outer outer;
        IUnknown* wrong = nullptr;
        Check(factory->CreateInstance(&outer, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&wrong)) == CLASS_E_NOAGGREGATION,
            "aggregated, only the inner IUnknown is handed out");
        Check(SUCCEEDED(factory->CreateInstance(&outer, __uuidof(IUnknown), reinterpret_cast<void**>(&outer.inner))) && outer.inner,
            "an aggregated instance, as the audio engine creates them");
        IAudioProcessingObject* part = nullptr;
        IUnknown* identity = nullptr;
        if (outer.inner && SUCCEEDED(outer.QueryInterface(__uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&part))) && part)
        {
            part->QueryInterface(__uuidof(IUnknown), reinterpret_cast<void**>(&identity));
            Check(identity == &outer && outer.refs == 3, "its interfaces answer for the outer object and count on it");
            if (identity) identity->Release();
            part->Release();
        }
        else Check(false, "its interfaces through the outer object");
        if (outer.inner) outer.inner->Release();
        Check(outer.refs == 1, "and the outer object's count is back where it was");
    }
    IAudioProcessingObjectRT* rt = nullptr;
    IAudioProcessingObjectConfiguration* config = nullptr;
    IAudioSystemEffects* sfx = nullptr;
    apo->QueryInterface(__uuidof(IAudioProcessingObjectRT), reinterpret_cast<void**>(&rt));
    apo->QueryInterface(__uuidof(IAudioProcessingObjectConfiguration), reinterpret_cast<void**>(&config));
    Check(rt && config && SUCCEEDED(apo->QueryInterface(__uuidof(IAudioSystemEffects), reinterpret_cast<void**>(&sfx))), "real-time, configuration and system-effects interfaces");
    if (sfx) sfx->Release();

    APO_REG_PROPERTIES* reg = nullptr;
    Check(SUCCEEDED(apo->GetRegistrationProperties(&reg)) && reg && reg->clsid == CLSID_KosEqApo && wcscmp(reg->szFriendlyName, L"KOS Equalizer") == 0, "registration properties");
    if (reg) CoTaskMemFree(reg);

    FakeCollection devices;
    APOInitSystemEffects2 init = {};
    init.APOInit.cbSize = sizeof init;
    init.APOInit.clsid = CLSID_KosEqApo;
    init.pDeviceCollection = &devices;
    init.nSoftwareIoDeviceInCollection = 0; // the topology device: not the one that names the settings
    Check(SUCCEEDED(apo->Initialize(sizeof init, reinterpret_cast<BYTE*>(&init))), "Initialize with the endpoint's device collection");

    UNCOMPRESSEDAUDIOFORMAT format = { KSDATAFORMAT_SUBTYPE_IEEE_FLOAT, Channels, 4, 32, Rate, KSAUDIO_SPEAKER_STEREO };
    MediaType media(format);
    IAudioMediaType* type = &media;
    UNCOMPRESSEDAUDIOFORMAT pcm = format;
    pcm.guidFormatType = KSDATAFORMAT_SUBTYPE_PCM;
    pcm.dwBytesPerSampleContainer = 2;
    pcm.dwValidBitsPerSample = 16;
    MediaType wrong(pcm);
    IAudioMediaType* answer = nullptr;
    Check(apo->IsInputFormatSupported(nullptr, type, &answer) == S_OK && answer == type, "float input accepted");
    Check(apo->IsInputFormatSupported(nullptr, &wrong, &answer) == APOERR_FORMAT_NOT_SUPPORTED, "16-bit PCM refused");
    std::vector<float> buffer(Frames * Channels);
    APO_CONNECTION_DESCRIPTOR in = { APO_CONNECTION_BUFFER_TYPE_EXTERNAL, reinterpret_cast<UINT_PTR>(buffer.data()), Frames, type, APO_CONNECTION_DESCRIPTOR_SIGNATURE };
    APO_CONNECTION_DESCRIPTOR out = in;
    APO_CONNECTION_DESCRIPTOR* ins[] = { &in };
    APO_CONNECTION_DESCRIPTOR* outs[] = { &out };
    HRESULT hr = config->LockForProcess(1, ins, 1, outs);
    printf("     LockForProcess: 0x%08lX\n", hr);
    Check(SUCCEEDED(hr), "LockForProcess (float, stereo, 48 kHz, in place)");
    if (FAILED(hr)) return 1;

    APO_CONNECTION_PROPERTY pin = { reinterpret_cast<UINT_PTR>(buffer.data()), Frames, BUFFER_VALID, APO_CONNECTION_PROPERTY_SIGNATURE };
    APO_CONNECTION_PROPERTY pout = pin;
    APO_CONNECTION_PROPERTY* pins[] = { &pin };
    APO_CONNECTION_PROPERTY* pouts[] = { &pout };
    double phase = 0;
    // Plays a sine for a second and returns the output's level relative to the input's, in dB (after 0.5 s of settling).
    auto Gain = [&](double frequency) {
        double inSum = 0, outSum = 0;
        for (int block = 0; block < 100; block++)
        {
            std::vector<float> original(Frames * Channels);
            for (UINT32 i = 0; i < Frames; i++)
            {
                float s = static_cast<float>(0.25 * std::sin(phase));
                phase += 2 * 3.14159265358979323846 * frequency / Rate;
                for (UINT32 c = 0; c < Channels; c++) original[i * Channels + c] = buffer[i * Channels + c] = s;
            }
            pin.u32ValidFrameCount = Frames; pin.u32BufferFlags = BUFFER_VALID;
            rt->APOProcess(1, pins, 1, pouts);
            if (block < 50) continue;
            for (UINT32 i = 0; i < Frames * Channels; i++) { inSum += original[i] * original[i]; outSum += buffer[i] * buffer[i]; }
        }
        return 10 * std::log10(outSum / inSum);
    };

    double atPeak = Gain(1000), below = Gain(100);
    printf("     peak 1 kHz +6 dB Q 1: %.2f dB at 1 kHz, %.2f dB at 100 Hz\n", atPeak, below);
    Check(std::fabs(atPeak - 6) < 0.1, "the 1 kHz peak adds 6 dB at 1 kHz");
    Check(std::fabs(below) < 0.5, "and leaves 100 Hz alone");

    // A change of the file while playing: picked up by the watcher within a second.
    WriteSettings("preamp -6\nlowshelf 120 4 0.7\n");
    Sleep(1200);
    double low = Gain(40), high = Gain(5000);
    printf("     preamp -6, low shelf +4 dB: %.2f dB at 40 Hz, %.2f dB at 5 kHz\n", low, high);
    Check(std::fabs(low - (-2)) < 0.3 && std::fabs(high - (-6)) < 0.2, "a changed file is applied while playing");

    WriteSettings("");
    Sleep(1200);
    Check(std::fabs(Gain(1000)) < 0.01, "an empty file is flat");
    Check(Status().rfind("applied:", 0) == 0, "the status file says what was applied");

    // The leveler off (no leveler line): the output is exactly what it was without one, also above 0 dBFS (nothing limits it).
    auto Exact = [&](double scale) {
        std::vector<float> original(Frames * Channels);
        bool same = true;
        for (int block = 0; block < 50; block++)
        {
            for (UINT32 i = 0; i < Frames * Channels; i++)
                original[i] = buffer[i] = static_cast<float>(0.9 * std::sin(0.001 * (block * Frames * Channels + i) * (1 + i % 7)));
            pin.u32ValidFrameCount = Frames; pin.u32BufferFlags = BUFFER_VALID;
            rt->APOProcess(1, pins, 1, pouts);
            for (UINT32 i = 0; i < Frames * Channels; i++) same &= buffer[i] == static_cast<float>(original[i] * scale); // as the DLL scales: in double, then to float
        }
        return same;
    };
    Check(Exact(1), "flat with the leveler off: the output is the input, bit for bit");
    WriteSettings("# test\npreamp 6.0206\n");
    Sleep(1200);
    Check(Exact(std::pow(10.0, 6.0206 / 20)), "a preamp with the leveler off: every sample scaled, nothing limited");
    WriteSettings("leveler -20\n");
    Sleep(1200);
    printf("     status: %s", Status().c_str());
    Check(Status().find("leveler -20 dB") != std::string::npos, "a leveler line is applied and named in the status");
    for (int i = 0; i < 5; i++) Gain(1000); // 5 s of a -15 dB sine (0.25 peak) settles toward -20 dB
    double leveled = Gain(1000);
    printf("     leveler -20 dB on a -15 dB sine: %.2f dB\n", leveled);
    Check(leveled < -3 && leveled > -6, "the leveler lowers a sine louder than its target");
    WriteSettings("leveler -2\n");
    Sleep(1200);
    Check(std::fabs(Gain(1000)) < 0.01 && Status().find("leveler") == std::string::npos, "a target outside -40 to -6 dB leaves the leveler off");
    WriteSettings("");
    Sleep(1200);

    // Refusals keep what was running.
    WriteSettings("preamp 10\npeak 1000 20 1\n");
    Sleep(1200);
    printf("     status: %s", Status().c_str());
    Check(std::fabs(Gain(1000)) < 0.01 && Status().find("+24 dB") != std::string::npos, "a curve boosting over +24 dB is refused");
    WriteSettings("preamp 2\npeak 2022.7 30 30\n");
    Sleep(1200);
    Check(std::fabs(Gain(1000)) < 0.01 && Status().find("+24 dB") != std::string::npos, "a narrow +32 dB band between the check points is refused");
    if (PlantUserOwned("peak 1000 -6 1\n"))
    {
        Sleep(1200);
        printf("     status: %s", Status().c_str());
        Check(std::fabs(Gain(1000)) < 0.01 && Status().find("owned") != std::string::npos, "a file Administrators don't own is refused");
    }
    else Check(false, "planting a user-owned file (run elevated)");
    DeleteFileW(SettingsPath().c_str());
    std::wstring target = SettingsPath() + L".target";
    WriteSettings("peak 1000 -6 1\n", target.c_str());
    if (CreateSymbolicLinkW(SettingsPath().c_str(), target.c_str(), 0))
    {
        Sleep(1200);
        printf("     status: %s", Status().c_str());
        Check(std::fabs(Gain(1000)) < 0.01 && Status().find("link") != std::string::npos, "a link in place of the file is refused");
        DeleteFileW(SettingsPath().c_str());
    }
    else printf("SKIP a link in place of the file (no symbolic link privilege)\n");
    DeleteFileW(target.c_str());

    pin.u32BufferFlags = BUFFER_SILENT;
    rt->APOProcess(1, pins, 1, pouts);
    Check(pout.u32BufferFlags == BUFFER_SILENT, "silence stays flagged as silence");

    // Cost: ten bands on stereo 48 kHz, 10 ms buffers.
    WriteSettings("preamp -3\npeak 31 2 1.4\npeak 62 2 1.4\npeak 125 2 1.4\npeak 250 2 1.4\npeak 500 2 1.4\npeak 1000 2 1.4\npeak 2000 2 1.4\npeak 4000 2 1.4\npeak 8000 2 1.4\npeak 16000 2 1.4\n");
    Sleep(1200);
    pin.u32BufferFlags = BUFFER_VALID;
    auto start = std::chrono::steady_clock::now();
    for (int i = 0; i < 2000; i++) { pin.u32ValidFrameCount = Frames; pin.u32BufferFlags = BUFFER_VALID; rt->APOProcess(1, pins, 1, pouts); }
    double us = std::chrono::duration<double, std::micro>(std::chrono::steady_clock::now() - start).count() / 2000;
    printf("     10 bands, stereo, 480 frames: %.1f us per buffer (%.3f %% of the 10 ms it covers)\n", us, us / 100);
    bool finite = true;
    for (float v : buffer) finite &= std::isfinite(v) != 0;
    Check(finite && us < 1000, "ten bands cost well under the buffer's time, output finite");

    // A NaN in the input: that buffer goes silent and the filters start over instead of carrying it forever.
    double before = Gain(1000);
    for (auto& v : buffer) v = 0.1f;
    buffer[7] = NAN;
    pin.u32ValidFrameCount = Frames; pin.u32BufferFlags = BUFFER_VALID;
    rt->APOProcess(1, pins, 1, pouts);
    bool silent = true;
    for (float v : buffer) silent &= v == 0;
    Check(silent, "a NaN in the input silences that buffer");
    double after = Gain(1000);
    printf("     before the NaN %.2f dB, after %.2f dB at 1 kHz\n", before, after);
    Check(std::isfinite(after) && std::fabs(after - before) < 0.05, "and the next buffers play as before");

    if (benchSeconds > 0) Bench(rt, pin, buffer, benchSeconds, Frames);

    MicChecks(getClass, rt, pin, buffer);

    Check(SUCCEEDED(config->UnlockForProcess()), "UnlockForProcess");
    rt->Release();
    config->Release();
    apo->Release();
    factory->Release();
    auto canUnload = reinterpret_cast<HRESULT(STDAPICALLTYPE*)()>(GetProcAddress(dll, "DllCanUnloadNow"));
    Check(canUnload && canUnload() == S_OK, "the DLL can unload once everything is released");

    DeleteFileW(SettingsPath().c_str());
    if (madeEq) RemoveDirectoryW(eq.c_str());
    if (madeAudio) RemoveDirectoryW(audio.c_str());
    printf("%d failure(s)\n", failures);
    return failures;
}
