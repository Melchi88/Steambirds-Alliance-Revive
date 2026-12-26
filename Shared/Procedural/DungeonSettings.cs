using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsShared;
using static SteambirdsProcedural.ProceduralJson;

namespace SteambirdsProcedural;

public sealed class IntRange
{
    public int Min { get; set; }
    public int Max { get; set; }

    public IntRange(int min, int max)
    {
        Min = min;
        Max = max;
    }
}

// What the generator reads from the `generator` section of a dungeon's settings (the two files `_dungeonassets.json` and `_dungeonhost.json`, merged by
// DungeonFiles: the creator's limits and the host's shape of the dungeon). Every value has a default, so a
// missing section or value is fine; a wrong one is an error (the dungeon then falls back to its fixed map).
public sealed class GeneratorSettings
{
    // Rooms on the main route between the start and the boss, by type.
    public IntRange MainPath { get; set; } = new IntRange(4, 6);          // common rooms
    public IntRange MiniBosses { get; set; } = new IntRange(1, 2);

    // The way the map grows: the main route heads for one side (the layout stretches that way). `Any` leaves it free; `Random`
    // lets the seed pick one of the four; the others fix it. DirectionStrength says how hard the route pulls that way: 0 =
    // not at all, 1 = every step takes the door that advances most whenever a room has one. Only the main route is steered;
    // the branches go wherever they fit.
    public RouteDirection Direction { get; set; } = RouteDirection.Any;
    public double DirectionStrength { get; set; } = 0.8;

    // Loot rooms: side rooms at the end of a branch, and always there: if one cannot be placed the whole route is thrown away
    // and made again (a branch of the loot room alone is the last resort). The count follows the length: round(common rooms /
    // LootPerRooms), kept between Min and Max (Min 0 allows a dungeon with no loot rooms at all). The branch hangs on a common
    // room of the route inside the window (a share of the route, 0 = start, 1 = boss; rooms outside it only when nothing
    // inside fits); rooms later on the route are likelier (LateBias) and so is the room just before a miniboss (MinibossBias).
    public IntRange LootRooms { get; set; } = new IntRange(1, 4);
    public double LootPerRooms { get; set; } = 2.5;
    public IntRange LootBranchLength { get; set; } = new IntRange(0, 1);  // common rooms before the loot room
    public double LootWindowFrom { get; set; } = 0.0;                     // the whole route by default: the weights below favour the end
    public double LootWindowTo { get; set; } = 1.0;
    public double LootLateBias { get; set; } = 4.0;                       // the last candidate weighs 1 + LateBias times the first
    public double LootMinibossBias { get; set; } = 3.0;                   // the room just before a miniboss weighs this much more

    public IntRange TrophyRooms { get; set; } = new IntRange(0, 2);       // at the end of some of the other branches
    public IntRange Branches { get; set; } = new IntRange(1, 3);          // branches besides the loot ones
    public IntRange BranchLength { get; set; } = new IntRange(1, 3);      // rooms in a branch (the trophy room counts)
    public int BranchesPerRoom { get; set; } = 2;                         // how many branches may hang on one route room (left and right)

    // Corridors (tiles between two rooms that do not touch). Rooms touch when they can; Chance is how often a connection that
    // could touch takes a corridor of 1 tile instead, for variety. OneTile forces that corridor on every connection of the
    // route and of the branches (rooms never touch; a door that cannot be joined by one tile is not used) and Chance does nothing.
    public int StraightMax { get; set; } = 2;
    public int LMax { get; set; } = 3;
    public int ZMax { get; set; } = 3;
    public int MaxBends { get; set; } = 2;
    public double CorridorChance { get; set; } = 0.25;
    public bool OneTile { get; set; }

    // Loops: free doors of different rooms that end up touching and aligned open by themselves (Touching); `Loops` is how many
    // more are tried with a corridor of up to LoopMaxTiles, each made with the chance ReconnectChance. A loop never shortens the
    // way from the start to the boss and never goes through a gated boss, miniboss or trophy room; a corridor of a loop has no gate.
    public bool TouchingLoops { get; set; } = true;
    public IntRange Loops { get; set; } = new IntRange(0, 3);
    public int LoopMaxTiles { get; set; } = 10;
    public double ReconnectChance { get; set; } = 0.5;

    public int MinRoomTiles { get; set; } = 2;      // every part of a room is at least this many tiles wide (no arm narrower than this)
    public int MaxRoomTiles { get; set; } = 6;      // the biggest room of the community
    public int MaxExtentTiles { get; set; } = 40;   // the biggest layout, in tiles, on either axis
    public int AttemptsPerRoom { get; set; } = 24;
    public int MaxRestarts { get; set; } = 8;
    public int MaxTrials { get; set; } = 20000;     // placements tried in one generation (the same on every PC)
    public int MaxMillis { get; set; } = 500;       // safety net only: a generation that runs out of time fails
}

public enum GateMode { None, Bosses, Random, All }

// Where the main route heads (canvas: u to the right = east, v up = north).
public enum RouteDirection { Any, Random, East, West, North, South }

public static class RouteDirections
{
    public static bool TryParse(string? text, out RouteDirection direction)
    {
        switch ((text ?? "").Trim().ToLowerInvariant())
        {
            case "any": case "none": direction = RouteDirection.Any; return true;
            case "random": direction = RouteDirection.Random; return true;
            case "east": case "+u": direction = RouteDirection.East; return true;
            case "west": case "-u": direction = RouteDirection.West; return true;
            case "north": case "+v": direction = RouteDirection.North; return true;
            case "south": case "-v": direction = RouteDirection.South; return true;
        }
        direction = RouteDirection.Any;
        return false;
    }

    // The side a fixed direction heads for. Any and Random have none until the seed picks one.
    public static bool TrySide(RouteDirection direction, out Side side)
    {
        switch (direction)
        {
            case RouteDirection.East: side = Side.PlusU; return true;
            case RouteDirection.West: side = Side.MinusU; return true;
            case RouteDirection.North: side = Side.PlusV; return true;
            case RouteDirection.South: side = Side.MinusV; return true;
        }
        side = Side.PlusU;
        return false;
    }

    public static string Name(Side side) => side switch { Side.PlusU => "east", Side.MinusU => "west", Side.PlusV => "north", _ => "south" };
}

// The gates at the entrance of rooms (`doors`: the unit that closes a gate is the creator's, which rooms get one is the host's). Which rooms are gated is decided by the generator, so the
// loops can respect it; the assembler places the gates.
public sealed class DoorSettings
{
    public string GateType { get; set; } = "";       // the unit of the gate (a type of the dungeon); empty = no gates at all
    public GateMode Mode { get; set; } = GateMode.Bosses;
    public double Density { get; set; } = 0.35;      // Random mode: the chance of a gate at each room besides the boss and the minibosses
    public bool LootGate { get; set; } = true;       // a loot room always has a gate at its entrance
}

public sealed class DungeonSettings
{
    public string Name { get; private set; } = "";
    public GeneratorSettings Generator { get; private set; } = new GeneratorSettings();
    public DoorSettings Doors { get; private set; } = new DoorSettings();
    public JsonObject Source { get; private set; } = new JsonObject();

    // The unit types of the dungeon (the keys of `types`): the rooms only name them.
    public IReadOnlyCollection<string> TypeNames
    {
        get
        {
            var names = new List<string>();
            if (Source["types"] is JsonObject types)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in types) names.Add(pair.Key);
            }
            return names;
        }
    }

    public static DungeonSettings Defaults() => new DungeonSettings();

    public ConnectorLimits ToConnectorLimits() => new ConnectorLimits
    {
        StraightMaxTiles = Generator.StraightMax, LMaxTiles = Generator.LMax, ZMaxTiles = Generator.ZMax, MaxBends = Generator.MaxBends
    };

    // The corridors of the loops: any of the three shapes, up to LoopMaxTiles.
    public ConnectorLimits ToLoopLimits() => new ConnectorLimits
    {
        StraightMaxTiles = Generator.LoopMaxTiles, LMaxTiles = Generator.LoopMaxTiles, ZMaxTiles = Generator.LoopMaxTiles, MaxBends = Generator.MaxBends
    };

    public RoomLimits ToRoomLimits() => new RoomLimits { MaxRoomTiles = Generator.MaxRoomTiles, MinRoomTiles = Generator.MinRoomTiles };

    // Reads the merged settings (DungeonFiles.Merge). Returns null (with the reasons in `errors`) when they cannot be used.
    public static DungeonSettings? Parse(string text, List<string> errors)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(text, null, Options) as JsonObject;
        }
        catch (JsonException e)
        {
            errors.Add(Msg.F("the dungeon settings are not valid JSON: {0}", e.Message));
            return null;
        }
        if (root == null)
        {
            errors.Add(Msg.T("the dungeon settings are not a JSON object"));
            return null;
        }
        if (root["format"] != null && Text(root["format"]) != ProceduralRules.DungeonFormat)
            errors.Add(Msg.F("the dungeon settings: \"format\" must be \"{0}\"", ProceduralRules.DungeonFormat));

        var settings = new DungeonSettings { Name = Text(root["name"]), Source = root };
        if (root["generator"] is JsonObject g) ReadGenerator(g, settings.Generator, errors);
        if (root["doors"] is JsonObject doors) ReadDoors(doors, settings.Doors, errors);
        Validate(settings.Generator, settings.Doors, errors);
        return errors.Count == 0 ? settings : null;
    }

    private static void ReadGenerator(JsonObject g, GeneratorSettings s, List<string> errors)
    {
        ReadRange(g, "mainPath", s.MainPath, errors);
        ReadRange(g, "minibosses", s.MiniBosses, errors);
        ReadRange(g, "trophyRooms", s.TrophyRooms, errors);
        ReadDirection(g["direction"], s, errors);

        if (g["lootRooms"] is JsonObject loot)
        {
            ReadRange(g, "lootRooms", s.LootRooms, errors);
            ReadDouble(loot, "perRooms", v => s.LootPerRooms = v, errors, "generator.lootRooms");
            ReadRange(loot, "branchLength", s.LootBranchLength, errors);
            if (loot["window"] is JsonObject window)
            {
                ReadDouble(window, "from", v => s.LootWindowFrom = v, errors, "generator.lootRooms.window");
                ReadDouble(window, "to", v => s.LootWindowTo = v, errors, "generator.lootRooms.window");
            }
            else if (loot["window"] != null) errors.Add(Msg.T("generator.lootRooms.window must be {\"from\", \"to\"}"));
            ReadDouble(loot, "lateBias", v => s.LootLateBias = v, errors, "generator.lootRooms");
            ReadDouble(loot, "minibossBias", v => s.LootMinibossBias = v, errors, "generator.lootRooms");
        }
        else if (g["lootRooms"] != null) ReadRange(g, "lootRooms", s.LootRooms, errors);

        if (g["branches"] is JsonObject branches)
        {
            ReadRange(g, "branches", s.Branches, errors);
            ReadRange(branches, "length", s.BranchLength, errors);
            ReadInt(branches, "perRoom", v => s.BranchesPerRoom = v, errors, "generator.branches");
        }
        else if (g["branches"] != null) ReadRange(g, "branches", s.Branches, errors);

        if (g["corridors"] is JsonObject corridors)
        {
            ReadInt(corridors, "straightMax", v => s.StraightMax = v, errors, "generator.corridors");
            ReadInt(corridors, "lMax", v => s.LMax = v, errors, "generator.corridors");
            ReadInt(corridors, "zMax", v => s.ZMax = v, errors, "generator.corridors");
            ReadInt(corridors, "maxBends", v => s.MaxBends = v, errors, "generator.corridors");
            ReadDouble(corridors, "chance", v => s.CorridorChance = v, errors, "generator.corridors");
            if (corridors["oneTile"] != null)
            {
                if (Bool(corridors["oneTile"], out bool oneTile)) s.OneTile = oneTile;
                else errors.Add(Msg.T("generator.corridors.oneTile must be true or false"));
            }
        }
        else if (g["corridors"] != null) errors.Add(Msg.T("generator.corridors must be an object"));

        if (g["loops"] is JsonObject loops)
        {
            ReadRange(g, "loops", s.Loops, errors);
            if (loops["touching"] != null)
            {
                if (Bool(loops["touching"], out bool touching)) s.TouchingLoops = touching;
                else errors.Add(Msg.T("generator.loops.touching must be true or false"));
            }
            ReadInt(loops, "maxTiles", v => s.LoopMaxTiles = v, errors, "generator.loops");
            ReadDouble(loops, "reconnectChance", v => s.ReconnectChance = v, errors, "generator.loops");
        }
        else if (g["loops"] != null) ReadRange(g, "loops", s.Loops, errors);

        ReadInt(g, "minRoomTiles", v => s.MinRoomTiles = v, errors, "generator");
        ReadInt(g, "maxRoomTiles", v => s.MaxRoomTiles = v, errors, "generator");
        ReadInt(g, "maxExtentTiles", v => s.MaxExtentTiles = v, errors, "generator");
        ReadInt(g, "attemptsPerRoom", v => s.AttemptsPerRoom = v, errors, "generator");
        ReadInt(g, "maxRestarts", v => s.MaxRestarts = v, errors, "generator");
        ReadInt(g, "maxTrials", v => s.MaxTrials = v, errors, "generator");
        ReadInt(g, "maxMillis", v => s.MaxMillis = v, errors, "generator");
    }

    // "direction": "east" or { "side": "random", "strength": 0.8 }; side is any, random, east, west, north or south.
    private static void ReadDirection(JsonNode? node, GeneratorSettings s, List<string> errors)
    {
        if (node == null) return;
        JsonNode? side = node;
        if (node is JsonObject o)
        {
            side = o["side"];
            ReadDouble(o, "strength", v => s.DirectionStrength = v, errors, "generator.direction");
        }
        if (side == null) return;
        if (RouteDirections.TryParse(Text(side), out RouteDirection direction)) s.Direction = direction;
        else errors.Add(Msg.T("generator.direction.side must be \"any\", \"random\", \"east\", \"west\", \"north\" or \"south\""));
    }

    private static void ReadDoors(JsonObject doors, DoorSettings d, List<string> errors)
    {
        if (doors["gateType"] != null) d.GateType = Text(doors["gateType"]);
        if (doors["lootGate"] != null)
        {
            if (Bool(doors["lootGate"], out bool loot)) d.LootGate = loot;
            else errors.Add(Msg.T("doors.lootGate must be true or false"));
        }
        if (doors["gates"] is JsonObject gates)
        {
            if (gates["mode"] != null)
            {
                switch (Text(gates["mode"]).ToLowerInvariant())
                {
                    case "none": d.Mode = GateMode.None; break;
                    case "bosses": d.Mode = GateMode.Bosses; break;
                    case "random": d.Mode = GateMode.Random; break;
                    case "all": d.Mode = GateMode.All; break;
                    default: errors.Add(Msg.T("doors.gates.mode must be \"none\", \"bosses\", \"random\" or \"all\"")); break;
                }
            }
            ReadDouble(gates, "density", v => d.Density = v, errors, "doors.gates");
        }
        else if (doors["gates"] != null) errors.Add(Msg.T("doors.gates must be {\"mode\", \"density\"}"));
    }

    private static void ReadInt(JsonObject parent, string key, Action<int> set, List<string> errors, string where)
    {
        if (parent[key] == null) return;
        if (Number(parent[key], out int v)) set(v);
        else errors.Add(Msg.F("{0}.{1} must be a whole number", where, key));
    }

    private static void ReadDouble(JsonObject parent, string key, Action<double> set, List<string> errors, string where)
    {
        if (parent[key] == null) return;
        if (Double(parent[key], out double v)) set(v);
        else errors.Add(Msg.F("{0}.{1} must be a number", where, key));
    }

    // A range is {"min": 1, "max": 3} or a single number (min = max).
    private static void ReadRange(JsonObject parent, string key, IntRange target, List<string> errors)
    {
        JsonNode? node = parent[key];
        if (node == null) return;
        if (Number(node, out int single))
        {
            target.Min = single;
            target.Max = single;
            return;
        }
        if (node is JsonObject range)
        {
            if (range["min"] != null)
            {
                if (Number(range["min"], out int min)) target.Min = min;
                else errors.Add(Msg.F("generator.{0}.min must be a whole number", key));
            }
            if (range["max"] != null)
            {
                if (Number(range["max"], out int max)) target.Max = max;
                else errors.Add(Msg.F("generator.{0}.max must be a whole number", key));
            }
            return;
        }
        errors.Add(Msg.F("generator.{0} must be a number or {{\"min\", \"max\"}}", key));
    }

    private static void Validate(GeneratorSettings s, DoorSettings d, List<string> errors)
    {
        void Range(string name, IntRange r, int lowest)
        {
            if (r.Min < lowest || r.Max < r.Min) errors.Add(Msg.F("generator.{0}: min {1}, max {2} (min is at least {3} and not above max)", name, r.Min, r.Max, lowest));
        }
        void Chance(string name, double v)
        {
            if (v < 0 || v > 1) errors.Add(Msg.F("{0} must be between 0 and 1", name));
        }
        Range("mainPath", s.MainPath, 0);
        Range("minibosses", s.MiniBosses, 0);
        Range("lootRooms", s.LootRooms, 0);
        Range("lootRooms.branchLength", s.LootBranchLength, 0);
        Range("trophyRooms", s.TrophyRooms, 0);
        Range("branches", s.Branches, 0);
        Range("branches.length", s.BranchLength, 1);
        Range("loops", s.Loops, 0);
        Chance("generator.direction.strength", s.DirectionStrength);
        if (s.BranchesPerRoom < 1 || s.BranchesPerRoom > 4) errors.Add(Msg.T("generator.branches.perRoom must be 1 to 4"));
        Chance("generator.corridors.chance", s.CorridorChance);
        Chance("generator.loops.reconnectChance", s.ReconnectChance);
        Chance("doors.gates.density", d.Density);
        if (s.LootPerRooms <= 0) errors.Add(Msg.T("generator.lootRooms.perRooms must be above 0"));
        if (s.LootWindowFrom < 0 || s.LootWindowTo > 1 || s.LootWindowTo < s.LootWindowFrom) errors.Add(Msg.T("generator.lootRooms.window: from and to are shares of the route, 0 to 1, from not above to"));
        if (s.LootLateBias < 0 || s.LootMinibossBias < 0) errors.Add(Msg.T("generator.lootRooms.lateBias and minibossBias cannot be negative"));
        if (s.StraightMax < 1 || s.StraightMax > 6) errors.Add(Msg.T("generator.corridors.straightMax must be 1 to 6"));
        if (s.LMax < 1 || s.LMax > 6) errors.Add(Msg.T("generator.corridors.lMax must be 1 to 6"));
        if (s.ZMax < 2 || s.ZMax > 6) errors.Add(Msg.T("generator.corridors.zMax must be 2 to 6"));
        if (s.MaxBends < 0 || s.MaxBends > 2) errors.Add(Msg.T("generator.corridors.maxBends must be 0 to 2 (a Z has two bends; a U turn is not a shape)"));
        if (s.LoopMaxTiles < 1 || s.LoopMaxTiles > 30) errors.Add(Msg.T("generator.loops.maxTiles must be 1 to 30"));
        if (s.MinRoomTiles < 1 || s.MinRoomTiles > s.MaxRoomTiles) errors.Add(Msg.T("generator.minRoomTiles must be 1 up to maxRoomTiles"));
        if (s.MaxRoomTiles < 1 || s.MaxRoomTiles > 20) errors.Add(Msg.T("generator.maxRoomTiles must be 1 to 20"));
        if (s.MaxExtentTiles < 4 || s.MaxExtentTiles > 100) errors.Add(Msg.T("generator.maxExtentTiles must be 4 to 100 (the client keeps 54 tiles on each side of the origin)"));
        if (s.AttemptsPerRoom < 1) errors.Add(Msg.T("generator.attemptsPerRoom must be at least 1"));
        if (s.MaxRestarts < 0) errors.Add(Msg.T("generator.maxRestarts cannot be negative"));
        if (s.MaxTrials < 1) errors.Add(Msg.T("generator.maxTrials must be at least 1"));
        if (s.MaxMillis < 1) errors.Add(Msg.T("generator.maxMillis must be at least 1"));
    }
}
