namespace SteambirdsShared;

// How many of a unit a biome of the open world keeps alive while a player is nearby.
//
// The host edits the number per unit (world-enemies.json, "minimum"). A unit with no entry uses the built-in count below.
// City Ruins (beach) keeps two Five Stars and two trains. Every other boss of a biome stays at BossDefault.
// Wait time for spawn is seconds after a death before the next one appears: BossWaitSeconds for a boss, 0 for the
// Five Star and the train. The host edits both in the launcher. The server and the launcher both read this.
public static class WorldBiomeMinimum
{
    // The most a host can ask one biome to keep of one unit.
    public const int Max = 8;

    // Every boss of a biome that has no built-in count above. The host's 0 turns it off.
    public const int BossDefault = 1;

    // Seconds a boss waits after it dies before another is spawned. The Five Star and the train stay at 0.
    public const int BossWaitSeconds = 120;

    // The longest wait the host can type (one hour).
    public const int MaxWait = 3600;

    private static readonly (string Region, string Unit, int Count)[] BuiltIn =
    {
        ("beach", "fivestarleader", 2),
        ("beach", "trainA01", 2)
    };

    // The built-in count of a unit in a biome (0 = the biome does not keep it).
    public static int BuiltInCount(string region, string unit)
    {
        foreach ((string builtRegion, string builtUnit, int count) in BuiltIn)
        {
            if (builtRegion.Equals(region, StringComparison.OrdinalIgnoreCase) &&
                builtUnit.Equals(unit, StringComparison.OrdinalIgnoreCase))
                return count;
        }
        return 0;
    }

    // Every built-in minimum of a biome.
    public static IEnumerable<(string Unit, int Count)> BuiltInOf(string region)
    {
        foreach ((string builtRegion, string unit, int count) in BuiltIn)
        {
            if (builtRegion.Equals(region, StringComparison.OrdinalIgnoreCase) && count > 0)
                yield return (unit, count);
        }
    }

    // The count that applies: the host's number when the file names the unit (0 included), otherwise the built-in one,
    // otherwise one when the unit is a boss of that biome.
    public static int Resolve(string region, string unit, IReadOnlyDictionary<string, int>? host, bool bossOfBiome = false)
    {
        if (host != null)
        {
            foreach (KeyValuePair<string, int> pair in host)
            {
                if (pair.Key.Equals(unit, StringComparison.OrdinalIgnoreCase))
                    return Math.Clamp(pair.Value, 0, Max);
            }
        }
        int builtIn = BuiltInCount(region, unit);
        if (builtIn > 0) return Math.Clamp(builtIn, 0, Max);
        return bossOfBiome ? BossDefault : 0;
    }

    // The Five Star and the train are replaced at once. Every other boss waits BossWaitSeconds. The host's number wins, 0 included.
    public static int ResolveWait(string unit, IReadOnlyDictionary<string, int>? host, bool bossOfBiome = false)
    {
        if (host != null)
        {
            foreach (KeyValuePair<string, int> pair in host)
            {
                if (pair.Key.Equals(unit, StringComparison.OrdinalIgnoreCase))
                    return Math.Clamp(pair.Value, 0, MaxWait);
            }
        }
        if (ReturnsAtOnce(unit)) return 0;
        return bossOfBiome ? BossWaitSeconds : 0;
    }

    // fivestarleader and trainA01: the weak bosses of City Ruins. Their wait stays 0 unless the host types another.
    public static bool ReturnsAtOnce(string unit)
    {
        return unit.Equals("fivestarleader", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("trainA01", StringComparison.OrdinalIgnoreCase);
    }
}
