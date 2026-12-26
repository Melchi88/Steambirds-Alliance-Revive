using SteambirdsAi;

namespace SteambirdsShared;

// The units of an open-world group that are not enemies of their own but pieces of another unit's formation: the train's cars, the
// snake's segments, the small Disinfectors. A unit with a formation always comes whole, with its pieces, so a spawn never makes them
// loose beside it. The server uses this to build a group (Server\World\WorldServer.Spawning.cs) and to weigh it by frequency, the launcher
// to leave them out of Server > Open world > Enemies of each biome, so the two cannot disagree.
public static class WorldFormationPieces
{
    // formationsOf: the formations a unit is born with (none = it has none). The server asks for the one formation the unit gets, the
    // launcher for every form it may be born as.
    public static HashSet<string> Of(IReadOnlyList<string> leaders, IReadOnlyList<string> members, Func<string, IReadOnlyList<FormationFile>> formationsOf)
    {
        var led = new Dictionary<string, IReadOnlyList<FormationFile>>(StringComparer.OrdinalIgnoreCase);
        foreach (string unit in leaders.Concat(members).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IReadOnlyList<FormationFile> own = formationsOf(unit);
            if (own.Count > 0) led[unit] = own;
        }
        var pieces = led.Values.SelectMany(files => files).SelectMany(file => file.Expand()).Where(slot => !slot.Summoned)
            .SelectMany(slot => slot.Unit.Split('|')).Select(unit => unit.Trim())
            .Where(unit => !led.ContainsKey(unit)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A group with no leader that holds a train's cars is that train: its other units are cars too (the Ghost Train's last one),
        // not escorts.
        if (leaders.Count == 0 && led.Values.SelectMany(files => files).Any(file => file.Expand().Any(slot => !slot.Summoned && slot.Kind == "chain" &&
                slot.Unit.Split('|').Any(unit => members.Contains(unit.Trim(), StringComparer.OrdinalIgnoreCase)))))
            pieces.UnionWith(members.Where(unit => !led.ContainsKey(unit)));
        return pieces;
    }
}
