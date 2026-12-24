using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Saltlight.Logic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Saltlight.Tests
{
    /// <summary>Plays the real scene, faster than real time. Any error Unity logs also fails the test.</summary>
    public class WatchTests
    {
        const float Dt = 1f / 30f;

        SaltlightApp app;
        VisualElement root;
        BestWatch savedBest;

        Game Game => app.Game;
        World World => app.World;

        [UnitySetUp]
        public IEnumerator Load()
        {
            savedBest = Settings.LoadBest(); // the player's own record lives in the same place
            yield return SceneManager.LoadSceneAsync("Saltlight");
            yield return null;
            app = UnityEngine.Object.FindAnyObjectByType<SaltlightApp>();
            root = app.GetComponent<UIDocument>().rootVisualElement;
        }

        [TearDown]
        public void Restore() => Settings.SaveBest(savedBest);

        /// <summary>Run until something is true, or fail after so many game seconds.</summary>
        IEnumerator Until(Func<bool> done, float seconds, Action everyStep = null)
        {
            int steps = 0;
            for (float t = 0f; !done(); t += Dt)
            {
                Assert.That(t, Is.LessThan(seconds), $"still {Game.State}, night {Game.Night}, flame {Game.Flame}");
                everyStep?.Invoke();
                app.Step(Dt);
                if (++steps % 60 == 0) yield return null;
            }
        }

        void AimAt(float x, float z)
        {
            var p = World.Rig.Project(new Vector3(x, 0f, z));
            if (p is { } at) World.Input.AimAt(new Vector2(at.x * Screen.width, (1f - at.y) * Screen.height));
        }

        /// <summary>A plain but honest keeper: whatever is nearest the tower, then the darkest ship, then the Maw.</summary>
        void Keep()
        {
            var shade = World.Gloam.Shades.OrderBy(s => BeamMath.Hypot(s.X, s.Z)).FirstOrDefault();
            var ship = World.Fleet.Ships.Where(s => s.Alive && !s.Ambient).OrderBy(s => s.Sight).FirstOrDefault();
            if (shade != null && (ship == null || ship.Sight > 0.4f || BeamMath.Hypot(shade.X, shade.Z) < 30f)) AimAt(shade.X, shade.Z);
            else if (ship != null) AimAt(ship.X, ship.Z);
            else if (World.Maw.Alive) AimAt(World.Maw.LurePos.x, World.Maw.LurePos.z);
            if (World.Gloam.Shades.Count > 4) World.Input.PressFlare();
        }

        static void Click(Button b)
        {
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = b;
            b.SendEvent(e);
        }

        [UnityTest]
        public IEnumerator A_kept_watch_goes_from_title_through_dawn_to_the_second_night()
        {
            Assert.That(Game.State, Is.EqualTo(GameState.Title));
            Click(root.Q<Button>("btn-start"));
            yield return Until(() => Game.State == GameState.Playing, 5f);
            yield return Until(() => Game.State == GameState.Dawn, 120f, Keep);
            Assert.That(Game.Flame, Is.GreaterThan(0f));
            Assert.That(Game.Salt, Is.GreaterThan(0));
            Assert.That(World.Gloam.Shades, Is.Empty);

            var affordable = root.Query<Button>(className: "buy").ToList().First(b => b.enabledSelf);
            int salt = Game.Salt;
            Click(affordable);
            Assert.That(Game.Salt, Is.LessThan(salt));
            yield return null;
            Click(root.Q<Button>("btn-next"));
            yield return Until(() => Game.State == GameState.Playing, 5f);
            Assert.That(Game.Night, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator An_unlit_tower_goes_dark_and_can_try_again()
        {
            Game.NewRun();
            Game.StartNight(12);
            yield return Until(() => Game.State == GameState.Over, 200f, () => World.Input.AimAt(Vector2.zero));
            Assert.That(Game.Flame, Is.Zero);
            Assert.That(World.Maw.Alive, Is.False);
            yield return null;
            Click(root.Q<Button>("btn-again"));
            yield return Until(() => Game.State == GameState.Playing, 5f);
            Assert.That((Game.Night, Game.Flame, Game.Salt), Is.EqualTo((1, 100f, 0)));
        }

        [UnityTest]
        public IEnumerator The_maw_rises_on_the_fifth_night_and_burns_at_the_lure()
        {
            Game.NewRun();
            Game.StartNight(5);
            yield return Until(() => World.Maw.Alive, 120f, Keep);
            float hp = World.Maw.Hp;
            yield return Until(() => World.Maw.Hp < hp || Game.State != GameState.Playing, 60f, () => AimAt(World.Maw.LurePos.x, World.Maw.LurePos.z));
            Assert.That(World.Maw.Hp, Is.LessThan(hp));
        }

        [UnityTest]
        public IEnumerator Pausing_stops_the_night()
        {
            Game.NewRun();
            yield return Until(() => Game.State == GameState.Playing, 5f);
            Assert.That(Game.Pause());
            float t = Game.NightTime;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(Game.NightTime, Is.EqualTo(t));
            Click(root.Q<Button>("btn-resume"));
            Assert.That(Game.State, Is.EqualTo(GameState.Playing));
            Game.QuitToTitle();
            Assert.That(World.Ui.Current, Is.EqualTo(Screens.Title));
        }

        // ---- stills ------------------------------------------------------------------

        /// <summary>Not a check: writes pictures of each scene to unity/Stills to look at. Run with -testFilter Stills.</summary>
        [UnityTest, Explicit]
        public IEnumerator Stills()
        {
            void Point() => World.Input.AimAt(new Vector2(Screen.width * 0.278f, Screen.height * 0.633f));
            for (int i = 0; i < 90; i++) app.Step(Dt);
            yield return Still("title");
            Click(root.Q<Button>("btn-start"));
            yield return Until(() => Game.State == GameState.Playing, 5f);
            yield return Until(() => Game.NightTime > 5.5f, 30f, Point);
            yield return Still("night");
            yield return Until(() => Game.State == GameState.Dawn, 120f, Keep);
            yield return Still("dawn");
            Game.NewRun();
            Game.StartNight(5);
            yield return Until(() => World.Maw.Alive, 120f, Keep);
            yield return Until(() => Game.NightTime > Game.Plan.BossAt + 9 || Game.State != GameState.Playing, 30f, () => AimAt(World.Maw.LurePos.x, World.Maw.LurePos.z));
            yield return Still("maw");
        }

        IEnumerator Still(string name)
        {
            const int width = 1440, height = 900;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var panel = app.GetComponent<UIDocument>().panelSettings;
            // the scene's own buffer takes its target's format, and the bloom needs HDR
            var hdr = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 };
            (app.view.targetTexture, panel.targetTexture) = (hdr, target);
            panel.clearColor = false;
            World.Rig.Fit(width / (float)height);
            yield return null;
            panel.scale = 1f;
            yield return new WaitForSecondsRealtime(1f); // let the screens lay out and fade in
            yield return null;
            Graphics.Blit(hdr, target); // last frame's scene; the interface draws over it at the end of this one
            yield return null;
            var was = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = was;
            Directory.CreateDirectory("Stills");
            File.WriteAllBytes($"Stills/{name}.png", picture.EncodeToPNG());
            app.view.targetTexture = panel.targetTexture = null;
            UnityEngine.Object.Destroy(picture);
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(hdr);
        }
    }
}
