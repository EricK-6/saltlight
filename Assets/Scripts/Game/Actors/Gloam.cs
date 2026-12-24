using System;
using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Saltlight
{
    public enum ShadeState { Rising, Seeking, Latched, Dying }

    /// <summary>One creature of the Gloam.</summary>
    public sealed class Shade
    {
        public readonly ShadeKind Kind;
        public readonly ShadeDef Def;
        public readonly float MaxHp, Seed = Random.value;
        public float X, Y = -2.5f, Z, Hp, Lit, SinceLit = 9f, Stun, Age, Fade, Retarget, Heading, Dodge, DodgeCooldown = 1f, DodgeX, DodgeZ, LatchAngle;
        public ShadeState State;
        public Ship Target, Held;

        public Shade(ShadeKind kind, float x, float z, float heading, float toughness)
        {
            (Kind, Def, X, Z, Heading) = (kind, ShadeDef.Of(kind), x, z, heading);
            Hp = MaxHp = Def.Hp * toughness;
        }
    }

    /// <summary>The Gloam: wisps hunt ships, flickers dodge the beam, brutes wade for the tower.</summary>
    public sealed class Gloam : IDisposable
    {
        /// <summary>How a kind looks: its mesh, its cold rim and where its eyes sit.</summary>
        sealed class Breed
        {
            public Mesh mesh;
            public Material material;
            public Vector3 eyeColor, eyes;
            public float eyeSize;
            public int count;
            public Matrix4x4[] matrices;
            public Vector4[] states;
            public readonly MaterialPropertyBlock block = new();
        }

        static readonly int StateId = Shader.PropertyToID("_State");
        static readonly int[] Max = { 90, 40, 18 }; // wisp, flicker, brute

        readonly Breed[] breeds;
        readonly Billboards eyes;
        readonly List<Shade> shades = new();

        public float Toughness = 1f; // set per night by the game
        public IReadOnlyList<Shade> Shades => shades;

        public Gloam(Look look)
        {
            Breed Make(ShadeKind kind, Mesh mesh, string rim, float boost, float wobble, float tail, float flap, string eye, Vector3 at, float size) => new()
            {
                mesh = mesh, material = Skin(look, rim, boost, wobble, tail, flap), eyeColor = Tone.Linear(eye, 2.2f), eyes = at, eyeSize = size,
                matrices = new Matrix4x4[Max[(int)kind]], states = new Vector4[Max[(int)kind]],
            };
            breeds = new[]
            {
                Make(ShadeKind.Wisp, WispMesh(), "#7fe8ff", 1.1f, 1f, 1f, 0f, "#bff9ff", new(0.2f, 0.13f, -0.5f), 0.34f),
                Make(ShadeKind.Flicker, FlickerMesh(), "#d8ff6a", 0.9f, 0.4f, 0f, 1f, "#f2ff9a", new(0.12f, 0.1f, -0.4f), 0.3f),
                Make(ShadeKind.Brute, BruteMesh(), "#ff5a3c", 0.55f, 0.6f, 0f, 0f, "#ff6a3a", new(0.26f, 2.98f, -1.1f), 0.55f),
            };
            eyes = new Billboards("Eyes", 2 * Max.Sum(), look.eyes);
        }

        public static Material Skin(Look look, string rim, float boost, float wobble, float tail = 0f, float flap = 0f)
        {
            var m = new Material(look.shade) { enableInstancing = true };
            m.SetVector("_Rim", Tone.Linear(rim, boost));
            m.SetFloat("_Wobble", wobble);
            m.SetFloat("_Tail", tail);
            m.SetFloat("_Flap", flap);
            return m;
        }

        static Mesh WispMesh() => Solids.Icosahedron(0.62f, 3).Deformed(p =>
        {
            float z = p.z > 0f ? p.z * 2.5f : p.z, k = 1f - BeamMath.Smoothstep(0f, 1.55f, z) * 0.85f;
            return new Vector3(p.x * k, p.y * k * 0.9f, z);
        }).Smoothed(weld: true).ToMesh("Wisp");

        static Mesh FlickerMesh() => MeshDraft.Merge(new[]
        {
            Solids.Octahedron(0.7f, 1).Scaled(1.9f, 0.22f, 0.85f),
            Solids.Sphere(0.26f, 10, 8).Scaled(1f, 0.85f, 1.7f),
        }).Smoothed(weld: true).ToMesh("Flicker");

        static Mesh BruteMesh()
        {
            var parts = new List<MeshDraft> { Solids.Sphere(1.3f, 18, 12).Scaled(1.15f, 1.35f, 1f).Moved(0f, 1.3f, 0f), Solids.Sphere(0.72f, 14, 10).Moved(0f, 2.9f, -0.45f) };
            for (int s = -1; s <= 1; s += 2)
            {
                parts.Add(Solids.Sphere(0.75f, 12, 10).Moved(s * 1.15f, 2.15f, -0.15f));
                parts.Add(Solids.Capsule(0.32f, 1.7f, 4, 10).TurnedZ(s * 0.25f).Moved(s * 1.6f, 1.1f, -0.45f));
            }
            return MeshDraft.Merge(parts).ToMesh("Brute");
        }

        public Shade Spawn(ShadeKind kind, float x, float z, float heading)
        {
            if (shades.Count(s => s.Kind == kind) >= Max[(int)kind]) return null;
            var shade = new Shade(kind, x, z, heading, Toughness);
            shades.Add(shade);
            return shade;
        }

        /// <summary>Push every shade within reach outward and stun it (the foghorn).</summary>
        public void Repel(float x, float z, float radius, float push, float stun)
        {
            foreach (var s in shades)
            {
                float dx = s.X - x, dz = s.Z - z, d = BeamMath.Hypot(dx, dz);
                if (d > radius || s.State == ShadeState.Dying) continue;
                float k = (push * (1f - d / radius) + 2f) / Mathf.Max(d, 0.001f);
                s.X += dx * k;
                s.Z += dz * k;
                s.Stun = Mathf.Max(s.Stun, stun);
                if (s.State == ShadeState.Latched) Release(s);
            }
        }

        static void Release(Shade s)
        {
            if (s.Held != null) s.Held.Latched = Mathf.Max(0, s.Held.Latched - 1);
            (s.Held, s.State) = (null, ShadeState.Seeking);
        }

        /// <summary>Dissolve everything (dawn, the end).</summary>
        public void Banish(Game game)
        {
            foreach (var s in shades)
                if (s.State != ShadeState.Dying) Kill(s, game, rewarded: false);
        }

        public void Clear() => shades.Clear();

        public void Step(float dt, Game game)
        {
            // by index: a flame that dies mid-step must not disturb the walk
            for (int i = 0; i < shades.Count; i++)
            {
                var s = shades[i];
                s.Age += dt;
                if (s.State != ShadeState.Dying) TakeDamage(s, dt, game);
                if (s.State == ShadeState.Dying)
                {
                    s.Fade -= dt * 2.4f;
                    s.Y += dt * 0.6f;
                    continue;
                }
                if (s.State == ShadeState.Rising)
                {
                    s.Fade = Mathf.Min(1f, s.Fade + dt * 1.1f);
                    if (s.Fade >= 1f) s.State = ShadeState.Seeking;
                }
                else if (s.State == ShadeState.Latched) HoldShip(s, dt);
                else Seek(s, dt, game);
                Float(s, game);
            }
            shades.RemoveAll(s => s.State == ShadeState.Dying && s.Fade <= 0f);
            Gather();
        }

        static void Float(Shade s, Game game)
        {
            float bob = s.Kind == ShadeKind.Flicker ? Mathf.Sin(s.Age * 5f + s.Seed * 9f) * 0.3f : Mathf.Sin(s.Age * 3f + s.Seed * 9f) * 0.14f;
            float hover = Waves.Height(s.X, s.Z, game.Time, game.Storm) + s.Def.Hover + bob;
            s.Y = s.State == ShadeState.Rising ? Mathf.Lerp(-2.6f, hover, 1f - Mathf.Pow(1f - s.Fade, 3f)) : hover;
        }

        static void TakeDamage(Shade s, float dt, Game game)
        {
            float beam = game.LightAt(s.X, s.Z, s.Def.Radius);
            var (flareDps, stun) = game.Flares.DamageAt(s.X, s.Z);
            bool lit = beam > 0f || flareDps > 0f;
            s.Lit += ((lit ? 1f : 0f) - s.Lit) * Mathf.Min(1f, dt * 9f);
            if (stun > 0f) s.Stun = Mathf.Max(s.Stun, stun);
            float damage = (beam * game.Stats.Dps + flareDps) * dt;
            if (damage > 0f)
            {
                s.Hp -= damage;
                s.SinceLit = 0f;
                game.Burning += beam;
            }
            else
            {
                s.SinceLit += dt;
                if (s.Kind == ShadeKind.Brute && s.SinceLit > 1.2f) s.Hp = Mathf.Min(s.MaxHp, s.Hp + s.MaxHp * 0.06f * dt);
            }
            if (s.Hp <= 0f) Kill(s, game, rewarded: true);
        }

        static void Seek(Shade s, float dt, Game game)
        {
            float tx = Config.IslandX, tz = Config.IslandZ;
            if (s.Kind == ShadeKind.Wisp)
            {
                s.Retarget -= dt;
                if (s.Retarget <= 0f) (s.Target, s.Retarget) = (game.Fleet.Nearest(s.X, s.Z, 70f), 0.6f);
                if (s.Target is { Alive: false }) s.Target = null;
                if (s.Target != null) (tx, tz) = (s.Target.X, s.Target.Z);
            }
            float dx = tx - s.X, dz = tz - s.Z, d = Mathf.Max(BeamMath.Hypot(dx, dz), 0.001f), nx = dx / d, nz = dz / d;
            float weave = Mathf.Sin(s.Age * 2.2f + s.Seed * 20f) * (s.Kind == ShadeKind.Flicker ? 0.9f : 0.45f);
            float vx = nx - nz * weave, vz = nz + nx * weave, vl = BeamMath.Hypot(vx, vz);
            float speed = s.Def.Speed * game.ShadeSpeed * (1f - (s.Kind == ShadeKind.Brute ? 0.65f : 0.55f) * s.Lit);
            if (s.Stun > 0f)
            {
                s.Stun -= dt;
                speed *= 0.06f;
            }
            s.X += vx / vl * speed * dt;
            s.Z += vz / vl * speed * dt;
            if (s.Kind == ShadeKind.Flicker) DodgeBeam(s, dt, game, nx, nz);
            s.Heading = Steering.TurnToward(s.Heading, Mathf.Atan2(vx, -vz), dt * 5f);

            if (s.Target != null)
            {
                if (d < ShipDef.Radius + 0.7f) Seize(s, game);
                return;
            }
            float ex = s.X / (Config.IslandRadiusX + s.Def.Radius), ez = s.Z / (Config.IslandRadiusZ + s.Def.Radius);
            if (ex * ex + ez * ez >= 1f) return;
            game.OnIslandStruck(s);
            Kill(s, game, rewarded: false);
        }

        static void Seize(Shade s, Game game)
        {
            (s.State, s.Held) = (ShadeState.Latched, s.Target);
            s.LatchAngle = Mathf.Atan2(s.Z - s.Target.Z, s.X - s.Target.X);
            s.Target.Latched++;
            game.OnLatch();
        }

        static void DodgeBeam(Shade s, float dt, Game game, float nx, float nz)
        {
            s.DodgeCooldown -= dt;
            if (s.Dodge > 0f)
            {
                s.Dodge -= dt;
                s.X += s.DodgeX * dt;
                s.Z += s.DodgeZ * dt;
                return;
            }
            var pool = game.Beam.Pool;
            float px = s.X - pool.X, pz = s.Z - pool.Z, reach = pool.R * 1.6f + 2f;
            if (s.DodgeCooldown > 0f || s.Stun > 0f || px * px + pz * pz > reach * reach || game.BeamPower < 0.05f) return;
            float side = px * -nz + pz * nx >= 0f ? 1f : -1f; // dash sideways, away from the light
            (s.DodgeX, s.DodgeZ, s.Dodge) = (-nz * side * 13f, nx * side * 13f, 0.32f);
            s.DodgeCooldown = Mathf.Max(0.9f, 1.8f - game.Night * 0.06f);
        }

        static void HoldShip(Shade s, float dt)
        {
            var ship = s.Held;
            if (ship is not { Alive: true })
            {
                (s.State, s.Held) = (ShadeState.Seeking, null);
                return;
            }
            s.LatchAngle += dt * 0.9f;
            s.X = ship.X + Mathf.Cos(s.LatchAngle) * 1.15f;
            s.Z = ship.Z + Mathf.Sin(s.LatchAngle) * 1.15f;
            s.Heading = BeamMath.YawTo(s.X, s.Z, ship.X, ship.Z);
            ship.Hull -= ShipDef.HullDrain * dt;
        }

        static void Kill(Shade s, Game game, bool rewarded)
        {
            if (s.State == ShadeState.Latched) Release(s);
            (s.State, s.Hp, s.Lit) = (ShadeState.Dying, 0f, 1f);
            game.OnShadeGone(s, rewarded);
        }

        /// <summary>Collect this frame's instances and eyes.</summary>
        void Gather()
        {
            foreach (var b in breeds) b.count = 0;
            eyes.Begin();
            foreach (var s in shades)
            {
                var b = breeds[(int)s.Kind];
                float grow = s.State == ShadeState.Dying ? 1f + (1f - s.Fade) * 0.35f : 1f, breathe = 1f + Mathf.Sin(s.Age * 4f + s.Seed * 7f) * 0.04f, fade = Mathf.Max(0f, s.Fade);
                b.matrices[b.count] = Matrix4x4.TRS(Sea.ToUnity(s.X, s.Y, s.Z), Sea.Facing(s.Heading), Vector3.one * (grow * breathe));
                b.states[b.count++] = new Vector4(1f - Mathf.Max(0f, s.Hp) / s.MaxHp, s.Lit, s.Seed, fade);

                bool blink = s.Kind == ShadeKind.Flicker && Mathf.Sin(s.Age * 9f + s.Seed * 30f) > 0.92f;
                var color = b.eyeColor * (fade * (blink ? 0.1f : 1f) * (1f + s.Lit * 0.6f));
                float c = Mathf.Cos(s.Heading), sn = Mathf.Sin(s.Heading);
                for (int side = -1; side <= 1; side += 2)
                    eyes.Add(new Vector3(s.X + side * b.eyes.x * c - b.eyes.z * sn, s.Y + b.eyes.y * grow, s.Z + side * b.eyes.x * sn + b.eyes.z * c), Vector2.one * b.eyeSize, color, 1f);
            }
            eyes.End();
        }

        public void Draw()
        {
            foreach (var b in breeds)
            {
                if (b.count == 0) continue;
                b.block.SetVectorArray(StateId, b.states);
                Graphics.RenderMeshInstanced(new RenderParams(b.material) { worldBounds = Sea.Everywhere, matProps = b.block }, b.mesh, 0, b.matrices, b.count);
            }
            eyes.Draw();
        }

        public void Dispose() => eyes.Dispose();
    }
}
