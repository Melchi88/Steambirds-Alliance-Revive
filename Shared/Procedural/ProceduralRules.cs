using System;

namespace SteambirdsProcedural;

// Shared rules of the procedural dungeons (docs/procedural-dungeons.md). Compiled into the server and the launcher so the
// generator, the map editor and the preview never disagree.
//
// Geometry in one place:
//   - 1 tile = 12 u = 4 x 4 wall sub-cells of 3 u. A cell (si, sj) is in the tile (si >> 2, sj >> 2).
//   - A room is drawn CLOSED by its own wall ring ('#' inside its tile footprint). Two rooms may touch: their rings then
//     sit side by side (a double wall). A door is only a marker: the assembler opens it when it joins another room.
//   - A door opening is the two central cells (1 and 2) of its boundary tile, through the thickness of the wall.
//   - Between rooms that cannot touch there is a corridor of 1 to 3 tiles (straight, L or Z), one tile wide.
//     corridors.oneTile (the host) makes every connection of the route and of the branches a corridor of exactly 1 tile.

public enum RoomType { Start, Common, Loot, Miniboss, Boss, Trophy }

// Direction out of a room, in the order of a counterclockwise turn on the canvas (u to the right, v up): +u, +v, -u, -v.
public enum Side { PlusU = 0, PlusV = 1, MinusU = 2, MinusV = 3 }

public static class ProceduralRules
{
    public const string RoomFormat = "steambirds-room";
    public const string DungeonFormat = "steambirds-dungeon";

    public const int TileCells = 4;           // sub-cells along one side of a tile
    public const int DoorFirstCell = 1;       // the opening is the cells 1 and 2 of the tile (centered)
    public const int DoorCells = 2;
    public const int MaxDoorThickness = 3;    // a wall thicker than this does not fit in the boundary tile

    public static int TileOf(int cell) => cell >> 2;     // floor division by 4, also for negative cells
    public static int CellIn(int cell) => cell & 3;

    public static string FolderName(RoomType type) => type.ToString().ToLowerInvariant();

    // The dungeons of the game (client terrain types) that are one arena or only the boss fights, with no rooms to join: they cannot be procedural.
    // The Iron Lair (SN-Z), The Arena and The Elder Arena (waves), the Command Center (Viceroy, Meowza), the Three Brothers, the Inner Sanctum
    // and The Urchin's Sea (the Urchin's ring).
    private static readonly string[] noRoomDungeons =
    {
        "DungeonSneezy", "DungeonArena1", "DungeonArena2", "DungeonFinalBoss", "Dungeon3Brothers", "DungeonFinalBoss2", "DungeonOrbitroid"
    };

    // A fixed layout the drill's route is drawn on. A generated layout would move the walls out from under that route.
    private static readonly string[] fixedRouteDungeons = { "DungeonRescue" };

    public static bool CanBeProcedural(string dungeonType) => ProceduralBlock(dungeonType) == null;

    // Why the Procedural switch is not offered. "arena" = one room or only boss fights. "dig" = The Dig, a fixed canyon.
    // Null when the dungeon may be procedural.
    public static string? ProceduralBlock(string dungeonType)
    {
        if (Listed(noRoomDungeons, dungeonType)) return "arena";
        if (Listed(fixedRouteDungeons, dungeonType)) return "dig";
        return null;
    }

    private static bool Listed(string[] names, string dungeonType) =>
        Array.FindIndex(names, t => string.Equals(t, dungeonType, StringComparison.OrdinalIgnoreCase)) >= 0;

    public static bool TryParseType(string? folder, out RoomType type)
    {
        foreach (RoomType t in Enum.GetValues(typeof(RoomType)))
        {
            if (string.Equals(FolderName(t), folder, StringComparison.OrdinalIgnoreCase))
            {
                type = t;
                return true;
            }
        }
        type = RoomType.Common;
        return false;
    }
}

public static class Sides
{
    // Step in tiles (a, b) when leaving through this side. a is the u axis, b the v axis.
    public static (int A, int B) Dir(Side s)
    {
        switch (s)
        {
            case Side.PlusU: return (1, 0);
            case Side.PlusV: return (0, 1);
            case Side.MinusU: return (-1, 0);
            default: return (0, -1);
        }
    }

    public static Side Opposite(Side s) => (Side)(((int)s + 2) & 3);

    // A counterclockwise quarter turn moves +u to +v, +v to -u, -u to -v and -v to +u.
    public static Side Turn(Side s, int quarterTurns) => (Side)(((int)s + quarterTurns) & 3);

    public static bool AlongU(Side s) => s == Side.PlusU || s == Side.MinusU;

    public static string Name(Side s)
    {
        switch (s)
        {
            case Side.PlusU: return "+u";
            case Side.PlusV: return "+v";
            case Side.MinusU: return "-u";
            default: return "-v";
        }
    }

    public static bool TryParse(string? text, out Side side)
    {
        switch ((text ?? "").Trim().ToLowerInvariant())
        {
            case "+u": side = Side.PlusU; return true;
            case "+v": side = Side.PlusV; return true;
            case "-u": side = Side.MinusU; return true;
            case "-v": side = Side.MinusV; return true;
        }
        side = Side.PlusU;
        return false;
    }
}

// How long each corridor shape may be, in tiles between the two rooms (a straight corridor of 0 tiles is two rooms touching).
public sealed class ConnectorLimits
{
    public int StraightMaxTiles { get; set; } = 2;   // straight: 1..2
    public int LMaxTiles { get; set; } = 3;          // L: 1 (only the corner), 2 or 3
    public int ZMaxTiles { get; set; } = 3;          // Z: 2 or 3 (two bends need at least two tiles)
    public int MaxBends { get; set; } = 2;

    public int MaxTiles => Math.Max(StraightMaxTiles, Math.Max(LMaxTiles, ZMaxTiles));
}

public sealed class RoomLimits
{
    public int MaxRoomTiles { get; set; } = 6;       // 6 x 6 tiles for rooms made by the community; the pilot rooms are 3 x 3
    public int MinRoomTiles { get; set; } = 2;       // every part of a room is at least 2 tiles wide (a block of 2 x 2 whole tiles around each tile), so no arm is mistaken for a corridor or a dead end
}
