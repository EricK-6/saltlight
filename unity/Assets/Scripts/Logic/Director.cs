using System;
using System.Collections.Generic;

namespace Saltlight.Logic
{
    /// <summary>Small, fast seeded RNG (mulberry32), bit-for-bit the same sequence as the JavaScript game.</summary>
    public sealed class Mulberry32
    {
        uint state;
        public Mulberry32(long seed) => state = unchecked((uint)seed);

        /// <summary>Next value in [0, 1).</summary>
        public double Next()
        {
            unchecked
            {
                state += 0x6d2b79f5u;
                uint t = state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        public float NextFloat() => (float)Next();
    }

    public readonly struct ShipEvent
    {
        public readonly double T, U;
        public ShipEvent(double t, double u) => (T, U) = (t, u);
    }

    public readonly struct ShadeEvent
    {
        public readonly double T, U, V;
        public readonly ShadeKind Kind;
        public readonly int Count;
        public ShadeEvent(double t, ShadeKind kind, int count, double u, double v) => (T, Kind, Count, U, V) = (t, kind, count, u, v);
    }

    public sealed class NightPlan
    {
        public readonly double Duration;
        public readonly IReadOnlyList<ShipEvent> Ships;
        public readonly IReadOnlyList<ShadeEvent> Shades;
        /// <summary>When the Maw rises, or null on an ordinary night.</summary>
        public readonly double? BossAt;

        public NightPlan(double duration, IReadOnlyList<ShipEvent> ships, IReadOnlyList<ShadeEvent> shades, double? bossAt) =>
            (Duration, Ships, Shades, BossAt) = (duration, ships, shades, bossAt);
    }

    /// <summary>Plans each night ahead of time: when ships arrive and when the Gloam rises. Deterministic per seed.</summary>
    public static class Director
    {
        /// <summary>No new spawns in the last seconds before dawn.</summary>
        public const double QuietTail = 6;
        const double Step = 0.25;

        public static double NightLength(int n) => Math.Min(70 + 12 * (n - 1), 150);
        public static bool IsBossNight(int n) => n % 5 == 0;
        public static int ShipCount(int n) => Math.Min(3 + n, 12);
        /// <summary>Shade health multiplier: the Gloam keeps pace with the keeper's upgrades.</summary>
        public static float ShadeToughness(int n) => (float)Math.Min(2.2, 1 + 0.08 * (n - 1));

        static double CostOf(ShadeKind kind) => kind switch { ShadeKind.Wisp => 1, ShadeKind.Flicker => 2.5, _ => 6 };

        /// <summary>Gloam budget per second: a crescendo toward dawn, averaging the night's base rate.</summary>
        static double SpawnRate(int n, double t, double duration) => (0.3 + 0.22 * (n - 1)) * (0.4 + 1.2 * (t / duration));

        static (ShadeKind kind, int count, double cost) PickSpawn(int n, Mulberry32 rand)
        {
            double brute = n >= 3 ? 0.16 + 0.04 * (n - 3) : 0;
            double flicker = n >= 4 ? 0.3 + 0.03 * (n - 4) : 0;
            // the order (wisp, brute, flicker) is part of the seed's contract with the original
            double r = rand.Next() * (1 + brute + flicker);
            var kind = ShadeKind.Wisp;
            if ((r -= 1) >= 0)
            {
                if (brute > 0 && (r -= brute) < 0) kind = ShadeKind.Brute;
                else if (flicker > 0 && r - flicker < 0) kind = ShadeKind.Flicker;
            }
            int maxPack = kind == ShadeKind.Wisp ? Math.Min(6, 1 + (int)Math.Floor(n * 0.8)) : kind == ShadeKind.Flicker && n >= 7 ? 2 : 1;
            int count = 1 + (int)Math.Floor(rand.Next() * maxPack);
            return (kind, count, CostOf(kind) * count);
        }

        public static NightPlan PlanNight(int n, long seed)
        {
            var rand = new Mulberry32(seed);
            double duration = NightLength(n);

            int count = ShipCount(n);
            const double first = 3;
            double last = duration - 22;
            double gap = (last - first) / Math.Max(1, count - 1);
            var ships = new List<ShipEvent>(count);
            for (int i = 0; i < count; i++)
            {
                double t = Math.Min(last, Math.Max(first, first + i * gap + (rand.Next() - 0.5) * gap * 0.5));
                ships.Add(new ShipEvent(t, rand.Next()));
            }
            ships.Sort((a, b) => a.T.CompareTo(b.T));

            var shades = new List<ShadeEvent>();
            double budget = 1.2; // head start so the first shade appears early
            var next = PickSpawn(n, rand);
            for (double t = 2; t < duration - QuietTail; t += Step)
            {
                budget += SpawnRate(n, t, duration) * Step;
                while (budget >= next.cost)
                {
                    shades.Add(new ShadeEvent(t, next.kind, next.count, rand.Next(), rand.Next()));
                    budget -= next.cost;
                    next = PickSpawn(n, rand);
                }
            }
            return new NightPlan(duration, ships, shades, IsBossNight(n) ? duration * 0.28 : (double?)null);
        }
    }
}
