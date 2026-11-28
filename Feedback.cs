using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// The sights and sounds of a bash: impact effects, the swing whoosh and the voice grunt. All of it goes
    /// through the game's own systems (found by reflection), the same ones a real knife hit uses:
    ///   body hit: Effects.Emit with the Body material and the knife flag
    ///   swing:    BaseSoundPlayer.PlayClip with one of the game's knife swing clips
    ///   voice:    Player.Say with an EPhraseTrigger, falling back to the player's speaker
    /// </summary>
    internal static class Feedback
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags Decl = Any | BindingFlags.DeclaredOnly;

        private static bool _resolved;
        private static Type _effectsType, _soundPlayerType, _phraseType, _materialType;
        private static object _effects;

        private static AudioClip[] _clips = new AudioClip[0];
        private static float _lastClipScan = -100f;

        private static readonly HashSet<string> _warned = new HashSet<string>();
        private static readonly System.Random _rng = new System.Random();

        private static void Warn(string key, string msg)
        {
            if (_warned.Add(key)) Plugin.Log.LogWarning(msg);
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            Type[] ts;
            try { ts = typeof(Player).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { ts = e.Types.Where(t => t != null).ToArray(); }

            _effectsType = ts.FirstOrDefault(t => t.Name == "Effects" && !t.IsNested);
            _soundPlayerType = ts.FirstOrDefault(t => t.Name == "BaseSoundPlayer");
            _phraseType = ts.FirstOrDefault(t => t.Name == "EPhraseTrigger");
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
            if (mat == null) { Warn("mat", "Could not read the material of what was hit, so there is no impact effect."); return; }
            EmitImpact(mat, collider, point, normal, "FirstPerson");
        }

        private static void EmitImpact(object material, BallisticCollider collider, Vector3 point, Vector3 normal, string pov)
        {
            try
            {
                var fx = EffectsInstance();
                if (fx == null) { Warn("fx", "Could not find the game's effects system, so there are no impact effects."); return; }

                var m = fx.GetType().GetMethods(Any).FirstOrDefault(x => x.Name == "Emit"
                    && x.GetParameters().Length == 8 && x.GetParameters()[0].ParameterType.Name == "MaterialType");
                if (m == null) { Warn("emit", "Could not find the game's impact effect method, so there are no impact effects."); return; }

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
            catch (Exception e)
            {
                Warn("emitfail", "Playing the impact effect failed: " + (e.InnerException ?? e).Message);
            }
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
                    Warn("clip", "No knife swing sound is loaded yet, so there is no swing whoosh. Drawing a knife once in the raid loads one, or you can set 'Swing clip name' in the config.");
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
            catch (Exception e)
            {
                Warn("swingfail", "Playing the swing sound failed: " + (e.InnerException ?? e).Message);
            }
        }

        private static AudioClip PickSwingClip()
        {
            if (_clips.Length == 0 && Time.realtimeSinceStartup - _lastClipScan > 10f)
            {
                _lastClipScan = Time.realtimeSinceStartup;
                string filter = (Plugin.SwingClipName.Value ?? "").Trim();
                var all = Resources.FindObjectsOfTypeAll<AudioClip>();

                Func<AudioClip, bool> match;
                if (filter.Length > 0)
                    match = c => c.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                else
                {
                    var knifeSwing = new Regex("(knife|bayonet|melee).*swing|swing.*(knife|bayonet|melee)", RegexOptions.IgnoreCase);
                    match = c => knifeSwing.IsMatch(c.name);
                }

                _clips = all.Where(c => c != null && match(c)).ToArray();
            }
            if (_clips.Length == 0) return null;

            var clip = _clips[_rng.Next(_clips.Length)];
            if (clip == null) { _clips = new AudioClip[0]; return null; }
            try { if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData(); } catch { }
            return clip;
        }

        // ------------------------------------------------------------------ voice grunt

        internal static void Grunt(Player player)
        {
            if (!Plugin.GruntEnabled.Value) return;
            if (UnityEngine.Random.value > Plugin.GruntChance.Value) return;
            Resolve();
            if (_phraseType == null) { Warn("phrase", "Could not find the voice line type, so there is no grunt."); return; }

            foreach (var raw in (Plugin.GruntTriggers.Value ?? "").Split(','))
            {
                var name = raw.Trim();
                if (name.Length == 0) continue;
                object phrase;
                try { phrase = Enum.Parse(_phraseType, name); }
                catch { Warn("trig" + name, "'" + name + "' is not a voice line the game knows, so it was skipped."); continue; }

                if (TrySay(player, phrase)) return;
            }
        }

        private static bool TrySay(Player player, object phrase)
        {
            try
            {
                // Preferred: Player.Say with the phrase and default values for the rest.
                var say = player.GetType().GetMethods(Any).FirstOrDefault(m => m.Name == "Say"
                    && m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == _phraseType);
                if (say != null) return Invoke(say, player, phrase);

                // Fallback: the player's speaker.
                var speaker = FindSpeaker(player);
                if (speaker != null)
                {
                    var play = speaker.GetType().GetMethods(Any)
                        .Where(m => m.Name == "Play" && m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == _phraseType)
                        .OrderBy(m => m.GetParameters().Length).FirstOrDefault();
                    if (play != null) return Invoke(play, speaker, phrase);
                }
                Warn("nosay", "Could not find a way to play a voice line, so there is no grunt.");
            }
            catch (Exception e)
            {
                Warn("sayfail", "Playing the grunt failed: " + (e.InnerException ?? e).Message);
            }
            return false;
        }

        private static bool Invoke(MethodInfo m, object target, object phrase)
        {
            var ps = m.GetParameters();
            var args = new object[ps.Length];
            args[0] = phrase;
            for (int i = 1; i < ps.Length; i++) args[i] = DefaultFor(ps[i]);
            var r = m.Invoke(target, args);
            return !(r is bool b) || b;
        }

        private static object FindSpeaker(Player player)
        {
            for (var t = player.GetType(); t != null && t != typeof(object); t = t.BaseType)
            {
                foreach (var p in t.GetProperties(Decl).Where(p => p.GetIndexParameters().Length == 0 && p.PropertyType.Name.EndsWith("Speaker")))
                {
                    try { var v = p.GetValue(player, null); if (v != null) return v; } catch { }
                }
                foreach (var f in t.GetFields(Decl).Where(f => f.FieldType.Name.EndsWith("Speaker")))
                {
                    var v = f.GetValue(player);
                    if (v != null) return v;
                }
            }
            return null;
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
