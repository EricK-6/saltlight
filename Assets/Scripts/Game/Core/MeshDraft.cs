using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saltlight
{
    /// <summary>
    /// An immutable mesh under construction, in the sea's right-handed axes. Every step returns a new draft;
    /// ToMesh mirrors the result into Unity's axes.
    /// </summary>
    public sealed class MeshDraft
    {
        readonly Vector3[] points, normals, colors;
        readonly int[] triangles;

        public MeshDraft(Vector3[] points, Vector3[] normals, int[] triangles, Vector3[] colors = null)
        {
            this.points = points;
            this.normals = normals;
            this.triangles = triangles;
            this.colors = colors ?? Enumerable.Repeat(Vector3.one, points.Length).ToArray();
        }

        public IReadOnlyList<Vector3> Points => points;

        /// <summary>Move every point. Normals are stale afterwards: call Smoothed or Faceted.</summary>
        public MeshDraft Deformed(Func<Vector3, Vector3> f) => new(Array.ConvertAll(points, p => f(p)), normals, triangles, colors);

        public MeshDraft Moved(float x, float y, float z)
        {
            var by = new Vector3(x, y, z);
            return new(Array.ConvertAll(points, p => p + by), normals, triangles, colors);
        }

        public MeshDraft Scaled(float x, float y, float z) => new(
            Array.ConvertAll(points, p => new Vector3(p.x * x, p.y * y, p.z * z)),
            Array.ConvertAll(normals, n => new Vector3(n.x / x, n.y / y, n.z / z).normalized), triangles, colors);

        public MeshDraft TurnedX(float a) => Rotated((v, c, s) => new Vector3(v.x, c * v.y - s * v.z, s * v.y + c * v.z), a);
        public MeshDraft TurnedY(float a) => Rotated((v, c, s) => new Vector3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z), a);
        public MeshDraft TurnedZ(float a) => Rotated((v, c, s) => new Vector3(c * v.x - s * v.y, s * v.x + c * v.y, v.z), a);

        MeshDraft Rotated(Func<Vector3, float, float, Vector3> turn, float a)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new(Array.ConvertAll(points, p => turn(p, c, s)), Array.ConvertAll(normals, n => turn(n, c, s)), triangles, colors);
        }

        public MeshDraft Painted(string hex)
        {
            var c = Tone.Linear(hex);
            return PaintedBy(_ => c);
        }

        public MeshDraft PaintedBy(Func<Vector3, Vector3> f) => new(points, normals, triangles, Array.ConvertAll(points, p => f(p)));

        /// <summary>Split every triangle off with its own normal, for a cut-stone look.</summary>
        public MeshDraft Faceted()
        {
            var p = Array.ConvertAll(triangles, i => points[i]);
            var n = new Vector3[p.Length];
            for (int i = 0; i < p.Length; i += 3) n[i] = n[i + 1] = n[i + 2] = Vector3.Cross(p[i + 1] - p[i], p[i + 2] - p[i]).normalized;
            return new(p, n, Enumerable.Range(0, p.Length).ToArray(), Array.ConvertAll(triangles, i => colors[i]));
        }

        /// <summary>Area-weighted normals across shared points; weld first joins points that coincide.</summary>
        public MeshDraft Smoothed(bool weld = false)
        {
            if (weld) return Welded().Smoothed();
            var n = new Vector3[points.Length];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                var face = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                n[a] += face;
                n[b] += face;
                n[c] += face;
            }
            return new(points, Array.ConvertAll(n, v => v.normalized), triangles, colors);
        }

        MeshDraft Welded()
        {
            var seen = new Dictionary<Vector3Int, int>();
            var keep = new List<int>();
            var map = new int[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var key = Vector3Int.RoundToInt(points[i] * 10000f);
                if (!seen.TryGetValue(key, out int at))
                {
                    at = keep.Count;
                    seen.Add(key, at);
                    keep.Add(i);
                }
                map[i] = at;
            }
            return new(keep.Select(i => points[i]).ToArray(), keep.Select(i => normals[i]).ToArray(), Array.ConvertAll(triangles, t => map[t]), keep.Select(i => colors[i]).ToArray());
        }

        public static MeshDraft Merge(IEnumerable<MeshDraft> parts)
        {
            var all = parts.ToArray();
            var tris = new List<int>();
            int offset = 0;
            foreach (var d in all)
            {
                foreach (int t in d.triangles) tris.Add(t + offset);
                offset += d.points.Length;
            }
            return new(all.SelectMany(d => d.points).ToArray(), all.SelectMany(d => d.normals).ToArray(), tris.ToArray(), all.SelectMany(d => d.colors).ToArray());
        }

        /// <summary>The enclosed volume, positive when every face points outward.</summary>
        public float SignedVolume()
        {
            float v = 0f;
            for (int i = 0; i < triangles.Length; i += 3) v += Vector3.Dot(points[triangles[i]], Vector3.Cross(points[triangles[i + 1]], points[triangles[i + 2]]));
            return v / 6f;
        }

        public Mesh ToMesh(string name)
        {
            var tris = new int[triangles.Length];
            for (int i = 0; i < tris.Length; i += 3) (tris[i], tris[i + 1], tris[i + 2]) = (triangles[i], triangles[i + 2], triangles[i + 1]); // mirrored, so rewound
            var mesh = new Mesh { name = name, indexFormat = points.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(Array.ConvertAll(points, Sea.ToUnity));
            mesh.SetNormals(Array.ConvertAll(normals, Sea.ToUnity));
            mesh.SetUVs(0, colors); // linear colour, kept as floats
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
