using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using SteambirdsShared;

namespace SteambirdsProcedural;

// The rooms of one procedural dungeon: `procedural_dungeons\<dungeon>\{start,common,loot,miniboss,boss,trophy}\*.json` plus
// `_dungeonassets.json` and `_dungeonhost.json` (DungeonFiles). The type of a room is the folder it is in, the id is the file name. A file that starts with `_` is ignored,
// and a room that does not pass its checks is skipped with a warning: one broken file never takes the dungeon down.
public sealed class ProceduralFolder
{
    private readonly Dictionary<RoomType, List<RoomFile>> rooms = new Dictionary<RoomType, List<RoomFile>>();

    public string Path { get; private set; } = "";
    public DungeonSettings Settings { get; private set; } = DungeonSettings.Defaults();
    public List<string> Errors { get; } = new List<string>();     // the folder cannot be used
    public List<string> Warnings { get; } = new List<string>();   // rooms that were skipped, and the like

    public ProceduralFolder()
    {
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) rooms[type] = new List<RoomFile>();
    }

    // Rooms of a type, in the order of their ids (ordinal).
    public IReadOnlyList<RoomFile> Rooms(RoomType type) => rooms[type];

    // Rooms the generator may pick (weight above 0).
    public int Usable(RoomType type) => rooms[type].Count(r => r.Weight > 0);

    public int Total => rooms.Values.Sum(l => l.Count);

    public static ProceduralFolder FromRooms(DungeonSettings settings, IEnumerable<RoomFile> list)
    {
        var folder = new ProceduralFolder { Settings = settings };
        foreach (RoomFile room in list) folder.Add(room);
        folder.Sort();
        return folder;
    }

    public static ProceduralFolder Load(string folderPath)
    {
        var folder = new ProceduralFolder { Path = folderPath };
        if (!Directory.Exists(folderPath))
        {
            folder.Errors.Add(Msg.F("the folder does not exist: {0}", folderPath));
            return folder;
        }

        string assetsFile = System.IO.Path.Combine(folderPath, DungeonFiles.AssetsFile);
        string hostFile = System.IO.Path.Combine(folderPath, DungeonFiles.HostFile);
        if (!File.Exists(assetsFile)) folder.Warnings.Add(Msg.F("there is no {0}: the default settings are used", DungeonFiles.AssetsFile));
        if (!File.Exists(hostFile)) folder.Warnings.Add(Msg.F("there is no {0}: the default settings are used (no AI for the unit types: they run the generic chase)", DungeonFiles.HostFile));
        var errors = new List<string>();
        JsonObject? merged = DungeonFiles.MergeTexts(File.Exists(assetsFile) ? ReadText(assetsFile) : null, File.Exists(hostFile) ? ReadText(hostFile) : null, errors);
        if (merged != null)
        {
            DungeonSettings? settings = DungeonSettings.Parse(merged.ToJsonString(), errors);
            if (settings != null) folder.Settings = settings;
        }
        folder.Errors.AddRange(errors);
        if (folder.Errors.Count > 0) return folder;

        // A type nobody gave an AI or a formation runs the generic chase: right for an enemy, a surprise for a wall or a barrel.
        foreach (string id in folder.Settings.TypeNames)
        {
            if (folder.Settings.Source["types"] is JsonObject types && types[id] is JsonObject type && type["ai"] == null && type["formation"] == null)
                folder.Warnings.Add(Msg.F("the unit type '{0}' has no AI or formation in {1}: it runs the generic chase", id, DungeonFiles.HostFile));
        }

        RoomLimits limits = folder.Settings.ToRoomLimits();
        foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
        {
            string typeFolder = System.IO.Path.Combine(folderPath, ProceduralRules.FolderName(type));
            if (!Directory.Exists(typeFolder)) continue;
            var files = Directory.GetFiles(typeFolder, "*.json").Select(System.IO.Path.GetFileName).Where(n => n != null && !n!.StartsWith("_", StringComparison.Ordinal))
                .Select(n => n!).OrderBy(n => n, StringComparer.Ordinal).ToList();
            foreach (string file in files)
            {
                string id = System.IO.Path.GetFileNameWithoutExtension(file);
                RoomParse parsed = RoomFile.Parse(ReadText(System.IO.Path.Combine(typeFolder, file)), id, type, limits);
                string label = ProceduralRules.FolderName(type) + "\\" + file;
                foreach (string warning in parsed.Warnings) folder.Warnings.Add(label + ": " + warning);
                if (!parsed.Ok)
                {
                    folder.Warnings.Add(Msg.F("room skipped, {0}: {1}", label, string.Join("; ", parsed.Errors)));
                    continue;
                }
                folder.Add(parsed.Room!);
            }
        }
        folder.Sort();
        return folder;
    }

    private static string ReadText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private void Add(RoomFile room)
    {
        if (rooms.Values.Any(l => l.Any(r => string.Equals(r.Id, room.Id, StringComparison.Ordinal))))
        {
            Warnings.Add(Msg.F("room skipped, {0}: another room has the same id (the ids are the file names; keep them unique in the dungeon)", room.Id));
            return;
        }
        var known = new HashSet<string>(Settings.TypeNames, StringComparer.Ordinal);
        // a gate may name one of the game's destroyable walls without the dungeon declaring it: the server makes its unit
        List<string> missing = room.TypesUsed.Where(t => !known.Contains(t) && !SteambirdsShared.DungeonWalls.IsWall(t)).OrderBy(t => t, StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            Warnings.Add(Msg.F("room skipped, {0}: it names unit types that are not in the \"types\" of {1} ({2})", room.Id, DungeonFiles.AssetsFile, string.Join(", ", missing)));
            return;
        }
        rooms[room.Type].Add(room);
    }

    private void Sort()
    {
        foreach (List<RoomFile> list in rooms.Values) list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    // What the dungeon needs before a layout can be made. Empty = it can generate.
    public List<string> Check()
    {
        var problems = new List<string>(Errors);
        if (Usable(RoomType.Start) == 0) problems.Add(Msg.T("no usable room in the \"start\" folder"));
        if (Usable(RoomType.Boss) == 0) problems.Add(Msg.T("no usable room in the \"boss\" folder"));
        if (Settings.Generator.MainPath.Min > 0 && Usable(RoomType.Common) == 0) problems.Add(Msg.T("no usable room in the \"common\" folder"));
        if (Settings.Generator.LootRooms.Min > 0 && Usable(RoomType.Loot) == 0)
            problems.Add(Msg.T("no usable room in the \"loot\" folder (every dungeon has loot rooms; set generator.lootRooms.min to 0 to go without them)"));
        string gateType = Settings.Doors.GateType;
        if (gateType.Length > 0 && !Settings.TypeNames.Contains(gateType)) problems.Add(Msg.F("doors.gateType '{0}' is not one of the \"types\" of {1}", gateType, DungeonFiles.AssetsFile));
        return problems;
    }
}
