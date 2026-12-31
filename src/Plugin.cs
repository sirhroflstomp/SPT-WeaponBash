#pragma warning disable CS0618 // the old KeyboardShortcut type still works
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Lets the config menu hide an entry that is only for the mod's own bookkeeping.</summary>
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;
        public bool? ShowRangeAsPercent;
        public int? Order;
    }

    [BepInPlugin(Id, Name, Version)]
    [BepInDependency("com.sptushonka.core")]
    [BepInDependency("fixbayonets.client", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource LogSource;

        public const string Id = "com.sirhroflstomp.weaponbash";
        public const string Name = "sirhroflstomp-WeaponBash";
        public const string Version = "2.2.0";

        // 1. Features
        internal static ConfigEntry<bool> Enabled, StillDoorKick, ArmsFree, SwingGrunt;

        // 2. Quick melee bash
        internal static ConfigEntry<bool> QuickBash, DamageWeapon;
        internal static ConfigEntry<float> WeaponDamage;
        internal static ConfigEntry<float> BashDamage, BashTime, BashStamina;
        internal static ConfigEntry<float> DamageBonus, SpeedBonus, StaminaBonus, ErgoVsWeight;

        // 3. Sprint charge
        internal static ConfigEntry<bool> SprintCharge, ChargeMidair, FullMomentumFlash, ChargeJamsWeapon;
        internal static ConfigEntry<float> ChargeMinSprint, ChargeDamage, ChargeLunge, ChargeStamina;
        internal static ConfigEntry<float> ChargeDamageBonus, ChargeLungeBonus, ChargeCooldown, FullMomentumStrength;

        // 4. Animations
        internal static ConfigEntry<bool> PistolWhip;
        internal static ConfigEntry<float> AnimVariation, ChargeDistance, ChargeHeight;

        // 5. Doors
        internal static ConfigEntry<bool> ChargeOpensDoors, ChargeOpensLockedDoors;
        internal static ConfigEntry<float> LockedDoorMinStrength, DoorDamage, DoorDamageBonus;

        // 6. Bayonet
        internal static ConfigEntry<bool> DetectBayonet;
        internal static ConfigEntry<float> BayonetBonus, BayonetReach;

        // 7. Debug
        internal static ConfigEntry<KeyboardShortcut> BashKey;
        internal static ConfigEntry<string> LearnedKey;

        /// <summary>The key to watch for a bash: the one set by hand, otherwise the one the mod learned.</summary>
        internal static bool TryGetPollKey(out KeyCode key)
        {
            key = KeyCode.None;
            if (BashKey.Value.MainKey != KeyCode.None)
            {
                key = BashKey.Value.MainKey;
                return true;
            }

            var name = LearnedKey != null ? LearnedKey.Value : null;
            if (string.IsNullOrEmpty(name)) return false;

            if (name != _parsedName)
            {
                _parsedName = name;
                if (!Enum.TryParse(name, out _parsedKey)) _parsedKey = KeyCode.None;
            }
            key = _parsedKey;
            return key != KeyCode.None;
        }

        private static string _parsedName;
        private static KeyCode _parsedKey;

        /// <summary>True on the frame the bash key goes down.</summary>
        internal static bool BashKeyDown()
        {
            if (BashKey.Value.MainKey != KeyCode.None) return BashKey.Value.IsDown();

            KeyCode key;
            return TryGetPollKey(out key) && Input.GetKeyDown(key);
        }

        private int _order;

        private ConfigEntry<bool> Toggle(string section, string name, bool value, string text) =>
            Config.Bind(section, name, value, new ConfigDescription(text, null,
                new ConfigurationManagerAttributes { Order = --_order }));

        private ConfigEntry<float> Slider(string section, string name, float value, float min, float max, string text) =>
            Config.Bind(section, name, value, new ConfigDescription(text, new AcceptableValueRange<float>(min, max),
                new ConfigurationManagerAttributes { Order = --_order, ShowRangeAsPercent = false }));

        public override void Load()
        {
            LogSource = Log;
            _order = 1000;

            const string features = "1. Features";
            Enabled = Toggle(features, "Mod enabled", true, "Turns the whole mod on or off.");
            StillDoorKick = Toggle(features, "Kick doors with bash button", true, "Standing still at a shut or locked door that can be breached, the melee key kicks it.");
            ArmsFree = Toggle(features, "Arms must be free", true, "No melee while reloading, inspecting or checking a weapon, swapping weapons, using a door, looting, planting, climbing or on a mounted turret.");
            SwingGrunt = Toggle(features, "Swing grunt", true, "Your character grunts when you bash, charge or swing.");

            const string bash = "2. Quick melee bash";
            QuickBash = Toggle(bash, "Quick melee bash enabled", true, "The melee key bashes with the gun. Off leaves the game's own quick melee. The sprint charge has its own switch.");
            DamageWeapon = Toggle(bash, "Damage weapon on hit", true, "Hitting someone or a door with a gun, bashing or charging, wears it.");
            WeaponDamage = Slider(bash, "Random weapon damage (%)", 0.5f, 0f, 5f, "Each hit takes a random amount of durability, from nothing up to this.");
            BashDamage = Slider(bash, "Base bash damage", 6f, 0f, 50f, "Damage with the most cumbersome gun.");
            BashTime = Slider(bash, "Base bash speed", 1f, 0.2f, 3f, "Seconds a swing takes with the most cumbersome gun. Lower is faster.");
            BashStamina = Slider(bash, "Base stamina cost", 6f, 0f, 30f, "Arm stamina a swing uses with the most cumbersome gun.");
            DamageBonus = Slider(bash, "Damage bonus for handiness (%)", 266.67f, 0f, 600f, "Extra damage for the handiest gun. The default takes 6 to 22.");
            SpeedBonus = Slider(bash, "Speed bonus for handiness (%)", 81.82f, 0f, 600f, "Extra speed for the handiest gun. The default takes a swing from 1.00 s to 0.55 s.");
            StaminaBonus = Slider(bash, "Stamina bonus for handiness (%)", 100f, 0f, 600f, "Stamina saving for the handiest gun. The default takes a swing from 6 to 3.");
            ErgoVsWeight = Slider(bash, "Ergo vs weight (%)", 60f, 0f, 100f, "What makes a gun handy: 100 is all ergonomics, 0 is all weight.");

            const string charge = "3. Sprint charge";
            SprintCharge = Toggle(charge, "Sprint charge enabled", true, "The melee key while sprinting lunges and rams.");
            ChargeMinSprint = Slider(charge, "Min sprint time (s)", 1f, 0f, 10f, "How long you need to have sprinted to charge.");
            ChargeMidair = Toggle(charge, "Can charge midair", false, "Allows a charge while jumping or falling.");
            ChargeDamage = Slider(charge, "Base charge damage", 15f, 0f, 100f, "Damage of a charge with a light load. Also the damage to anyone you run into.");
            ChargeLunge = Slider(charge, "Base charge distance (m)", 2f, 0f, 5f, "How far a full momentum charge carries you with a heavy load. Shorter run-ups go less far.");
            ChargeStamina = Slider(charge, "Base stamina cost", 15f, 0f, 50f, "Arm stamina a charge uses.");
            ChargeDamageBonus = Slider(charge, "Damage bonus for heaviness (%)", 166.67f, 0f, 600f, "Extra charge damage at 70 kg or more. The default takes 15 to 40.");
            ChargeLungeBonus = Slider(charge, "Distance bonus for lighter loads (%)", 75f, 0f, 600f, "Extra distance at 10 kg or less. The default takes 2 m to 3.5 m.");
            ChargeCooldown = Slider(charge, "Charge cooldown (s)", 2f, 0f, 15f, "How long after a charge before a new run-up can begin.");
            FullMomentumFlash = Toggle(charge, "Full momentum flash", true, "A brief white vignette when your sprint reaches full momentum.");
            FullMomentumStrength = Slider(charge, "Momentum flash opacity", 0.1f, 0.04f, 1f, "How visible the flash is at its strongest.");
            ChargeJamsWeapon = Toggle(charge, "Panic attack at full momentum", true, "Ramming an enemy at full momentum jams the weapon they are holding.");

            const string animations = "4. Animations";
            PistolWhip = Toggle(animations, "Pistol whip for small guns", true, "Pistols, and guns up to 2 cells long, are swung one-handed from overhead. Shotguns never are.");
            AnimVariation = Slider(animations, "Animation variance (%)", 90f, 0f, 400f, "How much each swing, stab, punch and charge hold differs. 0 is identical every time.");
            ChargeDistance = Slider(animations, "Charge: distance", 0.15f, 0f, 0.8f, "How far in front of you the gun is held during a charge. Higher is further away. Does not change how far you travel.");
            ChargeHeight = Slider(animations, "Charge: height", -0.12f, -0.5f, 0.3f, "How high the gun is held during a charge (m). Negative is below the middle of the screen.");

            const string doors = "5. Doors";
            ChargeOpensDoors = Toggle(doors, "Charge opens doors", true, "Charging into a shut door kicks it open.");
            ChargeOpensLockedDoors = Toggle(doors, "Charge opens locked doors", false, "A strong enough charge also bursts locked doors. This gets past keys.");
            LockedDoorMinStrength = Slider(doors, "Locked door charge min strength (%)", 80f, 0f, 100f, "How strong a charge must be to burst a locked door. Sprint time and load both count.");
            DoorDamage = Slider(doors, "Base door damage", 15f, 0f, 100f, "Damage to anyone behind a door you breach, with a light load.");
            DoorDamageBonus = Slider(doors, "Damage bonus for heaviness (%)", 200f, 0f, 600f, "Extra door damage at 70 kg or more. The default takes 15 to 45.");

            const string bayonet = "6. Bayonet";
            DetectBayonet = Toggle(bayonet, "Detect bayonet", true, "With FIX BAYONETS! installed and a bayonet fixed, the bash is a stab and the charge is a bayonet charge.");
            BayonetBonus = Slider(bayonet, "Bayonet damage bonus (%)", 200f, 0f, 600f, "Extra damage for bayonet stabs and charges. 200 is three times the damage.");
            BayonetReach = Slider(bayonet, "Extra reach (m)", 0.4f, 0f, 1f, "How much further a bayonet reaches.");

            const string debug = "7. Debug";
            BashKey = Config.Bind(debug, "Fallback bash key", new KeyboardShortcut(KeyCode.None),
                "A key of your own for the bash, if the mod can't hook the game's melee key. If you use it, unbind the game's melee key.");
            LearnedKey = Config.Bind("1. General", "Learned melee key", "",
                new ConfigDescription("Filled in automatically. Clear it to make the mod learn your melee key again.", null,
                    new ConfigurationManagerAttributes { Browsable = false }));

            AddComponent<BashController>();
            AddComponent<MomentumFlash>();

            // Door breaches: hit whoever stands behind the door at the moment it is kicked open.
            Hook(new DoorKickWithPositionPatch());
            Hook(new DoorKickSimplePatch());
            Hook(new SlidePatch());

            // Only with FIX BAYONETS installed: take over its stab key. Without it nothing below this line exists.
            if (BayonetCompat.Present) BayonetCompat.GateBlocked = Hook(new BayonetStabGatePatch());

            Hook(new ReplaceMeleePatch());
            Hook(new GamePlayerOwnerInputPatch());
            Hook(new QuickMeleeInputPatch());
        }

        private static bool Hook(SPTushonka.Reflection.Patching.ModulePatch patch)
        {
            try { patch.Enable(); return true; }
            catch (Exception e)
            {
                // The other hooks and the watched key still work.
                LogSource.LogWarning(patch.GetType().Name + " failed: " + e);
                return false;
            }
        }
    }
}
