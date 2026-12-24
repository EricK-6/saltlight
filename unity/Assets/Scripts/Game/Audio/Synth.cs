using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Saltlight
{
    public enum Wave { Sine, Triangle, Saw, Noise, Bell }
    public enum Pass { None, Low, High, Band }

    /// <summary>One synthesised voice: an oscillator or noise, through a filter, under an envelope. Times in seconds.</summary>
    public struct Voice
    {
        public Wave wave;
        public float start, from, to, glide; // pitch slides exponentially from -> to over glide seconds
        public float peak, attack, hold, release;
        public bool linear; // linear envelope (pads) rather than exponential
        public Pass pass;
        public float cutFrom, cutTo, cutGlide, q;
        public float tremolo; // Hz, half depth
        public float echo; // how much is fed to the echo line

        public readonly float Length => attack + hold + release;

        public static Voice Tone(float start, Wave wave, float from, float to, float seconds, float peak, float attack = 0.005f) =>
            new() { wave = wave, start = start, from = from, to = to, glide = seconds, peak = peak, attack = attack, release = seconds };

        public static Voice Shot(float start, float seconds, Pass pass, float cutFrom, float cutTo, float q, float peak, float attack = 0.005f) =>
            new() { wave = Wave.Noise, start = start, from = 1f, to = 1f, glide = 1f, pass = pass, cutFrom = cutFrom, cutTo = cutTo > 0f ? cutTo : cutFrom, cutGlide = seconds, q = q, peak = peak, attack = attack, release = seconds };

        public static Voice Bell(float start, float pitch, float peak) =>
            new() { wave = Wave.Bell, start = start, from = pitch, to = pitch, glide = 1f, peak = peak, attack = 0.005f, release = 2.595f };
    }

    /// <summary>A second-order filter with WebAudio's coefficients, so cutoffs and Q mean the same thing.</summary>
    struct Biquad
    {
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;

        public void Tune(Pass pass, float freq, float q, float rate)
        {
            float w = 2f * math.PI * math.clamp(freq, 10f, rate * 0.49f) / rate, cos = math.cos(w);
            float alpha = math.sin(w) / (2f * (pass == Pass.Band ? q : math.pow(10f, q / 20f))); // Q is in dB except for band-pass
            float inv = 1f / (1f + alpha);
            (b0, b1) = pass switch { Pass.Low => ((1f - cos) * 0.5f, 1f - cos), Pass.High => ((1f + cos) * 0.5f, -1f - cos), _ => (alpha, 0f) };
            b2 = pass == Pass.Band ? -alpha : b0;
            (b0, b1, b2, a1, a2) = (b0 * inv, b1 * inv, b2 * inv, -2f * cos * inv, (1f - alpha) * inv);
        }

        public float Run(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            (x2, x1, y2, y1) = (x1, x, y1, y);
            return y;
        }
    }

    [BurstCompile]
    struct VoiceJob : IJob
    {
        const int ControlRate = 32; // samples between filter updates
        const float Silence = 0.0001f;

        public Voice voice;
        public NativeArray<float> dry, echo;
        public float rate;
        public uint seed;

        public void Execute()
        {
            var random = new Unity.Mathematics.Random(seed);
            Play(voice, ref random);
        }

        void Play(in Voice v, ref Unity.Mathematics.Random random)
        {
            int first = (int)(v.start * rate), n = math.min((int)(v.Length * rate), dry.Length - first);
            float phase = 0f, mod = 0f, step = v.from / rate, slide = math.pow(v.to / v.from, 1f / (v.glide * rate));
            int slideEnd = (int)(v.glide * rate);
            var filter = new Biquad();
            for (int i = 0; i < n; i++)
            {
                float t = i / rate;
                if (v.pass != Pass.None && i % ControlRate == 0)
                    filter.Tune(v.pass, v.cutFrom * math.pow(v.cutTo / v.cutFrom, v.cutGlide > 0f ? math.min(1f, t / v.cutGlide) : 0f), v.q, rate);
                float s = Sample(v, phase, step, t, ref mod, ref random);
                phase = math.frac(phase + step);
                if (i < slideEnd) step *= slide;
                if (v.pass != Pass.None) s = filter.Run(s);
                if (v.tremolo > 0f) s *= 1f + 0.5f * math.sin(2f * math.PI * v.tremolo * t);
                s *= Envelope(v, t);
                dry[first + i] += s;
                if (v.echo > 0f) echo[first + i] += s * v.echo;
            }
        }

        float Sample(in Voice v, float phase, float step, float t, ref float mod, ref Unity.Mathematics.Random random)
        {
            switch (v.wave)
            {
                case Wave.Sine: return math.sin(2f * math.PI * phase);
                case Wave.Triangle: return 1f - 4f * math.abs(math.frac(phase + 0.25f) - 0.5f);
                case Wave.Saw: return 2f * phase - 1f - Smooth(phase, step);
                case Wave.Noise: return random.NextFloat(-1f, 1f);
                default:
                    // a bell: the modulator's reach dies away over 2.2 s, leaving a pure tone
                    float reach = v.from * 2.2f * math.pow(1f / (v.from * 2.2f), math.min(1f, t / 2.2f));
                    mod += reach / rate * math.sin(2f * math.PI * math.frac(v.from * 3.5f * t));
                    return math.sin(2f * math.PI * math.frac(phase + mod));
            }
        }

        /// <summary>PolyBLEP: rounds the saw's jump so it does not alias.</summary>
        static float Smooth(float phase, float step)
        {
            if (phase < step)
            {
                float x = phase / step;
                return x + x - x * x - 1f;
            }
            if (phase > 1f - step)
            {
                float x = (phase - 1f) / step;
                return x * x + x + x + 1f;
            }
            return 0f;
        }

        static float Envelope(in Voice v, float t)
        {
            float k = t < v.attack ? t / v.attack : t < v.attack + v.hold ? 1f : 1f - (t - v.attack - v.hold) / v.release;
            return v.linear ? v.peak * k : Silence * math.pow(v.peak / Silence, k);
        }
    }

    /// <summary>A 430 ms echo that darkens as it repeats.</summary>
    [BurstCompile]
    struct EchoJob : IJob
    {
        public NativeArray<float> dry, echo;
        public float rate;

        public void Execute()
        {
            int delay = (int)(0.43f * rate);
            var tone = new Biquad();
            tone.Tune(Pass.Low, 2400f, 0.7f, rate);
            for (int i = delay; i < echo.Length; i++)
            {
                float late = echo[i - delay];
                dry[i] += late;
                echo[i] += tone.Run(late) * 0.38f;
            }
        }
    }

    /// <summary>One of the eight parallel combs of the stone-hall reverb.</summary>
    [BurstCompile]
    struct CombJob : IJob
    {
        const float DecaySeconds = 4.2f;
        [ReadOnly] public NativeArray<float> dry;
        public NativeArray<float> wet;
        public int samples; // at 44.1 kHz
        public float rate;

        public static int Length(int i) => i switch { 0 => 1116, 1 => 1188, 2 => 1277, 3 => 1356, 4 => 1422, 5 => 1491, 6 => 1557, _ => 1617 };

        public void Execute()
        {
            int n = (int)(samples * rate / 44100f);
            float feedback = math.pow(0.001f, n / (rate * DecaySeconds)), store = 0f;
            var line = new NativeArray<float>(n, Allocator.Temp);
            for (int i = 0, at = 0; i < wet.Length; i++)
            {
                float o = line[at];
                store = o * 0.92f + store * 0.08f;
                line[at] = dry[i] + store * feedback;
                wet[i] += o;
                if (++at == n) at = 0;
            }
            line.Dispose();
        }
    }

    /// <summary>Four all-passes that smear the combs into a hall.</summary>
    [BurstCompile]
    struct SmearJob : IJob
    {
        public NativeArray<float> wet;
        public int spread;
        public float rate;

        public void Execute()
        {
            for (int a = 0; a < 4; a++) AllPass((a switch { 0 => 556, 1 => 441, 2 => 341, _ => 225 }) + spread);
        }

        void AllPass(int samples)
        {
            int n = (int)(samples * rate / 44100f);
            var line = new NativeArray<float>(n, Allocator.Temp);
            for (int i = 0, at = 0; i < wet.Length; i++)
            {
                float o = line[at];
                line[at] = wet[i] + o * 0.5f;
                wet[i] = o - wet[i];
                if (++at == n) at = 0;
            }
            line.Dispose();
        }
    }

    /// <summary>Dry and wet to interleaved stereo, turned down if it is too loud to play cleanly, as the original's compressor did.</summary>
    [BurstCompile]
    struct MixJob : IJob
    {
        const float Loudest = 0.98f;
        // matches the loudness of the original's 3.6 s noise impulse; checked by SynthTests
        const float WetGain = 0.01375f;
        [ReadOnly] public NativeArray<float> dry, left, right;
        public NativeArray<float> stereo;
        public float gain, send;

        public void Execute()
        {
            float wet = send * WetGain, peak = Loudest;
            for (int i = 0; i < dry.Length; i++)
            {
                stereo[i * 2] = (dry[i] + left[i] * wet) * gain;
                stereo[i * 2 + 1] = (dry[i] + right[i] * wet) * gain;
                peak = math.max(peak, math.max(math.abs(stereo[i * 2]), math.abs(stereo[i * 2 + 1])));
            }
            if (peak <= Loudest) return;
            for (int i = 0; i < stereo.Length; i++) stereo[i] *= Loudest / peak;
        }
    }

    /// <summary>
    /// A sound being rendered in small steps. With worker threads they all run in the background at once;
    /// a web player has none, so there each Advance does one step and no frame has to wait for a whole bar.
    /// </summary>
    public sealed class Rendering : IDisposable
    {
        const int RightSpread = 23; // the right ear's lines are a little longer
        static bool Threaded => JobsUtility.JobWorkerCount > 0;

        readonly Queue<Func<JobHandle, JobHandle>> steps = new();
        readonly NativeArray<float> dry, echo, left, right, stereo;
        JobHandle job;

        /// <param name="gain">Level of the bus the sound plays on.</param>
        /// <param name="send">How much of it goes to the reverb.</param>
        public Rendering(Voice[] score, float seconds, int rate, float gain, float send, uint seed)
        {
            int n = (int)(seconds * rate);
            NativeArray<float> Buffer(int length) => new(length, Allocator.Persistent);
            (dry, echo, left, right, stereo) = (Buffer(n), Buffer(n), Buffer(n), Buffer(n), Buffer(n * 2));
            foreach (var voice in score) Add(new VoiceJob { voice = voice, dry = dry, echo = echo, rate = rate, seed = seed++ | 1u });
            Add(new EchoJob { dry = dry, echo = echo, rate = rate });
            foreach (var (wet, spread) in new[] { (left, 0), (right, RightSpread) })
            {
                for (int c = 0; c < 8; c++) Add(new CombJob { dry = dry, wet = wet, samples = CombJob.Length(c) + spread, rate = rate });
                Add(new SmearJob { wet = wet, spread = spread, rate = rate });
            }
            Add(new MixJob { dry = dry, left = left, right = right, stereo = stereo, gain = gain, send = send });
            if (!Threaded) return;
            ScheduleRest();
            JobHandle.ScheduleBatchedJobs();
        }

        void Add<T>(T step) where T : struct, IJob => steps.Enqueue(after => step.Schedule(after));

        void ScheduleRest()
        {
            while (steps.Count > 0) job = steps.Dequeue()(job);
        }

        /// <summary>Call once a frame; true when the sound is ready.</summary>
        public bool Advance()
        {
            if (steps.Count > 0)
            {
                job = steps.Dequeue()(job);
                job.Complete();
            }
            return steps.Count == 0 && job.IsCompleted;
        }

        /// <summary>Finish whatever is left and hand over the interleaved stereo samples.</summary>
        public NativeArray<float> Samples()
        {
            ScheduleRest();
            job.Complete();
            return stereo;
        }

        public void Dispose()
        {
            job.Complete();
            foreach (var buffer in new[] { dry, echo, left, right, stereo }) buffer.Dispose();
        }
    }

    /// <summary>Seamless noise beds: rain, sea, wind and the sizzle of burning Gloam.</summary>
    [BurstCompile]
    struct BedJob : IJob
    {
        public NativeArray<float> loop; // the bed, plus a tail that is folded back into its start
        public int tail;
        public float rate, gain, swell, swellHz; // slow swell in loudness
        public Pass first, second;
        public float cutA, qA, cutB, sweep, sweepHz; // sweep moves cutA
        public uint seed;

        public void Execute()
        {
            var random = new Unity.Mathematics.Random(seed);
            Biquad a = default, b = default;
            if (second != Pass.None) b.Tune(second, cutB, 0.7f, rate);
            int body = loop.Length - tail;
            for (int i = 0; i < loop.Length; i++)
            {
                float t = i / rate;
                if (i % 64 == 0) a.Tune(first, cutA + sweep * math.sin(2f * math.PI * sweepHz * t), qA, rate);
                float s = a.Run(random.NextFloat(-1f, 1f));
                if (second != Pass.None) s = b.Run(s);
                loop[i] = s * (gain + swell * math.sin(2f * math.PI * swellHz * t));
            }
            for (int i = 0; i < tail; i++)
            {
                float k = i / (float)tail; // equal-power crossfade across the seam
                loop[i] = loop[i] * math.sqrt(k) + loop[body + i] * math.sqrt(1f - k);
            }
        }
    }
}
