using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// "Play test this room": a layout of that one room (its doors closed, the start of the map in its middle, the exit when it is a boss room) assembled into
// a map by the same assembler the server uses, to be opened in the game through the map test server.
internal static class RoomPlayTest
{
    // The text of the map of the room alone. Throws InvalidOperationException with the reason when it cannot be made.
    public static string MapText(string dungeon, RoomFile room)
    {
        string? path = ProceduralPreview.PathOf(dungeon);
        if (path == null) throw new InvalidOperationException(L.F("there is no folder procedural_dungeons\\{0}", dungeon));
        ProceduralFolder folder = ProceduralFolder.Load(path);
        if (folder.Errors.Count > 0) throw new InvalidOperationException(string.Join("; ", folder.Errors));

        var builder = new LayoutBuilder(folder.Settings.ToConnectorLimits(), folder.Settings.ToLoopLimits(), folder.Settings.Generator.MaxExtentTiles);
        builder.AddFirst(room, 0);
        var layout = new GeneratedLayout
        {
            Builder = builder,
            Roles = new[] { new RoomRole { RoomIndex = 0, Type = room.Type, RouteIndex = 0 } },
            Seed = 1,
            RouteLength = 1,
            Gated = new[] { false }
        };
        return DungeonAssembler.Assemble(layout, folder, "room_test_" + room.Id).ToText();
    }

    // Where the map of a room test is saved (a private folder, outside the release).
    public static string FileOf(string dungeon, string roomId)
    {
        string directory = Path.Combine(LauncherPaths.ServerFolder, "maptest", "layouts");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, dungeon + "_room_" + roomId + ".json");
    }
}
