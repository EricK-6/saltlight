using System;
using System.Collections.Generic;

namespace Saltlight.Logic
{
    public enum UpgradeId { Lens, Wick, Gears, Fins, Flares, Horn, Twin }

    public sealed class UpgradeDef
    {
        public readonly UpgradeId Id;
        public readonly string Name, Blurb;
        public readonly int Max;
        public readonly double Base, Growth;
        public UpgradeDef(UpgradeId id, string name, int max, double @base, double growth, string blurb) =>
            (Id, Name, Max, Base, Growth, Blurb) = (id, name, max, @base, growth, blurb);
    }

    /// <summary>Upgrade levels. Immutable: buying returns a new set.</summary>
    public sealed class Levels
    {
        public static readonly Levels Zero = new(new int[Upgrades.All.Count]);
        readonly int[] values;
        Levels(int[] values) => this.values = values;
        public int this[UpgradeId id] => values[(int)id];

        public Levels With(UpgradeId id, int level)
        {
            var copy = (int[])values.Clone();
            copy[(int)id] = level;
            return new Levels(copy);
        }
    }

    /// <summary>The numbers the game uses, derived from the upgrade levels.</summary>
    public sealed class Stats
    {
        public readonly float Spread, Dps, TurnRate, HeatCap, CoolRate, FlareRecharge, HornCooldown, HornRadius, TwinPower;
        public readonly int MaxFlares;
        public readonly bool Horn;

        public Stats(Levels lv)
        {
            Spread = 0.075f * (1f + 0.14f * lv[UpgradeId.Lens]);
            Dps = 1f + 0.22f * lv[UpgradeId.Wick];
            TurnRate = 1.75f * (1f + 0.22f * lv[UpgradeId.Gears]);
            HeatCap = 3.2f * (1f + 0.35f * lv[UpgradeId.Fins]);
            CoolRate = 0.75f * (1f + 0.25f * lv[UpgradeId.Fins]);
            MaxFlares = 2 + lv[UpgradeId.Flares];
            FlareRecharge = 15f * (1f - 0.12f * lv[UpgradeId.Flares]);
            int horn = lv[UpgradeId.Horn], extra = Math.Max(0, horn - 1);
            Horn = horn > 0;
            HornCooldown = 34f - 6f * extra;
            HornRadius = 30f + 6f * extra;
            TwinPower = lv[UpgradeId.Twin] switch { 0 => 0f, 1 => 0.35f, _ => 0.6f };
        }
    }

    /// <summary>The keeper's upgrades, bought with salt at dawn.</summary>
    public static class Upgrades
    {
        public const float RepairAmount = 35f;

        public static readonly IReadOnlyList<UpgradeDef> All = new[]
        {
            new UpgradeDef(UpgradeId.Lens, "Wider Lens", 5, 30, 1.65, "A broader pool of light on the water."),
            new UpgradeDef(UpgradeId.Wick, "Whale-oil Wick", 5, 35, 1.7, "The beam burns the Gloam faster."),
            new UpgradeDef(UpgradeId.Gears, "Brass Gears", 4, 25, 1.6, "The lamp swings round quicker."),
            new UpgradeDef(UpgradeId.Fins, "Cooling Fins", 3, 30, 1.6, "Focus longer before the lamp overheats."),
            new UpgradeDef(UpgradeId.Flares, "Flare Rack", 4, 40, 1.75, "One more flare, restocked faster."),
            new UpgradeDef(UpgradeId.Horn, "Foghorn", 3, 60, 1.8, "Press F: drives the Gloam back and calls lost ships."),
            new UpgradeDef(UpgradeId.Twin, "Second Lens", 2, 140, 1.9, "A turning lens that sweeps the sea on its own."),
        };

        public static int RepairCost(int night) => 20 + 8 * night;

        /// <summary>Cost of the next level, or null once maxed.</summary>
        public static int? CostOf(UpgradeId id, int level)
        {
            var def = All[(int)id];
            return level >= def.Max ? null : (int)Math.Floor(def.Base * Math.Pow(def.Growth, level) + 0.5);
        }

        /// <summary>Buy one level. Returns the inputs unchanged when it is maxed or too dear.</summary>
        public static (bool ok, Levels levels, int salt) Buy(Levels levels, int salt, UpgradeId id) =>
            CostOf(id, levels[id]) is { } cost && cost <= salt ? (true, levels.With(id, levels[id] + 1), salt - cost) : (false, levels, salt);
    }
}
