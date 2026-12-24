using UnityEngine;

namespace Saltlight
{
    /// <summary>Every material the game draws with. Runtime code copies them, so the assets never change in play.</summary>
    [CreateAssetMenu(menuName = "Saltlight/Look")]
    public sealed class Look : ScriptableObject
    {
        public Material painted, fading, ocean, sky, rain, cone, bolt, shade;
        public Material sparks, smoke, eyes, glow, glare;

        static readonly int TintId = Shader.PropertyToID("_Tint"), GlowId = Shader.PropertyToID("_Glow"), RoughnessId = Shader.PropertyToID("_Roughness"), UnlitId = Shader.PropertyToID("_Unlit"), CullId = Shader.PropertyToID("_Cull");

        public static Material Copy(Material source, float roughness, Vector3? tint = null, Vector3? glow = null, bool twoSided = false)
        {
            var m = new Material(source);
            m.SetFloat(RoughnessId, roughness);
            m.SetVector(TintId, tint ?? Vector3.one);
            m.SetVector(GlowId, glow ?? Vector3.zero);
            m.SetFloat(CullId, twoSided ? 0f : 2f);
            return m;
        }

        public static Material Unlit(Material source, Vector3 tint)
        {
            var m = new Material(source);
            m.SetFloat(UnlitId, 1f);
            m.SetVector(TintId, tint);
            return m;
        }

        public static MeshRenderer Place(string name, Mesh mesh, Material material, Transform parent, Vector3 position = default, Quaternion? rotation = null)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation ?? Quaternion.identity);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }
    }
}
