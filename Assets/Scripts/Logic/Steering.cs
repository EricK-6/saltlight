using System;
using System.Collections.Generic;

namespace Saltlight.Logic
{
    /// <summary>Ship steering: head for the harbour, dodge rocks only when they can see.</summary>
    public static class Steering
    {
        const float Lookahead = 13f;

        /// <summary>Heading a ship wants, in the beam's convention (0 = north).</summary>
        /// <param name="drift">Storm push in radians, felt only when the ship is lost.</param>
        public static float DesiredHeading(float x, float z, float heading, float sight, float harborX, float harborZ, IReadOnlyList<Obstacle> obstacles, float drift)
        {
            float dx = harborX - x, dz = harborZ - z;
            float len = BeamMath.Hypot(dx, dz);
            if (len == 0f) len = 1f;
            dx /= len;
            dz /= len;

            float sin = MathF.Sin(heading), cos = MathF.Cos(heading);
            float care = BeamMath.Smoothstep(0.2f, 0.6f, sight);
            float ax = 0f, az = 0f;
            for (int i = 0; i < obstacles.Count; i++)
            {
                var o = obstacles[i];
                float ox = o.X - x, oz = o.Z - z;
                float d = BeamMath.Hypot(ox, oz);
                float reach = o.R + Lookahead;
                if (d > reach || d < 1e-6f) continue;
                float ahead = (ox * sin - oz * cos) / d;
                if (ahead < -0.1f) continue;
                float side = (ox * cos + oz * sin) / d; // > 0: rock to starboard
                float away = side < 0f ? 1f : -1f; // dead ahead counts as starboard
                float w = (1f - d / reach) * (0.6f + ahead) * 2.4f;
                ax += away * cos * w;
                az += away * sin * w;
            }
            return BeamMath.WrapAngle(MathF.Atan2(dx + ax * care, -(dz + az * care)) + drift * (1f - care));
        }

        /// <summary>Rotate toward a heading by at most maxStep radians.</summary>
        public static float TurnToward(float current, float desired, float maxStep) =>
            BeamMath.WrapAngle(current + BeamMath.Clamp(BeamMath.WrapAngle(desired - current), -maxStep, maxStep));
    }
}
