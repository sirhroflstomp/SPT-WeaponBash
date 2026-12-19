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

        internal static MethodInfo KickWithPosition { get { Resolve(); return _kickWithPosition; } }
        internal static MethodInfo KickSimple { get { Resolve(); return _kickSimple; } }

        internal static bool Resolve()
        {
            if (_searched) return _doorType != null;
            _searched = true;

            try
            {
                var types = GameTypes.All;

                _doorType = types.FirstOrDefault(t => t.Name == "Door" && t.Namespace == "EFT.Interactive")
                         ?? types.FirstOrDefault(t => t.Name == "Door" && typeof(Component).IsAssignableFrom(t));
                if (_doorType == null)
                {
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
                    _doorType = null;
                    return false;
                }
                return true;
            }
            catch
            {
                _doorType = null;
                return false;
            }
        }

        internal static bool IsDoor(Collider col) => Resolve() && col.GetComponentInParent(_doorType) != null;

        /// <summary>
        /// Looks just ahead of a charging player and deals with the first door in the way: a shut door is kicked
        /// open, a locked one either bursts or holds. Returns true once a door has been dealt with.
        /// </summary>
        /// <summary><paramref name="kicked"/> is the door that was kicked open, or null if it held or nothing was opened.</summary>
        internal static bool TryOpen(Player player, Vector3 origin, Vector3 dir, float momentum, out Component kicked)
        {
            kicked = null;
            if (!Resolve()) return false;

            int count = Probe.Sphere(_buffer, origin - dir * Radius, Radius, dir, Reach + Radius, ~0);
            if (count == 0) return false;

            for (int i = 0; i < count; i++)
            {
                var h = _buffer[i];
                if (h.collider == null) continue;
                var door = h.collider.GetComponentInParent(_doorType);
                if (door == null) continue;

                string state = Convert.ToString(PlayerMotion.Get(door, "DoorState"));
                if (string.IsNullOrEmpty(state))
                {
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
                    kicked = door;
                    return true;
                }
                catch
                {
                    return false;
                }
            }
            return false;
        }

        private static readonly RaycastHit[] _buffer = new RaycastHit[256];
        private const float BodyGap = 0.45f, Back = 0.4f;
        private static readonly float[] Heights = { 0.5f, 1.2f };

        /// <summary>The shut or locked door just in front of the player, or null.</summary>
        internal static Component DoorAhead(Player player)
        {
            var cam = player.CameraPosition;
            if (cam == null || !Resolve()) return null;

            var dir = cam.forward;
            dir.y = 0f;
            dir = dir.normalized;

            int count = Probe.Sphere(_buffer, cam.position - dir * Radius, Radius, dir, Reach + Radius, ~0);
            for (int i = 0; i < count; i++)
            {
                var col = _buffer[i].collider;
                if (col == null) continue;
                var door = col.GetComponentInParent(_doorType);
                if (door != null) return IsClosed(door) ? door : null;
            }
            return null;
        }

        /// <summary>
        /// A quick look along a charge's path: is there a door anywhere on it? Asked once when the charge starts,
        /// so a charge across open ground never has to look for doors again while it runs.
        /// </summary>
        internal static bool AnyDoorAhead(Vector3 origin, Vector3 dir, float distance)
        {
            if (!Resolve()) return false;
            int count = Probe.Sphere(_buffer, origin - dir * Radius, Radius + 0.15f, dir, distance + Radius, ~0, false);
            for (int i = 0; i < count; i++)
            {
                var col = _buffer[i].collider;
                if (col != null && col.GetComponentInParent(_doorType) != null) return true;
            }
            return false;
        }

        private static bool IsClosed(Component door)
        {
            string state = Convert.ToString(PlayerMotion.Get(door, "DoorState"));
            return state == "Shut" || state == "Locked";
        }

        /// <summary>
        /// How far the charge may push the player this frame without going into a closed door. The lunge moves
        /// the player itself, so it has to stop short of the door rather than trust the collision to hold.
        /// </summary>
        internal static float ClearDistance(Player player, Vector3 dir, float wanted)
        {
            if (!Resolve()) return wanted;

            var feet = ((Component)player).transform.position;
            float allowed = wanted;
            foreach (float height in Heights)
            {
                int count = Probe.Sphere(_buffer, feet + Vector3.up * height - dir * Back, Radius, dir,
                    wanted + Back + BodyGap, ~0, false);
                for (int i = 0; i < count; i++)
                {
                    var h = _buffer[i];
                    // A distance of zero means the cast started inside it, which gives no usable position.
                    if (h.collider == null || h.distance <= 0f) continue;
                    var door = h.collider.GetComponentInParent(_doorType);
                    if (door == null || !IsClosed(door)) continue;

                    float room = h.distance - Back + Radius - BodyGap;
                    if (room < allowed) allowed = Mathf.Max(0f, room);
                }
            }
            return allowed;
        }

        /// <summary>The door's own failed-breach reaction (the rattle and the sound).</summary>
        private static void FailBreach(Component door, Vector3 position)
        {
            if (_failBreach == null)
            {
                return;
            }

            try { _failBreach.Invoke(door, new object[] { position }); }
            catch { }
        }
    }
}
