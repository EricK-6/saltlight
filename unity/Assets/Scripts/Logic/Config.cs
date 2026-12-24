namespace Saltlight.Logic
{
    /// <summary>World layout and tuning. North is -z here, as in the original; World.At() mirrors z for Unity.</summary>
    public static class Config
    {
        public const float LampX = -2.5f, LampY = 14.35f, LampZ = 0.5f;
        public const float IslandX = 0f, IslandZ = 0f, IslandR = 8.2f;
        public const float IslandRadiusX = 9.6f, IslandRadiusZ = 7.9f;
        public const float HarborX = 9.6f, HarborZ = -11.6f;
        public const float RangeMin = 8f, RangeMax = 135f;
        public const float FlameMax = 100f;
        public const int MaxReefs = 24, MaxLanterns = 14, MaxFlaresAloft = 4;
    }

    public enum ShadeKind { Wisp, Flicker, Brute }

    public readonly struct ShadeDef
    {
        public readonly float Hp, Speed, Radius, Damage, Hover;
        public readonly int Salt, Score;

        ShadeDef(float hp, float speed, float radius, float damage, int salt, int score, float hover) =>
            (Hp, Speed, Radius, Damage, Salt, Score, Hover) = (hp, speed, radius, damage, salt, score, hover);

        static readonly ShadeDef[] Defs =
        {
            new(1.2f, 3.7f, 0.9f, 4f, 1, 10, 0.7f),
            new(2.0f, 5.4f, 0.8f, 7f, 3, 30, 1.2f),
            new(11f, 1.5f, 2.0f, 18f, 6, 60, -0.7f),
        };

        public static ShadeDef Of(ShadeKind kind) => Defs[(int)kind];
    }

    public static class ShipDef
    {
        public const float Speed = 3.1f, SightDecay = 0.05f, SightGain = 0.95f, LostAt = 0.35f, HullDrain = 0.2f;
        public const float LossFlame = 6f, Radius = 1.3f;
        public const int Salt = 10, Score = 100;
    }

    public static class FlareDef
    {
        public const float Radius = 9f, Dps = 1.6f, Life = 3.8f, Stun = 2.0f, Flight = 0.75f;
    }

    public static class HornDef
    {
        public const float Push = 10f, Stun = 2.5f, Sight = 0.6f;
    }

    public static class BossDef
    {
        public const float Hp = 60f, HpPerBoss = 25f, Speed = 1.15f, StopAt = 40f, SpitEvery = 6.5f, Damage = 45f;
        public const int Salt = 50, Score = 1500;
    }
}
