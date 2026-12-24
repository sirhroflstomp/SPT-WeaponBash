using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Reads the player's sprint state and carried weight, and pushes the player forward for the sprint charge.
    /// The members involved are found by reflection, with fallbacks, so a game update is less likely to break them.
    /// </summary>
    internal static class PlayerMotion
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Dictionary<(Type, string), MemberInfo> _cache = new Dictionary<(Type, string), MemberInfo>();

        /// <summary>A property or field value, looking through base classes too. Null if it is not there.</summary>
        internal static object Get(object o, string name)
        {
            if (o == null) return null;
            var t = o.GetType();
            var key = (t, name);
            MemberInfo m;
            if (!_cache.TryGetValue(key, out m))
            {
                for (var c = t; c != null && m == null && c != typeof(object); c = c.BaseType)
                {
                    m = (MemberInfo)c.GetProperty(name, Any | BindingFlags.DeclaredOnly)
                        ?? c.GetField(name, Any | BindingFlags.DeclaredOnly);
                    var p = m as PropertyInfo;
                    if (p != null && p.GetIndexParameters().Length > 0) m = null;
                }
                _cache[key] = m;
            }
            try
            {
                var p = m as PropertyInfo;
                if (p != null) return p.GetValue(o, null);
                var f = m as FieldInfo;
                if (f != null) return f.GetValue(o);
            }
            catch { }
            return null;
        }

        internal static float HorizontalSpeed(Player p)
        {
            var v = Get(p, "Velocity");
            if (v is Vector3)
            {
                var vec = (Vector3)v;
                vec.y = 0f;
                return vec.magnitude;
            }
            return -1f;
        }

        internal static bool IsSprinting(Player p)
        {
            if (p == null) return false;

            // Not sprinting is the usual answer, and this runs every frame: ask the game directly first, so that
            // case costs nothing. Only a sprint goes on to the slower lookups below.
            try
            {
                var context = p.MovementContext;
                if (context != null && !context.IsSprintEnabled) return false;
            }
            catch { }

            float speed = HorizontalSpeed(p);

            var mc = Get(p, "MovementContext");
            if (mc != null)
            {
                var flag = Get(mc, "IsSprintEnabled");
                if (flag is bool) return (bool)flag && (speed < 0f || speed > 1.5f);

                var state = Get(mc, "CurrentState");
                var name = state != null ? Get(state, "Name") : null;
                if (name != null) return name.ToString() == "Sprint";
            }

            var pf = Get(p, "IsSprintEnabled");
            if (pf is bool) return (bool)pf && (speed < 0f || speed > 1.5f);

            if (speed >= 0f) return speed > Plugin.SprintSpeedThreshold.Value;
            return false;
        }

        /// <summary>Ends the sprint so the gun comes out of its sprint pose for the strike. Best effort.</summary>
        internal static void StopSprint(Player p)
        {
            try
            {
                var mc = Get(p, "MovementContext");
                if (mc == null) return;
                var m = mc.GetType().GetMethods(Any)
                    .Where(x => x.Name == "EnableSprint" && x.GetParameters().Length > 0 && x.GetParameters()[0].ParameterType == typeof(bool))
                    .OrderBy(x => x.GetParameters().Length).FirstOrDefault();
                if (m == null) { Il2Cpp.WarnOnce("EnableSprint not found: a charge cannot end your sprint"); return; }
                var args = m.GetParameters().Select(x => x.ParameterType == typeof(bool) || !x.HasDefaultValue
                    ? (x.ParameterType.IsValueType ? Activator.CreateInstance(x.ParameterType) : null)
                    : x.DefaultValue).ToArray();
                m.Invoke(mc, args);
            }
            catch (Exception e) { Il2Cpp.WarnOnce("Stopping the sprint failed", e); }
        }

        /// <summary>Total carried weight in kg, or -1 if it can't be read.</summary>
        internal static float TotalWeightKg(Player p)
        {
            var inv = Get(p, "Inventory");
            var w = inv != null ? Get(inv, "TotalWeight") : null;
            // TotalWeight is a Deferred<float>, so the actual number is inside it.
            if (w != null && !(w is float) && !(w is double))
                w = Get(w, "Value") ?? Get(w, "_value");
            if (w is float) return (float)w;
            if (w is double) return (float)(double)w;
            return -1f;
        }

        private static MethodInfo _moveMethod;
        private static bool _moveSearched;

        /// <summary>Pushes the player by a world-space amount through the game's character controller. False if that is not possible.</summary>
        internal static bool Move(Player p, Vector3 delta, float dt)
        {
            try
            {
                // First choice: the game's own character controller, which respects collisions.
                var mc = Get(p, "MovementContext");
                object cc = Get(p, "CharacterController");
                if (cc == null && mc != null)
                    cc = Get(mc, "CharacterController") ?? Get(mc, "PlayerCharacterController") ?? Get(mc, "_characterController");
                if (cc != null)
                {
                    if (!_moveSearched)
                    {
                        _moveSearched = true;
                        var ct = cc.GetType();
                        var cands = ct.GetMethods(Any).Concat(ct.GetInterfaces().SelectMany(i => i.GetMethods())).ToList();
                        _moveMethod = cands
                            .Where(m => m.Name == "Move" && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(Vector3))
                            .OrderBy(m => m.GetParameters().Length).FirstOrDefault();
                    }
                    if (_moveMethod != null)
                    {
                        var ps = _moveMethod.GetParameters();
                        var args = new object[ps.Length];
                        args[0] = delta;
                        for (int i = 1; i < ps.Length; i++)
                            args[i] = ps[i].ParameterType == typeof(float) ? (object)dt
                                    : ps[i].HasDefaultValue ? ps[i].DefaultValue
                                    : (ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null);
                        _moveMethod.Invoke(cc, args);
                        return true;
                    }
                }

                // Otherwise a plain Unity CharacterController on the player.
                var ucc = ((Component)p).GetComponent<CharacterController>();
                if (ucc != null && ucc.enabled)
                {
                    ucc.Move(delta);
                    return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }
    }
}
