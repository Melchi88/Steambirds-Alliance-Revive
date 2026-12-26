namespace SteambirdsShared;

// What a unit is in a fight, for Settings > Units: its filter ("Boss", "Miniboss", ...) and the default of the crowd resistance (the ladder
// that makes a unit take less of each hit when many pilots are near it, UnitResistance). Bosses, minibosses and the parts of a boss get the
// original ladder by default; every other unit takes the whole hit whatever the crowd. The host changes any one unit in Settings > Units.
public enum UnitRole
{
    // An armed enemy that is none of the others.
    Common = 0,
    // A minion a boss or a map sends out.
    Spawn = 1,
    // A piece of a boss that is shot at (claws, fists, nodes, turrets).
    BossPart = 2,
    // A unit a map marks "miniboss", and its kin.
    Miniboss = 3,
    // The boss of a fight.
    Boss = 4,
    // Not a fighter: walls, gates, chests, wrecks, shots, mines, markers, spawners, player planes and gear, invisible helpers.
    Other = 5
}

public static class UnitRoles
{
    public readonly record struct Info(UnitRole Role, string Id, string Label, string Help);

    // In the order the filter lists them.
    public static readonly Info[] All =
    {
        new(UnitRole.Boss, "boss", "Boss", "The boss of a fight."),
        new(UnitRole.Miniboss, "miniboss", "Miniboss", "A unit the maps mark as a miniboss, and its kin."),
        new(UnitRole.BossPart, "bossPart", "Boss part", "A piece of a boss that is shot at: claws, fists, nodes, turrets."),
        new(UnitRole.Spawn, "spawn", "Spawn", "A minion a boss or a map sends out."),
        new(UnitRole.Common, "common", "Common", "An ordinary armed enemy."),
        new(UnitRole.Other, "other", "Other", "Not a fighter: walls, chests, wrecks, shots, mines, markers, spawners, planes and gear.")
    };

    public static string IdOf(UnitRole role)
    {
        foreach (Info info in All)
        {
            if (info.Role == role) return info.Id;
        }
        return "common";
    }

    public static string LabelOf(UnitRole role)
    {
        foreach (Info info in All)
        {
            if (info.Role == role) return info.Label;
        }
        return "Common";
    }

    public static bool TryParse(string? id, out UnitRole role)
    {
        foreach (Info info in All)
        {
            if (info.Id.Equals((id ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
            {
                role = info.Role;
                return true;
            }
        }
        role = UnitRole.Common;
        return false;
    }

    // The art of the invisible helpers: the units that only fire a boss's patterns and cannot be shot at.
    public static bool IsInvisibleArt(string? art) => (art ?? "").StartsWith("!EnemyInvisible", StringComparison.OrdinalIgnoreCase);

    // The roles whose units get the original ladder when the host has not set one (and no AI file brings its own).
    public static bool UsesLadder(UnitRole role) => role == UnitRole.Boss || role == UnitRole.Miniboss || role == UnitRole.BossPart;

    // The leftover categories (UnitLeftoverCategories) whose units are not fighters.
    private static readonly HashSet<string> NotFighters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "player_planes", "player_gear", "wrecks", "chests", "walls_gates", "belts", "traps_lasers", "shots", "spawners", "markers", "tests"
    };

    // The role of a unit. wall, player, boss and armed are the flags of units_config.txt (armed = at least one gun with damage); invisible
    // says its art is the invisible one (the helpers that only fire a boss's patterns).
    public static UnitRole Of(string? name, bool wall, bool player, bool boss, bool armed, bool invisible = false)
    {
        string n = (name ?? "").Trim();
        if (n.Length == 0 || player || wall) return UnitRole.Other;
        if (UnitRoleLists.Bosses.Contains(n)) return UnitRole.Boss;
        if (UnitRoleLists.Minibosses.Contains(n)) return UnitRole.Miniboss;
        if (UnitRoleLists.BossParts.Contains(n)) return UnitRole.BossPart;
        if (UnitRoleLists.Spawns.Contains(n)) return UnitRole.Spawn;

        string lower = n.ToLowerInvariant();
        // What a boss leaves behind when it dies (the flag marks a few of them too).
        if (lower.EndsWith("death", StringComparison.Ordinal) || lower.Contains("_death")) return UnitRole.Other;
        if (NotFighters.Contains(UnitLeftoverCategories.Classify(n, wall, player, boss, armed))) return UnitRole.Other;
        if (invisible) return UnitRole.Other;
        if (boss) return UnitRole.Boss;
        return armed ? UnitRole.Common : UnitRole.Other;
    }
}
