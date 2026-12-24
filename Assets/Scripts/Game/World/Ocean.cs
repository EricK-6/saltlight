using System;
using System.Collections.Generic;
using System.Linq;
using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>The storm sea: one grid, swelled and lit entirely in its shader.</summary>
    public sealed class Ocean
    {
        static readonly int RainId = Shader.PropertyToID("_RainAmount"), LampPowerId = Shader.PropertyToID("_LampPower"), BeamsId = Shader.PropertyToID("_Beams"), LanternsId = Shader.PropertyToID("_Lanterns"),
            FlaresId = Shader.PropertyToID("_Flares"), ReefsId = Shader.PropertyToID("_Reefs"), ReefCountId = Shader.PropertyToID("_ReefCount"), SkyLowId = Shader.PropertyToID("_SkyLow"),
            SkyHighId = Shader.PropertyToID("_SkyHigh"), DeepId = Shader.PropertyToID("_Deep");

        readonly Material material;
        readonly Vector4[] beams = new Vector4[2], lanterns = new Vector4[Config.MaxLanterns];
        int lanternCount;

        public Ocean(Look look, Transform parent, int segments)
        {
            material = new Material(look.ocean);
            material.SetVectorArray("_WaveA", Waves.All.Select(w => new Vector4(w.Dx, w.Dz, w.K, w.Amp)).ToArray());
            material.SetVectorArray("_WaveB", Waves.All.Select(w => new Vector4(w.Steep, w.Omega)).ToArray());
            material.SetFloat("_CrestMax", Waves.CrestMax);
            material.SetVector("_Lamp", Beam.Lamp);
            material.SetVectorArray("_BeamColors", new Vector4[] { Tone.Beam, Tone.Twin });
            material.SetVector("_Island", new Vector2(Config.IslandRadiusX, Config.IslandRadiusZ));
            material.SetVector("_SunDir", Palette.SunDir);
            material.SetVector("_SunColor", Palette.SunColor);
            material.SetVector("_LanternColor", Tone.Lantern);
            material.SetVector("_FlareColor", Tone.Flare);
            Look.Place("Ocean", Grid(segments), material, parent);
        }

        /// <summary>Denser vertices near the island, sparse toward the fog.</summary>
        static Mesh Grid(int segments)
        {
            const float half = 330f, centreZ = -8f;
            static float Spread(float v) => Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), 1.6f) * half;
            var mesh = Solids.Plane(2f, 2f, segments, segments).TurnedX(-Mathf.PI / 2f).Deformed(p => new Vector3(Spread(p.x), 0f, centreZ + Spread(p.z))).ToMesh("Ocean");
            mesh.bounds = Sea.Everywhere; // the shader moves it
            return mesh;
        }

        public void SetReefs(IReadOnlyList<Obstacle> reefs)
        {
            var v = new Vector4[Config.MaxReefs];
            int n = Math.Min(reefs.Count, v.Length);
            for (int i = 0; i < n; i++) v[i] = new Vector4(reefs[i].X, reefs[i].Z, reefs[i].R * 0.9f);
            material.SetVectorArray(ReefsId, v);
            material.SetInteger(ReefCountId, n);
        }

        public void SetSky(in Palette p)
        {
            material.SetVector(DeepId, p.Deep);
            material.SetVector(SkyLowId, p.Fog * 1.25f);
            material.SetVector(SkyHighId, Vector3.Lerp(p.CloudLit * 0.6f, p.Zenith, 0.4f));
        }

        public void ClearLanterns() => lanternCount = 0;

        public void AddLantern(float x, float z, float power, float radius)
        {
            if (lanternCount < lanterns.Length) lanterns[lanternCount++] = new Vector4(x, z, power, radius);
        }

        public void Push(Beam beam, Beam twin, Vector4[] flares, float lampPower, float rain)
        {
            beams[0] = new Vector4(beam.Pool.X, beam.Pool.Z, beam.Pool.R, beam.Power);
            beams[1] = new Vector4(twin.Pool.X, twin.Pool.Z, twin.Pool.R, twin.Power);
            Array.Clear(lanterns, lanternCount, lanterns.Length - lanternCount);
            material.SetVectorArray(BeamsId, beams);
            material.SetVectorArray(LanternsId, lanterns);
            material.SetVectorArray(FlaresId, flares);
            material.SetFloat(LampPowerId, lampPower);
            material.SetFloat(RainId, rain);
        }
    }
}
