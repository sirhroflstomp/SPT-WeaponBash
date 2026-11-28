using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;

namespace WeaponBash
{
    /// <summary>
    /// The panic attack: an enemy rammed at full charge has the weapon in their hands jammed. The jam is set
    /// through the weapon's malfunction state, and a bot clears it again after a few seconds so it is not left
    /// helpless for good.
    /// </summary>
    internal static class WeaponJam
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly HashSet<string> _warned = new HashSet<string>();

        /// <summary>Guns jammed by this mod that have not been cleared yet.</summary>
        private static readonly HashSet<Item> Jammed = new HashSet<Item>();

        private static void Warn(string key, string message)
        {
            if (_warned.Add(key)) Plugin.Log.LogWarning(message);
        }

        /// <summary>Jams the victim's weapon and, for bots, schedules the jam to clear itself.</summary>
        internal static bool Panic(Player victim)
        {
            if (victim == null) return false;

            Item weapon;
            if (!JamWeapon(victim, out weapon)) return false;

            if (Plugin.BotsUnjam.Value && BashController.Instance != null)
            {
                float delay = Plugin.BotUnjamTime.Value * UnityEngine.Random.Range(0.7f, 1.3f);
                BashController.Instance.ScheduleUnjam(victim, weapon, delay);
            }
            return true;
        }

        private static bool JamWeapon(Player target, out Item jammed)
        {
            jammed = null;

            var fc = target.HandsController as Player.FirearmController;
            var weapon = fc != null ? fc.Item : null;
            if (weapon == null) return false; // not holding a gun, so nothing to jam

            try
            {
                var state = PlayerMotion.Get(weapon, "MalfState");
                if (state == null)
                {
                    Warn("nomalf", "Could not find the weapon's malfunction state, so guns cannot be jammed.");
                    return false;
                }

                if (!SetState(state, Plugin.JamType.Value.Trim())) return false;

                jammed = weapon;
                Jammed.Add(weapon);
                return true;
            }
            catch (Exception e)
            {
                Warn("jamfail", "Jamming the gun failed: " + (e.InnerException ?? e).Message);
                return false;
            }
        }

        /// <summary>
        /// Clears a jam. The game's own repair comes first, then the plain state change as a backup. For a bot that
        /// still holds the gun, its controller and animator are put back to normal too.
        /// </summary>
        internal static bool ClearJam(Item weapon, Player holder = null)
        {
            if (weapon == null) return false;

            bool ok = false;
            try
            {
                var state = PlayerMotion.Get(weapon, "MalfState");
                if (state != null)
                {
                    var repair = state.GetType().GetMethod("Repair", Any, null, Type.EmptyTypes, null);
                    if (repair != null)
                    {
                        try { repair.Invoke(state, null); }
                        catch (Exception e) { Warn("repairfail", "The game's own repair failed: " + (e.InnerException ?? e).Message); }
                    }
                    ok = Convert.ToString(PlayerMotion.Get(state, "State")) == "None" || SetState(state, "None");
                }
            }
            catch (Exception e)
            {
                Warn("clearfail", "Clearing the jam failed: " + (e.InnerException ?? e).Message);
            }

            if (holder != null) ResetController(holder, weapon);
            if (ok) Jammed.Remove(weapon);
            return ok;
        }

        /// <summary>
        /// Safety net: a gun we jammed that ends up in the player's hands (looted from a bot before it cleared
        /// the jam) is cleared straight away, so a leftover jam can never ruin a weapon.
        /// </summary>
        internal static void ClearIfHeld(Player player)
        {
            if (Jammed.Count == 0) return;

            var fc = player.HandsController as Player.FirearmController;
            if (fc != null && fc.Item != null && Jammed.Contains(fc.Item))
                ClearJam(fc.Item, player);
        }

        /// <summary>
        /// Puts the weapon's malfunction state into the named state. The non-silent change is preferred so the game's
        /// own listeners hear about it, with the silent one and the plain property as backups.
        /// </summary>
        private static bool SetState(object state, string name)
        {
            var type = state.GetType();
            var candidates = type.GetMethods(Any)
                .Where(m => (m.Name == "ChangeState" || m.Name == "ChangeStateSilent")
                            && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType.IsEnum)
                .OrderBy(m => m.Name == "ChangeState" ? 0 : 1)
                .ThenBy(m => m.GetParameters().Length);

            foreach (var m in candidates)
            {
                try
                {
                    var ps = m.GetParameters();
                    var args = new object[ps.Length];
                    args[0] = Enum.Parse(ps[0].ParameterType, name, true);
                    for (int i = 1; i < ps.Length; i++)
                        args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue
                                : ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
                    m.Invoke(state, args);
                    return true;
                }
                catch (ArgumentException)
                {
                    Warn("badstate" + name, "'" + name + "' is not a weapon malfunction the game knows. Check the 'Jam type' setting.");
                    return false;
                }
                catch (Exception e)
                {
                    Warn("statefail" + m.Name, "Changing the weapon's malfunction state failed: " + (e.InnerException ?? e).Message);
                }
            }

            var prop = type.GetProperty("State", Any);
            if (prop != null && prop.CanWrite && prop.PropertyType.IsEnum)
            {
                try { prop.SetValue(state, Enum.Parse(prop.PropertyType, name, true), null); return true; }
                catch (Exception e) { Warn("statepropfail", "Setting the weapon's malfunction state failed: " + e.Message); }
            }

            Warn("nochange", "Could not find a way to change the weapon's malfunction state.");
            return false;
        }

        /// <summary>
        /// A jammed weapon still in a bot's hands also leaves state on its controller (a malfunction flag and the
        /// animator). Put those back to normal with values that mean "no malfunction".
        /// </summary>
        private static void ResetController(Player holder, Item weapon)
        {
            try
            {
                var fc = holder.HandsController as Player.FirearmController;
                if (fc == null || fc.Item != weapon) return;

                var flag = fc.GetType().GetProperty("Malfunction", Any);
                if (flag != null && flag.CanWrite && flag.PropertyType == typeof(bool)) flag.SetValue(fc, false, null);

                var animator = PlayerMotion.Get(fc, "FirearmsAnimator");
                if (animator != null)
                {
                    Poke(animator, "Malfunction", 0);
                    Poke(animator, "MalfunctionRepair", false);
                    Poke(animator, "MisfireSlideUnknown", false);
                }
            }
            catch (Exception e)
            {
                Warn("ctrlreset", "Resetting the weapon controller failed: " + (e.InnerException ?? e).Message);
            }
        }

        private static void Poke(object target, string method, object arg)
        {
            var m = target.GetType().GetMethods(Any)
                .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType == arg.GetType());
            if (m == null) return;
            try { m.Invoke(target, new[] { arg }); } catch { }
        }
    }
}
