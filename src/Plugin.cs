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
    }

    [BepInPlugin(Id, Name, Version)]
    [BepInDependency("com.sptushonka.core")]
    [BepInDependency("fixbayonets.client", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource LogSource;

        public const string Id = "com.sirhroflstomp.weaponbash";
        public const string Name = "sirhroflstomp-WeaponBash";
        public const string Version = "2.0.0";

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
        internal static ConfigEntry<bool> PistolOverhead;
        internal static ConfigEntry<int> CompactLength;
        internal static ConfigEntry<float> ButtTurn, ButtTilt, ButtThrust, ButtPivot, ChargeTurn, ChargePivot, ChargeShift;
        internal static ConfigEntry<bool> StillDoorKick;
        internal static ConfigEntry<float> WearPerHit, DoorPunch;

        // Sprint charge
        internal static ConfigEntry<bool> SprintCharge;
        internal static ConfigEntry<bool> FullMomentumFlash;
        internal static ConfigEntry<float> FullMomentumStrength;
        internal static ConfigEntry<float> ChargeMinSprint;
        internal static ConfigEntry<float> ChargeFullSprint;
        internal static ConfigEntry<float> ChargeMinDamage;
        internal static ConfigEntry<float> ChargeMaxDamage;
        internal static ConfigEntry<float> ChargeMinDistance;
        internal static ConfigEntry<float> ChargeMaxDistance;
        internal static ConfigEntry<float> ChargeContactDamage;
        internal static ConfigEntry<bool> StopSprintOnCharge;
        internal static ConfigEntry<float> ChargeSlide, ChargeCooldown;
        internal static ConfigEntry<bool> MeleeCharge;
        internal static ConfigEntry<bool> ChargeJamsWeapon;
        internal static ConfigEntry<string> JamType;
        internal static ConfigEntry<bool> BotsUnjam;
        internal static ConfigEntry<float> BotUnjamTime;
        internal static ConfigEntry<bool> ChargeOpensDoors;
        internal static ConfigEntry<bool> ChargeOpensLockedDoors;
        internal static ConfigEntry<float> LockedDoorMinCharge;
        internal static ConfigEntry<float> ChargeHeavyKg;
        internal static ConfigEntry<float> DoorExtraLunge;
        internal static ConfigEntry<float> DoorBehindDamage;
        internal static ConfigEntry<float> DoorConcussion, DoorConcussionIntensity;
        internal static ConfigEntry<float> SprintSpeedThreshold;

        // Bayonet and turret compatibility
        internal static ConfigEntry<bool> BayonetStab;
        internal static ConfigEntry<float> BayonetStabDamage;
        internal static ConfigEntry<float> BayonetReach;
        internal static ConfigEntry<float> BayonetChargeDamage;
        internal static ConfigEntry<bool> NoBashOnTurret;
        internal static ConfigEntry<float> BayonetRaise, BayonetRoll, BayonetShift;
        internal static ConfigEntry<bool> GrenadePunch, NoBashWhileReloading;
        internal static ConfigEntry<float> GrenadePunchDamage;

        // Feedback
        internal static ConfigEntry<bool> ObjectReaction;
        internal static ConfigEntry<float> ObjectDamage;
        internal static ConfigEntry<string> ObjectDamageType;
        internal static ConfigEntry<bool> SwingSound;
        internal static ConfigEntry<float> SwingVolume;
        internal static ConfigEntry<string> SwingClipName;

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

        private static ConfigDescription Range(string text, float min, float max)
        {
            return new ConfigDescription(text, new AcceptableValueRange<float>(min, max));
        }

        public override void Load()
        {
            LogSource = Log;

            const string general = "1. General";
            Enabled = Config.Bind(general, "Enabled", true, "Turns the whole mod on or off.");
            StillDoorKick = Config.Bind(general, "Kick doors when standing", true,
                "Standing still at a shut or locked door that can be breached, the melee key kicks it instead of swinging.");
            NoBashWhileReloading = Config.Bind(general, "No bash while reloading", true, "The melee key does nothing while the gun is being reloaded (and does not swap to a knife either).");
            ReplaceGameMelee = Config.Bind(general, "Replace game melee key", true,
                "While you hold a firearm, the game's quick-melee key does a weapon bash instead of pulling out your knife.");
            BashKey = Config.Bind(general, "Fallback bash key", new KeyboardShortcut(KeyCode.None),
                "A key of your own for the bash. Only needed if the mod can't work out or hook the game's melee key (melee presses do nothing or only work standing still). If you use it, unbind the game's melee key. Click it, then press the key you want.");
            PollMeleeKey = Config.Bind(general, "Watch melee key directly", true,
                "The game only passes the melee key on while you stand still. With this on, the mod learns your melee key the first time you press it standing still, then watches it itself so the bash also works while walking and sprinting.");
            LearnedKey = Config.Bind(general, "Learned melee key", "",
                new ConfigDescription("Filled in automatically. Clear it to make the mod learn your melee key again.", null,
                    new ConfigurationManagerAttributes { Browsable = false }));

            const string damage = "2. Damage";
            GrenadePunch = Config.Bind(damage, "Punch with grenades", true, "With a grenade in your hands the melee key punches with it (and a sprint charge becomes a shoulder-first barge) instead of the game's quick knife swap.");
            GrenadePunchDamage = Config.Bind(damage, "Grenade punch damage", 12f, Range("Damage of a punch with a grenade in hand, before any charge bonus.", 0f, 200f));
            MinDamage = Config.Bind(damage, "Min damage", 6f, Range("Damage with the biggest, heaviest, clumsiest gun.", 0f, 100f));
            MaxDamage = Config.Bind(damage, "Max damage", 22f, Range("Damage with the smallest, most ergonomic gun. Keep it below your knives' damage so a real melee weapon stays the better choice.", 0f, 100f));
            Penetration = Config.Bind(damage, "Armor penetration", 1f, Range("How well a bash gets through armor. 1 matches the game's own knife hit, so armor shrugs it off.", 0f, 60f));
            Reach = Config.Bind(damage, "Reach (m)", 1.3f, Range("How far in front of you a bash reaches.", 0.5f, 3f));
            ErgoVsWeight = Config.Bind(damage, "Ergonomics vs weight", 0.6f, Range("How handy a gun is for bashing depends on its ergonomics and its weight. This sets the balance: 1 is all ergonomics, 0 is all weight.", 0f, 1f));

            WearPerHit = Config.Bind(damage, "Weapon wear per hit", 0.25f, Range("Durability your gun loses each time a bash or charge hits something. 0 turns it off.", 0f, 3f));

            const string timing = "3. Timing";
            SlowDuration = Config.Bind(timing, "Bash time, clumsy gun (s)", 0.95f, Range("How long a bash takes with the worst weapon.", 0.2f, 3f));
            FastDuration = Config.Bind(timing, "Bash time, handy gun (s)", 0.55f, Range("How long a bash takes with the best weapon.", 0.2f, 3f));
            Cooldown = Config.Bind(timing, "Extra cooldown (s)", 0.35f, Range("The pause after a bash before you can do another.", 0f, 5f));
            StaminaCost = Config.Bind(timing, "Stamina cost", 6f, Range("How much stamina a bash uses. 0 makes it free.", 0f, 50f));

            const string animation = "4. Animation";
            ShoveThreshold = Config.Bind(animation, "Barrel-shove threshold", 0.65f, Range("Guns at least this handy get the compact barrel shove, clumsier ones the buttstroke. Assault rifles, carbines and DMRs always buttstroke; machine guns always shove.", 0f, 1f));
            AnimScale = Config.Bind(animation, "Animation scale", 1f, Range("Scales how far the gun travels and turns during a bash.", 0f, 3f));
            PistolOverhead = Config.Bind(animation, "Pistol: one-handed overhead swing", true, "Pistols are swung one-handed from overhead, with the off hand dropping away.");
            CompactLength = Config.Bind(animation, "Pistol whip for small guns (max length)", 2,
                new ConfigDescription("Any gun this many cells long or shorter gets the pistol whip too. The length is the gun's width in the inventory right now, so a folded or removed stock makes it shorter. The barrel counts, but anything on the muzzle (suppressors, brakes, adapters, barrel extensions) is left out. 0 means pistols only.",
                    new AcceptableValueRange<int>(0, 10)));
            ButtTurn = Config.Bind(animation, "Buttstroke: turn", 65f, Range("How far the muzzle swings aside to bring the stock forward, in degrees.", 0f, 120f));
            ButtTilt = Config.Bind(animation, "Buttstroke: muzzle lift", 20f, Range("How far the muzzle tips up, in degrees.", -30f, 60f));
            ButtThrust = Config.Bind(animation, "Buttstroke: thrust (m)", 0.22f, Range("How far the stock is driven forward.", 0f, 0.5f));
            ButtPivot = Config.Bind(animation, "Buttstroke: pivot (m)", 0.12f, Range("How far up the barrel the gun turns. Higher sends the stock further forward.", 0f, 0.4f));

            ChargeTurn = Config.Bind(animation, "Charge: turn", 85f, Range("How far the gun turns side-on during a charge, in degrees. 90 holds it square across the door.", 0f, 120f));

            ChargePivot = Config.Bind(animation, "Charge: pivot up the barrel (m)", 0.25f, Range("The gun turns side-on about a point this far up the barrel, which swings the stock out to the right so the side of the gun meets the door instead of the stock.", 0f, 0.8f));
            ChargeShift = Config.Bind(animation, "Charge: shift right (m)", 0.10f, Range("Moves the side-on gun further to the right of the screen during a charge.", -0.5f, 0.8f));

            const string charge = "5. Sprint charge";
            SprintCharge = Config.Bind(charge, "Sprint charge", true, "Bashing while sprinting makes you lunge forward and hit harder.");
            ChargeMinSprint = Config.Bind(charge, "Min sprint time (s)", 1f, Range("You need to have sprinted this long to charge. Less than that is a normal bash.", 0f, 10f));
            ChargeFullSprint = Config.Bind(charge, "Max rampup sprint time (s)", 5f, Range("Sprinting this long gives the strongest charge. Only a charge at full strength jams an enemy's gun.", 1f, 20f));
            FullMomentumFlash = Config.Bind(charge, "Full momentum flash", true, "A brief white vignette when your sprint reaches full momentum.");
            FullMomentumStrength = Config.Bind(charge, "Full momentum flash opacity", 0.12f, Range("How visible the full momentum flash is at its strongest.", 0.02f, 0.5f));
            ChargeMinDamage = Config.Bind(charge, "Bonus damage, weakest", 5f, Range("Extra bash damage after a short sprint with a light load.", 0f, 200f));
            ChargeMaxDamage = Config.Bind(charge, "Bonus damage, strongest", 40f, Range("Extra bash damage after a full sprint with a heavy load.", 0f, 200f));
            ChargeMinDistance = Config.Bind(charge, "Lunge distance, shortest (m)", 0.8f, Range("How far you lunge after a short sprint.", 0f, 10f));
            ChargeMaxDistance = Config.Bind(charge, "Lunge distance, longest (m)", 3f, Range("How far you lunge after a full sprint.", 0f, 10f));
            ChargeContactDamage = Config.Bind(charge, "Contact damage", 30f, Range("Damage dealt to every enemy you run into during a charge, once per enemy. It is the same however strong the charge is. 0 turns it off.", 0f, 500f));
            ChargeSlide = Config.Bind(charge, "Slide distance after charge (m)", 1.2f, Range("How far you skid before stopping after a full-strength charge. 0 stops you dead.", 0f, 3f));
            ChargeCooldown = Config.Bind(charge, "Charge cooldown (s)", 2f, Range("How long after a charge before a new run-up can begin.", 0f, 15f));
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
            DoorExtraLunge = Config.Bind(charge, "Extra lunge through a door (m)", 0.6f, Range("How much further a charge carries you once it has kicked a door open. 0 turns it off.", 0f, 3f));
            DoorBehindDamage = Config.Bind(charge, "Door damage to people behind", 25f, Range("Damage to anyone standing behind a door that a charge kicks open. 0 turns it off.", 0f, 500f));
            DoorConcussion = Config.Bind(charge, "Door concussion (s)", 4f, Range("How long anyone hit by a door breach is concussed. 0 turns it off.", 0f, 30f));
            DoorConcussionIntensity = Config.Bind(charge, "Door concussion strength", 1f, Range("How strong the concussion is.", 0f, 5f));
            SprintSpeedThreshold = Config.Bind(charge, "Sprint speed threshold (m/s)", 3.5f, Range("Only used if the game's sprint state can't be read: moving faster than this counts as sprinting.", 1f, 10f));

            const string feedback = "6. Feedback";
            DoorPunch = Config.Bind(feedback, "Door hit aim punch", 3f, Range("How hard your view jolts when you hit a door, in degrees. 0 turns it off.", 0f, 10f));
            ObjectReaction = Config.Bind(feedback, "Objects react to hits", true, "Bashes count as a melee hit on objects, so glass breaks and other props can react.");
            ObjectDamage = Config.Bind(feedback, "Object hit damage", 60f, Range("The damage a bash does to glass, doors and other objects. This is separate from the damage it does to characters.", 0f, 500f));
            ObjectDamageType = Config.Bind(feedback, "Object hit type", "Melee", "Whether objects take the hit as Melee or Bullet. Try Bullet if glass won't break.");
            SwingSound = Config.Bind(feedback, "Swing sound", true, "Plays a knife whoosh when you bash.");
            SwingVolume = Config.Bind(feedback, "Swing volume", 1f, Range("How loud the whoosh is.", 0f, 2f));
            SwingClipName = Config.Bind(feedback, "Swing clip name", "", "Optional. Only use whoosh sounds whose name contains this text (for example 'knife_bayonet_swing'). Leave empty to use any knife swing sound that is loaded.");

            const string compat = "7. Bayonet and turret compatibility";
            BayonetStab = Config.Bind(compat, "Bayonet stab", true,
                "Only used with FIX BAYONETS! installed. With a bayonet fixed to the gun in your hands, the melee key and that mod's stab key both do a barrel prod with the bayonet instead of a bash, and a sprint charge becomes a bayonet charge. Off leaves that mod's own stab alone.");
            BayonetStabDamage = Config.Bind(compat, "Stab damage multiplier", 1f,
                Range("Multiplies the bayonet's own stab damage. 1 is the same as stabbing with the bayonet as a knife. Penetration is always the bayonet's own.", 0f, 5f));
            BayonetReach = Config.Bind(compat, "Extra reach (m)", 0.35f,
                Range("How much further a bayonet stab or charge reaches than a plain bash, because of the blade.", 0f, 1f));
            BayonetChargeDamage = Config.Bind(compat, "Bayonet charge damage multiplier", 2f,
                Range("A sprint charge with a bayonet fixed multiplies the strike's damage (the stab plus the sprint bonus) and the contact damage by this. 1 gives no extra damage.", 1f, 10f));
            BayonetRaise = Config.Bind(compat, "Bayonet charge: raise (m)", 0.12f, Range("How far the gun is raised during a bayonet charge, like a spear held high.", 0f, 0.4f));
            BayonetShift = Config.Bind(compat, "Bayonet charge: shift right (m)", 0.15f, Range("Moves the gun over to the right-hand side of the screen during a bayonet charge, so the shoulder stays out of the middle.", -0.5f, 0.8f));
            BayonetRoll = Config.Bind(compat, "Bayonet charge: roll (deg)", 70f, Range("How far the gun rolls onto its side while it is thrust forward. Negative rolls it the other way.", -120f, 120f));
            NoBashOnTurret = Config.Bind(compat, "No bash on mounted turrets", true,
                "While on a mounted turret (AGS-30, DShK and the other stationary weapons) the melee key does no bash, charge or door kick from this mod.");

            AddComponent<BashController>();

            // Door breaches: hit whoever stands behind the door at the moment it is kicked open.
            Hook(new DoorKickWithPositionPatch());
            Hook(new DoorKickSimplePatch());
            Hook(new SlidePatch());

            // Only with FIX BAYONETS installed: take over its stab key. Without it nothing below this line exists.
            if (BayonetCompat.Present) BayonetCompat.GateBlocked = Hook(new BayonetStabGatePatch());

            if (ReplaceGameMelee.Value)
            {
                Hook(new ReplaceMeleePatch());
                Hook(new GamePlayerOwnerInputPatch());
                Hook(new QuickMeleeInputPatch());
            }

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
