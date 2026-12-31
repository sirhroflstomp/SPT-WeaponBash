using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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

        private static readonly Il2CppStructArray<RaycastHit> _hits = new Il2CppStructArray<RaycastHit>(96);
        private static readonly Il2CppReferenceArray<Collider> _overlap = new Il2CppReferenceArray<Collider>(48);
        private static readonly Il2CppStructArray<RaycastHit> _wallHits = new Il2CppStructArray<RaycastHit>(32);

        private static readonly Dictionary<Type, MethodInfo> _applyCache = new Dictionary<Type, MethodInfo>();
        private const float ObjectDamage = 60f; // to glass and other props, separate from the damage to characters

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
            int count = Probe.Sphere(_hits, origin - dir * radius, radius, dir, Mathf.Max(reach, Tuning.WorldReach), Probe.KnifeMask); // the front of the sphere ends that far out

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
                    if (h.distance > reach) return false; // too far to hurt, and nothing behind them is hit either
                    bool ok = Apply(player, weapon, bc, col, point, h.normal, dir, origin, damage, "Melee", penetration);
                    if (ok) Feedback.BodyHit(bc, point, dir);
                    return ok;
                }

                // Something in the environment: let glass, doors and the like react, then show the impact.
                Vector3 normal = h.normal;
                if (h.distance <= 0f)
                {
                    // Already touching it: find the surface with a ray from further back.
                    RaycastHit surface;
                    bool found = col.Raycast(new Ray(origin - dir * 0.5f, dir), out surface, 2f);
                    point = found ? surface.point : origin + dir * 0.3f;
                    normal = found ? surface.normal : -dir;
                }
                Apply(player, weapon, bc, col, point, normal, dir, origin, ObjectDamage, "Melee", Tuning.Penetration);
                Feedback.EnvironmentHit(bc, point, normal);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Charge contact: finds a living character just ahead and deals flat melee damage, once per character.
        /// Walls and props in the way block it. Doors are dealt with in DoorBash.
        /// </summary>
        internal static bool ChargeContact(Player player, Item weapon, Vector3 origin, Vector3 dir, float reach, float damage,
            float penetration, HashSet<IntPtr> done, out Player victim)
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
                    if (!IsGlass(col) && col.GetComponentInParent<BallisticCollider>() != null) break; // solid cover in the way
                    continue;
                }

                var v = col.GetComponentInParent<Player>();
                if (v == null || Il2Cpp.Same(v, player)) continue;
                if (v.HealthController == null || !v.HealthController.IsAlive) continue;
                if (!done.Add(v.Pointer)) continue; // already rammed this one

                Vector3 point = h.distance <= 0f ? col.ClosestPoint(origin) : h.point;
                bool ok = Apply(player, weapon, bpc, col, point, h.normal, dir, origin, damage, "Melee", penetration);
                if (ok) Feedback.BodyHit(bpc, point, dir);
                victim = v;
                return ok;
            }
            return false;
        }

        private static int _glassLayer = -2;

        private static bool IsGlass(Collider col)
        {
            if (_glassLayer == -2) _glassLayer = LayerMask.NameToLayer("TransparentCollider");
            return col.gameObject.layer == _glassLayer;
        }

        /// <summary>
        /// Breaks the glass a charge is about to run into, once per pane, at head and waist height.
        /// True if anything was hit.
        /// </summary>
        internal static bool ChargeSmash(Player player, Item weapon, Vector3 eye, Vector3 dir, HashSet<IntPtr> done)
        {
            const float radius = 0.3f, reach = 1.2f;
            bool any = false;

            foreach (float drop in new[] { 0f, 0.7f })
            {
                Vector3 origin = eye + Vector3.down * drop;
                int count = Probe.Sphere(_hits, origin - dir * radius, radius, dir, reach + radius, Probe.KnifeMask);
                for (int i = 0; i < count; i++)
                {
                    var h = _hits[i];
                    var col = h.collider;
                    if (col == null || !IsGlass(col) || col.transform.IsChildOf(((Component)player).transform)) continue;
                    var bc = col.GetComponent<BallisticCollider>() ?? col.GetComponentInParent<BallisticCollider>();
                    if (bc == null || !done.Add(col.Pointer)) continue;

                    Vector3 point = h.distance <= 0f ? col.ClosestPoint(origin) : h.point;
                    Vector3 normal = h.distance <= 0f ? -dir : h.normal;
                    Apply(player, weapon, bc, col, point, normal, dir, origin, ObjectDamage, "Melee", Tuning.Penetration);
                    Feedback.EnvironmentHit(bc, point, normal);
                    any = true;
                }
            }
            return any;
        }

        private static int _wallMask = -2;

        /// <summary>
        /// A door has just been breached. Anyone standing close behind it takes <paramref name="damage"/> once and is
        /// concussed. Only people directly behind the doorway count, and a wall behind the door itself shields them.
        /// </summary>
        internal static void DoorSlam(Player player, Item weapon, Component door, Vector3 origin, Vector3 dir,
            float damage, float penetration, HashSet<IntPtr> done)
        {
            const float ahead = 1.7f, radius = 1.4f, widest = 1.0f, nearest = 0.3f;
            if (_wallMask == -2) _wallMask = LayerMask.GetMask("HighPolyCollider");
            if (damage <= 0f && Tuning.DoorConcussion <= 0f) return;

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
                if (v == null || Il2Cpp.Same(v, player)) continue;
                if (v.HealthController == null || !v.HealthController.IsAlive) continue;
                if (done.Contains(v.Pointer)) continue;

                Vector3 point = col.ClosestPoint(centre);
                Vector3 rel = point - origin;
                if (Vector3.Dot(rel, dir) < nearest || Mathf.Abs(Vector3.Dot(rel, right)) > widest) continue;
                if (WallBetween(origin, point, door, doorAlong + 0.35f)) continue;

                if (!done.Add(v.Pointer)) continue;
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
            float seconds = Tuning.DoorConcussion;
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
                        if (ps[i].ParameterType == typeof(float)) args[i] = numbers++ == 0 ? seconds : Tuning.DoorConcussionIntensity;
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
                    Il2Cpp.WarnOnce("No ApplyHit method on " + bc.GetType().FullName);
                    return false;
                }

                var ps = applyHit.GetParameters();
                object info = Activator.CreateInstance(ps[0].ParameterType); // a class in the interop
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

                // DamageInfo.Player wants the player's bridge object, fetched once per raid.
                if (!Il2Cpp.Same(player, _bridgeOwner) || _bridge == null)
                {
                    _bridgeOwner = player;
                    _bridge = FindBridge(info, player);
                }
                if (_bridge != null) Set(info, "Player", _bridge);

                var tid = Member(weapon, "TemplateId");
                if (tid != null) Set(info, "SourceId", tid.ToString());

                applyHit.Invoke(bc, new[] { info, shotId });
                return true;
            }
            catch (Exception e)
            {
                Il2Cpp.WarnOnce("Hit failed", e);
                return false;
            }
        }

        // ---- reflection helpers ----

        /// <summary>
        /// The GameWorld lookup that turns a profile id into the bridge was renamed, so it is found by
        /// what it takes and returns. If nothing fits, the log lists the candidates.
        /// </summary>
        private static object FindBridge(object info, Player player)
        {
            var wanted = info.GetType().GetProperty("Player", Any)?.PropertyType;
            if (wanted == null) { Il2Cpp.WarnOnce("DamageInfo has no Player property"); return null; }

            var world = Comfort.Common.Singleton<GameWorld>.Instance;
            if (world == null) return null;

            var lookups = typeof(GameWorld).GetMethods(Any)
                .Where(m => !m.IsGenericMethod && m.GetParameters().Length == 1 && m.Name.Contains("Bridge")
                            && wanted.IsAssignableFrom(m.ReturnType))
                .OrderByDescending(m => m.Name.Contains("Alive"))
                .ToList();
            var colliders = ((Component)player).GetComponentsInChildren<BodyPartCollider>(true);

            foreach (var lookup in lookups)
            {
                var type = lookup.GetParameters()[0].ParameterType;
                var keys = new List<object>();
                if (type == typeof(Collider))
                    foreach (var part in colliders) keys.Add(part.GetComponent<Collider>());
                else if (type == typeof(int))
                    foreach (var name in new[] { "RaidId", "PlayerId", "Id" }) keys.Add(PlayerMotion.Get(player, name));

                foreach (var key in keys)
                {
                    if (key == null || !type.IsInstanceOfType(key)) continue;
                    try
                    {
                        var found = lookup.Invoke(world, new[] { key });
                        if (found == null) continue;

                        // A number could name someone else, so check whose bridge came back.
                        var owner = PlayerMotion.Get(found, "iPlayer");
                        var id = PlayerMotion.Get(owner, "ProfileId") as string;
                        if (id != null && id != player.ProfileId) continue;

                        return found;
                    }
                    catch { /* a key this lookup does not know; try the next */ }
                }
            }

            Il2Cpp.WarnOnce("No player bridge found: hits are not credited to you");
            return null;
        }

        private static object Member(object o, string name)
        {
            if (o == null) return null;
            var t = o.GetType();
            var p = t.GetProperty(name, Any);
            if (p != null) return p.GetValue(o);
            var f = t.GetField(name, Any);
            return f != null ? f.GetValue(o) : null;
        }

        /// <summary>ShotId has a static EMPTY_SHOT_ID, which is a better start than a blank one.</summary>
        private static object MakeShotId(Type t)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var prop = t.GetProperty("EMPTY_SHOT_ID", f);
            if (prop != null) return prop.GetValue(null);
            var field = t.GetField("EMPTY_SHOT_ID", f);
            return field != null ? field.GetValue(null) : Activator.CreateInstance(t);
        }

        private static void Set(object info, string name, object value)
        {
            var p = info.GetType().GetProperty(name, Any);
            if (p == null || !p.CanWrite) { Il2Cpp.WarnOnce("DamageInfo has no writable " + name); return; }
            if (value != null && p.PropertyType.IsInstanceOfType(value)) p.SetValue(info, value);
        }

        private static void SetEnum(object info, string name, string member)
        {
            var p = info.GetType().GetProperty(name, Any);
            if (p == null || !p.CanWrite) { Il2Cpp.WarnOnce("DamageInfo has no writable " + name); return; }
            try { p.SetValue(info, Enum.Parse(p.PropertyType, member)); }
            catch (Exception e) { Il2Cpp.WarnOnce("Unknown damage type " + member, e.Message); }
        }
    }
}
