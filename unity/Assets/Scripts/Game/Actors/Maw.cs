using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>The Maw: a vast angler-thing that rises on every fifth night. Burn its lure to sink it.</summary>
    public sealed class Maw
    {
        enum Mood { Idle, Rising, Advancing, Holding, Lunging, Retreating, Dying }

        const float HoldTime = 32f, SinkTime = 4.5f;
        static readonly int StateId = Shader.PropertyToID("_State"), TintId = Shader.PropertyToID("_Tint");
        static readonly Vector3 LureCold = Tone.Linear("#a8f4ff"), LureHot = Tone.Linear("#ff8a3d"), LureGlow = Tone.Linear("#7fe8ff", 2.5f), LureLocal = new(0f, 7.6f, -11.2f);

        readonly Effects fx;
        readonly Transform body, jaw, lure;
        readonly List<MeshRenderer> flesh = new();
        readonly Material lureMaterial, gulletMaterial;
        readonly MaterialPropertyBlock block = new();
        readonly float seed = Random.value;
        Mood mood;
        float x, z, t, heading, lit, spit, hold, open;

        public float Hp { get; private set; }
        public float MaxHp { get; private set; } = 1f;
        public Vector3 LurePos { get; private set; }
        public bool Alive => mood != Mood.Idle && mood != Mood.Dying;

        public Maw(Look look, Transform parent, Effects fx)
        {
            this.fx = fx;
            body = new GameObject("The Maw").transform;
            body.SetParent(parent, false);
            jaw = new GameObject("Jaw").transform;
            jaw.SetParent(body, false);
            jaw.localPosition = Sea.ToUnity(0f, 1.3f, 5.6f);

            var skin = Gloam.Skin(look, "#5fe0ff", 0.7f, 0.15f);
            var bone = Look.Copy(look.painted, 0.55f, Tone.Linear("#cbbf9f"));
            void Flesh(string name, MeshDraft draft, Transform on, Vector3 at = default) => flesh.Add(Look.Place(name, draft.ToMesh(name), skin, on, Sea.ToUnity(at)));

            Flesh("Skull", Skull(), body);
            Flesh("Lower jaw", Solids.Sphere(1f, 32, 12, Mathf.PI / 2f, Mathf.PI / 2f).Scaled(5.7f, 2.4f, 7.1f).Moved(0f, 0f, -5.6f), jaw);
            foreach (var (at, size) in new[] { (13f, 1f), (21f, 0.75f) })
                Flesh("Hump", Solids.Torus(2.6f, 0.95f, 10, 22, Mathf.PI).TurnedY(Mathf.PI / 2f).Scaled(size, size, size), body, new Vector3(0f, -0.6f, at));
            var stalk = Solids.Curve(new Vector3[] { new(0f, 4.2f, -2f), new(0f, 8.2f, -4.5f), new(0f, 9.6f, -8.5f), new(0f, 8f, -11f) }, 24);
            Flesh("Stalk", Solids.Tube(stalk, 0.22f, 6), body);

            Look.Place("Upper teeth", Teeth(5.4f, 6.9f, 1.35f, true, 15).ToMesh("Upper teeth"), bone, body);
            Look.Place("Lower teeth", Teeth(5f, 6.4f, 0.1f, false, 14).Moved(0f, 0f, -5.6f).ToMesh("Lower teeth"), bone, jaw);
            gulletMaterial = Look.Unlit(look.painted, Vector3.one);
            Look.Place("Gullet", Solids.Sphere(1.8f, 16, 12).ToMesh("Gullet"), gulletMaterial, body, Sea.ToUnity(0f, 1f, -3f));
            lureMaterial = Look.Unlit(look.painted, Vector3.one);
            lure = Look.Place("Lure", Solids.Sphere(0.85f, 16, 12).ToMesh("Lure"), lureMaterial, body, Sea.ToUnity(LureLocal)).transform;
            body.gameObject.SetActive(false);
        }

        static MeshDraft Skull() => Solids.Sphere(1f, 32, 20).Deformed(p =>
        {
            float y = p.y < 0f ? p.y * 0.28f : p.y, ridge = Mathf.Sin(p.x * 9f) * 0.04f + Mathf.Sin(p.z * 7f + p.x * 3f) * 0.05f, z = p.z * 7.6f;
            y = y * 3.3f + ridge * 3f + 1.25f;
            if (z < -3f) y -= (z + 3f) * 0.12f;
            return new Vector3(p.x * 6.2f, y, z);
        }).Smoothed();

        static MeshDraft Teeth(float rx, float rz, float y, bool down, int count) => MeshDraft.Merge(Enumerable.Range(0, count).Select(i =>
        {
            float a = Mathf.PI * (0.12f + 0.76f * i / (count - 1)), len = 0.9f + Mathf.Sin(i * 2.7f) * 0.35f + (i % 3 == 0 ? 0.5f : 0f);
            return Solids.Cone(0.22f, len, 5).TurnedX(down ? Mathf.PI : 0f).Moved(-Mathf.Cos(a) * rx, y + (down ? -len : len) / 2f, -Mathf.Sin(a) * rz);
        }));

        public void Spawn(float atX, float atZ, int index)
        {
            (mood, x, z, t, lit, spit, hold, open) = (Mood.Rising, atX, atZ, 0f, 0f, BossDef.SpitEvery, 0f, 0f);
            Hp = MaxHp = BossDef.Hp + BossDef.HpPerBoss * index;
            heading = BeamMath.YawTo(x, z, Config.IslandX, Config.IslandZ);
            body.gameObject.SetActive(true);
        }

        public void Hide()
        {
            mood = Mood.Idle;
            body.gameObject.SetActive(false);
        }

        public void Step(float dt, Game game)
        {
            if (mood == Mood.Idle) return;
            t += dt;
            float distance = BeamMath.Hypot(x - Config.IslandX, z - Config.IslandZ), rise = 1f;
            bool gape = false;
            switch (mood)
            {
                case Mood.Rising:
                    rise = Mathf.Min(1f, t / 4f);
                    if (Random.value < dt * 40f) Splash(7f);
                    if (rise >= 1f) mood = Mood.Advancing;
                    break;
                case Mood.Advancing:
                    Close(BossDef.Speed, distance, dt);
                    if (distance <= BossDef.StopAt) mood = Mood.Holding;
                    break;
                case Mood.Holding:
                    gape = Hold(dt, game);
                    break;
                case Mood.Lunging:
                    gape = true;
                    Close(2.6f, distance, dt);
                    if (distance >= 15f) break;
                    mood = Mood.Retreating;
                    game.OnMawBite();
                    break;
                case Mood.Retreating:
                    Close(-3.2f, distance, dt);
                    if (distance >= BossDef.StopAt + 8f) (mood, hold) = (Mood.Holding, 0f);
                    break;
                case Mood.Dying:
                    rise = Mathf.Max(0f, 1f - t / SinkTime);
                    if (Random.value < dt * 50f) Embers(Sea.ToUnity(body.position));
                    if (t > SinkTime) Hide();
                    break;
            }
            open += ((gape ? 1f : 0f) - open) * Mathf.Min(1f, dt * 3f);
            Place(game, rise);
            if (Alive) TakeDamage(dt, game);
            Paint();
        }

        void Close(float speed, float distance, float dt)
        {
            float k = speed * dt / Mathf.Max(distance, 0.001f);
            x += (Config.IslandX - x) * k;
            z += (Config.IslandZ - z) * k;
        }

        /// <summary>Keeps its distance and spits wisps, then loses patience. Returns whether the jaw should gape.</summary>
        bool Hold(float dt, Game game)
        {
            hold += dt;
            spit -= dt;
            bool gape = spit < 1.2f;
            if (spit <= 0f)
            {
                spit = BossDef.SpitEvery;
                game.OnMawSpit(Sea.ToUnity(body.TransformPoint(Sea.ToUnity(0f, 1f, -9f))), 2 + Mathf.Min(3, game.Night / 5));
            }
            if (hold <= HoldTime) return gape;
            mood = Mood.Lunging;
            game.OnMawRoar();
            return gape;
        }

        void Place(Game game, float rise)
        {
            float sea = Waves.Height(x, z, game.Time, game.Storm);
            body.SetPositionAndRotation(Sea.ToUnity(x, sea * 0.5f - 9f * (1f - rise) + Mathf.Sin(t * 0.7f) * 0.4f, z),
                Sea.Turn(Mathf.Sin(t * 0.5f) * 0.03f, -heading + Mathf.Sin(t * 0.3f) * 0.05f, Mathf.Sin(t * 0.6f) * 0.04f));
            jaw.localRotation = Sea.Turn(open * 0.55f + Mathf.Sin(t * 1.3f) * 0.03f, 0f, 0f);
            LurePos = Sea.ToUnity(body.TransformPoint(Sea.ToUnity(LureLocal)));
            lure.localPosition = Sea.ToUnity(LureLocal + Vector3.up * (Mathf.Sin(t * 1.7f) * 0.3f));
        }

        void TakeDamage(float dt, Game game)
        {
            float beam = game.LightAt(LurePos.x, LurePos.z, 2.8f), flare = game.Flares.DamageAt(LurePos.x, LurePos.z).dps;
            bool burning = beam > 0f || flare > 0f;
            lit += ((burning ? 1f : 0f) - lit) * Mathf.Min(1f, dt * 6f);
            if (!burning) return;
            Hp -= (beam * game.Stats.Dps + flare) * dt;
            game.Burning += beam * 2f;
            if (Random.value < dt * 25f) Embers(LurePos);
            if (Hp > 0f) return;
            (mood, t) = (Mood.Dying, 0f);
            game.OnMawSlain(LurePos);
        }

        void Paint()
        {
            if (mood == Mood.Idle) return;
            float pulse = 0.75f + 0.25f * Mathf.Sin(t * 3.1f);
            lureMaterial.SetVector(TintId, Vector3.Lerp(LureCold, LureHot, lit) * (4f * pulse));
            gulletMaterial.SetVector(TintId, new Vector3(0.25f, 1.2f, 2.2f) * (0.25f + open * 1.6f * pulse));
            fx.Halos.Add(LurePos, Vector2.one * (8f + lit * 6f + pulse * 2f), LureGlow, 0.9f);
            bool dying = mood == Mood.Dying;
            block.SetVector(StateId, new Vector4(1f - Mathf.Max(0f, Hp) / MaxHp, dying ? 1f : lit * 0.6f, seed, dying ? Mathf.Max(0f, 1f - t / SinkTime) : 1f));
            foreach (var part in flesh) part.SetPropertyBlock(block);
        }

        void Splash(float spread)
        {
            float a = Random.value * Mathf.PI * 2f, r = Random.value * spread;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            fx.Spray.Emit(new Vector3(x, 0.5f, z) + dir * r, dir * 2f + Vector3.up * Random.Range(6f, 11f), new Vector3(0.25f, 0.3f, 0.35f), new Puff(1.4f, 1.4f, gravity: 9f, grow: 1f));
        }

        void Embers(Vector3 at) => fx.Sparks.Emit(at + new Vector3(Random.Range(-3f, 3f), Random.Range(2f, 6f), Random.Range(-3f, 3f)),
            new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(2f, 5f), Random.Range(-1.5f, 1.5f)), new Vector3(3f, 1.2f, 0.35f), new Puff(1.5f, 0.5f, gravity: -0.5f, drag: 0.5f));
    }
}
