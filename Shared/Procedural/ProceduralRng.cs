using System;
using System.Collections.Generic;

namespace SteambirdsProcedural;

// The random numbers of the generator: xoshiro256** seeded by SplitMix64. It is ours (not System.Random) so that the same seed
// gives the same dungeon on every PC and in every .NET version. Nothing that decides a layout may depend on the order of a
// Dictionary or a HashSet: the generator only walks lists.
public sealed class ProceduralRng
{
    private ulong s0, s1, s2, s3;

    public ProceduralRng(ulong seed)
    {
        ulong x = seed;
        s0 = SplitMix(ref x);
        s1 = SplitMix(ref x);
        s2 = SplitMix(ref x);
        s3 = SplitMix(ref x);
    }

    private static ulong SplitMix(ref ulong x)
    {
        ulong z = (x += 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static ulong Rotl(ulong x, int k) => (x << k) | (x >> (64 - k));

    public ulong NextUInt64()
    {
        ulong result = Rotl(s1 * 5, 7) * 9;
        ulong t = s1 << 17;
        s2 ^= s0;
        s3 ^= s1;
        s1 ^= s2;
        s0 ^= s3;
        s2 ^= t;
        s3 = Rotl(s3, 45);
        return result;
    }

    // 0 .. maxExclusive - 1, without modulo bias.
    public int NextInt(int maxExclusive)
    {
        if (maxExclusive <= 1) return 0;
        ulong range = (ulong)maxExclusive;
        ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
        ulong value;
        do value = NextUInt64(); while (value >= limit);
        return (int)(value % range);
    }

    public int NextInt(int minInclusive, int maxInclusive) =>
        maxInclusive <= minInclusive ? minInclusive : minInclusive + NextInt(maxInclusive - minInclusive + 1);

    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    public void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = NextInt(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // All the items in a random order where heavier items tend to come first (a draw without replacement).
    // Items with a weight of 0 or less are left out.
    public List<T> WeightedOrder<T>(IReadOnlyList<T> items, Func<T, double> weight)
    {
        var pool = new List<T>();
        var weights = new List<double>();
        double total = 0;
        foreach (T item in items)
        {
            double w = weight(item);
            if (w <= 0) continue;
            pool.Add(item);
            weights.Add(w);
            total += w;
        }
        var order = new List<T>(pool.Count);
        while (pool.Count > 0)
        {
            double r = NextDouble() * total;
            int pick = pool.Count - 1;
            for (int i = 0; i < pool.Count; i++)
            {
                r -= weights[i];
                if (r < 0)
                {
                    pick = i;
                    break;
                }
            }
            order.Add(pool[pick]);
            total -= weights[pick];
            pool.RemoveAt(pick);
            weights.RemoveAt(pick);
        }
        return order;
    }
}
