using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Saltlight
{
    /// <summary>Mouse, keyboard and touch, reduced to: where to aim, focus held, and one-shot commands.</summary>
    public sealed class Controls : IDisposable
    {
        readonly InputActionAsset actions;
        readonly InputAction aim, focus, flare, horn, pause, mute;
        readonly Func<Vector2, bool> overButton;
        bool wantFlare, wantHorn;

        /// <summary>Aim in pixels, y up.</summary>
        public Vector2 Pixel { get; private set; } = new(Screen.width * 0.5f, Screen.height * 0.58f);
        /// <summary>Aim across the screen, -1..1 each way.</summary>
        public Vector2 Ndc => new(Pixel.x / Mathf.Max(1, Screen.width) * 2f - 1f, Pixel.y / Mathf.Max(1, Screen.height) * 2f - 1f);
        public bool TouchFocus { get; set; }
        public bool Focus => focus.IsPressed() || TouchFocus;
        public bool IsTouch { get; private set; } = Application.isMobilePlatform;
        public event Action Paused, Muted;

        /// <param name="overButton">Whether a screen point is on an on-screen button, which must not move the lamp.</param>
        public Controls(InputActionAsset source, Func<Vector2, bool> overButton)
        {
            this.overButton = overButton;
            actions = UnityEngine.Object.Instantiate(source);
            InputAction Find(string name) => actions.FindAction(name, throwIfNotFound: true);
            (aim, focus, flare, horn, pause, mute) = (Find("Aim"), Find("Focus"), Find("Flare"), Find("Horn"), Find("Pause"), Find("Mute"));
            actions.Enable();
            EnhancedTouchSupport.Enable();
        }

        public void Step()
        {
            if (Touch.activeTouches.Count > 0)
            {
                IsTouch = true;
                var drag = Touch.activeTouches.FirstOrDefault(t => !overButton(t.startScreenPosition));
                if (drag.valid) Pixel = drag.screenPosition;
            }
            else if (Mouse.current != null && Mouse.current.delta.ReadValue() != Vector2.zero) Pixel = aim.ReadValue<Vector2>();
            wantFlare |= flare.WasPressedThisFrame();
            wantHorn |= horn.WasPressedThisFrame();
            if (pause.WasPressedThisFrame()) Paused?.Invoke();
            if (mute.WasPressedThisFrame()) Muted?.Invoke();
        }

        internal void AimAt(Vector2 pixel) => Pixel = pixel;
        public void PressFlare() => wantFlare = true;
        public void PressHorn() => wantHorn = true;

        /// <summary>Read a one-shot command and clear it.</summary>
        public bool TakeFlare() => Take(ref wantFlare);
        public bool TakeHorn() => Take(ref wantHorn);

        static bool Take(ref bool flag)
        {
            bool was = flag;
            flag = false;
            return was;
        }

        public void Clear() => wantFlare = wantHorn = false;

        public void Dispose()
        {
            EnhancedTouchSupport.Disable();
            actions.Disable();
            UnityEngine.Object.Destroy(actions);
        }
    }
}
