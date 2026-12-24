using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>A pinhole view over the sea, for turning screen points into places on the water.</summary>
    public readonly struct SeaView
    {
        readonly Vector3 eye, forward, right, up;
        readonly float tan, aspect;

        public SeaView(Vector3 eye, Vector3 look, float fov, float aspect)
        {
            this.eye = eye;
            this.aspect = aspect;
            forward = (look - eye).normalized;
            right = Vector3.Cross(forward, Vector3.up).normalized;
            up = Vector3.Cross(right, forward);
            tan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
        }

        public Vector3 Direction(float nx, float ny) => (forward + right * (nx * tan * aspect) + up * (ny * tan)).normalized;

        /// <summary>The point on the water under a screen point (-1..1 each way), or null above the horizon.</summary>
        public (float x, float z)? Ground(float nx, float ny, float maxDistance = float.PositiveInfinity)
        {
            var d = Direction(nx, ny);
            if (d.y >= 0f) return null;
            float t = -eye.y / d.y;
            return t > maxDistance ? null : (eye.x + d.x * t, eye.z + d.z * t);
        }
    }

    /// <summary>Camera: a slow orbit for the title, a high three-quarter watch for play, eased between them.</summary>
    public sealed class Rig
    {
        readonly Camera camera;
        Vector3 gamePos, gameLook;
        Vector2 parallax;
        float titleSide, titleY, orbit = 2.4f, blend, trauma, t;

        public Rig(Camera camera) => this.camera = camera;

        /// <summary>The settled play view, used to lay out reefs and spawns.</summary>
        public SeaView Layout { get; private set; }
        /// <summary>The view as last drawn, used to aim.</summary>
        public SeaView Current { get; private set; }
        public Vector3 Eye { get; private set; }
        public float Aspect { get; private set; }

        /// <summary>Fit the play view to the screen shape; narrow screens pull back.</summary>
        public void Fit(float aspect)
        {
            Aspect = aspect;
            float k = Mathf.Clamp(1.6f / aspect, 1f, 2.2f);
            gamePos = new Vector3(0f, 36f * k, 50f * k);
            gameLook = new Vector3(2f, 0f, -24f - (k - 1f) * 10f);
            camera.fieldOfView = aspect < 1f ? 50f : 42f;
            // landscape: tower right of centre beside the title block; portrait: tower up top, title below
            titleSide = aspect < 1f ? 0f : -10f;
            titleY = aspect < 1f ? 1.5f : 8.5f;
            Layout = new SeaView(gamePos, gameLook, camera.fieldOfView, aspect);
        }

        public void Shake(float amount) => trauma = Mathf.Min(1f, trauma + amount);

        public void Step(float dt, bool watching, Vector2 pointer, bool shakeOn)
        {
            t += dt;
            orbit += dt * 0.045f;
            blend = Mathf.Clamp01(blend + (watching ? dt : -dt) / 2.4f);
            float b = blend < 0.5f ? 4f * blend * blend * blend : 1f - Mathf.Pow(-2f * blend + 2f, 3f) / 2f;

            float sin = Mathf.Sin(orbit), cos = Mathf.Cos(orbit);
            var titlePos = new Vector3(Config.LampX + sin * 42f, 9.5f + Mathf.Sin(t * 0.21f) * 1.2f, Config.LampZ + cos * 42f);
            var titleLook = new Vector3(Config.LampX, titleY, Config.LampZ) + new Vector3(cos, 0f, -sin) * titleSide;
            parallax += ((watching ? pointer : Vector2.zero) - parallax) * Mathf.Min(1f, dt * 2f);

            var eye = Vector3.LerpUnclamped(titlePos, gamePos, b) + new Vector3(parallax.x * 1.4f, parallax.y * 0.7f, 0f) * b;
            var look = Vector3.LerpUnclamped(titleLook, gameLook, b);
            trauma = Mathf.Max(0f, trauma - dt * 1.5f);
            if (shakeOn && trauma > 0f)
            {
                float s = trauma * trauma * 0.9f;
                eye += new Vector3(Mathf.Sin(t * 47.3f) * Mathf.Sin(t * 13.1f) * s, Mathf.Sin(t * 39.7f + 1.3f) * s * 0.7f, 0f);
                look.x += Mathf.Sin(t * 31.9f + 2.1f) * s * 0.6f;
            }
            Eye = eye;
            Current = new SeaView(eye, look, camera.fieldOfView, Aspect);
            camera.transform.SetPositionAndRotation(Sea.ToUnity(eye), Quaternion.LookRotation(Sea.ToUnity(look - eye)));
        }

        /// <summary>Where a point at sea lands on screen: x right and y down, 0..1. Null when behind the camera.</summary>
        public Vector2? Project(Vector3 sea)
        {
            var v = camera.WorldToViewportPoint(Sea.ToUnity(sea));
            return v.z <= 0f ? null : new Vector2(v.x, 1f - v.y);
        }
    }
}
