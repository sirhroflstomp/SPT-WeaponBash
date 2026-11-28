using System;
using System.Linq;
using System.Reflection;
using EFT;
using SPT.Reflection.Patching;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Shared handling for the quick-melee command, whichever part of the input system sees it first.</summary>
    internal static class QuickMeleeInput
    {
        internal static MethodBase Find(string typeName)
        {
            var owner = typeof(Player).Assembly.GetTypes().FirstOrDefault(t => t.Name == typeName);
            var m = owner == null ? null : owner
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == "TranslateCommand" && x.GetParameters().Length == 1
                                     && x.GetParameters()[0].ParameterType.Name == "ECommand");
            if (m == null)
                Plugin.Log.LogWarning("Could not hook the quick-melee input on " + typeName + ", so the bash may not trigger while moving.");
            return m;
        }

        private static readonly KeyCode[] KeyCodes = (KeyCode[])Enum.GetValues(typeof(KeyCode));

        /// <summary>
        /// The game only passes the quick-melee command on while you stand still, but the key itself can always be
        /// read. When the command arrives, the key that went down this frame is the quick-melee key, so we remember
        /// it and watch it directly from then on. That is what lets the bash work while walking and sprinting.
        /// A key set by hand in the config is never overridden.
        /// </summary>
        private static void LearnKey()
        {
            if (!Plugin.PollMeleeKey.Value || Plugin.BashKey.Value.MainKey != KeyCode.None) return;

            KeyCode learned;
            bool known = Plugin.TryGetPollKey(out learned);
            if (known && Input.GetKeyDown(learned)) return; // already right

            KeyCode found = KeyCode.None;
            int count = 0;
            foreach (var k in KeyCodes)
            {
                if (k == KeyCode.None) continue;
                if (Input.GetKeyDown(k)) { found = k; count++; }
            }

            if (count == 1)
            {
                Plugin.LearnedKey.Value = found.ToString();
                Plugin.Log.LogInfo("Learned your quick-melee key (" + found + "), so the bash now also works while moving.");
            }
            else
            {
                Plugin.Log.LogWarning("Could not work out your quick-melee key (" + count + " keys were pressed at once). In the config menu, set 'Fallback bash key' (under 1. General) to your melee key instead.");
            }
        }

        internal static void Handle(object[] args)
        {
            if (!Plugin.Enabled.Value || !Plugin.ReplaceGameMelee.Value) return;
            if (args == null || args.Length == 0 || args[0] == null) return;
            if (args[0].ToString() != "QuickKnifeKick") return;

            LearnKey();

            var player = BashController.MainPlayer();
            if (player == null) return;
            if (!(player.HandsController is Player.FirearmController))
            {
                // A melee weapon swings (and charges after a sprint). Anything else keeps the game's own quick kick.
                if (BashController.IsMelee(player)) BashController.Instance?.TryMeleeCharge(player);
                return;
            }

            BashController.Instance?.TryBash(player);
        }
    }

    /// <summary>
    /// The earliest place the command can be caught. It runs before the game decides whether to drop the command
    /// (which it does while moving), and passes the command on unchanged.
    /// </summary>
    internal class GamePlayerOwnerInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() { return QuickMeleeInput.Find("GamePlayerOwner"); }

        [PatchPrefix]
        private static void Prefix(object[] __args) { QuickMeleeInput.Handle(__args); }
    }

    /// <summary>
    /// A second catch-point further down. The command can still get this far while moving. If both hooks see the
    /// same key press, the bash's cooldown stops it from happening twice.
    /// </summary>
    internal class QuickMeleeInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() { return QuickMeleeInput.Find("PlayerOwner"); }

        [PatchPrefix]
        private static void Prefix(object[] __args) { QuickMeleeInput.Handle(__args); }
    }
}
