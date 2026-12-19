using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>Physics queries that reuse the caller's buffer instead of making a new array every time.</summary>
    internal static class Probe
    {
        private sealed class Nearest : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b) { return a.distance.CompareTo(b.distance); }
        }

        private static readonly Nearest Order = new Nearest();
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
        internal static int Sphere(RaycastHit[] buffer, Vector3 origin, float radius, Vector3 dir, float distance, int mask, bool sort = true)
        {
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, buffer, distance, mask, QueryTriggerInteraction.Ignore);
            if (sort && n > 1) Array.Sort(buffer, 0, n, Order);
            return n;
        }
    }
}
