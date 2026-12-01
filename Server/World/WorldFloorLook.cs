// The look of an open-world floor for a map that is not the open world: a dungeon or an arena (an event boss) drawn in the map
// editor can say "floor.worldTile": "<tile kind>" (any entry of the game's territoryTiles: lowlands, highlands3, industrialboss...)
// and gets what the world gives that kind of ground:
//   - the floor pieces: the "<ground tag>_center_NN" pieces of the kind, picked at random by their weight (the world does the
//     same; a dungeon's own floor repeats its pieces in a fixed diagonal pattern);
//   - the scatter: the random rocks, trees, machines... the kind sets on a tile (its scatter tag, probability, scale and rotation).
//     The world only scatters on tiles with no wall, so the walls of the map stay clean;
//   - the territory (light, fog, minimap color, wall art) when the map does not set one: the id of the tile kind.
// Reconstruction note: which tile kind a given original arena used is not in the game's data; the host (or the map maker) picks it.
// The same rolls as WorldGenerator (RollScatter and Pick are shared), seeded from the tile, so the floor is the same every time.
public sealed class WorldFloorLook
{
    // Weighted center pieces of the kind's ground tag.
    private readonly List<WorldData.Asset> centers;

    private WorldFloorLook(WorldData.TileKind kind, List<WorldData.Asset> centers, float scatterChance, int seed)
    {
        Kind = kind;
        this.centers = centers;
        ScatterChance = scatterChance;
        Seed = seed;
    }

    public WorldData.TileKind Kind { get; }

    // Chance that a tile (with no wall) gets one scatter piece; 0 = none.
    public float ScatterChance { get; }

    public int Seed { get; }

    // The look of a tile kind. Null (with the reason) when the kind does not exist or has no floor pieces (nexus, overworld...).
    // "chance" replaces the kind's own scatter probability when it has a value.
    public static WorldFloorLook? Create(string tileName, float? chance, int seed, out string problem)
    {
        problem = "";
        if (!WorldData.Tiles.TryGetValue(tileName, out WorldData.TileKind? kind))
        {
            problem = "the game has no tile kind '" + tileName + "'";
            return null;
        }
        List<WorldData.Asset>? list = WorldData.Bottom(kind.Ground, WorldData.PieceCenter);
        if (list == null || list.Count == 0)
        {
            problem = "the tile kind '" + tileName + "' has no floor pieces (ground tag '" + kind.Ground + "')";
            return null;
        }
        bool canScatter = kind.Scatter != "_none_" && WorldData.Scatters(kind.Scatter)?.Count > 0;
        float scatter = canScatter ? Math.Clamp(chance ?? kind.ScatterProbability, 0f, 1f) : 0f;
        return new WorldFloorLook(kind, list, scatter, seed);
    }

    // The floor piece of the slot (k, l) of tile (a, b): the same slot always gets the same piece.
    public ushort Piece(int a, int b, int k, int l)
    {
        var rng = new Random(WorldGenerator.Mix(Seed ^ 0x51ed, a * 2 + k, b * 2 + l));
        return Pick(centers, rng).Id;
    }

    // The scatter piece of tile (a, b), or null. The caller asks only for tiles with no wall.
    public WorldMap.Placement? Scatter(int a, int b)
    {
        if (ScatterChance <= 0f) return null;
        var rng = new Random(WorldGenerator.Mix(Seed ^ 0x7a31, a, b));
        return RollScatter(Kind, ScatterChance, rng);
    }

    // One scatter piece with the chance "chance" (WorldLayout: groundScatterProbability, the kind's scatter tag, scale and rotation).
    // The random numbers are used in the same order for the world and for a map with a world floor.
    internal static WorldMap.Placement? RollScatter(WorldData.TileKind kind, float chance, Random rng)
    {
        if (!(rng.NextDouble() < chance) || kind.Scatter == "_none_") return null;
        List<WorldData.Asset>? list = WorldData.Scatters(kind.Scatter);
        if (list == null || list.Count == 0) return null;

        WorldData.Asset asset = Pick(list, rng);
        (float Min, float Max) rotation = asset.Rotation ?? (kind.RotationMin, kind.RotationMax);
        (float Min, float Max) scale = asset.Scale ?? (kind.ScaleMin, kind.ScaleMax);
        float flipX = asset.CanFlipX && rng.Next(2) == 0 ? -1f : 1f;
        float flipY = asset.CanFlipY && rng.Next(2) == 0 ? -1f : 1f;
        float size = scale.Min + (scale.Max - scale.Min) * (float)rng.NextDouble();
        return new WorldMap.Placement
        {
            Id = asset.Id,
            X = 1f + (float)rng.NextDouble() - 0.5f,
            Y = 1f + (float)rng.NextDouble() - 0.5f,
            Rotation = rotation.Min + (rotation.Max - rotation.Min) * (float)rng.NextDouble(),
            ScaleX = flipX * size,
            ScaleY = flipY * size
        };
    }

    // A piece by weight (GroundAssetContainer: a piece with a bigger weight comes up more often).
    internal static WorldData.Asset Pick(List<WorldData.Asset> list, Random rng)
    {
        if (list.Count == 1) return list[0];
        float total = 0f;
        foreach (WorldData.Asset a in list) total += Math.Max(0f, a.Weight);
        if (total <= 0f) return list[rng.Next(list.Count)];
        float roll = (float)rng.NextDouble() * total;
        foreach (WorldData.Asset a in list)
        {
            roll -= Math.Max(0f, a.Weight);
            if (roll <= 0f) return a;
        }
        return list[list.Count - 1];
    }
}
