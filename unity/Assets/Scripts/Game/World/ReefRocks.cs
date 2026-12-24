using System.Collections.Generic;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>Jagged reef rocks merged into one mesh. Their foam rings are drawn by the ocean shader.</summary>
    public sealed class ReefRocks
    {
        static readonly Vector3 Wet = Tone.Linear("#101315"), Dry = Tone.Linear("#34383b"), Salt = Tone.Linear("#646a66");
        readonly MeshFilter filter;

        public ReefRocks(Look look, Transform parent) => filter = Look.Place("Reefs", null, Look.Copy(look.painted, 0.55f), parent).GetComponent<MeshFilter>();

        public void Rebuild(IReadOnlyList<Obstacle> reefs, Mulberry32 rand)
        {
            var parts = new List<MeshDraft>();
            float R() => rand.NextFloat();
            foreach (var reef in reefs)
            {
                var spire = Crag(rand, reef.R * (0.3f + R() * 0.12f), true);
                parts.Add(spire.Moved(reef.X + (R() - 0.5f) * reef.R * 0.4f, -0.4f + R() * 0.3f, reef.Z + (R() - 0.5f) * reef.R * 0.4f));
                int slabs = 2 + (int)(R() * 3f);
                for (int k = 0; k < slabs; k++)
                {
                    float a = R() * Mathf.PI * 2f, d = reef.R * (0.35f + R() * 0.4f);
                    var slab = Crag(rand, reef.R * (0.28f + R() * 0.25f), false);
                    parts.Add(slab.Moved(reef.X + Mathf.Cos(a) * d, -0.55f + R() * 0.35f, reef.Z + Mathf.Sin(a) * d));
                }
            }
            if (filter.sharedMesh != null) Object.Destroy(filter.sharedMesh);
            filter.sharedMesh = parts.Count == 0 ? null : MeshDraft.Merge(parts).PaintedBy(ByHeight).Faceted().ToMesh("Reefs");
        }

        /// <summary>One crag: a lumpy ball, either a tall tooth or a low slab the swell washes over.</summary>
        static MeshDraft Crag(Mulberry32 rand, float size, bool tall)
        {
            float seed = rand.NextFloat() * 97f, width = tall ? 0.7f : 1.1f;
            return Solids.Icosahedron(size, 1)
                .Deformed(p => p * (1f + Jitter(p.x + seed, p.y, p.z) * 0.75f)) // same corner, same jitter: no cracks
                .Scaled(width, tall ? 1.8f + rand.NextFloat() * 0.9f : 0.6f + rand.NextFloat() * 0.45f, width)
                .TurnedX((rand.NextFloat() - 0.5f) * 0.7f).TurnedZ((rand.NextFloat() - 0.5f) * 0.7f).TurnedY(rand.NextFloat() * Mathf.PI);
        }

        static float Jitter(float x, float y, float z)
        {
            // rounded so a corner shared by several faces hashes the same despite float error
            static double Round(float v) => System.Math.Round(v, 3);
            double s = System.Math.Sin(Round(x) * 12.9898 + Round(y) * 78.233 + Round(z) * 37.719) * 43758.5453;
            return (float)(s - System.Math.Floor(s)) - 0.5f;
        }

        /// <summary>Wet and black at the waterline, pale with salt where the spray never reaches.</summary>
        static Vector3 ByHeight(Vector3 p) => Vector3.Lerp(Vector3.Lerp(Wet, Dry, BeamMath.Smoothstep(0.1f, 1.3f, p.y)), Salt, BeamMath.Smoothstep(2f, 3.6f, p.y));
    }
}
