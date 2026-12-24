using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    public enum ShipState { Sailing, Saved, Sunk }

    /// <summary>One ship making for harbour.</summary>
    public sealed class Ship
    {
        public float X, Z, Heading, Sight = 0.9f, Hull = 1f, Fade = 1f, Age, SinkTime, Wake, Lantern = 1f, LanternPower;
        public int Latched;
        public ShipState State;
        public readonly float Seed = Random.value;
        public readonly bool Ambient;
        public readonly Transform Body;
        public readonly MeshRenderer HullMesh, SailMesh, Bulb;

        public Ship(float x, float z, bool ambient, Transform body, MeshRenderer hull, MeshRenderer sail, MeshRenderer bulb)
        {
            (X, Z, Ambient, Body, HullMesh, SailMesh, Bulb) = (x, z, ambient, body, hull, sail, bulb);
            Heading = BeamMath.YawTo(x, z, Config.HarborX, Config.HarborZ);
        }

        public bool Alive => State == ShipState.Sailing;
        public bool Lost => Sight < ShipDef.LostAt;
    }

    /// <summary>Ships making for harbour. In the dark they lose their bearing and drift onto the rocks.</summary>
    public sealed class Fleet
    {
        static readonly int OpacityId = Shader.PropertyToID("_Opacity"), TintId = Shader.PropertyToID("_Tint");
        static readonly Vector3 LanternAt = new(0f, 1.35f, -1.9f);

        readonly Transform parent;
        readonly Effects fx;
        readonly Mesh hull = HullMesh(), sail = SailMesh(), bulb = Solids.Sphere(0.11f, 8, 6).ToMesh("Ship lantern");
        readonly Material hullMaterial, sailMaterial, bulbMaterial;
        readonly MaterialPropertyBlock block = new();
        readonly List<Ship> ships = new();

        public IReadOnlyList<Ship> Ships => ships;

        public Fleet(Look look, Transform parent, Effects fx)
        {
            (this.parent, this.fx) = (parent, fx);
            hullMaterial = Look.Copy(look.fading, 0.85f);
            sailMaterial = Look.Copy(look.fading, 0.9f, Tone.Linear("#d8cfb6"), twoSided: true);
            bulbMaterial = Look.Unlit(look.painted, Vector3.one);
        }

        static Mesh HullMesh()
        {
            const string spar = "#2a1f17";
            var shell = Solids.Box(1.5f, 0.75f, 4.2f, 2, 2, 8).Deformed(p =>
            {
                float bow = Mathf.Clamp01((-0.6f - p.z) / 1.5f), x = p.x * (1f - bow * bow * 0.92f), y = p.y;
                if (p.z > 1.6f) x *= 0.9f;
                if (p.y < 0f) x *= 0.55f;
                if (p.y > 0f) y += bow * 0.38f + Mathf.Max(0f, p.z - 1.2f) * 0.12f;
                return new Vector3(x, y + 0.2f, p.z);
            });
            return MeshDraft.Merge(new[]
            {
                shell.Painted("#4a3324"),
                Solids.Box(0.95f, 0.55f, 1.1f).Moved(0f, 0.85f, 1.25f).Painted("#6b4d36"),
                Solids.Cylinder(0.05f, 0.07f, 3.8f, 6).Moved(0f, 2.4f, -0.25f).Painted(spar),
                Solids.Cylinder(0.035f, 0.035f, 2.2f, 5).TurnedZ(Mathf.PI / 2f).Moved(0f, 3.5f, -0.25f).Painted(spar),
                Solids.Cylinder(0.03f, 0.045f, 1.4f, 5).TurnedX(Mathf.PI / 2f - 0.35f).Moved(0f, 0.95f, -2.55f).Painted(spar),
            }).Faceted().ToMesh("Ship hull");
        }

        static Mesh SailMesh() => Solids.Plane(1.9f, 2.3f, 6, 6)
            .Deformed(p => new Vector3(p.x, p.y, -(1f - Mathf.Pow(p.x / 0.95f, 2f)) * 0.42f * (0.6f + 0.4f * (1f - Mathf.Abs(p.y) / 1.15f))))
            .Smoothed().Moved(0f, 2.3f, -0.2f).ToMesh("Ship sail");

        public Ship Spawn(float x, float z, bool ambient = false)
        {
            var body = new GameObject("Ship").transform;
            body.SetParent(parent, false);
            var ship = new Ship(x, z, ambient, body, Look.Place("Hull", hull, hullMaterial, body), Look.Place("Sail", sail, sailMaterial, body), Look.Place("Lantern", bulb, bulbMaterial, body, Sea.ToUnity(LanternAt)));
            ships.Add(ship);
            return ship;
        }

        public Ship Nearest(float x, float z, float maxDistance)
        {
            Ship best = null;
            float bd = maxDistance * maxDistance;
            foreach (var s in ships)
            {
                if (!s.Alive || s.Ambient) continue;
                float dx = s.X - x, dz = s.Z - z, d = dx * dx + dz * dz;
                if (d < bd) (bd, best) = (d, s);
            }
            return best;
        }

        /// <summary>Every ship still at sea makes harbour (dawn). Returns how many counted.</summary>
        public int BringHome()
        {
            int n = 0;
            foreach (var s in ships.Where(s => s.Alive))
            {
                (s.State, s.Sight) = (ShipState.Saved, 1f);
                if (!s.Ambient) n++;
            }
            return n;
        }

        /// <summary>Foghorn: every ship regains some of its bearing.</summary>
        public void Call(float amount)
        {
            foreach (var s in ships.Where(s => s.Alive)) s.Sight = Mathf.Min(1f, s.Sight + amount);
        }

        public void Clear()
        {
            foreach (var s in ships) Object.Destroy(s.Body.gameObject);
            ships.Clear();
        }

        public void Step(float dt, Game game)
        {
            foreach (var s in ships)
            {
                s.Age += dt;
                if (s.State == ShipState.Sailing) Sail(s, dt, game);
                else if (s.State == ShipState.Saved) Dock(s, dt);
                else Sink(s, dt, game);
                Pose(s, game);
            }
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                if (ships[i].Fade > 0f) continue;
                Object.Destroy(ships[i].Body.gameObject);
                ships.RemoveAt(i);
            }
        }

        void Sail(Ship s, float dt, Game game)
        {
            float light = game.LightAt(s.X, s.Z, 1.6f) + game.Flares.LightAt(s.X, s.Z);
            s.Sight = s.Ambient ? 1f : Mathf.Clamp01(s.Sight + (light > 0f ? ShipDef.SightGain * Mathf.Min(1f, light) : -ShipDef.SightDecay * game.SightDecay) * dt);
            float drift = Mathf.Sin(game.Time * 0.23f + s.Seed * 10f) * 1.2f + Mathf.Sin(game.Time * 0.61f + s.Seed * 3f) * 0.6f;
            float want = Steering.DesiredHeading(s.X, s.Z, s.Heading, s.Sight, Config.HarborX, Config.HarborZ, game.Obstacles, drift);
            s.Heading = Steering.TurnToward(s.Heading, want, dt * 0.75f);
            float speed = ShipDef.Speed * game.ShipSpeed * (0.45f + 0.55f * s.Sight) * (s.Latched > 0 ? 0.6f : 1f);
            s.X += Mathf.Sin(s.Heading) * speed * dt;
            s.Z -= Mathf.Cos(s.Heading) * speed * dt;

            // the island itself never wrecks a ship; slide along its shore
            float ex = s.X / (Config.IslandRadiusX + 1.4f), ez = s.Z / (Config.IslandRadiusZ + 1.4f), e = ex * ex + ez * ez;
            if (e < 1f)
            {
                float k = 1f / Mathf.Sqrt(e);
                s.X *= k;
                s.Z *= k;
            }

            if (BeamMath.Hypot(s.X - Config.HarborX, s.Z - Config.HarborZ) < 2.8f)
            {
                s.State = ShipState.Saved;
                if (!s.Ambient) game.OnShipSaved(s);
                return;
            }
            foreach (var r in game.Reefs)
            {
                if (r.DistanceTo(s.X, s.Z) >= r.R + 0.8f) continue;
                Wreck(s, game, onReef: true);
                return;
            }
            if (s.Hull <= 0f)
            {
                Wreck(s, game, onReef: false);
                return;
            }
            TrailWake(s, dt, game);
        }

        void TrailWake(Ship s, float dt, Game game)
        {
            s.Wake -= dt;
            if (s.Wake > 0f) return;
            s.Wake = 0.08f;
            float sin = Mathf.Sin(s.Heading), cos = Mathf.Cos(s.Heading), bx = s.X - sin * 2.1f, bz = s.Z + cos * 2.1f;
            var stern = new Vector3(bx, Waves.Height(bx, bz, game.Time, game.Storm) + 0.15f, bz);
            for (int side = -1; side <= 1; side += 2)
            {
                var outward = new Vector3(cos, 0f, sin) * (side * 0.5f);
                fx.Spray.Emit(stern + outward, outward * 0.6f + Vector3.up * 0.05f, new Vector3(0.07f, 0.08f, 0.09f), new Puff(2.6f, 0.8f, grow: 0.7f, alpha: 0.8f));
            }
        }

        void Wreck(Ship s, Game game, bool onReef)
        {
            (s.State, s.SinkTime) = (ShipState.Sunk, 0f);
            var at = new Vector3(s.X, Waves.Height(s.X, s.Z, game.Time, game.Storm), s.Z);
            fx.Sparks.Burst(at + Vector3.up * 0.8f, 26, 6f, new Vector3(0.35f, 0.22f, 0.12f), new Puff(1.6f, 0.35f, gravity: 9f, drag: 0.6f, up: 1.4f));
            fx.Spray.Burst(at + Vector3.up * 0.3f, 30, 5f, new Vector3(0.4f, 0.45f, 0.5f), new Puff(1.4f, 0.8f, gravity: 6f, drag: 1f, up: 1.6f, grow: 0.6f));
            if (!s.Ambient) game.OnShipLost(onReef);
        }

        static void Dock(Ship s, float dt)
        {
            s.Fade -= dt * 0.55f;
            float k = s.Lantern = Mathf.Max(0f, s.Fade);
            s.X += Mathf.Sin(s.Heading) * dt * 0.8f * k;
            s.Z -= Mathf.Cos(s.Heading) * dt * 0.8f * k;
        }

        void Sink(Ship s, float dt, Game game)
        {
            s.SinkTime += dt;
            s.Lantern = Mathf.Max(0f, 1f - s.SinkTime * 0.8f);
            if (Random.value < dt * 14f)
                fx.Spray.Emit(new Vector3(s.X + Random.Range(-1f, 1f), Waves.Height(s.X, s.Z, game.Time, game.Storm), s.Z + Random.Range(-1f, 1f)), Vector3.up * 1.2f, new Vector3(0.12f, 0.14f, 0.16f), new Puff(0.9f, 0.35f));
            if (s.SinkTime > 3.6f) s.Fade = 0f;
        }

        void Pose(Ship s, Game game)
        {
            float sin = Mathf.Sin(s.Heading), cos = Mathf.Cos(s.Heading);
            float Swell(float ahead, float starboard) => Waves.Height(s.X + sin * ahead + cos * starboard, s.Z - cos * ahead + sin * starboard, game.Time, game.Storm);
            float sunk = s.State == ShipState.Sunk ? s.SinkTime : 0f;
            float pitch = Mathf.Atan2(Swell(1.8f, 0f) - Swell(-1.8f, 0f), 3.6f) + sunk * 0.22f;
            float roll = Mathf.Atan2(Swell(0f, 0.8f) - Swell(0f, -0.8f), 1.6f) * 0.8f + sunk * 0.12f;
            var turn = Sea.Turn(pitch, -s.Heading, roll);
            s.Body.SetLocalPositionAndRotation(Sea.ToUnity(s.X, Swell(0f, 0f) - 0.1f - sunk * sunk * 0.35f, s.Z), turn);

            // a lost ship's lantern gutters
            float flicker = s.Alive && s.Lost ? 0.35f + 0.65f * Mathf.Max(0f, Mathf.Sin(s.Age * 13f + s.Seed * 40f)) * Mathf.Max(0f, Mathf.Sin(s.Age * 3.1f)) : 1f;
            float lamp = s.LanternPower = s.Lantern * (0.3f + 0.7f * s.Sight) * flicker;
            block.Clear();
            block.SetFloat(OpacityId, Mathf.Clamp01(s.State == ShipState.Saved ? s.Fade : 1f));
            s.HullMesh.SetPropertyBlock(block);
            s.SailMesh.SetPropertyBlock(block);
            block.Clear();
            block.SetVector(TintId, Tone.Lantern * (3.2f * (0.25f + lamp)));
            s.Bulb.SetPropertyBlock(block);
            fx.Halos.Add(Sea.ToUnity(s.Body.TransformPoint(Sea.ToUnity(LanternAt))), Vector2.one * 2.6f, Tone.Lantern * 1.6f, 0.9f * lamp);
        }
    }
}
