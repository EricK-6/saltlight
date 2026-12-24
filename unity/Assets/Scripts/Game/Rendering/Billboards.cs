using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Saltlight
{
    [StructLayout(LayoutKind.Sequential)]
    public struct BillboardVertex
    {
        public float3 centre;
        public float4 color;
        public float4 corner; // offset -0.5..0.5, then size

        public static void Quad(NativeArray<BillboardVertex> into, int index, float3 sea, float4 color, float2 size)
        {
            var centre = new float3(sea.x, sea.y, -sea.z);
            int v = index * 4;
            into[v] = new BillboardVertex { centre = centre, color = color, corner = new float4(-0.5f, -0.5f, size) };
            into[v + 1] = new BillboardVertex { centre = centre, color = color, corner = new float4(-0.5f, 0.5f, size) };
            into[v + 2] = new BillboardVertex { centre = centre, color = color, corner = new float4(0.5f, 0.5f, size) };
            into[v + 3] = new BillboardVertex { centre = centre, color = color, corner = new float4(0.5f, -0.5f, size) };
        }
    }

    /// <summary>A batch of camera-facing quads rewritten every frame and drawn in one call.</summary>
    public sealed class Billboards : IDisposable
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public NativeArray<BillboardVertex> Vertices;
        readonly int max;
        readonly Mesh mesh;
        readonly RenderParams draw;
        int count;

        public Billboards(string name, int max, Material material)
        {
            this.max = max;
            Vertices = new NativeArray<BillboardVertex>(max * 4, Allocator.Persistent);
            mesh = new Mesh { name = name, bounds = Sea.Everywhere };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(max * 4, Layout);
            var indices = new int[max * 6];
            for (int i = 0; i < max; i++)
            {
                int v = i * 4, t = i * 6;
                (indices[t], indices[t + 1], indices[t + 2], indices[t + 3], indices[t + 4], indices[t + 5]) = (v, v + 1, v + 2, v, v + 2, v + 3);
            }
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Quiet);
            draw = new RenderParams(material) { worldBounds = Sea.Everywhere };
        }

        public void Begin() => count = 0;

        public void Add(Vector3 sea, Vector2 size, Vector3 color, float alpha)
        {
            if (count >= max) return;
            BillboardVertex.Quad(Vertices, count++, sea, new float4(color, alpha), size);
        }

        /// <summary>Send this frame's quads to the GPU.</summary>
        public void End() => Upload(count);

        public void Upload(int quads)
        {
            count = quads;
            mesh.SetVertexBufferData(Vertices, 0, 0, quads * 4, 0, Quiet);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, quads * 6) { bounds = Sea.Everywhere, vertexCount = quads * 4 }, Quiet);
        }

        public void Draw()
        {
            if (count > 0) Graphics.RenderMesh(draw, mesh, 0, Matrix4x4.identity);
        }

        public void Dispose()
        {
            if (Vertices.IsCreated) Vertices.Dispose();
            Object.Destroy(mesh);
        }
    }
}
