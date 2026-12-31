using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using EFT;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Standing still at a door, the melee key runs the game's own Breach option for that door. The options are
    /// asked for directly, so nothing has to be on screen, and the animation and success roll are the game's.
    /// </summary>
    internal static class DoorPrompt
    {
        internal const float StillSpeed = 1f;

        private static GamePlayerOwner _owner;
        private static Player _ownerFor;
        private static MethodInfo _getActions;
        private static bool _actionsSearched;

        /// <summary>The prompt belongs to the player's GamePlayerOwner. Looked up once per raid.</summary>
        private static void FindOwner(Player player)
        {
            if (Il2Cpp.Same(player, _ownerFor) && _owner != null) return;
            _ownerFor = player;
            _owner = player.GetComponent<GamePlayerOwner>();
            if (_owner == null) _owner = UnityEngine.Object.FindAnyObjectByType<GamePlayerOwner>();
        }

        internal static bool TryKick(Player player)
        {
            if (!Plugin.StillDoorKick.Value) return false;
            float speed = PlayerMotion.HorizontalSpeed(player);
            if (speed > StillSpeed) return false;

            try
            {
                var door = DoorBash.DoorAhead(player);
                if (door == null) return false;

                FindOwner(player);
                if (_owner == null) return false;

                if (!_actionsSearched)
                {
                    _actionsSearched = true;
                    _getActions = FindGetActions(door.GetType());
                    if (_getActions == null) Il2Cpp.WarnOnce("Door action list not found: standing door kick is off");
                }
                if (_getActions == null) return false;

                var result = _getActions.Invoke(null, new object[] { _owner, door });
                var actions = PlayerMotion.Get(result, "Actions") as IEnumerable;
                if (actions == null) return false;

                foreach (var entry in actions)
                {
                    var name = PlayerMotion.Get(entry, "Name") as string;
                    if (name == null) continue;
                    var disabled = PlayerMotion.Get(entry, "Disabled");

                    if (name.IndexOf("breach", StringComparison.OrdinalIgnoreCase) < 0
                        && name.IndexOf("kick", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var run = PlayerMotion.Get(entry, "Action") as Il2CppSystem.Action;
                    if (run == null || (disabled is bool && (bool)disabled)) continue;

                    run.Invoke();
                    return true;
                }
                return false;
            }
            catch (Exception e)
            {
                Il2Cpp.WarnOnce("Standing door kick failed", e);
                return false; // fall back to a normal bash
            }
        }

        /// <summary>The game's static "options for this door" method: (player owner, door).</summary>
        private static MethodInfo FindGetActions(Type doorType)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var helper = GameTypes.Find("InteractionContextHelper");
            if (helper == null) return null;
            return helper.GetMethods(f)
                .Where(m =>
                {
                    var ps = m.GetParameters();
                    return ps.Length == 2 && ps[0].ParameterType.IsInstanceOfType(_owner)
                        && ps[1].ParameterType.IsAssignableFrom(doorType);
                })
                // The door-specific overload beats the general "any interactable" one.
                .OrderByDescending(m => m.GetParameters()[1].ParameterType == doorType)
                .ThenByDescending(m => m.Name == "GetAvailableActions")
                .FirstOrDefault();
        }
    }
}
