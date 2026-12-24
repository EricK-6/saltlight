using Saltlight.Logic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Saltlight
{
    /// <summary>The player's choices and best watch. Saved data is outside the game's control, so it is clamped on the way in.</summary>
    public sealed class Settings
    {
        const string Prefix = "saltlight.";

        public readonly float Volume;
        public readonly bool HighQuality, Shake, SoftFlash;

        public Settings(float volume, bool highQuality, bool shake, bool softFlash) => (Volume, HighQuality, Shake, SoftFlash) = (Mathf.Clamp01(volume), highQuality, shake, softFlash);

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SaltlightReducedMotion();
        static bool ReducedMotion => SaltlightReducedMotion() != 0;
#else
        // shortcut: Unity has no call for the Mac setting; needs a native plugin, or the player uses the Settings screen
        static bool ReducedMotion => false;
#endif

        public static Settings Load()
        {
            bool strong = SystemInfo.processorCount > 4 && !Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer && !Application.isMobilePlatform;
            float volume = PlayerPrefs.GetFloat(Prefix + "volume", 0.8f);
            return new Settings(float.IsNaN(volume) ? 0.8f : volume, Flag("high", strong), Flag("shake", !ReducedMotion), Flag("softFlash", ReducedMotion));
        }

        public void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "volume", Volume);
            SetFlag("high", HighQuality);
            SetFlag("shake", Shake);
            SetFlag("softFlash", SoftFlash);
            PlayerPrefs.Save();
        }

        public static BestWatch LoadBest() => new(Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "best.night", 0), 0, 999), Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "best.score", 0), 0, 1_000_000_000));

        public static void SaveBest(BestWatch best)
        {
            PlayerPrefs.SetInt(Prefix + "best.night", best.Night);
            PlayerPrefs.SetInt(Prefix + "best.score", best.Score);
            PlayerPrefs.Save();
        }

        static bool Flag(string key, bool fallback) => PlayerPrefs.GetInt(Prefix + key, fallback ? 1 : 0) != 0;
        static void SetFlag(string key, bool on) => PlayerPrefs.SetInt(Prefix + key, on ? 1 : 0);
    }
}
