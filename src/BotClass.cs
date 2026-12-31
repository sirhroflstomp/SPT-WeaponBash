using System;
using EFT;

namespace WeaponBash
{
    /// <summary>How long a bot takes to clear a jam, going by what kind of bot it is.</summary>
    internal static class BotClass
    {
        private const float Scav = 6f, Other = 3.5f, Elite = 2f, Spread = 0.2f;

        internal static float UnjamSeconds(Player bot) => Typical(bot) * UnityEngine.Random.Range(1f - Spread, 1f + Spread);

        private static float Typical(Player bot)
        {
            try
            {
                object info = PlayerMotion.Get(PlayerMotion.Get(bot, "Profile"), "Info");
                string role = PlayerMotion.Get(PlayerMotion.Get(info, "Settings"), "Role")?.ToString();
                string side = PlayerMotion.Get(info, "Side")?.ToString();
                if (role == null) Il2Cpp.WarnOnce("Bot role not readable: unjam times go by side only");
                role = (role ?? "").ToLowerInvariant();

                // Bosses, the two Goons who are listed as followers, and PMCs. "pmcBot" is a Raider, not a PMC.
                if (role.StartsWith("boss") || role == "followerbigpipe" || role == "followerbirdeye") return Elite;
                if (role == "pmcusec" || role == "pmcbear" || side == "Usec" || side == "Bear") return Elite;

                if (role.Contains("assault") || role.Contains("marksman") || role.StartsWith("infected")) return Scav;
                if (role.Length == 0) return side == "Savage" ? Scav : Other;

                return Other; // guards, Raiders, Rogues, Cultists and the rest
            }
            catch (Exception e)
            {
                Il2Cpp.WarnOnce("Bot class check failed", e);
                return Other;
            }
        }
    }
}
