#pragma once
// KOS Replay's logic without capture, encoder or files: the command line, the ring of encoded video frames, the audio timeline and
// ring, the H.264/HEVC parameter sets, the clip names and which old clips go when the folder is over its limit. KosReplay.exe links
// it; KosReplayCore.dll (build.cmd) exports the C functions at the end so the xUnit tests call the same code.
#include <cstdint>
#include <deque>
#include <memory>
#include <string>
#include <vector>

namespace KosReplay
{
    /// 100-ns units per second (Media Foundation's time unit).
    constexpr int64_t Hns = 10'000'000;
    /// Every audio source is converted to this rate, stereo, by Windows' audio engine.
    constexpr int64_t SampleRate = 48'000;
    constexpr int Channels = 2;

    enum class Codec { H264, Hevc, Av1 };
    enum class Audio { None, System, Apps };

    /// What the engine asked for (its settings, checked there first and again here: the limits are the same).
    struct Options
    {
        bool Probe = false;
        /// Capture the whole monitor (the one Window is on, or the main one) or only Window.
        bool OnlyWindow = false;
        uint64_t Window = 0;
        int Fps = 60;
        /// Output height; 0 = the source's own. Never above the source (no upscaling).
        int Height = 1080;
        Codec Video = Codec::H264;
        int Kbps = 15'000;
        int Seconds = 60;
        Audio Sound = Audio::System;
        /// Program names (game.exe) whose sound is captured when Sound is Apps.
        std::vector<std::wstring> Apps;
        /// Microphone: empty = off, "default", or an endpoint id.
        std::wstring Mic;
        int OutVolume = 100, MicVolume = 100;
        /// Separate tracks: the mix, then the output alone, then the microphone alone (when on).
        bool Split = false;
        std::wstring Folder;
        /// Space the clips may use in Folder, in MB; 0 = no limit.
        int64_t MaxMb = 0;
        /// The engine's two named pipes (without \\.\pipe\).
        std::wstring PipeIn, PipeOut;
    };

    constexpr int MinSeconds = 15, MaxSeconds = 300, MinKbps = 1'000, MaxKbps = 150'000, MaxVolume = 200;
    /// The video ring may hold at most this much (bitrate × duration is checked against it before anything starts).
    constexpr int64_t MaxVideoBytes = 1'536LL * 1024 * 1024;

    /// Parses the command line (without the program name); empty when it is usable, otherwise what is wrong.
    std::wstring Parse(const std::vector<std::wstring>& args, Options& options);
    /// The options back as text (the tests read what was parsed).
    std::wstring Describe(const Options& options);
    const wchar_t* CodecName(Codec codec);

    /// Splits a Windows command line as CommandLineToArgvW does.
    std::vector<std::wstring> SplitCommandLine(const std::wstring& line);

    /// One encoded video frame, its time on the recording's clock (100 ns).
    struct Frame
    {
        int64_t Pts = 0, Duration = 0;
        bool Key = false;
        std::vector<uint8_t> Data;
    };

    /// The last Window seconds of encoded video, always starting at a key frame: a whole group of pictures leaves only when the next one
    /// still covers the window (or the ring is over its byte limit), so a clip can always be cut at a key frame. Not thread-safe.
    class VideoRing
    {
    public:
        VideoRing(int64_t windowHns, int64_t maxBytes) : _window(windowHns), _max(maxBytes) {}
        void Push(std::shared_ptr<const Frame> frame);
        /// The frames from the first key frame on (shared: the writer keeps them while the ring moves on).
        std::vector<std::shared_ptr<const Frame>> Snapshot() const;
        int64_t Bytes() const { return _bytes; }
        size_t Count() const { return _frames.size(); }
    private:
        void Trim();
        std::deque<std::shared_ptr<const Frame>> _frames;
        int64_t _bytes = 0, _window, _max;
    };

    /// A track of 16-bit stereo audio at SampleRate, frame 0 being the recording's start; keeps the last Capacity frames.
    class AudioRing
    {
    public:
        explicit AudioRing(int64_t capacityFrames) : _capacity(capacityFrames), _data(static_cast<size_t>(capacityFrames) * Channels) {}
        /// Appends frames at End().
        void Append(const int16_t* samples, int64_t frames);
        int64_t Begin() const { return _end > _capacity ? _end - _capacity : 0; }
        int64_t End() const { return _end; }
        /// Frames [from, to) into out (interleaved); silence where the ring doesn't have them (before Begin, after End).
        void Copy(int64_t from, int64_t to, int16_t* out) const;
    private:
        int64_t _capacity, _end = 0;
        std::vector<int16_t> _data;
    };

    /// Where an audio packet goes on its source's timeline: silence frames to put first (a gap: Windows sends nothing while nothing
    /// plays), or frames of the packet to drop (it overlaps what is there: its clock ran ahead of the recording's).
    struct Placement { int64_t Silence = 0, Skip = 0; };
    /// expected: the next frame the source writes; at: where the packet's own time puts it. Within tolerance it just follows (jitter).
    Placement Place(int64_t expected, int64_t at, int64_t count, int64_t tolerance);

    /// 100-ns time to an audio frame index (rounded down), and a performance-counter reading to 100-ns time since start.
    int64_t FrameAt(int64_t hns);
    int64_t HnsSince(int64_t counter, int64_t start, int64_t frequency);

    /// Float samples to 16-bit, clipped.
    void ToPcm16(const float* in, int16_t* out, size_t count);

    /// The SPS/PPS (H.264) or VPS/SPS/PPS (HEVC) NAL units of an Annex B frame, with their start codes: the MP4 header's sequence header.
    std::vector<uint8_t> ParameterSets(const uint8_t* data, size_t size, Codec codec);

    /// "KOS Replay 2026-12-08 21-04-05.mp4"; an automatic clip's label goes before ".mp4" ("... CS2 3 kills.mp4"), one that isn't such a label is left out.
    std::wstring ClipName(int year, int month, int day, int hour, int minute, int second, const std::wstring& label = L"");
    /// Whether a file name is one of this program's clips (the only files it ever deletes).
    bool IsClipName(const std::wstring& name);

    struct ClipFile { std::wstring Name; uint64_t Bytes = 0; uint64_t Time = 0; };
    /// The clips to delete, the automatic ones first and each kind oldest first, until the rest fit in limitBytes; keep (the clip just saved) is never one of them.
    std::vector<std::wstring> ToDelete(std::vector<ClipFile> files, uint64_t limitBytes, const std::wstring& keep);
}

// For the tests (KosReplayCore.dll). Strings are UTF-16; a function writing text returns its length, or -1 when out is too small.
extern "C"
{
    __declspec(dllexport) int KosReplayParse(const wchar_t* commandLine, wchar_t* out, int outLength);
    __declspec(dllexport) void* KosReplayRingNew(int64_t windowHns, int64_t maxBytes);
    __declspec(dllexport) void KosReplayRingPush(void* ring, int64_t pts, int64_t duration, int key, int bytes);
    __declspec(dllexport) int KosReplayRingSnapshot(void* ring, int64_t* firstPts, int64_t* end, int* firstKey);
    __declspec(dllexport) int64_t KosReplayRingBytes(void* ring);
    __declspec(dllexport) void KosReplayRingFree(void* ring);
    __declspec(dllexport) void* KosReplayAudioNew(int64_t capacityFrames);
    __declspec(dllexport) void KosReplayAudioAppend(void* ring, const int16_t* samples, int64_t frames);
    __declspec(dllexport) void KosReplayAudioCopy(void* ring, int64_t from, int64_t to, int16_t* out);
    __declspec(dllexport) int64_t KosReplayAudioBegin(void* ring);
    __declspec(dllexport) void KosReplayAudioFree(void* ring);
    __declspec(dllexport) void KosReplayPlace(int64_t expected, int64_t at, int64_t count, int64_t tolerance, int64_t* silence, int64_t* skip);
    __declspec(dllexport) int64_t KosReplayFrameAt(int64_t hns);
    __declspec(dllexport) int64_t KosReplayHnsSince(int64_t counter, int64_t start, int64_t frequency);
    __declspec(dllexport) void KosReplayToPcm16(const float* in, int16_t* out, int count);
    __declspec(dllexport) int KosReplayParameterSets(const uint8_t* data, int size, int hevc, uint8_t* out, int outLength);
    __declspec(dllexport) int KosReplayClipName(int year, int month, int day, int hour, int minute, int second, const wchar_t* label, wchar_t* out, int outLength);
    __declspec(dllexport) int KosReplayIsClipName(const wchar_t* name);
    /// names: '|'-separated; bytes and times by index. Writes the names to delete, '|'-separated.
    __declspec(dllexport) int KosReplayToDelete(const wchar_t* names, const uint64_t* bytes, const uint64_t* times, uint64_t limitBytes, const wchar_t* keep, wchar_t* out, int outLength);
}
