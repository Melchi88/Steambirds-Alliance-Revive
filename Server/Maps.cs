using System.Globalization;
using System.Text.Json;
using Lidgren.Network;

// Maps of the server as files (folder "maps", one .json per map, format "steambirds-map" version 1).
// The format is described in docs\map-format.md. Summary:
//   - u, v coordinates in world units along the axes of the client's grid (u = 12 * a, v = 12 * b,
//     a and b in tiles as in Ground). In the world: x = (u - v) / sqrt(2), y = (u + v) / sqrt(2).
//     1 tile = 12 u, 1 floor piece slot = 6 u (p, q), 1 wall sub-cell = 3 u (si, sj).
//   - floor: "drawing" (sub-cells: . free floor, # wall, - no floor) with "drawingPieces" picked per slot,
//     and/or "pieces" (one piece per slot, with id and rotation). "voidMargin": tiles without floor around (abyss).
//   - decor (scatter with exact position), buildings (entities with art and dock), spawn.
//   - for scripts (like the tutorial's): points, groups of points, areas, lines (v), values, checkpoints,
//     gates (rows of crates) and floor signs (texts that the client creates by itself).
//
// The server reloads the file when it changes (the next time the map is requested: a player joining).
// If the new file has an error, the previous version stays and the error goes to the log.
public static class Maps
{
    public const string Format = "steambirds-map";
    public const int CurrentVersion = 1;
    public const string FolderName = "maps";

    private const byte PieceCenter = 4;          // FourPieceTile.Center
    private const byte FlagTerritory = 2;  // GroundAssetPlacement: territoryIDOverride
    private const byte FlagPrecision = 4;    // position x, y, z in the world (float)
    private const byte FlagRotation = 8;     // rotation (byte = degrees / 2)

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ================================================================== file (JSON)

    public sealed class MapFile
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Terrain { get; set; } = "";
        public int Territory { get; set; }
        public FloorFile? Floor { get; set; }
        public List<DecorFile>? Decor { get; set; }
        public List<BuildingFile>? Buildings { get; set; }
        public PointFile? Spawn { get; set; }
        public Dictionary<string, PointFile>? Points { get; set; }
        public Dictionary<string, List<PointFile>>? Groups { get; set; }
        public Dictionary<string, AreaFile>? Areas { get; set; }
        public Dictionary<string, float>? Lines { get; set; }
        public Dictionary<string, float>? Values { get; set; }
        public List<CheckpointFile>? Checkpoints { get; set; }
        public List<GateFile>? Gates { get; set; }
        // The gates of the side corridors (a column of sub-cells): DungeonMapData builds them; here only their names are read, so that a script
        // can name them (MapScript.Validate).
        public List<GateFile>? SideGates { get; set; }
        public List<SignFile>? Signs { get; set; }
        // What happens in the map (rules, spawns, jumps): Scripting\MapScript.cs, docs/map-script.md.
        public MapScript.ScriptDef? Script { get; set; }
        // Solid places that were only scenery (the Rebel City props): each rectangle closes the wall sub-cells (3 u) whose
        // center is inside it, so planes cannot fly through. Written as walls on the tiles of the floor message.
        public List<CollisionFile>? Collisions { get; set; }
    }

    public sealed class CollisionFile
    {
        public string Name { get; set; } = "";
        public float MinU { get; set; }
        public float MaxU { get; set; }
        public float MinV { get; set; }
        public float MaxV { get; set; }
        public string Note { get; set; } = "";
    }

    public sealed class FloorFile
    {
        public bool WallsOnEdges { get; set; } = true;
        public int VoidMargin { get; set; }
        public int VoidTerritory { get; set; } = 74;
        public List<int>? DrawingPieces { get; set; }
        // How often each piece of "drawingPieces" comes up: piece id (as text) -> weight. A piece it does not list weighs 1, 0 = never.
        // Without it the pieces repeat on a fixed diagonal (SteambirdsShared.FloorPiecePicker).
        public Dictionary<string, float>? PieceWeights { get; set; }
        public DrawingFile? Drawing { get; set; }
        public List<PieceFile>? Pieces { get; set; }
        // World floor: a tile kind of the game's territoryTiles ("lowlands2", "industrialboss"...). The floor uses the pieces and the
        // scatter of the open world's ground of that kind (WorldFloorLook). "drawingPieces" and "territory" stay as the fallback.
        public string? WorldTile { get; set; }
        // Territory ids whose wall art is mixed across the floor tiles. Empty = every tile uses "territory".
        public List<int>? WallSets { get; set; }
        // Rectangles (u, v) whose tiles take another territory than the map's (floor height, wall art, light, fog, palette), walled or
        // not. A tile follows the last area that holds its center. Wins over "wallSets".
        public List<TerritoryAreaFile>? TerritoryAreas { get; set; }
        // Chance (0..1) that a tile with no wall gets one scatter piece; without it the kind's own probability. 0 = no scatter.
        public float? ScatterChance { get; set; }
        // Changes which pieces land where (the same seed always gives the same floor).
        public int ScatterSeed { get; set; }
    }

    public sealed class TerritoryAreaFile
    {
        public string Name { get; set; } = "";
        public int Territory { get; set; }
        public float MinU { get; set; }
        public float MaxU { get; set; }
        public float MinV { get; set; }
        public float MaxV { get; set; }
        public string Note { get; set; } = "";
    }

    public sealed class DrawingFile
    {
        public int SiStart { get; set; }
        public int SjStart { get; set; }
        public List<string>? Lines { get; set; }
    }

    public sealed class PieceFile
    {
        public int P { get; set; }
        public int Q { get; set; }
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public float? Rot { get; set; }
    }

    public sealed class DecorFile
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public float U { get; set; }
        public float V { get; set; }
        public float Z { get; set; } = 0.5f;
        public float Rot { get; set; }
    }

    public sealed class BuildingFile
    {
        public int Prefab { get; set; }
        public string Name { get; set; } = "";
        public float U { get; set; }
        public float V { get; set; }
        public float Rot { get; set; }
        public string? Store { get; set; }
    }

    public sealed class PointFile
    {
        public float U { get; set; }
        public float V { get; set; }
        public float Rot { get; set; }
    }

    public sealed class AreaFile
    {
        public float MinU { get; set; }
        public float MaxU { get; set; }
        public float MinV { get; set; }
        public float MaxV { get; set; }
    }

    public sealed class CheckpointFile
    {
        public string Name { get; set; } = "";
        public float ActiveAtV { get; set; }
        // When present the checkpoint works once a plane has passed this u instead of ActiveAtV.
        public float? ActiveAtU { get; set; }
        public float U { get; set; }
        public float V { get; set; }
        public float Rot { get; set; }
        // Procedural dungeons: the number of the room ("5", "5b2") and the areas that count as being in it (names of "areas").
        public string? Label { get; set; }
        public List<string>? Area { get; set; }
    }

    public sealed class GateFile
    {
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public int Sj { get; set; }
        public int SiFrom { get; set; }
        public int SiTo { get; set; }
        public bool Damageable { get; set; }
    }

    public sealed class SignFile
    {
        public string Key { get; set; } = "";
        public float U { get; set; }
        public float V { get; set; }
        public float Radius { get; set; } = 14f;
        public float Rot { get; set; }
    }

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

    // ================================================================== loading

    private sealed class Entry
    {
        public Map? Map;
        public string FilePath = "";
        public DateTime Data;
    }

    private static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    private static readonly object gate = new object();

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    // Map files that live outside the maps folder (id -> full path): the map test mode (MapTest) reads the file the editor saved.
    private static readonly Dictionary<string, string> fileOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static void UseFile(string id, string path)
    {
        lock (gate) fileOverrides[id] = path;
    }

    // The server's "maps" folder (where the server runs) or next to the executable.
    public static string FilePath(string id)
    {
        lock (gate)
        {
            if (fileOverrides.TryGetValue(id, out string? chosen)) return chosen;
        }
        string fileName = id + ".json";
        string[] folders =
        {
            Path.Combine(Directory.GetCurrentDirectory(), FolderName),
            Path.Combine(AppContext.BaseDirectory, FolderName)
        };
        foreach (string folder in folders)
        {
            string path = Path.Combine(folder, fileName);
            if (File.Exists(path)) return path;
        }
        return Path.Combine(folders[0], fileName);
    }

    // The map by id (file name without .json). Reloads the file if it changed since the last read.
    // Without the file (or with an error and no previous version): InvalidOperationException with the reason.
    public static Map Get(string id, Action<string, string> log)
    {
        lock (gate)
        {
            string path = FilePath(id);
            DateTime data = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            cache.TryGetValue(id, out Entry? current);
            if (current != null && current.Map != null && current.FilePath == path && current.Data == data) return current.Map;

            try
            {
                if (!File.Exists(path)) throw new FileNotFoundException("file not found", path);
                Map fresh = Read(path);
                fresh.ResolveWorldFloor(log);
                if (!string.Equals(fresh.Id, id, StringComparison.OrdinalIgnoreCase))
                    log("MAP", "warning: " + path + " has \"id\": \"" + fresh.Id + "\" (the file is called " + id + ".json)");
                cache[id] = new Entry { Map = fresh, FilePath = path, Data = data };
                log("MAP", (current?.Map == null ? "loaded" : "reloaded (the file changed)") + ": " + fresh.Name + " (" +
                    path + "): " + fresh.Summary());
                return fresh;
            }
            catch (Exception e)
            {
                string reason = e is JsonException j ? "invalid JSON: " + j.Message : e.Message;
                if (current?.Map != null)
                {
                    // The version that already worked stays; the error only shows again if the file changes once more.
                    current.Data = data;
                    current.FilePath = path;
                    log("MAP", "ERROR reloading " + path + ": " + reason + " (the previous version stays)");
                    return current.Map;
                }
                throw new InvalidOperationException("map '" + id + "' did not load (" + path + "): " + reason, e);
            }
        }
    }

    private static Map Read(string path) => Parse(File.ReadAllText(path), path);

    // A map from its text, with no file and no cache (the maps of procedural dungeons are made by the server; `label` is only
    // what the log and the errors call it).
    public static Map FromText(string text, string label) => Parse(text, label);

    private static Map Parse(string text, string path)
    {
        MapFile? file = JsonSerializer.Deserialize<MapFile>(text, JsonOptions);
        if (file == null) throw new InvalidDataException("empty file");
        if (!string.Equals(file.Format, Format, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("\"format\" should be \"" + Format + "\" (got \"" + file.Format + "\")");
        if (file.Version < 1 || file.Version > CurrentVersion)
            throw new InvalidDataException("\"version\" " + file.Version + " not supported (this server reads up to " + CurrentVersion + ")");
        if (file.Territory < 0 || file.Territory > 255)
            throw new InvalidDataException("\"territory\" outside 0..255: " + file.Territory);

        var map = new Map
        {
            Id = file.Id,
            Name = string.IsNullOrWhiteSpace(file.Name) ? file.Id : file.Name,
            Terrain = file.Terrain,
            FilePath = path,
            Territory = (byte)file.Territory
        };

        FloorFile floor = file.Floor ?? new FloorFile();
        map.WallsOnEdges = floor.WallsOnEdges;
        map.VoidMargin = Math.Max(0, floor.VoidMargin);
        map.VoidTerritory = ToByte(floor.VoidTerritory, "floor.voidTerritory");
        map.DrawingPieces = (floor.DrawingPieces ?? new List<int>()).Select(i => Id16(i, "floor.drawingPieces")).ToArray();
        map.PieceWeights = ReadPieceWeights(map.DrawingPieces, floor.PieceWeights);
        map.WorldTile = (floor.WorldTile ?? "").Trim();
        map.WallSets = ReadWallSets(floor.WallSets);
        foreach (TerritoryAreaFile area in floor.TerritoryAreas ?? new List<TerritoryAreaFile>())
        {
            string where = "floor.territoryAreas" + (area.Name.Length > 0 ? " '" + area.Name + "'" : "");
            if (area.MaxU < area.MinU || area.MaxV < area.MinV) throw new InvalidDataException(where + ": max smaller than min");
            map.AddTerritoryArea(ToByte(area.Territory, where), area.MinU, area.MaxU, area.MinV, area.MaxV);
        }
        if (floor.ScatterChance.HasValue && (floor.ScatterChance.Value < 0f || floor.ScatterChance.Value > 1f))
            throw new InvalidDataException("\"floor.scatterChance\" outside 0..1: " + Num(floor.ScatterChance.Value));
        map.ScatterChance = floor.ScatterChance;
        map.ScatterSeed = floor.ScatterSeed;
        if (floor.Drawing != null) ReadDrawing(map, floor.Drawing);
        if (map.DrawingTiles.Count > 0 && map.DrawingPieces.Length == 0 && map.WorldTile.Length == 0)
            throw new InvalidDataException("the drawing has floor, but \"floor.drawingPieces\" is empty");

        foreach (PieceFile p in floor.Pieces ?? new List<PieceFile>())
            map.Pieces[(p.P, p.Q)] = new Piece(Id16(p.Id, "floor.pieces"), p.Name, p.Rot);

        foreach (DecorFile e in file.Decor ?? new List<DecorFile>())
            map.Decor.Add(new Decor(Id16(e.Id, "decor"), e.Name, new Point(e.U, e.V, e.Rot), e.Z));

        foreach (BuildingFile p in file.Buildings ?? new List<BuildingFile>())
            map.Buildings.Add(new Building(p.Prefab, p.Name, new Point(p.U, p.V, p.Rot), string.IsNullOrEmpty(p.Store) ? null : p.Store));

        if (file.Spawn != null)
        {
            map.Spawn = Pt(file.Spawn);
            map.HasSpawn = true;
        }

        foreach (KeyValuePair<string, PointFile> pair in file.Points ?? new Dictionary<string, PointFile>())
            map.Points[pair.Key] = Pt(pair.Value);
        foreach (KeyValuePair<string, List<PointFile>> pair in file.Groups ?? new Dictionary<string, List<PointFile>>())
            map.Groups[pair.Key] = (pair.Value ?? new List<PointFile>()).Select(Pt).ToList();
        foreach (KeyValuePair<string, AreaFile> pair in file.Areas ?? new Dictionary<string, AreaFile>())
        {
            AreaFile r = pair.Value;
            float t = Ground.CellSize;
            map.Areas[pair.Key] = new Ground.Rect(r.MinU / t, r.MaxU / t, r.MinV / t, r.MaxV / t);
        }
        foreach (KeyValuePair<string, float> pair in file.Lines ?? new Dictionary<string, float>()) map.Lines[pair.Key] = pair.Value;
        foreach (KeyValuePair<string, float> pair in file.Values ?? new Dictionary<string, float>()) map.Values[pair.Key] = pair.Value;

        foreach (CheckpointFile p in file.Checkpoints ?? new List<CheckpointFile>())
        {
            List<Ground.Rect>? zones = null;
            if (p.Area != null && p.Area.Count > 0)
            {
                zones = new List<Ground.Rect>();
                foreach (string areaName in p.Area)
                {
                    if (!map.Areas.TryGetValue(areaName, out Ground.Rect zone))
                        throw new InvalidDataException("checkpoint '" + p.Name + "': there is no area '" + areaName + "'");
                    zones.Add(zone);
                }
            }
            map.Checkpoints.Add(new Checkpoint(p.Name, p.ActiveAtV / Ground.CellSize, new Point(p.U, p.V, p.Rot),
                p.ActiveAtU.HasValue ? p.ActiveAtU.Value / Ground.CellSize : null, p.Label ?? "", zones));
        }

        foreach (GateFile p in file.Gates ?? new List<GateFile>())
        {
            if (p.SiTo < p.SiFrom) throw new InvalidDataException("gate '" + p.Name + "': siTo smaller than siFrom");
            map.Gates.Add(new Gate(p.Name, p.Type, p.Sj, p.SiFrom, p.SiTo, p.Damageable));
        }

        foreach (GateFile p in file.SideGates ?? new List<GateFile>())
        {
            if (!string.IsNullOrWhiteSpace(p.Name)) map.SideGateNames.Add(p.Name);
        }

        map.Script = file.Script;

        foreach (SignFile p in file.Signs ?? new List<SignFile>())
            map.Signs.Add(new Sign(p.Key, new Point(p.U, p.V, p.Rot), p.Radius, p.Rot));

        foreach (CollisionFile p in file.Collisions ?? new List<CollisionFile>())
        {
            if (p.MaxU < p.MinU || p.MaxV < p.MinV) throw new InvalidDataException("collision '" + p.Name + "': max smaller than min");
            map.AddCollision(p.MinU, p.MaxU, p.MinV, p.MaxV);
        }

        string? scriptError = MapScript.Validate(map);
        if (scriptError != null) throw new InvalidDataException("script: " + scriptError);

        return map;
    }

    // Drawing: each line is an sj row (the first line is the last row), each character an si sub-cell.
    // '.' free floor, '#' wall, '-' (or space) no floor. A tile has floor if any sub-cell of it is not '-'.
    private static void ReadDrawing(Map map, DrawingFile drawing)
    {
        List<string> lines = drawing.Lines ?? new List<string>();
        var cells = new Dictionary<(int Si, int Sj), char>();
        for (int n = 0; n < lines.Count; n++)
        {
            int sj = drawing.SjStart + (lines.Count - 1 - n);
            string line = lines[n] ?? "";
            for (int c = 0; c < line.Length; c++)
            {
                char ch = line[c];
                if (ch == '-' || ch == ' ') continue;
                if (ch != '.' && ch != '#')
                    throw new InvalidDataException("drawing: character '" + ch + "' on line " + (n + 1) + " (use . # or -)");
                cells[(drawing.SiStart + c, sj)] = ch;
            }
        }

        var tiles = new HashSet<(int A, int B)>();
        foreach (KeyValuePair<(int Si, int Sj), char> pair in cells.OrderBy(x => x.Key.Sj).ThenBy(x => x.Key.Si))
        {
            Ground.FloorPlan.Split(pair.Key.Si, out int a, out _);
            Ground.FloorPlan.Split(pair.Key.Sj, out int b, out _);
            if (tiles.Add((a, b))) map.DrawingTiles.Add((a, b));
            if (pair.Value == '#') map.DrawingWalls.Add(pair.Key);
        }
    }

    // ================================================================== floor signs (ClientMapInfo)

    // One event per sign: every second, with the plane within "radius" of the point, the client creates the text there
    // (lore_text_relative_pos with an absolute position). The client itself does not repeat a text that already exists.
    public static void AddSigns(MapInfo.MapInfoData info, Map map)
    {
        foreach (Sign sign in map.Signs)
        {
            sign.Point.World(out float x, out float y);
            info.Events.Add(MapInfo.Ev("repeatEvery_1", "",
                MapInfo.Cond(MapInfo.ConditionPlayerNear, "", x, y, sign.Radius),
                MapInfo.Reac("lore_text_relative_pos", sign.Key, "", x, y, 0f, sign.Rotation)));
        }
    }

    // ================================================================== helpers

    private static Point Pt(PointFile p) => new Point(p.U, p.V, p.Rot);

    private static ushort Id16(int val, string where)
    {
        if (val < 0 || val > ushort.MaxValue) throw new InvalidDataException(where + ": id " + val + " outside 0..65535");
        return (ushort)val;
    }

    // floor.wallSets: territory ids, in the order the editor saved. Repeated ids are kept (that set is picked more often).
    // "floor.pieceWeights" as one weight per piece of "drawingPieces" (null = none: the diagonal pattern). A bad weight stops the map.
    private static float[]? ReadPieceWeights(ushort[] pieces, Dictionary<string, float>? file)
    {
        if (file == null || file.Count == 0 || pieces.Length == 0) return null;
        var byId = new Dictionary<int, float>();
        foreach (KeyValuePair<string, float> pair in file)
        {
            if (!int.TryParse(pair.Key, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int id))
                throw new InvalidDataException("\"floor.pieceWeights\": \"" + pair.Key + "\" is not a floor piece id");
            byId[id] = pair.Value;
        }
        float[]? weights = SteambirdsShared.FloorPieces.Weights(pieces.Select(p => (int)p).ToList(), byId, out string problem);
        if (problem.Length > 0) throw new InvalidDataException("\"floor.pieceWeights\": " + problem);
        return weights;
    }

    private static byte[] ReadWallSets(List<int>? ids)
    {
        if (ids == null || ids.Count == 0) return Array.Empty<byte>();
        var sets = new byte[ids.Count];
        for (int i = 0; i < ids.Count; i++) sets[i] = ToByte(ids[i], "floor.wallSets");
        return sets;
    }

    private static byte ToByte(int val, string where)
    {
        if (val < 0 || val > 255) throw new InvalidDataException(where + ": " + val + " outside 0..255");
        return (byte)val;
    }

    private static bool HasAny(bool[,] walls)
    {
        foreach (bool m in walls)
        {
            if (m) return true;
        }
        return false;
    }

    public static byte DegreesToByte(float degrees)
    {
        float g = degrees % 360f;
        if (g < 0f) g += 360f;
        return (byte)(g / 2f);
    }

    private static int FloorDiv(int val, int divisor) => (int)MathF.Floor(val / (float)divisor);

    public static string Num(float val) => val.ToString("0.##", Inv);
}
