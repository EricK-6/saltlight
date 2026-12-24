using System.Collections.Generic;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    public enum GameState { Title, Intro, Playing, Paused, Dawning, Dawn, Nightfall, Dying, Over }

    /// <summary>Everything the rules act on.</summary>
    public sealed class World
    {
        public Environment Env;
        public Rig Rig;
        public Lights Lights;
        public Ocean Ocean;
        public Sky Sky;
        public Rain Rain;
        public Island Island;
        public ReefRocks Rocks;
        public Effects Fx;
        public Beam Beam, Twin;
        public Flares Flares;
        public Fleet Fleet;
        public Gloam Gloam;
        public Maw Maw;
        public Sound Sound;
        public Ui Ui;
        public Controls Input;
    }

    /// <summary>The rules of the watch: nights and dawns. Spawning and play are in Game.Night.cs, what the actors report in Game.Events.cs.</summary>
    public sealed partial class Game
    {
        const float DawnSeconds = 5f, NightfallSeconds = 3f, DyingSeconds = 3.4f, IntroSeconds = 2.3f;

        readonly World w;
        readonly HashSet<string> seen = new();
        NightReport report;
        FinalReport final;
        BestWatch best;
        Aim aim = new(0.3f, 62f);
        Heat heat;
        readonly List<Marker> markers = new();
        long seed;
        float phase, ambientTimer = 2f, hurt, twinYaw;

        public GameState State { get; private set; } = GameState.Title;
        public int Night { get; private set; }
        public float NightTime { get; private set; }
        public NightPlan Plan { get; private set; }
        public float Flame { get; private set; } = Config.FlameMax;
        public int Salt { get; private set; }
        public int Score { get; private set; }
        public int TotalShips { get; private set; }
        public int TotalBurned { get; private set; }
        public Levels Levels { get; private set; } = Levels.Zero;
        public Stats Stats { get; private set; } = new(Levels.Zero);
        public IReadOnlyList<Obstacle> Reefs { get; private set; } = System.Array.Empty<Obstacle>();
        /// <summary>Everything ships steer round: the reefs and the island.</summary>
        public IReadOnlyList<Obstacle> Obstacles { get; private set; } = System.Array.Empty<Obstacle>();
        /// <summary>0 at night, 1 at full dawn.</summary>
        public float DawnK { get; private set; }

        public float Time => w.Env.Time;
        public float Storm => w.Env.Storm;
        public Beam Beam => w.Beam;
        public Flares Flares => w.Flares;
        public Fleet Fleet => w.Fleet;
        public Maw Maw => w.Maw;
        public float HeatFraction => heat.Value / Stats.HeatCap;
        public bool Overheated => heat.Lock > 0f;

        public Game(World world)
        {
            w = world;
            best = Settings.LoadBest();
            w.Flares.Burst += () =>
            {
                w.Sound.Play(Cue.FlareBurst);
                w.Rig.Shake(0.12f);
            };
            seed = NewSeed();
            LayOutReefs();
            w.Ui.Best(best);
        }

        static long NewSeed() => Random.Range(0, 1_000_000_000);

        // ---- layout ---------------------------------------------------------------

        static (float x, float z) InRange((float x, float z) p, float max = Config.RangeMax - 12f)
        {
            float dx = p.x - Config.LampX, dz = p.z - Config.LampZ, d = BeamMath.Hypot(dx, dz);
            return d > max ? (Config.LampX + dx / d * max, Config.LampZ + dz / d * max) : p;
        }

        void LayOutReefs()
        {
            var rand = new Mulberry32(seed);
            var view = w.Rig.Layout;
            int count = Mathf.FloorToInt(8f + 4f * Mathf.Min(1f, w.Rig.Aspect / 1.6f) + 0.5f);
            Reefs = Logic.Reefs.Generate(rand, r =>
            {
                float nx = r.NextFloat() * 1.7f - 0.85f, ny = r.NextFloat() * 0.7f - 0.3f;
                return view.Ground(nx, ny) is { } p ? InRange(p, Config.RangeMax - 25f) : null;
            }, count, new Obstacle[] { new(Config.IslandX, Config.IslandZ, 16f), new(Config.HarborX, Config.HarborZ, 11f) });
            Obstacles = new List<Obstacle>(Reefs) { new(Config.IslandX, Config.IslandZ, 9.5f) };
            w.Rocks.Rebuild(Reefs, rand);
            w.Ocean.SetReefs(Reefs);
        }

        // ---- flow -----------------------------------------------------------------

        public void NewRun()
        {
            Levels = Levels.Zero;
            Stats = new Stats(Levels);
            Flame = Config.FlameMax;
            Salt = Score = TotalShips = TotalBurned = 0;
            seed = NewSeed();
            ClearSea();
            LayOutReefs();
            heat = default;
            DawnK = 0f;
            Enter(GameState.Intro);
            w.Ui.Show(Screens.None);
            w.Ui.SetHud(false);
        }

        void Enter(GameState state) => (State, phase) = (state, 0f);

        public void ContinueNight()
        {
            if (State != GameState.Dawn) return;
            Enter(GameState.Nightfall);
            w.Ui.Show(Screens.None);
            w.Sound.SetMood(isDawn: false);
        }

        public bool Pause()
        {
            if (State != GameState.Playing) return false;
            State = GameState.Paused;
            w.Sound.SetPaused(true);
            w.Ui.Show(Screens.Pause);
            w.Ui.SetPlaying(false);
            return true;
        }

        public void Resume()
        {
            if (State != GameState.Paused) return;
            State = GameState.Playing;
            w.Sound.SetPaused(false);
            w.Ui.Show(Screens.None);
            w.Input.Clear();
            w.Ui.SetPlaying(true);
        }

        public void QuitToTitle()
        {
            ClearSea();
            Enter(GameState.Title);
            DawnK = 0f;
            Flame = Config.FlameMax;
            w.Sound.SetPaused(false);
            w.Sound.SetMood(isDawn: false);
            HideWatch();
            w.Ui.ClearToast();
            w.Ui.Best(best);
            w.Ui.Show(Screens.Title);
        }

        void HideWatch()
        {
            w.Ui.SetHud(false);
            w.Ui.Markers(System.Array.Empty<Marker>());
            w.Ui.SetPlaying(false);
        }

        void ClearSea()
        {
            w.Fleet.Clear();
            w.Gloam.Clear();
            w.Flares.Clear();
            w.Maw.Hide();
        }

        public void BuyUpgrade(UpgradeId id)
        {
            var (ok, levels, salt) = Upgrades.Buy(Levels, Salt, id);
            if (!ok) return;
            (Levels, Salt, Stats) = (levels, salt, new Stats(levels));
            Bought();
        }

        public void MendTower()
        {
            int cost = Upgrades.RepairCost(Night);
            if (Flame >= Config.FlameMax || Salt < cost) return;
            Salt -= cost;
            Flame = Mathf.Min(Config.FlameMax, Flame + Upgrades.RepairAmount);
            Bought();
        }

        void Bought()
        {
            w.Sound.Play(Cue.Buy);
            w.Ui.Shop(this, BuyUpgrade, MendTower);
        }

        /// <summary>A tip shown once per session.</summary>
        void Hint(string key, string text, bool threat = false)
        {
            if (seen.Add(key)) w.Ui.Toast(text, 4.8f, threat);
        }

        // ---- per frame ------------------------------------------------------------

        public void Step(float dt)
        {
            Burning = 0f;
            float stormTarget = 1f;
            phase += dt;
            switch (State)
            {
                case GameState.Title:
                    Drift(dt, 1f);
                    break;
                case GameState.Dawn:
                    Drift(dt, 0.3f);
                    stormTarget = 0.45f;
                    break;
                case GameState.Over:
                    Drift(dt, 0f);
                    break;
                case GameState.Intro:
                    Drift(dt, 1f, ships: false);
                    if (phase > IntroSeconds) StartNight(1);
                    break;
                case GameState.Playing:
                    Play(dt);
                    stormTarget = StormAt(Night);
                    break;
                case GameState.Dawning:
                    DawnK = Mathf.Min(1f, phase / DawnSeconds);
                    Drift(dt, 1f - DawnK * 0.7f, ships: false);
                    stormTarget = 0.45f;
                    if (phase >= DawnSeconds + 0.6f) ShowDawn();
                    break;
                case GameState.Nightfall:
                    DawnK = Mathf.Max(0f, 1f - phase / NightfallSeconds);
                    Drift(dt, 1f - DawnK * 0.7f, ships: false);
                    stormTarget = StormAt(Night + 1);
                    if (phase >= NightfallSeconds) StartNight(Night + 1);
                    break;
                case GameState.Dying:
                    Die(dt);
                    break;
                default:
                    return;
            }
            w.Env.Storm += (stormTarget - w.Env.Storm) * Mathf.Min(1f, dt * 0.4f);
            w.Flares.Step(dt, w.Lights);
            w.Fleet.Step(dt, this);
            w.Gloam.Step(dt, this);
            w.Maw.Step(dt, this);
            hurt = Mathf.Max(0f, hurt - dt * 1.4f);
            SyncWorld();
            w.Sound.Intensity = State == GameState.Playing ? Mathf.Min(1f, w.Gloam.Shades.Count / 30f + Night * 0.05f) : 0.25f;
            w.Sound.Danger = State == GameState.Playing && Flame < 35f ? 1f : 0f;
            w.Sound.Step(dt, BeamPower, focusing, Burning);
        }

        static float StormAt(int night) => Mathf.Min(1.45f, 0.92f + 0.06f * night);

        /// <summary>The lamp turning on its own between nights, with the odd ship passing.</summary>
        void Drift(float dt, float power, bool ships = true)
        {
            aim = new Aim(BeamMath.WrapAngle(aim.Yaw + dt * 0.45f), 62f);
            focusing = false;
            SetBeams(power, 0f, dt);
            beamDps = 0f;
            if (!ships) return;
            ambientTimer -= dt;
            if (ambientTimer > 0f || w.Fleet.Ships.Count >= 3) return;
            var p = ShipPoint(Random.value);
            w.Fleet.Spawn(p.x, p.z, ambient: true);
            ambientTimer = 15f;
        }

        void ShowDawn()
        {
            Enter(GameState.Dawn);
            w.Ui.Dawn(report, this, BuyUpgrade, MendTower);
            w.Ui.Show(Screens.Dawn);
        }

        void Die(float dt)
        {
            float k = Mathf.Max(0f, 1f - phase / 2.2f);
            focusing = false;
            SetBeams(k * (Mathf.Sin(Time * 31f) > -0.3f ? 1f : 0.3f), 0f, dt);
            beamDps = 0f;
            if (phase <= DyingSeconds) return;
            Enter(GameState.Over);
            w.Gloam.Banish(this);
            w.Maw.Hide();
            w.Ui.Over(final, best);
            w.Ui.Show(Screens.Over);
        }

        void SyncWorld()
        {
            float lamp = Mathf.Min(1.2f, BeamPower);
            w.Ocean.ClearLanterns();
            w.Island.Step(lamp, DawnK, w.Lights, w.Ocean, w.Fx);
            foreach (var s in w.Fleet.Ships) w.Ocean.AddLantern(s.X + Mathf.Sin(s.Heading) * 1.9f, s.Z - Mathf.Cos(s.Heading) * 1.9f, s.LanternPower, 3f);
            w.Ocean.Push(w.Beam, w.Twin, w.Flares.Glints, lamp, 1f - DawnK * 0.8f);
            w.Rain.SetBeams(w.Beam, w.Twin);
            Film.Hurt = hurt;
        }

        /// <summary>Screen places of ships at sea, for their bearing markers.</summary>
        public List<Marker> MarkerList()
        {
            markers.Clear();
            foreach (var s in w.Fleet.Ships)
                if (s.Alive && !s.Ambient && w.Rig.Project(Sea.ToUnity(s.Body.position) + Vector3.up * 4.2f) is { } at) markers.Add(new Marker(at, s.Sight, s.Lost, s.Latched > 0));
            return markers;
        }
    }
}
