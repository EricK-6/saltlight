using UnityEngine;

namespace Saltlight
{
    /// <summary>
    /// The rules keep the original's axes (north = -z, right-handed). This is the one place they meet Unity's.
    /// </summary>
    public static class Sea
    {
        public static readonly Bounds Everywhere = new(Vector3.zero, Vector3.one * 4000f);

        public static Vector3 ToUnity(Vector3 p) => new(p.x, p.y, -p.z);
        public static Vector3 ToUnity(float x, float y, float z) => new(x, y, -z);

        /// <summary>A bearing (0 = north, clockwise) as a Unity rotation.</summary>
        public static Quaternion Facing(float heading) => Quaternion.AngleAxis(heading * Mathf.Rad2Deg, Vector3.up);

        /// <summary>A right-handed yaw-pitch-roll rotation from the original, as Unity sees it.</summary>
        public static Quaternion Turn(float pitch, float yaw, float roll) =>
            Quaternion.Euler(-pitch * Mathf.Rad2Deg, -yaw * Mathf.Rad2Deg, roll * Mathf.Rad2Deg);
    }

    public static class Tone
    {
        /// <summary>A hex colour in linear light, scaled; values above 1 bloom.</summary>
        public static Vector3 Linear(string hex, float scale = 1f)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out var c)) throw new System.ArgumentException($"Not a colour: {hex}");
            var l = c.linear;
            return new Vector3(l.r, l.g, l.b) * scale;
        }

        public static readonly Vector3 Beam = Linear("#ffe2a8"), Twin = Linear("#cfe6ff"), Lantern = Linear("#ffa54d"), Flare = Linear("#ff3d5e");
    }
}
