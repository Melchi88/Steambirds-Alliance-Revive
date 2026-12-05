// Boss arenas of the open world: each world boss lives in its own little region, stamped on the map where it spawns.
//
// What is from the game:
//   - The 'Basic' terrain lists hidden regions next to the twelve zones: ufoboss, solarisboss, sprinklesboss, notraboss,
//     hypnotistboss, pharaohboss, teslahqboss, gargantuaboss, crawlerboss, clockboss, tankboss (and dungeon ones). They have
//     elevation 1000 (the elevation bands never pick them), secondsPerStandardEnemyIn10x10 0 (no random enemies) and their own
//     territoryTiles entry: own continuityGroup (so the client draws a cliff all around), floor, cliff, wall and scatter pieces,
//     fog and light. That is the "hole" with its own look the boss fights of the original game have.
//   - The client's BossSpawnConfig (Assembly-CSharp, the config the original server read) has "boss", "subterritory",
//     "subterritorySize" (an int, 2 by default), "minDistanceBetween" (150 by default), "additionalRadiusToClearNearbySpawning"
//     (a float), "walls" and an ASCII "layout" that WorldLayout.PlaceMap writes on the wall grid ('W' wall, 'o' origin, '.' and
//     '-' cleared). The server put the boss's region under the boss and its wall layout on top. No client code reads
//     subterritorySize: the code that used it ran on the original server only.
// What is rebuilt (the values lived in the 'island' config, which is empty in every client build):
//   - Which region goes with which boss: the hidden region whose name, without "boss", starts the boss's unit name
//     (ufo -> ufoboss, solarissun -> solarisboss, clockboss -> clockboss). The host can name another one per boss.
//   - The shape: a square of whole cells of the subterritory grid (12 units), with its sides along the grid like every cliff of
//     the game (on screen the sides run diagonally). The game gives a whole number for the size, not a radius like its disks and
//     its clear radius, and its ASCII layouts are rectangles, so a block of cells is the closest guess.
//   - The size (bossArenaSize, 36 units = 3 x 3 cells) and the spot: a random place of the boss's own zone, inside it when it
//     fits, at least bossArenaMinDistance from the other arenas.
//   - No wall layout by default (the original ones are lost); the host can draw one per boss with the game's characters.
public static class WorldArenas
{
    // One arena the generator should place: the boss unit, the zone it lives in and the hidden region of the arena.
    public sealed class Request
    {
        public string Unit = "";
        public WorldData.Region Region = null!;
        public WorldData.TileKind Tile = null!;
        // Cells on each side of the square.
        public int Cells;
        public List<string> Layout = new List<string>();
    }

    // One arena on the map: cells A0..A0+Cells-1 and B0..B0+Cells-1 of the grid (tile coordinates of Ground.cs).
    public sealed class Arena
    {
        public string Unit = "";
        public WorldData.Region Region = null!;
        public WorldData.TileKind Tile = null!;
        public int A0, B0, Cells;
        // The center of the square in world units.
        public float X, Y;
        // True when it did not fit inside its zone and took some land of a neighbor.
        public bool Squeezed;

        public float Size => Cells * Ground.CellSize;

        // True when the point is in the square grown by "extra" units on each side.
        public bool Contains(float x, float y, float extra)
        {
            Ground.ToGrid(x, y, out float a, out float b);
            float e = extra / Ground.CellSize;
            return a >= A0 - e && a < A0 + Cells + e && b >= B0 - e && b < B0 + Cells + e;
        }
    }

    // Cells on each side for a size in units (whole cells, 2 to 20).
    public static int CellsFor(float size) => Math.Clamp((int)MathF.Round(size / Ground.CellSize), 2, 20);

    // The hidden region of a boss unit, or null. "chosen" is the host's choice for that boss ("" = the game's, "none" = no arena).
    public static WorldData.TileKind? TileFor(string unit, string chosen)
    {
        if (chosen.Equals("none", StringComparison.OrdinalIgnoreCase)) return null;
        if (chosen.Length > 0) return WorldData.Tiles.TryGetValue(chosen, out WorldData.TileKind? named) ? named : null;
        string lower = unit.ToLowerInvariant();
        WorldData.Region? best = null;
        int bestStem = 0;
        foreach (WorldData.Region region in WorldData.Regions)
        {
            if (region.SortOrder >= 0 || !region.Name.EndsWith("boss", StringComparison.Ordinal)) continue;
            string stem = region.Name.Substring(0, region.Name.Length - 4);
            if (stem.Length < 3 || !lower.StartsWith(stem, StringComparison.Ordinal) || stem.Length <= bestStem) continue;
            best = region;
            bestStem = stem.Length;
        }
        return best?.Tile;
    }

    // The arenas to place: every boss each zone keeps (WorldEnemyLists.Minimums) that has a boss region.
    public static List<Request> Requests(WorldSettings settings)
    {
        var list = new List<Request>();
        if (!settings.BossArenas) return list;
        foreach (WorldData.Region region in WorldData.Regions.Where(r => r.SortOrder >= 0))
        {
            var bosses = new HashSet<string>(WorldEnemyPools.BossChoicesFor(region).Select(b => b.Name), StringComparer.OrdinalIgnoreCase);
            string hostBoss = WorldEnemyLists.Of(region.Name)?.Boss ?? "";
            if (hostBoss.Length > 0) bosses.Add(hostBoss);
            foreach ((string unit, int _) in WorldEnemyLists.Minimums(region.Name))
            {
                if (!bosses.Contains(unit)) continue;
                settings.BossArenaBosses.TryGetValue(unit, out WorldSettings.ArenaSettings? own);
                WorldData.TileKind? tile = TileFor(unit, own?.Tile?.Trim() ?? "");
                if (tile == null) continue;
                list.Add(new Request
                {
                    Unit = unit,
                    Region = region,
                    Tile = tile,
                    Cells = CellsFor(own != null && own.Size > 0 ? own.Size : settings.BossArenaSize),
                    Layout = own?.Layout ?? new List<string>()
                });
            }
        }
        return list;
    }

    // Places the arenas and paints their region on the map (before the canyons and walls). Cells of an arena take the boss's
    // tile kind but stay in the boss's zone, so the zone name, the level and the enemy lists do not change inside.
    public static void Stamp(WorldMap map, IReadOnlyList<Request> requests, float[,] cx, float[,] cy, float landLimit, int seed,
        float spawnX, float spawnY, float safeRadius, float minDistance)
    {
        foreach (Request request in requests)
        {
            int n = request.Cells;
            int back = (n - 1) / 2;
            float halfDiagonal = n * Ground.CellSize * 0.7072f;
            // Candidates: the lowest corner (A0, B0) of a square whose middle cell is a cell of the zone.
            var candidates = new List<(int A0, int B0, float X, float Y)>();
            for (int i = 0; i < map.Cells; i++)
            {
                for (int j = 0; j < map.Cells; j++)
                {
                    if (map.RegionAt[i, j] != request.Region || !map.InWorld[i, j]) continue;
                    int a0 = i - map.Half - back, b0 = j - map.Half - back;
                    Ground.ToWorld(a0 + n / 2f, b0 + n / 2f, out float x, out float y);
                    if (Length(x, y) > landLimit - halfDiagonal) continue;
                    if (Dist(x, y, spawnX, spawnY) < safeRadius + halfDiagonal + Ground.CellSize) continue;
                    candidates.Add((a0, b0, x, y));
                }
            }
            if (candidates.Count == 0) continue;
            var rng = new Random(WorldGenerator.Mix(seed ^ 0x0a7e, Hash(request.Unit), Hash(request.Region.Name)));
            for (int k = candidates.Count - 1; k > 0; k--)
            {
                int r = rng.Next(k + 1);
                (candidates[k], candidates[r]) = (candidates[r], candidates[k]);
            }

            // First a spot fully inside the zone (with a cell of the zone all around) and far from the other arenas; then one that is
            // mostly inside the zone and only clear of the other arenas.
            (int A0, int B0, float X, float Y)? spot = null;
            bool squeezed = false;
            foreach (var c in candidates)
            {
                if (!FarFromOthers(map, c.X, c.Y, n, minDistance)) continue;
                if (InsideFraction(map, request.Region, cx, cy, c.A0 - 1, c.B0 - 1, n + 2, landLimit) < 1f) continue;
                spot = c;
                break;
            }
            if (spot == null)
            {
                float best = 0.6f;
                foreach (var c in candidates)
                {
                    if (!FarFromOthers(map, c.X, c.Y, n, 0f)) continue;
                    float inside = InsideFraction(map, request.Region, cx, cy, c.A0, c.B0, n, landLimit);
                    if (inside <= best) continue;
                    best = inside;
                    spot = c;
                    if (inside >= 0.95f) break;
                }
                squeezed = true;
            }
            if (spot == null) continue;

            var arena = new Arena
            {
                Unit = request.Unit,
                Region = request.Region,
                Tile = request.Tile,
                A0 = spot.Value.A0,
                B0 = spot.Value.B0,
                Cells = n,
                X = spot.Value.X,
                Y = spot.Value.Y,
                Squeezed = squeezed
            };
            ForEachCell(map, arena.A0, arena.B0, n, (i, j) =>
            {
                if (!map.InWorld[i, j] || Length(cx[i, j], cy[i, j]) > landLimit) return;
                map.Kind[i, j] = arena.Tile;
                map.RegionAt[i, j] = arena.Region;
            });
            map.Arenas.Add(arena);
            map.ArenaLayouts[arena] = request.Layout;
        }
    }

    // The host's wall layouts, after the wall strips: one character per wall sub-cell (3 units), rows go along +b, columns along
    // +a of the client's grid (the same axes as the map editor's floor). 'W' = wall, 'o' = the arena's center (the middle of the
    // drawing when there is none), a space keeps what is there, any other character clears the wall (like '.' and '-' of the game).
    public static void PlaceLayouts(WorldMap map)
    {
        foreach (Arena arena in map.Arenas)
        {
            if (!map.ArenaLayouts.TryGetValue(arena, out List<string>? rows) || rows.Count == 0) continue;
            int originRow = rows.Count / 2, originColumn = rows.Max(r => r.Length) / 2;
            for (int r = 0; r < rows.Count; r++)
            {
                int c = rows[r].IndexOf('o');
                if (c < 0) continue;
                originRow = r;
                originColumn = c;
                break;
            }
            (int si0, int sj0) = WorldMap.SubCellOf(arena.X, arena.Y);
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < rows[r].Length; c++)
                {
                    char ch = rows[r][c];
                    if (ch == ' ') continue;
                    var cell = (si0 + c - originColumn, sj0 + r - originRow);
                    if (ch == 'W' || ch == 'w') map.Walls.Add(cell);
                    else map.Walls.Remove(cell);
                }
            }
        }
    }

    // The arena a point is in (or within "extra" units of its sides), or null.
    public static Arena? At(WorldMap map, float x, float y, float extra = 0f)
    {
        foreach (Arena arena in map.Arenas)
        {
            if (arena.Contains(x, y, extra)) return arena;
        }
        return null;
    }

    private static bool FarFromOthers(WorldMap map, float x, float y, int cells, float minDistance)
    {
        foreach (Arena other in map.Arenas)
        {
            // Half diagonals of both squares and two cells between them, or the host's distance when larger.
            float need = Math.Max(minDistance, (cells + other.Cells) * Ground.CellSize * 0.7072f + 2f * Ground.CellSize);
            if (Dist(x, y, other.X, other.Y) < need) return false;
        }
        return true;
    }

    // Share of the cells of the square that are of the zone; 0 when a cell of it is past the land or the world.
    private static float InsideFraction(WorldMap map, WorldData.Region region, float[,] cx, float[,] cy, int a0, int b0, int n, float landLimit)
    {
        int total = 0, inside = 0;
        bool broken = false;
        for (int a = a0; a < a0 + n; a++)
        {
            for (int b = b0; b < b0 + n; b++)
            {
                total++;
                if (!map.InGrid(a, b))
                {
                    broken = true;
                    continue;
                }
                int i = a + map.Half, j = b + map.Half;
                if (!map.InWorld[i, j] || Length(cx[i, j], cy[i, j]) > landLimit) broken = true;
                else if (map.RegionAt[i, j] == region) inside++;
            }
        }
        return broken || total == 0 ? 0f : inside / (float)total;
    }

    // Every cell (array indexes) of the square.
    private static void ForEachCell(WorldMap map, int a0, int b0, int n, Action<int, int> action)
    {
        for (int a = a0; a < a0 + n; a++)
        {
            for (int b = b0; b < b0 + n; b++)
            {
                if (map.InGrid(a, b)) action(a + map.Half, b + map.Half);
            }
        }
    }

    // A hash that is the same on every run (string.GetHashCode is not).
    private static int Hash(string text)
    {
        unchecked
        {
            int h = (int)2166136261;
            foreach (char ch in text.ToLowerInvariant()) h = (h ^ ch) * 16777619;
            return h;
        }
    }

    private static float Length(float x, float y) => MathF.Sqrt(x * x + y * y);

    private static float Dist(float x0, float y0, float x1, float y1)
    {
        float dx = x1 - x0, dy = y1 - y0;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
