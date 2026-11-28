using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Lets the config menu hide an entry that is only for the mod's own bookkeeping.</summary>
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;
    }

    [BepInPlugin(Id, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Id = "com.sirhroflstomp.weaponbash";
        public const string Name = "sirhroflstomp-WeaponBash";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;

        // General
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> ReplaceGameMelee;
        internal static ConfigEntry<KeyboardShortcut> BashKey;
        internal static ConfigEntry<bool> PollMeleeKey;
        internal static ConfigEntry<string> LearnedKey;

        // Damage
        internal static ConfigEntry<float> MinDamage;
        internal static ConfigEntry<float> MaxDamage;
        internal static ConfigEntry<float> Penetration;
        internal static ConfigEntry<float> Reach;
        internal static ConfigEntry<float> ErgoVsWeight;

        // Timing
        internal static ConfigEntry<float> SlowDuration;
        internal static ConfigEntry<float> FastDuration;
        internal static ConfigEntry<float> Cooldown;
        internal static ConfigEntry<float> StaminaCost;

        // Animation
        internal static ConfigEntry<float> ShoveThreshold;
        internal static ConfigEntry<float> AnimScale;
        internal static ConfigEntry<bool> MoveArms;
        internal static ConfigEntry<bool> PistolOverhead;

        // Sprint charge
        internal static ConfigEntry<bool> SprintCharge;
        internal static ConfigEntry<float> ChargeMinSprint;
        internal static ConfigEntry<float> ChargeFullSprint;
        internal static ConfigEntry<float> ChargeMinDamage;
        internal static ConfigEntry<float> ChargeMaxDamage;
        internal static ConfigEntry<float> ChargeMinDistance;
        internal static ConfigEntry<float> ChargeMaxDistance;
        internal static ConfigEntry<float> ChargeContactDamage;
        internal static ConfigEntry<bool> StopSprintOnCharge;
        internal static ConfigEntry<bool> MeleeCharge;
        internal static ConfigEntry<bool> ChargeJamsWeapon;
        internal static ConfigEntry<string> JamType;
        internal static ConfigEntry<bool> BotsUnjam;
        internal static ConfigEntry<float> BotUnjamTime;
        internal static ConfigEntry<bool> ChargeOpensDoors;
        internal static ConfigEntry<bool> ChargeOpensLockedDoors;
        internal static ConfigEntry<float> LockedDoorMinCharge;
        internal static ConfigEntry<float> ChargeHeavyKg;
        internal static ConfigEntry<float> SprintSpeedThreshold;

        // Feedback
        internal static ConfigEntry<bool> ObjectReaction;
        internal static ConfigEntry<float> ObjectDamage;
        internal static ConfigEntry<string> ObjectDamageType;
        internal static ConfigEntry<bool> SwingSound;
        internal static ConfigEntry<float> SwingVolume;
        internal static ConfigEntry<string> SwingClipName;
        internal static ConfigEntry<bool> GruntEnabled;
        internal static ConfigEntry<string> GruntTriggers;
        internal static ConfigEntry<float> GruntChance;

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

            try
            {
                key = (KeyCode)Enum.Parse(typeof(KeyCode), name);
                return key != KeyCode.None;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>True on the frame the bash key goes down.</summary>
        internal static bool BashKeyDown()
        {
            if (BashKey.Value.MainKey != KeyCode.None) return BashKey.Value.IsDown();

            KeyCode key;
            return TryGetPollKey(out key) && Input.GetKeyDown(key);
        }

        private static ConfigDescription Range(string text, float min, float max)
        {
            return new ConfigDescription(text, new AcceptableValueRange<float>(min, max));
        }

        private void Awake()
        {
            Log = Logger;

            const string general = "1. General";
            Enabled = Config.Bind(general, "Enabled", true, "Turns the whole mod on or off.");
            ReplaceGameMelee = Config.Bind(general, "Replace game melee key", true,
                "While you hold a firearm, the game's quick-melee key does a weapon bash instead of pulling out your knife.");
            BashKey = Config.Bind(general, "Fallback bash key", new KeyboardShortcut(KeyCode.None),
                "A key of your own for the bash. Only needed if the mod can't work out or hook the game's melee key (the log will say so). If you use it, unbind the game's melee key. Click it, then press the key you want.");
            PollMeleeKey = Config.Bind(general, "Watch melee key directly", true,
                "The game only passes the melee key on while you stand still. With this on, the mod learns your melee key the first time you press it standing still, then watches it itself so the bash also works while walking and sprinting.");
            LearnedKey = Config.Bind(general, "Learned melee key", "",
                new ConfigDescription("Filled in automatically. Clear it to make the mod learn your melee key again.", null,
                    new ConfigurationManagerAttributes { Browsable = false }));

            const string damage = "2. Damage";
            MinDamage = Config.Bind(damage, "Min damage", 6f, Range("Damage with the biggest, heaviest, clumsiest gun.", 0f, 100f));
            MaxDamage = Config.Bind(damage, "Max damage", 22f, Range("Damage with the smallest, most ergonomic gun. Keep it below your knives' damage so a real melee weapon stays the better choice.", 0f, 100f));
            Penetration = Config.Bind(damage, "Armor penetration", 1f, Range("How well a bash gets through armor. 1 matches the game's own knife hit, so armor shrugs it off.", 0f, 60f));
            Reach = Config.Bind(damage, "Reach (m)", 1.3f, Range("How far in front of you a bash reaches.", 0.5f, 3f));
            ErgoVsWeight = Config.Bind(damage, "Ergonomics vs weight", 0.6f, Range("How handy a gun is for bashing depends on its ergonomics and its weight. This sets the balance: 1 is all ergonomics, 0 is all weight.", 0f, 1f));

            const string timing = "3. Timing";
            SlowDuration = Config.Bind(timing, "Bash time, clumsy gun (s)", 0.95f, Range("How long a bash takes with the worst weapon.", 0.2f, 3f));
            FastDuration = Config.Bind(timing, "Bash time, handy gun (s)", 0.55f, Range("How long a bash takes with the best weapon.", 0.2f, 3f));
            Cooldown = Config.Bind(timing, "Extra cooldown (s)", 0.35f, Range("The pause after a bash before you can do another.", 0f, 5f));
            StaminaCost = Config.Bind(timing, "Stamina cost", 6f, Range("How much stamina a bash uses. 0 makes it free.", 0f, 50f));

            const string animation = "4. Animation";
            ShoveThreshold = Config.Bind(animation, "Barrel-shove threshold", 0.65f, Range("Guns at least this handy get the compact barrel shove. Clumsier ones get the wide buttstroke.", 0f, 1f));
            AnimScale = Config.Bind(animation, "Animation scale", 1f, Range("Scales how far the gun travels and turns during a bash.", 0f, 3f));
            MoveArms = Config.Bind(animation, "Move arms with weapon", true, "Moves your arms along with the gun. Turn this off if the arms look wrong.");
            PistolOverhead = Config.Bind(animation, "Pistol: one-handed overhead swing", true, "Pistols are swung one-handed from overhead, with the off hand dropping away. Needs 'Move arms with weapon'.");

            const string charge = "5. Sprint charge";
            SprintCharge = Config.Bind(charge, "Sprint charge", true, "Bashing while sprinting makes you lunge forward and hit harder.");
            ChargeMinSprint = Config.Bind(charge, "Min sprint time (s)", 1f, Range("You need to have sprinted this long to charge. Less than that is a normal bash.", 0f, 10f));
            ChargeFullSprint = Config.Bind(charge, "Max rampup sprint time (s)", 5f, Range("Sprinting this long gives the strongest charge. Only a charge at full strength jams an enemy's gun.", 1f, 20f));
            ChargeMinDamage = Config.Bind(charge, "Bonus damage, weakest", 5f, Range("Extra bash damage after a short sprint with a light load.", 0f, 200f));
            ChargeMaxDamage = Config.Bind(charge, "Bonus damage, strongest", 40f, Range("Extra bash damage after a full sprint with a heavy load.", 0f, 200f));
            ChargeMinDistance = Config.Bind(charge, "Lunge distance, shortest (m)", 0.8f, Range("How far you lunge after a short sprint.", 0f, 10f));
            ChargeMaxDistance = Config.Bind(charge, "Lunge distance, longest (m)", 3f, Range("How far you lunge after a full sprint.", 0f, 10f));
            ChargeContactDamage = Config.Bind(charge, "Contact damage", 30f, Range("Damage dealt to every enemy you run into during a charge, once per enemy. It is the same however strong the charge is. 0 turns it off.", 0f, 500f));
            StopSprintOnCharge = Config.Bind(charge, "End sprint on charge", true, "Ends your sprint as the charge starts so the gun comes up out of the sprint pose. Turn this off if the lunge looks jerky.");
            MeleeCharge = Config.Bind(charge, "Charge with melee weapons", true, "With a knife or other melee weapon in hand, the melee key after a sprint charges too. Without a sprint it is just the normal swing.");
            ChargeJamsWeapon = Config.Bind(charge, "Panic attack at full strength", true, "Ramming an enemy with a full-strength charge gives them a panic attack, which jams the weapon they are holding.");
            JamType = Config.Bind(charge, "Jam type", "Jam", "The malfunction a panic attack causes: Jam, Misfire, Feed, HardSlide or SoftSlide.");
            BotsUnjam = Config.Bind(charge, "Panicked bots clear their jams", true, "Bots clear the jam themselves after a few seconds. Without this their AI never notices it and they stay jammed.");
            BotUnjamTime = Config.Bind(charge, "Bot unjam time (s)", 4f, Range("About how long a bot takes to clear a jam. It varies by roughly a third each time.", 0.5f, 30f));
            ChargeOpensDoors = Config.Bind(charge, "Charge opens doors", true, "Charging into a shut door kicks it open, the same way the game's own door kick does.");
            ChargeOpensLockedDoors = Config.Bind(charge, "Charge opens locked doors", false, "A strong enough charge also bursts locked doors open. This gets past keys, so it is off by default. A locked door that holds shakes instead.");
            LockedDoorMinCharge = Config.Bind(charge, "Locked door min strength", 0.7f, Range("How strong a charge has to be to burst a locked door, from 0 to 1. Sprint time and load both count.", 0f, 1f));
            ChargeHeavyKg = Config.Bind(charge, "Heavy load (kg)", 70f, Range("The carried weight that counts as a fully heavy load when working out charge strength.", 20f, 150f));
            SprintSpeedThreshold = Config.Bind(charge, "Sprint speed threshold (m/s)", 3.5f, Range("Only used if the game's sprint state can't be read: moving faster than this counts as sprinting.", 1f, 10f));

            const string feedback = "6. Feedback";
            ObjectReaction = Config.Bind(feedback, "Objects react to hits", true, "Bashes count as a melee hit on objects, so glass breaks and other props can react.");
            ObjectDamage = Config.Bind(feedback, "Object hit damage", 60f, Range("The damage a bash does to glass, doors and other objects. This is separate from the damage it does to characters.", 0f, 500f));
            ObjectDamageType = Config.Bind(feedback, "Object hit type", "Melee", "Whether objects take the hit as Melee or Bullet. Try Bullet if glass won't break.");
            SwingSound = Config.Bind(feedback, "Swing sound", true, "Plays a knife whoosh when you bash.");
            SwingVolume = Config.Bind(feedback, "Swing volume", 1f, Range("How loud the whoosh is.", 0f, 2f));
            SwingClipName = Config.Bind(feedback, "Swing clip name", "", "Optional. Only use whoosh sounds whose name contains this text (for example 'knife_bayonet_swing'). Leave empty to use any knife swing sound that is loaded.");
            GruntEnabled = Config.Bind(feedback, "Grunt on swing", true, "Your character makes a noise when they swing.");
            GruntTriggers = Config.Bind(feedback, "Grunt voice lines", "OnBreath", "The voice lines to try, separated by commas. The first one that plays is used (for example 'OnBreath,OnFight').");
            GruntChance = Config.Bind(feedback, "Grunt chance", 0.85f, Range("How often a swing makes a noise.", 0f, 1f));

            gameObject.AddComponent<BashController>();

            if (ReplaceGameMelee.Value)
            {
                Hook(new ReplaceMeleePatch(), "the game's melee key");
                Hook(new GamePlayerOwnerInputPatch(), "the melee input");
                Hook(new QuickMeleeInputPatch(), "the melee input");
            }

            Log.LogInfo(Name + " " + Version + " loaded");
        }

        private static void Hook(SPT.Reflection.Patching.ModulePatch patch, string what)
        {
            try { patch.Enable(); }
            catch (Exception e)
            {
                Log.LogWarning("Could not hook " + what + " (" + e.Message + ").");
            }
        }
    }
}
