using Saltlight.Logic;
using UnityEngine;

namespace Saltlight
{
    /// <summary>
    /// The lamp's beam: an oblique light cone from the lens to a pool on the water. One matrix maps a unit cone
    /// onto the lit pool, so the cone, the pool, the rain sparkle and the hit test all agree.
    /// </summary>
    public sealed class Beam
    {
        public static readonly Vector3 Lamp = new(Config.LampX, Config.LampY, Config.LampZ);
        static readonly int ConeId = Shader.PropertyToID("_Cone"), InverseId = Shader.PropertyToID("_ConeInverse"), TintId = Shader.PropertyToID("_Tint"), PowerId = Shader.PropertyToID("_Power");
        const float CoreWidth = 0.42f;
        static Mesh cone;

        readonly Vector3 color;
        readonly bool glare;
        readonly int spot;
        readonly Material material;
        readonly MaterialPropertyBlock outer = new(), core = new();

        public Pool Pool { get; private set; } = new(0f, -30f, 4f);
        public float Power { get; private set; } = 1f;
        /// <summary>Sea to unit cone, for lighting the rain.</summary>
        public Matrix4x4 Inverse { get; private set; } = Matrix4x4.identity;

        public Beam(Material material, Vector3 color, int spot, bool glare)
        {
            (this.material, this.color, this.spot, this.glare) = (material, color, spot, glare);
            if (cone == null) cone = UnitCone();
        }

        /// <summary>Apex at the origin, base circle of radius 1 at z = 1. Left in sea axes: the shader mirrors it.</summary>
        static Mesh UnitCone()
        {
            var draft = Solids.Cylinder(1f, 0f, 1f, 48, 10, true).Moved(0f, 0.5f, 0f).TurnedX(Mathf.PI / 2f);
            var mesh = draft.ToMesh("Beam cone");
            mesh.SetVertices(System.Array.ConvertAll(mesh.vertices, Sea.ToUnity));
            mesh.SetNormals(System.Array.ConvertAll(mesh.normals, Sea.ToUnity));
            return mesh;
        }

        public void Set(float yaw, float dist, float r, float power, Vector3 eye, Lights lights, Effects fx)
        {
            float px = Lamp.x + Mathf.Sin(yaw) * dist, pz = Lamp.z - Mathf.Cos(yaw) * dist;
            Pool = new Pool(px, pz, r);
            Power = power;
            Inverse = Shape(outer, yaw, r, 0.2f * power);
            Shape(core, yaw, r * CoreWidth, 0.3f * power);

            float slant = BeamMath.Hypot(dist, Lamp.y);
            lights.SetSpot(spot, Lamp, new Vector3(px, 0f, pz), Mathf.Min(1.2f, Mathf.Atan(r * 1.25f / slant)), color * (9f * power));
            if (glare) AddGlare(yaw, power, eye, fx.Glare);
        }

        Matrix4x4 Shape(MaterialPropertyBlock block, float yaw, float r, float power)
        {
            float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
            var m = Matrix4x4.identity;
            m.SetRow(0, new Vector4(c * r, s * r, Pool.X - Lamp.x, Lamp.x));
            m.SetRow(1, new Vector4(0f, 0f, -Lamp.y, Lamp.y));
            m.SetRow(2, new Vector4(s * r, -c * r, Pool.Z - Lamp.z, Lamp.z));
            var inverse = m.inverse;
            block.SetMatrix(ConeId, m);
            block.SetMatrix(InverseId, inverse);
            block.SetVector(TintId, color * 1.6f);
            block.SetFloat(PowerId, power);
            return inverse;
        }

        /// <summary>The lens flares hardest when the beam swings toward the viewer.</summary>
        void AddGlare(float yaw, float power, Vector3 eye, Billboards layer)
        {
            var toEye = new Vector3(eye.x - Lamp.x, 0f, eye.z - Lamp.z).normalized;
            float facing = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(yaw) * toEye.x - Mathf.Cos(yaw) * toEye.z), 6f), p = Mathf.Min(1.4f, power);
            layer.Add(Lamp, Vector2.one * ((6f + 22f * facing) * (0.4f + 0.6f * p)), color * 2.2f, (0.55f + 0.45f * facing) * p);
            layer.Add(Lamp, new Vector2((10f + 60f * facing) * p, 0.9f + 1.6f * facing), color * 1.4f, (0.25f + 0.6f * facing) * p);
        }

        public void Draw()
        {
            if (Power <= 0.01f) return;
            Graphics.RenderMesh(new RenderParams(material) { worldBounds = Sea.Everywhere, matProps = outer }, cone, 0, Matrix4x4.identity);
            Graphics.RenderMesh(new RenderParams(material) { worldBounds = Sea.Everywhere, matProps = core }, cone, 0, Matrix4x4.identity);
        }
    }
}
