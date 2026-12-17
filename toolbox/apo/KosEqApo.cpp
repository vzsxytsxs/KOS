// KOS Equalizer: an audio processing object (APO) the audio engine (audiodg.exe) loads as an endpoint effect. It runs a chain
// of biquad filters and a preamp over the endpoint's float samples. Its settings are a small text file per endpoint, written by
// KOS Equalizer and KOS Engine; a watcher thread reads it and swaps in new coefficients, so the audio thread never does I/O,
// never takes a lock and never allocates.
//
// audiodg is a privileged process: the settings file and its folders are refused when they're links or (the file and the Audio
// folders) not owned by SYSTEM or Administrators, the file is capped at 64 KB, and a curve boosting more than MaxBoost dB is
// refused (the previous settings stay). What was applied or refused goes to a status file in audiodg's TEMP folder
// (KosEqApo-<endpoint guid>.txt), which KOS Equalizer reads back.
//
// It implements the three APO interfaces itself (the SDK's base class needs ATL). Float samples only, the same format on both
// sides, processed in place.
//
// A "leveler <target dB>" line turns on the volume leveler after the equalizer (Leveler.h); without it the processing is what it
// was before the leveler existed: one test per buffer, nothing per sample.
//
// On a recording device (KOS Mic), "denoise <percent>" and "gate <threshold dB> <attack ms> <hold ms> <release ms>" run noise
// suppression (RNNoise) and a noise gate before the equalizer (Mic.h). The effect sits in the endpoint-effect slot, which Windows
// runs for every stream, raw ones too. Any failure there (a fault, a sample that isn't finite) puts that buffer back as it came and
// leaves the mic part off until the settings change; the status file says so. Their lines do nothing on a playback device.

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <aclapi.h>
#include <initguid.h>
#include <mmdeviceapi.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <ks.h>
#include <ksmedia.h>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cwchar>
#include <locale.h>
#include <new>
#include "Leveler.h"
#include "Mic.h"

// Locked memory for real-time use (audioeng.dll; declared in the SDK's base APO header, which needs ATL)
extern "C" STDAPI AERT_Allocate(size_t size, void** memory);
extern "C" STDAPI AERT_Free(void* memory);

// {610C4861-EB61-417D-A653-45B03D493123}
DEFINE_GUID(CLSID_KosEqApo, 0x610c4861, 0xeb61, 0x417d, 0xa6, 0x53, 0x45, 0xb0, 0x3d, 0x49, 0x31, 0x23);

static std::atomic<long> g_objects{0}, g_locks{0};

// One line to the debugger output (DebugView, "capture global"): what the audio engine asked and what was answered. Never
// called on the audio thread.
static void Trace(const char* format, ...)
{
    char line[300] = "KosEqApo: ";
    va_list args;
    va_start(args, format);
    _vsnprintf_s(line + 10, sizeof line - 12, _TRUNCATE, format, args);
    va_end(args);
    strcat_s(line, "\n");
    OutputDebugStringA(line);
#ifdef KOS_TRACE_FILE
    // Diagnostic builds only (build.cmd doesn't define it): the same lines appended to a file anyone can read.
    HANDLE h = CreateFileW(L"C:\\Users\\Public\\KosEqApo-trace.txt", FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h != INVALID_HANDLE_VALUE)
    {
        char stamped[340];
        SYSTEMTIME t;
        GetLocalTime(&t);
        int n = sprintf_s(stamped, "%02u:%02u:%02u.%03u [%lu] %s", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, GetCurrentProcessId(), line);
        DWORD written = 0;
        if (n > 0) WriteFile(h, stamped, static_cast<DWORD>(n), &written, nullptr);
        CloseHandle(h);
    }
#endif
}

static void TraceGuid(const char* what, REFIID iid)
{
    Trace("%s {%08lX-%04X-%04X-%02X%02X-%02X%02X%02X%02X%02X%02X}", what, iid.Data1, iid.Data2, iid.Data3, iid.Data4[0], iid.Data4[1],
        iid.Data4[2], iid.Data4[3], iid.Data4[4], iid.Data4[5], iid.Data4[6], iid.Data4[7]);
}

namespace
{
constexpr int MaxBands = 64;
constexpr double Pi = 3.14159265358979323846;
constexpr double MaxBoost = 24;            // dB, preamp included; the same number is KosToolbox.Core.Audio.EqSettingsFile.MaxBoost
constexpr DWORD MaxFileBytes = 64 * 1024;

enum class FilterType { Peak, LowShelf, HighShelf, LowPass, HighPass, Notch, BandPass };

struct Band { FilterType type; double frequency, gain, q; };

struct Coefficients { double b0, b1, b2, a1, a2; };

// What the audio thread runs: built on the watcher thread, swapped in whole.
struct Chain
{
    double preamp = 1.0; // linear
    double preampDb = 0;
    int count = 0;
    Coefficients filters[MaxBands];
    double centers[MaxBands];  // each band's frequency as designed: where its peak sits
    kos::LevelerParams leveler; // off unless the file has a leveler line
    kos::MicSettings mic;       // off unless the file has denoise or gate lines (used on recording devices only)
    unsigned generation = 0;
};

// Audio EQ Cookbook (R. Bristow-Johnson), the same formulas as KosToolbox.Core.Audio.Equalizer.Design.
Coefficients Design(const Band& band, double rate)
{
    double f = band.frequency < 1 ? 1 : band.frequency > 0.49 * rate ? 0.49 * rate : band.frequency;
    double q = band.q < 0.1 ? 0.1 : band.q > 30 ? 30 : band.q;
    double gain = band.gain < -30 ? -30 : band.gain > 30 ? 30 : band.gain;
    double w0 = 2 * Pi * f / rate, c = std::cos(w0), alpha = std::sin(w0) / (2 * q), a = std::pow(10.0, gain / 40), tsa = 2 * std::sqrt(a) * alpha;
    double b0, b1, b2, a0, a1, a2;
    switch (band.type)
    {
    case FilterType::LowShelf:
        b0 = a * ((a + 1) - (a - 1) * c + tsa); b1 = 2 * a * ((a - 1) - (a + 1) * c); b2 = a * ((a + 1) - (a - 1) * c - tsa);
        a0 = (a + 1) + (a - 1) * c + tsa; a1 = -2 * ((a - 1) + (a + 1) * c); a2 = (a + 1) + (a - 1) * c - tsa; break;
    case FilterType::HighShelf:
        b0 = a * ((a + 1) + (a - 1) * c + tsa); b1 = -2 * a * ((a - 1) + (a + 1) * c); b2 = a * ((a + 1) + (a - 1) * c - tsa);
        a0 = (a + 1) - (a - 1) * c + tsa; a1 = 2 * ((a - 1) - (a + 1) * c); a2 = (a + 1) - (a - 1) * c - tsa; break;
    case FilterType::LowPass: b0 = (1 - c) / 2; b1 = 1 - c; b2 = b0; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
    case FilterType::HighPass: b0 = (1 + c) / 2; b1 = -(1 + c); b2 = b0; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
    case FilterType::Notch: b0 = 1; b1 = -2 * c; b2 = 1; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
    case FilterType::BandPass: b0 = alpha; b1 = 0; b2 = -alpha; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
    default: b0 = 1 + alpha * a; b1 = -2 * c; b2 = 1 - alpha * a; a0 = 1 + alpha / a; a1 = -2 * c; a2 = 1 - alpha / a; break;
    }
    return { b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0 };
}

// The curve's level in dB at one frequency, preamp included.
double LevelDb(const Chain& chain, double f, double rate)
{
    double w = 2 * Pi * f / rate, c1 = std::cos(w), s1 = -std::sin(w), c2 = std::cos(2 * w), s2 = -std::sin(2 * w), db = chain.preampDb;
    for (int b = 0; b < chain.count; b++)
    {
        const Coefficients& k = chain.filters[b];
        double nr = k.b0 + k.b1 * c1 + k.b2 * c2, ni = k.b1 * s1 + k.b2 * s2;
        double dr = 1 + k.a1 * c1 + k.a2 * c2, di = k.a1 * s1 + k.a2 * s2;
        double power = (nr * nr + ni * ni) / (dr * dr + di * di);
        db += 10 * std::log10(power > 1e-24 ? power : 1e-24);
    }
    return db;
}

// The curve's highest point (as EqSettingsFile.Peak): 1024 log-spaced points from 20 Hz up to where a band can sit
// (0.49 x rate), plus each band's own frequency, so a narrow band between two points isn't missed.
double PeakDb(const Chain& chain, double rate)
{
    double peak = -1e9, top = 0.49 * rate;
    for (int i = 0; i < 1024; i++)
    {
        double db = LevelDb(chain, 20 * std::pow(top / 20, i / 1023.0), rate);
        if (db > peak) peak = db;
    }
    for (int b = 0; b < chain.count; b++)
    {
        double db = LevelDb(chain, chain.centers[b], rate);
        if (db > peak) peak = db;
    }
    return peak;
}

bool ParseType(const char* word, FilterType& type)
{
    static const struct { const char* name; FilterType type; } names[] = {
        { "peak", FilterType::Peak }, { "lowshelf", FilterType::LowShelf }, { "highshelf", FilterType::HighShelf },
        { "lowpass", FilterType::LowPass }, { "highpass", FilterType::HighPass }, { "notch", FilterType::Notch }, { "bandpass", FilterType::BandPass } };
    for (auto& n : names)
        if (_stricmp(word, n.name) == 0) { type = n.type; return true; }
    return false;
}

// One line: "preamp -3.5", "peak 1000 6 1.41" (type, frequency Hz, gain dB, Q), "leveler -20" (the leveler's target, dB RMS,
// -40 to -6), "denoise 90" (noise suppression, 1 to 100 %) or "gate -50 5 200 150" (threshold dB, attack, hold and release ms).
// Anything else, or out of range, is skipped; numbers use a decimal point.
void ParseLine(char* line, Chain& chain, double rate, _locale_t c)
{
    char word[32] = {};
    if (sscanf_s(line, "%31s", word, (unsigned)sizeof word) != 1 || word[0] == '#') return;
    char* p = strstr(line, word) + strlen(word); // past any leading spaces and the word
    char* end = nullptr;
    if (_stricmp(word, "preamp") == 0)
    {
        double db = _strtod_l(p, &end, c);
        if (end != p && db >= -30 && db <= 30) { chain.preampDb = db; chain.preamp = std::pow(10.0, db / 20); }
        return;
    }
    if (_stricmp(word, "leveler") == 0)
    {
        double db = _strtod_l(p, &end, c);
        if (end != p && db >= kos::LevelerMinTarget && db <= kos::LevelerMaxTarget) chain.leveler = kos::LevelerDesign(db, rate);
        return;
    }
    if (_stricmp(word, "denoise") == 0)
    {
        double percent = _strtod_l(p, &end, c);
        if (end != p && percent >= 1 && percent <= 100) chain.mic.denoise = percent / 100;
        return;
    }
    if (_stricmp(word, "gate") == 0)
    {
        double v[4];
        for (double& x : v) { x = _strtod_l(p, &end, c); if (end == p) return; p = end; }
        if (v[0] >= kos::GateMinThreshold && v[0] <= kos::GateMaxThreshold && v[1] >= kos::GateMinAttack && v[1] <= kos::GateMaxAttack
            && v[2] >= 0 && v[2] <= kos::GateMaxHold && v[3] >= kos::GateMinRelease && v[3] <= kos::GateMaxRelease)
            chain.mic.gate = kos::GateDesign::Make(v[0], v[1], v[2], v[3], rate);
        return;
    }
    FilterType type;
    if (!ParseType(word, type) || chain.count >= MaxBands) return;
    double f = _strtod_l(p, &end, c); if (end == p) return; p = end;
    double g = _strtod_l(p, &end, c); if (end == p) return; p = end;
    double q = _strtod_l(p, &end, c); if (end == p) return;
    if (!(f >= 10 && f <= 24000) || !(g >= -30 && g <= 30) || !(q >= 0.1 && q <= 30)) return;
    chain.centers[chain.count] = f > 0.49 * rate ? 0.49 * rate : f;
    chain.filters[chain.count++] = Design({ type, f, g, q }, rate);
}

bool OwnedByAdmins(HANDLE h)
{
    PSID owner = nullptr;
    PSECURITY_DESCRIPTOR sd = nullptr;
    if (GetSecurityInfo(h, SE_FILE_OBJECT, OWNER_SECURITY_INFORMATION, &owner, nullptr, nullptr, nullptr, &sd) != ERROR_SUCCESS) return false;
    bool ok = owner && (IsWellKnownSid(owner, WinLocalSystemSid) || IsWellKnownSid(owner, WinBuiltinAdministratorsSid));
    LocalFree(sd);
    return ok;
}

enum class Load { Ok, Missing, Refused };

// Opens a file or folder on the settings path without following a link there; refuses a link, anything not on a disk and
// (owner) anything SYSTEM or Administrators don't own. Links further up the path are what the folder checks are for.
Load Open(const wchar_t* path, bool folder, bool owner, HANDLE& handle, const char*& problem)
{
    handle = CreateFileW(path, folder ? (FILE_READ_ATTRIBUTES | READ_CONTROL) : GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
        nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT | (folder ? FILE_FLAG_BACKUP_SEMANTICS : 0), nullptr);
    if (handle == INVALID_HANDLE_VALUE)
    {
        handle = nullptr;
        DWORD e = GetLastError();
        if (e == ERROR_FILE_NOT_FOUND || e == ERROR_PATH_NOT_FOUND) { problem = "no settings file"; return Load::Missing; }
        problem = "the settings can't be opened";
        return Load::Refused;
    }
    BY_HANDLE_FILE_INFORMATION info = {};
    if (GetFileType(handle) != FILE_TYPE_DISK || !GetFileInformationByHandle(handle, &info)) problem = "the settings aren't a file on a disk";
    else if (info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) problem = "the settings path holds a link";
    else if (((info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0) != folder) problem = "the settings path holds the wrong kind of item";
    else if (owner && !OwnedByAdmins(handle)) problem = "the settings aren't owned by SYSTEM or Administrators";
    else return Load::Ok;
    CloseHandle(handle);
    handle = nullptr;
    return Load::Refused;
}

// Reads %ProgramData%\TheKOS\Audio\Eq\<guid>.eq into the chain (designed for the rate).
Load ReadSettings(const wchar_t* guid, Chain& chain, double rate, const char*& problem)
{
    wchar_t data[MAX_PATH] = L"C:\\ProgramData", folders[3][MAX_PATH], path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"ProgramData", data, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) wcscpy_s(data, L"C:\\ProgramData");
    swprintf_s(folders[0], L"%s\\TheKOS", data);
    swprintf_s(folders[1], L"%s\\TheKOS\\Audio", data);
    swprintf_s(folders[2], L"%s\\TheKOS\\Audio\\Eq", data);
    swprintf_s(path, L"%s\\TheKOS\\Audio\\Eq\\%s.eq", data, guid);
    HANDLE h = nullptr;
    for (int i = 0; i < 3; i++)
    {
        Load folder = Open(folders[i], true, i > 0, h, problem);
        if (folder != Load::Ok) return folder;
        CloseHandle(h);
    }
    Load file = Open(path, false, true, h, problem);
    if (file != Load::Ok) return file;
    LARGE_INTEGER size = {};
    char* text = nullptr;
    DWORD read = 0;
    Load result = Load::Refused;
    if (!GetFileSizeEx(h, &size) || size.QuadPart > MaxFileBytes) problem = "the settings file is over 64 KB";
    else if (!(text = new (std::nothrow) char[MaxFileBytes + 1])) problem = "out of memory";
    else if (!ReadFile(h, text, MaxFileBytes, &read, nullptr)) problem = "the settings file can't be read";
    else
    {
        text[read] = 0;
        _locale_t c = _create_locale(LC_NUMERIC, "C");
        for (char* line = text; line && *line;)
        {
            char* next = strchr(line, '\n');
            if (next) *next++ = 0;
            ParseLine(line, chain, rate, c);
            line = next;
        }
        _free_locale(c);
        result = Load::Ok;
    }
    delete[] text;
    CloseHandle(h);
    return result;
}

// What the endpoint runs, for KOS Equalizer to read back: one line in %TEMP%\KosEqApo-<guid>.txt (audiodg's TEMP).
void WriteStatus(const wchar_t* guid, const char* text)
{
    wchar_t temp[MAX_PATH], path[MAX_PATH];
    DWORD n = GetTempPathW(MAX_PATH, temp);
    if (n == 0 || n >= MAX_PATH || swprintf_s(path, L"%sKosEqApo-%s.txt", temp, guid) < 0) return;
    HANDLE h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    Trace("status %S: %s", path, text);
    if (h == INVALID_HANDLE_VALUE) { Trace("status file not written: error %lu", GetLastError()); return; }
    DWORD written = 0;
    WriteFile(h, text, static_cast<DWORD>(strlen(text)), &written, nullptr);
    CloseHandle(h);
}

// Shared by an APO and its watcher thread, counted: a watcher that outlives the APO's wait for it (stuck in I/O) still has it.
struct Shared
{
    std::atomic<long> refs{1};
    HANDLE stop = nullptr;
    HMODULE module = nullptr;          // the watcher's reference to this DLL, dropped as it exits
    wchar_t guid[64] = {};
    double rate = 48000;
    std::atomic<Chain*> chain{nullptr};
    std::atomic<int> busy{0};          // the audio thread is inside APOProcess
    std::atomic<unsigned> processed{0}; // buffers the audio thread finished
    Chain* retired = nullptr;          // watcher only: the chain swapped out last, freed once no buffer can be using it
    unsigned retiredAt = 0;
    unsigned generation = 0;
    FILETIME stamp = {};
    bool capture = false;              // a recording device: the mic part runs
    std::atomic<float> micLevel{0};    // the audio thread's: the gate's detector after the last buffer (linear)
    std::atomic<int> micOpen{0};       // and whether the gate was open
    std::atomic<unsigned> micFailed{0}; // the settings generation the mic part failed under (0: none): off until they change
    bool failureReported = false;      // watcher only

    void AddRef() { refs++; }
    void Release() { if (--refs == 0) delete this; }
    ~Shared()
    {
        delete chain.load();
        delete retired;
        if (stop) CloseHandle(stop);
    }
};

// Rereads the settings when the file changed (or always, with force): missing → flat, refused → the previous chain stays.
void Reload(Shared& s, bool force)
{
    if (!s.guid[0]) return;
    if (s.retired)
    {
        // A buffer that took the old chain started before the swap: with the audio thread outside APOProcess, or two buffers
        // finished since, none can still hold it. Otherwise wait for the next round.
        if (s.busy.load() != 0 && s.processed.load() - s.retiredAt < 2) return;
        delete s.retired;
        s.retired = nullptr;
    }
    wchar_t data[MAX_PATH] = L"C:\\ProgramData", path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"ProgramData", data, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) wcscpy_s(data, L"C:\\ProgramData");
    swprintf_s(path, L"%s\\TheKOS\\Audio\\Eq\\%s.eq", data, s.guid);
    WIN32_FILE_ATTRIBUTE_DATA info = {};
    FILETIME stamp = {};
    if (GetFileAttributesExW(path, GetFileExInfoStandard, &info)) stamp = info.ftLastWriteTime;
    if (!force && CompareFileTime(&stamp, &s.stamp) == 0) return;
    s.stamp = stamp;
    auto next = new (std::nothrow) Chain();
    if (!next) return;
    const char* problem = "";
    char status[256];
    Load load = ReadSettings(s.guid, *next, s.rate, problem);
    double peak = load == Load::Ok ? PeakDb(*next, s.rate) : 0;
    if (load == Load::Refused || peak > MaxBoost + 0.5)
    {
        if (load != Load::Refused) problem = "the curve boosts more than +24 dB";
        sprintf_s(status, "refused: %s\r\n", problem);
        WriteStatus(s.guid, status);
        OutputDebugStringA("KosEqApo: settings refused: ");
        OutputDebugStringA(problem);
        OutputDebugStringA("\n");
        delete next;
        return;
    }
    if (load == Load::Missing) { next->count = 0; next->preamp = 1; next->preampDb = 0; }
    next->generation = ++s.generation;
    Chain* previous = s.chain.exchange(next);
    s.retired = previous;
    s.retiredAt = s.processed.load();
    char mic[96] = "";
    if (s.capture && next->mic.denoise > 0)
        sprintf_s(mic, kos::Denoiser::RateSupported(s.rate) ? ", noise suppression %.0f %%" : ", noise suppression %.0f %% (not at this rate)", next->mic.denoise * 100);
    if (s.capture && next->mic.gate.on) sprintf_s(mic + strlen(mic), sizeof mic - strlen(mic), ", gate %.0f dB", next->mic.gate.thresholdDb);
    if (load == Load::Missing) sprintf_s(status, "flat: %s\r\n", problem);
    else if (next->leveler.on)
        sprintf_s(status, "applied: preamp %.2f dB, %d bands, %.0f Hz, leveler %.0f dB%s\r\n", next->preampDb, next->count, s.rate, next->leveler.targetDb, mic);
    else sprintf_s(status, "applied: preamp %.2f dB, %d bands, %.0f Hz%s\r\n", next->preampDb, next->count, s.rate, mic);
    // The audio thread starts the mic part again with these settings; a failure is reported only for the settings it happened under
    // (a buffer still running on the old ones may store its failure after this).
    s.failureReported = false;
    WriteStatus(s.guid, status);
}

// KOS Toolbox shows the gate's meter while %ProgramData%\TheKOS\Audio\meter.on was touched in the last 10 s: only then is the level
// written, ten times a second, to %TEMP%\KosEqApo-<guid>.level (audiodg's TEMP, like the status line): "level -42.5 open".
bool MeterWanted()
{
    wchar_t data[MAX_PATH] = L"C:\\ProgramData", path[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"ProgramData", data, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) wcscpy_s(data, L"C:\\ProgramData");
    swprintf_s(path, L"%s\\TheKOS\\Audio\\meter.on", data);
    WIN32_FILE_ATTRIBUTE_DATA info = {};
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &info)) return false;
    FILETIME now;
    GetSystemTimeAsFileTime(&now);
    ULARGE_INTEGER a, b;
    a.LowPart = now.dwLowDateTime; a.HighPart = now.dwHighDateTime;
    b.LowPart = info.ftLastWriteTime.dwLowDateTime; b.HighPart = info.ftLastWriteTime.dwHighDateTime;
    return a.QuadPart >= b.QuadPart && a.QuadPart - b.QuadPart < 10ULL * 10000000;
}

void WriteLevel(Shared& s)
{
    wchar_t temp[MAX_PATH], path[MAX_PATH];
    DWORD n = GetTempPathW(MAX_PATH, temp);
    if (n == 0 || n >= MAX_PATH || swprintf_s(path, L"%sKosEqApo-%s.level", temp, s.guid) < 0) return;
    float level = s.micLevel.load();
    char text[48];
    int length = sprintf_s(text, "level %.1f %s\r\n", level > 1e-6f ? 20 * std::log10(level) : -120.0, s.micOpen.load() ? "open" : "closed");
    HANDLE h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD written = 0;
    if (length > 0) WriteFile(h, text, static_cast<DWORD>(length), &written, nullptr);
    CloseHandle(h);
}

// Watcher thread: rereads the settings when the file changes (checked twice a second); on a recording device it also reports a
// failure of the mic part once and, with the gate on, writes the meter's level while KOS Toolbox shows it.
DWORD WINAPI Watch(void* param)
{
    auto s = static_cast<Shared*>(param);
    for (unsigned tick = 1; WaitForSingleObject(s->stop, 100) == WAIT_TIMEOUT; tick++)
    {
        if (tick % 5 == 0) Reload(*s, false);
        if (!s->capture || !s->guid[0]) continue;
        if (s->micFailed.load() == s->generation && s->generation != 0 && !s->failureReported)
        {
            WriteStatus(s->guid, "failed: noise suppression and the gate stopped after an error; the sound passes as it came until the settings change\r\n");
            s->failureReported = true;
        }
        Chain* chain = s->chain.load(); // only this thread swaps or frees it
        if (chain && chain->mic.gate.on && MeterWanted()) WriteLevel(*s);
    }
    HMODULE module = s->module;
    s->Release();
    FreeLibraryAndExitThread(module, 0);
}
}

// Whether the audio engine may connect this format: 32-bit float, any channel count and rate within the engine's limits, the
// same on input and output. No other format is suggested (the engine hands system effects float; a suggestion would need
// audiomediatypecrt.lib, which needs ATL).
static HRESULT Supported(IAudioMediaType* opposite, IAudioMediaType* requested, IAudioMediaType** supported)
{
    if (!requested || !supported) return E_POINTER;
    *supported = nullptr;
    UNCOMPRESSEDAUDIOFORMAT f = {};
    if (FAILED(requested->GetUncompressedAudioFormat(&f))) return APOERR_FORMAT_NOT_SUPPORTED;
    if (f.dwSamplesPerFrame < AUDIO_MIN_CHANNELS || f.dwSamplesPerFrame > AUDIO_MAX_CHANNELS || f.fFramesPerSecond < AUDIO_MIN_FRAMERATE || f.fFramesPerSecond > AUDIO_MAX_FRAMERATE)
        return APOERR_FORMAT_NOT_SUPPORTED;
    UNCOMPRESSEDAUDIOFORMAT other = {};
    if (opposite && SUCCEEDED(opposite->GetUncompressedAudioFormat(&other)) && (other.dwSamplesPerFrame != f.dwSamplesPerFrame || other.fFramesPerSecond != f.fFramesPerSecond))
        return APOERR_FORMAT_NOT_SUPPORTED;
    if (f.guidFormatType == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT && f.dwBytesPerSampleContainer == 4 && f.dwValidBitsPerSample == 32)
    {
        requested->AddRef();
        *supported = requested;
        return S_OK;
    }
    return APOERR_FORMAT_NOT_SUPPORTED;
}

static bool IsFloat(IAudioMediaType* type, UNCOMPRESSEDAUDIOFORMAT& f)
{
    return type && SUCCEEDED(type->GetUncompressedAudioFormat(&f)) && f.guidFormatType == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT
        && f.dwBytesPerSampleContainer == 4 && f.dwValidBitsPerSample == 32 && f.dwSamplesPerFrame >= 1 && f.dwSamplesPerFrame <= AUDIO_MAX_CHANNELS;
}

class CKosEqApo final : public IAudioProcessingObject, public IAudioProcessingObjectRT, public IAudioProcessingObjectConfiguration, public IAudioSystemEffects
{
public:
    static APO_REG_PROPERTIES Registration;

    // The audio engine creates APOs aggregated (an outer object of its own holds the inner IUnknown): the interfaces' IUnknown
    // methods go to the outer object, the inner one (m_inner) owns the lifetime. Created alone, the outer object is the inner one.
    explicit CKosEqApo(IUnknown* outer) : m_inner(this), m_outer(outer ? outer : &m_inner) { g_objects++; }
    ~CKosEqApo()
    {
        StopWatcher();
        Free();
        g_objects--;
    }

    IUnknown* Inner() { return &m_inner; }

    // IUnknown of every interface: delegated
    STDMETHODIMP QueryInterface(REFIID iid, void** out) override { return m_outer->QueryInterface(iid, out); }
    STDMETHODIMP_(ULONG) AddRef() override { return m_outer->AddRef(); }
    STDMETHODIMP_(ULONG) Release() override { return m_outer->Release(); }

    // Which endpoint this instance serves: the last device of the collection system effects get is always the endpoint (the
    // others are the topology devices the driver's connectors belong to).
    STDMETHODIMP Initialize(UINT32 size, BYTE* data) override
    {
        if (!data || size < sizeof(APOInitBaseStruct)) { Trace("Initialize: %u bytes, refused", size); return E_INVALIDARG; }
        auto base = reinterpret_cast<APOInitBaseStruct*>(data);
        Trace("Initialize: %u bytes, cbSize %u, clsid %s", size, base->cbSize, base->clsid == CLSID_KosEqApo ? "ours" : "another (refused)");
        if (base->clsid != CLSID_KosEqApo) return E_INVALIDARG;
        m_guid[0] = 0;
        bool discovery = false; // an instance made only to list the device's effects: it never runs, so it leaves the status line alone
        if (size >= sizeof(APOInitSystemEffects2) && base->cbSize >= sizeof(APOInitSystemEffects2))
        {
            EndpointGuid(reinterpret_cast<APOInitSystemEffects2*>(data)->pDeviceCollection);
            discovery = reinterpret_cast<APOInitSystemEffects2*>(data)->InitializeForDiscoveryOnly != FALSE;
        }
        else if (size >= sizeof(APOInitSystemEffects) && base->cbSize >= sizeof(APOInitSystemEffects))
            EndpointGuid(reinterpret_cast<APOInitSystemEffects*>(data)->pDeviceCollection);
        // The audio engine created it for this device; "applied" follows once a stream runs through it.
        if (discovery) {}
        else if (m_guid[0]) WriteStatus(m_guid, "loaded: waiting for a stream\r\n");
        else WriteStatus(L"unknown", "loaded, but the device's id couldn't be read\r\n");
        m_initialized = true;
        return S_OK;
    }

    STDMETHODIMP Reset() override { return S_OK; }
    // The noise suppression's delay while it runs (RNNoise's 20 ms and the queue's start), so recording programs can line the
    // sound up; 0 otherwise.
    STDMETHODIMP GetLatency(HNSTIME* time) override
    {
        if (!time) return E_POINTER;
        *time = m_micLatency.load(std::memory_order_relaxed); // kept by the stream's setup and the audio thread: no chain read here
        return S_OK;
    }
    // The delay the mic part adds with these settings now: 0 when noise suppression is off, can't run here or has failed.
    HNSTIME MicLatency(const kos::MicSettings& mic) const
    {
        return m_mic && mic.denoise > 0 && m_mic->denoiseReady && !m_micFailed ? static_cast<HNSTIME>(m_mic->denoiser.LatencySeconds() * 1e7) : 0;
    }
    STDMETHODIMP GetRegistrationProperties(APO_REG_PROPERTIES** props) override
    {
        if (!props) return E_POINTER;
        *props = static_cast<APO_REG_PROPERTIES*>(CoTaskMemAlloc(sizeof(APO_REG_PROPERTIES)));
        if (!*props) return E_OUTOFMEMORY;
        **props = Registration;
        return S_OK;
    }
    STDMETHODIMP IsInputFormatSupported(IAudioMediaType* output, IAudioMediaType* requested, IAudioMediaType** supported) override
    {
        HRESULT hr = Supported(output, requested, supported);
        TraceFormat("input", requested, hr);
        return hr;
    }
    STDMETHODIMP IsOutputFormatSupported(IAudioMediaType* input, IAudioMediaType* requested, IAudioMediaType** supported) override
    {
        HRESULT hr = Supported(input, requested, supported);
        TraceFormat("output", requested, hr);
        return hr;
    }
    STDMETHODIMP GetInputChannelCount(UINT32* count) override { if (!count) return E_POINTER; *count = m_channels; return S_OK; }
    STDMETHODIMP_(UINT32) CalcInputFrames(UINT32 frames) override { return frames; }
    STDMETHODIMP_(UINT32) CalcOutputFrames(UINT32 frames) override { return frames; }

    STDMETHODIMP LockForProcess(UINT32 inCount, APO_CONNECTION_DESCRIPTOR** in, UINT32 outCount, APO_CONNECTION_DESCRIPTOR** out) override
    {
        if (!m_initialized) return APOERR_NOT_INITIALIZED;
        if (m_locked) return APOERR_APO_LOCKED;
        if (inCount != 1 || outCount != 1 || !in || !out || !in[0] || !out[0]) return APOERR_NUM_CONNECTIONS_INVALID;
        UNCOMPRESSEDAUDIOFORMAT fi = {}, fo = {};
        if (!IsFloat(in[0]->pFormat, fi) || !IsFloat(out[0]->pFormat, fo) || fi.dwSamplesPerFrame != fo.dwSamplesPerFrame || fi.fFramesPerSecond != fo.fFramesPerSecond)
        {
            if (m_guid[0]) WriteStatus(m_guid, "refused: the stream isn't the same 32-bit float format on both sides\r\n");
            return APOERR_INVALID_CONNECTION_FORMAT;
        }
        if (out[0]->u32MaxFrameCount < in[0]->u32MaxFrameCount) return APOERR_INVALID_OUTPUT_MAXFRAMECOUNT;
        Trace("LockForProcess: %u channels, %.0f Hz, %u frames", fi.dwSamplesPerFrame, fi.fFramesPerSecond, in[0]->u32MaxFrameCount);
        m_channels = fi.dwSamplesPerFrame;
        m_rate = fi.fFramesPerSecond;
        size_t bytes = sizeof(double) * 2 * MaxBands * m_channels;
        HRESULT hr = AERT_Allocate(bytes, reinterpret_cast<void**>(&m_state));
        if (FAILED(hr)) return hr;
        ZeroMemory(m_state, bytes);
        m_stateBytes = bytes;
        m_ranGeneration = ~0u;
        m_level = {};
        bool micMemory = true;
        if (m_capture)
        {
            // KOS Mic: its state, RNNoise's and a copy of one buffer (to put back on a failure), all locked memory, all taken now
            // (at most 32 KB a block). Without them the equalizer still runs: the microphone never stops over the mic part.
            m_maxFrames = in[0]->u32MaxFrameCount;
            if (FAILED(AERT_Allocate(sizeof(kos::MicState), reinterpret_cast<void**>(&m_mic)))
                || FAILED(AERT_Allocate(static_cast<size_t>(rnnoise_get_size()), &m_rn))
                || FAILED(AERT_Allocate(sizeof(float) * m_maxFrames * m_channels, reinterpret_cast<void**>(&m_copy)))
                || FAILED(AERT_Allocate(sizeof(float) * (m_outCapacity = kos::Denoiser::OutCapacity(static_cast<int>(m_maxFrames), m_rate)), reinterpret_cast<void**>(&m_out))))
            {
                FreeMic();
                micMemory = false;
            }
            else
            {
                new (m_mic) kos::MicState();
                kos::RsKernel(); // the resampler's table, made here rather than on the audio thread
                m_micGeneration = ~0u;
                m_micFailed = false;
            }
        }
        auto shared = new (std::nothrow) Shared();
        if (!shared) { Free(); return E_OUTOFMEMORY; }
        shared->rate = fi.fFramesPerSecond;
        shared->capture = m_capture;
        wcscpy_s(shared->guid, m_guid);
        Reload(*shared, true);
        m_micLatency.store(0);
        if (Chain* chain = shared->chain.load(); m_mic && chain)
        {
            // The mic part set up here, off the audio thread, for the settings as they are (the audio thread does it again only after a
            // change), so the delay is known before the first buffer.
            m_micFailed = !kos::MicInitGuarded(*m_mic, m_rn, m_out, m_outCapacity, chain->mic, m_rate);
            m_micGeneration = chain->generation;
            m_micLatency.store(chain->mic.Active() ? MicLatency(chain->mic) : 0);
        }
        if (!micMemory && shared->chain.load() && shared->chain.load()->mic.Active()) WriteStatus(m_guid, "applied without noise suppression and the gate: no memory for them at this device's format\r\n");
        m_shared = shared;
        StartWatcher();
        m_locked = true;
        return S_OK;
    }

    STDMETHODIMP UnlockForProcess() override
    {
        if (!m_locked) return APOERR_ALREADY_UNLOCKED;
        StopWatcher();
        Free();
        m_micLatency.store(0);
        m_locked = false;
        return S_OK;
    }

    // The audio thread: no locks, no allocation, no I/O. Float samples, interleaved, in place or copied.
    STDMETHODIMP_(void) APOProcess(UINT32 inCount, APO_CONNECTION_PROPERTY** in, UINT32 outCount, APO_CONNECTION_PROPERTY** out) override
    {
        if (inCount < 1 || outCount < 1) return;
        auto input = in[0];
        auto output = out[0];
        UINT32 frames = input->u32ValidFrameCount;
        auto src = reinterpret_cast<const float*>(input->pBuffer);
        auto dst = reinterpret_cast<float*>(output->pBuffer);
        Shared* s = m_shared;
        if (input->u32BufferFlags == BUFFER_SILENT || !s)
        {
            if (dst != src)
            {
                if (input->u32BufferFlags == BUFFER_SILENT) ZeroMemory(dst, sizeof(float) * frames * m_channels);
                else CopyMemory(dst, src, sizeof(float) * frames * m_channels);
            }
            output->u32ValidFrameCount = frames;
            output->u32BufferFlags = input->u32BufferFlags == BUFFER_SILENT ? BUFFER_SILENT : BUFFER_VALID;
            return;
        }
        s->busy.store(1); // before taking the chain (sequentially consistent): the watcher frees a retired chain only when this is 0
        Chain* chain = s->chain.load();
        if (m_mic && chain && chain->mic.Active() && frames <= m_maxFrames)
        {
            // KOS Mic first: noise suppression and the gate, in place on the output buffer; the equalizer then works from there.
            if (chain->generation != m_micGeneration)
            {
                m_micFailed = !kos::MicInitGuarded(*m_mic, m_rn, m_out, m_outCapacity, chain->mic, m_rate);
                m_micGeneration = chain->generation;
            }
            if (dst != src) CopyMemory(dst, src, sizeof(float) * frames * m_channels);
            kos::MicBuffer(*m_mic, chain->mic, dst, m_copy, static_cast<int>(frames), static_cast<int>(m_channels), m_micFailed);
            src = dst;
            s->micLevel.store(m_mic->level);
            s->micOpen.store(m_mic->gate.open ? 1 : 0);
            s->micFailed.store(m_micFailed ? m_micGeneration : 0);
            m_micLatency.store(MicLatency(chain->mic), std::memory_order_relaxed);
        }
        else if (m_mic) m_micLatency.store(0, std::memory_order_relaxed);
        if (!chain || (chain->count == 0 && chain->preamp == 1.0 && !chain->leveler.on))
        {
            if (dst != src) CopyMemory(dst, src, sizeof(float) * frames * m_channels);
            m_level = {}; // the leveler is off here: turned on again later, it starts from unity (one store per buffer)
        }
        else
        {
            if (chain->generation != m_ranGeneration)
            {
                ZeroMemory(m_state, m_stateBytes); // other filters: their history doesn't fit
                if (!chain->leveler.on) m_level = {}; // turned on again, the leveler starts from unity; a new curve keeps its gain
                m_ranGeneration = chain->generation;
            }
            const UINT32 channels = m_channels;
            bool blewUp = false;
            for (UINT32 ch = 0; ch < channels; ch++)
            {
                double* z = m_state + ch * 2 * MaxBands;
                for (UINT32 i = 0; i < frames; i++)
                {
                    double x = src[i * channels + ch] * chain->preamp;
                    for (int b = 0; b < chain->count; b++)
                    {
                        const Coefficients& k = chain->filters[b];
                        double y = k.b0 * x + z[2 * b];               // transposed direct form II
                        z[2 * b] = k.b1 * x - k.a1 * y + z[2 * b + 1];
                        z[2 * b + 1] = k.b2 * x - k.a2 * y;
                        x = y;
                    }
                    if (!(x > -1e6 && x < 1e6)) blewUp = true; // NaN fails both
                    dst[i * channels + ch] = static_cast<float>(x);
                }
            }
            if (blewUp)
            {
                // A NaN/Inf in (or a filter gone unstable) would stay in the history for good: silence this buffer, start over.
                ZeroMemory(m_state, m_stateBytes);
                ZeroMemory(dst, sizeof(float) * frames * channels);
                m_level = {};
            }
            else if (chain->leveler.on) kos::Level(chain->leveler, m_level, dst, frames, channels); // after the equalizer, in place
        }
        output->u32ValidFrameCount = frames;
        output->u32BufferFlags = BUFFER_VALID;
        s->processed.fetch_add(1);
        s->busy.store(0);
    }

private:
    // The non-delegating IUnknown: the object's identity and reference count.
    struct InnerUnknown final : IUnknown
    {
        CKosEqApo* self;
        std::atomic<ULONG> refs{1};
        explicit InnerUnknown(CKosEqApo* owner) : self(owner) {}
        STDMETHODIMP QueryInterface(REFIID iid, void** out) override
        {
            if (!out) return E_POINTER;
            if (iid == __uuidof(IUnknown)) *out = static_cast<IUnknown*>(this);
            else if (iid == __uuidof(IAudioProcessingObject)) *out = static_cast<IAudioProcessingObject*>(self);
            else if (iid == __uuidof(IAudioProcessingObjectRT)) *out = static_cast<IAudioProcessingObjectRT*>(self);
            else if (iid == __uuidof(IAudioProcessingObjectConfiguration)) *out = static_cast<IAudioProcessingObjectConfiguration*>(self);
            else if (iid == __uuidof(IAudioSystemEffects)) *out = static_cast<IAudioSystemEffects*>(self);
            else
            {
#ifdef KOS_TRACE_FILE
                TraceGuid("QueryInterface: not implemented:", iid); // diagnostic builds only: the audio engine asks this while streaming too
#endif
                *out = nullptr;
                return E_NOINTERFACE;
            }
            static_cast<IUnknown*>(*out)->AddRef(); // the outer object's count for an interface, this one's for the inner IUnknown
            return S_OK;
        }
        STDMETHODIMP_(ULONG) AddRef() override { return ++refs; }
        STDMETHODIMP_(ULONG) Release() override
        {
            ULONG left = --refs;
            if (left == 0) delete self;
            return left;
        }
    } m_inner;
    IUnknown* m_outer;
    bool m_initialized = false, m_locked = false;
    wchar_t m_guid[64] = {};
    UINT32 m_channels = 0;
    double* m_state = nullptr;
    size_t m_stateBytes = 0;
    unsigned m_ranGeneration = ~0u;
    kos::LevelerState m_level;  // the audio thread's own: the leveler's detector and gains
    bool m_capture = false;     // a recording device ("{0.0.1." id): KOS Mic runs
    double m_rate = 48000;
    UINT32 m_maxFrames = 0;
    kos::MicState* m_mic = nullptr; // recording devices only, from LockForProcess
    void* m_rn = nullptr;           // RNNoise's state
    float* m_copy = nullptr;        // the buffer as it came, while the mic part runs on it
    float* m_out = nullptr;         // the noise suppression's output queue
    int m_outCapacity = 0;
    unsigned m_micGeneration = ~0u;
    std::atomic<HNSTIME> m_micLatency{ 0 }; // what GetLatency answers (another thread may ask while the stream runs)
    bool m_micFailed = false;
    Shared* m_shared = nullptr;
    HANDLE m_watcher = nullptr;

    static void TraceFormat(const char* side, IAudioMediaType* type, HRESULT hr)
    {
        UNCOMPRESSEDAUDIOFORMAT f = {};
        if (type && SUCCEEDED(type->GetUncompressedAudioFormat(&f)))
            Trace("%s format %u ch, %.0f Hz, %s %u/%u bits: 0x%08lX", side, f.dwSamplesPerFrame, f.fFramesPerSecond,
                f.guidFormatType == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT ? "float" : "other", f.dwValidBitsPerSample, f.dwBytesPerSampleContainer * 8, hr);
        else Trace("%s format unreadable: 0x%08lX", side, hr);
    }

    // The endpoint's GUID (what follows the id's last '.', hex digits and '-' only, lower case) names its settings file.
    void EndpointGuid(IMMDeviceCollection* devices)
    {
        IMMDevice* device = nullptr;
        UINT count = 0;
        if (!devices || FAILED(devices->GetCount(&count)) || count == 0 || FAILED(devices->Item(count - 1, &device)) || !device) return;
        LPWSTR id = nullptr;
        if (SUCCEEDED(device->GetId(&id)) && id)
        {
            m_capture = wcsncmp(id, L"{0.0.1.", 7) == 0; // recording devices' ids start so (playback "{0.0.0.")
            const wchar_t* guid = wcsrchr(id, L'.');
            guid = guid ? guid + 1 : id;
            size_t j = 0;
            for (size_t i = 0; guid[i] && j < 60; i++)
                if (iswxdigit(guid[i]) || guid[i] == L'-') m_guid[j++] = towlower(guid[i]);
            m_guid[j] = 0;
            Trace("endpoint %S (item %u of %u)", id, count - 1, count);
            CoTaskMemFree(id);
        }
        device->Release();
    }

    void StartWatcher()
    {
        Shared* s = m_shared;
        s->stop = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!s->stop || !GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(&Watch), &s->module)) return;
        s->AddRef();
        m_watcher = CreateThread(nullptr, 0, Watch, s, 0, nullptr);
        if (!m_watcher) { s->Release(); FreeLibrary(s->module); }
    }

    // Asks the watcher to stop and waits a moment; one that doesn't stop in time keeps the shared state and the DLL alive itself.
    void StopWatcher()
    {
        if (!m_shared) return;
        if (m_shared->stop) SetEvent(m_shared->stop);
        if (m_watcher)
        {
            WaitForSingleObject(m_watcher, 2000);
            CloseHandle(m_watcher);
            m_watcher = nullptr;
        }
        m_shared->Release();
        m_shared = nullptr;
    }

    void Free()
    {
        if (m_state) { AERT_Free(m_state); m_state = nullptr; }
        FreeMic();
    }

    void FreeMic()
    {
        if (m_mic) { AERT_Free(m_mic); m_mic = nullptr; }
        if (m_rn) { AERT_Free(m_rn); m_rn = nullptr; }
        if (m_copy) { AERT_Free(m_copy); m_copy = nullptr; }
        if (m_out) { AERT_Free(m_out); m_out = nullptr; }
    }
};

APO_REG_PROPERTIES CKosEqApo::Registration = {
    CLSID_KosEqApo,
    static_cast<APO_FLAG>(APO_FLAG_SAMPLESPERFRAME_MUST_MATCH | APO_FLAG_FRAMESPERSECOND_MUST_MATCH | APO_FLAG_BITSPERSAMPLE_MUST_MATCH | APO_FLAG_INPLACE),
    L"KOS Equalizer", L"KOS", 1, 0, 1, 1, 1, 1, ULONG_MAX, 1, { __uuidof(IAudioProcessingObject) } };

class ClassFactory final : public IClassFactory
{
public:
    STDMETHODIMP QueryInterface(REFIID iid, void** out) override
    {
        if (!out) return E_POINTER;
        if (iid == __uuidof(IUnknown) || iid == __uuidof(IClassFactory)) { *out = this; AddRef(); return S_OK; }
        *out = nullptr;
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return 2; }  // static instance
    STDMETHODIMP_(ULONG) Release() override { return 1; }
    STDMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** out) override
    {
        if (!out) return E_POINTER;
        *out = nullptr;
        TraceGuid(outer ? "CreateInstance (aggregated) for" : "CreateInstance for", iid);
        if (outer && iid != __uuidof(IUnknown)) return CLASS_E_NOAGGREGATION; // an aggregated object hands out its inner IUnknown only
        auto apo = new (std::nothrow) CKosEqApo(outer);
        if (!apo) return E_OUTOFMEMORY;
        HRESULT hr = apo->Inner()->QueryInterface(iid, out);
        apo->Inner()->Release();
        return hr;
    }
    STDMETHODIMP LockServer(BOOL lock) override
    {
        if (lock) g_locks++; else g_locks--;
        return S_OK;
    }
};

static ClassFactory g_factory;

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** out)
{
    if (!out) return E_POINTER;
    *out = nullptr;
    TraceGuid("DllGetClassObject for", iid);
    if (clsid != CLSID_KosEqApo) return CLASS_E_CLASSNOTAVAILABLE;
    return g_factory.QueryInterface(iid, out);
}

STDAPI DllCanUnloadNow() { return g_objects == 0 && g_locks == 0 ? S_OK : S_FALSE; }

BOOL WINAPI DllMain(HINSTANCE module, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(module);
    return TRUE;
}
