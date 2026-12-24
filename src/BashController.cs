using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Does the bash itself: rates the weapon, plays the shove on the viewmodel and lands the hit on the impact
    /// frame. It also handles the sprint charge, melee weapon swings and keeping weapon lasers in step.
    /// Runs late so the shove sits on top of the game's own weapon animation.
    /// </summary>
    internal class BashController : MonoBehaviour
    {
        internal static BashController Instance;

        public BashController(IntPtr pointer) : base(pointer) { }

        // Kept in a field so the same delegate can be removed again.
        private UnityEngine.Events.UnityAction _beforeRender;

        // Timing of the animation, as fractions of the whole bash.
        private const float WindupEnd = 0.30f;
        private const float Impact = 0.45f;

        private const float MeleeChargeTime = 0.6f;
        private const float ContactReach = 0.9f;

        // A pose is an offset in camera space (x right, y up, z forward, in metres) plus a rotation in degrees
        // (x pitch with + muzzle down, y yaw with + muzzle right, z roll). Off is only used by the overhead
        // swing and says where the off-hand arm drops to.
        private struct Pose
        {
            public Vector3 Pos, Euler, Off;
            public static Pose Lerp(Pose a, Pose b, float t) =>
                new Pose { Pos = Vector3.Lerp(a.Pos, b.Pos, t), Euler = Vector3.Lerp(a.Euler, b.Euler, t), Off = Vector3.Lerp(a.Off, b.Off, t) };
        }

        // Barrel shove / pistol whip: a short pull back, then a quick thrust.
        private static readonly Pose ShoveWind = new Pose { Pos = new Vector3(0.02f, -0.03f, -0.07f), Euler = new Vector3(-7f, 0f, 0f) };
        private static readonly Pose ShoveHit = new Pose { Pos = new Vector3(0f, 0.02f, 0.20f), Euler = new Vector3(5f, 0f, 0f) };

        // Buttstroke: the muzzle is thrown back past the off-hand side so the stock points at the target, then the
        // stock is driven straight in. Most of the turn happens in the wind-up, so the hit is a thrust, not a sweep.
        private static Pose ButtWind => new Pose
        {
            Pos = new Vector3(0.02f, -0.04f, -0.10f),
            Euler = new Vector3(-Plugin.ButtTilt.Value * 0.7f, -Plugin.ButtTurn.Value * 0.8f, 12f)
        };
        private static Pose ButtHit => new Pose
        {
            Pos = new Vector3(-0.10f, 0.02f, Plugin.ButtThrust.Value),
            Euler = new Vector3(-Plugin.ButtTilt.Value, -Plugin.ButtTurn.Value, 18f)
        };

        // Charge: the gun is swung square across the body, parallel to what it hits, and rammed forward like a barge.
        // It is moved to the right (see the pivot in ApplyBash) so the side of the gun meets the door, not the stock.
        private static Pose SideWind => new Pose
        {
            Pos = new Vector3(0.06f + Plugin.ChargeShift.Value, -0.04f, -0.12f),
            Euler = new Vector3(-4f, Plugin.ChargeTurn.Value * 0.3f, 10f)
        };
        private static Pose SideHit => new Pose
        {
            Pos = new Vector3(-0.04f + Plugin.ChargeShift.Value, 0f, 0.24f),
            Euler = new Vector3(2f, -Plugin.ChargeTurn.Value, -6f)
        };

        // Bayonet charge: the gun is raised, turned nearly onto its side and thrust forward, its tip pointing in
        // towards the middle of the screen. The whole charge is the hit, as with the side-on barge.
        private const float BayonetThrust = 0.14f;
        private static Pose BayonetHold => new Pose
        {
            Pos = new Vector3(Plugin.BayonetShift.Value, Plugin.BayonetRaise.Value, 0.06f),
            Euler = new Vector3(4f, -8f, Plugin.BayonetRoll.Value)
        };

        // Grenade: a punch. The rig is drawn back and driven straight forward, with a little turn into it. In a
        // charge the fist is held forward through the lunge.
        private static readonly Pose PunchWind = new Pose { Pos = new Vector3(0.06f, -0.04f, -0.14f), Euler = new Vector3(-4f, 10f, -4f) };
        private static readonly Pose PunchHit = new Pose { Pos = new Vector3(-0.01f, 0.02f, 0.32f), Euler = new Vector3(5f, -6f, 4f) };
        private static readonly Pose PunchHold = new Pose { Pos = new Vector3(0.04f, 0.02f, 0.20f), Euler = new Vector3(3f, -4f, 0f) };

        // Pistol: a one-handed overhead swing. The gun arm pivots at the shoulder, raised and then chopped down,
        // while the off-hand arm drops away.
        private static readonly Pose OverWind = new Pose { Pos = new Vector3(0f, 0f, -0.02f), Euler = new Vector3(-62f, 6f, 8f), Off = new Vector3(-0.02f, -0.30f, -0.06f) };
        private static readonly Pose OverHit = new Pose { Pos = new Vector3(0f, 0f, 0.06f), Euler = new Vector3(12f, -4f, -6f), Off = new Vector3(-0.02f, -0.28f, -0.04f) };

        // Bash state
        private bool _chargeStyle, _worn, _playing, _hitDone, _overhead, _shoveStyle, _swingDone;
        private float _start, _duration, _nextAllowed, _damage;

        // A charge holds its pose until the lunge is over (side-on, or raised like a spear with a bayonet).
        private bool _hadHold, _holding, _grenadeStyle;
        private Item _bashItem; // what is in the hands for this bash: the gun, or the grenade

        // The whole charge is the melee hit: no strike swings at the end, the gun just comes back.
        private bool _bargeStrike;
        private const float BargeRecover = 0.3f;

        // A door breach is dealt with once, however many of the game's kick calls it makes.
        private Component _lastSlamDoor;
        private float _lastSlamTime = -10f;
        private float _shoveStart;
        private Pose _holdPose;
        private const float HoldTurnIn = 0.12f;

        // Bayonet state: the knife in the gun's bayonet slot while the bash is a stab, and what a charge does with it.
        private bool _stabStyle, _chargeBayonet;
        private Item _bayonetItem;
        private float _penetration, _chargePen, _reach;
        private Player _player;
        private object _controller;
        private readonly List<(float Due, Player Victim, Item Weapon)> _unjams = new List<(float, Player, Item)>();

        // Sprint charge state
        private float _sprintTime, _lastSprintSeen;
        private bool _charging, _chargeFull, _meleeCharge, _doorDone;
        private float _chargeStart, _chargeDuration, _chargeDistance, _chargeMoved, _chargeMomentum;
        private Vector3 _chargeDir;
        private Item _chargeItem;
        private readonly HashSet<IntPtr> _contacted = new HashSet<IntPtr>();

        // Going through a door: the extra lunge once it is kicked open, and who behind it has been hit.
        private float _extraTotal, _extraStart, _extraMoved;
        private bool _doorsAhead;       // there is a door somewhere along this charge's path
        private float _nextDoorProbe;
        private const float DoorProbeInterval = 0.04f;
        private const float ExtraTime = 0.25f;
        private readonly HashSet<IntPtr> _doorVictims = new HashSet<IntPtr>();

        // Melee weapon swing state
        private float _lastMeleeSwing = -10f;
        private bool _swingPending;
        private static MethodInfo _kickMethod;
        private static Type _kickType;

        // The weapon root comes first, then the two collarbones so the arms travel with the gun.
        private Transform[] _targets;
        private Vector3[] _basePos, _appliedPos;
        private Quaternion[] _baseRot, _appliedRot;
        private bool _applied;

        // Laser handling
        private static bool _laserResolved;
        private static Type _beamType, _comboType;
        private static Il2CppSystem.Type _beamIl2Cpp;
        private static MethodInfo _beamUpdate, _comboUpdateBeams;
        private bool _beamsTaken;
        private readonly List<Behaviour> _drivenBeams = new List<Behaviour>();
        private readonly List<Component> _drivenCombos = new List<Component>();

        private void Awake()
        {
            Instance = this;
            // Searching the game's types is slow, so it is done while loading rather than on the first swing.
            ResolveLaserTypes();
            DoorBash.Resolve();
            Feedback.Resolve();
        }

        private void OnEnable()
        {
            _beforeRender = (Action)BeforeRender;
            Application.add_onBeforeRender(_beforeRender);
        }

        private void OnDisable()
        {
            Application.remove_onBeforeRender(_beforeRender);
            ReleaseBeams();
        }

        /// <summary>True on a mounted turret, where this mod does nothing (if that is switched on).</summary>
        internal static bool OnTurret(Player player)
        {
            return Plugin.NoBashOnTurret.Value && BayonetCompat.OnMountedTurret(player);
        }

        internal static Player MainPlayer()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            return gw != null ? gw.MainPlayer : null;
        }

        private void OnGUI()
        {
            try { FullMomentum.Draw(); }
            catch (Exception e) { Il2Cpp.WarnOnce("Vignette failed", e); }
        }

        private void Update()
        {
            try { Tick(); }
            catch (Exception e) { Il2Cpp.WarnOnce("Update failed", e); }
        }

        [HideFromIl2Cpp]
        private void Tick()
        {
            if (!Plugin.Enabled.Value) return;

            var p = MainPlayer();
            if (p == null) return;

            Safe("Unjam", StepUnjams);
            Safe("Held gun unjam", () => WeaponJam.ClearIfHeld(p));
            Safe("Aim punch", () => AimPunch.Step(p));
            Safe("Sound search", () => Feedback.PrepareSounds(p));
            Safe("Sprint tracking", () => TrackSprint(p));
            Safe("Momentum cue", () => FullMomentum.Step(_sprintTime)); // before a charge resets the run-up
            Safe("Charge", () => StepCharge(p));
            Safe("Charge slide", () => StepSlide(p));

            if (Plugin.BashKeyDown())
            {
                if (IsMelee(p)) TryMeleeCharge(p);
                else TryBash(p);
            }
            else if (Input.anyKeyDown && BayonetCompat.Active && BayonetCompat.GateBlocked && !Cursor.visible
                     && BayonetCompat.StabKeyDown() && BayonetCompat.HasBayonetInHands(p))
            {
                // FIX BAYONETS' stab button, taken over: it does the bayonet bash (and charge) instead of that mod's own thrust.
                TryBash(p);
            }
        }

        [HideFromIl2Cpp]
        private static void Safe(string name, Action step)
        {
            try { step(); }
            catch (Exception e) { Il2Cpp.WarnOnce(name + " failed", e); }
        }

        /// <summary>Tracks how long the player has been sprinting without a break. Short gaps are forgiven.</summary>
        [HideFromIl2Cpp]
        private void TrackSprint(Player p)
        {
            // No run-up builds while the last charge is cooling down.
            if (!Plugin.SprintCharge.Value || _chargeRunning || Time.time < _chargeReadyAt) { _sprintTime = 0f; return; }

            if (PlayerMotion.IsSprinting(p))
            {
                _sprintTime += Time.deltaTime;
                _lastSprintSeen = Time.time;
            }
            else if (Time.time - _lastSprintSeen > 0.25f)
            {
                _sprintTime = 0f;
            }
        }

        // ------------------------------------------------------------------ sprint charge

        /// <summary>Lunges the player forward during a charge, easing in, and deals with whatever is in the way.</summary>
        [HideFromIl2Cpp]
        private void StepCharge(Player p)
        {
            if (!_charging && _extraTotal <= 0f) return;
            if (_chargeDuration <= 0f || (!_playing && !_meleeCharge) || (_meleeCharge && !IsMelee(p)))
            {
                EndCharge();
                return;
            }

            if (_meleeCharge && _swingPending && SwingMelee(p)) _swingPending = false;

            var cam = p.CameraPosition;

            if (cam != null && DamageBridge.ChargeSmash(p, _chargeItem, cam.position, _chargeDir, _contacted) && !_meleeCharge)
                Wear(_chargeItem);

            if (cam != null && (Plugin.ChargeContactDamage.Value > 0f || _bargeStrike))
            {
                Player victim;
                float contact = Plugin.ChargeContactDamage.Value * (_chargeBayonet ? Plugin.BayonetChargeDamage.Value : 1f)
                              + (_bargeStrike ? _damage : 0f); // the barge is the melee hit: contact plus what the strike would have done
                float contactReach = ContactReach + (_chargeBayonet ? Plugin.BayonetReach.Value : 0f);
                if (DamageBridge.ChargeContact(p, _chargeItem, cam.position, _chargeDir, contactReach,
                        contact, _chargePen, _contacted, out victim))
                {
                    if (!_meleeCharge) Wear(_chargeItem);
                    if (_chargeFull && Plugin.ChargeJamsWeapon.Value) WeaponJam.Panic(victim);
                }
            }

            if (cam != null && !_doorDone && _doorsAhead && Plugin.ChargeOpensDoors.Value && Time.time >= _nextDoorProbe)
            {
                _nextDoorProbe = Time.time + DoorProbeInterval;
                Component kicked;
                _doorDone = DoorBash.TryOpen(p, cam.position, _chargeDir, _chargeMomentum, out kicked);
                if (_doorDone)
                {
                    AimPunch.Start(p);
                    if (!_meleeCharge) Wear(_chargeItem);
                    if (kicked != null) OnDoorKicked();
                }
            }

            float t = Mathf.Clamp01((Time.time - _chargeStart) / _chargeDuration);
            if (_charging)
            {
                float eased = t * t * (2f - t);
                float delta = _chargeDistance * eased - _chargeMoved;
                if (delta > 0.0001f)
                {
                    float step = _doorsAhead ? DoorBash.ClearDistance(p, _chargeDir, delta) : delta;
                    if (step < delta)
                    {
                        // Up against a closed door: the lunge is over, but the strike carries on.
                        if (step > 0.0001f) PlayerMotion.Move(p, _chargeDir * step, Time.deltaTime);
                        _charging = false;
                    }
                    else if (PlayerMotion.Move(p, _chargeDir * delta, Time.deltaTime)) _chargeMoved += delta;
                    else _charging = false; // nothing to move the player with; the bonus damage still applies
                }
            }

            if (_extraTotal > 0f)
            {
                StepExtraLunge(p);
                if (_extraTotal <= 0f && !_charging) EndCharge(); // the extra was the last of it
            }

            if (t >= 1f)
            {
                _charging = false; // the lunge is over; an extra through a door may still be going
                if (_extraTotal <= 0f) EndCharge();
            }
        }

        /// <summary>
        /// The game has just kicked a door open (a charge, the melee key at a door, or the Breach option): hit and
        /// concuss whoever stands behind it. Kicks made by other characters are ignored.
        /// </summary>
        [HideFromIl2Cpp]
        internal void OnDoorKickedOpen(Component door, Vector3? kickedFrom)
        {
            if (!Plugin.Enabled.Value || door == null) return;
            var p = MainPlayer();
            if (p == null) return;
            var cam = p.CameraPosition;
            if (cam == null) return;

            Vector3 feet = ((Component)p).transform.position;
            if (kickedFrom.HasValue && (kickedFrom.Value - feet).sqrMagnitude > 2.25f) return; // someone else's kick

            Vector3 dir = cam.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            dir.Normalize();

            Vector3 toDoor = door.transform.position - feet;
            toDoor.y = 0f;
            if (toDoor.sqrMagnitude > 12f) return; // too far to be ours
            if (toDoor.sqrMagnitude > 0.0001f && Vector3.Dot(dir, toDoor.normalized) < 0f) return; // behind us

            if (Il2Cpp.Same(door, _lastSlamDoor) && Time.time - _lastSlamTime < 1.5f) return;
            _lastSlamDoor = door;
            _lastSlamTime = Time.time;

            _doorVictims.Clear();
            var item = PlayerMotion.Get(p.HandsController, "Item") as Item;
            DamageBridge.DoorSlam(p, item, door, cam.position, dir, Plugin.DoorBehindDamage.Value, Plugin.Penetration.Value, _doorVictims);
        }

        /// <summary>A charge has kicked a door open: carry on a little further. (The people behind it are hit by OnDoorKickedOpen.)</summary>
        [HideFromIl2Cpp]
        private void OnDoorKicked()
        {
            if (Plugin.DoorExtraLunge.Value > 0f)
            {
                _extraTotal = Plugin.DoorExtraLunge.Value;
                _extraStart = Time.time;
                _extraMoved = 0f;
            }
        }

        /// <summary>The extra lunge through an opened door, eased in over a quarter of a second.</summary>
        [HideFromIl2Cpp]
        private void StepExtraLunge(Player p)
        {
            float t = Mathf.Clamp01((Time.time - _extraStart) / ExtraTime);
            float eased = t * t * (3f - 2f * t);
            float delta = _extraTotal * eased - _extraMoved;
            if (delta > 0.0001f)
            {
                float step = _doorsAhead ? DoorBash.ClearDistance(p, _chargeDir, delta) : delta;
                if (step < delta)
                {
                    if (step > 0.0001f) PlayerMotion.Move(p, _chargeDir * step, Time.deltaTime);
                    _extraTotal = 0f; // a second door or a wall: the extra is over
                }
                else if (PlayerMotion.Move(p, _chargeDir * delta, Time.deltaTime)) _extraMoved += delta;
                else _extraTotal = 0f;
            }
            if (t >= 1f) _extraTotal = 0f;
        }

        /// <summary>One lot of wear per bash, however many things it connects with.</summary>
        [HideFromIl2Cpp]
        private void Wear(Item weapon)
        {
            if (_worn || _stabStyle || _grenadeStyle) return; // a stab wears the blade, a punch wears nothing
            _worn = true;
            WeaponWear.Apply(weapon);
        }

        [HideFromIl2Cpp]
        private void EndCharge()
        {
            _charging = false;
            _extraTotal = 0f;
            _meleeCharge = false;
            _swingPending = false;
        }

        /// <summary>Starts the lunge if the run-up was long enough. Returns true if a charge began.</summary>
        [HideFromIl2Cpp]
        private bool BeginCharge(Player player, float strikeTime, bool addDamage)
        {
            _charging = false;
            _doorsAhead = false;
            if (!Plugin.SprintCharge.Value || _sprintTime < Plugin.ChargeMinSprint.Value || Time.time < _chargeReadyAt) return false;

            float sprintT = Mathf.Clamp01(_sprintTime / Plugin.ChargeFullSprint.Value);
            float kg = PlayerMotion.TotalWeightKg(player);
            float weightT = kg < 0f ? 0.5f : Mathf.InverseLerp(10f, Plugin.ChargeHeavyKg.Value, kg);
            float momentum = sprintT * (0.4f + 0.6f * weightT);

            if (addDamage)
                _damage += Mathf.Lerp(Plugin.ChargeMinDamage.Value, Plugin.ChargeMaxDamage.Value, momentum);

            var cam = player.CameraPosition;
            var fwd = cam != null ? cam.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;

            _chargeDir = fwd.normalized;
            _chargeDistance = Mathf.Lerp(Plugin.ChargeMinDistance.Value, Plugin.ChargeMaxDistance.Value, sprintT);
            _chargeMoved = 0f;
            _chargeMomentum = momentum;
            _chargeFull = sprintT >= 0.999f;
            _doorDone = false;
            _contacted.Clear();
            _doorVictims.Clear();
            _extraTotal = 0f;
            _chargeItem = PlayerMotion.Get(player.HandsController, "Item") as Item;
            _chargeStart = Time.time;
            _chargeDuration = strikeTime;
            _charging = _chargeDistance > 0f;
            _doorsAhead = _charging && cam != null
                && DoorBash.AnyDoorAhead(cam.position, _chargeDir, _chargeDistance + Plugin.DoorExtraLunge.Value + 1.6f);
            _nextDoorProbe = 0f;

            if (_charging && Plugin.StopSprintOnCharge.Value) PlayerMotion.StopSprint(player);
            _sprintTime = 0f; // the next charge needs a fresh run-up
            if (_charging) _chargeRunning = true;
            return _charging;
        }

        // ------------------------------------------------------------------ reloading

        private static MethodInfo _inReload;
        private static PropertyInfo _currentOperation;
        private static bool _reloadSearched;

        /// <summary>
        /// True while the gun is mid-reload. Found by name so a change to the game does not break the build: the
        /// controller's own "in reload" check, its IsReloading flag, or a current operation named for a reload.
        /// Only asked when a bash is tried, never every frame.
        /// </summary>
        internal static bool IsReloading(Player.FirearmController fc)
        {
            if (fc == null) return false;
            try
            {
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                if (!_reloadSearched)
                {
                    _reloadSearched = true;
                    var t = fc.GetType();
                    _inReload = t.GetMethod("IsInReloadOperation", all, null, Type.EmptyTypes, null);
                    _currentOperation = t.GetProperty("CurrentOperation", all);
                }

                if (_inReload != null)
                {
                    object r = _inReload.Invoke(fc, null);
                    if (r is bool && (bool)r) return true;
                }

                object flag = PlayerMotion.Get(fc, "IsReloading");
                if (flag is bool && (bool)flag) return true;

                if (_currentOperation != null)
                {
                    object op = _currentOperation.GetValue(fc, null);
                    if (op != null && op.GetType().Name.IndexOf("Reload", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            catch { /* if it cannot be told, do not block the bash */ }
            return false;
        }

        // ------------------------------------------------------------------ grenades

        /// <summary>True when a grenade (not the quick throw) is in hand and the punch is switched on.</summary>
        internal static bool IsGrenade(Player player)
        {
            if (!Plugin.GrenadePunch.Value) return false;
            var hc = player != null ? player.HandsController : null;
            if (hc == null || hc is Player.FirearmController) return false;

            var type = hc.GetType();
            if (type.Name.IndexOf("Quick", StringComparison.OrdinalIgnoreCase) >= 0) return false; // the quick throw
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                if (t.Name.IndexOf("Grenade", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // ------------------------------------------------------------------ melee weapons

        /// <summary>True when a dedicated melee weapon (a knife, an axe...) is in hand.</summary>
        internal static bool IsMelee(Player player)
        {
            var hc = player != null ? player.HandsController : null;
            if (hc == null || hc is Player.FirearmController) return false;

            for (var t = hc.GetType(); t != null && t != typeof(object); t = t.BaseType)
                if (t.Name.IndexOf("Knife", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>
        /// The quick-melee key with a melee weapon in hand. The weapon always swings; after a long enough sprint the
        /// swing comes with a charge. Returns true if a charge started.
        /// </summary>
        [HideFromIl2Cpp]
        internal bool TryMeleeCharge(Player player)
        {
            if (!Plugin.Enabled.Value) return false;
            if (player == null || !player.HealthController.IsAlive || player.IsInventoryOpened) return false;
            if (_charging) return false;

            // One key press reaches us through several hooks, so ignore repeats within a moment.
            if (Time.time - _lastMeleeSwing < 0.3f) return false;
            _lastMeleeSwing = Time.time;

            if (Time.time >= _nextAllowed && TryDoorKick(player)) return false;

            _stabStyle = false;
            _grenadeStyle = false;
            _hadHold = false;
            _holding = false;
            _bargeStrike = false;
            _chargeBayonet = false;
            _chargePen = Plugin.Penetration.Value;
            bool charge = Plugin.MeleeCharge.Value && Time.time >= _nextAllowed && BeginCharge(player, MeleeChargeTime, false);
            bool swung = SwingMelee(player);
            if (!charge) return false;

            // The game refuses an attack while you are still sprinting, so keep trying as the sprint winds down.
            _swingPending = !swung;
            _meleeCharge = true;
            _player = player;
            _nextAllowed = Time.time + MeleeChargeTime + Plugin.Cooldown.Value;
            return true;
        }

        /// <summary>Makes the held melee weapon attack, the same way the attack button does.</summary>
        [HideFromIl2Cpp]
        private bool SwingMelee(Player player)
        {
            try
            {
                object hc = player.HandsController;
                if (hc == null) return false;

                if (_kickMethod == null || _kickType != hc.GetType())
                {
                    _kickType = hc.GetType();
                    _kickMethod = _kickType.GetMethod("MakeKnifeKick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                    if (_kickMethod == null)
                    {
                        return false;
                    }
                }

                var result = _kickMethod.Invoke(hc, null);
                return result is bool && (bool)result;
            }
            catch
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ the bash

        /// <summary>0 to 1: 1 is a tiny, ergonomic pistol, 0 is a heavy and awkward machine gun.</summary>
        internal static float Handiness(Weapon weapon)
        {
            float ergoScore = Mathf.InverseLerp(25f, 75f, weapon.ErgonomicsTotal);
            float lightScore = 1f - Mathf.InverseLerp(0.8f, 6f, weapon.TotalWeight);
            float w = Plugin.ErgoVsWeight.Value;
            return Mathf.Clamp01(w * ergoScore + (1f - w) * lightScore);
        }

        [HideFromIl2Cpp]
        internal bool TryBash(Player player)
        {
            if (_playing || Time.time < _nextAllowed) return false;
            if (player == null || !player.HealthController.IsAlive || player.IsInventoryOpened) return false;

            var hc = player.HandsController;
            var fc = hc as Player.FirearmController;
            var weapon = fc != null ? fc.Item : null;
            _grenadeStyle = weapon == null && IsGrenade(player);
            Item item = _grenadeStyle ? PlayerMotion.Get(hc, "Item") as Item : weapon;
            if (item == null) return false;

            // No bashing from a mounted turret, or while the gun is being reloaded.
            if (OnTurret(player)) return false;
            if (fc != null && Plugin.NoBashWhileReloading.Value && IsReloading(fc)) return false;

            if (TryDoorKick(player)) return false;

            var targets = ResolveTargets(player);
            if (targets == null) return false;

            if (_grenadeStyle)
            {
                // A punch with a grenade in the fist: quick, and a fixed damage.
                _damage = Plugin.GrenadePunchDamage.Value;
                _duration = Plugin.FastDuration.Value;
                _shoveStyle = false;
                _overhead = false;
            }
            else
            {
                float h = Handiness(weapon);
                _damage = Mathf.Lerp(Plugin.MinDamage.Value, Plugin.MaxDamage.Value, h);
                _duration = Mathf.Lerp(Plugin.SlowDuration.Value, Plugin.FastDuration.Value, h);
                _shoveStyle = IsMachineGun(weapon) || (h >= Plugin.ShoveThreshold.Value && !IsRifle(weapon));
                _overhead = Plugin.PistolOverhead.Value && targets.Length >= 3 && (IsPistol(weapon) || IsCompact(weapon));
            }
            _bashItem = item;
            _penetration = Plugin.Penetration.Value;
            _reach = Plugin.Reach.Value;

            // With FIX BAYONETS and a bayonet fixed, the bash is a barrel prod with the bayonet's own damage and penetration.
            _bayonetItem = BayonetCompat.Active ? BayonetCompat.Find(weapon) : null;
            _stabStyle = _bayonetItem != null;
            if (_stabStyle)
            {
                _damage = BayonetCompat.StabDamage(player, _bayonetItem, _damage) * Plugin.BayonetStabDamage.Value;
                _penetration = BayonetCompat.StabPenetration(_bayonetItem, _penetration);
                _reach += Plugin.BayonetReach.Value;
                _shoveStyle = true; // the barrel prod, with the bayonet leading
                _overhead = false;
            }

            // A long enough sprint turns the bash into a charge, which looks the same with every gun.
            _chargeStyle = Plugin.SprintCharge.Value && _sprintTime >= Plugin.ChargeMinSprint.Value;
            if (_chargeStyle) { _shoveStyle = false; _overhead = false; }
            _meleeCharge = false;
            BeginCharge(player, Impact * _duration, true);
            _hadHold = _chargeStyle && _charging;
            _holding = _hadHold;
            _bargeStrike = _hadHold; // with or without a bayonet, the whole charge is the hit

            // A bayonet charge hits harder: the strike (stab plus sprint bonus) here, the contact damage in StepCharge.
            _chargeBayonet = _stabStyle && _chargeStyle;
            _chargePen = _penetration;
            if (_chargeBayonet) _damage *= Plugin.BayonetChargeDamage.Value;
            if (_stabStyle) _chargeItem = _bayonetItem;

            _player = player;
            _controller = hc;
            _targets = targets;
            _basePos = new Vector3[targets.Length];
            _appliedPos = new Vector3[targets.Length];
            _baseRot = new Quaternion[targets.Length];
            _appliedRot = new Quaternion[targets.Length];
            _swingDone = false;
            _hitDone = false;
            _worn = false;
            if (_bargeStrike)
            {
                // No separate strike: the barge itself hits whoever it runs into (see StepCharge).
                _hitDone = true;
                _swingDone = true;
                Feedback.Swing(player);
            }
            _start = Time.time;
            _playing = true;
            _nextAllowed = Time.time + _duration + Plugin.Cooldown.Value;

            if (Plugin.StaminaCost.Value > 0f)
            {
                try { player.Physical.ConsumeAsMelee(Plugin.StaminaCost.Value); }
                catch { /* the stamina cost is a nicety, not worth failing the bash over */ }
            }
            return true;
        }

        /// <summary>Standing at a door, the melee key kicks it instead of swinging.</summary>
        [HideFromIl2Cpp]
        private bool TryDoorKick(Player player)
        {
            // Just off a sprint the key means charge, not kick.
            if (Plugin.SprintCharge.Value && _sprintTime >= Plugin.ChargeMinSprint.Value) return false;
            if (!DoorPrompt.TryKick(player)) return false;

            _nextAllowed = Time.time + 2.5f; // nothing else from us until the kick has played out
            return true;
        }

        /// <summary>True for pistols.</summary>
        private static MethodInfo _cellSize;
        private static bool _cellSizeSearched;

        /// <summary>
        /// True for a gun no longer than the "Pistol whip for small guns" setting, measured as it sits in the
        /// inventory right now (so a folded or removed stock counts) barrel included but without its muzzle attachments.
        /// </summary>
        internal static bool IsCompact(Weapon w)
        {
            int limit = Plugin.CompactLength.Value;
            if (limit <= 0 || w == null) return false;
            try
            {
                if (!_cellSizeSearched)
                {
                    _cellSizeSearched = true;
                    _cellSize = w.GetType().GetMethod("CalculateCellSize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                }
                if (_cellSize == null) return false;

                object size = _cellSize.Invoke(w, null);
                object x = PlayerMotion.Get(size, "X"), y = PlayerMotion.Get(size, "Y");
                if (!(x is int) || !(y is int)) return false;

                // The length is the gun's width, less anything on the muzzle. A gun can only be small if it is short.
                int length = Math.Max(1, (int)x - MuzzleExtension(w));
                return Math.Max(length, (int)y) <= limit;
            }
            catch
            {
                return false;
            }
        }

        private static readonly string[] MuzzleSlotWords =
            { "muzzle", "silencer", "suppress", "flash", "brake", "compens", "extension" };

        /// <summary>
        /// How many cells the muzzle attachments add to the gun's length. Anything in a slot whose id names
        /// a muzzle, suppressor, brake, flash hider, compensator or extension counts, so modded guns with
        /// their own slot names are caught too. Both the left and the right extra size of each item are taken, as a
        /// modded attachment may be set up to grow the gun either way. Like the game, items that force their size
        /// to add are summed and the rest take the largest.
        /// </summary>
        private static int MuzzleExtension(Weapon w)
        {
            int forced = 0, largest = 0;
            foreach (Slot slot in w.AllSlots)
            {
                string id = slot.ID;
                Item mod = slot.ContainedItem;
                if (id == null || mod == null || !MuzzleSlotWords.Any(word => id.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) continue;

                object template = PlayerMotion.Get(mod, "Template");
                object left = PlayerMotion.Get(template, "ExtraSizeLeft"), right = PlayerMotion.Get(template, "ExtraSizeRight");
                int extra = (left is int ? (int)left : 0) + (right is int ? (int)right : 0);

                object add = PlayerMotion.Get(template, "ExtraSizeForceAdd");
                if (add is bool && (bool)add) forced += extra;
                else largest = Math.Max(largest, extra);
            }
            return forced + largest;
        }

        internal static bool IsPistol(Weapon w) => string.Equals(WeaponClass(w), "pistol", StringComparison.OrdinalIgnoreCase);

        /// <summary>True for rifles that always get the buttstroke, however handy they are.</summary>
        private static bool IsRifle(Weapon w)
        {
            var c = WeaponClass(w);
            return string.Equals(c, "assaultRifle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(c, "assaultCarbine", StringComparison.OrdinalIgnoreCase)
                || string.Equals(c, "marksmanRifle", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsMachineGun(Weapon w) => string.Equals(WeaponClass(w), "machineGun", StringComparison.OrdinalIgnoreCase);

        private static string WeaponClass(Weapon w)
        {
            return PlayerMotion.Get(w, "WeapClass") as string
                   ?? PlayerMotion.Get(w.Template, "weapClass") as string;
        }

        /// <summary>
        /// The weapon root, plus both collarbones when arms should follow. The arms are solved before our late
        /// update runs, so moving just the gun would leave them behind; the collarbones carry the whole arm.
        /// </summary>
        private static Transform[] ResolveTargets(Player player)
        {
            Transform root = null, ribcage = null;
            var pwa = player.ProceduralWeaponAnimation;
            if (pwa != null && pwa.HandsContainer != null)
            {
                root = pwa.HandsContainer.WeaponRootAnim;
                ribcage = pwa.HandsContainer.transform;
            }
            if (root == null)
            {
                var hc = player.HandsController;
                root = hc != null ? hc.WeaponRoot : null;
            }
            if (root == null) return null;

            var list = new List<Transform> { root };
            if (ribcage != null)
            {
                foreach (var name in new[] { "Base HumanLCollarbone", "Base HumanRCollarbone" })
                {
                    var t = ribcage.Find(name);
                    if (t != null) list.Add(t);
                }
            }
            return list.ToArray();
        }

        private int _posedFrame = -1;

        // ------------------------------------------------------------------ the skid after a charge

        private const float SlideTime = 0.45f;
        private bool _chargeRunning;
        private float _slideStart = -10f, _slideDistance, _slideMoved, _chargeReadyAt;
        private Vector3 _slideDir;
        private Player _slider;

        [HideFromIl2Cpp]
        internal bool IsSliding(Player player) => Time.time - _slideStart < SlideTime && Il2Cpp.Same(player, _slider);

        /// <summary>Once a charge is over: stop the sprint, skid on a little, and hold off the next charge.</summary>
        [HideFromIl2Cpp]
        private void StepSlide(Player p)
        {
            if (_chargeRunning && !_charging && _extraTotal <= 0f)
            {
                _chargeRunning = false;
                _slider = p;
                _slideDir = _chargeDir;
                _slideStart = Time.time;
                _slideDistance = Plugin.ChargeSlide.Value * Mathf.Lerp(0.5f, 1f, _chargeMomentum);
                _slideMoved = 0f;
                _chargeReadyAt = Time.time + Plugin.ChargeCooldown.Value;
            }

            if (!IsSliding(p)) return;
            PlayerMotion.StopSprint(p);

            float left = 1f - Mathf.Clamp01((Time.time - _slideStart) / SlideTime);
            float delta = _slideDistance * (1f - left * left) - _slideMoved;
            if (delta <= 0.0001f) return;

            float step = DoorBash.ClearDistance(p, _slideDir, delta); // never through a closed door
            if (step > 0.0001f) PlayerMotion.Move(p, _slideDir * step, Time.deltaTime);
            _slideMoved += delta;
        }

        [HideFromIl2Cpp]
        private void BeforeRender()
        {
            try
            {
                if (Time.frameCount != _posedFrame)
                {
                    _posedFrame = Time.frameCount;
                    bool touched = _playing || _applied || _beamsTaken;
                    ApplyBash();
                    if (touched) TakeOverLasers();
                }
                DriveLasers();
            }
            catch (Exception e) { Il2Cpp.WarnOnce("Animation failed", e); }
        }

        [HideFromIl2Cpp]
        private void ApplyBash()
        {
            // Take back last frame's offset, but only where the game has not rewritten the transform since.
            if (_applied && _targets != null)
            {
                for (int i = 0; i < _targets.Length; i++)
                {
                    var t = _targets[i];
                    if (t == null) continue;
                    if ((t.position - _appliedPos[i]).sqrMagnitude < 1e-8f && Quaternion.Angle(t.rotation, _appliedRot[i]) < 0.01f)
                    {
                        t.position = _basePos[i];
                        t.rotation = _baseRot[i];
                    }
                }
            }
            _applied = false;

            if (!_playing) return;

            // The weapon was swapped, or we died, or the raid ended.
            if (_player == null || !Il2Cpp.Same(_player.HandsController, _controller) || _targets == null || _targets[0] == null || OnTurret(_player))
            {
                _playing = false;
                _holding = false;
                return;
            }

            // The charge is over (the lunge and any extra through a door): the side-on hold gives way to the shove.
            if (_holding && !_charging && _extraTotal <= 0f)
            {
                _holding = false;
                _shoveStart = Time.time;
                _nextAllowed = Time.time + (_bargeStrike ? BargeRecover : _duration) + Plugin.Cooldown.Value;
            }

            Pose pose;
            if (_holding)
            {
                pose = Pose.Lerp(default(Pose), _stabStyle ? BayonetHold : _grenadeStyle ? PunchHold : SideHit, Smooth((Time.time - _start) / HoldTurnIn));
                // A bayonet charge is thrust further forward as the lunge goes on.
                if (_stabStyle) pose.Pos.z += BayonetThrust * Mathf.Clamp01((Time.time - _chargeStart) / Mathf.Max(_chargeDuration, 0.01f));
                _holdPose = pose;
            }
            else if (_bargeStrike)
            {
                // The barge is over: the gun just comes back. There is no strike to swing.
                float r = (Time.time - _shoveStart) / BargeRecover;
                if (r >= 1f) { _playing = false; return; }
                pose = Pose.Lerp(_holdPose, default(Pose), Smooth(r));
            }
            else
            {
                float p = (Time.time - (_hadHold ? _shoveStart : _start)) / _duration;

                if (!_swingDone && p >= WindupEnd * 0.8f) { _swingDone = true; Feedback.Swing(_player); }

                if (!_hitDone && p >= Impact)
                {
                    _hitDone = true;
                    var weapon = _bashItem;
                    if (weapon != null && DamageBridge.TryHit(_player, _stabStyle ? _bayonetItem : weapon, _damage, _reach, _penetration)) Wear(weapon);
                }

                if (p >= 1f) { _playing = false; return; }
                pose = Evaluate(p);
            }

            var cam = _player.CameraPosition;
            if (cam == null) return;

            float s = Plugin.AnimScale.Value;

            Vector3 shift = (cam.right * pose.Pos.x + cam.up * pose.Pos.y + cam.forward * pose.Pos.z) * s;
            Quaternion rot =
                Quaternion.AngleAxis(pose.Euler.y * s, cam.up) *
                Quaternion.AngleAxis(pose.Euler.x * s, cam.right) *
                Quaternion.AngleAxis(pose.Euler.z * s, cam.forward);

            // Gun and arms move as one rigid piece. Most styles turn about the weapon root. The overhead swing
            // turns about the shoulder, and the left collarbone just drops away so the off hand leaves the pistol.
            Vector3 pivot = _overhead ? _targets[2].position : _targets[0].position;
            // Turning about a point up the barrel swings the stock further forward.
            if (!_stabStyle && !_grenadeStyle && !_chargeStyle && !_overhead && !_shoveStyle) pivot += cam.forward * Plugin.ButtPivot.Value;
            // A barge turns about a point up the barrel, which swings the stock out to the right.
            else if (_chargeStyle && !_stabStyle && !_grenadeStyle) pivot += cam.forward * Plugin.ChargePivot.Value;
            Vector3 drop = (cam.right * pose.Off.x + cam.up * pose.Off.y + cam.forward * pose.Off.z) * s;

            for (int i = 0; i < _targets.Length; i++)
            {
                var t = _targets[i];
                if (t == null) continue;

                _basePos[i] = t.position;
                _baseRot[i] = t.rotation;

                if (_overhead && i == 1)
                {
                    t.position = _basePos[i] + drop;
                }
                else
                {
                    t.position = pivot + rot * (_basePos[i] - pivot) + shift;
                    t.rotation = rot * _baseRot[i];
                }
                _appliedPos[i] = t.position;
                _appliedRot[i] = t.rotation;
            }
            _applied = true;
        }

        [HideFromIl2Cpp]
        private Pose Evaluate(float p)
        {
            Pose wind = _grenadeStyle ? PunchWind : _stabStyle ? ShoveWind : _chargeStyle ? SideWind : _overhead ? OverWind : _shoveStyle ? ShoveWind : ButtWind;
            Pose hit = _grenadeStyle ? PunchHit : _stabStyle ? ShoveHit : _chargeStyle ? SideHit : _overhead ? OverHit : _shoveStyle ? ShoveHit : ButtHit;
            Pose rest = default;

            // (Only a bayonet bash that never started a charge gets here with a held pose.)
            if (p < WindupEnd)
                return Pose.Lerp(_hadHold ? _holdPose : rest, wind, Smooth(p / WindupEnd));

            if (p < Impact)
            {
                float k = (p - WindupEnd) / (Impact - WindupEnd);
                return Pose.Lerp(wind, hit, k * k); // accelerates into the hit
            }

            return Pose.Lerp(hit, rest, Smooth((p - Impact) / (1f - Impact)));
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        // ------------------------------------------------------------------ bots and delayed actions

        /// <summary>Lets a jammed bot clear its jam after a short while; its own AI never notices a jam set from outside.</summary>
        [HideFromIl2Cpp]
        internal void ScheduleUnjam(Player victim, Item weapon, float delay)
        {
            _unjams.Add((Time.time + delay, victim, weapon));
        }

        [HideFromIl2Cpp]
        private void StepUnjams()
        {
            for (int i = _unjams.Count - 1; i >= 0; i--)
            {
                var (due, victim, weapon) = _unjams[i];
                if (Time.time < due) continue;
                _unjams.RemoveAt(i);

                // Clear it even if the bot died meanwhile, otherwise the looted gun stays broken.
                bool alive = victim != null && victim.HealthController != null && victim.HealthController.IsAlive;
                WeaponJam.ClearJam(weapon, alive ? victim : null);
            }
        }

        // ------------------------------------------------------------------ lasers

        // Weapon lasers draw their beam before our late update has moved the gun, so the beam would stay where the
        // gun used to be. While a bash plays we switch the game's own beam updates off and drive them ourselves
        // just before rendering, once the gun has reached its final pose. They are handed back afterwards.

        private static void ResolveLaserTypes()
        {
            if (_laserResolved) return;
            _laserResolved = true;

            _beamType = GameTypes.Find("LaserBeam");
            _comboType = GameTypes.Find("TacticalComboVisualController");
            if (_beamType != null) _beamIl2Cpp = Il2CppType.From(_beamType);

            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            for (var c = _beamType; c != null && _beamUpdate == null && c != typeof(object); c = c.BaseType)
                _beamUpdate = c.GetMethod("LateUpdate", f, null, Type.EmptyTypes, null);
            for (var c = _comboType; c != null && _comboUpdateBeams == null && c != typeof(object); c = c.BaseType)
                _comboUpdateBeams = c.GetMethods(f).FirstOrDefault(m => m.Name == "UpdateBeams");
        }

        [HideFromIl2Cpp]
        private void TakeOverLasers()
        {
            try
            {
                if (_player == null) return;
                ResolveLaserTypes();

                if (_playing && !_beamsTaken)
                {
                    _beamsTaken = true;

                    // Every beam mounted on the gun, laser grips included.
                    if (_beamType != null && _targets != null && _targets[0] != null)
                    {
                        foreach (var c in _targets[0].GetComponentsInChildren(_beamIl2Cpp, true))
                        {
                            var beam = c.TryCast<Behaviour>();
                            if (beam == null || !beam.gameObject.activeInHierarchy) continue;

                            if (_comboType != null)
                            {
                                var combo = beam.GetComponentInParent(Il2CppType.From(_comboType));
                                if (combo != null && !_drivenCombos.Exists(x => Il2Cpp.Same(x, combo))) _drivenCombos.Add(combo);
                            }
                            if (beam.enabled)
                            {
                                beam.enabled = false;
                                _drivenBeams.Add(beam);
                            }
                        }
                    }
                }

                if (!_playing) ReleaseBeams();
            }
            catch
            {
                ReleaseBeams();
            }
        }

        /// <summary>Runs just before rendering, after every late update, so the gun is already in its final pose.</summary>
        [HideFromIl2Cpp]
        private void DriveLasers()
        {
            if (_drivenBeams.Count == 0) return;
            try
            {
                if (_comboUpdateBeams != null && _comboUpdateBeams.GetParameters().Length == 0)
                    foreach (var combo in _drivenCombos)
                        if (combo != null && combo.gameObject.activeInHierarchy) _comboUpdateBeams.Invoke(As(combo, _comboType), null);

                if (_beamUpdate != null)
                    foreach (var beam in _drivenBeams)
                        if (beam != null && beam.gameObject.activeInHierarchy) _beamUpdate.Invoke(As(beam, _beamType), null);
            }
            catch { }
        }

        /// <summary>A wrapper of the exact class, which reflection needs to call that class's methods.</summary>
        private static object As(Component c, Type type)
        {
            return type.IsInstanceOfType(c) ? c : Activator.CreateInstance(type, c.Pointer);
        }

        [HideFromIl2Cpp]
        private void ReleaseBeams()
        {
            foreach (var beam in _drivenBeams)
                if (beam != null) beam.enabled = true;
            _drivenBeams.Clear();
            _drivenCombos.Clear();
            _beamsTaken = false;
        }

    }
}
