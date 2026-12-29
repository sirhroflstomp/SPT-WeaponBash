using System;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// The cue that a sprint has built up to full momentum: a brief, faint white vignette. Fires once per run-up.
    /// </summary>
    internal static class FullMomentum
    {
        private const float FadeIn = 0.15f, Length = 1f;

        private static bool _fired;
        private static float _flashStart = -10f;
        private static Texture2D _vignette;

        internal static MomentumFlash Flash;

        internal static void Step(float sprintTime)
        {
            if (!Plugin.SprintCharge.Value || sprintTime < Plugin.ChargeFullSprint.Value) { _fired = false; return; }
            if (_fired) return;
            _fired = true;

            if (!Plugin.FullMomentumFlash.Value || Flash == null) return;
            _flashStart = Time.time;
            Flash.enabled = true;
        }

        internal static void Draw()
        {
            float t = Time.time - _flashStart;
            if (t < 0f || t > Length) { Flash.enabled = false; return; }
            if (Event.current.type != EventType.Repaint) return;
            if (_vignette == null) _vignette = MakeVignette();

            float alpha = t < FadeIn ? t / FadeIn : 1f - (t - FadeIn) / (Length - FadeIn);
            var before = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha * Plugin.FullMomentumStrength.Value);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignette, ScaleMode.StretchToFill, true);
            GUI.color = before;
        }

        /// <summary>White, clear in the middle and stronger towards the edges.</summary>
        private static Texture2D MakeVignette()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x / (size - 1f) * 2f - 1f, dy = y / (size - 1f) * 2f - 1f;
                    float a = Mathf.Clamp01((Mathf.Sqrt(dx * dx + dy * dy) - 0.55f) / 0.75f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            tex.Apply();
            return tex;
        }
    }

    /// <summary>Draws the flash. Unity calls OnGUI several times a frame, so this is only switched on while one is showing.</summary>
    internal class MomentumFlash : MonoBehaviour
    {
        public MomentumFlash(IntPtr pointer) : base(pointer) { }

        private void Awake()
        {
            FullMomentum.Flash = this;
            useGUILayout = false;
            enabled = false;
        }

        private void OnGUI()
        {
            try { FullMomentum.Draw(); }
            catch (Exception e) { Il2Cpp.WarnOnce("Vignette failed", e); enabled = false; }
        }
    }
}
