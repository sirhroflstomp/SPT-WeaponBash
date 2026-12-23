using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using EFT;

namespace WeaponBash
{
    /// <summary>The game's types, listed once, for the few things still looked up by name.</summary>
    internal static class GameTypes
    {
        private static readonly Lazy<Type[]> _all = new Lazy<Type[]>(Load, LazyThreadSafetyMode.None);

        internal static Type[] All { get { return _all.Value; } }

        internal static Type Find(string name)
        {
            foreach (var t in All)
                if (t.Name == name && !t.IsNested) return t;
            Il2Cpp.WarnOnce("Game type not found: " + name);
            return null;
        }

        private static Type[] Load()
        {
            try { return typeof(Player).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); }
        }
    }
}
