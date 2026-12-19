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
        private const float StillSpeed = 1f;

        private static object _owner;
        private static Player _ownerFor;
        private static Type _ownerType;
        private static bool _ownerSearched;
        private static MethodInfo _getActions;
        private static bool _actionsSearched;

        /// <summary>
        /// The prompt belongs to the player's GamePlayerOwner. The input hooks never handed it over in testing,
        /// so it is looked up: first on the player object, then anywhere in the scene. Once per raid.
        /// </summary>
        private static void FindOwner(Player player)
        {
            if (ReferenceEquals(player, _ownerFor) && _owner as UnityEngine.Object != null) return;
            _ownerFor = player;
            _owner = null;

            if (!_ownerSearched)
            {
                _ownerSearched = true;
                _ownerType = GameTypes.All.FirstOrDefault(t => t.Name == "GamePlayerOwner");
            }
            if (_ownerType == null) return;

            _owner = ((Component)player).GetComponent(_ownerType);
            if (_owner as UnityEngine.Object == null) _owner = UnityEngine.Object.FindObjectOfType(_ownerType);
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
                    var run = PlayerMotion.Get(entry, "Action") as Delegate;
                    if (run == null || (disabled is bool && (bool)disabled)) continue;

                    run.DynamicInvoke();
                    return true;
                }
                return false;
            }
            catch
            {
                return false; // fall back to a normal bash
            }
        }

        /// <summary>The game's static "options for this door" method: (player owner, door).</summary>
        private static MethodInfo FindGetActions(Type doorType)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            return GameTypes.All.Where(t => t.Name == "InteractionContextHelper" || t.Name == "GetActionsClass")
                .SelectMany(t => t.GetMethods(f))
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
