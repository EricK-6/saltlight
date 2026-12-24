using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Saltlight
{
    /// <summary>Storm dome, lightning and the flashes it throws over everything.</summary>
    public sealed class Sky
    {
        static readonly int FlashDirId = Shader.PropertyToID("_FlashDir"), ZenithId = Shader.PropertyToID("_Zenith"), CloudDarkId = Shader.PropertyToID("_CloudDark"), CloudLitId = Shader.PropertyToID("_CloudLit"), BoltAlphaId = Shader.PropertyToID("_BoltAlpha");

        readonly Material dome, boltMaterial;
        readonly Mesh bolt = new() { name = "Bolt" };
        readonly List<(float t, float peak)> pulses = new();
        float clock, nextStrike = 4f;

        public float FlashScale = 1f, Frequency = 1f;
        public Vector3 FlashDir { get; private set; } = new Vector3(0f, 0.3f, -1f).normalized;
        /// <summary>Raised with (distance, peak) when lightning lands, for thunder.</summary>
        public event Action<float, float> Struck;

        public Sky(Look look, Transform parent)
        {
            dome = new Material(look.sky);
            dome.SetVector("_SunDir", Palette.SunDir);
            dome.SetVector("_SunColor", Palette.SunColor);
            var mesh = Solids.Sphere(500f, 48, 24).ToMesh("Sky dome");
            mesh.bounds = Sea.Everywhere;
            Look.Place("Sky", mesh, dome, parent);
            boltMaterial = new Material(look.bolt);
            bolt.MarkDynamic();
            Look.Place("Lightning", bolt, boltMaterial, parent);
        }

        public void Strike(bool withBolt)
        {
            float x = (Random.value - 0.5f) * 440f, z = -230f - Random.value * 140f, peak = 0.75f + Random.value * 0.5f;
            pulses.Clear();
            pulses.Add((clock, peak));
            pulses.Add((clock + 0.07f + Random.value * 0.05f, peak * 0.45f));
            if (Random.value < 0.6f) pulses.Add((clock + 0.18f + Random.value * 0.1f, peak * 0.8f));
            FlashDir = new Vector3(x, 120f, z).normalized;
            bolt.Clear();
            if (withBolt) DrawBolt(x, z);
            Struck?.Invoke(Logic.BeamMath.Hypot(x, z) * (withBolt ? 1f : 1.6f), peak);
        }

        void DrawBolt(float x, float z)
        {
            var main = Fork(new Vector3(x, 170f, z), new Vector3(x + (Random.value - 0.5f) * 60f, -2f, z + 10f));
            var from = main[(int)(main.Count * Random.Range(0.25f, 0.55f))];
            var branch = Fork(from, from + new Vector3((Random.value - 0.5f) * 70f, -50f - Random.value * 40f, 0f));
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            AddRibbon(main, 0.9f, vertices, triangles);
            AddRibbon(branch.GetRange(0, 40), 0.5f, vertices, triangles);
            bolt.SetVertices(vertices);
            bolt.SetTriangles(triangles, 0);
            bolt.bounds = Sea.Everywhere;
        }

        /// <summary>A jagged path: midpoints thrown sideways, six times over.</summary>
        static List<Vector3> Fork(Vector3 top, Vector3 bottom)
        {
            var points = new List<Vector3> { top, bottom };
            for (int depth = 0; depth < 6; depth++)
            {
                var next = new List<Vector3> { points[0] };
                for (int i = 1; i < points.Count; i++)
                {
                    float len = Vector3.Distance(points[i - 1], points[i]);
                    next.Add((points[i - 1] + points[i]) * 0.5f + new Vector3((Random.value - 0.5f) * len * 0.45f, 0f, (Random.value - 0.5f) * len * 0.15f));
                    next.Add(points[i]);
                }
                points = next;
            }
            return points;
        }

        static void AddRibbon(List<Vector3> path, float width, List<Vector3> vertices, List<int> triangles)
        {
            int start = vertices.Count;
            for (int i = 0; i < path.Count; i++)
            {
                var half = Vector3.right * (width * (1f - i / (float)path.Count * 0.6f));
                var p = Sea.ToUnity(path[i]);
                vertices.Add(p - half);
                vertices.Add(p + half);
                if (i == 0) continue;
                int v = start + i * 2;
                triangles.AddRange(new[] { v - 2, v - 1, v, v - 1, v + 1, v });
            }
        }

        public void Step(float dt, Environment env)
        {
            clock += dt;
            nextStrike -= dt * Frequency;
            if (nextStrike <= 0f)
            {
                Strike(Random.value < 0.7f);
                nextStrike = 6f + Random.value * 11f;
            }
            float f = 0f;
            foreach (var (t, peak) in pulses)
                if (clock >= t) f += peak * Mathf.Exp(-(clock - t) * 16f);
            env.Flash = f * FlashScale;
            boltMaterial.SetFloat(BoltAlphaId, Mathf.Min(1f, f * 1.4f) * Mathf.Max(0.35f, FlashScale));
            dome.SetVector(FlashDirId, FlashDir);
        }

        public void SetPalette(in Palette p)
        {
            dome.SetVector(ZenithId, p.Zenith);
            dome.SetVector(CloudDarkId, p.CloudDark);
            dome.SetVector(CloudLitId, p.CloudLit);
        }
    }
}
