using System;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InputSystem;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Shared handling for the quick-melee command, whichever part of the input system sees it first.</summary>
    internal static class QuickMeleeInput
    {
        internal static MethodBase Find(Type owner)
        {
            var m = owner
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == "TranslateCommand" && x.GetParameters().Length == 1
                                     && x.GetParameters()[0].ParameterType == typeof(ECommand));
            if (m == null) Il2Cpp.WarnOnce("TranslateCommand not found on " + owner.Name);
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
            if (Plugin.BashKey.Value.MainKey != KeyCode.None) return;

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

            // Two keys at once would be a guess, so wait for a clean press.
            if (count == 1) Plugin.LearnedKey.Value = found.ToString();
        }

        /// <summary>Returns false when the game must not see the command, so it does not draw the knife.</summary>
        internal static bool Handle(ECommand command)
        {
            if (!Plugin.Enabled.Value) return true;
            ArmsCheck.Note(command);
            if (command != ECommand.QuickKnifeKick) return true;

            LearnKey();

            var player = BashController.MainPlayer();
            if (player == null) return true;
            if (!(player.HandsController is Player.FirearmController) && !BashController.IsGrenade(player))
            {
                // A melee weapon swings (and charges after a sprint). Anything else keeps the game's own quick kick.
                var bash = BashController.Instance;
                if (bash == null || !BashController.IsMelee(player)) return true;
                if (bash.RunBlocks(player)) return false;
                bash.TryMeleeCharge(player);
                return true;
            }

            if (BashController.OnTurret(player) || BashController.Instance == null) return true;

            if (!BashController.Instance.Claims(player)) return true;
            BashController.Instance.TryBash(player);
            return false;
        }
    }

    /// <summary>
    /// The earliest place the command can be caught. It runs before the game decides whether to drop the command
    /// (which it does while moving), and keeps the command from the game when it becomes a bash.
    /// </summary>
    internal class GamePlayerOwnerInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() { return QuickMeleeInput.Find(typeof(GamePlayerOwner)); }

        [PatchPrefix]
        private static bool Prefix(ECommand __0) { return QuickMeleeInput.Handle(__0); }
    }

    /// <summary>
    /// A second catch-point further down. The command can still get this far while moving. If both hooks see the
    /// same key press, the bash's cooldown stops it from happening twice.
    /// </summary>
    internal class QuickMeleeInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() { return QuickMeleeInput.Find(typeof(PlayerOwner)); }

        [PatchPrefix]
        private static bool Prefix(ECommand __0) { return QuickMeleeInput.Handle(__0); }
    }
}
