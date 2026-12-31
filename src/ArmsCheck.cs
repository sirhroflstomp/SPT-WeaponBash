using System;
using EFT;
using EFT.InputSystem;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// "Arms must be free": no melee while the hands are doing something else. Reloads, turrets and door, loot
    /// and climbing states are read from the game. Inspecting, checking and swapping weapons have no state that
    /// can be read reliably, so those are timed from the key that starts them.
    /// </summary>
    internal static class ArmsCheck
    {
        private const float Inspect = 3.5f, Check = 2.5f, Swap = 1.2f, NewHands = 0.6f;

        private static float _busyUntil;
        private static IntPtr _hands;

        private static void Hold(float seconds) => _busyUntil = Mathf.Max(_busyUntil, Time.time + seconds);

        internal static void Note(ECommand command)
        {
            string name = command.ToString();
            if (name == "ExamineWeapon") Hold(Inspect);
            else if (name.StartsWith("Check")) Hold(Check);
            else if (name.StartsWith("Select") || name.StartsWith("QuickSelect")) Hold(Swap);
        }

        /// <summary>Notices a change of what is in the hands, however it was started.</summary>
        internal static void Watch(Player player)
        {
            var hc = player.HandsController;
            IntPtr now = hc != null ? hc.Pointer : IntPtr.Zero;
            if (now == _hands) return;
            if (_hands != IntPtr.Zero) Hold(NewHands);
            _hands = now;
        }

        internal static bool Busy(Player player)
        {
            if (!Plugin.ArmsFree.Value) return false;
            if (Time.time < _busyUntil) return true;
            if (BayonetCompat.OnMountedTurret(player)) return true;
            var fc = player.HandsController as Player.FirearmController;
            if (fc != null && BashController.IsReloading(fc)) return true;

            try
            {
                object state = PlayerMotion.Get(PlayerMotion.Get(player, "MovementContext"), "CurrentState");
                switch (PlayerMotion.Get(state, "Name")?.ToString())
                {
                    case "BreachDoor":
                    case "DoorInteraction":
                    case "Open":
                    case "Close":
                    case "Unlock":
                    case "Loot":
                    case "Pickup":
                    case "Plant":
                    case "Stationary":
                    case "ClimbOver":
                    case "ClimbUp":
                        return true;
                }
            }
            catch (Exception e) { Il2Cpp.WarnOnce("Movement state not readable", e); }
            return false;
        }
    }
}
