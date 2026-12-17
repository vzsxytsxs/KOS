using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Mic's processing (toolbox\apo\Mic.h, what KosEqApo.dll runs on a recording device) through toolbox\apo\bin\KosMicCore.dll,
/// built by toolbox\apo\build.cmd from the same header (CI builds it before the tests). A missing DLL fails: it is never skipped.
/// The signals are made here (a synthetic voice, tones, noise): no recording is stored in the repository.
/// </summary>
public class MicCoreTests
{
    readonly ITestOutputHelper _out;
    public MicCoreTests(ITestOutputHelper output) => _out = output;

    static readonly string Dll = FindDll();

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "toolbox", "apo", "Mic.h"))) return Path.Combine(dir.FullName, "toolbox", "apo", "bin", "KosMicCore.dll");
        throw new Xunit.Sdk.XunitException("toolbox\\apo was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static MicCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run toolbox\\apo\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosMicCore.dll";
    [DllImport(D)] static extern int MicCoreRun(double rate, int channels, float[] input, float[] output, int frames, int[] blocks, int blockCount,
        double denoise, double gateThreshold, double attack, double hold, double release, int faultAt, float[]? levels, out int failedAt, out double latency,
        out int pads, out int lastPad);
    [DllImport(D)] static extern int MicCoreResample(double from, double to, float[] input, int n, int block, float[] output, int maxOut, out int half);

    const double GateOff = -2000;

    sealed record Result(float[] Output, float[] Levels, int FailedAt, double Latency, int Pads, int LastPad);

    static Result Run(double rate, float[] input, int[] blocks, double denoise = 0, double gate = GateOff, double attack = 5, double hold = 200,
        double release = 150, int channels = 1, int faultAt = -1)
    {
        var output = new float[input.Length];
        var frames = input.Length / channels;
        var calls = 0;
        for (int done = 0; done < frames; calls++) done += blocks[calls % blocks.Length];
        var levels = new float[calls + 1];
        Assert.Equal(0, MicCoreRun(rate, channels, input, output, frames, blocks, blocks.Length, denoise, gate, attack, hold, release, faultAt, levels, out var failedAt, out var latency, out var pads, out var lastPad));
        return new Result(output, levels, failedAt, latency, pads, lastPad);
    }

    // ---------- signals ----------

    /// <summary>A voice-like sound: harmonics of a gliding 110-220 Hz pitch with formant bumps, in 250 ms syllables every 400 ms
    /// between <paramref name="from"/> and <paramref name="to"/> seconds; <paramref name="voiced"/> marks the loud middle of each.</summary>
    static float[] Voice(double rate, double seconds, double from, double to, out bool[] voiced, double level = 0.08)
    {
        var n = (int)(rate * seconds);
        var v = new float[n];
        voiced = new bool[n];
        double phase = 0;
        for (var i = 0; i < n; i++)
        {
            var t = i / rate;
            var cyc = t % 0.4;
            var on = cyc < 0.25 && t >= from && t < to;
            var env = on ? Math.Sin(Math.PI * cyc / 0.25) : 0;
            var f0 = 110 + 110 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * 0.7 * t));
            phase += 2 * Math.PI * f0 / rate;
            double s = 0;
            for (var k = 1; k * f0 < rate / 2 && k < 40; k++)
            {
                var f = k * f0;
                var formant = Math.Exp(-Math.Pow((f - 700) / 300, 2)) + 0.6 * Math.Exp(-Math.Pow((f - 1200) / 400, 2)) + 0.25 * Math.Exp(-Math.Pow((f - 2600) / 500, 2));
                s += (0.3 / k + formant) * Math.Sin(k * phase);
            }
            v[i] = (float)(env * s * level);
            voiced[i] = on && env > 0.5;
        }
        return v;
    }

    /// <summary>A fan: low-passed white noise (1.5 kHz) with a 120 Hz hum, about -30 dBFS.</summary>
    static float[] Fan(double rate, int n, int seed = 7)
    {
        var rng = new Random(seed);
        var x = new float[n];
        double lp = 0, a = Math.Exp(-2 * Math.PI * 1500 / rate);
        for (var i = 0; i < n; i++)
        {
            var g = Gauss(rng);
            lp = a * lp + (1 - a) * g;
            x[i] = (float)(lp * 0.09 + 0.004 * Gauss(rng) + 0.005 * Math.Sin(2 * Math.PI * 120 * i / rate));
        }
        return x;
    }

    static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    static float[] Add(float[] a, float[] b) => a.Select((v, i) => v + b[i]).ToArray();
    static float[] Sine(double rate, int n, double freq, double amp) => Enumerable.Range(0, n).Select(i => (float)(amp * Math.Sin(2 * Math.PI * freq * i / rate))).ToArray();

    static double Db(double power) => 10 * Math.Log10(power + 1e-30);

    static double Power(float[] x, int from, int to, int shift = 0)
    {
        double s = 0;
        var n = 0;
        for (var i = from; i < to && i + shift < x.Length; i++) { s += (double)x[i + shift] * x[i + shift]; n++; }
        return n == 0 ? 0 : s / n;
    }

    /// <summary>The lag (0 to max) where the output best matches the reference.</summary>
    static int Delay(float[] reference, float[] output, int from, int to, int max)
    {
        var best = 0;
        var bestC = double.MinValue;
        for (var lag = 0; lag <= max; lag++)
        {
            double c = 0;
            for (var i = from; i < to && i + lag < output.Length; i++) c += (double)reference[i] * output[i + lag];
            if (c > bestC) { bestC = c; best = lag; }
        }
        return best;
    }

    // ---------- noise suppression ----------

    [Fact]
    public void AtFortyEightKilohertzTheNoiseGoesAndTheVoiceStays_TwentyMillisecondsLate()
    {
        const double rate = 48000;
        var voice = Voice(rate, 10, 1, 6, out var voiced);
        var noise = Fan(rate, voice.Length);
        var r = Run(rate, Add(voice, noise), [480], denoise: 1);
        var clean = Run(rate, voice, [480], denoise: 1);

        var delay = Delay(voice, clean.Output, (int)(2 * rate), (int)(2.6 * rate), 2400);
        Assert.Equal(960, delay);                                   // RNNoise 0.2's own delay, nothing added in 10 ms buffers
        Assert.Equal(0.020, r.Latency, 6);                          // and what the DLL tells the audio engine

        var pause = Db(Power(r.Output, (int)(7 * rate), voice.Length - delay, delay)) - Db(Power(noise, (int)(7 * rate), voice.Length - delay));
        double vIn = 0, vOut = 0, nIn = 0;
        for (var i = (int)(2 * rate); i < (int)(6 * rate); i++)
            if (voiced[i]) { vIn += (double)voice[i] * voice[i]; vOut += (double)r.Output[i + delay] * r.Output[i + delay]; nIn += (double)noise[i] * noise[i]; }
        var voiceKept = Db(vOut) - Db(vIn);
        _out.WriteLine($"48 kHz: noise in a long pause {pause:+0.0;-0.0} dB, voice level {voiceKept:+0.0;-0.0} dB, input SNR {Db(vIn) - Db(nIn):0.0} dB, delay {delay} samples");
        Assert.True(pause < -30, $"the fan in a long pause: {pause:0.0} dB");
        Assert.InRange(voiceKept, -2, 1);
    }

    [Theory]
    [InlineData(44100, new[] { 441 })]
    [InlineData(44100, new[] { 441, 13, 1024, 200, 1, 777 })]
    [InlineData(16000, new[] { 160 })]
    [InlineData(16000, new[] { 160, 1, 1024, 97, 333 })]
    [InlineData(48000, new[] { 480, 7, 1024, 300 })]
    [InlineData(96000, new[] { 960, 64 })]
    public void AnyRateAndBufferSizeComesOutWhole_AtOneSteadyDelay_WithNoBreak(double rate, int[] blocks)
    {
        // Strength ~0: only the delayed original comes out, so what's tested is the framing and the resampling. Four tones that
        // never line up again must come out as the same sound, every sample there, exactly the reported delay late (a dropped or
        // doubled sample, or a drift would show). Buffers that don't line up with frames may need one gap of silence once, never more.
        var n = (int)(rate * 6);
        double[] freqs = [313, 997, 2711, 5003];
        double Ideal(double t) => freqs.Sum(f => 0.12 * Math.Sin(2 * Math.PI * f * t));
        var input = Enumerable.Range(0, n).Select(i => (float)Ideal(i / rate)).ToArray();
        var r = Run(rate, input, blocks, denoise: 1e-9);
        Assert.Equal(n, r.Output.Length);
        var regular = blocks.Length == 1 || blocks.All(b => b == blocks[0]);
        Assert.True(r.Pads <= (regular ? 2 : 5), $"{r.Pads} buffers got silence in front"); // the first ones while the queues fill, then at most one gap
        var from = Math.Max((int)(0.1 * rate), r.LastPad + (int)(0.05 * rate));
        if (regular) Assert.True(r.LastPad < 0.05 * rate, $"silence went in at {r.LastPad / rate:0.000} s: only the start may have it");
        Assert.True(n - from > rate, $"the last gap was at {r.LastPad / rate:0.000} s");
        double worst = 0;
        var at = 0;
        for (var i = from; i < n; i++)
        {
            var e = Math.Abs(r.Output[i] - Ideal(i / rate - r.Latency));
            if (e > worst) { worst = e; at = i; }
        }
        _out.WriteLine($"{rate} Hz, buffers {string.Join("/", blocks)}: reported delay {r.Latency * 1000:0.000} ms, {r.Pads} padded buffers (last at {r.LastPad / rate:0.000} s), worst error after {20 * Math.Log10(worst + 1e-12):0.0} dBFS at {at / rate:0.000} s");
        Assert.True(worst < 0.005, $"worst error {worst:0.0000} at {at / rate:0.000} s: a break, a drift or a wrong reported delay");
        Assert.InRange(r.Latency, 0.020, regular ? 0.0225 : 0.042);
    }

    [Theory]
    [InlineData(44100, 441)]
    [InlineData(16000, 160)]
    public void AtFortyFourAndSixteenKilohertzTheNoiseGoesToo(double rate, int block)
    {
        var voice = Voice(rate, 10, 1, 6, out var voiced);
        var noise = Fan(rate, voice.Length);
        var r = Run(rate, Add(voice, noise), [block], denoise: 1);
        var clean = Run(rate, voice, [block], denoise: 1);
        var delay = Delay(voice, clean.Output, (int)(2 * rate), (int)(2.6 * rate), (int)(0.05 * rate));
        var pause = Db(Power(r.Output, (int)(7 * rate), voice.Length - delay, delay)) - Db(Power(noise, (int)(7 * rate), voice.Length - delay));
        double vIn = 0, vOut = 0;
        for (var i = (int)(2 * rate); i < (int)(6 * rate); i++)
            if (voiced[i]) { vIn += (double)voice[i] * voice[i]; vOut += (double)r.Output[i + delay] * r.Output[i + delay]; }
        _out.WriteLine($"{rate} Hz: noise in a long pause {pause:+0.0;-0.0} dB, voice level {Db(vOut) - Db(vIn):+0.0;-0.0} dB, delay {delay / rate * 1000:0.00} ms (reported {r.Latency * 1000:0.00} ms)");
        Assert.True(pause < -30, $"the fan in a long pause: {pause:0.0} dB");
        Assert.InRange(Db(vOut) - Db(vIn), -2, 1);
        Assert.InRange(delay / rate, 0.020, 0.0225);
        Assert.Equal(delay / rate, r.Latency, 3);
    }

    [Fact]
    public void TheStrengthLimitsHowMuchNoiseIsTaken()
    {
        const double rate = 48000;
        var noise = Fan(rate, (int)(rate * 6));
        double Left(double strength)
        {
            var r = Run(rate, noise, [480], denoise: strength);
            return Db(Power(r.Output, (int)(3 * rate), noise.Length - 960, 960)) - Db(Power(noise, (int)(3 * rate), noise.Length - 960));
        }
        var full = Left(1);
        var ninety = Left(0.9);
        var seventy = Left(0.7);
        _out.WriteLine($"noise left: 100 % {full:0.0} dB, 90 % {ninety:0.0} dB, 70 % {seventy:0.0} dB");
        Assert.True(full < -30);
        Assert.InRange(ninety, -21, -18.5);   // 10 % of the original: -20 dB at most
        Assert.InRange(seventy, -11, -9.5);  // 30 %: -10.5 dB
    }

    [Fact]
    public void AStereoMicrophoneIsSuppressedOnceAndBothChannelsCarryTheResult()
    {
        const double rate = 48000;
        var voice = Voice(rate, 4, 1, 3, out _);
        var noise = Fan(rate, voice.Length);
        var mono = Add(voice, noise);
        var stereo = new float[mono.Length * 2];
        for (var i = 0; i < mono.Length; i++) { stereo[2 * i] = mono[i]; stereo[2 * i + 1] = mono[i]; }
        var r = Run(rate, stereo, [480], denoise: 1, channels: 2);
        var m = Run(rate, mono, [480], denoise: 1);
        for (var i = 0; i < mono.Length; i++)
        {
            Assert.Equal(r.Output[2 * i], r.Output[2 * i + 1]);
            Assert.Equal(m.Output[i], r.Output[2 * i], 5);
        }
    }

    [Theory]
    [InlineData(6000)]
    [InlineData(192000)]
    public void ARateOutsideEightToNinetySixKilohertzIsNotSuppressed(double rate)
    {
        var output = new float[100];
        Assert.Equal(-1, MicCoreRun(rate, 1, new float[100], output, 100, [100], 1, 1, GateOff, 5, 200, 150, -1, null, out _, out _, out _, out _));
        // the gate alone still runs there
        Assert.Equal(0, MicCoreRun(rate, 1, new float[100], output, 100, [100], 1, 0, -40, 5, 200, 150, -1, null, out _, out _, out _, out _));
    }

    // ---------- resampler ----------

    [Theory]
    [InlineData(44100, 48000)]
    [InlineData(48000, 44100)]
    [InlineData(16000, 48000)]
    [InlineData(48000, 16000)]
    [InlineData(96000, 48000)]
    public void TheResamplerKeepsAToneAndTheSameOutputWhateverTheBufferSize(double from, double to)
    {
        var n = (int)(from * 2);
        var tone = Sine(from, n, 997, 0.5);
        var whole = new float[(int)(n * to / from) + 16];
        var made = MicCoreResample(from, to, tone, n, n, whole, whole.Length, out var half);
        var bits = new float[whole.Length];
        var madeBits = MicCoreResample(from, to, tone, n, 37, bits, bits.Length, out _);
        Assert.Equal(made, madeBits);
        Assert.Equal(whole.Take(made), bits.Take(made));
        Assert.InRange(made, (int)(n * to / from) - half * to / from - 2, (int)(n * to / from) + 2);
        // each output sits exactly on its input time (the lag is only in when it comes out): compare with the ideal tone
        double worst = 0;
        for (var j = (int)(0.2 * to); j < made - (int)(0.2 * to); j++)
        {
            var t = j / to;
            worst = Math.Max(worst, Math.Abs(whole[j] - 0.5 * Math.Sin(2 * Math.PI * 997 * t)));
        }
        _out.WriteLine($"{from} -> {to}: {half} taps per side, worst error {20 * Math.Log10(worst):0.0} dBFS");
        Assert.True(worst < 0.002, $"worst error {worst}");
    }

    // ---------- gate ----------

    [Fact]
    public void TheGateOpensAndClosesAtTheRightTimes()
    {
        // -70 dB noise, a -20 dB tone from 0.5 s to 1.0 s, then the noise again; threshold -40 dB, attack 5 ms, hold 200 ms, release 150 ms.
        const double rate = 48000;
        var n = (int)(rate * 2);
        var rng = new Random(3);
        var x = new float[n];
        for (var i = 0; i < n; i++)
            x[i] = (float)(0.0003 * Gauss(rng) + (i >= rate * 0.5 && i < rate * 1.0 ? 0.1 * Math.Sin(2 * Math.PI * 440 * i / rate) : 0));
        var r = Run(rate, x, [480], gate: -40, attack: 5, hold: 200, release: 150);
        double Gain(double t) // output over input level in a 4 ms window around t
        {
            int a = (int)(t * rate) - 96, b = (int)(t * rate) + 96;
            return Math.Sqrt(Power(r.Output, a, b) / Math.Max(Power(x, a, b), 1e-30));
        }
        _out.WriteLine($"gain at 0.4 s {Gain(0.4):0.000}, 0.503 {Gain(0.503):0.000}, 0.51 {Gain(0.51):0.000}, 1.15 {Gain(1.15):0.000}, 1.30 {Gain(1.30):0.000}, 1.40 {Gain(1.40):0.000}, 1.6 {Gain(1.6):0.000}");
        Assert.True(Gain(0.4) < 0.001, "closed before the tone");
        Assert.True(Gain(0.51) > 0.95, "open 10 ms after the tone starts (attack 5 ms)");
        Assert.True(Gain(0.502) < 0.8, "not open at once: the attack ramps");
        // the detector falls 20 dB in about 23 ms, then 200 ms hold: still fully open at 1.0 + 0.2 s
        Assert.True(Gain(1.15) > 0.99, "held open after the tone");
        Assert.True(Gain(1.30) < 0.9 && Gain(1.30) > 0.1, "closing during the release");
        Assert.True(Gain(1.6) < 0.001, "closed after hold and release");
        // the level the meter shows: above the threshold during the tone, below it before and after
        var perBuffer = 480 / rate;
        Assert.True(20 * Math.Log10(r.Levels[(int)(0.8 / perBuffer)]) > -40);
        Assert.True(20 * Math.Log10(r.Levels[(int)(0.3 / perBuffer)] + 1e-12) < -60);
        Assert.True(20 * Math.Log10(r.Levels[(int)(1.8 / perBuffer)] + 1e-12) < -60);
    }

    [Fact]
    public void TheGateOpensAtItsThresholdAndNotBelow()
    {
        // Threshold -40 dB: a tone peaking at -43 dB (0 to 0.5 s) stays shut out, one peaking at -37 dB (1.0 to 1.5 s) opens it.
        const double rate = 48000;
        var n = (int)(rate * 1.6);
        var x = new float[n];
        for (var i = 0; i < n; i++)
        {
            var peak = i < rate * 0.5 ? Math.Pow(10, -43 / 20.0) : i >= rate * 1.0 && i < rate * 1.5 ? Math.Pow(10, -37 / 20.0) : 0;
            x[i] = (float)(peak * Math.Sin(2 * Math.PI * 440 * i / rate));
        }
        var r = Run(rate, x, [480], gate: -40, attack: 5, hold: 200, release: 150);
        double Gain(double t) => Math.Sqrt(Power(r.Output, (int)(t * rate) - 96, (int)(t * rate) + 96) / Power(x, (int)(t * rate) - 96, (int)(t * rate) + 96));
        _out.WriteLine($"gain at 0.3 s (-43 dB) {Gain(0.3):0.000}, at 1.3 s (-37 dB) {Gain(1.3):0.000}");
        Assert.True(Gain(0.3) < 0.001, "3 dB under the threshold: shut");
        Assert.True(Gain(1.3) > 0.99, "3 dB over the threshold: open");
    }

    // ---------- failures pass the sound ----------

    [Fact]
    public void AFaultInsideTheMicPartPassesTheSoundAsItCameFromThatBufferOn()
    {
        const double rate = 48000;
        var voice = Add(Voice(rate, 2, 0.2, 2, out _), Fan(rate, (int)(rate * 2)));
        var r = Run(rate, voice, [480], denoise: 1, gate: -50, faultAt: 20);
        Assert.Equal(20, r.FailedAt);
        for (var i = 20 * 480; i < voice.Length; i++) Assert.Equal(voice[i], r.Output[i]);
        Assert.NotEqual(voice.Take(20 * 480), r.Output.Take(20 * 480)); // before it, the mic part ran
    }

    [Fact]
    public void ABufferThatComesOutNotFiniteGoesOutAsItCameAndTheMicPartStaysOff()
    {
        const double rate = 48000;
        var x = Fan(rate, (int)(rate));
        x[15 * 480 + 7] = float.NaN;
        var r = Run(rate, x, [480], denoise: 1);
        // RNNoise may hand the bad frame's output one buffer later: the buffer where it shows, and every one after, goes out as it came.
        Assert.InRange(r.FailedAt, 15, 16);
        for (var i = r.FailedAt * 480; i < x.Length; i++) Assert.Equal(x[i], r.Output[i]); // NaN equals NaN here (float.Equals)
    }
}
