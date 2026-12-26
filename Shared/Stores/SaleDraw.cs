using System;
using System.Collections.Generic;
using System.Linq;

namespace SteambirdsShared
{
    // The daily draw of the store's "random" sales (stores.json salesMode "random", Server\Stores\StoreSales.cs): which products of a list
    // are on sale on a given day. Compiled into the server and the launcher, so the preview of the Store > Sales tab shows the products the
    // server will pick (for the same list of products).
    //
    // Each product has a fixed place in the draw of a day: a hash of its id mixed with the date (FNV-1a, then one splitmix64 step: the same
    // numbers on every machine and every .NET version, which System.Random with a seed does not promise). The draw takes the first products
    // in that order, so every player sees the same ones, a restart changes nothing, the next day brings another set, and a product the host
    // adds or removes only moves the products it replaces.
    public static class SaleDraw
    {
        // Products that a daily draw never takes: their price grows with what the account already has (slots) or they are the banner (bundles).
        public static readonly string[] NeverRandomTags = { "hangar_slot", "storage_slot", "inventory_slot", "skill_loadout_slot", "bundle" };

        // The seed of a day: yyyymmdd as a number.
        public static ulong Seed(DateTime day) => (ulong)(day.Year * 10000 + day.Month * 100 + day.Day);

        // A fixed place in the draw of a day for a product.
        public static ulong Rank(ulong seed, string id)
        {
            ulong hash = 14695981039346656037UL;
            foreach (char c in id)
            {
                hash ^= c;
                hash *= 1099511628211UL;
            }
            ulong x = hash + seed * 0x9E3779B97F4A7C15UL + 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        // The products of the draw of `day`, best place first, at most `count`. A product listed twice counts once; one with a tag of
        // NeverRandomTags is left out.
        public static List<T> Pick<T>(IEnumerable<T> candidates, Func<T, string> id, Func<T, IEnumerable<string>> tags, DateTime day, int count)
        {
            ulong seed = Seed(day);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return candidates
                .Where(p => seen.Add(id(p)) && !tags(p).Any(t => NeverRandomTags.Contains(t, StringComparer.OrdinalIgnoreCase)))
                .OrderBy(p => Rank(seed, id(p)))
                .ThenBy(p => id(p), StringComparer.Ordinal)
                .Take(Math.Max(0, count))
                .ToList();
        }
    }
}
