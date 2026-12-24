using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>One night of play: the lamp, the tools and what the sea sends.</summary>
    public sealed partial class Game
    {
        const float FocusDps = 2.2f, FocusNarrow = 0.62f, ReachRate = 90f;

        int shipIndex, shadeIndex;
        bool bossSpawned, focusing;
        float beamDps, twinPower, cursorX, cursorZ = -40f;

        public float BeamPower { get; private set; } = 1f;
        /// <summary>How much Gloam the beams touched this frame; the actors add to it, the sizzle follows it.</summary>
        public float Burning { get; set; }
        public int FlareCharges { get; private set; }
        public float FlareTimer { get; private set; }
        public float HornWait { get; private set; }
        public bool DawnHeld { get; private set; }
        public float ShadeSpeed { get; private set; } = 1f;
        public float ShipSpeed { get; private set; } = 1f;
        public float SightDecay { get; private set; } = 1f;

        internal void StartNight(int n)
        {
            Night = n;
            Plan = Director.PlanNight(n, seed + n * 7919L);
            NightTime = 0f;
            shipIndex = shadeIndex = 0;
            bossSpawned = DawnHeld = false;
            report = new NightReport { Night = n, Total = Plan.Ships.Count, FlameStart = Flame, FlameEnd = Flame };
            FlareCharges = Stats.MaxFlares;
            FlareTimer = HornWait = 0f;
            ShadeSpeed = Mathf.Min(1.7f, 1f + 0.05f * (n - 1));
            ShipSpeed = Mathf.Min(1.25f, 1f + 0.02f * (n - 1));
            SightDecay = Mathf.Min(1.8f, 1f + 0.06f * (n - 1));
            w.Gloam.Toughness = Director.ShadeToughness(n);
            w.Sky.Frequency = 0.8f + 0.1f * n;
            w.Sound.SetMood(isDawn: false);
            w.Fleet.Clear();
            Enter(GameState.Playing);
            w.Input.Clear();
            w.Ui.SetHud(true);
            w.Ui.SetPlaying(true);
            string turn = w.Input.IsTouch ? "Drag to turn the lamp." : "Move the mouse to turn the lamp.";
            w.Ui.Toast(n == 1 ? $"Night falls. {turn}" : $"Night {n}. The storm is building.", 4f);
        }

        void Play(float dt)
        {
            NightTime += dt;
            aim = BeamMath.StepAim(aim, AimTarget(), dt, Stats.TurnRate, ReachRate);
            heat = BeamMath.StepHeat(heat, w.Input.Focus, dt, Stats.HeatCap, Stats.CoolRate);
            focusing = heat.Focus;
            if (heat.Tripped)
            {
                w.Sound.Play(Cue.Overheat);
                Hint("overheat", "The lamp overheated. It needs a moment before it can focus again.");
            }
            float power = Overheated ? 0.42f + 0.08f * Mathf.Sin(Time * 40f) : 1f;
            if (Flame < 30f && Mathf.Sin(Time * 17.3f) * Mathf.Sin(Time * 5.1f) > 0.82f) power *= 0.35f; // a failing flame gutters
            SetBeams(power, Stats.TwinPower, dt);
            beamDps = power * (focusing ? FocusDps : 1f);
            if (Overheated && Random.value < dt * 20f)
                w.Fx.Smoke.Emit(Beam.Lamp + Vector3.up, new Vector3(Random.Range(-0.4f, 0.4f), 1.6f, Random.Range(-0.4f, 0.4f)), new Vector3(0.5f, 0.5f, 0.52f), new Puff(2f, 1.4f, grow: 1.6f, alpha: 0.25f));
            StepFlares(dt);
            StepHorn(dt);
            SpawnDue();
            TeachFirstNight();
            if (NightTime < Plan.Duration) return;
            if (!w.Maw.Alive)
            {
                BreakDawn();
                return;
            }
            NightTime = (float)Plan.Duration;
            DawnHeld = true;
        }

        // ---- light ----------------------------------------------------------------

        /// <summary>Total burning power of the beams at (x, z), padded by the target's size.</summary>
        public float LightAt(float x, float z, float pad = 0f) =>
            (beamDps > 0.05f && w.Beam.Pool.Contains(x, z, pad) ? beamDps : 0f) + (twinPower > 0.05f && w.Twin.Pool.Contains(x, z, pad) ? twinPower : 0f);

        void SetBeams(float power, float twin, float dt)
        {
            float r = BeamMath.PoolRadius(aim.Dist, Stats.Spread) * (focusing ? FocusNarrow : 1f);
            BeamPower = power;
            w.Beam.Set(aim.Yaw, aim.Dist, r, power * (focusing ? 1.35f : 1f), w.Rig.Eye, w.Lights, w.Fx);
            twinPower = twin;
            float d = 55f + Mathf.Sin(Time * 0.17f) * 22f;
            if (twin > 0f) twinYaw = BeamMath.WrapAngle(twinYaw + dt * 0.5f);
            w.Twin.Set(twinYaw, d, BeamMath.PoolRadius(d, Stats.Spread) * 0.9f, twin, w.Rig.Eye, w.Lights, w.Fx);
        }

        /// <summary>Where the pointer asks the lamp to look; past the horizon it means "that way, as far as you can".</summary>
        Aim AimTarget()
        {
            var ndc = w.Input.Ndc;
            var view = w.Rig.Current;
            var far = view.Direction(ndc.x, ndc.y) * 1000f;
            var (x, z) = view.Ground(ndc.x, ndc.y, 900f) ?? (Config.LampX + far.x, Config.LampZ + far.z);
            float dist = Mathf.Clamp(BeamMath.Hypot(x - Config.LampX, z - Config.LampZ), Config.RangeMin, Config.RangeMax), yaw = BeamMath.YawTo(Config.LampX, Config.LampZ, x, z);
            (cursorX, cursorZ) = (Config.LampX + Mathf.Sin(yaw) * dist, Config.LampZ - Mathf.Cos(yaw) * dist);
            return new Aim(yaw, dist);
        }

        // ---- tools ----------------------------------------------------------------

        void StepFlares(float dt)
        {
            FlareTimer = FlareCharges < Stats.MaxFlares ? FlareTimer + dt : 0f;
            if (FlareTimer >= Stats.FlareRecharge) (FlareTimer, FlareCharges) = (0f, FlareCharges + 1);
            if (!w.Input.TakeFlare()) return;
            if (FlareCharges > 0 && w.Flares.Launch(cursorX, cursorZ))
            {
                FlareCharges--;
                w.Sound.Play(Cue.FlareLaunch);
            }
            else Hint("noflare", "No flares left. The rack restocks over time.");
        }

        void StepHorn(float dt)
        {
            HornWait = Mathf.Max(0f, HornWait - dt);
            if (!w.Input.TakeHorn()) return;
            if (!Stats.Horn) Hint("nohorn", "The foghorn can be bought at dawn.");
            else if (HornWait <= 0f) BlowHorn();
        }

        void BlowHorn()
        {
            HornWait = Stats.HornCooldown;
            w.Gloam.Repel(Config.IslandX, Config.IslandZ, Stats.HornRadius, HornDef.Push, HornDef.Stun);
            w.Fleet.Call(HornDef.Sight);
            w.Sound.Play(Cue.Horn);
            w.Rig.Shake(0.35f);
            const int puffs = 90;
            for (int i = 0; i < puffs; i++)
            {
                float a = i / (float)puffs * Mathf.PI * 2f, c = Mathf.Cos(a), s = Mathf.Sin(a);
                w.Fx.Spray.Emit(new Vector3(c * 10f, 0.6f, s * 9f), new Vector3(c * 20f, 0.4f, s * 20f), new Vector3(0.55f, 0.65f, 0.75f), new Puff(1.4f, 1.2f, drag: 1.1f, grow: 1.5f));
            }
        }

        // ---- what the sea sends -----------------------------------------------------

        (float x, float z) ShipPoint(float u)
        {
            for (int k = 0; k < 6; k++)
            {
                if (w.Rig.Layout.Ground(Mathf.Lerp(-0.8f, 0.8f, (u + k * 0.17f) % 1f), 0.5f) is not { } p) continue;
                var c = InRange(p);
                bool clear = true;
                foreach (var r in Reefs) clear &= r.DistanceTo(c.x, c.z) > r.R + 5f;
                if (clear) return c;
            }
            return InRange(w.Rig.Layout.Ground(0f, 0.5f) ?? (0f, -90f));
        }

        /// <summary>Most of the Gloam rises along the horizon, some from the sides, a little from open water nearer in.</summary>
        (float x, float z) ShadePoint(float u, float v)
        {
            var view = w.Rig.Layout;
            var found = v < 0.62f ? view.Ground(Mathf.Lerp(-0.86f, 0.86f, u), 0.47f + v * 0.13f)
                : v < 0.86f ? view.Ground(u < 0.5f ? -0.95f : 0.95f, Mathf.Lerp(0f, 0.42f, u * 7.3f % 1f))
                : view.Ground(Mathf.Lerp(-0.7f, 0.7f, u), Mathf.Lerp(0.1f, 0.36f, u * 13.7f % 1f));
            const float nearest = 32f;
            var (x, z) = InRange(found ?? (0f, -80f));
            float d = Mathf.Max(BeamMath.Hypot(x, z), 0.001f);
            return d < nearest ? (x / d * nearest, z / d * nearest) : (x, z);
        }

        void SpawnDue()
        {
            while (shipIndex < Plan.Ships.Count && Plan.Ships[shipIndex].T <= NightTime)
            {
                var p = ShipPoint((float)Plan.Ships[shipIndex++].U);
                w.Fleet.Spawn(p.x, p.z);
                Hint("ship", "A ship is coming in. Keep it in the light so it can find the harbour.");
            }
            while (shadeIndex < Plan.Shades.Count && Plan.Shades[shadeIndex].T <= NightTime) SpawnPack(Plan.Shades[shadeIndex++]);
            if (Plan.BossAt is { } at && !bossSpawned && NightTime >= at) SpawnMaw();
        }

        void SpawnMaw()
        {
            bossSpawned = true;
            var p = InRange(w.Rig.Layout.Ground(0.15f, 0.5f) ?? (10f, -95f), Config.RangeMax - 20f);
            w.Maw.Spawn(p.x, p.z, Night / 5 - 1);
            w.Sound.Play(Cue.Roar);
            w.Rig.Shake(0.4f);
            w.Ui.Toast("Something vast is rising beyond the fog. Burn its lure.", 5f, threat: true);
        }

        void SpawnPack(ShadeEvent e)
        {
            var at = ShadePoint((float)e.U, (float)e.V);
            for (int i = 0; i < e.Count; i++)
            {
                float a = i / (float)e.Count * Mathf.PI * 2f + (float)e.U * 6f, r = e.Count > 1 ? 2.5f + i * 0.6f : 0f, x = at.x + Mathf.Cos(a) * r, z = at.z + Mathf.Sin(a) * r;
                w.Gloam.Spawn(e.Kind, x, z, BeamMath.YawTo(x, z, Config.IslandX, Config.IslandZ));
                w.Fx.Spray.Burst(new Vector3(x, 0.2f, z), 8, 3f, new Vector3(0.05f, 0.08f, 0.1f), new Puff(1f, 0.9f, gravity: 5f, up: 1.5f));
            }
            if (e.Kind == ShadeKind.Wisp) Hint("wisp", "The Gloam is rising. Hold the light on a shadow until it burns.", threat: true);
            else if (e.Kind == ShadeKind.Brute) Hint("brute", "A brute is wading for the tower. Light slows it, but it takes a long burn.", threat: true);
            else Hint("flicker", "Flickers dart out of the beam. Catch them with a flare.", threat: true);
        }

        void TeachFirstNight()
        {
            if (Night != 1) return;
            bool touch = w.Input.IsTouch;
            if (NightTime > 24f) Hint("focus", touch ? "Hold Focus for a narrow beam that burns hotter. Watch the heat." : "Hold the mouse button to focus the beam. It burns hotter, but watch the heat.");
            if (NightTime > 42f) Hint("flare", touch ? "Tap Flare to fire a flare where you aim." : "Press Space or right-click to fire a flare where you aim.");
        }
    }
}
