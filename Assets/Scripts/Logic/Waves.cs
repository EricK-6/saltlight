using System;

namespace Saltlight.Logic
{
    public readonly struct Wave
    {
        public readonly float Dx, Dz, K, Amp, Steep, Omega;

        public Wave(double degrees, double length, double amp, double steep)
        {
            double a = degrees * Math.PI / 180, k = 2 * Math.PI / length;
            Dx = (float)Math.Sin(a);
            Dz = (float)-Math.Cos(a);
            K = (float)k;
            Amp = (float)amp;
            Steep = (float)steep;
            Omega = (float)Math.Sqrt(9.81 * k);
        }
    }

    /// <summary>Gerstner wave set shared by the ocean shader (GPU) and everything that floats (CPU).</summary>
    public static class Waves
    {
        // direction in degrees (0 = north), wavelength, amplitude, steepness
        public static readonly Wave[] All = { new(-20, 34, 0.78, 0.55), new(35, 19, 0.44, 0.6), new(-70, 10.5, 0.2, 0.7), new(12, 6.2, 0.1, 0.75) };

        /// <summary>Largest possible crest sharpness at storm = 1; the shader divides by it to find whitecaps.</summary>
        public static readonly float CrestMax = SumCrests();

        static float SumCrests()
        {
            float s = 0f;
            foreach (var w in All) s += w.Steep * w.K * w.Amp;
            return s;
        }

        /// <summary>Sea height at (x, z). Ignores the small horizontal Gerstner shift, which is fine for bobbing.</summary>
        public static float Height(float x, float z, float t, float storm = 1f)
        {
            float y = 0f;
            foreach (var w in All) y += w.Amp * storm * MathF.Sin(w.K * (w.Dx * x + w.Dz * z) - w.Omega * t);
            return y;
        }
    }
}
