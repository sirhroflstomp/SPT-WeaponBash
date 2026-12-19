using System.Reflection;
using SPT.Reflection.Patching;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Door.KickOpen is the game's own call when a kick opens a door: from a charge, from the melee key at a door
    /// and from the Breach option in the context menu. A postfix here hits and concusses whoever stands behind the
    /// door at the moment it is kicked open, not when the kick animation starts.
    /// </summary>
    internal class DoorKickWithPositionPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return DoorBash.KickWithPosition;
        }

        [PatchPostfix]
        private static void Postfix(object __instance, object[] __args)
        {
            if (BashController.Instance != null) BashController.Instance.OnDoorKickedOpen(__instance as Component, __args);
        }
    }

    /// <summary>The same for the version of KickOpen that takes no position.</summary>
    internal class DoorKickSimplePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return DoorBash.KickSimple;
        }

        [PatchPostfix]
        private static void Postfix(object __instance, object[] __args)
        {
            if (BashController.Instance != null) BashController.Instance.OnDoorKickedOpen(__instance as Component, __args);
        }
    }
}
