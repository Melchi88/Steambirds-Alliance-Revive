using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SteambirdsProcedural;

// The rooms of one procedural dungeon: `procedural_dungeons\<dungeon>\{start,common,loot,miniboss,boss,trophy}\*.json` plus
// `_dungeon.json`. The type of a room is the folder it is in, the id is the file name. A file that starts with `_` is ignored,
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
            folder.Errors.Add("the folder does not exist: " + folderPath);
            return folder;
        }

        string settingsFile = System.IO.Path.Combine(folderPath, "_dungeon.json");
        if (File.Exists(settingsFile))
        {
            var errors = new List<string>();
            DungeonSettings? settings = DungeonSettings.Parse(ReadText(settingsFile), errors);
            if (settings == null) folder.Errors.AddRange(errors);
            else folder.Settings = settings;
        }
        else
        {
            folder.Warnings.Add("there is no _dungeon.json: the default settings are used");
        }
        if (folder.Errors.Count > 0) return folder;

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
                    folder.Warnings.Add("room skipped, " + label + ": " + string.Join("; ", parsed.Errors));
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
            Warnings.Add("room skipped, " + room.Id + ": another room has the same id (the ids are the file names; keep them unique in the dungeon)");
            return;
        }
        var known = new HashSet<string>(Settings.TypeNames, StringComparer.Ordinal);
        List<string> missing = room.TypesUsed.Where(t => !known.Contains(t)).OrderBy(t => t, StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            Warnings.Add("room skipped, " + room.Id + ": it names unit types that are not in the \"types\" of _dungeon.json (" + string.Join(", ", missing) + ")");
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
        if (Usable(RoomType.Start) == 0) problems.Add("no usable room in the \"start\" folder");
        if (Usable(RoomType.Boss) == 0) problems.Add("no usable room in the \"boss\" folder");
        if (Settings.Generator.MainPath.Min > 0 && Usable(RoomType.Common) == 0) problems.Add("no usable room in the \"common\" folder");
        if (Settings.Generator.LootRooms.Min > 0 && Usable(RoomType.Loot) == 0)
            problems.Add("no usable room in the \"loot\" folder (every dungeon has loot rooms; set generator.lootRooms.min to 0 to go without them)");
        string gateType = Settings.Doors.GateType;
        if (gateType.Length > 0 && !Settings.TypeNames.Contains(gateType)) problems.Add("doors.gateType '" + gateType + "' is not one of the \"types\" of _dungeon.json");
        return problems;
    }
}
