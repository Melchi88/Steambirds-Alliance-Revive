// Builds the map of the open world from a seed.
//
// Reconstruction: the client brings the WorldLayout data structure and the tables (regions by elevation, disk sizes, canyon
// groups, ground pieces), but the program that filled the map ran on the original server and is in no client build. What is
// rebuilt here follows those tables:
//   1. Elevation falls with the distance from the center (originElevation, distancePerElevation); each elevation band of the
//      'Basic' terrain is a region (beach in the center, then lowlands, midlands, highlands, mountains outwards).
//   2. Land: with the "rings" layout (default) every cell takes the band of its elevation (WorldRings); with "original" the zones
//      of the Sergeant's map (WorldZones); with "random" land is made of overlapping disks (minDiskRadius .. maxDiskRadius, overlap up to maxAllowedOverlapOnSubterritory); each
//      disk is a variant of the region at its center. Around the center there is always a beach (islandRequiredPreTerritories).
//   2b. Boss arenas: the hidden boss region of each boss a zone keeps, stamped as a disk inside that zone (WorldArenas).
//   3. MakeWideCanyons and the edge clip of the client's WorldLayout: a canyon floor cell between regions of different groups.
//   4. Walls: short strips inside each region (wallPlacement 'strip' of the region).
//   5. The floor pieces of every cell, chosen like WorldLayout.PlaceGroundAssetsForCell (cliff pieces where the continuity
//      group changes, scatter and fence pieces).
public static class WorldGenerator
{
    private sealed class Disk
    {
        public float X, Y, R;
        public WorldData.Region Region = null!;
    }

    // The client's PerimeterNeighbors (x, y) in tile steps.
    private static readonly (int Dx, int Dy)[] Perimeter =
    {
        (0, -1), (-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1)
    };

    private static readonly (int Di, int Dj)[] Neighbor4 = { (0, 1), (1, 0), (0, -1), (-1, 0) };

    // floors: the pieces of every cell. The launcher's preview (WorldPreview) draws only the regions, so it skips them.
    // Walls stay: spawn sites refuse a cell that has one (WorldMap.IsOpenLand).
    public static WorldMap Build(int seed, float sizeScale, float biomeScale, string layout, float landFraction, float spawnX, float spawnY, float spawnRotation, float safeRadius,
        IReadOnlyList<WorldArenas.Request> arenas, float arenaMinDistance, Action<string, string> log, IReadOnlyDictionary<string, float>? biomeSizes = null, bool floors = true,
        float wallDensity = SteambirdsShared.WorldTerritoryRules.WallDensityDefault)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        float worldRadius = WorldMap.RadiusFor(sizeScale);
        float landLimit = worldRadius - 36f;
        float diskMin = WorldData.MinDiskRadius * biomeScale;
        float diskMax = WorldData.MaxDiskRadius * biomeScale;
        var map = new WorldMap(worldRadius) { Seed = seed, SpawnX = spawnX, SpawnY = spawnY, SpawnRotation = spawnRotation };
        map.UnitsPerElevation = WorldData.DistancePerElevation * sizeScale;
        var rng = new Random(seed);
        // "rings" (default): concentric rings by elevation (WorldRings); "original": the zones placed like the Sergeant's map
        // (WorldZones); anything else: islands made of random disks.
        bool rings = string.Equals(layout, "rings", StringComparison.OrdinalIgnoreCase) && WorldRings.Usable();
        bool original = !rings && string.Equals(layout, "original", StringComparison.OrdinalIgnoreCase) && WorldZones.Usable();
        bool customBands = !SteambirdsShared.WorldBiomeScales.IsDefault(biomeSizes);
        float[] bandOuter = customBands ? WorldBiomeSizes.OuterRadii(landLimit, biomeSizes) : Array.Empty<float>();
        if (customBands) log("WORLD", "[world] biome sizes " + SteambirdsShared.WorldBiomeScales.Signature(biomeSizes));

        // Center and mask of every cell.
        var cx = new float[map.Cells, map.Cells];
        var cy = new float[map.Cells, map.Cells];
        var reach = new float[map.Cells, map.Cells];
        int landable = 0;
        for (int i = 0; i < map.Cells; i++)
        {
            for (int j = 0; j < map.Cells; j++)
            {
                WorldMap.CenterOf(i - map.Half, j - map.Half, out float x, out float y);
                cx[i, j] = x;
                cy[i, j] = y;
                reach[i, j] = MathF.Sqrt(x * x + y * y);
                map.InWorld[i, j] = reach[i, j] <= worldRadius - 6f;
                map.Kind[i, j] = WorldData.Water;
                if (reach[i, j] <= landLimit) landable++;
            }
        }

        // ---- 1 and 2: disks of land
        var disks = new List<Disk>();
        var owner = new Disk?[map.Cells, map.Cells];
        var ownerScore = new float[map.Cells, map.Cells];
        for (int i = 0; i < map.Cells; i++)
        {
            for (int j = 0; j < map.Cells; j++) ownerScore[i, j] = float.MaxValue;
        }
        int land = 0;

        void Apply(Disk disk)
        {
            disks.Add(disk);
            ForEachCellNear(map, disk.X, disk.Y, disk.R, (i, j) =>
            {
                if (reach[i, j] > landLimit) return;
                float score = Dist(cx[i, j], cy[i, j], disk.X, disk.Y) / disk.R;
                if (score > 1f) return;
                if (owner[i, j] == null) land++;
                if (score < ownerScore[i, j])
                {
                    owner[i, j] = disk;
                    ownerScore[i, j] = score;
                }
            });
        }

        float Overlap(float x, float y, float r, out int covered)
        {
            int c = 0, already = 0;
            ForEachCellNear(map, x, y, r, (i, j) =>
            {
                if (reach[i, j] > landLimit || Dist(cx[i, j], cy[i, j], x, y) > r) return;
                c++;
                if (owner[i, j] != null) already++;
            });
            covered = c;
            return c == 0 ? 1f : already / (float)c;
        }

        WorldData.Region PickRegion(float x, float y)
        {
            float distance = MathF.Sqrt(x * x + y * y);
            List<WorldData.Region> options;
            if (customBands)
            {
                options = WorldBiomeSizes.RegionsOf(WorldBiomeSizes.BandAt(distance, bandOuter));
                if (options.Count == 0) options = WorldData.RegionsAtElevation(WorldData.ElevationAt(distance / sizeScale));
            }
            else
            {
                options = WorldData.RegionsAtElevation(WorldData.ElevationAt(distance / sizeScale));
            }
            if (options.Count == 1) return options[0];
            // The variant (lowlands, lowlands2, lowlands3...) belongs to a big patch of the world, not to each disk, so a
            // biome is one wide region instead of many small ones.
            return options[VariantPatch(seed, x, y, VariantPatchUnits * biomeScale) % options.Count];
        }

        // The beach around the center: a big disk with a ring of smaller ones, all of the required region. It stays inside the
        // elevation band of the beach, so the first lowlands start right after it.
        List<WorldData.Region> beaches = WorldData.LandRegions().Where(r => r.Base == WorldData.RequiredPreTerritory).ToList();
        if (beaches.Count == 0) beaches = WorldData.LandRegions().Take(1).ToList();
        if (!original && !rings)
        {
        float beachBand = (WorldData.OriginElevation - beaches.Min(r => r.MinElevation)) * WorldData.DistancePerElevation * sizeScale;
        if (customBands && bandOuter.Length > 0) beachBand = bandOuter[0];
        float core = Math.Clamp(beachBand * 0.95f, WorldData.MinDiskRadius, diskMax);
        Apply(new Disk { X = 0f, Y = 0f, R = core, Region = beaches[rng.Next(beaches.Count)] });
        for (int k = 0; k < 6; k++)
        {
            double angle = (k * 60.0 + rng.NextDouble() * 24.0) * Math.PI / 180.0;
            float ring = core * 0.8f;
            Apply(new Disk
            {
                X = (float)Math.Sin(angle) * ring,
                Y = (float)Math.Cos(angle) * ring,
                R = core * (0.5f + 0.25f * (float)rng.NextDouble()),
                Region = beaches[rng.Next(beaches.Count)]
            });
        }

        int target = (int)(landable * landFraction);
        int attempts = 0;
        while (land < target && attempts < 80000)
        {
            attempts++;
            double angle = rng.NextDouble() * Math.PI * 2.0;
            float distance = landLimit * MathF.Sqrt((float)rng.NextDouble());
            float x = (float)Math.Sin(angle) * distance;
            float y = (float)Math.Cos(angle) * distance;
            float r = diskMin + (diskMax - diskMin) * (float)rng.NextDouble();
            float overlap = Overlap(x, y, r, out int covered);
            if (covered < 3 || overlap > WorldData.MaxOverlap || covered * (1f - overlap) < 3f) continue;
            Apply(new Disk { X = x, Y = y, R = r, Region = PickRegion(x, y) });
        }
        }

        for (int i = 0; i < map.Cells; i++)
        {
            for (int j = 0; j < map.Cells; j++)
            {
                Disk? d = owner[i, j];
                if (d == null) continue;
                map.Kind[i, j] = d.Region.Tile;
                map.RegionAt[i, j] = d.Region;
            }
        }

        int zonesLand = rings ? WorldRings.Assign(map, cx, cy, landLimit, seed, biomeSizes)
            : original ? WorldZones.Assign(map, cx, cy, landLimit, seed, biomeSizes) : 0;

        // ---- 2b: the boss arenas (the boss's own region stamped where it lives, WorldArenas)
        WorldArenas.Stamp(map, arenas, cx, cy, landLimit, seed, spawnX, spawnY, safeRadius, arenaMinDistance);

        // ---- 3: canyon floor between regions of different groups (WorldLayout.MakeWideCanyons)
        int canyonCells = 0;
        for (int i = 0; i < map.Cells; i++)
        {
            for (int j = 0; j < map.Cells; j++)
            {
                WorldData.TileKind kind = map.Kind[i, j];
                if (kind == WorldData.CanyonFloor || kind.CloseCanyon == "_any_") continue;
                foreach ((int di, int dj) in Neighbor4)
                {
                    int ni = i + di, nj = j + dj;
                    if (ni < 0 || nj < 0 || ni >= map.Cells || nj >= map.Cells) continue;
                    WorldData.TileKind other = map.Kind[ni, nj];
                    if (other == WorldData.CanyonFloor || kind.SameCanyonGroup(other) || other.Id >= kind.Id) continue;
                    int spacing = Math.Max(1, kind.CanyonSpacing);
                    for (int l = 0; l < spacing; l++)
                    {
                        for (int m = 0; m < spacing; m++)
                        {
                            int ci = i + l, cj = j + m;
                            if (ci >= map.Cells || cj >= map.Cells) continue;
                            if (map.Kind[ci, cj] != WorldData.CanyonFloor) canyonCells++;
                            map.Kind[ci, cj] = WorldData.CanyonFloor;
                            map.RegionAt[ci, cj] = null;
                        }
                    }
                }
            }
        }

        // The start is always open beach: the canyon ring never takes the cell the players are born on.
        (int sa, int sb) = WorldMap.TileOf(spawnX, spawnY);
        if (map.InGrid(sa, sb) && map.RegionAt[sa + map.Half, sb + map.Half] == null)
        {
            WorldData.Region start = beaches[0];
            map.Kind[sa + map.Half, sb + map.Half] = start.Tile;
            map.RegionAt[sa + map.Half, sb + map.Half] = start;
        }

        // ---- 4: wall strips
        float clearRadius = Math.Max(36f, safeRadius * 0.5f);
        foreach (WorldData.Region region in WorldData.Regions.Where(r => r.Strip != null))
            PlaceStrips(map, region, region.Strip!, rng, spawnX, spawnY, clearRadius, wallDensity);
        WorldArenas.PlaceLayouts(map);

        // ---- 5: the floor pieces of every cell (the preview of the map does not draw them)
        int missing = 0;
        var missingTags = new HashSet<string>();
        if (floors)
        {
            for (int i = 0; i < map.Cells; i++)
            {
                for (int j = 0; j < map.Cells; j++)
                {
                    if (!map.InWorld[i, j]) continue;
                    map.Tiles.Add(MakeTile(map, i - map.Half, j - map.Half, seed, spawnX, spawnY, ref missing, missingTags));
                }
            }
            map.Tiles.Sort((p, q) => p.Distance.CompareTo(q.Distance));
        }

        int landCells = map.LandCells();
        var byRegion = new Dictionary<string, int>();
        for (int i = 0; i < map.Cells; i++)
        {
            for (int j = 0; j < map.Cells; j++)
            {
                WorldData.Region? r = map.RegionAt[i, j];
                if (r == null || !map.InWorld[i, j]) continue;
                byRegion[r.Base] = byRegion.GetValueOrDefault(r.Base) + 1;
            }
        }
        map.Summary = "seed " + seed + (rings ? ", rings" : original ? ", original zones" : ", random islands") + ", " + map.Tiles.Count + " tiles, " + landCells + " land cells (" +
            string.Join(", ", byRegion.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value)) + "), " + disks.Count +
            " disks, " + canyonCells + " canyon cells, " + map.Walls.Count + " wall sub-cells, " + map.Arenas.Count + " boss arena(s)" +
            (map.Arenas.Count > 0 ? " (" + string.Join(", ", map.Arenas.Select(r => r.Unit + " " + r.Tile.Name + " at " + r.X.ToString("0") + "," + r.Y.ToString("0") +
                (r.Squeezed ? " squeezed" : ""))) + ")" : "") + ", built in " + watch.ElapsedMilliseconds + " ms";
        if (missing > 0)
            log("WORLD", "floor pieces missing for tag(s) " + string.Join(", ", missingTags.Take(8)) + " (" + missing + " slots left empty)");
        return map;
    }

    // ------------------------------------------------------------------ walls

    // wallDensity (world.json): the game's strip distance divided by the root of it, so 1 lays the strips as the game's data says and 0
    // lays none (Shared\Maps\WorldTerritoryRules.cs).
    private static void PlaceStrips(WorldMap map, WorldData.Region region, WorldData.StripRule rule, Random rng,
        float spawnX, float spawnY, float clearRadius, float density)
    {
        int d = SteambirdsShared.WorldTerritoryRules.StripSpacing(rule.Distance, density);
        if (d <= 0) return;
        int limit = map.Half * Ground.WallsPerCell;
        int steps = limit / d + 1;
        var directions = new (int Di, int Dj)[] { (1, 0), (0, 1), (-1, 0), (0, -1) };
        for (int n = -steps; n <= steps; n++)
        {
            for (int m = -steps; m <= steps; m++)
            {
                int si = n * d + rng.Next(d);
                int sj = m * d + rng.Next(d);
                if (rng.NextDouble() < rule.ChanceOfMissing) continue;
                if (!WallAllowed(map, region, si, sj, spawnX, spawnY, clearRadius)) continue;

                int direction = rng.Next(4);
                int length = rng.Next(rule.MinLength, rule.MaxLength + 1);
                int ci = si, cj = sj;
                for (int k = 0; k < length; k++)
                {
                    if (!WallAllowed(map, region, ci, cj, spawnX, spawnY, clearRadius)) break;
                    map.Walls.Add((ci, cj));
                    if (rng.NextDouble() >= rule.Straightness) direction = (direction + (rng.Next(2) == 0 ? 1 : 3)) % 4;
                    ci += directions[direction].Di;
                    cj += directions[direction].Dj;
                }
            }
        }
    }

    // Builds the floor pieces again for the cells of a square (a0, b0, n cells a side) and the ring of cells around it, whose cliff
    // pieces follow their neighbors, after Kind or Walls changed there while the world runs (an event boss arena:
    // WorldServer.EventBosses.cs). Replaces them in map.Tiles and returns them, to be sent to the players (WorldFloor.SendTiles).
    // Same seed and same rolls as the first build, so a square put back as it was is drawn as it was.
    internal static List<WorldMap.Tile> RebuildTiles(WorldMap map, int a0, int b0, int n)
    {
        var wanted = new HashSet<(int, int)>();
        for (int a = a0 - 1; a <= a0 + n; a++)
        {
            for (int b = b0 - 1; b <= b0 + n; b++)
            {
                if (map.InGrid(a, b) && map.InWorld[a + map.Half, b + map.Half]) wanted.Add((a, b));
            }
        }
        var rebuilt = new List<WorldMap.Tile>();
        int missing = 0;
        var missingTags = new HashSet<string>();
        for (int t = 0; t < map.Tiles.Count && wanted.Count > 0; t++)
        {
            WorldMap.Tile old = map.Tiles[t];
            if (!wanted.Remove((old.A, old.B))) continue;
            WorldMap.Tile tile = MakeTile(map, old.A, old.B, map.Seed, map.SpawnX, map.SpawnY, ref missing, missingTags);
            map.Tiles[t] = tile;
            rebuilt.Add(tile);
        }
        return rebuilt;
    }

    private static bool WallAllowed(WorldMap map, WorldData.Region region, int si, int sj, float spawnX, float spawnY, float clearRadius)
    {
        Ground.FloorPlan.Split(si, out int a, out _);
        Ground.FloorPlan.Split(sj, out int b, out _);
        if (!map.InGrid(a, b) || !map.InWorld[a + map.Half, b + map.Half]) return false;
        // Not on a boss arena: its cells keep the zone but have the boss's tile kind.
        if (map.RegionAt[a + map.Half, b + map.Half] != region || map.Kind[a + map.Half, b + map.Half] != region.Tile) return false;
        Ground.ToWorld((si + 0.5f) / Ground.WallsPerCell, (sj + 0.5f) / Ground.WallsPerCell, out float x, out float y);
        return Dist(x, y, spawnX, spawnY) >= clearRadius;
    }

    // ------------------------------------------------------------------ floor pieces (WorldLayout.PlaceGroundAssetsForCell)

    private static WorldMap.Tile MakeTile(WorldMap map, int a, int b, int seed, float spawnX, float spawnY, ref int missing,
        HashSet<string> missingTags)
    {
        WorldData.TileKind kind = map.KindAt(a, b);
        var tile = new WorldMap.Tile { A = a, B = b, Kind = kind };
        WorldMap.CenterOf(a, b, out float x, out float y);
        tile.Distance = Dist(x, y, spawnX, spawnY);

        // Walls of the tile (4 x 4 sub-cells).
        for (int i = 0; i < Ground.WallsPerCell; i++)
        {
            for (int j = 0; j < Ground.WallsPerCell; j++)
            {
                if (!map.Walls.Contains((a * Ground.WallsPerCell + i, b * Ground.WallsPerCell + j))) continue;
                tile.Walls ??= new bool[Ground.WallsPerCell, Ground.WallsPerCell];
                tile.Walls[i, j] = true;
            }
        }
        // A canyon floor has no walls.
        if (kind == WorldData.CanyonFloor) tile.Walls = null;

        var rng = new Random(Mix(seed, a, b));

        var same = new bool[8];
        var fence = new bool[8];
        for (int n = 0; n < 8; n++)
        {
            WorldData.TileKind neighbor = map.KindAt(a + Perimeter[n].Dx, b + Perimeter[n].Dy);
            same[n] = kind.SameContinuity(neighbor);
            fence[n] = ReferenceEquals(kind, neighbor);
        }
        byte[] pieces = FourPieces(same);
        byte[] fencePieces = FourPieces(fence);
        Array.Copy(pieces, tile.Pieces, 4);

        // Slot (j, k) is index 2 * j + k, like groundTileAssets[j, k] of the client.
        for (int j = 0; j < 2; j++)
        {
            for (int k = 0; k < 2; k++)
            {
                int index = 2 * j + k;
                string tag = pieces[index] == WorldData.PieceCenter ? kind.Ground : kind.Cliff;
                List<WorldData.Asset>? list = WorldData.Bottom(tag, pieces[index]);
                if (list == null || list.Count == 0)
                {
                    if (tag != "_none_")
                    {
                        missing++;
                        missingTags.Add(tag + "/" + pieces[index]);
                    }
                    continue;
                }
                WorldData.Asset asset = Pick(list, rng);
                tile.Slots[index] = new WorldMap.Placement { Id = asset.Id, X = j + 0.5f, Y = k + 0.5f };
            }
        }

        if (!string.IsNullOrEmpty(kind.Fence) && kind.Fence != "_none_")
        {
            for (int j = 0; j < 2; j++)
            {
                for (int k = 0; k < 2; k++)
                {
                    byte piece = fencePieces[2 * j + k];
                    if (piece == WorldData.PieceCenter) continue;
                    List<WorldData.Asset>? list = WorldData.Bottom(kind.Fence, piece);
                    if (list == null || list.Count == 0) continue;
                    WorldData.Asset asset = Pick(list, rng);
                    bool flip = asset.CanFlipX && rng.Next(2) == 0;
                    tile.Scatter.Add(new WorldMap.Placement
                    {
                        Id = asset.Id,
                        X = j + 0.5f,
                        Y = k + 0.5f,
                        Rotation = TileRotation(j, k, piece),
                        ScaleX = 1f,
                        ScaleY = flip && piece != WorldData.PieceInside && piece != WorldData.PieceOutside ? -1f : 1f
                    });
                }
            }
        }

        bool allCenter = pieces.All(p => p == WorldData.PieceCenter);
        bool noWalls = tile.Walls == null;
        if (allCenter && noWalls)
        {
            // Shared with the maps that ask for a world floor (WorldFloorLook), same rolls in the same order.
            WorldMap.Placement? scatter = WorldFloorLook.RollScatter(kind, kind.ScatterProbability, rng);
            if (scatter.HasValue) tile.Scatter.Add(scatter.Value);
        }
        return tile;
    }

    // FourPieceTileUtils.FillTileArray: the four pieces of a tile from its eight neighbors.
    private static byte[] FourPieces(bool[] p)
    {
        // Order of the client's array: [0,0], [0,1], [1,0], [1,1] stored as index 2 * j + k.
        byte c00 = Select(p[0], p[1], p[2]);
        byte c01 = Select(p[2], p[3], p[4]);
        byte c11 = Select(p[4], p[5], p[6]);
        byte c10 = Select(p[6], p[7], p[0]);
        return new[] { c00, c01, c10, c11 };
    }

    private static byte Select(bool ls, bool corner, bool rs)
    {
        if (ls && rs) return corner ? WorldData.PieceCenter : WorldData.PieceInside;
        if (ls) return WorldData.PieceSideA;
        if (rs) return WorldData.PieceSideB;
        return WorldData.PieceOutside;
    }

    // FourPieceTileUtils.GetTileRotation.
    private static float TileRotation(int j, int k, byte piece)
    {
        if (piece == WorldData.PieceCenter) return 0f;
        float fromPosition = j == 0 && k == 1 ? -90f : j == 1 && k == 0 ? 90f : j == 1 && k == 1 ? -180f : 0f;
        return fromPosition + (piece == WorldData.PieceSideB ? 90f : 0f);
    }

    private static WorldData.Asset Pick(List<WorldData.Asset> list, Random rng) => WorldFloorLook.Pick(list, rng);

    // ------------------------------------------------------------------ helpers

    // Size of a variant patch of the world, in units, before the biome scale.
    private const float VariantPatchUnits = 110f;

    // Which variant patch a point is in: the nearest of jittered sites, one per square of "spacing" units. Same seed, same patches.
    private static int VariantPatch(int seed, float x, float y, float spacing)
    {
        int cx = (int)MathF.Floor(x / spacing), cy = (int)MathF.Floor(y / spacing);
        float best = float.MaxValue;
        int bestId = 0;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int id = Mix(seed ^ 0x2f6e, cx + dx, cy + dy) & 0x7fffffff;
                float jx = 0.15f + 0.7f * ((id & 0xffff) / 65535f);
                float jy = 0.15f + 0.7f * (((id >> 8) & 0xffff) / 65535f);
                float px = (cx + dx + jx) * spacing, py = (cy + dy + jy) * spacing;
                float d = (px - x) * (px - x) + (py - y) * (py - y);
                if (d < best)
                {
                    best = d;
                    bestId = id;
                }
            }
        }
        return bestId;
    }

    internal static int Mix(int seed, int a, int b)
    {
        unchecked
        {
            int h = seed * 73856093 ^ a * 19349663 ^ b * 83492791;
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            return h;
        }
    }

    private static float Dist(float x0, float y0, float x1, float y1)
    {
        float dx = x1 - x0, dy = y1 - y0;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    // Calls the action for every cell whose center may be within r of the point (a square of cells around it).
    private static void ForEachCellNear(WorldMap map, float x, float y, float r, Action<int, int> action)
    {
        Ground.ToGrid(x, y, out float a, out float b);
        int span = (int)MathF.Ceiling(r / Ground.CellSize * 1.45f) + 2;
        int ca = (int)MathF.Floor(a), cb = (int)MathF.Floor(b);
        for (int i = ca - span; i <= ca + span; i++)
        {
            for (int j = cb - span; j <= cb + span; j++)
            {
                if (!map.InGrid(i, j)) continue;
                action(i + map.Half, j + map.Half);
            }
        }
    }
}
