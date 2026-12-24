using System;

namespace Saltlight.Logic
{
    public readonly struct Aim
    {
        public readonly float Yaw, Dist;
        public Aim(float yaw, float dist) => (Yaw, Dist) = (yaw, dist);
    }

    /// <summary>A lit circle on the water.</summary>
    public readonly struct Pool
    {
        public readonly float X, Z, R;
        public Pool(float x, float z, float r) => (X, Z, R) = (x, z, r);

        /// <summary>True when (x, z) sits inside the pool, padded by the target's own size.</summary>
        public bool Contains(float x, float z, float pad = 0f)
        {
            float dx = x - X, dz = z - Z, r = R + pad;
            return dx * dx + dz * dz < r * r;
        }
    }

    public readonly struct Heat
    {
        public readonly float Value, Lock;
        public readonly bool Focus, Tripped;
        public Heat(float value, float lockTime, bool focus = false, bool tripped = false) =>
            (Value, Lock, Focus, Tripped) = (value, lockTime, focus, tripped);
    }

    /// <summary>Pure beam math: aiming with heavy gears, pool size and lamp heat.</summary>
    public static class BeamMath
    {
        public const float Tau = MathF.PI * 2f;
        /// <summary>Seconds the lamp is forced unfocused after overheating.</summary>
        public const float OverheatLock = 2.2f;

        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Hypot(float x, float y) => MathF.Sqrt(x * x + y * y);

        public static float Smoothstep(float a, float b, float x)
        {
            float t = Clamp((x - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Wrap an angle into [-PI, PI).</summary>
        public static float WrapAngle(float a) => a - Tau * MathF.Floor((a + MathF.PI) / Tau);

        /// <summary>Bearing from one point to another: 0 = north (-z), +PI/2 = east (+x).</summary>
        public static float YawTo(float fx, float fz, float tx, float tz) => MathF.Atan2(tx - fx, -(tz - fz));

        /// <summary>Move the aim toward the target, eased but never faster than the gears allow.</summary>
        public static Aim StepAim(Aim aim, Aim target, float dt, float turnRate, float reachRate)
        {
            float dy = WrapAngle(target.Yaw - aim.Yaw);
            float turn = Clamp(dy * MathF.Min(1f, dt * 9f), -turnRate * dt, turnRate * dt);
            float dd = target.Dist - aim.Dist;
            float reach = Clamp(dd * MathF.Min(1f, dt * 8f), -reachRate * dt, reachRate * dt);
            return new Aim(WrapAngle(aim.Yaw + turn), aim.Dist + reach);
        }

        /// <summary>Radius of the lit pool; grows with distance so it stays a similar size on screen.</summary>
        public static float PoolRadius(float dist, float spread) => 1.6f + dist * spread;

        /// <summary>Lamp heat while focusing. Overheating locks focus for <see cref="OverheatLock"/> seconds.</summary>
        public static Heat StepHeat(Heat s, bool wantFocus, float dt, float heatCap, float coolRate)
        {
            if (s.Lock > 0f) return new Heat(MathF.Max(0f, s.Value - coolRate * 1.4f * dt), MathF.Max(0f, s.Lock - dt));
            if (!wantFocus) return new Heat(MathF.Max(0f, s.Value - coolRate * dt), 0f);
            float heat = s.Value + dt;
            return heat >= heatCap ? new Heat(heatCap, OverheatLock, tripped: true) : new Heat(heat, 0f, focus: true);
        }
    }
}
