using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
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
    [DefaultExecutionOrder(10000)]
    internal class BashController : MonoBehaviour
    {
        internal static BashController Instance;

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

        // Buttstroke: the gun is pulled back and turned out, then swung across and driven forward.
        private static readonly Pose ButtWind = new Pose { Pos = new Vector3(0.06f, -0.04f, -0.12f), Euler = new Vector3(-4f, 28f, 10f) };
        private static readonly Pose ButtHit = new Pose { Pos = new Vector3(-0.02f, 0f, 0.18f), Euler = new Vector3(2f, -22f, -6f) };

        // Pistol: a one-handed overhead swing. The gun arm pivots at the shoulder, raised and then chopped down,
        // while the off-hand arm drops away.
        private static readonly Pose OverWind = new Pose { Pos = new Vector3(0f, 0f, -0.02f), Euler = new Vector3(-62f, 6f, 8f), Off = new Vector3(-0.02f, -0.30f, -0.06f) };
        private static readonly Pose OverHit = new Pose { Pos = new Vector3(0f, 0f, 0.06f), Euler = new Vector3(12f, -4f, -6f), Off = new Vector3(-0.02f, -0.28f, -0.04f) };

        // Bash state
        private bool _playing, _hitDone, _overhead, _shoveStyle, _gruntDone, _swingDone;
        private float _start, _duration, _nextAllowed, _damage;
        private Player _player;
        private object _controller;

        // Sprint charge state
        private float _sprintTime, _lastSprintSeen;
        private bool _charging, _chargeFull, _meleeCharge, _doorDone;
        private float _chargeStart, _chargeDuration, _chargeDistance, _chargeMoved, _chargeMomentum;
        private Vector3 _chargeDir;
        private Item _chargeItem;
        private readonly HashSet<int> _contacted = new HashSet<int>();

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
        private static bool _warnedCollar;

        // Laser handling
        private static bool _laserResolved, _laserWarned;
        private static Type _beamType, _comboType;
        private static MethodInfo _beamUpdate, _comboUpdateBeams;
        private bool _beamsTaken;
        private readonly List<Behaviour> _drivenBeams = new List<Behaviour>();
        private readonly List<Component> _drivenCombos = new List<Component>();

        private void Awake() { Instance = this; }

        private void OnEnable() { Application.onBeforeRender += DriveLasers; }

        private void OnDisable()
        {
            Application.onBeforeRender -= DriveLasers;
            ReleaseBeams();
        }

        internal static Player MainPlayer()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            return gw != null ? gw.MainPlayer : null;
        }

        private void Update()
        {
            if (!Plugin.Enabled.Value) return;

            var p = MainPlayer();
            if (p == null) return;

            TrackSprint(p);
            StepCharge(p);
            WeaponJam.ClearIfHeld(p);

            if (Plugin.BashKeyDown())
            {
                if (IsMelee(p)) TryMeleeCharge(p);
                else TryBash(p);
            }
        }

        /// <summary>Tracks how long the player has been sprinting without a break. Short gaps are forgiven.</summary>
        private void TrackSprint(Player p)
        {
            if (!Plugin.SprintCharge.Value) { _sprintTime = 0f; return; }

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
        private void StepCharge(Player p)
        {
            if (!_charging) return;
            if (_chargeDuration <= 0f || (!_playing && !_meleeCharge) || (_meleeCharge && !IsMelee(p)))
            {
                EndCharge();
                return;
            }

            if (_meleeCharge && _swingPending && SwingMelee(p)) _swingPending = false;

            var cam = p.CameraPosition;

            if (cam != null && Plugin.ChargeContactDamage.Value > 0f)
            {
                Player victim;
                if (DamageBridge.ChargeContact(p, _chargeItem, cam.position, _chargeDir, ContactReach,
                        Plugin.ChargeContactDamage.Value, _contacted, out victim)
                    && _chargeFull && Plugin.ChargeJamsWeapon.Value)
                {
                    WeaponJam.Panic(victim);
                }
            }

            if (cam != null && !_doorDone && Plugin.ChargeOpensDoors.Value)
                _doorDone = DoorBash.TryOpen(p, cam.position, _chargeDir, _chargeMomentum);

            float t = Mathf.Clamp01((Time.time - _chargeStart) / _chargeDuration);
            float eased = t * t * (3f - 2f * t);
            float delta = _chargeDistance * eased - _chargeMoved;
            if (delta > 0.0001f)
            {
                if (PlayerMotion.Move(p, _chargeDir * delta, Time.deltaTime)) _chargeMoved += delta;
                else _charging = false; // nothing to move the player with; the bonus damage still applies
            }

            if (t >= 1f) EndCharge();
        }

        private void EndCharge()
        {
            _charging = false;
            _meleeCharge = false;
            _swingPending = false;
        }

        /// <summary>Starts the lunge if the run-up was long enough. Returns true if a charge began.</summary>
        private bool BeginCharge(Player player, float strikeTime, bool addDamage)
        {
            _charging = false;
            if (!Plugin.SprintCharge.Value || _sprintTime < Plugin.ChargeMinSprint.Value) return false;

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
            _chargeItem = PlayerMotion.Get(player.HandsController, "Item") as Item;
            _chargeStart = Time.time;
            _chargeDuration = strikeTime;
            _charging = _chargeDistance > 0f;

            if (_charging && Plugin.StopSprintOnCharge.Value) PlayerMotion.StopSprint(player);
            _sprintTime = 0f; // the next charge needs a fresh run-up
            return _charging;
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
        internal bool TryMeleeCharge(Player player)
        {
            if (!Plugin.Enabled.Value) return false;
            if (player == null || !player.HealthController.IsAlive || player.IsInventoryOpened) return false;
            if (_charging) return false;

            // One key press reaches us through several hooks, so ignore repeats within a moment.
            if (Time.time - _lastMeleeSwing < 0.3f) return false;
            _lastMeleeSwing = Time.time;

            bool charge = Plugin.MeleeCharge.Value && Time.time >= _nextAllowed && BeginCharge(player, MeleeChargeTime, false);
            bool swung = SwingMelee(player);
            if (!charge) return false;

            // The game refuses an attack while you are still sprinting, so keep trying as the sprint winds down.
            _swingPending = !swung;
            _meleeCharge = true;
            _player = player;
            _nextAllowed = Time.time + MeleeChargeTime + Plugin.Cooldown.Value;
            Feedback.Grunt(player);
            return true;
        }

        /// <summary>Makes the held melee weapon attack, the same way the attack button does.</summary>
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
                        Plugin.Log.LogWarning("Could not find the melee attack method on " + _kickType.Name + ", so melee weapons will not be swung by the mod.");
                        return false;
                    }
                }

                var result = _kickMethod.Invoke(hc, null);
                return result is bool && (bool)result;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Swinging the melee weapon failed: " + (e.InnerException ?? e).Message);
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

        internal bool TryBash(Player player)
        {
            if (_playing || Time.time < _nextAllowed) return false;
            if (player == null || !player.HealthController.IsAlive || player.IsInventoryOpened) return false;

            var fc = player.HandsController as Player.FirearmController;
            var weapon = fc != null ? fc.Item : null;
            if (weapon == null) return false;

            var targets = ResolveTargets(player);
            if (targets == null) return false;

            float h = Handiness(weapon);
            _damage = Mathf.Lerp(Plugin.MinDamage.Value, Plugin.MaxDamage.Value, h);
            _duration = Mathf.Lerp(Plugin.SlowDuration.Value, Plugin.FastDuration.Value, h);
            _shoveStyle = h >= Plugin.ShoveThreshold.Value;
            _overhead = Plugin.PistolOverhead.Value && targets.Length >= 3 && IsPistol(weapon);

            // A long enough sprint turns the bash into a charge.
            _meleeCharge = false;
            BeginCharge(player, Impact * _duration, true);

            _player = player;
            _controller = fc;
            _targets = targets;
            _basePos = new Vector3[targets.Length];
            _appliedPos = new Vector3[targets.Length];
            _baseRot = new Quaternion[targets.Length];
            _appliedRot = new Quaternion[targets.Length];
            _gruntDone = false;
            _swingDone = false;
            _hitDone = false;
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

        /// <summary>True for pistols.</summary>
        internal static bool IsPistol(Weapon w)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            try
            {
                var p = w.GetType().GetProperty("WeapClass", f);
                var v = p != null ? p.GetValue(w, null) as string : null;
                if (v != null) return v.Equals("pistol", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            try
            {
                object template = w.Template;
                var fld = template.GetType().GetField("weapClass", f);
                var v = fld != null ? fld.GetValue(template) as string : null;
                if (v != null) return v.Equals("pistol", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            return false;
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
            if (Plugin.MoveArms.Value && ribcage != null)
            {
                foreach (var name in new[] { "Base HumanLCollarbone", "Base HumanRCollarbone" })
                {
                    var t = ribcage.Find(name);
                    if (t != null) list.Add(t);
                }
                if (list.Count < 3 && !_warnedCollar)
                {
                    _warnedCollar = true;
                    Plugin.Log.LogWarning("Could not find the collarbone bones, so only the gun will move during a bash.");
                }
            }
            return list.ToArray();
        }

        private void LateUpdate()
        {
            bool touched = _playing || _applied || _beamsTaken;
            ApplyBash();
            if (touched) TakeOverLasers();
        }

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
            if (_player == null || !ReferenceEquals(_player.HandsController, _controller) || _targets == null || _targets[0] == null)
            {
                _playing = false;
                return;
            }

            float p = (Time.time - _start) / _duration;

            if (!_gruntDone && p >= 0.03f) { _gruntDone = true; Feedback.Grunt(_player); }
            if (!_swingDone && p >= WindupEnd * 0.8f) { _swingDone = true; Feedback.Swing(_player); }

            if (!_hitDone && p >= Impact)
            {
                _hitDone = true;
                var weapon = (_player.HandsController as Player.FirearmController)?.Item;
                if (weapon != null) DamageBridge.TryHit(_player, weapon, _damage, Plugin.Reach.Value);
            }

            if (p >= 1f) { _playing = false; return; }

            var cam = _player.CameraPosition;
            if (cam == null) return;

            Pose pose = Evaluate(p);
            float s = Plugin.AnimScale.Value;

            Vector3 shift = (cam.right * pose.Pos.x + cam.up * pose.Pos.y + cam.forward * pose.Pos.z) * s;
            Quaternion rot =
                Quaternion.AngleAxis(pose.Euler.y * s, cam.up) *
                Quaternion.AngleAxis(pose.Euler.x * s, cam.right) *
                Quaternion.AngleAxis(pose.Euler.z * s, cam.forward);

            // Gun and arms move as one rigid piece. Most styles turn about the weapon root. The overhead swing
            // turns about the shoulder, and the left collarbone just drops away so the off hand leaves the pistol.
            Vector3 pivot = _overhead ? _targets[2].position : _targets[0].position;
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

        private Pose Evaluate(float p)
        {
            Pose wind = _overhead ? OverWind : _shoveStyle ? ShoveWind : ButtWind;
            Pose hit = _overhead ? OverHit : _shoveStyle ? ShoveHit : ButtHit;
            Pose rest = default;

            if (p < WindupEnd)
                return Pose.Lerp(rest, wind, Smooth(p / WindupEnd));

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
        internal void ScheduleUnjam(Player victim, Item weapon, float delay)
        {
            StartCoroutine(UnjamAfter(victim, weapon, delay));
        }

        private IEnumerator UnjamAfter(Player victim, Item weapon, float delay)
        {
            yield return new WaitForSeconds(delay);

            // Clear it even if the bot died meanwhile, otherwise the looted gun stays broken.
            bool alive = victim != null && victim.HealthController != null && victim.HealthController.IsAlive;
            WeaponJam.ClearJam(weapon, alive ? victim : null);
        }

        // ------------------------------------------------------------------ lasers

        // Weapon lasers draw their beam before our late update has moved the gun, so the beam would stay where the
        // gun used to be. While a bash plays we switch the game's own beam updates off and drive them ourselves
        // just before rendering, once the gun has reached its final pose. They are handed back afterwards.

        private static void ResolveLaserTypes()
        {
            if (_laserResolved) return;
            _laserResolved = true;

            var all = typeof(Player).Assembly.GetTypes();
            _beamType = all.FirstOrDefault(t => t.Name == "LaserBeam");
            _comboType = all.FirstOrDefault(t => t.Name == "TacticalComboVisualController");

            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            for (var c = _beamType; c != null && _beamUpdate == null && c != typeof(object); c = c.BaseType)
                _beamUpdate = c.GetMethod("LateUpdate", f, null, Type.EmptyTypes, null);
            for (var c = _comboType; c != null && _comboUpdateBeams == null && c != typeof(object); c = c.BaseType)
                _comboUpdateBeams = c.GetMethods(f).FirstOrDefault(m => m.Name == "UpdateBeams");
        }

        private void TakeOverLasers()
        {
            try
            {
                if (_player == null) return;
                ResolveLaserTypes();

                if (_playing && !_beamsTaken)
                {
                    _beamsTaken = true;

                    // The game marks our own beams with _isYourPlayer, so we can find them wherever the model sits.
                    if (_beamType != null)
                    {
                        foreach (var o in UnityEngine.Object.FindObjectsOfType(_beamType))
                        {
                            var beam = o as Behaviour;
                            if (beam == null) continue;

                            var mine = PlayerMotion.Get(beam, "_isYourPlayer");
                            if (!(mine is bool) || !(bool)mine) continue;

                            if (_comboType != null)
                            {
                                var combo = beam.GetComponentInParent(_comboType);
                                if (combo != null && !_drivenCombos.Contains(combo)) _drivenCombos.Add(combo);
                            }
                            if (beam.enabled && beam.gameObject.activeInHierarchy && !_drivenBeams.Contains(beam))
                            {
                                beam.enabled = false;
                                _drivenBeams.Add(beam);
                            }
                        }
                    }
                }

                if (!_playing) ReleaseBeams();
            }
            catch (Exception e)
            {
                WarnLaser(e);
                ReleaseBeams();
            }
        }

        /// <summary>Runs just before rendering, after every late update, so the gun is already in its final pose.</summary>
        private void DriveLasers()
        {
            if (_drivenBeams.Count == 0) return;
            try
            {
                if (_comboUpdateBeams != null && _comboUpdateBeams.GetParameters().Length == 0)
                    foreach (var combo in _drivenCombos)
                        if (combo != null && combo.gameObject.activeInHierarchy) _comboUpdateBeams.Invoke(combo, null);

                if (_beamUpdate != null)
                    foreach (var beam in _drivenBeams)
                        if (beam != null && beam.gameObject.activeInHierarchy) _beamUpdate.Invoke(beam, null);
            }
            catch (Exception e)
            {
                WarnLaser(e);
            }
        }

        private void ReleaseBeams()
        {
            foreach (var beam in _drivenBeams)
                if (beam != null) beam.enabled = true;
            _drivenBeams.Clear();
            _drivenCombos.Clear();
            _beamsTaken = false;
        }

        private static void WarnLaser(Exception e)
        {
            if (_laserWarned) return;
            _laserWarned = true;
            Plugin.Log.LogWarning("Could not keep the weapon laser in step with the bash: " + (e.InnerException ?? e).Message);
        }
    }
}
