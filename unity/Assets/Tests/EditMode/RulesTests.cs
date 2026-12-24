using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight.Tests
{
    public class RulesTests
    {
        [Test]
        public void Aim_crosses_the_seam_and_respects_the_gears()
        {
            var next = BeamMath.StepAim(new Aim(3f, 20f), new Aim(-3f, 20f), 0.1f, 1.5f, 50f);
            Assert.That(next.Yaw > 3f || next.Yaw < -3f, "should take the short way round");
            Assert.That(BeamMath.StepAim(new Aim(0f, 20f), new Aim(2f, 20f), 0.1f, 1.5f, 50f).Yaw, Is.LessThanOrEqualTo(0.1501f));
        }

        [Test]
        public void Focus_overheats_then_locks()
        {
            var h = new Heat();
            for (int i = 0; i < 12 && !h.Tripped; i++) h = BeamMath.StepHeat(h, true, 0.1f, 1f, 1f);
            Assert.That(h.Tripped);
            Assert.That(h.Lock, Is.EqualTo(BeamMath.OverheatLock));
            Assert.That(BeamMath.StepHeat(h, true, 0.1f, 1f, 1f).Focus, Is.False);
        }

        [Test]
        public void Pool_hit_test_respects_padding()
        {
            var pool = new Pool(0f, 0f, 2f);
            Assert.That(pool.Contains(2.5f, 0f), Is.False);
            Assert.That(pool.Contains(2.5f, 0f, 1f));
        }

        [Test]
        public void Nights_escalate()
        {
            Assert.That(Director.PlanNight(1, 99).Shades.All(s => s.Kind == ShadeKind.Wisp));
            int Pressure(int n) => Director.PlanNight(n, 7).Shades.Sum(s => s.Count);
            Assert.That(Pressure(6), Is.GreaterThan(Pressure(1) * 2));
            Assert.That(Director.PlanNight(5, 1).BossAt, Is.Not.Null);
            Assert.That(Director.PlanNight(6, 1).BossAt, Is.Null);
            Assert.That(Director.ShadeToughness(40), Is.EqualTo(Director.ShadeToughness(80)));
        }

        [Test]
        public void Buying_never_changes_the_old_levels()
        {
            int cost = Upgrades.CostOf(UpgradeId.Lens, 0).Value;
            var (ok, levels, salt) = Upgrades.Buy(Levels.Zero, cost, UpgradeId.Lens);
            Assert.That((ok, levels[UpgradeId.Lens], salt, Levels.Zero[UpgradeId.Lens]), Is.EqualTo((true, 1, 0, 0)));
            Assert.That(Upgrades.Buy(Levels.Zero, cost - 1, UpgradeId.Lens).ok, Is.False);
            var maxed = Levels.Zero.With(UpgradeId.Lens, 5);
            Assert.That(Upgrades.CostOf(UpgradeId.Lens, 5), Is.Null);
            Assert.That(Upgrades.Buy(maxed, int.MaxValue, UpgradeId.Lens).ok, Is.False);
        }

        [Test]
        public void Every_upgrade_improves_something()
        {
            Stats zero = new(Levels.Zero), up = new(Upgrades.All.Aggregate(Levels.Zero, (l, u) => l.With(u.Id, 1)));
            Assert.That(up.Spread > zero.Spread && up.Dps > zero.Dps && up.TurnRate > zero.TurnRate && up.HeatCap > zero.HeatCap && up.MaxFlares > zero.MaxFlares && up.Horn && !zero.Horn && up.TwinPower > 0f && zero.TwinPower == 0f);
        }

        [Test]
        public void Clock_and_best_read_naturally()
        {
            Assert.That(KeepersLog.Clock(64.2), Is.EqualTo("1:05"));
            Assert.That(KeepersLog.Clock(-3), Is.EqualTo("0:00"));
            Assert.That(KeepersLog.Best(new BestWatch(0, 0)), Is.EqualTo("No watch kept yet."));
            Assert.That(KeepersLog.Epitaph(new FinalReport(3, 1, 1204, 9000, true)), Does.StartWith("One ship came home").And.Contain("1,204"));
        }

        static IEnumerable<TestCaseData> ClosedSolids()
        {
            yield return new TestCaseData(Solids.Box(2f, 3f, 4f, 2, 2, 2), 24f).SetName("Box");
            yield return new TestCaseData(Solids.Cylinder(1f, 1f, 2f, 64), 6.28f).SetName("Cylinder");
            yield return new TestCaseData(Solids.Cone(1f, 3f, 64), 3.14f).SetName("Cone");
            yield return new TestCaseData(Solids.Sphere(1f, 48, 32), 4.19f).SetName("Sphere");
            yield return new TestCaseData(Solids.Capsule(1f, 2f, 16, 48), 10.47f).SetName("Capsule");
            yield return new TestCaseData(Solids.Torus(3f, 1f, 32, 64), 59.2f).SetName("Torus");
            yield return new TestCaseData(Solids.Icosahedron(1f, 4), 4.19f).SetName("Icosahedron");
            yield return new TestCaseData(Solids.Octahedron(1f, 6), 4.19f).SetName("Octahedron");
            yield return new TestCaseData(Solids.Dodecahedron(1f), 2.79f).SetName("Dodecahedron");
        }

        /// <summary>A flipped or missing face changes the enclosed volume.</summary>
        [TestCaseSource(nameof(ClosedSolids))]
        public void Solids_are_closed_and_face_outward(MeshDraft solid, float volume) => Assert.That(solid.SignedVolume(), Is.EqualTo(volume).Within(volume * 0.05f));

        [Test]
        public void Open_sheets_face_outward_too()
        {
            var path = Solids.Curve(new Vector3[] { new(0f, 0f, 0f), new(0f, 2f, -1f), new(0f, 3f, -3f) }, 12);
            Assert.That(Solids.Tube(path, 0.3f, 12).SignedVolume(), Is.GreaterThan(0f));
            Assert.That(Solids.Lathe(new Vector2[] { new(2f, 0f), new(1f, 3f) }, 24).SignedVolume(), Is.GreaterThan(0f));
        }

        [Test]
        public void The_play_view_finds_the_water()
        {
            var view = new SeaView(new Vector3(0f, 36f, 50f), new Vector3(2f, 0f, -24f), 42f, 1.6f);
            var centre = view.Ground(0f, 0f).Value;
            Assert.That(centre.x, Is.EqualTo(2f).Within(0.01f));
            Assert.That(centre.z, Is.EqualTo(-24f).Within(0.01f));
            Assert.That(view.Ground(0.5f, 0f).Value.x, Is.GreaterThan(centre.x), "right on screen is east");
            Assert.That(view.Ground(0f, 0.4f).Value.z, Is.LessThan(centre.z), "up on screen is north");
            Assert.That(new SeaView(Vector3.up, new Vector3(0f, 1f, -1f), 42f, 1f).Ground(0f, 0.5f), Is.Null, "nothing above the horizon");
        }
    }
}
