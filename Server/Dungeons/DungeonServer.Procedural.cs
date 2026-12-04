using System.Text.Json.Nodes;
using SteambirdsProcedural;

// Procedural dungeons (docs/procedural-dungeons.md): an entry of dungeons.json with "procedural": true gets, for each instance, a
// layout built from the rooms of procedural_dungeons\<folder> by the generator of Shared\Procedural. The layout is assembled into a
// map of the usual format in memory and read by the same readers as a map file (Maps.FromText, DungeonMapData.FromText), so the
// rooms, gates, waves and bosses work as in a fixed dungeon. If anything goes wrong (a folder that cannot generate, a map that
// does not read) the dungeon falls back to its fixed map, with a line in the log and a message in the chat.
public static partial class DungeonServer
{
    public const string ProceduralFolderName = "procedural_dungeons";
    private const int SeedTries = 6;
    // Random seeds have up to nine digits (the same as the launcher's preview), so they are easy to read, type and share.
    private const long RandomSeedLimit = 1_000_000_000;

    // What an instance knows about its layout, read from the "layout" section of its map.
    private sealed class ProceduralInfo
    {
        public ulong Seed;
        public string MapId = "";
        public string Summary = "";
        public string BossLabel = "";
        public string Direction = "";
        // The pieces of the floor told to a player step by step (the "reveal" of the layout section; DungeonServer.Reveal.cs): the rooms.
        public readonly FloorFog Fog = new FloorFog { ByRooms = true };
        // by label of the room: the prefix of its names in the map ("r5b2.") and the label of the room it hangs on
        public readonly Dictionary<string, (string Prefix, string Parent)> Rooms = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
    }

    // A layout that is ready (its map text is assembled), kept by catalog type until an instance takes it.
    private sealed class ReadyLayout
    {
        public string Fingerprint = "";
        public ulong Seed;
        public string MapId = "";
        public string Text = "";
        public ProceduralInfo Info = new ProceduralInfo();
    }

    // The map an instance plays.
    private sealed class ProceduralSource
    {
        public Maps.Map Map = null!;
        public DungeonMapData.Loaded Data = null!;
        public ProceduralInfo Info = new ProceduralInfo();
        public string Text = "";
    }

    // One generation at a time, and never under Game.Lock: the background task that makes the next layout holds this.
    private static readonly object proceduralLock = new object();
    private static readonly Dictionary<string, ProceduralFolder> loadedFolders = new Dictionary<string, ProceduralFolder>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> loadedFingerprints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ReadyLayout> readyLayouts = new Dictionary<string, ReadyLayout>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> preparing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    // The types whose first layout of this run has been made (or has failed): from then on the dungeon is open for good. Guarded by `preparing`.
    private static readonly HashSet<string> settled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    // The map of the instance that runs, by dungeon terrain: the floor signs of the ClientMapInfo come from it.
    private static readonly Dictionary<string, Maps.Map> generatedMaps = new Dictionary<string, Maps.Map>(StringComparer.OrdinalIgnoreCase);

    // The folder of a procedural dungeon, in the server's folder or next to the executable. Null when there is none.
    private static string? FindProceduralFolder(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..", StringComparison.Ordinal)) return null;
        foreach (string root in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            string path = Path.Combine(root, ProceduralFolderName, name);
            if (Directory.Exists(path)) return path;
        }
        return null;
    }

    // Why a procedural dungeon cannot be played yet (null = it can): no folder, no usable rooms, wrong settings files, or its first layout of this
    // run is still being made. A dungeon like that is closed (DungeonCatalog.Entry.IsOpen), so its carrier is not in the Nexus until the folder
    // is fixed or the layout is ready ("layout ready" in the log). The folder part is cached for a few seconds: the catalog asks every time it lists the dungeons.
    public static string? ProceduralProblemOf(DungeonCatalog.Entry entry)
    {
        // The Dig stays the fixed map even if a host file still says procedural: the switch is gone, and closing the carrier
        // would hide the dungeon until that file is saved again. An arena with the flag still has nothing to play.
        if (SteambirdsProcedural.ProceduralRules.ProceduralBlock(entry.Type) == "dig") return null;
        if (!SteambirdsProcedural.ProceduralRules.CanBeProcedural(entry.Type)) return "this dungeon is an arena or only boss fights, it has no rooms to build (untick Procedural)";
        string key = entry.Type + "|" + entry.ProceduralFolder;
        string? problem;
        bool known = false;
        lock (problemCache)
        {
            known = problemCache.TryGetValue(key, out (DateTime At, string? Problem) hit) && (DateTime.UtcNow - hit.At).TotalSeconds < 5;
            problem = known ? problemCache[key].Problem : null;
        }
        if (!known)
        {
            problem = FolderProblem(entry.ProceduralFolder);
            lock (problemCache) problemCache[key] = (DateTime.UtcNow, problem);
        }
        return problem ?? FirstLayoutState(entry);
    }

    // The first layout of this run is made ahead the first time the catalog lists the dungeon (at the start of the server, before anyone logs in);
    // until it is ready, or has failed (the dungeon then plays its fixed map), the dungeon is closed. Later layouts are made ahead too but never
    // close the dungeon again, so the carriers do not come and go. Never waits for the generator.
    private static string? FirstLayoutState(DungeonCatalog.Entry entry)
    {
        lock (preparing)
        {
            if (settled.Contains(entry.Type)) return null;
            if (preparing.Contains(entry.Type)) return "the first layout is being generated";
        }
        logger("PROCEDURAL", entry.Label + ": making the first layout ahead (the carrier appears in the Nexus when it is ready)");
        PrepareNext(entry, (ulong)Math.Max(0L, entry.Seed));
        lock (preparing) return settled.Contains(entry.Type) ? null : "the first layout is being generated";
    }

    private static readonly Dictionary<string, (DateTime At, string? Problem)> problemCache = new Dictionary<string, (DateTime, string?)>(StringComparer.OrdinalIgnoreCase);

    private static string? FolderProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "no rooms folder is chosen";
        string? path = FindProceduralFolder(name);
        if (path == null) return "there is no folder " + ProceduralFolderName + "\\" + name;
        try
        {
            ProceduralFolder folder = ProceduralFolder.Load(path);
            if (folder.Errors.Count > 0) return string.Join("; ", folder.Errors.Take(2));
            List<string> problems = folder.Check();
            return problems.Count > 0 ? string.Join("; ", problems.Take(2)) : null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    // Path, the newest write time and how many files: it changes when a room is added, removed or edited.
    private static string FingerprintOf(string path)
    {
        long newest = 0;
        int count = 0;
        foreach (string file in Directory.EnumerateFiles(path, "*.json", SearchOption.AllDirectories))
        {
            count++;
            newest = Math.Max(newest, File.GetLastWriteTimeUtc(file).Ticks);
        }
        return path + "|" + count + "|" + newest;
    }

    private static string MapIdOf(DungeonCatalog.Entry entry)
    {
        var id = new System.Text.StringBuilder("procedural_");
        foreach (char c in entry.ProceduralFolder.ToLowerInvariant()) id.Append(char.IsLetterOrDigit(c) ? c : '_');
        return id.ToString();
    }

    // The folder, read again when something in it changed. Called with proceduralLock held.
    private static ProceduralFolder LoadFolder(DungeonCatalog.Entry entry, out string fingerprint)
    {
        string? path = FindProceduralFolder(entry.ProceduralFolder);
        if (path == null) throw new InvalidOperationException("there is no folder " + ProceduralFolderName + "\\" + entry.ProceduralFolder);
        fingerprint = FingerprintOf(path);
        if (loadedFolders.TryGetValue(entry.Type, out ProceduralFolder? known) && loadedFingerprints[entry.Type] == fingerprint) return known;

        ProceduralFolder folder = ProceduralFolder.Load(path);
        loadedFolders[entry.Type] = folder;
        loadedFingerprints[entry.Type] = fingerprint;
        logger("PROCEDURAL", "folder " + path + " read: " + folder.Total + " room(s) (start " + folder.Rooms(RoomType.Start).Count + ", common " + folder.Rooms(RoomType.Common).Count +
            ", loot " + folder.Rooms(RoomType.Loot).Count + ", miniboss " + folder.Rooms(RoomType.Miniboss).Count + ", boss " + folder.Rooms(RoomType.Boss).Count +
            ", trophy " + folder.Rooms(RoomType.Trophy).Count + ")");
        foreach (string w in folder.Warnings) logger("PROCEDURAL", "warning: " + w);
        return folder;
    }

    // A new layout, with `seed` or a random one (a few seeds are tried when the generator cannot fit the rooms). Throws with the
    // reason. Called with proceduralLock held.
    private static ReadyLayout MakeLayout(DungeonCatalog.Entry entry, ulong seed)
    {
        ProceduralFolder folder = LoadFolder(entry, out string fingerprint);
        List<string> problems = folder.Check();
        if (problems.Count > 0) throw new InvalidOperationException("the folder cannot generate: " + string.Join("; ", problems));

        var generator = new DungeonGenerator(folder);
        string lastFailure = "";
        for (int attempt = 0; attempt < (seed != 0 ? 1 : SeedTries); attempt++)
        {
            ulong use = seed != 0 ? seed : (ulong)Random.Shared.NextInt64(1, RandomSeedLimit);
            GeneratorResult result = generator.Generate(use);
            if (!result.Ok)
            {
                lastFailure = "seed " + use + ": " + result.Failure;
                logger("PROCEDURAL", entry.Label + ": " + lastFailure);
                continue;
            }
            string mapId = MapIdOf(entry);
            AssembledMap assembled = DungeonAssembler.Assemble(result.Layout!, folder, mapId);
            foreach (string w in assembled.Warnings) logger("PROCEDURAL", entry.Label + " seed " + use + ": " + w);
            foreach (string w in result.Report.Warnings) logger("PROCEDURAL", entry.Label + " seed " + use + ": " + w);
            logger("PROCEDURAL", entry.Label + ": layout ready, " + result.Report.Summary());

            var ready = new ReadyLayout { Fingerprint = fingerprint, Seed = use, MapId = mapId, Text = assembled.ToText() };
            ready.Info = ReadInfo(assembled.Root, use, mapId, result.Report.Summary());
            return ready;
        }
        throw new InvalidOperationException("no layout could be generated (" + lastFailure + ")");
    }

    private static ProceduralInfo ReadInfo(JsonObject root, ulong seed, string mapId, string summary)
    {
        var info = new ProceduralInfo { Seed = seed, MapId = mapId, Summary = summary };
        if (root["layout"] is not JsonObject layout) return info;
        info.BossLabel = layout["boss"]?.GetValue<string>() ?? "";
        info.Direction = layout["direction"]?.GetValue<string>() ?? "";
        foreach (JsonNode? node in layout["reveal"]?.AsArray() ?? new JsonArray())
        {
            if (node is not JsonObject entry || entry["tiles"] is not JsonArray flat) continue;
            var piece = new RevealPiece
            {
                Label = entry["label"]?.GetValue<string>() ?? "",
                Parent = entry["parent"]?.GetValue<string>() ?? "",
                Loop = entry["loop"]?.GetValue<bool>() ?? false
            };
            var tiles = new List<(int A, int B)>();
            for (int i = 0; i + 1 < flat.Count; i += 2) tiles.Add((flat[i]!.GetValue<int>(), flat[i + 1]!.GetValue<int>()));
            piece.Tiles = tiles.ToArray();
            if (tiles.Count > 0)
            {
                piece.MinA = tiles.Min(t => t.A); piece.MaxA = tiles.Max(t => t.A);
                piece.MinB = tiles.Min(t => t.B); piece.MaxB = tiles.Max(t => t.B);
            }
            int index = info.Fog.Pieces.Count;
            info.Fog.Pieces.Add(piece);
            if (piece.Label.Length > 0) info.Fog.PieceOfLabel[piece.Label] = index;
            foreach ((int A, int B) tile in tiles) info.Fog.PieceOfTile[tile] = index;
        }
        foreach (JsonNode? node in layout["rooms"]?.AsArray() ?? new JsonArray())
        {
            if (node is not JsonObject room) continue;
            string label = room["label"]?.GetValue<string>() ?? "";
            if (label.Length == 0) continue;
            info.Rooms[label] = (room["prefix"]?.GetValue<string>() ?? "", room["parent"]?.GetValue<string>() ?? "");
        }
        return info;
    }

    // The map for a new instance. `newLayout` forces another one (/restart new). With seed 0 the layout comes from the one that was
    // made ahead in the background, when there is one, and the next one is started; with a fixed seed every instance has that layout.
    // Throws when the dungeon cannot be generated (the caller falls back to the fixed map).
    private static ProceduralSource LoadProcedural(DungeonCatalog.Entry entry, bool newLayout, Action<string, string> log)
    {
        ReadyLayout layout;
        lock (proceduralLock)
        {
            ProceduralFolder folder = LoadFolder(entry, out string fingerprint);
            ulong fixedSeed = newLayout ? 0UL : (ulong)Math.Max(0L, entry.Seed);
            if (!newLayout && readyLayouts.TryGetValue(entry.Type, out ReadyLayout? waiting) && waiting.Fingerprint == fingerprint && (fixedSeed == 0 || waiting.Seed == fixedSeed))
            {
                layout = waiting;
                if (fixedSeed == 0) readyLayouts.Remove(entry.Type);
            }
            else
            {
                layout = MakeLayout(entry, fixedSeed);
                if (fixedSeed != 0) readyLayouts[entry.Type] = layout;
            }
        }
        lock (preparing) settled.Add(entry.Type);
        if (entry.Seed == 0 || newLayout) PrepareNext(entry);
        return ReadSource(entry, layout, log);
    }

    // A fresh map and dungeon data from the text of a layout (every instance has objects of its own).
    private static ProceduralSource ReadSource(DungeonCatalog.Entry entry, ReadyLayout layout, Action<string, string> log)
    {
        string label = "generated " + layout.MapId + " (seed " + layout.Seed + ")";
        Maps.Map map = Maps.FromText(layout.Text, label);
        DungeonMapData.Loaded data = DungeonMapData.FromText(layout.MapId, label, layout.Text, entry.HealthMultiplier, log);
        return new ProceduralSource { Map = map, Data = data, Info = layout.Info, Text = layout.Text };
    }

    // The next layout is made in the background, outside Game.Lock, so the next instance does not wait for the generator.
    private static void PrepareNext(DungeonCatalog.Entry entry, ulong seed = 0)
    {
        lock (preparing)
        {
            if (!preparing.Add(entry.Type)) return;
        }
        Task.Run(() =>
        {
            try
            {
                lock (proceduralLock)
                {
                    if (readyLayouts.ContainsKey(entry.Type)) return;
                    readyLayouts[entry.Type] = MakeLayout(entry, seed);
                }
            }
            catch (Exception e)
            {
                logger("PROCEDURAL", entry.Label + ": the next layout could not be made ahead: " + e.Message);
            }
            finally
            {
                lock (preparing)
                {
                    preparing.Remove(entry.Type);
                    settled.Add(entry.Type);
                }
            }
        });
    }
}
