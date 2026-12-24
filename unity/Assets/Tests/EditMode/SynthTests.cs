using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace Saltlight.Tests
{
    public class SynthTests
    {
        const int Rate = 32000;

        static float[] Render(Voice[] voices, float seconds)
        {
            using var r = Sound.RenderCue(voices, seconds, 7);
            return r.Samples().ToArray();
        }

        static float Rms(IEnumerable<float> s) => Mathf.Sqrt(s.Select(x => x * x).DefaultIfEmpty().Average());

        static IEnumerable<Cue> Cues() => Sound.Score().Keys;

        [TestCaseSource(nameof(Cues))]
        public void Every_cue_is_audible_clean_and_dies_away(Cue cue)
        {
            var (voices, seconds) = Sound.Score()[cue];
            var s = Render(voices, seconds);
            float peak = s.Max(Mathf.Abs);
            Assert.That(s.All(float.IsFinite));
            Assert.That(peak, Is.InRange(0.01f, 1f), "audible, without hard clipping");
            Assert.That(s.TakeLast(Rate / 50).Max(Mathf.Abs), Is.LessThan(peak * 0.05f), "a clip cut off early would click");
            Assert.That(Mathf.Abs(s.Average()), Is.LessThan(0.01f), "no DC offset");
        }

        /// <summary>WebAudio normalises its impulse: 3.6 s of decaying noise passes noise at 0.477 of its level.</summary>
        [Test]
        public void The_hall_is_as_loud_as_the_original()
        {
            var noise = new[] { new Voice { wave = Wave.Noise, from = 1f, to = 1f, glide = 1f, linear = true, peak = 0.05f, attack = 0.01f, hold = 3f, release = 0.01f } };
            float[] Play(float send)
            {
                using var r = new Rendering(noise, 10f, Rate, 1f, send, 7);
                return r.Samples().ToArray();
            }
            float[] dry = Play(0f), wet = Play(1f).Zip(dry, (both, d) => both - d).ToArray();
            for (int channel = 0; channel < 2; channel++)
            {
                IEnumerable<float> Channel(float[] s) => s.Where((_, i) => i % 2 == channel);
                Assert.That(Rms(Channel(wet)) / Rms(Channel(dry)), Is.EqualTo(0.477f).Within(0.06f), $"channel {channel}");
            }
        }

        /// <summary>The web player has no worker threads and renders a step a frame; the result must be the same.</summary>
        [Test]
        public void Rendering_in_steps_gives_the_same_sound()
        {
            var (voices, seconds) = Sound.Score()[Cue.Bell];
            var want = Render(voices, seconds);
            int workers = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 0;
            try
            {
                using var r = Sound.RenderCue(voices, seconds, 7);
                int frames = 1;
                while (!r.Advance()) frames++;
                Assert.That(frames, Is.GreaterThan(10), "spread over frames");
                Assert.That(r.Samples().ToArray(), Is.EqualTo(want));
            }
            finally { JobsUtility.JobWorkerCount = workers; }
        }

        [Test]
        public void A_tone_has_the_pitch_it_was_asked_for()
        {
            var s = Render(new[] { Voice.Tone(0f, Wave.Sine, 440f, 440f, 1f, 0.5f) }, 1.2f).Where((_, i) => i % 2 == 0).Take(Rate / 2).ToArray();
            int crossings = s.Zip(s.Skip(1), (a, b) => a < 0f && b >= 0f).Count(up => up);
            Assert.That(crossings, Is.EqualTo(220).Within(3));
        }

        [Test]
        public void Bars_overlap_into_the_next()
        {
            var bar = Render(Sound.ReferenceBar(), 15f).Where((_, i) => i % 2 == 0).ToArray();
            Assert.That(Rms(bar.Skip(Rate * 3).Take(Rate * 2)), Is.GreaterThan(0.005f));
            Assert.That(Rms(bar.Skip(Rate * 8).Take(Rate)), Is.GreaterThan(Rms(bar.Skip(Rate * 14))), "the pads ring past the bar line, then fade");
        }
    }
}
