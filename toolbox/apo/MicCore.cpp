// KosMicCore.dll: KOS Mic's processing (Mic.h, the code KosEqApo.dll runs) for the xUnit tests (KosToolbox.Core.Tests, MicCoreTests).
// Built by build.cmd with KOS_MIC_TEST, which adds only the fault the tests ask for. Never shipped.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <new>
#include <vector>
#include "Mic.h"

using namespace kos;

namespace
{
struct Instance
{
    MicState* state = static_cast<MicState*>(::operator new(sizeof(MicState)));
    void* rn = ::operator new(static_cast<size_t>(rnnoise_get_size()));
    Instance() { new (state) MicState(); }
    ~Instance() { ::operator delete(state); ::operator delete(rn); }
};

MicSettings Settings(double rate, double denoise, double gateThreshold, double attack, double hold, double release)
{
    MicSettings s;
    s.denoise = denoise;
    if (gateThreshold > -1000) s.gate = GateDesign::Make(gateThreshold, attack, hold, release, rate);
    return s;
}
}

extern "C" {

// Runs `frames` interleaved frames through the mic part as the DLL does, in buffers whose sizes cycle through blocks[0..blockCount).
// gateThreshold <= -1000: gate off. faultAt >= 0: that buffer faults inside the guard. levels (one per buffer, may be null): the
// gate's level after it. failedAt: the first buffer that failed, or -1. latency: the suppression's delay in seconds at the end.
// pads: how many buffers got silence in front; lastPad: the first frame of the last one (-1: none).
// Returns 0, or -1 when the suppression can't run at this rate.
__declspec(dllexport) int MicCoreRun(double rate, int channels, const float* in, float* out, int frames, const int* blocks, int blockCount,
    double denoise, double gateThreshold, double attack, double hold, double release, int faultAt, float* levels, int* failedAt, double* latency,
    int* pads, int* lastPad)
{
    Instance inst;
    MicSettings s = Settings(rate, denoise, gateThreshold, attack, hold, release);
    int longest = 0;
    for (int i = 0; i < blockCount; i++) if (blocks[i] > longest) longest = blocks[i];
    std::vector<float> outQueue(static_cast<size_t>(Denoiser::OutCapacity(longest, rate)));
    if (!MicInit(*inst.state, inst.rn, outQueue.data(), static_cast<int>(outQueue.size()), s, rate)) return -1;
    std::vector<float> copy;
    bool failed = false;
    *failedAt = -1;
    *pads = 0;
    *lastPad = -1;
    int done = 0, call = 0;
    while (done < frames)
    {
        int n = blocks[call % blockCount];
        if (n > frames - done) n = frames - done;
        float* x = out + static_cast<size_t>(done) * channels;
        std::memcpy(x, in + static_cast<size_t>(done) * channels, sizeof(float) * n * channels);
        copy.resize(static_cast<size_t>(n) * channels);
        if (call == faultAt) g_micFault = 1;
        bool before = failed;
        int padded = inst.state->denoiser.padded;
        MicBuffer(*inst.state, s, x, copy.data(), n, channels, failed);
        if (failed && !before) *failedAt = call;
        if (inst.state->denoiser.padded != padded) { ++*pads; *lastPad = done; }
        if (levels) levels[call] = inst.state->level;
        done += n;
        call++;
    }
    if (latency) *latency = inst.state->denoiseReady ? inst.state->denoiser.LatencySeconds() : 0;
    return 0;
}

// One resampler, in buffers of `block` input samples: returns the number of outputs written (at most maxOut). half: its taps per side.
__declspec(dllexport) int MicCoreResample(double from, double to, const float* in, int n, int block, float* out, int maxOut, int* half)
{
    auto r = static_cast<Resampler*>(::operator new(sizeof(Resampler)));
    new (r) Resampler();
    r->Init(from, to);
    *half = r->half;
    int made = 0;
    for (int done = 0; done < n; done += block)
        made += r->Process(in + done, done + block <= n ? block : n - done, out + made, maxOut - made);
    ::operator delete(r);
    return made;
}

__declspec(dllexport) int MicCoreRnnoiseSize() { return rnnoise_get_size(); }
}
