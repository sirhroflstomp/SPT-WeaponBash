using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Physics queries that reuse the caller's buffer instead of making a new array every time.</summary>
    internal static class Probe
    {
        private static int _knifeMask = -2;

        /// <summary>The layers the game's own knife hits: characters, solid cover, glass and water.</summary>
        internal static int KnifeMask
        {
            get
            {
                if (_knifeMask == -2) _knifeMask = LayerMask.GetMask("HitCollider", "HighPolyCollider", "TransparentCollider", "Water");
                return _knifeMask;
            }
        }

        /// <summary>
        /// A sphere cast into <paramref name="buffer"/>, nearest first unless <paramref name="sort"/> is false.
        /// Returns how many hits it holds.
        /// </summary>
        internal static int Sphere(Il2CppStructArray<RaycastHit> buffer, Vector3 origin, float radius, Vector3 dir, float distance, int mask, bool sort = true)
        {
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, buffer, distance, mask, QueryTriggerInteraction.Ignore);
            if (sort)
            {
                for (int i = 1; i < n; i++)
                {
                    var hit = buffer[i];
                    float d = hit.distance;
                    int j = i - 1;
                    for (; j >= 0 && buffer[j].distance > d; j--) buffer[j + 1] = buffer[j];
                    buffer[j + 1] = hit;
                }
            }
            return n;
        }
    }
}
