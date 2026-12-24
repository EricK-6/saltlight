using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Saltlight
{
    /// <summary>Primitive solids with the same shape, size and orientation as the ones the original was modelled from.</summary>
    public static class Solids
    {
        const float Tau = Mathf.PI * 2f;

        /// <summary>A bent grid. Seen from outside, u runs right and v runs down, both 0..1.</summary>
        static MeshDraft Sheet(int us, int vs, Func<float, float, (Vector3 p, Vector3 n)> f)
        {
            var p = new Vector3[(us + 1) * (vs + 1)];
            var n = new Vector3[p.Length];
            var t = new List<int>(us * vs * 6);
            for (int v = 0; v <= vs; v++)
                for (int u = 0; u <= us; u++) (p[v * (us + 1) + u], n[v * (us + 1) + u]) = f(u / (float)us, v / (float)vs);
            for (int v = 0; v < vs; v++)
                for (int u = 0; u < us; u++)
                {
                    int lt = v * (us + 1) + u, rt = lt + 1, lb = lt + us + 1, rb = lb + 1;
                    t.AddRange(new[] { lt, lb, rt, lb, rb, rt });
                }
            return new(p, n, t.ToArray());
        }

        public static MeshDraft Plane(float w, float h, int us = 1, int vs = 1) => Sheet(us, vs, (u, v) => (new((u - 0.5f) * w, (0.5f - v) * h, 0f), Vector3.forward));

        public static MeshDraft Box(float w, float h, float d, int ws = 1, int hs = 1, int ds = 1)
        {
            var half = new Vector3(w, h, d) * 0.5f;
            MeshDraft Face(Vector3 right, Vector3 up, int us, int vs)
            {
                var n = Vector3.Cross(right, up);
                return Sheet(us, vs, (u, v) => (Vector3.Scale(n + right * (u * 2f - 1f) + up * (1f - v * 2f), half), n));
            }
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
            return MeshDraft.Merge(new[] { Face(x, y, ws, hs), Face(-x, y, ws, hs), Face(-z, y, ds, hs), Face(z, y, ds, hs), Face(x, -z, ws, ds), Face(x, z, ws, ds) });
        }

        public static MeshDraft Cylinder(float top, float bottom, float h, int segments, int rows = 1, bool open = false)
        {
            float slope = (bottom - top) / h;
            var parts = new List<MeshDraft>
            {
                Sheet(segments, rows, (u, v) =>
                {
                    float a = u * Tau, r = Mathf.Lerp(top, bottom, v), s = Mathf.Sin(a), c = Mathf.Cos(a);
                    return (new(r * s, (0.5f - v) * h, r * c), new Vector3(s, slope, c).normalized);
                }),
            };
            if (!open && top > 0f) parts.Add(Disc(top, h * 0.5f, segments, true));
            if (!open && bottom > 0f) parts.Add(Disc(bottom, -h * 0.5f, segments, false));
            return MeshDraft.Merge(parts);
        }

        static MeshDraft Disc(float r, float y, int segments, bool up)
        {
            var p = new List<Vector3> { new(0f, y, 0f) };
            var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Tau;
                p.Add(new(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r));
                if (i < segments) t.AddRange(up ? new[] { 0, i + 1, i + 2 } : new[] { 0, i + 2, i + 1 });
            }
            return new(p.ToArray(), Enumerable.Repeat(up ? Vector3.up : Vector3.down, p.Count).ToArray(), t.ToArray());
        }

        public static MeshDraft Cone(float r, float h, int segments) => Cylinder(0f, r, h, segments);

        public static MeshDraft Sphere(float r, int ws, int hs, float thetaStart = 0f, float thetaLength = Mathf.PI) => Sheet(ws, hs, (u, v) =>
        {
            float phi = u * Tau, theta = thetaStart + v * thetaLength;
            var n = new Vector3(-Mathf.Cos(phi) * Mathf.Sin(theta), Mathf.Cos(theta), Mathf.Sin(phi) * Mathf.Sin(theta));
            return (n * r, n);
        });

        public static MeshDraft Capsule(float r, float length, int capSegments, int segments)
        {
            int rows = capSegments * 2 + 1;
            return Sheet(segments, rows, (u, v) =>
            {
                int row = Mathf.RoundToInt(v * rows);
                bool upper = row <= capSegments;
                float theta = (upper ? row : row - 1) / (float)capSegments * Mathf.PI * 0.5f, a = u * Tau;
                var n = new Vector3(Mathf.Sin(a) * Mathf.Sin(theta), Mathf.Cos(theta), Mathf.Cos(a) * Mathf.Sin(theta));
                return (n * r + Vector3.up * (upper ? length : -length) * 0.5f, n);
            });
        }

        public static MeshDraft Torus(float radius, float tube, int ringSegments, int arcSegments, float arc = Tau) => Sheet(arcSegments, ringSegments, (u, v) =>
        {
            float a = u * arc, b = (1f - v) * Tau;
            var n = new Vector3(Mathf.Cos(b) * Mathf.Cos(a), Mathf.Cos(b) * Mathf.Sin(a), Mathf.Sin(b));
            return (new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius + n * tube, n);
        });

        /// <summary>A profile of (radius, height) from bottom to top, spun round the y axis.</summary>
        public static MeshDraft Lathe(IReadOnlyList<Vector2> profile, int segments) => Sheet(segments, profile.Count - 1, (u, v) =>
        {
            var p = profile[Mathf.RoundToInt((1f - v) * (profile.Count - 1))];
            float a = u * Tau;
            var n = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            return (n * p.x + Vector3.up * p.y, n);
        });

        /// <summary>A tube along a curve that stays in the x = 0 plane.</summary>
        public static MeshDraft Tube(IReadOnlyList<Vector3> path, float r, int segments) => Sheet(path.Count - 1, segments, (u, v) =>
        {
            int i = Mathf.RoundToInt(u * (path.Count - 1));
            var tangent = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            float a = v * Tau;
            var n = Vector3.right * Mathf.Cos(a) + Vector3.Cross(tangent, Vector3.right) * Mathf.Sin(a);
            return (path[i] + n * r, n);
        });

        /// <summary>Points along a smooth curve through the given ones (centripetal Catmull-Rom).</summary>
        public static Vector3[] Curve(IReadOnlyList<Vector3> through, int segments)
        {
            Vector3 At(int i) => i < 0 ? through[0] * 2f - through[1] : i >= through.Count ? through[^1] * 2f - through[^2] : through[i];
            var points = new Vector3[segments + 1];
            for (int s = 0; s <= segments; s++)
            {
                float x = s / (float)segments * (through.Count - 1);
                int i = Mathf.Min((int)x, through.Count - 2);
                Vector3 p0 = At(i - 1), p1 = At(i), p2 = At(i + 1), p3 = At(i + 2);
                float t0 = 0f, t1 = t0 + Knot(p0, p1), t2 = t1 + Knot(p1, p2), t3 = t2 + Knot(p2, p3), t = Mathf.Lerp(t1, t2, x - i);
                Vector3 a1 = Mix(p0, p1, t0, t1, t), a2 = Mix(p1, p2, t1, t2, t), a3 = Mix(p2, p3, t2, t3, t);
                points[s] = Mix(Mix(a1, a2, t0, t2, t), Mix(a2, a3, t1, t3, t), t1, t2, t);
            }
            return points;
        }

        static float Knot(Vector3 a, Vector3 b) => Mathf.Sqrt(Vector3.Distance(a, b));
        static Vector3 Mix(Vector3 a, Vector3 b, float ta, float tb, float t) => a * ((tb - t) / (tb - ta)) + b * ((t - ta) / (tb - ta));

        const float Phi = 1.618034f, InvPhi = 1f / Phi;

        public static MeshDraft Icosahedron(float r, int detail) => Polyhedron(r, detail,
            new Vector3[] { new(-1, Phi, 0), new(1, Phi, 0), new(-1, -Phi, 0), new(1, -Phi, 0), new(0, -1, Phi), new(0, 1, Phi), new(0, -1, -Phi), new(0, 1, -Phi), new(Phi, 0, -1), new(Phi, 0, 1), new(-Phi, 0, -1), new(-Phi, 0, 1) },
            new[] { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 });

        public static MeshDraft Octahedron(float r, int detail) => Polyhedron(r, detail,
            new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back },
            new[] { 0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, 1, 2, 5, 1, 5, 3, 1, 3, 4, 1, 4, 2 });

        public static MeshDraft Dodecahedron(float r) => Polyhedron(r, 0,
            new Vector3[]
            {
                new(-1, -1, -1), new(-1, -1, 1), new(-1, 1, -1), new(-1, 1, 1), new(1, -1, -1), new(1, -1, 1), new(1, 1, -1), new(1, 1, 1),
                new(0, -InvPhi, -Phi), new(0, -InvPhi, Phi), new(0, InvPhi, -Phi), new(0, InvPhi, Phi), new(-InvPhi, -Phi, 0), new(-InvPhi, Phi, 0), new(InvPhi, -Phi, 0), new(InvPhi, Phi, 0),
                new(-Phi, 0, -InvPhi), new(Phi, 0, -InvPhi), new(-Phi, 0, InvPhi), new(Phi, 0, InvPhi),
            },
            new[]
            {
                3, 11, 7, 3, 7, 15, 3, 15, 13, 7, 19, 17, 7, 17, 6, 7, 6, 15, 17, 4, 8, 17, 8, 10, 17, 10, 6, 8, 0, 16, 8, 16, 2, 8, 2, 10, 0, 12, 1, 0, 1, 18, 0, 18, 16, 6, 10, 2, 6, 2, 13, 6, 13, 15,
                2, 16, 18, 2, 18, 3, 2, 3, 13, 18, 1, 9, 18, 9, 11, 18, 11, 3, 4, 14, 12, 4, 12, 0, 4, 0, 8, 11, 9, 5, 11, 5, 19, 11, 19, 7, 19, 5, 14, 19, 14, 4, 19, 4, 17, 1, 12, 14, 1, 14, 5, 1, 5, 9,
            });

        static MeshDraft Polyhedron(float r, int detail, Vector3[] corners, int[] faces)
        {
            int cols = detail + 1;
            var p = new List<Vector3>();
            for (int f = 0; f < faces.Length; f += 3)
            {
                Vector3 a = corners[faces[f]], b = corners[faces[f + 1]], c = corners[faces[f + 2]];
                Vector3 At(int i, int j)
                {
                    Vector3 aj = Vector3.Lerp(a, c, i / (float)cols), bj = Vector3.Lerp(b, c, i / (float)cols);
                    return i == cols ? aj : Vector3.Lerp(aj, bj, j / (float)(cols - i));
                }
                for (int i = 0; i < cols; i++)
                    for (int j = 0; j < 2 * (cols - i) - 1; j++)
                    {
                        int k = j / 2;
                        p.AddRange(j % 2 == 0 ? new[] { At(i, k + 1), At(i + 1, k), At(i, k) } : new[] { At(i, k + 1), At(i + 1, k + 1), At(i + 1, k) });
                    }
            }
            var n = p.Select(v => v.normalized).ToArray();
            return new(n.Select(v => v * r).ToArray(), n, Enumerable.Range(0, n.Length).ToArray());
        }
    }
}
