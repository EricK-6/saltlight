using Saltlight.Logic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Saltlight
{
    /// <summary>Boot, wiring, settings and the frame loop. The only MonoBehaviour in the game.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SaltlightApp : MonoBehaviour
    {
        const float MaxDt = 1f / 20f;

        [SerializeField] internal Look look;
        [SerializeField] internal Camera view;
        [SerializeField] internal InputActionAsset actions;

        readonly AdaptiveResolution resolution = new();
        World w;
        Game game;
        Settings settings;
        UniversalRenderPipelineAsset pipeline;
        PanelSettings panel;
        Screens panelBack = Screens.Title;
        Vector2Int screen;

        internal Game Game => game;
        internal World World => w;

        void Start()
        {
            settings = Settings.Load();
            pipeline = Instantiate((UniversalRenderPipelineAsset)QualitySettings.renderPipeline); // tuned at run time, so work on a copy
            resolution.Attach(pipeline);
            Build();
            Wire();
            Apply(settings);
            w.Ui.Show(Screens.Title);
        }

        void Build()
        {
            var document = GetComponent<UIDocument>();
            panel = document.panelSettings = Instantiate(document.panelSettings); // scaled at run time, so work on a copy
            w = new World { Env = new Environment(), Lights = new Lights(), Rig = new Rig(view) };
            FitScreen();
            w.Fx = new Effects(look);
            w.Ocean = new Ocean(look, transform, settings.HighQuality ? 256 : 176);
            w.Sky = new Sky(look, transform);
            w.Rain = new Rain(look, transform);
            w.Island = new Island(look, transform);
            w.Rocks = new ReefRocks(look, transform);
            w.Beam = new Beam(look.cone, Tone.Beam, 0, glare: true);
            w.Twin = new Beam(look.cone, Tone.Twin, 1, glare: false);
            w.Flares = new Flares(w.Fx);
            w.Fleet = new Fleet(look, transform, w.Fx);
            w.Gloam = new Gloam(look);
            w.Maw = new Maw(look, transform, w.Fx);
            w.Sound = new Sound(transform);
            w.Ui = new Ui(document.rootVisualElement);
            w.Input = new Controls(actions, w.Ui.OverTouchButton);
            game = new Game(w);
        }

        void Wire()
        {
            var (ui, sound) = (w.Ui, w.Sound);
            void On(string button, System.Action act) => ui.OnClick(button, () =>
            {
                sound.Play(Cue.Click);
                act();
            });
            void Open(Screens screen)
            {
                panelBack = ui.Current;
                ui.Show(screen);
            }
            On("btn-start", () =>
            {
                sound.Begin();
                game.NewRun();
            });
            On("btn-howto", () => Open(Screens.HowTo));
            On("btn-settings", () => Open(Screens.Settings));
            On("btn-pause-settings", () => Open(Screens.Settings));
            On("btn-resume", game.Resume);
            On("btn-quit", game.QuitToTitle);
            On("btn-next", game.ContinueNight);
            On("btn-again", game.NewRun);
            On("btn-menu", game.QuitToTitle);
            ui.OnBack(() =>
            {
                sound.Play(Cue.Click);
                ui.Show(panelBack);
            });
            ui.OnHold("t-focus", () => w.Input.TouchFocus = true, () => w.Input.TouchFocus = false);
            ui.OnHold("t-flare", w.Input.PressFlare, null);
            ui.OnHold("t-horn", w.Input.PressHorn, null);
            On("t-pause", TogglePause);
            ui.BindSettings(settings, Apply);
            w.Sky.Struck += (distance, peak) => sound.Play(Cue.Thunder, peak / Sound.LoudestThunder, delay: Mathf.Min(3.5f, distance / 160f));
            w.Input.Paused += TogglePause;
            w.Input.Muted += () =>
            {
                bool muted = sound.ToggleMute();
                if (game.State == GameState.Playing) ui.Toast(muted ? "Sound off." : "Sound on.", 1.5f);
            };
        }

        void TogglePause()
        {
            if (game.Pause()) return;
            if (w.Ui.Current == Screens.Pause) game.Resume();
            else if (w.Ui.Current is Screens.HowTo or Screens.Settings) w.Ui.Show(panelBack);
        }

        void Apply(Settings s)
        {
            settings = s;
            w.Sound.Volume = s.Volume;
            w.Sky.FlashScale = s.SoftFlash ? 0.3f : 1f;
            (Film.Grain, Film.Bloom) = s.HighQuality ? (0.045f, 0.85f) : (0f, 0.7f);
            FitResolution();
            s.Save();
        }

        /// <summary>At most two pixels per layout pixel, or one on low. Dense screens cost the most to smooth and need it least.</summary>
        void FitResolution()
        {
            float ratio = PixelRatio, drawn = Mathf.Min(ratio, settings.HighQuality ? 2f : 1f);
            pipeline.msaaSampleCount = drawn >= 1.5f ? 1 : 4;
            resolution.BaseScale = drawn / ratio;
        }

        /// <summary>Device pixels per layout pixel, like a browser's devicePixelRatio.</summary>
        static float PixelRatio
        {
            get
            {
                if (Screen.dpi <= 0f) return 1f;
                return Application.platform == RuntimePlatform.WebGLPlayer ? Mathf.Max(0.5f, Screen.dpi / 96f) : Mathf.Clamp(Mathf.Round(Screen.dpi / 110f), 1f, 3f);
            }
        }

        void FitScreen()
        {
            var now = new Vector2Int(Screen.width, Screen.height);
            if (now == screen || now.x <= 0 || now.y <= 0) return;
            screen = now;
            w.Rig.Fit(now.x / (float)now.y);
            panel.scale = PixelRatio;
            FitResolution();
        }

        void Update()
        {
            FitScreen();
            w.Input.Step();
            if (game.State == GameState.Paused) return;
            float raw = Time.unscaledDeltaTime;
            Step(Mathf.Min(MaxDt, raw));
            resolution.Step(raw);
        }

        internal void Step(float dt)
        {
            w.Env.Time += dt;
            Film.Time += dt;
            w.Fx.Halos.Begin();
            w.Fx.Glare.Begin();
            w.Sky.Step(dt, w.Env);
            w.Rain.Step(dt);
            game.Step(dt);
            PaintSky();
            w.Sound.SetStorm(1f - game.DawnK * 0.7f);
            w.Rig.Step(dt, game.State is not (GameState.Title or GameState.Over or GameState.Dawn), w.Input.Ndc, settings.Shake);
            w.Fx.Halos.End();
            w.Fx.Glare.End();
            w.Fx.Schedule(dt);

            bool playing = game.State == GameState.Playing;
            if (playing)
            {
                w.Ui.Hud(game);
                w.Ui.Markers(game.MarkerList());
                w.Ui.Reticle(w.Input.Pixel, game.HeatFraction, game.Overheated);
            }
            w.Ui.SetTouch(playing && w.Input.IsTouch, game.Stats.Horn);
            w.Ui.Step(dt);
            w.Fx.Finish();
        }

        /// <summary>Blend the whole scene between night and dawn.</summary>
        void PaintSky()
        {
            float k = BeamMath.Smoothstep(0f, 1f, game.DawnK);
            var p = Palette.Blend(Palette.Night, Palette.Dawn, k);
            (w.Env.Dawn, w.Env.FogColor, w.Env.FogDensity) = (k, p.Fog, p.FogDensity);
            w.Env.Push();
            w.Sky.SetPalette(p);
            w.Ocean.SetSky(p);
            w.Lights.SetSky(p, k, w.Env.Flash, w.Sky.FlashDir);
            w.Lights.Push(Beam.Lamp);
            w.Rain.Show(Mathf.RoundToInt((settings.HighQuality ? Rain.MaxDrops : 2600) * (1f - game.DawnK * 0.85f)));
        }

        // drawn every frame, paused or not, or the sea would empty behind the pause screen
        void LateUpdate()
        {
            w.Beam.Draw();
            w.Twin.Draw();
            w.Gloam.Draw();
            w.Fx.Draw();
        }

        void OnApplicationFocus(bool focused)
        {
            if (game == null) return;
            if (!focused) w.Input.TouchFocus = false;
            if (!focused && !game.Pause()) w.Sound.SetPaused(true); // nothing to pause between nights, but the storm should still hush
            else if (focused && game.State != GameState.Paused) w.Sound.SetPaused(false);
        }

        void OnDestroy()
        {
            if (w == null) return;
            w.Input.Dispose();
            w.Sound.Dispose();
            w.Gloam.Dispose();
            w.Fx.Dispose();
            resolution.Dispose();
            Destroy(panel);
            UnityEngine.Cursor.visible = true;
        }
    }
}
