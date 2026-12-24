using System;
using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Saltlight
{
    /// <summary>Parachute flares: arc out from the gallery, burst, then drift down burning crimson.</summary>
    public sealed class Flares
    {
        enum Stage { Idle, Flying, Burning }

        sealed class Flare
        {
            public Stage stage;
            public Vector3 at;
            public float targetX, targetZ, t, power;
        }

        readonly Flare[] pool = Enumerable.Range(0, Config.MaxFlaresAloft).Select(_ => new Flare()).ToArray();
        readonly Effects fx;
        /// <summary>For the ocean shader: position and brightness of each flare.</summary>
        public readonly Vector4[] Glints = new Vector4[Config.MaxFlaresAloft];
        public event Action Burst;

        public Flares(Effects fx) => this.fx = fx;

        /// <summary>Fire toward (x, z). Returns false if every flare is already in the air.</summary>
        public bool Launch(float x, float z)
        {
            var f = Array.Find(pool, p => p.stage == Stage.Idle);
            if (f == null) return false;
            (f.stage, f.t, f.power, f.targetX, f.targetZ) = (Stage.Flying, 0f, 0f, x, z);
            f.at = Beam.Lamp + Vector3.down * 1.6f;
            return true;
        }

        /// <summary>Damage per second and stun for a shade at (x, z).</summary>
        public (float dps, float stun) DamageAt(float x, float z)
        {
            float dps = 0f, stun = 0f;
            foreach (var f in pool)
            {
                if (f.stage != Stage.Burning) continue;
                float d = BeamMath.Hypot(x - f.at.x, z - f.at.z);
                if (d > FlareDef.Radius) continue;
                dps += FlareDef.Dps * f.power * (1f - d / FlareDef.Radius * 0.5f);
                if (f.t < 0.4f) stun = FlareDef.Stun;
            }
            return (dps, stun);
        }

        /// <summary>Light reaching (x, z), so ships can see by flarelight too.</summary>
        public float LightAt(float x, float z)
        {
            float l = 0f;
            foreach (var f in pool)
                if (f.stage == Stage.Burning && BeamMath.Hypot(x - f.at.x, z - f.at.z) < FlareDef.Radius * 1.3f) l += f.power;
            return l;
        }

        readonly List<Flare> burning = new();

        public void Clear()
        {
            foreach (var f in pool) f.stage = Stage.Idle;
        }

        public void Step(float dt, Lights lights)
        {
            burning.Clear();
            for (int i = 0; i < pool.Length; i++)
            {
                var f = pool[i];
                f.t += dt;
                if (f.stage == Stage.Flying) Fly(f);
                else if (f.stage == Stage.Burning) Burn(f, dt);

                bool lit = f.stage == Stage.Burning;
                if (f.stage != Stage.Idle) fx.Glare.Add(f.at, Vector2.one * (lit ? 4f + f.power * 5f : 2.2f), Tone.Flare * 3f, Mathf.Min(1f, f.power + 0.4f));
                Glints[i] = new Vector4(f.at.x, f.at.y, f.at.z, lit ? f.power * 1.6f : f.stage == Stage.Flying ? 0.3f : 0f);
                if (lit) burning.Add(f);
            }
            burning.Sort((a, b) => b.power.CompareTo(a.power));
            for (int i = 0; i < 2; i++)
            {
                bool on = i < burning.Count;
                lights.SetPoint(Lights.Point.FlareA + i, on ? burning[i].at + Vector3.up * 0.5f : Vector3.zero, on ? Tone.Flare * (140f * burning[i].power) : Vector3.zero, 0f, 1.4f);
            }
        }

        void Fly(Flare f)
        {
            float k = Mathf.Min(1f, f.t / FlareDef.Flight), dist = BeamMath.Hypot(f.targetX - Beam.Lamp.x, f.targetZ - Beam.Lamp.z);
            f.at = new Vector3(Mathf.Lerp(Beam.Lamp.x, f.targetX, k), Mathf.Lerp(Beam.Lamp.y - 1.6f, 6.5f, k) + Mathf.Sin(k * Mathf.PI) * (4f + dist * 0.12f), Mathf.Lerp(Beam.Lamp.z, f.targetZ, k));
            fx.Sparks.Emit(f.at, new Vector3(Random.Range(-0.75f, 0.75f), -0.5f, Random.Range(-0.75f, 0.75f)), new Vector3(2.4f, 0.5f, 0.6f), new Puff(0.5f, 0.3f, gravity: 3f));
            if (k < 1f) return;
            (f.stage, f.t, f.power) = (Stage.Burning, 0f, 1f);
            fx.Sparks.Burst(f.at, 60, 14f, new Vector3(3f, 0.7f, 0.8f), new Puff(1.1f, 0.4f, gravity: 6f, drag: 1.8f));
            fx.Glow.Burst(f.at, 6, 2f, new Vector3(1.2f, 0.25f, 0.3f), new Puff(0.7f, 6f, grow: 6f));
            Burst?.Invoke();
        }

        void Burn(Flare f, float dt)
        {
            f.at.y = Mathf.Max(1.2f, f.at.y - dt * 1.3f);
            f.at.x += Mathf.Sin(f.t * 1.3f) * dt * 0.4f;
            float fade = 1f - BeamMath.Smoothstep(FlareDef.Life * 0.6f, FlareDef.Life, f.t);
            f.power = fade * (0.85f + 0.15f * Mathf.Sin(f.t * 31f) * Mathf.Sin(f.t * 17f));
            if (Random.value < dt * 30f)
            {
                fx.Sparks.Emit(f.at + Vector3.down * 0.2f, new Vector3(Random.Range(-1f, 1f), -1.5f, Random.Range(-1f, 1f)), new Vector3(2.6f, 0.6f, 0.7f), new Puff(0.8f, 0.25f, gravity: 5f));
                fx.Smoke.Emit(f.at + Vector3.up * 0.3f, new Vector3(Random.Range(-0.2f, 0.2f), 0.8f, Random.Range(-0.2f, 0.2f)), new Vector3(0.09f, 0.05f, 0.06f), new Puff(2.8f, 1.2f, grow: 1.4f, alpha: 0.35f));
            }
            if (f.t >= FlareDef.Life) (f.stage, f.power) = (Stage.Idle, 0f);
        }
    }
}
