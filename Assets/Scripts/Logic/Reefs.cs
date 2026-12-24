using System;
using System.Collections.Generic;

namespace Saltlight.Logic
{
    /// <summary>A circle on the sea: a reef, or anything ships steer round.</summary>
    public readonly struct Obstacle
    {
        public readonly float X, Z, R;
        public Obstacle(float x, float z, float r) => (X, Z, R) = (x, z, r);
        public float DistanceTo(float x, float z) => BeamMath.Hypot(X - x, Z - z);
    }

    public static class Reefs
    {
        const int MaxTries = 600;
        const float Spacing = 7f;

        /// <summary>Scatter reefs over the visible sea, clear of the keep-out circles and of each other.</summary>
        /// <param name="candidate">A random point on the sea, or null when it misses.</param>
        public static List<Obstacle> Generate(Mulberry32 rand, Func<Mulberry32, (float x, float z)?> candidate, int count, IReadOnlyList<Obstacle> keepOut)
        {
            var reefs = new List<Obstacle>(count);
            for (int tries = 0; tries < MaxTries && reefs.Count < count; tries++)
            {
                if (candidate(rand) is not { } p) continue;
                float r = 1.8f + rand.NextFloat() * 1.6f;
                if (IsClear(keepOut, p.x, p.z, r) && IsClear(reefs, p.x, p.z, r + Spacing)) reefs.Add(new Obstacle(p.x, p.z, r));
            }
            return reefs;
        }

        static bool IsClear(IReadOnlyList<Obstacle> others, float x, float z, float r)
        {
            foreach (var o in others)
                if (o.DistanceTo(x, z) < o.R + r) return false;
            return true;
        }
    }
}
