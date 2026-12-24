using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saltlight
{
    /// <summary>Rain: fixed random drops in a unit box, wrapped through the view by the shader.</summary>
    public sealed class Rain
    {
        public const int MaxDrops = 7000;
        static readonly int OffsetId = Shader.PropertyToID("_Offset"), InverseId = Shader.PropertyToID("_BeamInverse"), PowerId = Shader.PropertyToID("_BeamPower");
        static readonly Vector3 Origin = new(-60f, -1f, -75f), Box = new(120f, 48f, 125f), Velocity = new(6f, -34f, 2.5f);

        readonly Mesh mesh = new() { name = "Rain" };
        readonly Material material;
        readonly Matrix4x4[] inverses = new Matrix4x4[2];
        Vector3 offset;
        int shown = -1;

        public Rain(Look look, Transform parent)
        {
            var drops = Enumerable.Range(0, MaxDrops).Select(_ => new Vector3(Random.value, Random.value, Random.value)).ToArray();
            mesh.SetVertices(drops.SelectMany(d => new[] { d, d }).ToArray());
            mesh.SetUVs(0, Enumerable.Range(0, MaxDrops * 2).Select(i => new Vector2(i % 2, 0f)).ToArray());
            mesh.SetIndices(Enumerable.Range(0, MaxDrops * 2).ToArray(), MeshTopology.Lines, 0);
            material = new Material(look.rain);
            material.SetVector("_Origin", Origin);
            material.SetVector("_Box", Box);
            material.SetVector("_Velocity", Velocity);
            material.SetVector("_BeamColor", Tone.Beam);
            Look.Place("Rain", mesh, material, parent);
            Show(MaxDrops);
        }

        /// <summary>Draw only the first n drops (quality, dawn).</summary>
        public void Show(int n)
        {
            n = Mathf.Min(n, MaxDrops);
            if (n == shown) return;
            shown = n;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, n * 2, MeshTopology.Lines), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.bounds = Sea.Everywhere;
        }

        public void Step(float dt)
        {
            // wrapped on the CPU so float precision never degrades
            offset = new Vector3(Mathf.Repeat(offset.x + Velocity.x * dt, Box.x), Mathf.Repeat(offset.y + Velocity.y * dt, Box.y), Mathf.Repeat(offset.z + Velocity.z * dt, Box.z));
            material.SetVector(OffsetId, offset);
        }

        public void SetBeams(Beam beam, Beam twin)
        {
            (inverses[0], inverses[1]) = (beam.Inverse, twin.Inverse);
            material.SetMatrixArray(InverseId, inverses);
            material.SetVector(PowerId, new Vector2(beam.Power, twin.Power));
        }
    }
}
