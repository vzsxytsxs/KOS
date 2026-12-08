// KOS Equalizer's volume leveler: an automatic gain control after the equalizer. A short-term loudness detector (mean square of
// the frame, all channels linked, 400 ms) sets a gain toward the target level, smoothed (down in 0.3 s, up in 3 s), between
// -12 and +12 dB. Quiet input below -60 dB RMS is never raised (the boost allowed grows only with the level above that), so
// silence and noise floors stay where they are. A peak limiter (instant attack, 100 ms release) keeps every sample at or below
// the ceiling (-1 dBFS). Header only: the APO and its test/benchmark (LevelerTest.cpp) build the same code.
//
// The parameters are designed off the audio thread; Level() runs on it: no allocation, no locks, a few operations per frame.
#pragma once
#include <cmath>

namespace kos
{
constexpr double LevelerMinTarget = -40, LevelerMaxTarget = -6; // dB RMS the settings file accepts; KosToolbox.Core.Audio.EqSettingsFile too
constexpr double LevelerMaxBoostDb = 12, LevelerMaxCutDb = 12, LevelerGateDb = -60, LevelerCeilingDb = -1;

struct LevelerParams
{
    bool on = false;
    double targetDb = 0;
    double target2 = 0;            // target RMS, squared
    double gate2 = 0;              // the gate's RMS, squared
    double maxGain2 = 0, minGain = 0, maxGain = 0;
    double detect = 0, down = 0, up = 0, release = 0; // one-pole coefficients per frame
    double ceiling = 0;
};

struct LevelerState
{
    double power = 0;  // smoothed mean square
    double gain = 1;   // the leveler's gain, linear
    double limit = 1;  // the limiter's gain, linear
};

inline double Coefficient(double seconds, double rate) { return 1 - std::exp(-1 / (seconds * rate)); }

inline LevelerParams LevelerDesign(double targetDb, double rate)
{
    LevelerParams p;
    p.on = true;
    p.targetDb = targetDb;
    p.target2 = std::pow(10.0, targetDb / 10);
    p.gate2 = std::pow(10.0, LevelerGateDb / 10);
    p.maxGain = std::pow(10.0, LevelerMaxBoostDb / 20);
    p.maxGain2 = p.maxGain * p.maxGain;
    p.minGain = std::pow(10.0, -LevelerMaxCutDb / 20);
    p.detect = Coefficient(0.4, rate);
    p.down = Coefficient(0.3, rate);
    p.up = Coefficient(3.0, rate);
    p.release = Coefficient(0.1, rate);
    p.ceiling = std::pow(10.0, LevelerCeilingDb / 20);
    return p;
}

// In place over interleaved float frames.
inline void Level(const LevelerParams& p, LevelerState& s, float* x, unsigned frames, unsigned channels)
{
    const double perChannel = 1.0 / channels;
    double power = s.power, gain = s.gain, limit = s.limit;
    for (unsigned i = 0; i < frames; i++)
    {
        float* frame = x + static_cast<size_t>(i) * channels;
        double sum = 0;
        for (unsigned c = 0; c < channels; c++) sum += static_cast<double>(frame[c]) * frame[c];
        power += p.detect * (sum * perChannel - power);
        // The gain that brings the level to the target, squared; the boost is capped at +12 dB and at the level above the gate
        // (below the gate: no boost at all).
        double want2 = p.target2 / (power + 1e-30);
        double room2 = power > p.gate2 ? power / p.gate2 : 1;
        if (want2 > room2) want2 = room2;
        if (want2 > p.maxGain2) want2 = p.maxGain2;
        double want = std::sqrt(want2);
        if (want < p.minGain) want = p.minGain;
        gain += (want < gain ? p.down : p.up) * (want - gain);
        double peak = 0;
        for (unsigned c = 0; c < channels; c++)
        {
            double v = std::fabs(frame[c] * gain);
            if (v > peak) peak = v;
        }
        limit += p.release * (1 - limit);
        if (peak * limit > p.ceiling) limit = p.ceiling / peak;
        const double g = gain * limit;
        for (unsigned c = 0; c < channels; c++) frame[c] = static_cast<float>(frame[c] * g);
    }
    s.power = power;
    s.gain = gain;
    s.limit = limit;
}
}
