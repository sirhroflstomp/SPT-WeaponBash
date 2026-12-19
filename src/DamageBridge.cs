using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Works out what a bash or charge hits and deals melee damage to it. The game's damage and shot-id types are
    /// obfuscated and change between builds, so they are found and filled in by reflection. Anything missing is
    /// logged once rather than breaking the mod.
    /// </summary>
    internal static class DamageBridge
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly RaycastHit[] _hits = new RaycastHit[96];
        private static readonly Collider[] _overlap = new Collider[48];
        private static readonly RaycastHit[] _wallHits = new RaycastHit[32];

        private static readonly Dictionary<Type, MethodInfo> _applyCache = new Dictionary<Type, MethodInfo>();
        private static Player _bridgeOwner;
        private static object _bridge;

        internal static bool TryHit(Player player, Item weapon, float damage, float reach, float penetration)
        {
            var cam = player.CameraPosition;
            if (cam == null) return false;

            const float radius = 0.18f;
            Vector3 dir = cam.forward;
            Vector3 origin = cam.position;

            // Start the sphere a little behind the camera so close targets don't begin inside it.
            int count = Probe.Sphere(_hits, origin - dir * radius, radius, dir, reach + radius, Probe.KnifeMask);

            for (int i = 0; i < count; i++)
            {
                var h = _hits[i];
                var col = h.collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(((Component)player).transform)) continue; // that's us

                // Characters, glass, walls and props all carry a ballistic collider (BodyPartCollider is one too).
                // Glass and props can have it on a parent, so look up the tree. Anything without one, such as
                // trigger volumes and invisible blockers, is something bullets ignore as well.
                var bc = col.GetComponent<BallisticCollider>() ?? col.GetComponentInParent<BallisticCollider>();
                if (bc == null) continue;

                Vector3 point = h.distance <= 0f ? col.ClosestPoint(origin) : h.point;
                var bpc = bc as BodyPartCollider;

                if (bpc != null)
                {
                    bool ok = Apply(player, weapon, bc, col, point, h.normal, dir, origin, damage, "Melee", penetration);
                    if (ok) Feedback.BodyHit(bc, point, dir);
                    return ok;
                }

                // Something in the environment: let glass, doors and the like react, then show the impact.
                if (Plugin.ObjectReaction.Value)
                    Apply(player, weapon, bc, col, point, h.normal, dir, origin, Plugin.ObjectDamage.Value, Plugin.ObjectDamageType.Value, Plugin.Penetration.Value);
                Feedback.EnvironmentHit(bc, point, h.normal);
                if (DoorBash.IsDoor(col)) AimPunch.Start(player);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Charge contact: finds a living character just ahead and deals flat melee damage, once per character.
        /// Walls and props in the way block it. Doors are dealt with in DoorBash.
        /// </summary>
        internal static bool ChargeContact(Player player, Item weapon, Vector3 origin, Vector3 dir, float reach, float damage,
            float penetration, HashSet<int> done, out Player victim)
        {
            victim = null;
            const float radius = 0.3f;
            int count = Probe.Sphere(_hits, origin - dir * radius, radius, dir, reach + radius, Probe.KnifeMask);

            for (int i = 0; i < count; i++)
            {
                var h = _hits[i];
                var col = h.collider;
                if (col == null || col.transform.IsChildOf(((Component)player).transform)) continue;

                var bpc = col.GetComponent<BodyPartCollider>() ?? col.GetComponentInParent<BodyPartCollider>();
                if (bpc == null)
                {
                    if (col.GetComponentInParent<BallisticCollider>() != null) break; // solid cover in the way
                    continue;
                }

                var v = col.GetComponentInParent<Player>();
                if (v == null || ReferenceEquals(v, player)) continue;
                if (v.HealthController == null || !v.HealthController.IsAlive) continue;
                if (!done.Add(v.GetInstanceID())) continue; // already rammed this one

                Vector3 point = h.distance <= 0f ? col.ClosestPoint(origin) : h.point;
                bool ok = Apply(player, weapon, bpc, col, point, h.normal, dir, origin, damage, "Melee", penetration);
                if (ok) Feedback.BodyHit(bpc, point, dir);
                victim = v;
                return ok;
            }
            return false;
        }

        private static int _wallMask = -2;

        /// <summary>
        /// A door has just been breached. Anyone standing close behind it takes <paramref name="damage"/> once and is
        /// concussed. Only people directly behind the doorway count, and a wall behind the door itself shields them.
        /// </summary>
        internal static void DoorSlam(Player player, Item weapon, Component door, Vector3 origin, Vector3 dir,
            float damage, float penetration, HashSet<int> done)
        {
            const float ahead = 1.7f, radius = 1.4f, widest = 1.0f, nearest = 0.3f;
            if (_wallMask == -2) _wallMask = LayerMask.GetMask("HighPolyCollider");
            if (damage <= 0f && Plugin.DoorConcussion.Value <= 0f) return;

            Vector3 right = Vector3.Cross(Vector3.up, dir);
            // Roughly how far along the line the door is, so that nothing up to it counts as a wall.
            float doorAlong = door != null ? Mathf.Clamp(Vector3.Dot(door.transform.position - origin, dir), 0.3f, 2.2f) : 1.2f;

            Vector3 centre = origin + dir * ahead + Vector3.down * 0.5f;
            int found = Physics.OverlapSphereNonAlloc(centre, radius, _overlap, Probe.KnifeMask, QueryTriggerInteraction.Ignore);
            for (int c = 0; c < found; c++)
            {
                var col = _overlap[c];
                if (col == null || col.transform.IsChildOf(((Component)player).transform)) continue;

                var bpc = col.GetComponent<BodyPartCollider>() ?? col.GetComponentInParent<BodyPartCollider>();
                if (bpc == null) continue;
                var v = col.GetComponentInParent<Player>();
                if (v == null || ReferenceEquals(v, player)) continue;
                if (v.HealthController == null || !v.HealthController.IsAlive) continue;
                if (done.Contains(v.GetInstanceID())) continue;

                Vector3 point = col.ClosestPoint(centre);
                Vector3 rel = point - origin;
                if (Vector3.Dot(rel, dir) < nearest || Mathf.Abs(Vector3.Dot(rel, right)) > widest) continue;
                if (WallBetween(origin, point, door, doorAlong + 0.35f)) continue;

                if (!done.Add(v.GetInstanceID())) continue;
                bool hit = true;
                if (damage > 0f)
                {
                    hit = Apply(player, weapon, bpc, col, point, -dir, dir, origin, damage, "Melee", penetration);
                    if (hit) Feedback.BodyHit(bpc, point, dir);
                }
                if (hit) Concuss(v);
            }
        }

        /// <summary>True if something solid stands between the two points, once past the door itself.</summary>
        private static bool WallBetween(Vector3 from, Vector3 to, Component door, float ignoreUntil)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.01f) return false;
            int count = Physics.RaycastNonAlloc(from, d / dist, _wallHits, dist, _wallMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = _wallHits[i];
                if (h.collider == null || h.distance <= ignoreUntil) continue;
                if (door != null && h.collider.transform.IsChildOf(door.transform)) continue; // the door itself does not shield
                return true;
            }
            return false;
        }

        /// <summary>
        /// Concusses a victim through the health controller's own contusion effect. The method is found by name and
        /// its first number is taken as the length and its second as the strength.
        /// </summary>
        private static void Concuss(Player victim)
        {
            float seconds = Plugin.DoorConcussion.Value;
            if (seconds <= 0f) return;
            try
            {
                object health = PlayerMotion.Get(victim, "ActiveHealthController") ?? victim.HealthController;
                if (health == null) return;

                foreach (var m in health.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (m.Name != "DoContusion") continue;
                    var ps = m.GetParameters();
                    var args = new object[ps.Length];
                    int numbers = 0;
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (ps[i].ParameterType == typeof(float)) args[i] = numbers++ == 0 ? seconds : Plugin.DoorConcussionIntensity.Value;
                        else if (ps[i].HasDefaultValue) args[i] = ps[i].DefaultValue;
                        else args[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
                    }
                    m.Invoke(health, args);
                    return;
                }
            }
            catch { /* a victim that cannot be concussed is still hurt */ }
        }

        private static MethodInfo ApplyHitFor(Type t)
        {
            MethodInfo m;
            if (_applyCache.TryGetValue(t, out m)) return m;
            var ms = t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(x => x.Name == "ApplyHit" && x.GetParameters().Length == 2
                            && x.GetParameters()[0].ParameterType.Name == "DamageInfo").ToList();
            m = ms.FirstOrDefault(x => x.DeclaringType == t) ?? ms.FirstOrDefault();
            _applyCache[t] = m;
            return m;
        }

        private static bool Apply(Player player, Item weapon, BallisticCollider bc, Collider col,
            Vector3 point, Vector3 normal, Vector3 dir, Vector3 origin, float damage, string damageType, float penetration)
        {
            try
            {
                var applyHit = ApplyHitFor(bc.GetType());
                if (applyHit == null)
                {
                    return false;
                }

                var ps = applyHit.GetParameters();
                object info = Activator.CreateInstance(ps[0].ParameterType); // the damage struct, boxed
                object shotId = MakeShotId(ps[1].ParameterType);

                SetEnum(info, "DamageType", damageType);
                Set(info, "Damage", damage);
                Set(info, "PenetrationPower", penetration);
                Set(info, "HitPoint", point);
                Set(info, "HitNormal", normal);
                Set(info, "Direction", dir);
                // These match what the game's own knife hit sets.
                Set(info, "ArmorDamage", 1f);
                Set(info, "IsForwardHit", true);
                Set(info, "HitCollider", col);
                Set(info, "HittedBallisticCollider", bc);
                if (weapon != null) Set(info, "Weapon", weapon);

                object bodyPartType = bc.GetType().GetProperty("BodyPartColliderType")?.GetValue(bc)
                                      ?? bc.GetType().GetField("BodyPartColliderType")?.GetValue(bc);
                if (bodyPartType != null) Set(info, "BodyPartColliderType", bodyPartType);

                // DamageInfo.Player wants an IObserverToPlayerBridge. Try the player itself, then anything on it
                // of that type, then look it up in the GameWorld by profile id.
                var playerField = Field(info, "Player");
                if (playerField != null)
                {
                    // Searching the player for this is slow, so it is done once per raid.
                    if (!ReferenceEquals(player, _bridgeOwner) || _bridge == null)
                    {
                        _bridgeOwner = player;
                        _bridge = FindAssignable(player, playerField.FieldType) ?? BridgeFromWorld(player, playerField.FieldType);
                    }
                    object bridge = _bridge;
                    if (bridge != null) playerField.SetValue(info, bridge);
                }

                var tid = Member(weapon, "TemplateId");
                if (tid != null) Set(info, "SourceId", tid.ToString());

                applyHit.Invoke(bc, new[] { info, shotId });
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ---- reflection helpers ----

        private static object Member(object o, string name)
        {
            if (o == null) return null;
            var t = o.GetType();
            var p = t.GetProperty(name, Any);
            if (p != null) return p.GetValue(o);
            var f = t.GetField(name, Any);
            return f != null ? f.GetValue(o) : null;
        }

        /// <summary>ShotId is a struct with a static EMPTY_SHOT_ID, which is a better start than a default value.</summary>
        private static object MakeShotId(Type t)
        {
            if (!t.IsValueType) return null;
            var empty = t.GetField("EMPTY_SHOT_ID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (empty != null && empty.FieldType == t) { try { return empty.GetValue(null); } catch { } }
            return Activator.CreateInstance(t);
        }

        /// <summary>The object itself if it fits, otherwise the first field or property on it that does.</summary>
        private static object FindAssignable(object o, Type wanted)
        {
            if (o == null) return null;
            if (wanted.IsAssignableFrom(o.GetType())) return o;
            for (var c = o.GetType(); c != null && c != typeof(object); c = c.BaseType)
            {
                foreach (var f in c.GetFields(Any | BindingFlags.DeclaredOnly))
                    if (wanted.IsAssignableFrom(f.FieldType)) { var v = f.GetValue(o); if (v != null) return v; }
                foreach (var p in c.GetProperties(Any | BindingFlags.DeclaredOnly))
                    if (p.GetIndexParameters().Length == 0 && wanted.IsAssignableFrom(p.PropertyType))
                    {
                        try { var v = p.GetValue(o); if (v != null) return v; } catch { }
                    }
            }
            return null;
        }

        /// <summary>Looks for a GameWorld method that takes a profile id and returns the wanted type.</summary>
        private static object BridgeFromWorld(Player player, Type wanted)
        {
            try
            {
                var gw = Comfort.Common.Singleton<GameWorld>.Instance;
                var profileId = (Member(player, "ProfileId") ?? Member(Member(player, "Profile"), "Id")) as string;
                if (gw == null || profileId == null) return null;
                foreach (var m in gw.GetType().GetMethods(Any))
                {
                    var ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(string) && wanted.IsAssignableFrom(m.ReturnType))
                    {
                        var r = m.Invoke(gw, new object[] { profileId });
                        if (r != null) return r;
                    }
                }
            }
            catch { }
            return null;
        }

        private static FieldInfo Field(object boxed, string name)
        {
            var f = boxed.GetType().GetField(name, Any);
            return f;
        }

        private static void Set(object boxed, string name, object value)
        {
            var f = Field(boxed, name);
            if (f == null || value == null) return;
            if (!f.FieldType.IsAssignableFrom(value.GetType()))
            {
                return;
            }
            f.SetValue(boxed, value);
        }

        private static void SetEnum(object boxed, string name, string member)
        {
            var f = Field(boxed, name);
            if (f == null) return;
            try { f.SetValue(boxed, Enum.Parse(f.FieldType, member)); }
            catch { /* leave the field at its default */ }
        }
    }
}
