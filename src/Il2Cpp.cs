using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes;

namespace WeaponBash
{
    internal static class Il2Cpp
    {
        /// <summary>
        /// Two wrappers can stand for one game object, so game objects are compared by native pointer,
        /// never with ReferenceEquals.
        /// </summary>
        internal static bool Same(object a, object b)
        {
            if (a is Il2CppObjectBase x && b is Il2CppObjectBase y) return x.Pointer == y.Pointer;
            return ReferenceEquals(a, b);
        }

        private static readonly HashSet<string> Warned = new HashSet<string>();

        /// <summary>Logs a problem the first time it happens.</summary>
        internal static void WarnOnce(string where, object what = null)
        {
            if (Warned.Add(where)) Plugin.LogSource.LogWarning(where + (what != null ? ": " + what : ""));
        }
    }
}
