using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace WeaponBash
{
    /// <summary>
    /// Normally the quick-melee key makes the game swap in a knife (Player.SetInHandsForQuickUse). While a firearm
    /// is in hand this skips that swap and does a weapon bash instead.
    /// </summary>
    internal class ReplaceMeleePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var m = typeof(Player)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == "SetInHandsForQuickUse"
                                     && x.GetParameters().Length == 2
                                     && x.GetParameters()[0].ParameterType.Name == "KnifeComponent");
            if (m == null)
                Plugin.Log.LogWarning("Could not hook the game's quick-melee key, so the game will still pull out a knife. In the config menu, set 'Fallback bash key' (under 1. General) and unbind the game's melee key.");
            return m;
        }

        [PatchPrefix]
        private static bool Prefix(Player __instance)
        {
            if (!Plugin.Enabled.Value || !Plugin.ReplaceGameMelee.Value) return true;

            var player = BashController.MainPlayer();
            if (player == null || !ReferenceEquals(__instance, player)) return true;

            if (BashController.IsMelee(player)) { BashController.Instance?.TryMeleeCharge(player); return true; }

            // Only replace it while a gun is in hand. Grenades, meds and so on keep the game's quick kick.
            if (!(player.HandsController is Player.FirearmController)) return true;

            BashController.Instance?.TryBash(player);
            return false; // skip the knife swap
        }
    }
}
