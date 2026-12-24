using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Saltlight
{
    public enum Cue { Kill, FlareLaunch, FlareBurst, Horn, Bell, Dawn, Wreck, Thunder, Hit, Latch, Overheat, Roar, Click, Buy, Lose }

    /// <summary>Every sound is synthesised: the storm bed, a generative score and all the effects.</summary>
    public sealed class Sound : IDisposable
    {
        const int EffectRate = 32000, MusicRate = 24000;
        const float Bar = 8f, BarTail = 7f, SfxBus = 0.9f, SfxSend = 0.2f, MusicBus = 0.55f, AmbienceBus = 0.9f;
        /// <summary>A strike's peak runs from 0.75 to this. A source's volume stops at 1, so the clip carries the rest.</summary>
        public const float LoudestThunder = 1.25f;
        /// <summary>The original's master compressor also lifts quiet sound; this matches its measured output.</summary>
        const float Makeup = 1.1f;

        readonly struct Chord
        {
            public readonly float Root;
            public readonly float[] Notes;
            public Chord(float root, params float[] notes) => (Root, Notes) = (root, notes);
        }

        static readonly Chord[] Night = { new(73.42f, 146.83f, 220f, 349.23f), new(58.27f, 116.54f, 174.61f, 293.66f), new(87.31f, 174.61f, 220f, 261.63f), new(65.41f, 130.81f, 196f, 329.63f) }; // Dm Bb F C
        static readonly Chord[] Dawn = { new(87.31f, 174.61f, 220f, 261.63f, 392f), new(65.41f, 130.81f, 196f, 329.63f, 392f), new(58.27f, 116.54f, 174.61f, 293.66f, 440f), new(87.31f, 174.61f, 261.63f, 349.23f, 440f) }; // Fadd9 C Bbmaj7 F
        static readonly float[] ScaleNight = { 293.66f, 349.23f, 392f, 440f, 523.25f, 587.33f }, ScaleDawn = { 349.23f, 392f, 440f, 523.25f, 587.33f, 698.46f };

        readonly GameObject host;
        readonly Dictionary<Cue, AudioClip> cues = new();
        readonly List<Object> owned = new();
        readonly AudioSource[] voices, bars;
        readonly AudioSource ui, rain, sea, wind, hum, sizzle;
        int nextVoice, nextBar, chord;
        double barAt = -1, pausedAt;
        Rendering pending;
        float storm = 1f, musicFade;
        bool started, dawn;

        public float Volume = 0.8f, Intensity = 0.3f, Danger;
        public bool Muted { get; private set; }

        public Sound(Transform parent)
        {
            host = new GameObject("Sound");
            host.transform.SetParent(parent, false);
            voices = Enumerable.Range(0, 16).Select(_ => AddSource()).ToArray();
            bars = Enumerable.Range(0, 3).Select(_ => AddSource()).ToArray();
            ui = AddSource();
            ui.ignoreListenerPause = true;
            BakeCues();
            rain = AddBed("Rain", 6f, 1f, Pass.High, 1100f, second: Pass.Low, cutB: 8000f);
            sea = AddBed("Sea", 1f / 0.085f, 0.3f, Pass.Low, 420f, swell: 0.18f, swellHz: 0.085f);
            wind = AddBed("Wind", 20f, 1f, Pass.Band, 520f, q: 5f, sweep: 300f, sweepHz: 0.05f);
            sizzle = AddBed("Sizzle", 4f, 1f, Pass.Band, 4800f, q: 1.2f);
            hum = AddHum();
        }

        // ---- set-up ---------------------------------------------------------------

        AudioSource AddSource()
        {
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            return s;
        }

        internal static Dictionary<Cue, (Voice[] voices, float seconds)> Score()
        {
            Voice Filtered(float hz, float to, float cut, float q, float peak, float attack, float hold, float release, float tremolo = 0f) =>
                new() { wave = Wave.Saw, from = hz, to = to, glide = attack + hold + release, pass = Pass.Low, cutFrom = cut, cutTo = cut, q = q, peak = peak, attack = attack, hold = hold, release = release, tremolo = tremolo };
            Voice Shot(float at, float s, Pass p, float a, float b, float q, float peak, float attack = 0.005f) => Voice.Shot(at, s, p, a, b, q, peak, attack);
            Voice Sine(float at, float a, float b, float s, float peak, float attack = 0.005f) => Voice.Tone(at, Wave.Sine, a, b, s, peak, attack);
            var crackle = Enumerable.Range(0, 14).Select(i => Shot((i * 0.618f % 1f) * 1.4f, 0.03f, Pass.High, 3200f, 0f, 0.7f, 0.1f));

            return new()
            {
                [Cue.Kill] = (new[] { Shot(0f, 0.6f, Pass.Band, 2600f, 240f, 1.1f, 0.2f), Sine(0f, 150f, 38f, 0.4f, 0.16f) }, 3f),
                [Cue.FlareLaunch] = (new[] { Shot(0f, 0.7f, Pass.Band, 500f, 3400f, 2f, 0.18f, 0.06f), Sine(0f, 320f, 1150f, 0.6f, 0.035f, 0.05f) }, 3f),
                [Cue.FlareBurst] = (crackle.Prepend(Shot(0f, 1.3f, Pass.Low, 2800f, 260f, 0.7f, 0.34f)).ToArray(), 4f),
                [Cue.Horn] = (new[] { 73.42f, 110f, 110.6f }.Select(hz => Filtered(hz, hz, 520f, 2f, 0.3f, 0.28f, 1.42f, 1f)).Append(Sine(0f, 55f, 55f, 2.4f, 0.25f, 0.3f)).ToArray(), 6f),
                [Cue.Bell] = (new[] { Voice.Bell(0f, 1046.5f, 0.1f), Voice.Bell(0.3f, 1318.5f, 0.08f) }, 5f),
                [Cue.Dawn] = (new[] { 698.46f, 880f, 1046.5f, 1396.9f }.Select((f, i) => Voice.Bell(i * 0.36f, f, 0.07f)).ToArray(), 6f),
                [Cue.Wreck] = (new[] { Shot(0f, 0.8f, Pass.Low, 1000f, 110f, 1f, 0.42f), Voice.Tone(0.05f, Wave.Saw, 170f, 52f, 1f, 0.05f, 0.02f) }, 4f),
                [Cue.Thunder] = (new[] { Shot(0f, 0.3f, Pass.Low, 3800f, 700f, 0.5f, 0.3f * LoudestThunder), Shot(0.04f, 4.8f, Pass.Low, 750f, 55f, 0.6f, 0.5f * LoudestThunder, 0.3f) }, 7f),
                [Cue.Hit] = (new[] { Sine(0f, 95f, 28f, 0.7f, 0.42f), Shot(0f, 0.3f, Pass.High, 5200f, 0f, 0.6f, 0.14f) }, 3f),
                [Cue.Latch] = (new[] { Sine(0f, 240f, 168f, 0.6f, 0.05f, 0.05f), Sine(0f, 247f, 173f, 0.6f, 0.05f, 0.05f) }, 3f),
                [Cue.Overheat] = (new[] { Shot(0f, 1.6f, Pass.High, 2400f, 6500f, 0.5f, 0.16f, 0.02f) }, 4f),
                [Cue.Roar] = (new[] { 46f, 47.3f, 69f }.Select(hz => Filtered(hz, hz * 0.8f, 380f, 3f, 0.38f, 0.4f, 0f, 2.6f, 17f)).Append(Shot(0f, 2.6f, Pass.Low, 520f, 120f, 0.8f, 0.25f, 0.3f)).ToArray(), 6f),
                [Cue.Click] = (new[] { Sine(0f, 1400f, 900f, 0.06f, 0.04f) }, 1.5f),
                [Cue.Buy] = (new[] { Sine(0f, 880f, 880f, 0.3f, 0.07f), Sine(0.09f, 1320f, 1320f, 0.4f, 0.06f) }, 2.5f),
                [Cue.Lose] = (new[] { 220f, 174.61f, 146.83f, 110f }.Select((f, i) => Voice.Tone(i * 0.5f, Wave.Triangle, f, f * 0.98f, 1.6f, 0.07f, 0.05f)).ToArray(), 6f),
            };
        }

        internal static Rendering RenderCue(Voice[] score, float seconds, uint seed) => new(score, seconds, EffectRate, SfxBus * Makeup, SfxSend, seed);

        void BakeCues()
        {
            var baking = Score().Select(c => (c.Key, sound: RenderCue(c.Value.voices, c.Value.seconds, (uint)c.Key + 1u))).ToArray(); // all at once, across the cores
            foreach (var (cue, sound) in baking)
            {
                cues[cue] = ToClip(cue.ToString(), sound.Samples(), 2, EffectRate);
                owned.Add(cues[cue]);
                sound.Dispose();
            }
        }

        static AudioClip ToClip(string name, NativeArray<float> samples, int channels, int rate)
        {
            var clip = AudioClip.Create(name, samples.Length / channels, channels, rate, false);
            clip.SetData(samples.ToArray(), 0);
            return clip;
        }

        AudioSource AddBed(string name, float seconds, float gain, Pass first, float cutA, float q = 0.7f, Pass second = Pass.None, float cutB = 0f, float swell = 0f, float swellHz = 0f, float sweep = 0f, float sweepHz = 0f)
        {
            int body = (int)(seconds * EffectRate), tail = EffectRate / 2;
            using var loop = new NativeArray<float>(body + tail, Allocator.TempJob);
            new BedJob { loop = loop, tail = tail, rate = EffectRate, gain = gain, swell = swell, swellHz = swellHz, first = first, second = second, cutA = cutA, qA = q, cutB = cutB, sweep = sweep, sweepHz = sweepHz, seed = (uint)name.Length * 7919u }.Run();
            return AddLoop(ToClip(name, loop.GetSubArray(0, body), 1, EffectRate));
        }

        AudioSource AddHum()
        {
            const int seconds = 5; // both partials complete whole cycles in five seconds
            var hz = new[] { 55f, 110.4f };
            using var loop = new NativeArray<float>(Enumerable.Range(0, seconds * EffectRate).Select(i =>
            {
                float t = i / (float)EffectRate;
                return Mathf.Sin(2f * Mathf.PI * (hz[0] * t % 1f)) + 1f - 4f * Mathf.Abs((hz[1] * t + 0.25f) % 1f - 0.5f);
            }).ToArray(), Allocator.Temp);
            return AddLoop(ToClip("Lamp hum", loop, 1, EffectRate));
        }

        AudioSource AddLoop(AudioClip clip)
        {
            owned.Add(clip);
            var s = AddSource();
            (s.clip, s.loop, s.volume) = (clip, true, 0f);
            return s;
        }

        // ---- control ---------------------------------------------------------------

        /// <summary>Start the storm and the score. Browsers only allow this after a click.</summary>
        public void Begin()
        {
            if (started) return;
            started = true;
            foreach (var s in new[] { rain, sea, wind, hum, sizzle }) s.Play();
        }

        public bool ToggleMute() => Muted = !Muted;
        public void SetMood(bool isDawn) => dawn = isDawn;
        public void SetStorm(float k) => storm = k;

        public void SetPaused(bool paused)
        {
            if (paused == AudioListener.pause) return;
            double now = AudioSettings.dspTime;
            if (paused) pausedAt = now;
            else barAt += now - pausedAt; // the audio clock stops on Mac; if a browser's runs on, the score must not skip ahead
            AudioListener.pause = paused;
        }


        public void Play(Cue cue, float volume = 1f, float pitch = 1f, float delay = 0f)
        {
            if (!started && cue != Cue.Click) return;
            var s = cue == Cue.Click ? ui : voices[nextVoice++ % voices.Length];
            (s.clip, s.volume, s.pitch) = (cues[cue], Mathf.Min(1f, volume), pitch);
            if (delay > 0f) s.PlayDelayed(delay);
            else s.Play();
        }

        /// <summary>Bigger creatures burn lower and louder.</summary>
        public void Kill(float size) => Play(Cue.Kill, 0.6f * Mathf.Min(1.6f, size), 1f / Mathf.Pow(size, 0.35f));

        public void Step(float dt, float beamPower, bool focus, float burning)
        {
            AudioListener.volume = Mathf.MoveTowards(AudioListener.volume, Muted ? 0f : Volume, dt * 6f);
            if (!started) return;
            static void Ease(AudioSource s, float target, float dt, float time) => s.volume += (target - s.volume) * (1f - Mathf.Exp(-dt / time));
            const float bed = AmbienceBus * Makeup;
            Ease(rain, 0.16f * storm * bed, dt, 1.5f);
            Ease(sea, bed * 0.62f, dt, 1.5f);
            Ease(wind, 0.07f * storm * bed, dt, 1.5f);
            Ease(hum, (0.02f + (focus ? 0.06f : 0f)) * beamPower * SfxBus * Makeup, dt, 0.12f);
            Ease(sizzle, Mathf.Min(0.11f, burning * 0.05f) * SfxBus * Makeup, dt, 0.05f);
            musicFade = Mathf.Min(1f, musicFade + dt / 4f);
            foreach (var b in bars) b.volume = musicFade;
            StepScore();
        }

        // ---- the score ----------------------------------------------------------------

        /// <summary>Write each bar shortly before it sounds, so it follows the night's intensity.</summary>
        void StepScore()
        {
            double now = AudioSettings.dspTime;
            if (barAt < now) barAt = now + 1.2; // the first bar, or the tab was asleep
            if (pending == null && barAt - now < 2.5) pending = new Rendering(WriteBar(), Bar + BarTail, MusicRate, MusicBus * Makeup, MusicBus, (uint)Random.Range(1, int.MaxValue));
            if (pending == null || !(pending.Advance() || barAt - now < 0.2)) return; // out of time: finish it in one go
            var source = bars[nextBar++ % bars.Length];
            if (source.clip != null) Object.Destroy(source.clip);
            source.clip = ToClip("Bar", pending.Samples(), 2, MusicRate);
            source.PlayScheduled(barAt > now ? barAt : now);
            pending.Dispose();
            pending = null;
            barAt += Bar;
        }

        Voice[] WriteBar()
        {
            var progression = dawn ? Dawn : Night;
            var ch = progression[chord++ % progression.Length];
            return Bars(ch.Root, ch.Notes, dawn ? ScaleDawn : ScaleNight, 360f + Intensity * 1500f + (dawn ? 700f : 0f), Intensity, dawn ? 0f : Danger);
        }

        internal static Voice[] ReferenceBar() => Bars(Night[0].Root, Night[0].Notes, ScaleNight, 810f, 0.3f, 0f);

        static Voice[] Bars(float root, float[] notes, float[] scale, float cutoff, float intensity, float danger)
        {
            static Voice Pad(Wave wave, float hz, float cut, float level) =>
                new() { wave = wave, from = hz, to = hz, glide = 1f, pass = Pass.Low, cutFrom = cut, cutTo = cut, q = 0.7f, linear = true, peak = level, attack = 2.5f, hold = Bar - 3f, release = 3f };
            const float detune = 1.004052f; // seven cents
            var voices = new List<Voice> { Pad(Wave.Sine, root, 260f, 0.07f) };
            foreach (float f in notes)
            {
                voices.Add(Pad(Wave.Saw, f / detune, cutoff, 0.032f));
                voices.Add(Pad(Wave.Saw, f * detune, cutoff, 0.032f));
            }
            int plucks = 2 + (int)(Random.value * (2f + intensity * 4f));
            for (int i = 0; i < plucks; i++)
            {
                float f = scale[Random.Range(0, scale.Length)] * (Random.value < 0.2f ? 2f : 1f);
                var pluck = Voice.Tone(Random.Range(0, 16) / 16f * Bar, Wave.Triangle, f, f, 1.79f, 0.045f, 0.01f);
                pluck.echo = 1f;
                voices.Add(pluck);
            }
            for (int beat = 0; danger > 0.5f && beat < 8; beat++)
            {
                voices.Add(Voice.Tone(beat, Wave.Sine, 62f, 34f, 0.25f, 0.23f * danger)); // a heartbeat, balanced for the music bus
                voices.Add(Voice.Tone(beat + 0.28f, Wave.Sine, 58f, 32f, 0.22f, 0.16f * danger));
            }
            return voices.ToArray();
        }

        public void Dispose()
        {
            pending?.Dispose();
            foreach (var b in bars.Where(b => b != null && b.clip != null)) Object.Destroy(b.clip);
            foreach (var o in owned) Object.Destroy(o);
            AudioListener.pause = false;
        }
    }
}
