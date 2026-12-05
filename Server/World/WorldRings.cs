// The "rings" layout of the open world (default since 0.12.0): the zones are concentric rings, the tier going up from the center
// outwards, like the world map of the developers' blog ("Background, Background", 25/12/2016: a "giant pancake" of rings) and the
// game's own numbers.
//
// What is from the game: the 'Basic' terrain gives every region an elevation band (beach 92..100, lowlands 72..92, midlands 51..72,
// highlands 31..51, mountains 18..31, highmountains 0..18) and the elevation falls from originElevation (100) at the center with the
// distance (distancePerElevation). So the beach (City Ruins) is the center and highmountains (Imperial Palace) the outer edge.
// What is rebuilt:
//   - The band widths keep the game's proportions, but the scale is fitted so elevation 0 is the edge of the land, so every band,
//     Imperial Palace included, is on the map. At the default size (sizeScale 1.3333) that is 8.31 units per elevation point,
//     close to the game's 8.575.
//   - The borders between rings wiggle with a smooth noise (the blog's picture has ragged rings).
//   - Which variant of a band a point is (lowlands, lowlands2, lowlands3...) comes from its direction, using the directions of the
//     zones on the Sergeant's map (WorldZones.Original): Mecha Hunting Grounds north, Local Guard Post east, Poison Farms
//     south-west, Graveyard west, Fishing Zone east, Dog Base north and south, Egyptian Dig north-west, Hospital Area south-west,
//     Robot Factory south-east. Each variant takes the sector of the sites closest in angle.
public static class WorldRings
{
    // How much the borders wiggle and the size of one wiggle (fractions of the land radius): a big slow wave and a small fast one.
    private const float WarpAmount = 0.055f;
    private const float WarpSize = 0.15f;
    private const float FineAmount = 0.018f;
    private const float FineSize = 0.045f;
    // Inside this fraction of the land radius the wiggle fades out, so the beach in the center stays round around the spawn.
    private const float CalmCore = 0.2f;
    // How much the borders between variants of one ring swing (degrees) and the size of one swing (fraction of the land radius).
    private const float SectorWobble = 14f;
    private const float SectorWobbleSize = 0.12f;

    // True when every tile kind of the sites exists in the game's data.
    public static bool Usable() => WorldZones.Usable();

    // Gives every cell inside the land limit the ring (and variant) it falls in. Returns the number of cells given.
    public static int Assign(WorldMap map, float[,] cx, float[,] cy, float landLimit, int seed)
    {
        // The scale fitted to the land: OriginElevation at the center, 0 at the land limit.
        map.UnitsPerElevation = Math.Max(1f, landLimit) / WorldData.OriginElevation;
        var sites = WorldZones.Original
            .Select(s => (Region: WorldData.Regions.First(r => r.Name == s.Tile), Angle: Compass(s.U, s.V)))
            .ToArray();
        float amount = landLimit * WarpAmount, size = landLimit * WarpSize;
        float fine = landLimit * FineAmount, fineSize = landLimit * FineSize;
        float wobbleSize = landLimit * SectorWobbleSize;
        int count = 0;
        for (int i = 0; i < map.Cells; i++)
        {
            for (int j = 0; j < map.Cells; j++)
            {
                if (!map.InWorld[i, j]) continue;
                float x = cx[i, j], y = cy[i, j];
                float d = MathF.Sqrt(x * x + y * y);
                if (d > landLimit) continue;
                float calm = Math.Clamp(d / (landLimit * CalmCore), 0f, 1f);
                float px = x + calm * ((WorldZones.Noise(seed, x / size, y / size, 3) - 0.5f) * 2f * amount
                                       + (WorldZones.Noise(seed, x / fineSize, y / fineSize, 5) - 0.5f) * 2f * fine);
                float py = y + calm * ((WorldZones.Noise(seed, x / size, y / size, 4) - 0.5f) * 2f * amount
                                       + (WorldZones.Noise(seed, x / fineSize, y / fineSize, 6) - 0.5f) * 2f * fine);
                float elevation = map.ElevationAt(MathF.Sqrt(px * px + py * py));
                List<WorldData.Region> options = WorldData.RegionsAtElevation(elevation);
                WorldData.Region region = options[0];
                if (options.Count > 1)
                {
                    float angle = Compass(px, py) + (WorldZones.Noise(seed, x / wobbleSize, y / wobbleSize, 7) - 0.5f) * 2f * SectorWobble;
                    float best = float.MaxValue;
                    foreach (var site in sites)
                    {
                        if (!options.Contains(site.Region)) continue;
                        float diff = AngleBetween(angle, site.Angle);
                        if (diff < best)
                        {
                            best = diff;
                            region = site.Region;
                        }
                    }
                }
                map.Kind[i, j] = region.Tile;
                map.RegionAt[i, j] = region;
                count++;
            }
        }
        return count;
    }

    // Compass angle of a direction in degrees: 0 = +Y (north), 90 = +X (east), clockwise.
    private static float Compass(float x, float y)
    {
        float a = MathF.Atan2(x, y) * 180f / MathF.PI;
        return a < 0f ? a + 360f : a;
    }

    private static float AngleBetween(float a, float b)
    {
        float d = MathF.Abs(a - b) % 360f;
        return d > 180f ? 360f - d : d;
    }
}
