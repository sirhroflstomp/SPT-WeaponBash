using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Lets a charging player kick shut doors open. This uses the game's own Door.KickOpen, the same call a normal
    /// door kick makes, so the swing, the sounds and other mods' door patches all behave as usual. A locked door
    /// that holds gets the game's failed-breach reaction instead.
    /// The Door type and its members are found by reflection so a game update does not break the build.
    /// </summary>
    internal static class DoorBash
    {
        private const float Radius = 0.25f;
        private const float Reach = 1.4f;

        private static Type _doorType;
        private static bool _searched;
        private static MethodInfo _kickWithPosition, _kickSimple, _failBreach;
        private static readonly HashSet<string> _warned = new HashSet<string>();

        private static void Warn(string key, string message)
        {
            if (_warned.Add(key)) Plugin.Log.LogWarning(message);
        }

        private static bool Resolve()
        {
            if (_searched) return _doorType != null;
            _searched = true;

            try
            {
                Type[] types;
                try { types = typeof(Player).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

                _doorType = types.FirstOrDefault(t => t.Name == "Door" && t.Namespace == "EFT.Interactive")
                         ?? types.FirstOrDefault(t => t.Name == "Door" && typeof(Component).IsAssignableFrom(t));
                if (_doorType == null)
                {
                    Warn("notype", "Could not find the door type, so charging into doors will not open them.");
                    return false;
                }

                const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                foreach (var m in _doorType.GetMethods(f))
                {
                    var ps = m.GetParameters();
                    if (m.Name == "KickOpen" && ps.Length == 2 && ps[0].ParameterType == typeof(Vector3) && ps[1].ParameterType == typeof(bool)) _kickWithPosition = m;
                    else if (m.Name == "KickOpen" && ps.Length == 1 && ps[0].ParameterType == typeof(bool)) _kickSimple = m;
                    else if (m.Name == "FailBreach" && ps.Length == 1 && ps[0].ParameterType == typeof(Vector3)) _failBreach = m;
                }

                if (_kickWithPosition == null && _kickSimple == null)
                {
                    Warn("nokick", "Could not find the door kick method, so charging into doors will not open them.");
                    _doorType = null;
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                Warn("resolve", "Looking up the door type failed: " + e.Message);
                _doorType = null;
                return false;
            }
        }

        /// <summary>
        /// Looks just ahead of a charging player and deals with the first door in the way: a shut door is kicked
        /// open, a locked one either bursts or holds. Returns true once a door has been dealt with.
        /// </summary>
        internal static bool TryOpen(Player player, Vector3 origin, Vector3 dir, float momentum)
        {
            if (!Resolve()) return false;

            var hits = Physics.SphereCastAll(origin - dir * Radius, Radius, dir, Reach + Radius, ~0, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (var h in hits)
            {
                if (h.collider == null) continue;
                var door = h.collider.GetComponentInParent(_doorType);
                if (door == null) continue;

                string state = Convert.ToString(PlayerMotion.Get(door, "DoorState"));
                if (string.IsNullOrEmpty(state))
                {
                    Warn("nostate", "Could not read the door state, so doors are left alone.");
                    return false;
                }

                bool locked = state == "Locked";
                if (state != "Shut" && !locked) return false; // already open or moving

                Vector3 position = ((Component)player).transform.position;

                if (locked && (!Plugin.ChargeOpensLockedDoors.Value || momentum < Plugin.LockedDoorMinCharge.Value))
                {
                    FailBreach(door, position);
                    return true;
                }

                try
                {
                    if (_kickWithPosition != null) _kickWithPosition.Invoke(door, new object[] { position, true });
                    else _kickSimple.Invoke(door, new object[] { true });
                    return true;
                }
                catch (Exception e)
                {
                    Warn("kickfail", "Kicking the door open failed: " + (e.InnerException ?? e).Message);
                    return false;
                }
            }
            return false;
        }

        /// <summary>The door's own failed-breach reaction (the rattle and the sound).</summary>
        private static void FailBreach(Component door, Vector3 position)
        {
            if (_failBreach == null)
            {
                Warn("nofail", "Could not find the door's failed-breach reaction, so locked doors will not react.");
                return;
            }

            try { _failBreach.Invoke(door, new object[] { position }); }
            catch (Exception e) { Warn("failbreach", "The failed-breach reaction failed: " + (e.InnerException ?? e).Message); }
        }
    }
}
