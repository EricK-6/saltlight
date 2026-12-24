using UnityEngine;
using UnityEngine.UIElements;

namespace Saltlight
{
    /// <summary>A ring that fills clockwise from the top: ship bearings, lamp heat, the foghorn's wait.</summary>
    [UxmlElement]
    public partial class Ring : VisualElement
    {
        float fraction = 1f;
        Color track = Color.clear;
        bool dashed;

        [UxmlAttribute] public float Radius { get; set; } = 11f;
        [UxmlAttribute] public float Thickness { get; set; } = 2.5f;

        public float Fraction
        {
            get => fraction;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, fraction)) return;
                fraction = value;
                MarkDirtyRepaint();
            }
        }

        [UxmlAttribute]
        public Color Track
        {
            get => track;
            set
            {
                if (value == track) return;
                track = value;
                MarkDirtyRepaint();
            }
        }

        public bool Dashed
        {
            get => dashed;
            set
            {
                if (value == dashed) return;
                dashed = value;
                MarkDirtyRepaint();
            }
        }

        public Ring()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            var p = context.painter2D;
            p.lineWidth = Thickness;
            var centre = contentRect.center;
            if (track.a > 0f)
            {
                p.strokeColor = track;
                p.BeginPath();
                p.Arc(centre, Radius, 0f, 360f);
                p.Stroke();
            }
            if (fraction <= 0f) return;
            p.strokeColor = resolvedStyle.color;
            const int dashes = 12;
            for (int i = 0; i < (dashed ? dashes : 1); i++)
            {
                float from = -90f + (dashed ? i * 360f / dashes : 0f);
                p.BeginPath();
                p.Arc(centre, Radius, from, from + (dashed ? 360f / dashes * 0.45f : 360f * fraction));
                p.Stroke();
            }
        }
    }

    /// <summary>The two line icons in the tally: a ship under sail and a block of salt.</summary>
    [UxmlElement]
    public partial class Icon : VisualElement
    {
        public enum Shape { Ship, Salt }

        [UxmlAttribute] public Shape Kind { get; set; }

        public Icon()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            var p = context.painter2D;
            float k = contentRect.width / 24f;
            Vector2 At(float x, float y) => new Vector2(x, y) * k;
            p.lineWidth = 1.5f * k;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            p.strokeColor = resolvedStyle.color;
            p.BeginPath();
            if (Kind == Shape.Ship)
            {
                Line(p, true, At(3, 15), At(21, 15), At(18, 19), At(6, 19));
                Line(p, false, At(12, 3), At(12, 14));
                p.MoveTo(At(12, 4));
                p.BezierCurveTo(At(15, 6), At(17, 9), At(17, 13));
                p.LineTo(At(12, 13));
                p.MoveTo(At(12, 5));
                p.BezierCurveTo(At(9.5f, 7), At(8, 9.5f), At(8, 13));
                p.LineTo(At(12, 13));
            }
            else
            {
                Line(p, true, At(12, 3), At(19, 7), At(19, 17), At(12, 21), At(5, 17), At(5, 7));
                Line(p, false, At(5, 7), At(12, 11), At(19, 7));
                Line(p, false, At(12, 11), At(12, 21));
            }
            p.Stroke();
        }

        static void Line(Painter2D p, bool close, params Vector2[] points)
        {
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            if (close) p.ClosePath();
        }
    }

    /// <summary>A left-to-right fade in the element's own text colour, transparent at FadeEnd.</summary>
    [UxmlElement]
    public partial class Fade : VisualElement
    {
        static readonly ushort[] Indices = { 0, 1, 2, 2, 1, 3, 2, 3, 4, 4, 3, 5 };

        [UxmlAttribute] public float Start { get; set; } = 1f;
        [UxmlAttribute] public float Middle { get; set; } = 1f;
        [UxmlAttribute] public float End { get; set; }
        [UxmlAttribute] public float MiddleAt { get; set; } = 0.5f;
        [UxmlAttribute] public float EndAt { get; set; } = 1f;

        public Fade()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            var r = contentRect;
            var tint = resolvedStyle.color;
            var mesh = context.Allocate(6, Indices.Length);
            void Column(float at, float alpha)
            {
                var c = new Color(tint.r, tint.g, tint.b, tint.a * alpha);
                float x = r.xMin + r.width * at;
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, r.yMax, Vertex.nearZ), tint = c });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, r.yMin, Vertex.nearZ), tint = c });
            }
            Column(0f, Start);
            Column(MiddleAt, Middle);
            Column(EndAt, End);
            mesh.SetAllIndices(Indices);
        }
    }
}
