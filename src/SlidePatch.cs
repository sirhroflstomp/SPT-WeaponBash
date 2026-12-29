using System.Linq;
using System.Reflection;
using EFT;
using EFT.InputSystem;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;

namespace WeaponBash
{
    /// <summary>
    /// Ignores the movement keys while you skid to a stop after a charge. This is where the player's own input is read.
    /// Player.Move would work too, but every bot on the map goes through that one.
    /// </summary>
    internal class SlidePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var m = typeof(GamePlayerOwner)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == "TranslateAxes" && x.GetParameters().Length == 1);
            if (m == null) Il2Cpp.WarnOnce("GamePlayerOwner.TranslateAxes not found: you can still walk during the charge slide");
            return m;
        }

        [PatchPrefix]
        private static void Prefix(ref Il2CppStructArray<float> __0)
        {
            var bash = BashController.Instance;
            if (bash == null || !bash.Sliding || __0 == null) return;
            __0[(int)EAxis.MoveX] = 0f;
            __0[(int)EAxis.MoveY] = 0f;
        }
    }
}
