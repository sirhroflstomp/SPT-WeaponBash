#pragma warning disable CS0618 // the old KeyboardShortcut type still works
using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// The optional patch for FIX BAYONETS!. Nothing here runs unless that mod is installed: <see cref="Present"/> is
    /// false without it, and every bayonet feature checks <see cref="Active"/> first. FIX BAYONETS is never
    /// referenced directly. Its bayonet is found by its slot id and the few other things read from it go through
    /// reflection, so WeaponBash works fully on its own.
    /// The turret check at the bottom has nothing to do with bayonets and always applies.
    /// </summary>
    internal static class BayonetCompat
    {
        /// <summary>The slot FIX BAYONETS adds to rifles.</summary>
        internal const string SlotId = "mod_bayonet";

        private static int _present = -1;

        /// <summary>True when FIX BAYONETS is installed. Worked out once.</summary>
        internal static bool Present
        {
            get
            {
                if (_present < 0)
                {
                    bool found = false;
                    try
                    {
                        found = FindOtherType("FixBayonets.BayonetStab") != null;
                    }
                    catch { }
                    _present = found ? 1 : 0;
                }
                return _present == 1;
            }
        }

        /// <summary>Set once the patch that shuts FIX BAYONETS' own stab has applied. Only then is its stab key taken over.</summary>
        internal static bool GateBlocked;

        /// <summary>True when the bayonet compatibility should do anything at all: the mod is there and the option is on.</summary>
        internal static bool Active
        {
            get { return Plugin.Enabled.Value && Plugin.DetectBayonet.Value && Present; }
        }

        /// <summary>The knife fixed to this gun's bayonet slot, or null if there is none (always null without the mod).</summary>
        internal static Item Find(Weapon weapon)
        {
            if (weapon == null || !Present) return null;
            try
            {
                foreach (Slot slot in weapon.AllSlots)
                {
                    if (slot.ID != SlotId) continue;
                    Item item = slot.ContainedItem;
                    if (item != null && item.GetItemComponent<KnifeComponent>() != null) return item;
                }
            }
            catch { /* no bayonet found is the safe answer */ }
            return null;
        }

        /// <summary>True if the gun in the player's hands has a bayonet fixed.</summary>
        internal static bool HasBayonetInHands(Player player)
        {
            var fc = player != null ? player.HandsController as Player.FirearmController : null;
            return fc != null && Find(fc.Item) != null;
        }

        /// <summary>The bayonet's stab damage, worked out the way the game's knife does (BaseKnifeController.ProcessHit).</summary>
        internal static float StabDamage(Player player, Item bayonet, float fallback)
        {
            try
            {
                KnifeComponent knife = bayonet.GetItemComponent<KnifeComponent>();
                if (knife == null) return fallback;

                float strength = (float)player.Skills.StrengthBuffMeleePowerInc;
                bool exhausted = player.Physical.HandsStamina.Exhausted;
                float exhaustedMultiplier = Singleton<GlobalConfiguration>.Instance.Stamina.ExhaustedMeleeDamageMultiplier;
                int stab = knife.Template.KnifeHitStabDam;
                int damage = exhausted ? (int)(stab * exhaustedMultiplier) : stab;
                return damage * (1f + strength);
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>The bayonet's own stab penetration.</summary>
        internal static float StabPenetration(Item bayonet, float fallback)
        {
            try
            {
                KnifeComponent knife = bayonet.GetItemComponent<KnifeComponent>();
                return knife != null ? (float)knife.Template.StabPenetration : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        // ---- the other mod's own stab button, which this mod takes over ----

        private static ConfigEntryBase _stabKeyEntry;
        private static bool _stabKeySearched;

        /// <summary>True on the frame FIX BAYONETS' stab key goes down (its own setting, read live).</summary>
        internal static bool StabKeyDown()
        {
            if (!_stabKeySearched)
            {
                _stabKeySearched = true;
                try
                {
                    Type plugin = FindOtherType("FixBayonets.Plugin");
                    FieldInfo field = plugin != null
                        ? plugin.GetField("StabKey", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                        : null;
                    _stabKeyEntry = field != null ? field.GetValue(null) as ConfigEntryBase : null;
                }
                catch { _stabKeyEntry = null; }
            }
            if (_stabKeyEntry == null) return false;

            try
            {
                KeyboardShortcut key = (KeyboardShortcut)_stabKeyEntry.BoxedValue;
                // The key's own press with its modifiers held, as that mod reads it (a modifier like Shift is held while moving).
                return key.MainKey != KeyCode.None && Input.GetKeyDown(key.MainKey) && key.Modifiers.All(Input.GetKey);
            }
            catch
            {
                return false;
            }
        }

        private static Assembly _otherAssembly;

        internal static Type FindOtherType(string fullName)
        {
            try { if (_otherAssembly != null) return _otherAssembly.GetType(fullName, false); }
            catch { return null; }

            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type t = a.GetType(fullName, false);
                    if (t != null) { _otherAssembly = a; return t; }
                }
                catch { }
            }
            return null;
        }

        // ---- not about bayonets: the mounted turret check ----

        /// <summary>True while the player is on a mounted turret (AGS-30, DShK and the other stationary weapons).</summary>
        internal static bool OnMountedTurret(Player player)
        {
            if (player == null) return false;
            try
            {
                if (player.MovementContext != null && player.MovementContext.IsStationaryWeaponInHands) return true;
            }
            catch { }

            // Belt and braces: the weapon itself says whether it is a stationary one.
            var fc = player.HandsController as Player.FirearmController;
            object flag = PlayerMotion.Get(fc != null ? fc.Item : null, "IsStationaryWeapon");
            return flag is bool && (bool)flag;
        }
    }

    /// <summary>
    /// Takes over FIX BAYONETS' stab. Its own stab key checks its StabGate first; while this patch is on the gate
    /// always says no, so that key (which WeaponBash now reads itself) starts WeaponBash's combined bayonet bash and
    /// the other mod's own thrust never plays. Only applied when that mod is installed.
    /// </summary>
    internal class BayonetStabGatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            Type gate = BayonetCompat.FindOtherType("FixBayonets.StabGate");
            return gate != null ? gate.GetMethod("CanStab", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) : null;
        }

        [PatchPostfix]
        private static void Postfix(ref bool __result)
        {
            if (__result && Plugin.Enabled.Value && Plugin.DetectBayonet.Value && Plugin.QuickBash.Value) __result = false;
        }
    }
}
