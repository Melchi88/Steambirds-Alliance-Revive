using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Editor;

// One territory of the game as the map editor offers it: what the player calls a "terrain" (its palette, its floor, its walls) with its
// number and the places the game uses it.
internal sealed class TerrainRow
{
    public GameConfig.WorldTile Tile { get; init; } = null!;

    public int Number => Tile.Id;
    public string Name => Tile.Name;

    // What the game's texts call the zone ("Iron Lair"); empty when they have none or it is the name.
    public string Zone { get; init; } = "";

    // The tag of the floor pieces ("ruins"), empty for a territory that has no floor (the Combat Sim, the Nexus walls).
    public string FloorTag => Tile.HasFloor ? Tile.GroundTag : "";
    public string WallTag => Tile.WallTag;

    // Where the game uses it, in words ("Dungeon: Iron Lair (DungeonSneezy)", "Open world, boss region").
    public string UsedBy { get; init; } = "";

    // The client terrains (a map's "terrain": music and sky) that list this territory.
    public string[] ClientTerrains { get; init; } = Array.Empty<string>();

    public bool InWorld { get; init; }
    public bool InWorldBoss { get; init; }
    public bool InDungeon { get; init; }
    public bool InNexus { get; init; }
    public bool InCombatSim { get; init; }
    public bool InTutorial { get; init; }
    public bool Unused => !InWorld && !InDungeon && !InNexus && !InCombatSim && !InTutorial;

    // Everything a search can match, lower case.
    public string Search { get; init; } = "";
}

// The terrains and territories the map editor lists, each with its number and where it comes from.
//
//   - A territory is the number of a map's "territory" (the game's "territoryTiles"): its floor pieces, its walls, its light, its fog
//     and its colors. A tile of a map has one territory, and the floor and the walls of that tile follow it. The editor calls it the
//     map's terrain, because that is what picking it decides.
//   - A client terrain is the "terrain" of a map (what the client takes the music and the sky from): "DungeonSneezy", "Basic" (the
//     open world), "Nexus". The game's "territories" file lists them, each with the territories it is made of.
//
// Where a territory comes from is read from the game's terrains (which of them list it), plus the editor's own table of the dungeons
// (Territories.cs), so a territory that no terrain lists says so ("dungeon_2": ruins floor with military walls, listed by nobody).
internal static class TerrainCatalog
{
    private const string OpenWorld = "Basic";

    private static IReadOnlyList<GameConfig.Terrain>? builtFromTerrains;
    private static IReadOnlyList<GameConfig.WorldTile>? builtFromTiles;
    private static List<TerrainRow> rows = new List<TerrainRow>();
    private static List<(string Name, string Label)> clientTerrains = new List<(string, string)>();

    // False without the game's data (no configBinary): the editor cannot list the territories.
    public static bool HasGameData => EditorAssets.TerritoryTiles.Count > 0;

    // Every territory, by number.
    public static IReadOnlyList<TerrainRow> Rows
    {
        get
        {
            Build();
            return rows;
        }
    }

    public static TerrainRow? RowOf(int territory)
    {
        Build();
        return rows.FirstOrDefault(r => r.Number == territory);
    }

    // The distinct floor tags and wall tags of the rows, with how many rows use each (for the filters of the picker).
    public static IReadOnlyList<(string Tag, int Count)> FloorTags() => Count(Rows.Select(r => r.FloorTag));
    public static IReadOnlyList<(string Tag, int Count)> WallTags() => Count(Rows.Select(r => r.WallTag));

    private static IReadOnlyList<(string Tag, int Count)> Count(IEnumerable<string> tags) =>
        tags.Where(t => t.Length > 0)
            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.Count()))
            .OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // ------------------------------------------------------------------ the client terrain (music and sky)

    public static IEnumerable<string> ClientTerrainNames()
    {
        Build();
        return clientTerrains.Select(t => t.Name).ToList();
    }

    // "DungeonSneezy  ·  Iron Lair"
    public static string ClientTerrainLabel(string name)
    {
        Build();
        foreach ((string terrain, string label) in clientTerrains)
            if (terrain.Equals(name, StringComparison.OrdinalIgnoreCase)) return label;
        return name;
    }

    // ------------------------------------------------------------------ picking one

    // The client terrain a territory belongs to, when it belongs to exactly one that is not the open world: picking the territory
    // then also gives the map that terrain's music and sky. Null when the map's terrain should stay (it is one of the terrains that
    // list the territory, or the territory is listed by none or by several).
    public static string? TerrainFollowing(TerrainRow row, string current)
    {
        string[] own = row.ClientTerrains.Where(t => !IsWorld(t)).ToArray();
        if (own.Length == 0) return null;
        if (own.Contains(current, StringComparer.OrdinalIgnoreCase)) return null;
        return own.Length == 1 ? own[0] : null;
    }

    // Gives the map this terrain: its territory (palette, light, fog, walls), the music and sky when the territory is tied to one, and
    // the floor pieces of its ground with the game's own frequencies. Whatever mixed other walls in, or set a world floor that would
    // win over the pieces, goes away. The caller makes the undo point first.
    public static void Apply(MapDocument document, TerrainRow row)
    {
        document.Territory = row.Number;
        string? terrain = TerrainFollowing(row, document.Terrain);
        if (terrain != null) document.Terrain = terrain;

        JsonObject floor = document.FloorJson;
        floor.Remove("wallSets");
        floor.Remove("worldTile");
        floor.Remove("scatterChance");
        floor.Remove("scatterSeed");
        FloorPieceSettings.UseGameFloor(floor, row.Tile);
    }

    private static bool IsWorld(string terrain)
    {
        foreach (GameConfig.Terrain found in EditorAssets.Terrains)
            if (found.Name.Equals(terrain, StringComparison.OrdinalIgnoreCase)) return found.Role == "World";
        return terrain.Equals(OpenWorld, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ building

    private sealed class Origin
    {
        public bool World;
        public bool Hidden;
        public readonly List<string> Dungeons = new List<string>();
        public readonly List<string> Terrains = new List<string>();
        public bool Nexus;
        public bool CombatSim;
        public bool Tutorial;

        public string Text()
        {
            var parts = new List<string>();
            if (World) parts.Add(Hidden ? L.T("Open world, boss region") : L.T("Open world"));
            if (Nexus) parts.Add(L.T("Rebel City (Nexus)"));
            if (Dungeons.Count > 0)
            {
                string names = string.Join(", ", Dungeons.Take(2));
                if (Dungeons.Count > 2) names += L.F(" +{0}", Dungeons.Count - 2);
                parts.Add(L.F("Dungeon: {0}", names));
            }
            if (CombatSim) parts.Add(L.T("Combat Sim"));
            if (Tutorial) parts.Add(L.T("Tutorial"));
            return parts.Count == 0 ? L.T("Not used by any terrain") : string.Join("; ", parts);
        }
    }

    private static void Build()
    {
        if (ReferenceEquals(builtFromTerrains, EditorAssets.Terrains) && ReferenceEquals(builtFromTiles, EditorAssets.TerritoryTiles)) return;
        builtFromTerrains = EditorAssets.Terrains;
        builtFromTiles = EditorAssets.TerritoryTiles;

        var origins = new Dictionary<int, Origin>();
        var terrains = new List<(string Name, string Label, string Role)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (GameConfig.Terrain terrain in EditorAssets.Terrains)
        {
            seen.Add(terrain.Name);
            TerritoryInfo? known = Territories.ForTerrain(terrain.Name);
            string dungeon = terrain.DisplayName.Length > 0 ? terrain.DisplayName : known?.Label ?? "";
            Notice(origins, terrain, dungeon);
            terrains.Add((terrain.Name, dungeon.Length > 0 && terrain.Role != "World" ? terrain.Name + "  ·  " + dungeon : terrain.Name, terrain.Role));
        }

        // The dungeons the editor knows even when the game's list has no such name (or when there is no game data at all).
        foreach (TerritoryInfo info in Territories.Dungeons)
        {
            if (!seen.Add(info.Terrain)) continue;
            terrains.Add((info.Terrain, info.Terrain + "  ·  " + info.Label, "Dungeon"));
        }
        if (seen.Add("Nexus")) terrains.Add(("Nexus", "Nexus", "Nexus"));

        // The editor's table says which dungeon each territory was rebuilt for, also when no terrain of the game lists it.
        foreach (TerritoryInfo info in Territories.Dungeons)
        {
            Origin origin = OriginFor(origins, info.Territory);
            if (!origin.Dungeons.Any(d => d.StartsWith(info.Label, StringComparison.OrdinalIgnoreCase))) origin.Dungeons.Add(info.Label + " (" + info.Terrain + ")");
            if (!origin.Terrains.Contains(info.Terrain, StringComparer.OrdinalIgnoreCase)) origin.Terrains.Add(info.Terrain);
        }

        var made = new List<TerrainRow>();
        foreach (GameConfig.WorldTile tile in EditorAssets.TerritoryTiles)
        {
            origins.TryGetValue(tile.Id, out Origin? origin);
            string zone = tile.ZoneName.Length > 0 && !tile.ZoneName.Equals(tile.Name, StringComparison.OrdinalIgnoreCase) ? tile.ZoneName : "";
            string used = (origin ?? new Origin()).Text();
            made.Add(new TerrainRow
            {
                Tile = tile,
                Zone = zone,
                UsedBy = used,
                ClientTerrains = origin?.Terrains.ToArray() ?? Array.Empty<string>(),
                InWorld = origin?.World ?? false,
                InWorldBoss = origin?.Hidden ?? false,
                InDungeon = origin != null && origin.Dungeons.Count > 0,
                InNexus = origin?.Nexus ?? false,
                InCombatSim = origin?.CombatSim ?? false,
                InTutorial = origin?.Tutorial ?? false,
                Search = (tile.Id + " " + tile.Name + " " + zone + " " + (tile.HasFloor ? tile.GroundTag : "") + " " + tile.WallTag + " " + used +
                          " " + string.Join(" ", origin?.Terrains ?? new List<string>())).ToLowerInvariant()
            });
        }
        rows = made.OrderBy(r => r.Number).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();

        // The music and sky list: the open world last, it is not a place a map can sit in.
        clientTerrains = terrains
            .OrderBy(t => t.Role == "World" ? 1 : 0)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => (t.Name, t.Label))
            .ToList();
    }

    private static Origin OriginFor(Dictionary<int, Origin> origins, int id)
    {
        if (!origins.TryGetValue(id, out Origin? origin))
        {
            origin = new Origin();
            origins[id] = origin;
        }
        return origin;
    }

    // Writes down that this terrain lists these territories.
    private static void Notice(Dictionary<int, Origin> origins, GameConfig.Terrain terrain, string dungeon)
    {
        foreach (string name in terrain.Tiles)
        {
            GameConfig.WorldTile? tile = WorldFloors.FindLook(name);
            if (tile == null) continue;
            Origin origin = OriginFor(origins, tile.Id);
            switch (terrain.Role)
            {
                case "World":
                    origin.World = true;
                    if (terrain.HiddenTiles.Contains(name, StringComparer.OrdinalIgnoreCase)) origin.Hidden = true;
                    break;
                case "Nexus":
                    origin.Nexus = true;
                    origin.Terrains.Add(terrain.Name);
                    break;
                case "CombatSim":
                    origin.CombatSim = true;
                    origin.Terrains.Add(terrain.Name);
                    break;
                case "Tutorial":
                    origin.Tutorial = true;
                    origin.Terrains.Add(terrain.Name);
                    break;
                default:
                {
                    // A dungeon with no name in the game's texts is not named: a test arena is not "a dungeon of the game".
                    string label = dungeon.Length > 0 ? dungeon + " (" + terrain.Name + ")" : terrain.Name;
                    if (!origin.Dungeons.Contains(label)) origin.Dungeons.Add(label);
                    if (!origin.Terrains.Contains(terrain.Name, StringComparer.OrdinalIgnoreCase)) origin.Terrains.Add(terrain.Name);
                    break;
                }
            }
        }
    }
}
