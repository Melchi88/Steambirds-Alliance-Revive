using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// An enemy of a room as the sheet and the preview of the Room editor draw it.
internal sealed class RoomPlacement
{
    public string Type = "";
    public double U;
    public double V;
    public double Rot = 315;
}

// What the Rooms page of the Room editor shows about one room file: its name, its floor and doors (for the drawing), how many doors and enemies it has and what
// the server's own parser (RoomFile.Parse) says about it. The file is read and parsed once; nothing is drawn from the text again. `Room` is null when the floor
// cannot be read at all (then `Problem` says why); a room with other errors still has its floor and doors, so it is drawn (in red in the list).
internal sealed class RoomSummary
{
    public string Path = "";
    public string Id = "";
    public RoomType Type;
    public string Name = "";
    public RoomFile? Room;
    public string Problem = "";       // why the room is out of the draw ("" = it is in)
    public string Warning = "";
    public int DoorCount;
    public List<RoomPlacement> Enemies = new List<RoomPlacement>();
    public int MinA, MaxA, MinB, MaxB;     // the tiles of the floor

    public int TilesA => Room == null ? 0 : MaxA - MinA + 1;
    public int TilesB => Room == null ? 0 : MaxB - MinB + 1;
    public string Size => Room == null ? "" : TilesA + " x " + TilesB;
    public string Title => Name.Length > 0 ? Name : Id;

    public static RoomSummary Load(string path, RoomType type, RoomLimits limits)
    {
        string id = System.IO.Path.GetFileNameWithoutExtension(path);
        var summary = new RoomSummary { Path = path, Id = id, Type = type };
        string text;
        try
        {
            text = TextFiles.ReadKeepingBom(path, out _);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            summary.Problem = e.Message;
            return summary;
        }
        RoomParse parsed = RoomFile.Parse(text, id, type, limits);
        summary.Problem = string.Join("; ", parsed.Errors);
        summary.Warning = string.Join("; ", parsed.Warnings);
        if (parsed.Room == null) return summary;

        RoomFile room = parsed.Room;
        summary.Room = room;
        summary.Name = room.Name == id ? "" : room.Name;
        var tiles = room.Footprint;
        summary.MinA = tiles.Min(t => t.A);
        summary.MaxA = tiles.Max(t => t.A);
        summary.MinB = tiles.Min(t => t.B);
        summary.MaxB = tiles.Max(t => t.B);
        summary.DoorCount = room.Source["doors"] is JsonArray doors ? doors.Count : 0;
        if (room.Source["encounters"] is JsonArray encounters)
        {
            foreach (JsonNode? e in encounters)
            {
                if (e is not JsonObject encounter || encounter["enemies"] is not JsonArray groups) continue;
                foreach (JsonNode? g in groups)
                {
                    if (g is not JsonObject group) continue;
                    string unit = Text(group["type"]);
                    foreach (JsonNode? p in group["pos"] as JsonArray ?? new JsonArray())
                    {
                        if (p is not JsonObject pos) continue;
                        summary.Enemies.Add(new RoomPlacement { Type = unit, U = Number(pos["u"], 0), V = Number(pos["v"], 0), Rot = Number(pos["rot"], 315) });
                    }
                }
            }
        }
        return summary;
    }

    private static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";

    private static double Number(JsonNode? node, double fallback) => node is JsonValue v && v.TryGetValue(out double d) ? d : fallback;
}
