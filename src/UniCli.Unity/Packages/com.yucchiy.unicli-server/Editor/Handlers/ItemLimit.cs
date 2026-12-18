using System;
using System.Collections.Generic;

namespace UniCli.Server.Editor.Handlers
{
    internal static class ItemLimit
    {
        public const int DefaultMaxWarnings = 100;

        /// <summary>
        /// Returns at most <paramref name="max"/> items from the start of <paramref name="items"/>.
        /// A negative <paramref name="max"/> returns every item.
        /// </summary>
        public static T[] Take<T>(IReadOnlyList<T> items, int max, out bool truncated)
        {
            if (max < 0 || items.Count <= max)
            {
                truncated = false;
                var all = new T[items.Count];
                for (var i = 0; i < all.Length; i++)
                    all[i] = items[i];
                return all;
            }

            truncated = true;
            var taken = new T[max];
            for (var i = 0; i < max; i++)
                taken[i] = items[i];
            return taken;
        }

        public static string OmittedLine(int total, int shown, string noun)
        {
            var omitted = Math.Max(0, total - shown);
            return $"  ... {omitted} more {noun} omitted (pass maxWarnings: -1 to list all)";
        }
    }
}
