using UnityEngine;

namespace WeaponBash
{
    /// <summary>The numbers behind the bash and the charge: the fixed values, and the formulas that use the settings.</summary>
    internal static class Tuning
    {
        // Fixed values, with no setting.
        internal const float Penetration = 1f;        // the same as the game's own knife hit
        internal const float Cooldown = 0.35f;
        internal const float LowErgo = 40f;          // machine guns under this use the barrel prod
        internal const float OverheadTime = 0.75f;   // the overhead swing takes this share of the usual time
        internal const int CompactLength = 2;         // cells
        internal const float ChargeShift = 0.10f;
        internal const float ChargeFullSprint = 5f;
        internal const float LightKg = 10f, HeavyKg = 70f;
        internal const float DoorConcussion = 4f, DoorConcussionIntensity = 1f;
        internal const float SprintSpeedThreshold = 3.5f;
        internal const float BayonetRaise = 0.12f, BayonetShift = 0.15f, BayonetRoll = 70f;
        internal const float OverheadBoost = 1.15f;

        /// <summary>0 at 10 kg or less, 1 at 70 kg or more. Halfway if the weight cannot be read.</summary>
        internal static float Heaviness(float kg) => kg < 0f ? 0.5f : Mathf.InverseLerp(LightKg, HeavyKg, kg);

        /// <summary>A value that a percentage bonus raises. <paramref name="share"/> is 0 to 1: how much of the bonus is earned.</summary>
        internal static float Raised(float baseValue, float bonusPercent, float share) =>
            baseValue * (1f + bonusPercent / 100f * share);

        /// <summary>A time or cost that a percentage bonus lowers. 100% halves it.</summary>
        internal static float Lowered(float baseValue, float bonusPercent, float share) =>
            baseValue / (1f + bonusPercent / 100f * share);

        /// <summary>How strong a charge is, 0 to 1, for bursting locked doors.</summary>
        internal static float Momentum(float sprintT, float heaviness) => sprintT * (0.4f + 0.6f * heaviness);

        /// <summary>0.5 m for a gun 1 cell long, up to 1.2 m at 6 cells or more.</summary>
        internal static float Reach(int cells) => Mathf.Lerp(0.5f, 1.2f, (cells - 1) / 5f);

        internal const float WorldReach = 1.3f;     // swings mark walls and props at least this far out

        /// <summary>No charge moves you less than this (m), however short the run-up or heavy the load.</summary>
        internal const float MinLunge = 1.5f;

        /// <summary>How long the lunge takes (s): a heavy player's is a short burst.</summary>
        internal static float LungeTime(float heaviness) => Mathf.Lerp(0.45f, 0.2f, heaviness);

        /// <summary>The skid after a charge: lighter slides further and for longer. A heavy one stops dead.</summary>
        internal static float Skid(float heaviness) => Mathf.Lerp(2f, 0.1f, heaviness);
        internal static float SkidTime(float heaviness) => Mathf.Lerp(0.8f, 0.15f, heaviness);

        /// <summary>How much of the full charge distance a run-up gives: all of it at full momentum.</summary>
        internal static float SprintShare(float sprintT) => Mathf.Lerp(0.8f, 3f, sprintT) / 3f;

        /// <summary>The extra lunge through a door: longer sprint and lighter load go further.</summary>
        internal static float DoorLunge(float sprintT, float heaviness) =>
            Mathf.Lerp(0.3f, 1.2f, sprintT) * Mathf.Lerp(1f, 0.6f, heaviness);
    }
}
