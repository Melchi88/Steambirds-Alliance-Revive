using SteambirdsShared;

// How the enemy AI treats a dungeon (dungeons.json; Shared\Maps\AiRoomRules.cs). The top-level key applies to every dungeon; an entry's own
// "aiTargetPriority" replaces it for that dungeon. Asked by the enemy update (Enemies.Rules.cs), at most once a second for a run.
public static partial class DungeonCatalog
{
    // The dungeon of this terrain ("DungeonFinalBoss"): does a unit whose AI says which pilot to go for do it?
    public static bool AiTargetPriorityOf(string? type)
    {
        CatalogFile file = Reload();
        Entry? entry = string.IsNullOrWhiteSpace(type)
            ? null
            : file.Dungeons.FirstOrDefault(d => string.Equals(d.Type, type.Trim(), StringComparison.OrdinalIgnoreCase));
        return entry?.AiTargetPriority ?? file.AiTargetPriority;
    }

    // The distance beyond which the units of this dungeon's runs freeze (0 = they never do): its own number, else the top-level one.
    public static float FreezeDistanceOf(string? type)
    {
        CatalogFile file = Reload();
        Entry? entry = string.IsNullOrWhiteSpace(type)
            ? null
            : file.Dungeons.FirstOrDefault(d => string.Equals(d.Type, type.Trim(), StringComparison.OrdinalIgnoreCase));
        return AiRoomRules.ClampFreeze(entry?.FreezeDistance ?? file.FreezeDistance);
    }
}
