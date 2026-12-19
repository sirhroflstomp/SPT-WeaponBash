using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using EFT;

namespace WeaponBash
{
    /// <summary>
    /// Every type in the game's main assembly, listed once. Asking the assembly for its types is slow (tens of
    /// thousands of them), and several parts of this mod look things up by name, so they all share this one list.
    /// It is built on a background thread while the game starts, so nothing waits for it in a raid.
    /// </summary>
    internal static class GameTypes
    {
        private static readonly Lazy<Type[]> _all = new Lazy<Type[]>(Load, LazyThreadSafetyMode.ExecutionAndPublication);

        internal static Type[] All { get { return _all.Value; } }

        /// <summary>Starts building the list in the background.</summary>
        internal static void WarmUp()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { var ignored = _all.Value; }
                catch { /* it will be built on first use instead */ }
            });
        }

        private static Type[] Load()
        {
            try { return typeof(Player).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); }
        }
    }
}
