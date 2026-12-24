using System;
using System.Collections.Generic;
using System.Globalization;

namespace Saltlight.Logic
{
    /// <summary>One night's figures.</summary>
    public sealed class NightReport
    {
        public int Night, Saved, Total, Lost, Burned, SaltEarned;
        public float FlameStart, FlameEnd;
        public bool BossSlain;
    }

    public readonly struct FinalReport
    {
        public readonly int Night, Ships, Burned, Score;
        public readonly bool NewBest;
        public FinalReport(int night, int ships, int burned, int score, bool newBest) => (Night, Ships, Burned, Score, NewBest) = (night, ships, burned, score, newBest);
    }

    public readonly struct BestWatch
    {
        public readonly int Night, Score;
        public BestWatch(int night, int score) => (Night, Score) = (night, score);
    }

    /// <summary>The keeper's voice: numbers and nights turned into plain prose.</summary>
    public static class KeepersLog
    {
        static readonly string[] Words = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
        static readonly string[] Weather =
        {
            "Wind from the north-east, rain in sheets.",
            "A black squall all night, the glass still falling.",
            "Heavy seas, and hail before the turn of the tide.",
            "Fog came in after midnight, then the rain.",
            "Lightning out on the banks until the small hours.",
            "The swell ran high and the wind backed west.",
        };

        public static string Number(double n) => Math.Floor(n + 0.5).ToString("N0", CultureInfo.InvariantCulture);
        static string Word(int n) => n >= 0 && n < Words.Length ? Words[n] : n.ToString(CultureInfo.InvariantCulture);
        static string Cap(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        public static string Clock(double seconds)
        {
            int s = Math.Max(0, (int)Math.Ceiling(seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        public static string Entry(NightReport r)
        {
            var lines = new List<string> { Weather[(r.Night - 1) % Weather.Length] };
            if (r.Total > 0 && r.Saved == r.Total) lines.Add("Every ship made harbour.");
            else if (r.Saved == 0) lines.Add("No ship found the harbour.");
            else lines.Add($"{Cap(Word(r.Saved))} of {Word(r.Total)} ships made harbour.");
            if (r.Lost > 0) lines.Add($"{Cap(Word(r.Lost))} {(r.Lost == 1 ? "was" : "were")} lost to the rocks or the Gloam.");
            if (r.BossSlain) lines.Add("The Maw went down with its lure burnt out.");
            lines.Add($"The lamp burned {(r.Burned > 0 ? Number(r.Burned) : "none")} of the Gloam.");
            float hurt = r.FlameStart - r.FlameEnd;
            lines.Add(hurt <= 0f ? "The tower stands untouched." : hurt < 20f ? "The tower took a few blows." : "The tower is badly hurt.");
            return string.Join(" ", lines);
        }

        public static string Epitaph(FinalReport r) =>
            $"{Cap(Word(r.Ships))} {(r.Ships == 1 ? "ship" : "ships")} came home under your lamp, and {(r.Burned > 0 ? Number(r.Burned) : "none")} of the Gloam burned. Final score {Number(r.Score)}.";

        public static string Best(BestWatch b) => b.Night > 0 ? $"Longest watch: night {b.Night}. Best score: {Number(b.Score)}." : "No watch kept yet.";
    }
}
