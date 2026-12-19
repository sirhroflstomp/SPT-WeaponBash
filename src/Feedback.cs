using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// The sights and sounds of a bash: impact effects, and the swing whoosh. All of it goes
    /// through the game's own systems (found by reflection), the same ones a real knife hit uses:
    ///   body hit: Effects.Emit with the Body material and the knife flag
    ///   swing:    BaseSoundPlayer.PlayClip with one of the game's knife swing clips
    /// </summary>
    internal static class Feedback
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags Decl = Any | BindingFlags.DeclaredOnly;

        private static bool _resolved;
        private static Type _effectsType, _soundPlayerType, _materialType;
        private static object _effects;
        private static MethodInfo _emit;

        private static AudioClip[] _clips = new AudioClip[0];

        private static readonly System.Random _rng = new System.Random();

        internal static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            var ts = GameTypes.All;

            _effectsType = ts.FirstOrDefault(t => t.Name == "Effects" && !t.IsNested);
            _soundPlayerType = ts.FirstOrDefault(t => t.Name == "BaseSoundPlayer");
            _materialType = ts.FirstOrDefault(t => t.Name == "MaterialType");
        }

        // ------------------------------------------------------------------ impact effects

        /// <summary>The flesh impact (effect and sound) on a character, made the way the game's knife makes it.</summary>
        internal static void BodyHit(BallisticCollider collider, Vector3 point, Vector3 direction)
        {
            Resolve();
            if (_materialType == null) return;
            object body;
            try { body = Enum.Parse(_materialType, "Body"); } catch { return; }
            EmitImpact(body, collider, point, -direction, "ThirdPerson");
        }

        /// <summary>The impact on a wall, floor or prop, using the material of whatever was hit.</summary>
        internal static void EnvironmentHit(BallisticCollider collider, Vector3 point, Vector3 normal)
        {
            object mat = Member(collider, "TypeOfMaterial") ?? Member(collider, "_typeOfMaterial");
            if (mat == null) return;
            EmitImpact(mat, collider, point, normal, "FirstPerson");
        }

        private static void EmitImpact(object material, BallisticCollider collider, Vector3 point, Vector3 normal, string pov)
        {
            try
            {
                var fx = EffectsInstance();
                if (fx == null) return;

                if (_emit == null || _emit.DeclaringType != null && !_emit.DeclaringType.IsInstanceOfType(fx))
                    _emit = fx.GetType().GetMethods(Any).FirstOrDefault(x => x.Name == "Emit"
                        && x.GetParameters().Length == 8 && x.GetParameters()[0].ParameterType.Name == "MaterialType");
                var m = _emit;
                if (m == null) return;

                var ps = m.GetParameters();
                var args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    switch (ps[i].Name)
                    {
                        case "material": args[i] = material; break;
                        case "hitCollider": args[i] = collider; break;
                        case "position": args[i] = point; break;
                        case "normal": args[i] = normal; break;
                        case "volume": args[i] = 1f; break;
                        case "isKnife": args[i] = true; break;
                        case "isHitPointVisible": args[i] = true; break;
                        case "pov":
                            try { args[i] = Enum.Parse(ps[i].ParameterType, pov); }
                            catch { args[i] = Activator.CreateInstance(ps[i].ParameterType); }
                            break;
                        default: args[i] = DefaultFor(ps[i]); break;
                    }
                }
                m.Invoke(fx, args);
            }
            catch { }
        }

        private static object EffectsInstance()
        {
            Resolve();
            if (_effectsType == null) return null;
            if (_effects != null && !(_effects is UnityEngine.Object u && u == null)) return _effects;

            try
            {
                var st = typeof(Singleton<>).MakeGenericType(_effectsType);
                var p = st.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                _effects = p != null
                    ? p.GetValue(null, null)
                    : st.GetField("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null);
            }
            catch { _effects = null; }

            if (_effects == null && typeof(UnityEngine.Object).IsAssignableFrom(_effectsType))
                _effects = UnityEngine.Object.FindObjectOfType(_effectsType);
            return _effects;
        }

        // ------------------------------------------------------------------ swing whoosh

        internal static void Swing(Player player)
        {
            if (!Plugin.SwingSound.Value) return;
            try
            {
                var clip = PickSwingClip();
                if (clip == null)
                {
                    return;
                }

                float vol = Plugin.SwingVolume.Value;
                Resolve();

                var hc = player.HandsController;
                var go = hc != null && hc.WeaponRoot != null ? hc.WeaponRoot.root.gameObject : null;
                var sp = go != null && _soundPlayerType != null ? go.GetComponent(_soundPlayerType) : null;
                if (sp != null)
                {
                    var m = sp.GetType().GetMethods(Any).FirstOrDefault(x => x.Name == "PlayClip"
                        && x.GetParameters().Length == 3 && x.GetParameters()[0].ParameterType == typeof(AudioClip));
                    if (m != null)
                    {
                        var ps = m.GetParameters();
                        m.Invoke(sp, new object[] { clip, Convert.ChangeType(30, ps[1].ParameterType), Convert.ChangeType(vol, ps[2].ParameterType) });
                        return;
                    }
                }

                // Fallback: plain Unity playback, which ignores the game's volume mixer.
                var cam = player.CameraPosition;
                if (cam != null) AudioSource.PlayClipAtPoint(clip, cam.position + cam.forward * 0.3f, Mathf.Clamp01(vol));
            }
            catch { }
        }

        private static Player _soundOwner;
        private static object _lastHands;
        private static float _scanAt = -1f;

        /// <summary>
        /// Searching every loaded sound causes a stutter, so it happens shortly after the raid starts and after a
        /// melee weapon is drawn (which loads knife sounds), never in the middle of a swing.
        /// </summary>
        internal static void PrepareSounds(Player player)
        {
            if (!Plugin.SwingSound.Value) return;

            if (!ReferenceEquals(player, _soundOwner))
            {
                _soundOwner = player;
                _clips = new AudioClip[0];
                _scanAt = Time.time + 5f;
            }
            if (!ReferenceEquals(player.HandsController, _lastHands))
            {
                _lastHands = player.HandsController;
                if (_clips.Length == 0 && BashController.IsMelee(player)) _scanAt = Time.time + 1f;
            }
            if (_scanAt > 0f && Time.time >= _scanAt)
            {
                if (_scanning) _scanAt = Time.time + 1f; // an earlier search is still going
                else { _scanAt = -1f; ScanClips(); }
            }
        }

        private static bool _scanning;

        private static void ScanClips()
        {
            string filter = (Plugin.SwingClipName.Value ?? "").Trim();
            var host = BashController.Instance;
            if (host != null) host.StartCoroutine(ScanRoutine(filter, _soundOwner));
        }

        /// <summary>The knife swing sounds: a clip named for a knife, bayonet or melee swing (or the clip name in the settings).</summary>
        private static bool NameMatches(string name, string filter)
        {
            if (filter.Length > 0) return name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
            if (name.IndexOf("swing", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return name.IndexOf("knife", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("bayonet", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("melee", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Goes through the loaded sounds a few hundred a frame, so the search never causes a hitch.</summary>
        private static IEnumerator ScanRoutine(string filter, Player owner)
        {
            if (_scanning) yield break;
            _scanning = true;

            var all = Resources.FindObjectsOfTypeAll<AudioClip>();
            var found = new List<AudioClip>();
            for (int i = 0; i < all.Length; i++)
            {
                var clip = all[i];
                if (clip != null && NameMatches(clip.name, filter)) found.Add(clip);
                if ((i & 255) == 255) yield return null;
            }
            _scanning = false;

            if (!ReferenceEquals(owner, _soundOwner)) yield break; // the raid ended while this was going
            _clips = found.ToArray();
            foreach (var c in _clips)
                if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
        }

        private static AudioClip PickSwingClip()
        {
            if (_clips.Length == 0) return null;

            var clip = _clips[_rng.Next(_clips.Length)];
            if (clip == null) { _clips = new AudioClip[0]; return null; }
            return clip;
        }

        // ------------------------------------------------------------------ helpers

        private static object DefaultFor(ParameterInfo p)
        {
            var t = p.ParameterType;
            if (p.HasDefaultValue && p.DefaultValue != null && !(p.DefaultValue is DBNull))
                return t.IsEnum ? Enum.ToObject(t, p.DefaultValue) : p.DefaultValue;
            if (Nullable.GetUnderlyingType(t) != null) return null;
            return t.IsValueType ? Activator.CreateInstance(t) : null;
        }

        private static object Member(object o, string name)
        {
            if (o == null) return null;
            for (var t = o.GetType(); t != null && t != typeof(object); t = t.BaseType)
            {
                var p = t.GetProperty(name, Decl);
                if (p != null && p.GetIndexParameters().Length == 0) { try { return p.GetValue(o, null); } catch { } }
                var f = t.GetField(name, Decl);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }
    }
}
