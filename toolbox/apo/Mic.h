// KOS Mic: what KosEqApo.dll runs on a recording device before the equalizer, noise suppression (RNNoise, always at 48 kHz) and a
// noise gate. Shared by the DLL and KosMicCore.dll (the same code for the xUnit tests). The audio thread's rules hold here: no
// locks, no allocation, no I/O. All memory is the caller's (the DLL takes it from the audio engine's locked allocator).
//
// RNNoise works on 480-sample frames at 48 kHz and holds its output 960 samples (its 20 ms window and one frame it keeps: denoise.c
// applies the gains to delayed_X). Another rate goes through a windowed-sinc resampler on the way in and out; buffers that aren't
// whole frames wait in a queue, and the first buffers are padded with silence once, so every call hands back exactly as many
// samples as it got. A stereo microphone is mixed to mono, suppressed once and the result goes to every channel.
#pragma once
#include <cmath>
#include <cstring>
#include <cstdint>
extern "C" {
#include "rnnoise.h"
}

namespace kos
{
constexpr int MicFrame = 480;              // RNNoise's frame: 10 ms at 48 kHz
constexpr double MicRate = 48000;
constexpr int MicDenoiseDelay = 960;       // RNNoise 0.2's own delay at 48 kHz (measured, and denoise.c's delayed_X)
constexpr int MicChunk = 128;              // input frames handled in one go: a longer buffer is split
constexpr double MicMinRate = 8000, MicMaxRate = 96000; // outside these, noise suppression passes the sound
constexpr float RnScale = 32768.0f;        // RNNoise takes 16-bit sample values as floats

// ---------- resampler ----------

constexpr int RsZeros = 16, RsOver = 256;

// sinc(x) x Kaiser window (beta 8) at RsOver points per zero crossing, from 0 to RsZeros (plus a guard point): made once, on the
// first lock (C++ makes this initialization thread-safe), never on the audio thread's first buffer.
inline const float* RsKernel()
{
    static float table[RsZeros * RsOver + 2];
    static const bool ready = []
    {
        auto i0 = [](double x) { double s = 1, t = 1; for (int k = 1; k < 40; k++) { t *= (x / (2 * k)) * (x / (2 * k)); s += t; } return s; };
        const double beta = 8, norm = 1 / i0(beta), pi = 3.14159265358979323846;
        for (int i = 0; i <= RsZeros * RsOver; i++)
        {
            double x = static_cast<double>(i) / RsOver, r = x / RsZeros;
            double sinc = i == 0 ? 1 : std::sin(pi * x) / (pi * x);
            table[i] = static_cast<float>(sinc * i0(beta * std::sqrt(r < 1 ? 1 - r * r : 0)) * norm);
        }
        table[RsZeros * RsOver + 1] = 0;
        return true;
    }();
    (void)ready;
    return table;
}

// Streams one channel from one rate to another (whole hertz). Each output sample sits at an exact position in the input, kept as a
// whole number of 1/to-sample steps, so the number of outputs per buffer never wobbles with rounding (441 samples at 44.1 kHz always
// make 480 at 48 kHz). An output needs `half` input samples on each side: it comes out once they have arrived.
struct Resampler
{
    static constexpr int Capacity = 512;  // more than both sides' taps at any supported rate; longer input goes in pieces
    long long from = 1, to = 1; // the rates
    double cutoff = 1;          // the pass band, relative to the input's Nyquist frequency
    int half = 0;               // taps on each side, in input samples
    long long pos = 0;          // the next output's position in buf, in 1/to input samples
    int count = 0;              // samples in buf
    float buf[Capacity];

    void Init(double fromRate, double toRate)
    {
        RsKernel();
        from = std::llround(fromRate);
        to = std::llround(toRate);
        cutoff = (to < from ? static_cast<double>(to) / from : 1.0) * 0.95;
        half = static_cast<int>(std::ceil(RsZeros / cutoff));
        std::memset(buf, 0, sizeof buf);
        count = half; // silence before the first sample, so the first output sits exactly on it
        pos = static_cast<long long>(half) * to;
    }

    // Takes n input samples and writes the outputs it can make (at most maxOut); returns how many.
    int Process(const float* in, int n, float* out, int maxOut)
    {
        const float* k = RsKernel();
        int made = 0;
        while (true)
        {
            int take = n < Capacity - count ? n : Capacity - count;
            std::memcpy(buf + count, in, sizeof(float) * take);
            count += take; in += take; n -= take;
            int before = made;
            while (made < maxOut && pos / to + half < count)
            {
                long long centre = pos / to;
                double frac = static_cast<double>(pos % to) / to, acc = 0; // relative to centre: the same numbers wherever buf starts
                for (int t = -half + 1; t <= half; t++)
                {
                    long long i = centre + t;
                    double d = std::fabs((t - frac) * cutoff) * RsOver;
                    int j = static_cast<int>(d);
                    if (j >= RsZeros * RsOver) continue;
                    acc += buf[i] * (k[j] + (k[j + 1] - k[j]) * (d - j));
                }
                out[made++] = static_cast<float>(acc * cutoff);
                pos += from;
            }
            long long drop = pos / to - half; // nothing before this is needed again
            if (drop > 0)
            {
                std::memmove(buf, buf + drop, sizeof(float) * (count - drop));
                count -= static_cast<int>(drop);
                pos -= drop * to;
            }
            if (n == 0 || (take == 0 && made == before)) break; // all taken, or the output is full
        }
        return made;
    }
};

// ---------- noise suppression ----------

struct Denoiser
{
    // The 48 kHz queue: one chunk up-sampled from 8 kHz and most of a frame. The output queue is the caller's (OutCapacity): one
    // whole buffer's output waits there, so its length depends on the stream's buffers.
    static constexpr int Queue48 = MicChunk * 6 + MicFrame + 16;
    DenoiseState* state = nullptr; // rnnoise_get_size() bytes of the caller's memory
    float* outq = nullptr;         // device-rate output waiting to be handed out (the caller's memory)
    int outCapacity = 0;
    double rate = MicRate;
    bool resample = false;
    int padded = 0;                // silence handed out while the queues filled (device-rate samples)
    int primed = 0;                // silence put in the 48 kHz queue at the start (48 kHz samples)
    int frameOutLength = 0;        // a frame's length at the device rate (rounded up)
    long long handed = 0;          // device-rate samples handed out
    int in48 = 0, out = 0;         // samples waiting in each queue
    int dryNext = 0;
    Resampler up, down;
    float queue48[Queue48];        // 48 kHz input waiting for a whole frame
    float frameOut[MicFrame];      // one frame of the result, on its way to the down resampler
    float dry[2][MicFrame];        // the last two input frames: the unsuppressed sound, aligned with RNNoise's output

    static bool RateSupported(double r) { return r >= MicMinRate && r <= MicMaxRate; }

    // Floats the output queue needs for buffers of up to maxFrames: one buffer, a frame's burst, a frame of silence, and a frame more.
    static int OutCapacity(int maxFrames, double deviceRate) { return maxFrames + 3 * static_cast<int>(std::ceil(MicFrame * deviceRate / MicRate)) + 16; }

    // stateMemory: rnnoise_get_size() bytes; outMemory: outCapacity floats. Not for the audio thread's buffers: call it when the
    // stream is set up (or the settings change).
    bool Init(void* stateMemory, float* outMemory, int capacity, double deviceRate)
    {
        state = static_cast<DenoiseState*>(stateMemory);
        outq = outMemory;
        outCapacity = capacity;
        rate = deviceRate;
        if (!state || !outq || !RateSupported(rate) || rnnoise_init(state, nullptr) != 0) { state = nullptr; return false; }
        resample = std::llround(rate) != std::llround(MicRate);
        padded = primed = in48 = out = dryNext = 0;
        handed = 0;
        frameOutLength = static_cast<int>(std::ceil(MicFrame * rate / MicRate));
        if (resample)
        {
            up.Init(rate, MicRate);
            down.Init(MicRate, rate);
            // The up resampler holds back its last outputs until it has their right-hand taps: that much silence first, so a 10 ms
            // buffer still makes a whole frame at once (without it, every buffer would wait for the next: 10 ms more).
            primed = static_cast<int>(std::ceil(up.half * MicRate / rate)) + 1;
            std::memset(queue48, 0, sizeof(float) * primed);
            in48 = primed;
        }
        std::memset(dry, 0, sizeof dry);
        return true;
    }

    // What the suppression adds: RNNoise's delay and the silence put in front (the resamplers' outputs sit exactly on their inputs).
    double LatencySeconds() const
    {
        return MicDenoiseDelay / MicRate + primed / MicRate + padded / rate;
    }

    // One piece of a buffer (n <= MicChunk mono samples) in: every whole frame it completes goes through RNNoise into the output
    // queue. wet: how much of RNNoise's output (1 = all; below, the delayed original is mixed back).
    void Push(const float* mono, int n, float wet)
    {
        if (resample) in48 += up.Process(mono, n, queue48 + in48, Queue48 - in48);
        else
        {
            int take = n < Queue48 - in48 ? n : Queue48 - in48;
            std::memcpy(queue48 + in48, mono, sizeof(float) * take);
            in48 += take;
        }
        int used = 0;
        while (in48 - used >= MicFrame)
        {
            float x[MicFrame], y[MicFrame];
            const float* frame = queue48 + used;
            for (int i = 0; i < MicFrame; i++) x[i] = frame[i] * RnScale;
            rnnoise_process_frame(state, y, x);
            float* old = dry[dryNext]; // the frame from two frames ago: what RNNoise's output now is
            float* result = frameOut;
            for (int i = 0; i < MicFrame; i++)
            {
                result[i] = wet * (y[i] / RnScale) + (1 - wet) * old[i];
                old[i] = frame[i];
            }
            dryNext ^= 1;
            if (resample) out += down.Process(result, MicFrame, outq + out, outCapacity - out);
            else
            {
                int take = MicFrame < outCapacity - out ? MicFrame : outCapacity - out;
                std::memcpy(outq + out, result, sizeof(float) * take);
                out += take;
            }
            used += MicFrame;
        }
        if (used > 0)
        {
            std::memmove(queue48, queue48 + used, sizeof(float) * (in48 - used));
            in48 -= used;
        }
    }

    // After the whole buffer went in: makes sure `total` samples can be handed out. Short means silence in front: in the first two
    // frames' time that's the queues filling; later it means buffers that don't line up with frames: one gap, and a whole frame's
    // worth more, so the queue never runs short again.
    void Reserve(int total)
    {
        if (out >= total) return;
        int missing = total - out + (handed >= 2LL * frameOutLength ? frameOutLength : 0);
        if (out + missing > outCapacity) missing = outCapacity - out; // only buffers longer than the stream's own can get here
        std::memmove(outq + missing, outq, sizeof(float) * out);
        std::memset(outq, 0, sizeof(float) * missing);
        out += missing;
        padded += missing;
    }

    // Hands out n samples (after Reserve; fewer only if the buffer was longer than the queue holds: the rest are silent).
    void Pull(float* mono, int n)
    {
        int take = n < out ? n : out;
        std::memcpy(mono, outq, sizeof(float) * take);
        if (take < n) std::memset(mono + take, 0, sizeof(float) * (n - take));
        std::memmove(outq, outq + take, sizeof(float) * (out - take));
        out -= take;
        handed += n;
    }
};

// ---------- noise gate ----------

// The settings line "gate <threshold dB> <attack ms> <hold ms> <release ms>"; these are the limits the DLL takes.
constexpr double GateMinThreshold = -80, GateMaxThreshold = 0;
constexpr double GateMinAttack = 0.1, GateMaxAttack = 100, GateMaxHold = 2000, GateMinRelease = 1, GateMaxRelease = 3000;

struct GateDesign
{
    bool on = false;
    double thresholdDb = -50, attackMs = 5, holdMs = 200, releaseMs = 150;
    float threshold = 0, detectorFall = 0, attackStep = 1, releaseStep = 1;
    int hold = 0;

    static GateDesign Make(double thresholdDb, double attackMs, double holdMs, double releaseMs, double rate)
    {
        GateDesign g;
        g.on = true;
        g.thresholdDb = thresholdDb; g.attackMs = attackMs; g.holdMs = holdMs; g.releaseMs = releaseMs;
        g.threshold = static_cast<float>(std::pow(10.0, thresholdDb / 20));
        g.detectorFall = static_cast<float>(std::exp(-1 / (0.010 * rate))); // the level detector falls with a 10 ms time constant
        g.attackStep = static_cast<float>(1 / (attackMs / 1000 * rate));    // closed to open in attackMs
        g.releaseStep = static_cast<float>(1 / (releaseMs / 1000 * rate));  // open to closed in releaseMs
        g.hold = static_cast<int>(holdMs / 1000 * rate);
        return g;
    }
};

// Opens while the level (the loudest channel, a peak detector) is at or above the threshold; stays open `hold` samples after it
// drops below, then closes over the release. The level is kept for the meter.
struct GateState
{
    float env = 0, gain = 0;
    int holdLeft = 0;
    bool open = false;

    void Reset() { env = 0; gain = 0; holdLeft = 0; open = false; }

    void Process(const GateDesign& g, float* x, int frames, int channels)
    {
        for (int f = 0; f < frames; f++)
        {
            float* s = x + static_cast<size_t>(f) * channels;
            float peak = 0;
            for (int c = 0; c < channels; c++) { float a = std::fabs(s[c]); if (a > peak) peak = a; }
            env = peak > env ? peak : env * g.detectorFall;
            if (env >= g.threshold) { open = true; holdLeft = g.hold; }
            else if (holdLeft > 0) holdLeft--;
            else open = false;
            gain = open ? (gain + g.attackStep < 1 ? gain + g.attackStep : 1) : (gain - g.releaseStep > 0 ? gain - g.releaseStep : 0);
            for (int c = 0; c < channels; c++) s[c] *= gain;
        }
    }
};

// ---------- both, as the DLL runs them ----------

struct MicSettings
{
    double denoise = 0; // 0 = off; else how much of RNNoise's output is heard (0.01 to 1)
    GateDesign gate;
    bool Active() const { return denoise > 0 || gate.on; }
};

struct MicState
{
    Denoiser denoiser;
    GateState gate;
    float mono[MicChunk];
    bool denoiseReady = false;
    float level = 0; // the gate's detector after the last buffer (for the meter)
};
static_assert(sizeof(MicState) <= 32 * 1024 - 64, "the audio engine's locked allocator (AERT_Allocate) hands out at most 32 KB a block");

// One buffer, interleaved, in place: noise suppression, then the gate. Returns false when the output isn't finite (the caller then
// puts the input back). The whole buffer goes in before any of it comes out, so the pieces it's split into never add a delay.
inline bool MicRun(MicState& m, const MicSettings& s, float* x, int frames, int channels)
{
    if (s.denoise > 0 && m.denoiseReady)
    {
        const float wet = static_cast<float>(s.denoise);
        for (int done = 0; done < frames; done += MicChunk)
        {
            int n = frames - done < MicChunk ? frames - done : MicChunk;
            const float* chunk = x + static_cast<size_t>(done) * channels;
            for (int i = 0; i < n; i++)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++) sum += chunk[static_cast<size_t>(i) * channels + c];
                m.mono[i] = sum / channels;
            }
            m.denoiser.Push(m.mono, n, wet);
        }
        m.denoiser.Reserve(frames);
        for (int done = 0; done < frames; done += MicChunk)
        {
            int n = frames - done < MicChunk ? frames - done : MicChunk;
            float* chunk = x + static_cast<size_t>(done) * channels;
            m.denoiser.Pull(m.mono, n);
            for (int i = 0; i < n; i++)
                for (int c = 0; c < channels; c++) chunk[static_cast<size_t>(i) * channels + c] = m.mono[i];
        }
    }
    if (s.gate.on) m.gate.Process(s.gate, x, frames, channels);
    m.level = m.gate.env;
    for (size_t i = 0; i < static_cast<size_t>(frames) * channels; i++)
        if (!(x[i] > -1e6f && x[i] < 1e6f)) return false; // NaN fails both
    return true;
}

// Sets the state up for a stream (or new settings): the suppression's queues and RNNoise from the start, the gate closed.
// rnState: rnnoise_get_size() bytes; out: Denoiser::OutCapacity floats. False when the suppression can't run (the gate still can).
inline bool MicInit(MicState& m, void* rnState, float* out, int outCapacity, const MicSettings& s, double rate)
{
    m.denoiseReady = s.denoise > 0 && m.denoiser.Init(rnState, out, outCapacity, rate);
    m.gate.Reset();
    m.level = 0;
    return s.denoise <= 0 || m.denoiseReady;
}

#ifdef _MSC_VER
#ifdef KOS_MIC_TEST
inline volatile int g_micFault = 0; // tests only: makes the next MicRunGuarded fault inside the guard
#endif
// What the guards catch: any fault (an access violation, say), but not a stack overflow, which would leave the thread's guard
// page gone (the next one would end the audio engine without a word): it goes on as if there were no guard. A fault caught here
// may follow memory the mic part already damaged; the mic part stops for good (until the settings change) for that reason.
inline int MicFilter(unsigned long code) { return code == EXCEPTION_STACK_OVERFLOW ? EXCEPTION_CONTINUE_SEARCH : EXCEPTION_EXECUTE_HANDLER; }

// MicRun inside a structured exception guard: a fault is caught and reported as a failure, never thrown into the audio engine.
// No C++ object with a destructor lives in this function.
inline bool MicRunGuarded(MicState& m, const MicSettings& s, float* x, int frames, int channels)
{
    __try
    {
#ifdef KOS_MIC_TEST
        if (g_micFault) { g_micFault = 0; *static_cast<volatile int*>(nullptr) = 1; }
#endif
        return MicRun(m, s, x, frames, channels);
    }
    __except (MicFilter(GetExceptionCode())) { return false; }
}

// MicInit inside the same guard (the audio thread runs it after a settings change). False: it faulted.
inline bool MicInitGuarded(MicState& m, void* rnState, float* out, int outCapacity, const MicSettings& s, double rate)
{
    __try
    {
        MicInit(m, rnState, out, outCapacity, s, rate);
        return true;
    }
    __except (MicFilter(GetExceptionCode())) { return false; }
}

// The DLL's step for one buffer: the mic part, unless it failed before. On a failure the buffer goes back as it came (copy holds
// it) and `failed` stays set, so the sound passes untouched until the settings change.
inline void MicBuffer(MicState& m, const MicSettings& s, float* x, float* copy, int frames, int channels, bool& failed)
{
    if (failed || !s.Active()) return;
    size_t bytes = sizeof(float) * static_cast<size_t>(frames) * channels;
    std::memcpy(copy, x, bytes);
    if (!MicRunGuarded(m, s, x, frames, channels))
    {
        std::memcpy(x, copy, bytes);
        failed = true;
    }
}
#endif
}
