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
public static partial class Maps
{
    public const string Format = "steambirds-map";
    public const int CurrentVersion = 1;
    public const string FolderName = "maps";

    private const byte PieceCenter = 4;          // FourPieceTile.Center
    private const byte FlagTerritory = 2;  // GroundAssetPlacement: territoryIDOverride
    private const byte FlagPrecision = 4;    // position x, y, z in the world (float)
    private const byte FlagRotation = 8;     // rotation (byte = degrees / 2)

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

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
                if (fresh.ClientInfoError != null) log("MAP", "ERROR in the clientInfo of " + path + ": " + fresh.ClientInfoError + " (the hints and events of the map are left out)");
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

        // The hints and events are decoration: a mistake in them leaves them out (and says so in the log) instead of taking the map down.
        if (file.ClientInfo != null && !file.ClientInfo.IsEmpty)
        {
            string? problem = ClientInfoMerge.Refusal(file.ClientInfo, ClientInfoMerge.HasPoint(map));
            if (problem == null) map.ClientInfo = file.ClientInfo;
            else map.ClientInfoError = problem;
        }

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
