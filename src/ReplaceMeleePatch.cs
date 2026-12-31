using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace WeaponBash
{
    /// <summary>
    /// Normally the quick-melee key makes the game swap in a knife (Player.SetInHandsForQuickUse). While a firearm
    /// or a grenade is in hand this skips that swap and does a weapon bash (or a punch) instead.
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
            if (m == null) Il2Cpp.WarnOnce("Player.SetInHandsForQuickUse not found");
            return m;
        }

        [PatchPrefix]
        private static bool Prefix(Player __instance)
        {
            if (!Plugin.Enabled.Value) return true;

            var player = BashController.MainPlayer();
            if (player == null || !Il2Cpp.Same(__instance, player)) return true;

            if (BashController.IsMelee(player))
            {
                var bash = BashController.Instance;
                if (bash != null && bash.RunBlocks(player)) return false;
                bash?.TryMeleeCharge(player);
                return true;
            }

            // Only replace it while a gun or a grenade is in hand. Meds and so on keep the game's quick kick.
            if (!(player.HandsController is Player.FirearmController) && !BashController.IsGrenade(player)) return true;

            // On a mounted turret there is no bash, so the game's own handling of the key carries on.
            if (BashController.OnTurret(player)) return true;
            if (BashController.Instance == null || !BashController.Instance.Claims(player)) return true;

            BashController.Instance?.TryBash(player);
            return false; // skip the knife swap
        }
    }
}
