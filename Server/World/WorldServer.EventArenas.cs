using Lidgren.Network;

// The arena of an event boss: its own ground painted under it where it appears, while the world runs. It stays after the boss dies or
// leaves (the fight leaves its mark), until the world is built again.
//
// What is from the game: the tile kinds (territoryTiles: floor, cliffs, walls, fog and light of each one) and the client, which puts
// every ClientReceiveTerrainTiles tile over the one it has at that cell, so a part of the floor can be sent again at any time.
// Videos of the original game show Kai (the Kai bounty) fought on ground of its own (teal fog, paved floor, palace cliffs).
// What is rebuilt: which tile each boss had is lost (the 'island' config is empty), so eventBossList names one per boss (arenaTile),
// and the shape is the one of the world boss arenas (WorldArenas): a square of whole 12-unit cells, its side arenaSize (0 = 1.25
// times bossArenaSize). Kai, Jinn and Rei use egyptianboss: every tile of the game was painted in the world and compared with the videos.
//
// How: the cells of the square that are the zone's own ground (not water, a canyon, a boss arena or another event arena) take the
// arena's tile kind and lose their walls; the zone stays (its name, level and enemy lists). The tiles of the square and of the ring
// around it (their cliff pieces follow their neighbors) are built again and sent to every player of the world; a player who comes
// in later gets them with the rest of the floor.
public static partial class WorldServer
{
    private sealed class EventArena
    {
        public string Tile = "";
        public int A0, B0, Cells;
        // The cells painted and the tile kind each one had; the wall sub-cells taken away.
        public readonly List<(int I, int J, WorldData.TileKind Kind)> Painted = new List<(int, int, WorldData.TileKind)>();
        public readonly List<(int Si, int Sj)> Walls = new List<(int, int)>();
    }

    // How much bigger than a world boss arena (bossArenaSize) an event arena is when its entry gives no arenaSize.
    private const float EventArenaScale = 1.25f;

    // Side of an event arena in cells: the entry's arenaSize, else 1.25 times bossArenaSize, to the nearest whole cell (36 units ->
    // 45 -> 4 cells, 48 units).
    private static int EventArenaCells(float size, WorldSettings settings) =>
        WorldArenas.CellsFor(size > 0f ? size : settings.BossArenaSize * EventArenaScale);

    private static EventArena? PaintEventArena(Session s, WorldSettings.EventBossEntry entry, float x, float y, WorldSettings settings,
        Action<string, string> log)
    {
        if (s.Map == null || entry.ArenaTile.Length == 0 || entry.ArenaTile.Equals("none", StringComparison.OrdinalIgnoreCase)) return null;
        if (!WorldData.Tiles.TryGetValue(entry.ArenaTile, out WorldData.TileKind? tile))
        {
            log("WORLD", "[world] event boss " + entry.Boss + ": arenaTile '" + entry.ArenaTile + "' is not a tile of the game's territoryTiles, no arena");
            return null;
        }
        EventArena? arena = PaintArena(s, tile, x, y, EventArenaCells(entry.ArenaSize, settings), out int sent);
        if (arena == null) return null;
        s.EventArenas.Add(arena);
        log("WORLD", "[world] event boss " + entry.Boss + ": arena " + tile.Name + " (" + arena.Cells + " x " + arena.Cells + " cells, " +
            arena.Painted.Count + " painted, " + arena.Walls.Count + " wall sub-cell(s) cleared) at " + x.ToString("0") + ", " + y.ToString("0") +
            ", " + sent + " tile(s) sent; it stays");
        return arena;
    }

    // Paints a square of n cells of this tile kind centered on (x, y) and sends it. Null when no cell there is the zone's own ground.
    private static EventArena? PaintArena(Session s, WorldData.TileKind tile, float x, float y, int n, out int sent)
    {
        sent = 0;
        WorldMap? map = s.Map;
        if (map == null) return null;
        // The square whose middle is nearest the point (with an even side the point is near a corner shared by the middle cells).
        Ground.ToGrid(x, y, out float ga, out float gb);
        var arena = new EventArena { Tile = tile.Name, A0 = (int)MathF.Round(ga - n / 2f), B0 = (int)MathF.Round(gb - n / 2f), Cells = n };
        for (int a = arena.A0; a < arena.A0 + n; a++)
        {
            for (int b = arena.B0; b < arena.B0 + n; b++)
            {
                if (!map.InGrid(a, b)) continue;
                int i = a + map.Half, j = b + map.Half;
                WorldData.Region? region = map.RegionAt[i, j];
                // Only the zone's own ground: never water, a canyon, a world boss arena or another event arena.
                if (!map.InWorld[i, j] || region == null || !ReferenceEquals(map.Kind[i, j], region.Tile)) continue;
                arena.Painted.Add((i, j, map.Kind[i, j]));
                map.Kind[i, j] = tile;
                for (int si = 0; si < Ground.WallsPerCell; si++)
                {
                    for (int sj = 0; sj < Ground.WallsPerCell; sj++)
                    {
                        var cell = (a * Ground.WallsPerCell + si, b * Ground.WallsPerCell + sj);
                        if (map.Walls.Remove(cell)) arena.Walls.Add(cell);
                    }
                }
            }
        }
        if (arena.Painted.Count == 0) return null;
        sent = SendEventArenaTiles(s, map, arena);
        return arena;
    }

    // Builds the tiles of the square and its ring again and sends them to every player of the world. Returns how many.
    private static int SendEventArenaTiles(Session s, WorldMap map, EventArena arena)
    {
        List<WorldMap.Tile> tiles = WorldGenerator.RebuildTiles(map, arena.A0, arena.B0, arena.Cells);
        if (tiles.Count == 0 || s.Server == null) return tiles.Count;
        foreach (NetConnection connection in Connected(s)) WorldFloor.SendTiles(s.Server, connection, map, tiles);
        return tiles.Count;
    }
}
