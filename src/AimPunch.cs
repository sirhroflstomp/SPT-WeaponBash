using System;
using System.Linq;
using System.Reflection;
using EFT;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>A short jolt of the view when a bash lands on a door. It settles back to where you were aiming.</summary>
    internal static class AimPunch
    {
        private const float Rise = 0.06f, Total = 0.35f;

        private static float _start = -10f;
        private static Player _player;
        private static Vector2 _applied, _peak;
        private static MethodInfo _rotate;
        private static bool _searched;

        internal static void Start(Player player)
        {
            float s = Plugin.DoorPunch.Value;
            if (s <= 0f || Time.time - _start < Total) return;

            _player = player;
            _start = Time.time;
            _applied = default(Vector2);
            float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            _peak = new Vector2(side * s * 0.4f, -s); // x is yaw, negative y looks up
        }

        internal static void Step(Player player)
        {
            if (_player == null) return;
            if (!ReferenceEquals(player, _player)) { _player = null; return; }

            float t = Time.time - _start;
            float k = 0f;
            if (t < Rise) k = t / Rise;
            else if (t < Total)
            {
                k = 1f - (t - Rise) / (Total - Rise);
                k = k * k * (3f - 2f * k);
            }

            var target = _peak * k;
            Rotate(player, target - _applied);
            _applied = target;
            if (t >= Total) _player = null;
        }

        private static void Rotate(Player player, Vector2 delta)
        {
            if (!_searched)
            {
                _searched = true;
                _rotate = typeof(Player).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .Where(m => m.Name == "Rotate" && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(Vector2))
                    .FirstOrDefault();
            }
            if (_rotate == null) return;

            var ps = _rotate.GetParameters();
            var args = new object[ps.Length];
            args[0] = delta;
            for (int i = 1; i < ps.Length; i++)
                args[i] = ps[i].ParameterType == typeof(bool) ? (object)false
                        : ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
            _rotate.Invoke(player, args);
        }
    }
}
