using System.Globalization;
using System.Text.Json;
using Lidgren.Network;

// Maps: the loaded map (points, pieces, decor, buildings and the Map class).
public static partial class Maps
{
    // ================================================================== loaded map

    // Point of the map: u, v in units; A and B in tiles (what Ground and the scripts use).
    public readonly record struct Point(float U, float V, float Rotation)
    {
        public float A => U / Ground.CellSize;
        public float B => V / Ground.CellSize;

        public void World(out float x, out float y) => Ground.ToWorld(A, B, out x, out y);
    }

    public readonly record struct Piece(ushort Id, string Name, float? Rotation);
    public sealed record Decor(ushort Id, string Name, Point Point, float Z);
    public sealed record Building(int Prefab, string Name, Point Point, string? Store);
    // A checkpoint works once a plane has passed its line: a v (ActiveAtB, the default) or, when ActiveAtA is set, a u.
    // A checkpoint of a procedural dungeon has Zones instead (the areas of its room): it counts when a plane flies into one of
    // them, and Label is the number of its room (see Rank).
    public sealed record Checkpoint(string Name, float ActiveAtB, Point Point, float? ActiveAtA = null, string Label = "",
        IReadOnlyList<Ground.Rect>? Zones = null)
    {
        public bool HasZones => Zones != null && Zones.Count > 0;
        public bool Passed(float pa, float pb) => !HasZones && (ActiveAtA.HasValue ? pa >= ActiveAtA.Value : pb >= ActiveAtB);
        public bool Inside(float pa, float pb)
        {
            if (Zones == null) return false;
            foreach (Ground.Rect zone in Zones)
            {
                if (zone.Contains(pa, pb, 0f)) return true;
            }
            return false;
        }

        // How far along the dungeon the room is, to tell which of two checkpoints is the more advanced: route room n is
        // n * 1,000,000; a branch room 5b2 (route room 5, branch b, step 2) is 5,000,000 + 2 * 1000 + 2. A deeper room counts as
        // more advanced, and of two at the same depth the later branch letter.
        public long Rank { get; } = RankOf(Label);

        public static long RankOf(string label)
        {
            int at = 0;
            while (at < label.Length && char.IsDigit(label[at])) at++;
            if (at == 0 || !long.TryParse(label.AsSpan(0, at), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) return -1;
            if (at == label.Length) return n * 1_000_000L;
            if (!char.IsLetter(label[at]) || at + 1 >= label.Length || !int.TryParse(label.AsSpan(at + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int step)) return -1;
            return n * 1_000_000L + step * 1000L + (char.ToLowerInvariant(label[at]) - 'a' + 1);
        }

        // The v of the checkpoint used to tell which rooms are behind it (/room N).
        public float RoomB => ActiveAtA.HasValue ? Point.B : ActiveAtB;
    }
    public sealed record Gate(string Name, string Type, int Sj, int SiFrom, int SiTo, bool Damageable);
    public sealed record Sign(string Key, Point Point, float Radius, float Rotation);

    public sealed class Map
    {
        public string Id = "";
        public string Name = "";
        public string Terrain = "";
        public string FilePath = "";
        public byte Territory;

        // Floor
        public bool WallsOnEdges = true;
        public int VoidMargin;
        public byte VoidTerritory = 74;
        // Territories mixed onto tiles that have a wall. Empty = every such tile uses Territory.
        public byte[] WallSets = Array.Empty<byte>();

        // Tiles given a territory of their own by floor.territoryAreas.
        public readonly Dictionary<(int A, int B), byte> TileTerritories = new Dictionary<(int A, int B), byte>();

        // The territory of one tile: its own (floor.territoryAreas) first; else a tile with a wall picks from WallSets (the pick is
        // stable for that tile), and every other tile has the map's.
        public byte TerritoryOf(int tileA, int tileB, bool hasWalls)
        {
            if (TileTerritories.TryGetValue((tileA, tileB), out byte own)) return own;
            if (!hasWalls || WallSets.Length == 0) return Territory;
            return WallSets[SteambirdsShared.WallMix.Index(tileA, tileB, WallSets.Length)];
        }

        // Gives the tiles whose center is inside the rectangle this territory (a later area wins over an earlier one).
        public void AddTerritoryArea(byte territory, float minU, float maxU, float minV, float maxV)
        {
            const float Tile = Ground.CellSize;
            int a0 = Math.Max(-Ground.GridCenter, (int)MathF.Ceiling(minU / Tile - 0.5f));
            int a1 = Math.Min(Ground.GridCenter, (int)MathF.Floor(maxU / Tile - 0.5f));
            int b0 = Math.Max(-Ground.GridCenter, (int)MathF.Ceiling(minV / Tile - 0.5f));
            int b1 = Math.Min(Ground.GridCenter, (int)MathF.Floor(maxV / Tile - 0.5f));
            for (int a = a0; a <= a1; a++)
            {
                for (int b = b0; b <= b1; b++) TileTerritories[(a, b)] = territory;
            }
        }
        public ushort[] DrawingPieces = Array.Empty<ushort>();
        // One weight per piece of DrawingPieces, or null for the diagonal pattern (floor.pieceWeights).
        public float[]? PieceWeights;
        // World floor (floor.worldTile): the name in the file and, once the game data is there, the look it gives (null = the drawing's pieces).
        public string WorldTile = "";
        public float? ScatterChance;
        public int ScatterSeed;
        public WorldFloorLook? WorldLook;
        public readonly List<(int A, int B)> DrawingTiles = new List<(int A, int B)>();
        public readonly List<(int Si, int Sj)> DrawingWalls = new List<(int Si, int Sj)>();
        public readonly Dictionary<(int P, int Q), Piece> Pieces = new Dictionary<(int P, int Q), Piece>();

        public readonly List<Decor> Decor = new List<Decor>();
        public readonly List<Building> Buildings = new List<Building>();
        public Point Spawn;
        public bool HasSpawn;

        public readonly Dictionary<string, Point> Points = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, List<Point>> Groups = new Dictionary<string, List<Point>>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, Ground.Rect> Areas =
            new Dictionary<string, Ground.Rect>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, float> Lines = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, float> Values = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly List<Checkpoint> Checkpoints = new List<Checkpoint>();
        public readonly List<Gate> Gates = new List<Gate>();
        // Names of the "sideGates" (columns); the gates themselves are built by DungeonMapData. A script may name them like any gate.
        public readonly HashSet<string> SideGateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<Sign> Signs = new List<Sign>();
        // The "clientInfo" of the file; null when it has none or it had an error (ClientInfoError says which: the map still plays).
        public SteambirdsShared.ClientInfoFile? ClientInfo;
        public string? ClientInfoError;
        public MapScript.ScriptDef? Script;

        // Wall sub-cells closed by the "collisions" of the file, by tile (walls[i, j] as in Ground.FloorPlan.TileWalls).
        public readonly Dictionary<(int A, int B), bool[,]> CollisionWalls = new Dictionary<(int A, int B), bool[,]>();

        public void AddCollision(float minU, float maxU, float minV, float maxV)
        {
            const float Sub = Ground.CellSize / Ground.WallsPerCell;   // 3 u
            int si0 = (int)MathF.Ceiling(minU / Sub - 0.5f), si1 = (int)MathF.Floor(maxU / Sub - 0.5f);
            int sj0 = (int)MathF.Ceiling(minV / Sub - 0.5f), sj1 = (int)MathF.Floor(maxV / Sub - 0.5f);
            for (int si = si0; si <= si1; si++)
            {
                for (int sj = sj0; sj <= sj1; sj++)
                {
                    Ground.FloorPlan.Split(si, out int a, out int i);
                    Ground.FloorPlan.Split(sj, out int b, out int j);
                    if (!CollisionWalls.TryGetValue((a, b), out bool[,]? walls))
                    {
                        walls = new bool[Ground.WallsPerCell, Ground.WallsPerCell];
                        CollisionWalls[(a, b)] = walls;
                    }
                    walls[i, j] = true;
                }
            }
        }

        // ---------------------------------------------------------- lookups by name (scripts)

        public Point GetPoint(string name)
        {
            if (Points.TryGetValue(name, out Point p)) return p;
            throw Missing("point", name, "points");
        }

        public List<Point> GetGroup(string name)
        {
            if (Groups.TryGetValue(name, out List<Point>? g)) return g;
            throw Missing("group of points", name, "groups");
        }

        public Ground.Rect GetArea(string name)
        {
            if (Areas.TryGetValue(name, out Ground.Rect r)) return r;
            throw Missing("area", name, "areas");
        }

        // Line (v in units) returned in tiles (b), the way scripts compare the player's position.
        public float GetLineB(string name)
        {
            if (Lines.TryGetValue(name, out float v)) return v / Ground.CellSize;
            throw Missing("line", name, "lines");
        }

        public float GetValue(string name)
        {
            if (Values.TryGetValue(name, out float v)) return v;
            throw Missing("value", name, "values");
        }

        public Checkpoint GetCheckpoint(string name)
        {
            foreach (Checkpoint p in Checkpoints)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            }
            throw Missing("checkpoint", name, "checkpoints");
        }

        private InvalidOperationException Missing(string what, string name, string section)
        {
            return new InvalidOperationException("the map '" + Id + "' (" + FilePath + ") does not have the " + what + " '" + name +
                "' (section \"" + section + "\")");
        }

        public string Summary()
        {
            int tiles = DrawingTiles.Count;
            return Pieces.Count + " floor pieces, " + (tiles > 0 ? tiles + " drawn tiles, " : "") +
                Decor.Count + " decor, " + Buildings.Count + " buildings" +
                (Signs.Count > 0 ? ", " + Signs.Count + " signs" : "") +
                (Points.Count + Groups.Count + Areas.Count > 0 ? ", " + Points.Count + " points, " + Areas.Count + " areas" : "");
        }

        // ---------------------------------------------------------- floor

        // "floor.worldTile": takes the look of that tile kind of the open world (pieces by weight and scatter). It needs the game's data
        // (the configBinary and ground_assets.txt, the same the open world uses). Without them, or with a name the game does not know,
        // the map still works with its own "drawingPieces" and "territory", and the log says why.
        public void ResolveWorldFloor(Action<string, string> log)
        {
            WorldLook = null;
            if (WorldTile.Length == 0) return;
            if (!WorldData.Ready && !WorldData.Load(log))
            {
                log("MAP", "warning: " + Id + ": the world floor '" + WorldTile + "' needs the game data (" + WorldData.LoadError +
                    "); the map uses its own floor pieces");
                return;
            }
            WorldFloorLook? look = WorldFloorLook.Create(WorldTile, ScatterChance, ScatterSeed, out string problem);
            if (look == null)
            {
                log("MAP", "warning: " + Id + ": " + problem + "; the map uses its own floor pieces");
                return;
            }
            WorldLook = look;
            if (Territory == 0) Territory = look.Kind.Id;
        }

        // Plan with the floor and the walls of the drawing (tiles with floor, edge walls and closed sub-cells).
        // Each tutorial player gets their own (the gate crates look for free sub-cells in it).
        public Ground.FloorPlan CreatePlan()
        {
            var plan = new Ground.FloorPlan(Territory, DrawingPieces, WallsOnEdges);
            plan.PieceWeights = PieceWeights;
            if (WorldLook != null) plan.PiecePicker = WorldLook.Piece;
            foreach ((int A, int B) t in DrawingTiles) plan.AddTile(t.A, t.B);
            foreach ((int Si, int Sj) m in DrawingWalls)
            {
                if (!plan.IsEdgeWallAtSub(m.Si, m.Sj)) plan.CloseSub(m.Si, m.Sj);
            }
            return plan;
        }

        // The whole ClientReceiveTerrainTiles message (with the ID in front): drawing tiles (picked pieces and
        // plan walls), tiles with pieces, tiles with only decor and, at the end, the abyss around.
        // `only` keeps just some of the tiles (the client merges the tiles of every message into the grid it has, so a map can go in
        // pieces, as the open world does; the minimap of a procedural dungeon follows the player this way: DungeonServer.Reveal.cs).
        // `written` gets the tiles that went in the message (the normal ones, then the abyss).
        public void WriteFloor(NetBuffer m, Ground.FloorPlan? plan, out string summary, Func<(int A, int B), bool>? only = null, List<(int A, int B)>? written = null)
        {
            var decorByTile = new Dictionary<(int A, int B), List<Decor>>();
            foreach (Decor e in Decor)
            {
                var t = ((int)MathF.Floor(e.Point.U / Ground.CellSize), (int)MathF.Floor(e.Point.V / Ground.CellSize));
                if (!decorByTile.TryGetValue(t, out List<Decor>? list))
                {
                    list = new List<Decor>();
                    decorByTile[t] = list;
                }
                list.Add(e);
            }

            var piecesByTile = new Dictionary<(int A, int B), Piece?[,]>();
            foreach (KeyValuePair<(int P, int Q), Piece> pair in Pieces)
            {
                int a = FloorDiv(pair.Key.P, 2), b = FloorDiv(pair.Key.Q, 2);
                if (!piecesByTile.TryGetValue((a, b), out Piece?[,]? slots))
                {
                    slots = new Piece?[2, 2];
                    piecesByTile[(a, b)] = slots;
                }
                slots[pair.Key.P - 2 * a, pair.Key.Q - 2 * b] = pair.Value;
            }

            // Normal tiles: the ones of the drawing in the drawing's order, then the others (pieces and decor) by b and a.
            var tiles = new List<(int A, int B)>();
            var already = new HashSet<(int A, int B)>();
            if (plan != null)
            {
                foreach ((int A, int B) t in plan.Tiles)
                {
                    if (already.Add(t)) tiles.Add(t);
                }
            }
            var others = new HashSet<(int A, int B)>(piecesByTile.Keys);
            others.UnionWith(decorByTile.Keys);
            others.UnionWith(CollisionWalls.Keys);
            foreach ((int A, int B) t in others.OrderBy(x => x.B).ThenBy(x => x.A))
            {
                if (already.Add(t)) tiles.Add(t);
            }

            // Abyss: tiles without floor around all the floor (drawing and pieces), except those that already go as normal.
            var voidTiles = new List<(int A, int B)>();
            if (VoidMargin > 0)
            {
                var withFloor = new List<(int A, int B)>();
                if (plan != null) withFloor.AddRange(plan.Tiles);
                withFloor.AddRange(piecesByTile.Keys.OrderBy(x => x.B).ThenBy(x => x.A));
                var seen = new HashSet<(int A, int B)>(already);
                foreach ((int A, int B) t in withFloor)
                {
                    for (int dA = -VoidMargin; dA <= VoidMargin; dA++)
                    {
                        for (int db = -VoidMargin; db <= VoidMargin; db++)
                        {
                            var v = (t.A + dA, t.B + db);
                            if (Ground.GridCenter + v.Item1 < 0 || Ground.GridCenter + v.Item2 < 0) continue;
                            if (seen.Add(v)) voidTiles.Add(v);
                        }
                    }
                }
            }

            if (only != null)
            {
                tiles.RemoveAll(t => !only(t));
                voidTiles.RemoveAll(t => !only(t));
            }
            written?.AddRange(tiles);
            written?.AddRange(voidTiles);

            m.Write(Ground.MsgClientReceiveTerrainTiles);
            m.Write(Ground.CellSize);
            m.Write(Ground.WorldRadius);
            m.Write(Ground.WallsPerCell);
            m.WriteVariableUInt32((uint)(tiles.Count + voidTiles.Count + 1));   // TerritoryTile list: count + 1

            int totalDecor = 0;
            int totalScatter = 0;
            int tilesWithWalls = 0;
            foreach ((int a, int b) in tiles)
            {
                bool drawnFloor = plan != null && plan.HasFloor(a, b);
                bool[,]? wallsEarly = drawnFloor ? plan!.TileWalls(a, b) : null;
                if (CollisionWalls.TryGetValue((a, b), out bool[,]? solidEarly))
                {
                    if (wallsEarly == null) wallsEarly = (bool[,])solidEarly.Clone();
                    else
                    {
                        for (int i = 0; i < Ground.WallsPerCell; i++)
                        {
                            for (int j = 0; j < Ground.WallsPerCell; j++) wallsEarly[i, j] |= solidEarly[i, j];
                        }
                    }
                }
                bool hasWallsEarly = wallsEarly != null && HasAny(wallsEarly);

                m.Write(Ground.GridCenter + a);
                m.Write(Ground.GridCenter + b);
                // A tile of floor.territoryAreas has its own territory; else a tile with a wall takes one set from floor.wallSets
                // (stable per tile). The others keep the map territory.
                m.Write(TerritoryOf(a, b, hasWallsEarly));
                for (int i = 0; i < 4; i++) m.Write(PieceCenter);
                piecesByTile.TryGetValue((a, b), out Piece?[,]? slots);
                for (int k = 0; k < 2; k++)
                {
                    for (int l = 0; l < 2; l++)
                    {
                        Piece? piece = slots?[k, l];
                        if (piece.HasValue && piece.Value.Rotation.HasValue)
                        {
                            // With a rotation the client does not pick a spin or a mirror (negative scale) for the piece.
                            m.Write(FlagRotation);
                            m.Write(piece.Value.Id);
                            m.Write(DegreesToByte(piece.Value.Rotation.Value));
                        }
                        else if (piece.HasValue)
                        {
                            m.Write((byte)0);
                            m.Write(piece.Value.Id);
                        }
                        else if (drawnFloor)
                        {
                            m.Write((byte)0);
                            m.Write(plan!.DefaultPiece(a, b, k, l));
                        }
                        else
                        {
                            // Empty slot: asset 0 draws nothing.
                            m.Write((byte)0);
                            m.Write((ushort)0);
                        }
                        m.Write((sbyte)((k + 0.5f) * 2f));
                        m.Write((sbyte)((l + 0.5f) * 2f));
                    }
                }

                bool[,]? walls = wallsEarly;
                bool hasWalls = hasWallsEarly;

                decorByTile.TryGetValue((a, b), out List<Decor>? list);
                int howMany = Math.Min(list?.Count ?? 0, 255);
                // World floor: one random scatter piece on a tile of the drawing with no wall (like the open world does).
                WorldMap.Placement? scatter = drawnFloor && !hasWalls && WorldLook != null ? WorldLook.Scatter(a, b) : null;
                int scattered = scatter.HasValue && howMany < 255 ? 1 : 0;
                m.Write((byte)(howMany + scattered));
                for (int i = 0; i < howMany; i++)
                {
                    // Scatter with full precision: position and rotation in the world (without the tile's 45 degrees).
                    Decor e = list![i];
                    e.Point.World(out float x, out float y);
                    m.Write((byte)(FlagRotation | FlagPrecision));
                    m.Write(e.Id);
                    m.Write(DegreesToByte(e.Point.Rotation));
                    m.Write(x);
                    m.Write(y);
                    m.Write(e.Z);
                }
                if (scattered > 0) WorldFloor.WritePlacement(m, scatter!.Value, false);
                totalDecor += howMany;
                totalScatter += scattered;

                m.Write(hasWalls);
                if (hasWalls)
                {
                    tilesWithWalls++;
                    m.Write((byte)Ground.WallsPerCell);
                    for (int i = 0; i < Ground.WallsPerCell; i++)
                    {
                        for (int j = 0; j < Ground.WallsPerCell; j++) m.Write(walls![i, j]);
                    }
                }
            }

            foreach ((int a, int b) in voidTiles) WriteVoidTile(m, a, b);

            summary = tiles.Count + " tiles (" + Pieces.Count + " pieces, " + totalDecor + " decor, " +
                (WorldLook != null ? totalScatter + " world scatter (" + WorldTile + "), " : "") + tilesWithWalls +
                " with walls" + (plan != null ? ", " + plan.ClosedCells() + " closed sub-cells" : "") + ")" +
                (voidTiles.Count > 0 ? " e " + voidTiles.Count + " of abyss around" : "");
        }

        // Empty tile: the map's territory, the 4 pieces with the territory without floor, no decor and no walls.
        private void WriteVoidTile(NetBuffer m, int a, int b)
        {
            m.Write(Ground.GridCenter + a);
            m.Write(Ground.GridCenter + b);
            m.Write(Territory);
            for (int i = 0; i < 4; i++) m.Write(PieceCenter);
            for (int k = 0; k < 2; k++)
            {
                for (int l = 0; l < 2; l++)
                {
                    m.Write(FlagTerritory);
                    m.Write((ushort)0);
                    m.Write(VoidTerritory);
                    m.Write((sbyte)((k + 0.5f) * 2f));
                    m.Write((sbyte)((l + 0.5f) * 2f));
                }
            }
            m.Write((byte)0);
            m.Write(false);
        }

        // A ClientReceiveTerrainTiles message that turns these tiles into empty ones: what a client knew of an earlier layout and the new
        // one does not have (a procedural dungeon restarted with another layout).
        public void WriteBlank(NetBuffer m, IReadOnlyCollection<(int A, int B)> tiles)
        {
            m.Write(Ground.MsgClientReceiveTerrainTiles);
            m.Write(Ground.CellSize);
            m.Write(Ground.WorldRadius);
            m.Write(Ground.WallsPerCell);
            m.WriteVariableUInt32((uint)(tiles.Count + 1));   // TerritoryTile list: count + 1
            foreach ((int a, int b) in tiles) WriteVoidTile(m, a, b);
        }
    }
}
