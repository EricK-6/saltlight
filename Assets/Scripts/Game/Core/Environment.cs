using UnityEngine;

namespace Saltlight
{
    /// <summary>Weather shared by every shader, so one write updates the whole scene.</summary>
    public sealed class Environment
    {
        static readonly int TimeId = Shader.PropertyToID("_SaltTime"), FlashId = Shader.PropertyToID("_SaltFlash"), DawnId = Shader.PropertyToID("_SaltDawn"),
            StormId = Shader.PropertyToID("_SaltStorm"), FogColorId = Shader.PropertyToID("_SaltFogColor"), FogDensityId = Shader.PropertyToID("_SaltFogDensity");

        public float Time, Flash, Dawn, Storm = 1f, FogDensity = 0.0088f;
        public Vector3 FogColor;

        public void Push()
        {
            Shader.SetGlobalFloat(TimeId, Time);
            Shader.SetGlobalFloat(FlashId, Flash);
            Shader.SetGlobalFloat(DawnId, Dawn);
            Shader.SetGlobalFloat(StormId, Storm);
            Shader.SetGlobalVector(FogColorId, FogColor);
            Shader.SetGlobalFloat(FogDensityId, FogDensity);
        }
    }

    /// <summary>One end of the night-to-dawn blend, in linear colour.</summary>
    public readonly struct Palette
    {
        public readonly Vector3 Fog, Zenith, CloudDark, CloudLit, Deep, HemiSky, HemiGround, Key;
        public readonly float Hemi, KeyIntensity, FogDensity;

        Palette(Vector3 fog, Vector3 zenith, Vector3 cloudDark, Vector3 cloudLit, Vector3 deep, Vector3 hemiSky, Vector3 hemiGround, float hemi, Vector3 key, float keyIntensity, float fogDensity) =>
            (Fog, Zenith, CloudDark, CloudLit, Deep, HemiSky, HemiGround, Hemi, Key, KeyIntensity, FogDensity) = (fog, zenith, cloudDark, cloudLit, deep, hemiSky, hemiGround, hemi, key, keyIntensity, fogDensity);

        public static readonly Palette Night = new(new(0.016f, 0.024f, 0.036f), new(0.004f, 0.006f, 0.011f), new(0.01f, 0.013f, 0.02f), new(0.045f, 0.05f, 0.066f), new(0.012f, 0.026f, 0.04f),
            new(0.26f, 0.33f, 0.5f), new(0.03f, 0.035f, 0.045f), 1f, new(0.5f, 0.6f, 0.85f), 0.45f, 0.0088f);
        public static readonly Palette Dawn = new(new(0.42f, 0.26f, 0.22f), new(0.06f, 0.1f, 0.22f), new(0.16f, 0.1f, 0.12f), new(0.95f, 0.5f, 0.32f), new(0.03f, 0.07f, 0.1f),
            new(1f, 0.72f, 0.58f), new(0.18f, 0.14f, 0.16f), 1.6f, new(1f, 0.66f, 0.42f), 2.2f, 0.0046f);

        public static readonly Vector3 SunDir = new Vector3(0.62f, 0.06f, -1f).normalized;
        /// <summary>A moon behind the overcast, upper left of the view, so the tower has a lit side.</summary>
        public static readonly Vector3 MoonDir = new Vector3(-0.55f, 0.75f, 0.35f).normalized;
        public static readonly Vector3 SunColor = new(1f, 0.62f, 0.32f);

        public static Palette Blend(in Palette a, in Palette b, float k) => new(
            Vector3.Lerp(a.Fog, b.Fog, k), Vector3.Lerp(a.Zenith, b.Zenith, k), Vector3.Lerp(a.CloudDark, b.CloudDark, k), Vector3.Lerp(a.CloudLit, b.CloudLit, k), Vector3.Lerp(a.Deep, b.Deep, k),
            Vector3.Lerp(a.HemiSky, b.HemiSky, k), Vector3.Lerp(a.HemiGround, b.HemiGround, k), Mathf.Lerp(a.Hemi, b.Hemi, k), Vector3.Lerp(a.Key, b.Key, k), Mathf.Lerp(a.KeyIntensity, b.KeyIntensity, k),
            Mathf.Lerp(a.FogDensity, b.FogDensity, k));
    }

    /// <summary>The lights the Painted shader reads. Positions are in Unity space.</summary>
    public sealed class Lights
    {
        public enum Point { Lamp, Cottage, FlareA, FlareB }

        static readonly int KeyDirId = Shader.PropertyToID("_KeyDir"), KeyColorId = Shader.PropertyToID("_KeyColor"), BoltDirId = Shader.PropertyToID("_BoltDir"), BoltColorId = Shader.PropertyToID("_BoltColor"),
            HemiSkyId = Shader.PropertyToID("_HemiSky"), HemiGroundId = Shader.PropertyToID("_HemiGround"), PointPosId = Shader.PropertyToID("_PointPos"), PointColorId = Shader.PropertyToID("_PointColor"),
            SpotPosId = Shader.PropertyToID("_SpotPos"), SpotDirId = Shader.PropertyToID("_SpotDir"), SpotColorId = Shader.PropertyToID("_SpotColor");
        static readonly Vector3 BoltTint = Tone.Linear("#b9c9ff");

        readonly Vector4[] pointPos = new Vector4[4], pointColor = new Vector4[4], spotDir = new Vector4[2], spotColor = new Vector4[2];

        public void SetPoint(Point which, Vector3 sea, Vector3 color, float cutoff, float decay)
        {
            var p = Sea.ToUnity(sea);
            pointPos[(int)which] = new Vector4(p.x, p.y, p.z, cutoff);
            pointColor[(int)which] = new Vector4(color.x, color.y, color.z, decay);
        }

        /// <summary>A spot from the lamp toward a point on the water.</summary>
        public void SetSpot(int index, Vector3 lamp, Vector3 target, float angle, Vector3 color)
        {
            const float penumbra = 0.55f;
            var toLamp = Sea.ToUnity((lamp - target).normalized);
            spotDir[index] = new Vector4(toLamp.x, toLamp.y, toLamp.z, Mathf.Cos(angle));
            spotColor[index] = new Vector4(color.x, color.y, color.z, Mathf.Cos(angle * (1f - penumbra)));
        }

        public void SetSky(in Palette p, float dawn, float flash, Vector3 flashDir)
        {
            Shader.SetGlobalVector(HemiSkyId, p.HemiSky * p.Hemi);
            Shader.SetGlobalVector(HemiGroundId, p.HemiGround * p.Hemi);
            Shader.SetGlobalVector(KeyDirId, Sea.ToUnity(Vector3.Lerp(Palette.MoonDir, Palette.SunDir, dawn).normalized));
            Shader.SetGlobalVector(KeyColorId, p.Key * p.KeyIntensity);
            Shader.SetGlobalVector(BoltDirId, Sea.ToUnity(flashDir));
            Shader.SetGlobalVector(BoltColorId, BoltTint * (flash * 3.5f));
        }

        public void Push(Vector3 lamp)
        {
            Shader.SetGlobalVectorArray(PointPosId, pointPos);
            Shader.SetGlobalVectorArray(PointColorId, pointColor);
            Shader.SetGlobalVector(SpotPosId, Sea.ToUnity(lamp));
            Shader.SetGlobalVectorArray(SpotDirId, spotDir);
            Shader.SetGlobalVectorArray(SpotColorId, spotColor);
        }
    }
}
