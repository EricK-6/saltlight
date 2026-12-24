using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>The rock, the lighthouse, the keeper's cottage and the dock. All procedural.</summary>
    public sealed class Island
    {
        const float TowerHeight = 10.6f, Tau = Mathf.PI * 2f;
        const string Iron = "#24272b";
        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static readonly Vector3 TowerBase = new(Config.LampX, Config.LampY - TowerHeight - 1.25f, Config.LampZ); // the lamp sits at the centre of the glass
        static readonly Vector3 LampColor = Tone.Linear("#ffc27a"), GlassGlow = Tone.Linear("#ffc66e"), CottageColor = Tone.Linear("#ffa04a", 6f);

        readonly Material glass;
        readonly Vector3 cottageLight, dockLamp;

        public Island(Look look, Transform parent)
        {
            var root = new GameObject("Island").transform;
            root.SetParent(parent, false);
            Material stone = Look.Copy(look.painted, 0.93f), paint = Look.Copy(look.painted, 0.75f);
            var window = Look.Copy(look.painted, 1f, Tone.Linear("#2a1a0c"), Tone.Linear("#ffae52", 2.2f), twoSided: true);

            var rock = Rock();
            Look.Place("Rock", rock.ToMesh("Rock"), stone, root);
            Look.Place("Boulders", Boulders().ToMesh("Boulders"), stone, root);

            var tower = Look.Place("Tower", MeshDraft.Merge(new[] { TowerWall(), TowerTop() }).ToMesh("Tower"), paint, root, Sea.ToUnity(TowerBase)).transform;
            glass = Look.Copy(look.fading, 0.2f, Tone.Linear("#ffe8b8"), GlassGlow * 3f);
            glass.SetFloat("_Opacity", 0.9f);
            Look.Place("Lamp glass", Solids.Cylinder(1.12f, 1.12f, 1.7f, 20, 1, true).ToMesh("Lamp glass"), glass, tower, new Vector3(0f, TowerHeight + 1.25f, 0f));
            var pane = Solids.Box(0.32f, 0.55f, 0.1f).ToMesh("Tower window");
            foreach (var (y, a) in new[] { (3.6f, 0.3f), (6.4f, -0.4f), (9f, 0.15f) })
            {
                float r = WallRadius(y);
                Look.Place("Tower window", pane, window, tower, Sea.ToUnity(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r), Sea.Turn(0f, a, 0f));
            }

            const float cottageX = 3.6f, cottageZ = 2.6f;
            float ground = GroundHeight(rock, cottageX, cottageZ) - 0.15f;
            var cottage = Look.Place("Cottage", Cottage().ToMesh("Cottage"), paint, root, Sea.ToUnity(cottageX, ground, cottageZ), Sea.Turn(0f, -0.35f, 0f)).transform;
            Look.Place("Cottage windows", CottageWindows().ToMesh("Cottage windows"), window, cottage);
            cottageLight = new Vector3(cottageX + 0.6f, ground + 1.2f, cottageZ + 2.2f);

            Vector3 from = new(5.2f, 0f, -3.6f), to = new(Config.HarborX - 1.6f, 0f, Config.HarborZ + 2.6f);
            Look.Place("Dock", Dock(from, to).ToMesh("Dock"), paint, root);
            var along = (to - from).normalized;
            dockLamp = to - along * 0.2f + new Vector3(along.z * 0.75f, 2.65f, -along.x * 0.75f);
            Look.Place("Dock lantern", Solids.Sphere(0.13f, 8, 6).ToMesh("Dock lantern"), Look.Unlit(look.painted, new Vector3(4f, 2.2f, 0.9f)), root, Sea.ToUnity(dockLamp));
        }

        public void Step(float lamp, float dawn, Lights lights, Ocean ocean, Effects fx)
        {
            glass.SetVector(GlowId, GlassGlow * (0.4f + 2.6f * lamp));
            lights.SetPoint(Lights.Point.Lamp, Beam.Lamp, LampColor * (60f * lamp), 30f, 2f);
            lights.SetPoint(Lights.Point.Cottage, cottageLight, CottageColor, 9f, 2f);
            ocean.AddLantern(dockLamp.x, dockLamp.z, 1f - dawn * 0.8f, 3.6f);
            fx.Halos.Add(dockLamp, Vector2.one * 2.4f, Tone.Lantern, 0.8f);
        }

        static float Swirl(float x, float y, float z)
        {
            float s = 0f, a = 0.5f;
            for (int i = 0; i < 4; i++)
            {
                s += a * Mathf.Sin(x * 1.7f + Mathf.Sin(z * 2.3f + i) * 1.3f) * Mathf.Cos(z * 1.9f + Mathf.Sin(y * 2.1f + i * 1.7f));
                (x, y, z, a) = (x * 2.1f, y * 2.1f, z * 2.1f, a * 0.5f);
            }
            return s;
        }

        static MeshDraft Rock()
        {
            Vector3 stone = Tone.Linear("#3a3d40"), moss = Tone.Linear("#34422e"), wet = Tone.Linear("#17191b");
            var ball = Solids.Icosahedron(1f, 4);
            var noise = ball.Points.Select(p => Swirl(p.x * 2.2f, p.y * 2.2f, p.z * 2.2f)).ToArray();
            int i = 0, j = 0;
            return ball.Deformed(p =>
            {
                p *= 1f + noise[i++] * 0.22f;
                float y = p.y * 3.6f + 0.4f;
                if (y > 2.3f) y = 2.3f + (y - 2.3f) * 0.25f; // a flat crown for the tower and cottage
                return new Vector3(p.x * Config.IslandRadiusX * 1.05f, Mathf.Max(y, -2f), p.z * Config.IslandRadiusZ * 1.05f);
            }).PaintedBy(p =>
            {
                float n = noise[j++];
                var c = Vector3.Lerp(wet, stone, BeamMath.Smoothstep(0.2f, 1.2f, p.y));
                return p.y > 1.6f ? Vector3.LerpUnclamped(c, moss, 0.55f + n * 0.5f) : c;
            }).Faceted();
        }

        static MeshDraft Boulders() => MeshDraft.Merge(Enumerable.Range(0, 9).Select(i =>
        {
            float a = i / 9f * Tau + 0.4f;
            return Solids.Dodecahedron(0.7f + i * 37 % 10 / 10f).Scaled(1.2f, 0.8f, 1f).TurnedY(i)
                .Moved(Mathf.Cos(a) * Config.IslandRadiusX * 1.05f, -0.1f, Mathf.Sin(a) * Config.IslandRadiusZ * 1.05f);
        })).Painted("#2a2c2f").Faceted();

        static float WallRadius(float y) => Mathf.Lerp(1.95f, 1.35f, y / TowerHeight);

        static MeshDraft TowerWall()
        {
            Vector3 white = Tone.Linear("#d9d3c5"), red = Tone.Linear("#9a2c24"), stone = Tone.Linear("#55575a");
            var rows = new[] { -1.4f, 0f, 0.35f, 2.6f, 2.62f, 5.2f, 5.22f, 7.8f, 7.82f, TowerHeight };
            var profile = rows.Select(y => new Vector2(y < 0f ? 2.25f : y < 0.35f ? 2.15f : WallRadius(y), y)).ToArray();
            return Solids.Lathe(profile, 28).PaintedBy(p => p.y < 0.4f ? stone : Mathf.FloorToInt((p.y - 0.01f) / 2.6f) % 2 == 0 ? white : red);
        }

        static MeshDraft TowerTop()
        {
            const float h = TowerHeight;
            var parts = new List<MeshDraft>
            {
                Solids.Cylinder(2.25f, 1.7f, 0.4f, 28).Moved(0f, h + 0.2f, 0f),
                Solids.Torus(2.15f, 0.045f, 5, 40).TurnedX(Mathf.PI / 2f).Moved(0f, h + 1.15f, 0f),
                Solids.Sphere(0.2f, 10, 8).Moved(0f, h + 3.5f, 0f),
                Solids.Box(0.05f, 0.9f, 0.05f).Moved(0f, h + 4f, 0f),
            };
            parts.AddRange(Around(16, 2.15f, h + 0.78f, Solids.Cylinder(0.035f, 0.035f, 0.75f, 4)));
            parts.AddRange(Around(8, 1.16f, h + 1.25f, Solids.Box(0.09f, 1.7f, 0.09f)));
            return MeshDraft.Merge(new[]
            {
                MeshDraft.Merge(parts).Painted(Iron),
                Solids.Cone(1.5f, 1.3f, 20).Moved(0f, h + 2.75f, 0f).Painted("#4a1814"),
                Solids.Box(0.9f, 1.6f, 0.25f).Moved(0f, 0.8f, 2.05f).Painted("#2c1d14"),
            });
        }

        static IEnumerable<MeshDraft> Around(int count, float radius, float y, MeshDraft part) =>
            Enumerable.Range(0, count).Select(i => part.Moved(Mathf.Cos(i / (float)count * Tau) * radius, y, Mathf.Sin(i / (float)count * Tau) * radius));

        static MeshDraft Cottage() => MeshDraft.Merge(new[]
        {
            Solids.Box(3.4f, 2f, 2.5f).Moved(0f, 1f, 0f).Painted("#b9b2a3"),
            Solids.Cylinder(1.75f, 1.75f, 3.8f, 3).TurnedZ(Mathf.PI / 2f).TurnedX(Mathf.PI / 6f).Scaled(1f, 0.62f, 0.92f).Moved(0f, 2.45f, 0f).Painted("#2c3135"),
            Solids.Box(0.45f, 1.3f, 0.45f).Moved(1.05f, 3.1f, -0.3f).Painted("#56504a"),
            Solids.Box(0.7f, 1.35f, 0.08f).Moved(-0.8f, 0.68f, 1.27f).Painted("#3a2618"),
        });

        static MeshDraft CottageWindows() => MeshDraft.Merge(new[]
        {
            Solids.Plane(0.5f, 0.55f).Moved(0.45f, 1.15f, 1.26f),
            Solids.Plane(0.5f, 0.55f).Moved(1.15f, 1.15f, 1.26f),
            Solids.Plane(0.55f, 0.5f).TurnedY(Mathf.PI / 2f).Moved(1.71f, 1.15f, 0.2f),
        });

        static MeshDraft Dock(Vector3 from, Vector3 to)
        {
            var dir = to - from;
            float len = dir.magnitude;
            var posts = Enumerable.Range(0, 6).SelectMany(i => new[] { -0.8f, 0.8f }.Select(side => Solids.Cylinder(0.11f, 0.13f, 2.6f, 6).Moved(side, -0.2f, i / 5f * len)));
            return MeshDraft.Merge(new[]
            {
                Solids.Box(1.7f, 0.16f, len, 1, 1, 10).Moved(0f, 0.95f, len / 2f).Painted("#4a3524"),
                MeshDraft.Merge(posts).Painted("#2f2219"),
                Solids.Cylinder(0.06f, 0.06f, 1.6f, 6).Moved(0.75f, 1.8f, len - 0.2f).Painted("#1f2124"),
            }).TurnedY(Mathf.Atan2(dir.x, dir.z)).Moved(from.x, 0f, from.z);
        }

        /// <summary>Highest point of the rock under (x, z). Faceted drafts hold their triangles three points at a time.</summary>
        static float GroundHeight(MeshDraft rock, float x, float z)
        {
            float best = 0f;
            var p = rock.Points;
            for (int i = 0; i < p.Count; i += 3)
            {
                Vector3 a = p[i], b = p[i + 1], c = p[i + 2];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-6f) continue;
                float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                if (u >= 0f && v >= 0f && u + v <= 1f) best = Mathf.Max(best, u * a.y + v * b.y + (1f - u - v) * c.y);
            }
            return best;
        }
    }
}
