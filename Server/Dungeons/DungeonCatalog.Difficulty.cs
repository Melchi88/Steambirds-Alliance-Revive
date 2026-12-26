using SteambirdsShared;

// The difficulty scaling of a dungeon (dungeons.json "difficulty" and the "difficulty" of an entry). The rule is Shared\Maps\DifficultyRules.cs.
public static partial class DungeonCatalog
{
    // What applies to the dungeon of this terrain ("DungeonBomb"): its own settings, else the ones of the whole file. null = no scaling.
    public static DifficultySettings? DifficultyOf(string? type)
    {
        CatalogFile file = Reload();
        Entry? entry = string.IsNullOrWhiteSpace(type)
            ? null
            : file.Dungeons.FirstOrDefault(d => string.Equals(d.Type, type.Trim(), StringComparison.OrdinalIgnoreCase));
        DifficultySettings chosen = DifficultyRules.Fixed(entry?.Difficulty ?? file.Difficulty);
        return DifficultyRules.IsActive(chosen) ? chosen : null;
    }
}
