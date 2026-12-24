using System;
using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saltlight
{
    public enum Screens { None, Title, HowTo, Settings, Pause, Dawn, Over }

    public readonly struct Marker
    {
        public readonly Vector2 At; // 0..1 across the screen, y down
        public readonly float Sight;
        public readonly bool Lost, Seized;
        public Marker(Vector2 at, float sight, bool lost, bool seized) => (At, Sight, Lost, Seized) = (at, sight, lost, seized);
    }

    /// <summary>Screens, HUD, ship markers, reticle, toasts and the keeper's log.</summary>
    public sealed class Ui
    {
        static readonly Color RingTrack = new(0.91f, 0.886f, 0.827f, 0.022f), SeizedTrack = new(0.56f, 0.914f, 1f, 1f);

        readonly VisualElement root, hud, dawnFill, dawnSun, boss, bossFill, flame, flameFill, pips, hornTool, markers, reticle, touch;
        readonly Label nightNo, dawnTime, flameNo, shipsNo, saltNo, scoreNo, toast, best, shopSalt, dawnHeading, dawnEntry, overHeading, overEntry, overBest;
        readonly Ring hornRing, heatArc, aimRing;
        readonly VisualElement shop, figures;
        readonly Button touchHorn;
        readonly Dictionary<Screens, VisualElement> screens;
        readonly List<Ring> markerPool = new();
        const float TitleScale = 1.15f; // Crimson Text runs smaller than Iowan Old Style
        float toastLeft, hurtLeft, clock;
        int shownShips;
        (int, int, bool, int, int, int, int) shown;

        public Screens Current { get; private set; }

        public Ui(VisualElement root)
        {
            this.root = root;
            T Q<T>(string name) where T : VisualElement => root.Q<T>(name) ?? throw new InvalidOperationException($"UI element missing: {name}");
            VisualElement E(string name) => Q<VisualElement>(name);
            Label L(string name) => Q<Label>(name);
            (hud, dawnFill, dawnSun, boss, bossFill, flame, flameFill, pips, hornTool, markers, reticle, touch) =
                (E("hud"), E("dawn-fill"), E("dawn-sun"), E("boss"), E("boss-fill"), E("hud-flame"), E("flame-fill"), E("flare-pips"), E("tool-horn"), E("markers"), E("reticle"), E("touch"));
            (nightNo, dawnTime, flameNo, shipsNo, saltNo, scoreNo, toast, best) = (L("night-no"), L("dawn-time"), L("flame-no"), L("ships-no"), L("salt-no"), L("score-no"), L("toast"), L("best"));
            (shopSalt, dawnHeading, dawnEntry, overHeading, overEntry, overBest) = (L("shop-salt"), L("dawn-heading"), L("dawn-entry"), L("over-heading"), L("over-entry"), L("over-best"));
            (hornRing, heatArc, aimRing) = (Q<Ring>("horn-ring"), Q<Ring>("heat-arc"), Q<Ring>("aim-ring"));
            (shop, figures, touchHorn) = (E("shop"), E("dawn-figures"), Q<Button>("t-horn"));
            screens = new() { [Screens.Title] = E("title-screen"), [Screens.HowTo] = E("howto-screen"), [Screens.Settings] = E("settings-screen"), [Screens.Pause] = E("pause-screen"), [Screens.Dawn] = E("dawn-screen"), [Screens.Over] = E("over-screen") };
            var title = Q<Label>("title");
            root.RegisterCallback<GeometryChangedEvent>(e =>
            {
                root.EnableInClassList("narrow", e.newRect.width <= 760f);
                title.style.fontSize = TitleScale * Mathf.Clamp(32f + 0.08f * e.newRect.width, 64f, 144f); // USS has no clamp()
            });
        }

        // ---- wiring ---------------------------------------------------------------

        public void OnClick(string button, Action act)
        {
            var b = root.Q<Button>(button) ?? throw new InvalidOperationException($"Button missing: {button}");
            b.clicked += act;
        }

        public void OnBack(Action act) => root.Query<Button>(className: "back").ForEach(b => b.clicked += act);

        /// <summary>A touch button that reports being pressed and let go.</summary>
        public void OnHold(string button, Action down, Action up)
        {
            var b = root.Q<Button>(button);
            b.RegisterCallback<PointerDownEvent>(_ => { b.AddToClassList("held"); down(); }, TrickleDown.TrickleDown);
            void Release()
            {
                b.RemoveFromClassList("held");
                up?.Invoke();
            }
            b.RegisterCallback<PointerUpEvent>(_ => Release(), TrickleDown.TrickleDown);
            b.RegisterCallback<PointerCancelEvent>(_ => Release());
            b.RegisterCallback<PointerLeaveEvent>(_ => Release());
        }

        public void BindSettings(Settings initial, Action<Settings> changed)
        {
            Slider volume = root.Q<Slider>("set-volume");
            DropdownField quality = root.Q<DropdownField>("set-quality");
            Toggle shake = root.Q<Toggle>("set-shake"), flash = root.Q<Toggle>("set-flash");
            quality.choices = new List<string> { "High", "Low (faster)" };
            volume.SetValueWithoutNotify(initial.Volume);
            quality.SetValueWithoutNotify(quality.choices[initial.HighQuality ? 0 : 1]);
            shake.SetValueWithoutNotify(initial.Shake);
            flash.SetValueWithoutNotify(initial.SoftFlash);
            void Report() => changed(new Settings(volume.value, quality.index != 1, shake.value, flash.value));
            volume.RegisterValueChangedCallback(_ => Report());
            quality.RegisterValueChangedCallback(_ => Report());
            shake.RegisterValueChangedCallback(_ => Report());
            flash.RegisterValueChangedCallback(_ => Report());
        }

        /// <summary>Screen pixels (y up) to this panel's own units.</summary>
        Vector2 ToPanel(Vector2 pixel) => RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(pixel.x, Screen.height - pixel.y));

        public bool OverTouchButton(Vector2 pixel) => Shown(touch) && root.panel?.Pick(ToPanel(pixel)) is { } hit && touch.Contains(hit);

        // ---- screens ----------------------------------------------------------------

        static bool Shown(VisualElement e) => e.resolvedStyle.display != DisplayStyle.None;
        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        public void Show(Screens screen)
        {
            Current = screen;
            (root.focusController?.focusedElement as VisualElement)?.Blur(); // a Space still held for flares must not press a button
            foreach (var (key, node) in screens)
            {
                bool on = key == screen;
                Show(node, on);
                node.RemoveFromClassList("shown");
                if (on) node.schedule.Execute(() => node.AddToClassList("shown")).StartingIn(20); // let it lay out first, then fade in
            }
        }

        public void SetPlaying(bool playing)
        {
            reticle.EnableInClassList("shown", playing);
            UnityEngine.Cursor.visible = !playing;
        }

        public void SetHud(bool visible) => Show(hud, visible);

        public void SetTouch(bool visible, bool horn)
        {
            Show(touch, visible);
            root.EnableInClassList("touching", visible);
            Show(touchHorn, horn);
        }

        public void Hud(Game g)
        {
            float dawn = Mathf.Clamp01(g.NightTime / (float)g.Plan.Duration);
            dawnFill.style.width = dawnSun.style.left = Length.Percent(dawn * 100f);
            int left = Mathf.Max(0, Mathf.CeilToInt(g.Flame));
            flameFill.style.width = Length.Percent(left);
            flame.EnableInClassList("low", left <= 30);
            if (g.TotalShips > shownShips) Bump(shipsNo.parent);
            shownShips = g.TotalShips;
            ShowNumbers(g, left);
            ShowPips(g);
            Show(hornTool, g.Stats.Horn);
            hornRing.Fraction = 1f - g.HornWait / g.Stats.HornCooldown;
            hornTool.EnableInClassList("ready", g.HornWait <= 0f);
            Show(boss, g.Maw.Alive);
            if (g.Maw.Alive) bossFill.style.width = Length.Percent(Mathf.Max(0f, g.Maw.Hp) / g.Maw.MaxHp * 100f);
        }

        /// <summary>Rewrites the words only when one of them changed: new strings every frame would feed the garbage collector.</summary>
        void ShowNumbers(Game g, int flameLeft)
        {
            double wait = g.Plan.Duration - g.NightTime;
            var now = (g.Night, (int)System.Math.Ceiling(wait), g.DawnHeld, flameLeft, g.TotalShips, g.Salt, g.Score);
            if (now == shown) return;
            shown = now;
            nightNo.text = g.Night.ToString();
            dawnTime.text = g.DawnHeld ? "The Maw holds back the dawn" : $"Dawn in {KeepersLog.Clock(wait)}";
            flameNo.text = flameLeft.ToString();
            shipsNo.text = g.TotalShips.ToString();
            saltNo.text = KeepersLog.Number(g.Salt);
            scoreNo.text = KeepersLog.Number(g.Score);
        }

        void ShowPips(Game g)
        {
            while (pips.childCount > g.Stats.MaxFlares) pips.RemoveAt(pips.childCount - 1);
            while (pips.childCount < g.Stats.MaxFlares)
            {
                var pip = Box("pip");
                pip.Add(Box("pip-fill"));
                pips.Add(pip);
            }
            for (int i = 0; i < pips.childCount; i++)
            {
                float fill = i < g.FlareCharges ? 1f : i == g.FlareCharges ? g.FlareTimer / g.Stats.FlareRecharge : 0f;
                pips[i][0].style.height = Length.Percent(fill * 100f);
                pips[i].EnableInClassList("ready", fill >= 1f);
            }
        }

        static void Bump(VisualElement e)
        {
            e.AddToClassList("bump");
            e.schedule.Execute(() => e.RemoveFromClassList("bump")).StartingIn(180);
        }

        public void Hurt() => hurtLeft = 0.45f;

        public void Reticle(Vector2 pixel, float heat, bool locked)
        {
            var p = ToPanel(pixel);
            reticle.style.translate = new Translate(p.x, p.y);
            heatArc.Fraction = heat;
            reticle.EnableInClassList("hot", heat > 0.7f);
            reticle.EnableInClassList("locked", locked);
            aimRing.Dashed = locked;
        }

        public void Markers(IReadOnlyList<Marker> list)
        {
            while (markerPool.Count < list.Count)
            {
                var ring = new Ring { Track = RingTrack };
                ring.AddToClassList("marker");
                markers.Add(ring);
                markerPool.Add(ring);
            }
            float w = root.layout.width, h = root.layout.height;
            for (int i = 0; i < markerPool.Count; i++)
            {
                var ring = markerPool[i];
                Show(ring, i < list.Count);
                if (i >= list.Count) continue;
                var m = list[i];
                ring.style.translate = new Translate(m.At.x * w, m.At.y * h);
                ring.Fraction = m.Sight;
                ring.EnableInClassList("lost", m.Lost);
                ring.Track = m.Seized ? SeizedTrack : RingTrack;
                ring.style.opacity = Blink(m.Seized ? 0.35f : m.Lost ? 0.7f : 0f);
            }
        }

        float Blink(float period) => period > 0f && clock % period > period * 0.5f ? 0.25f : 1f;

        // ---- words --------------------------------------------------------------------

        public void Toast(string text, float seconds = 3.6f, bool threat = false)
        {
            toast.text = text;
            toast.EnableInClassList("threat", threat);
            toast.AddToClassList("shown");
            toastLeft = seconds;
        }

        public void ClearToast() => toastLeft = 0f;

        public void Step(float dt)
        {
            clock += dt;
            toastLeft -= dt;
            if (toastLeft <= 0f) toast.RemoveFromClassList("shown");
            hurtLeft -= dt;
            flame.EnableInClassList("hurt", hurtLeft > 0f);
            flameNo.style.opacity = flame.ClassListContains("low") ? 0.725f + 0.275f * Mathf.Cos(clock * Mathf.PI / 0.9f) : 1f;
        }

        public void Best(BestWatch record) => best.text = KeepersLog.Best(record);

        public void Dawn(NightReport r, Game g, Action<UpgradeId> buy, Action mend)
        {
            dawnHeading.text = $"Dawn, after night {r.Night}";
            dawnEntry.text = KeepersLog.Entry(r);
            figures.Clear();
            AddFigure("Ships home", $"{r.Saved} of {r.Total}", r.Saved == r.Total ? "good" : null);
            AddFigure("Ships lost", r.Lost.ToString(), r.Lost > 0 ? "bad" : null);
            AddFigure("Gloam burned", KeepersLog.Number(r.Burned), null);
            AddFigure("Flame", $"{Mathf.CeilToInt(r.FlameEnd)} of 100", r.FlameEnd < 40f ? "bad" : null);
            AddFigure("Salt earned", $"+{KeepersLog.Number(r.SaltEarned)}", "good");
            Shop(g, buy, mend);
        }

        void AddFigure(string name, string value, string tone)
        {
            var row = Box("figure");
            row.Add(Text(name, "dim"));
            row.Add(Text(value, tone));
            figures.Add(row);
        }

        public void Shop(Game g, Action<UpgradeId> buy, Action mend)
        {
            int focused = shop.Children().ToList().FindIndex(row => row.Q<Button>() is { } b && b.focusController?.focusedElement == b);
            shopSalt.text = KeepersLog.Number(g.Salt);
            shop.Clear();
            foreach (var u in Upgrades.All)
            {
                int level = g.Levels[u.Id];
                AddRow(u.Name, u.Blurb, level, u.Max, Upgrades.CostOf(u.Id, level), g.Salt, "Complete", () => buy(u.Id));
            }
            AddRow("Mend the tower", $"Restore {Upgrades.RepairAmount} flame.", 0, 0, g.Flame >= Config.FlameMax ? null : Upgrades.RepairCost(g.Night), g.Salt, "Flame full", mend);
            if (focused < 0) return;
            // rebuilding drops focus: give a keyboard user back the row they were on
            var next = shop[focused].Q<Button>();
            (next.enabledSelf ? next : shop.Query<Button>().Where(b => b.enabledSelf).First() ?? root.Q<Button>("btn-next")).Focus();
        }

        void AddRow(string name, string blurb, int level, int max, int? cost, int salt, string done, Action buy)
        {
            var row = Box("ledger-row");
            var words = Box("ledger-words");
            words.Add(Text(name, "ledger-name"));
            words.Add(Text(blurb, "blurb"));
            var ticks = Box("ticks");
            for (int i = 0; i < max; i++)
            {
                var tick = Box("tick");
                tick.EnableInClassList("on", i < level);
                ticks.Add(tick);
            }
            var button = new Button(buy) { text = cost is { } c ? $"{KeepersLog.Number(c)} salt" : done };
            button.AddToClassList("buy");
            button.EnableInClassList("maxed", cost == null);
            button.SetEnabled(cost <= salt);
            row.Add(words);
            row.Add(ticks);
            row.Add(button);
            shop.Add(row);
        }

        static VisualElement Box(string cls)
        {
            var e = new VisualElement();
            e.AddToClassList(cls);
            return e;
        }

        static Label Text(string text, string cls)
        {
            var l = new Label(text);
            if (cls != null) l.AddToClassList(cls);
            return l;
        }

        public void Over(FinalReport r, BestWatch record)
        {
            overHeading.text = $"The light went out on night {r.Night}.";
            overEntry.text = KeepersLog.Epitaph(r);
            overBest.text = r.NewBest ? "A new best watch." : KeepersLog.Best(record);
        }
    }
}
