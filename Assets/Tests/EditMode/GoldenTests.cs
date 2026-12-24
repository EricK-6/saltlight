using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight.Tests
{
    /// <summary>The rules must keep giving the numbers recorded in Golden/rules.json. Change a rule on purpose, and its recorded numbers change with it.</summary>
    public class GoldenTests
    {
#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable] class Golden { public double crestMax; public Plan[] plans; public Steer[] steer; public WaveAt[] waves; public AimStep[] aims; public HeatStep[] heats; public Costs[] costs; public Rock[] reefs; public Report[] reports; }
        [Serializable] class Plan { public int night; public long seed; public double duration, boss; public ShipAt[] ships; public ShadeAt[] shades; }
        [Serializable] class ShipAt { public double t, u; }
        [Serializable] class ShadeAt { public double t, u, v; public string type; public int count; }
        [Serializable] class Rock { public float x, z, r; }
        [Serializable] class Steer { public float x, z, heading, sight, drift, want; public Rock[] rocks; }
        [Serializable] class WaveAt { public float x, z, t, storm, y; }
        [Serializable] class AimStep { public float targetYaw, targetDist, yaw, dist; }
        [Serializable] class HeatStep { public bool want, focus, tripped; public float heat; public float @lock; }
        [Serializable] class Costs { public string id; public int[] costs; }
        [Serializable] class Report { public int night, saved, total, lost, burned; public float flameStart, flameEnd; public bool bossSlain; public string entry; }
#pragma warning restore 0649

        static readonly Golden G = JsonUtility.FromJson<Golden>(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/EditMode/Golden/rules.json")));

        [Test]
        public void Nights_are_planned_exactly_as_recorded()
        {
            Assert.That(G.plans, Has.Length.EqualTo(24));
            foreach (var want in G.plans)
            {
                var got = Director.PlanNight(want.night, want.seed);
                string where = $"night {want.night}, seed {want.seed}";
                Assert.That(got.Duration, Is.EqualTo(want.duration), where);
                Assert.That(got.BossAt ?? -1, Is.EqualTo(want.boss).Within(1e-9), where);
                Assert.That(got.Ships.Select(s => s.T), Is.EqualTo(want.ships.Select(s => s.t)).Within(1e-9), where);
                Assert.That(got.Ships.Select(s => s.U), Is.EqualTo(want.ships.Select(s => s.u)).Within(1e-9), where);
                Assert.That(got.Shades.Select(s => s.Kind.ToString().ToLowerInvariant()), Is.EqualTo(want.shades.Select(s => s.type)), where);
                Assert.That(got.Shades.Select(s => s.Count), Is.EqualTo(want.shades.Select(s => s.count)), where);
                Assert.That(got.Shades.Select(s => s.T), Is.EqualTo(want.shades.Select(s => s.t)).Within(1e-9), where);
                Assert.That(got.Shades.Select(s => s.V), Is.EqualTo(want.shades.Select(s => s.v)).Within(1e-9), where);
            }
        }

        [Test]
        public void Ships_steer_the_same_course()
        {
            foreach (var s in G.steer)
            {
                float got = Steering.DesiredHeading(s.x, s.z, s.heading, s.sight, Config.HarborX, Config.HarborZ, s.rocks.Select(r => new Obstacle(r.x, r.z, r.r)).ToArray(), s.drift);
                Assert.That(Mathf.Abs(BeamMath.WrapAngle(got - s.want)), Is.LessThan(2e-3f));
            }
        }

        [Test]
        public void The_sea_has_the_same_shape()
        {
            Assert.That(Waves.CrestMax, Is.EqualTo((float)G.crestMax).Within(1e-5f));
            foreach (var w in G.waves) Assert.That(Waves.Height(w.x, w.z, w.t, w.storm), Is.EqualTo(w.y).Within(1e-3f));
        }

        [Test]
        public void The_lamp_turns_and_heats_the_same()
        {
            var aim = new Aim(0.3f, 62f);
            foreach (var step in G.aims)
            {
                aim = BeamMath.StepAim(aim, new Aim(step.targetYaw, step.targetDist), 1f / 60f, 1.75f, 90f);
                Assert.That(aim.Yaw, Is.EqualTo(step.yaw).Within(1e-3f));
                Assert.That(aim.Dist, Is.EqualTo(step.dist).Within(1e-2f));
            }
            var heat = new Heat();
            foreach (var step in G.heats)
            {
                heat = BeamMath.StepHeat(heat, step.want, 1f / 60f, 3.2f, 0.75f);
                Assert.That(heat.Value, Is.EqualTo(step.heat).Within(2e-2f)); // one frame of slack: floats may trip a step apart
            }
            Assert.That(G.heats.Any(h => h.tripped), "the recording should include an overheat");
        }

        [Test]
        public void Prices_reefs_and_the_log_match()
        {
            foreach (var (u, want) in Upgrades.All.Zip(G.costs, (u, c) => (u, c)))
            {
                Assert.That(u.Id.ToString().ToLowerInvariant(), Is.EqualTo(want.id));
                Assert.That(Enumerable.Range(0, u.Max).Select(l => Upgrades.CostOf(u.Id, l)), Is.EqualTo(want.costs));
            }
            var reefs = Reefs.Generate(new Mulberry32(77), r => (r.NextFloat() * 160f - 80f, r.NextFloat() * 120f - 100f), 12, new Obstacle[] { new(0f, 0f, 16f), new(9.6f, -11.6f, 11f) });
            Assert.That(reefs.Select(r => r.X), Is.EqualTo(G.reefs.Select(r => r.x)).Within(1e-3f));
            Assert.That(reefs.Select(r => r.R), Is.EqualTo(G.reefs.Select(r => r.r)).Within(1e-3f));
            foreach (var r in G.reports)
                Assert.That(KeepersLog.Entry(new NightReport { Night = r.night, Saved = r.saved, Total = r.total, Lost = r.lost, Burned = r.burned, FlameStart = r.flameStart, FlameEnd = r.flameEnd, BossSlain = r.bossSlain }), Is.EqualTo(r.entry));
        }
    }
}
