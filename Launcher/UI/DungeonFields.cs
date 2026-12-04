using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The fields of the settings of a procedural dungeon, as the forms of the launcher show them (every field is the generator's own value: one left alone is not
// written and keeps its default). The two files of a dungeon have two sets, because two different people edit them (Shared\Procedural\DungeonFiles.cs):
//   Host*     Server > Procedural, `_dungeonhost.json`: the shape of the dungeon (the route, the side rooms, the corridors and loops) and the gates
//   Creator*  Room editor > Dungeon, `_dungeonassets.json`: the look of the dungeon, the unit that closes a gate and the limits the rooms and the generator need
// Both sets edit the same merged tree (DungeonSettingsFile.Read); each form saves only its own file.
internal static class DungeonFields
{
    private static readonly GeneratorSettings Defaults = new GeneratorSettings();

    public static FieldSpec Whole(string key, string label, int min, int max, int fallback, string help = "") =>
        new FieldSpec(key, label, FieldKind.Int) { Min = min, Max = max, Default = fallback, Help = help };

    public static FieldSpec Real(string key, string label, double min, double max, double fallback, double step, string help = "", Func<JsonObject, bool>? enabledWhen = null) =>
        new FieldSpec(key, label, FieldKind.Number) { Min = min, Max = max, Default = fallback, Increment = step, Help = help, EnabledWhen = enabledWhen };

    // The chance only matters while rooms are still allowed to touch.
    private static bool RoomsMayTouch(JsonObject root) =>
        !(root["generator"] is JsonObject generator && generator["corridors"] is JsonObject corridors && Json.AsBool(corridors["oneTile"], false));

    public static FieldSpec Flag(string key, string label, bool fallback, string help = "") =>
        new FieldSpec(key, label, FieldKind.Bool) { DefaultBool = fallback, Help = help };

    public static FieldSpec Pick(string key, string label, Func<IEnumerable<string>> choices, bool allowEmpty, string help = "") =>
        new FieldSpec(key, label, FieldKind.Choice) { Choices = choices, AllowEmpty = allowEmpty, Help = help };

    // The direction may be written as "east" or as { side, strength }: the forms edit the second shape, so the first becomes it.
    public static void NormalizeDirection(JsonObject root)
    {
        if (root["generator"] is JsonObject generator && generator["direction"] is JsonValue value && value.TryGetValue(out string? side))
            generator["direction"] = new JsonObject { ["side"] = side, ["strength"] = new GeneratorSettings().DirectionStrength };
    }

    // ------------------------------------------------------------------ the host's (Server > Procedural)

    public static IEnumerable<FieldSpec> HostRoute()
    {
        yield return FieldSpec.Header("Where the route heads");
        yield return Pick("generator.direction.side", "Direction", () => new[] { "any", "random", "east", "west", "north", "south" }, false,
            "any: the route goes wherever it fits. random: the seed picks one of the four sides. east, west, north, south: the whole route stretches that way (east is to the right of the map, north is up).");
        yield return Real("generator.direction.strength", "Pull towards it", 0, 1, Defaults.DirectionStrength, 0.1,
            "How hard the route pulls towards the direction: 0 = not at all, 1 = every room takes the door that advances most whenever it has one. Only the main route is steered; the branches go wherever they fit.");
        yield return FieldSpec.Header("The route, from the start to the boss");
        yield return Whole("generator.mainPath.min", "Common rooms, at least", 0, 60, Defaults.MainPath.Min, "Common rooms on the main route between the start and the boss.");
        yield return Whole("generator.mainPath.max", "Common rooms, at most", 0, 60, Defaults.MainPath.Max);
        yield return Whole("generator.minibosses.min", "Minibosses, at least", 0, 20, Defaults.MiniBosses.Min, "Miniboss rooms on the main route.");
        yield return Whole("generator.minibosses.max", "Minibosses, at most", 0, 20, Defaults.MiniBosses.Max);
    }

    public static IEnumerable<FieldSpec> HostSideRooms()
    {
        yield return FieldSpec.Header("Loot rooms (always there)");
        yield return Whole("generator.lootRooms.min", "At least", 0, 20, Defaults.LootRooms.Min, "0 allows a dungeon with no loot room at all.");
        yield return Whole("generator.lootRooms.max", "At most", 0, 20, Defaults.LootRooms.Max);
        yield return Real("generator.lootRooms.perRooms", "One for every (common rooms)", 0.5, 20, Defaults.LootPerRooms, 0.5, "The count follows the length of the route: round(common rooms / this), kept between the two values above.");
        yield return Whole("generator.lootRooms.branchLength.min", "Common rooms before it, at least", 0, 6, Defaults.LootBranchLength.Min, "Common rooms on the branch before the loot room (0 = the loot room hangs straight on the route).");
        yield return Whole("generator.lootRooms.branchLength.max", "Common rooms before it, at most", 0, 6, Defaults.LootBranchLength.Max);
        yield return Real("generator.lootRooms.window.from", "Hangs on the route from", 0, 1, Defaults.LootWindowFrom, 0.05, "The part of the route a loot branch may hang on, as a share of it: 0 = the start, 1 = the boss. Rooms outside it only when nothing inside fits.");
        yield return Real("generator.lootRooms.window.to", "Hangs on the route to", 0, 1, Defaults.LootWindowTo, 0.05);
        yield return Real("generator.lootRooms.lateBias", "Later rooms are likelier", 0, 20, Defaults.LootLateBias, 0.5, "The last candidate weighs 1 + this times the first.");
        yield return Real("generator.lootRooms.minibossBias", "Before a miniboss is likelier", 0, 20, Defaults.LootMinibossBias, 0.5, "The room just before a miniboss weighs this much more.");
        yield return FieldSpec.Header("Trophy rooms (at the end of other branches)");
        yield return Whole("generator.trophyRooms.min", "At least", 0, 20, Defaults.TrophyRooms.Min);
        yield return Whole("generator.trophyRooms.max", "At most", 0, 20, Defaults.TrophyRooms.Max);
        yield return FieldSpec.Header("Other branches");
        yield return Whole("generator.branches.min", "Branches, at least", 0, 20, Defaults.Branches.Min, "Branches besides the loot ones.");
        yield return Whole("generator.branches.max", "Branches, at most", 0, 20, Defaults.Branches.Max);
        yield return Whole("generator.branches.length.min", "Rooms in a branch, at least", 1, 10, Defaults.BranchLength.Min, "The trophy room counts.");
        yield return Whole("generator.branches.length.max", "Rooms in a branch, at most", 1, 10, Defaults.BranchLength.Max);
        yield return Whole("generator.branches.perRoom", "Branches on one route room", 1, 4, Defaults.BranchesPerRoom, "How many branches may hang on the same route room (left and right).");
    }

    public static IEnumerable<FieldSpec> HostCorridors()
    {
        yield return FieldSpec.Header("Corridors");
        yield return Flag("generator.corridors.oneTile", "Always a corridor of one tile", false,
            "Rooms never touch. Every connection of the route and of the branches is a corridor of one tile; a door that cannot be joined that way is not used. The chance below does nothing while this is on. Doors that end up touching do not open by themselves. Extra loops still use their own corridor.");
        yield return Real("generator.corridors.chance", "Corridor between rooms that could touch", 0, 1, Defaults.CorridorChance, 0.05, "Rooms touch when they can; this is how often a connection that could touch takes a corridor of one tile instead, for variety.", RoomsMayTouch);
        yield return FieldSpec.Header("Loops (a second way between two rooms)");
        yield return Flag("generator.loops.touching", "Doors that touch open by themselves", Defaults.TouchingLoops, "Free doors of different rooms that end up touching and lined up open by themselves.");
        yield return Whole("generator.loops.min", "Extra loops, at least", 0, 20, Defaults.Loops.Min, "More loops tried with a corridor.");
        yield return Whole("generator.loops.max", "Extra loops, at most", 0, 20, Defaults.Loops.Max);
        yield return Real("generator.loops.reconnectChance", "Chance of each loop", 0, 1, Defaults.ReconnectChance, 0.05);
    }

    public static IEnumerable<FieldSpec> HostGates()
    {
        yield return FieldSpec.Header("Gates at the entrance of rooms");
        yield return new FieldSpec("doors.gates.mode", "Which rooms get a gate", FieldKind.Steps)
        {
            Choices = () => new[] { "none", "bosses", "random", "all" },
            ChoiceLabel = id => id switch
            {
                "none" => L.T("No gates"),
                "bosses" => L.T("Boss and minibosses"),
                "random" => L.T("Some at random"),
                _ => L.T("Every room")
            },
            AllowEmpty = false,
            Reader = o => o["doors"]?["gates"]?["mode"] is JsonValue v && v.TryGetValue(out string? mode) && mode != null ? mode : "bosses",
            Help = "none: no gates. bosses: the boss and the minibosses. random: also each other room with the chance below. all: every room. A loot room always has one when the switch below is on."
        };
        yield return Real("doors.gates.density", "Chance for the other rooms (random)", 0, 1, new DoorSettings().Density, 0.05, "Only for the random mode: the chance of a gate at each room besides the boss and the minibosses.");
        yield return Flag("doors.lootGate", "A loot room always has a gate", new DoorSettings().LootGate, "The room before the loot is closed until the room it hangs on is cleared.");
    }

    // ------------------------------------------------------------------ the creator's (Room editor > Dungeon)

    public static IEnumerable<FieldSpec> CreatorLook(Func<IEnumerable<string>> typeIds)
    {
        yield return new FieldSpec("name", "Name", FieldKind.Text) { Help = "The name of the dungeon, as the host and the players see it." };
        yield return new FieldSpec("terrain", "Terrain (game)", FieldKind.Text) { ReadOnly = true, Help = "The terrain of the game this dungeon is drawn with (DungeonBomb...). It is part of what the dungeon is, so it is not edited here." };
        yield return Whole("territory", "Territory", 0, 100000, 0, "The territory number of the game for this terrain.");
        yield return new FieldSpec("key", "Key item", FieldKind.Text) { Help = "The key item that opens this dungeon when the entry mode asks for keys (key_bomb...)." };
        yield return Pick("doors.gateType", "Gate unit", typeIds, true, "The unit type of the gate (one of the unit types of the Units tab). Empty = no gates at all.");
        yield return new FieldSpec("note", "Note", FieldKind.MultiText) { Help = "A note for whoever edits the dungeon. Nothing reads it." };
    }

    public static IEnumerable<FieldSpec> CreatorLimits()
    {
        yield return FieldSpec.Header("Size");
        yield return Whole("generator.minRoomTiles", "Smallest room (tiles)", 2, 6, Defaults.MinRoomTiles, "Every part of a room is at least this many tiles wide, so no arm is mistaken for a corridor or a dead end.");
        yield return Whole("generator.maxRoomTiles", "Biggest room (tiles)", 2, 12, Defaults.MaxRoomTiles, "The biggest room the community may make, on either side.");
        yield return Whole("generator.maxExtentTiles", "Biggest layout (tiles)", 8, 200, Defaults.MaxExtentTiles, "The biggest the whole dungeon may be, on either axis.");
        yield return FieldSpec.Header("Corridors (tiles between two rooms that do not touch)");
        yield return Whole("generator.corridors.straightMax", "Straight, up to (tiles)", 1, 6, Defaults.StraightMax);
        yield return Whole("generator.corridors.lMax", "L-shaped, up to (tiles)", 1, 8, Defaults.LMax);
        yield return Whole("generator.corridors.zMax", "Z-shaped, up to (tiles)", 2, 8, Defaults.ZMax);
        yield return Whole("generator.corridors.maxBends", "Bends, at most", 0, 4, Defaults.MaxBends);
        yield return Whole("generator.loops.maxTiles", "Loop corridor, up to (tiles)", 1, 30, Defaults.LoopMaxTiles, "A loop never shortens the way from the start to the boss and never goes through a gated boss, miniboss or trophy room; its corridor has no gate.");
        yield return FieldSpec.Header("Search limits (the same on every PC)");
        yield return Whole("generator.attemptsPerRoom", "Attempts per room", 1, 500, Defaults.AttemptsPerRoom, "How many ways to hang a room are tried before the generator backs up.");
        yield return Whole("generator.maxRestarts", "Restarts", 0, 100, Defaults.MaxRestarts, "How many times a layout that did not work out is thrown away and made again.");
        yield return Whole("generator.maxTrials", "Placements tried", 100, 1000000, Defaults.MaxTrials, "The most placements one generation may try.");
        yield return Whole("generator.maxMillis", "Time limit (ms)", 50, 60000, Defaults.MaxMillis, "A safety net only: a generation that runs out of time fails.");
    }
}
