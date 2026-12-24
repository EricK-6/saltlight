using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>What the actors report, and what it costs or earns.</summary>
    public sealed partial class Game
    {
        static readonly Vector3 Ember = new(3.2f, 1.1f, 0.3f), SmokeTint = new(0.02f, 0.02f, 0.025f), HomeLight = new(2.6f, 1.6f, 0.6f);

        void Earn(int salt, int score)
        {
            Salt += salt;
            Score += score;
            report.SaltEarned += salt;
        }

        void CountShipHome()
        {
            report.Saved++;
            TotalShips++;
            Earn(ShipDef.Salt + 2 * Night, ShipDef.Score * Night);
        }

        void BreakDawn()
        {
            Enter(GameState.Dawning);
            DawnHeld = false;
            for (int home = w.Fleet.BringHome(); home > 0; home--) CountShipHome();
            w.Gloam.Banish(this);
            Earn(15 + 5 * Night + Mathf.FloorToInt(Flame / 5f), 50 * Night + Mathf.FloorToInt(Flame + 0.5f) * 2);
            report.FlameEnd = Flame;
            w.Sound.Play(Cue.Dawn);
            w.Sound.SetMood(isDawn: true);
            HideWatch();
            w.Ui.Toast("Dawn.", 3f);
        }

        void HurtFlame(float damage, bool big)
        {
            if (State != GameState.Playing) return;
            Flame = Mathf.Max(0f, Flame - damage);
            report.FlameEnd = Flame;
            hurt = Mathf.Min(1f, hurt + (big ? 0.8f : 0.45f));
            w.Ui.Hurt();
            w.Rig.Shake(big ? 0.5f : 0.25f);
            if (Flame <= 0f) GoDark();
        }

        void GoDark()
        {
            Enter(GameState.Dying);
            w.Sound.Play(Cue.Lose);
            HideWatch();
            w.Ui.ClearToast();
            bool newBest = Score > best.Score || Night > best.Night;
            final = new FinalReport(Night, TotalShips, TotalBurned, Score, newBest);
            if (!newBest) return;
            best = new BestWatch(Mathf.Max(Night, best.Night), Mathf.Max(Score, best.Score));
            Settings.SaveBest(best);
        }

        public void OnShipSaved(Ship s)
        {
            // a ship can dock in the same frame the flame dies; the watch is over by then
            if (State != GameState.Playing) return;
            CountShipHome();
            w.Sound.Play(Cue.Bell, pitch: Random.Range(0.94f, 1.06f));
            w.Fx.Sparks.Burst(new Vector3(s.X, 2f, s.Z), 30, 4f, HomeLight, new Puff(2f, 0.3f, gravity: -1.5f, drag: 1.4f, up: 2f));
            Hint("saved", "A ship made harbour. Each one pays salt for the tower at dawn.");
        }

        public void OnShipLost(bool onReef)
        {
            report.Lost++;
            w.Sound.Play(Cue.Wreck);
            HurtFlame(ShipDef.LossFlame, big: false);
            if (onReef) Hint("wreck", "A ship drifted onto the rocks. Ships in the dark cannot steer.", threat: true);
            else Hint("dragged", "The Gloam dragged a ship under. Light seized ships to burn the shadows off.", threat: true);
        }

        public void OnShadeGone(Shade s, bool rewarded)
        {
            float size = s.Kind == ShadeKind.Brute ? 2.2f : s.Kind == ShadeKind.Flicker ? 1.1f : 1f;
            var at = new Vector3(s.X, s.Y, s.Z);
            if (rewarded)
            {
                report.Burned++;
                TotalBurned++;
                Earn(s.Def.Salt, s.Def.Score);
                w.Fx.Sparks.Burst(at + Vector3.up * (0.5f * size), Mathf.RoundToInt(18f * size), 5f * size, Ember, new Puff(1.3f, 0.32f, gravity: -1.2f, drag: 1.2f, up: 1.2f));
                w.Fx.Glow.Emit(at + Vector3.up * 0.5f, Vector3.zero, new Vector3(1.6f, 0.55f, 0.15f), new Puff(0.35f, 4f * size, grow: 10f));
                w.Sound.Kill(size);
            }
            w.Fx.Smoke.Burst(at + Vector3.up * 0.4f, Mathf.RoundToInt(6f * size), 1.2f, SmokeTint, new Puff(2.4f, 1.6f * size, grow: 1.2f, alpha: 0.55f, drag: 0.8f, gravity: -0.6f));
        }

        public void OnIslandStruck(Shade s)
        {
            w.Sound.Play(Cue.Hit);
            HurtFlame(s.Def.Damage, s.Kind == ShadeKind.Brute);
            Hint("struck", "The Gloam reached the tower. Burn it before it lands.", threat: true);
        }

        public void OnLatch()
        {
            w.Sound.Play(Cue.Latch);
            Hint("latch", "A wisp has seized a ship. Light the ship to burn it off.", threat: true);
        }

        public void OnMawSpit(Vector3 mouth, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = Random.value * Mathf.PI * 2f, x = mouth.x + Mathf.Cos(a) * 2.5f, z = mouth.z + Mathf.Sin(a) * 2.5f;
                w.Gloam.Spawn(ShadeKind.Wisp, x, z, BeamMath.YawTo(x, z, Config.IslandX, Config.IslandZ));
            }
            w.Sound.Kill(0.7f);
        }

        public void OnMawRoar()
        {
            w.Sound.Play(Cue.Roar);
            w.Rig.Shake(0.6f);
            w.Ui.Toast("The Maw is coming for the tower.", 3f, threat: true);
        }

        public void OnMawBite()
        {
            w.Sound.Play(Cue.Roar);
            w.Sound.Play(Cue.Hit);
            HurtFlame(BossDef.Damage, big: true);
            w.Rig.Shake(1f);
        }

        public void OnMawSlain(Vector3 lure)
        {
            report.BossSlain = true;
            Earn(BossDef.Salt, BossDef.Score);
            w.Sound.Kill(4f);
            w.Rig.Shake(0.8f);
            w.Fx.Sparks.Burst(lure, 120, 12f, Ember, new Puff(2.2f, 0.5f, gravity: 2f, drag: 0.8f));
            w.Fx.Glow.Emit(lure, Vector3.zero, new Vector3(2f, 1.2f, 0.5f), new Puff(0.8f, 12f, grow: 30f));
            w.Ui.Toast("The Maw sinks. Dawn can come.", 4f);
        }
    }
}
