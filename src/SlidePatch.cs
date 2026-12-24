using System.Linq;
using System.Reflection;
using EFT;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Ignores the movement keys while you skid to a stop after a charge.</summary>
    internal class SlidePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var m = typeof(Player)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == "Move" && x.GetParameters().Length == 1
                                     && x.GetParameters()[0].ParameterType == typeof(Vector2));
            if (m == null) Il2Cpp.WarnOnce("Player.Move not found: you can still walk during the charge slide");
            return m;
        }

        [PatchPrefix]
        private static void Prefix(Player __instance, ref Vector2 __0)
        {
            if (BashController.Instance != null && BashController.Instance.IsSliding(__instance)) __0 = Vector2.zero;
        }
    }
}
