// The client's menu RNG (SpryFox.Common.Rng + Pcg + XXHash). String seeds use Mono's legacy hash
// (GameData/MonoHash.cs). Int seeds use the value itself, which is what int.GetHashCode() returns.

sealed class CombatSimRng
{
    private Pcg pcg;

    public static CombatSimRng From(int a, int b)
    {
        var rng = new CombatSimRng();
        rng.Seed(a, b);
        return rng;
    }

    public static CombatSimRng From(int a, int b, int c)
    {
        var rng = new CombatSimRng();
        rng.Seed(a, b, c);
        return rng;
    }

    public static CombatSimRng From(int a, int b, int c, int d, int e, int f, int g)
    {
        var rng = new CombatSimRng();
        rng.Seed(a, b, c, d, e, f, g);
        return rng;
    }

    // Rng.Create(string, int): each argument's GetHashCode. A string is Mono's hash; an int is itself.
    public static CombatSimRng FromModePeriod(string modeOrVariantId, int period) =>
        From(MonoHash.StringHash(modeOrVariantId), period);

    public static CombatSimRng FromVariantPeriodSeed(string variantId, int period, int seed) =>
        From(MonoHash.StringHash(variantId), period, seed);

    // CombatSimCharBuildSimple.CreateSimCharacter: the item roll, separate from the list roll.
    public static CombatSimRng ForItems(string modeId, int period, int seed, string planeClass, string variant, int level, int equipTier) =>
        From(MonoHash.StringHash(modeId), period, seed, MonoHash.StringHash(planeClass), MonoHash.StringHash(variant), level, equipTier);

    public int GetNext(int exclusiveBound) => pcg.GetNext(exclusiveBound);

    public void Shuffle<T>(IList<T> elements)
    {
        for (int i = elements.Count - 1; i > 0; i--)
        {
            int swap = GetNext(i + 1);
            (elements[i], elements[swap]) = (elements[swap], elements[i]);
        }
    }

    public T Choose<T>(IReadOnlyList<T> list) => list[GetNext(list.Count)];

    private void Seed(int a, int b)
    {
        uint hash = Xx.Hash(a, b);
        ulong initState = (ulong)((long)hash ^ -2720673578348880933L);
        ulong initSeq = ((ulong)hash << 5) ^ 0x853C49E6748FEA9BuL;
        pcg.Seed(initState, initSeq);
    }

    private void Seed(int a, int b, int c)
    {
        uint hash = Xx.Hash(a, b);
        ulong initState = (ulong)((long)hash | (((long)c << 29) ^ -2720673578348880933L));
        ulong initSeq = (ulong)((long)hash | (((long)c << 15) ^ -8846114313915602277L));
        pcg.Seed(initState, initSeq);
    }

    private void Seed(int a)
    {
        ulong num = (uint)a | ((ulong)(uint)a << 32);
        pcg.Seed(num, num ^ 0xDA3E39CB94B95BDBuL);
    }

    // Rng.Seed of four ints. The 7-int item roll ends here. The hash is GetHash(b, c, d, 0);
    // the generator is the two-int form, not the one-int form.
    private void Seed(int a, int b, int c, int d)
    {
        uint hash = Xx.Hash4(a, b, c, d);
        ulong initState = (ulong)((long)hash ^ -2720673578348880933L);
        ulong initSeq = ((ulong)hash << 5) ^ 0x853C49E6748FEA9BuL;
        pcg.Seed(initState, initSeq);
    }

    private void Seed(int a, int b, int c, int d, int e, int f, int g) =>
        Seed((int)Xx.Hash(a, b), (int)Xx.Hash(c, d), (int)Xx.Hash(e, f), g);

    private struct Pcg
    {
        private ulong state;
        private ulong inc;

        public void Seed(ulong initState, ulong initSeq)
        {
            state = 0;
            inc = (initSeq << 1) | 1;
            NextUint();
            state += initState;
            NextUint();
        }

        public uint NextUint()
        {
            ulong s = state;
            unchecked
            {
                state = s * 6364136223846793005UL + inc;
            }
            uint xorshifted = (uint)(((s >> 18) ^ s) >> 27);
            int rot = (int)(s >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        public int GetNext(int exclusiveBound)
        {
            if (exclusiveBound <= 0) throw new ArgumentException("PCG bound must be positive, got " + exclusiveBound);
            uint bound = (uint)exclusiveBound;
            uint threshold = (2147483648u - bound) % bound;
            uint next;
            do next = NextUint();
            while (next < threshold);
            return (int)(next % bound);
        }
    }

    // XXHash as the client uses it for Rng.Seed (the one-int and four-int overloads, not the byte one).
    private static class Xx
    {
        public static uint Hash(int seed, int value)
        {
            uint num = Rot((uint)seed + 374761393u + 4u + (uint)(value * -1028477379), 17) * 668265263u;
            uint num2 = (num ^ (num >> 15)) * 2246822519u;
            uint num3 = (num2 ^ (num2 >> 13)) * 3266489917u;
            return num3 ^ (num3 >> 16);
        }

        // XXHash.GetHash(int, int, int, int). Rng.Seed of four ints calls GetHash(b, c, d, 0).
        public static uint Hash4(int seed, int b, int c, int d)
        {
            uint s = (uint)seed;
            uint value = (uint)((int)s + -1640531535 + -2048144777);
            uint value2 = s + 2246822519u;
            uint value3 = s;
            uint value4 = s - 2654435761u;
            value = Sub(value, (uint)b);
            value2 = Sub(value2, (uint)c);
            value3 = Sub(value3, (uint)d);
            value4 = Sub(value4, 0);
            uint num3 = Rot(value, 1) + Rot(value2, 7) + Rot(value3, 12) + Rot(value4, 18) + 16;
            uint num4 = (num3 ^ (num3 >> 15)) * 2246822519u;
            uint num5 = (num4 ^ (num4 >> 13)) * 3266489917u;
            return num5 ^ (num5 >> 16);
        }

        private static uint Sub(uint value, uint read)
        {
            value += (uint)((int)read * -2048144777);
            return Rot(value, 13) * 2654435761u;
        }

        private static uint Rot(uint value, int count) => (value << count) | (value >> (32 - count));
    }
}
