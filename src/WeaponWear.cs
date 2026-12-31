using System;
using System.Reflection;
using EFT.InventoryLogic;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Hitting things with a gun wears it: each hit takes a random little off its durability.</summary>
    internal static class WeaponWear
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        internal static void Apply(Item item)
        {
            var weapon = item as Weapon;
            if (weapon == null || !Plugin.DamageWeapon.Value) return;
            float wear = UnityEngine.Random.Range(0f, Plugin.WeaponDamage.Value); // durability is out of 100

            try
            {
                var repairable = PlayerMotion.Get(weapon, "Repairable");
                var current = PlayerMotion.Get(repairable, "Durability");
                if (current is float)
                {
                    float value = Mathf.Max(0f, (float)current - wear);
                    var type = repairable.GetType();
                    var field = type.GetField("Durability", Any);
                    if (field != null) { field.SetValue(repairable, value); return; }
                    var prop = type.GetProperty("Durability", Any);
                    if (prop != null && prop.CanWrite) { prop.SetValue(repairable, value, null); return; }
                }
            }
            catch { }
        }
    }
}
