using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Editor;

// The small dungeon the tutorial of the map editor builds ("Load the example"): an entrance hall, a room with three enemies,
// a shielded gate that opens when the room is cleared, a checkpoint behind it and a boss room with the exit. It is made
// of units of the Bomb Factory and nothing is written to disk until the person saves it. Map content is English in every language.
internal static class MapExample
{
    public static MapDocument Build()
    {
        MapDocument document = MapFactory.Blank(MapFactory.FreeId("example_dungeon"), "Example dungeon", "DungeonBomb", 41);
        FloorGrid floor = document.Floor;
        Tiles(floor, -1, 0, -5, -4); // entrance hall
        Tiles(floor, -2, 1, -3, -1); // first room
        Tiles(floor, -1, 0, 0, 0);   // doorway
        Tiles(floor, -2, 1, 1, 3);   // boss room

        JsonObject root = document.Root;
        root["note"] = "Example of the map editor's tutorial: change anything you like.";
        root["spawn"] = new JsonObject { ["u"] = 0, ["v"] = -48, ["rot"] = 315 };
        root["points"] = new JsonObject { ["portal"] = new JsonObject { ["u"] = 0, ["v"] = 42, ["rot"] = 0 } };
        root["checkpoints"] = new JsonArray
        {
            // Past the gate: a plane that falls in the boss room comes back at its door.
            new JsonObject { ["name"] = "boss door", ["activeAtV"] = 8, ["u"] = 0, ["v"] = 9, ["rot"] = 315 }
        };
        root["areas"] = new JsonObject
        {
            ["yard"] = Area(-24, 24, -36, 0),
            ["boss"] = Area(-24, 24, 12, 48)
        };
        root["gates"] = new JsonArray
        {
            new JsonObject
            {
                ["name"] = "boss gate",
                ["type"] = "bombdungeondestroyablewall",
                ["sj"] = 1,
                ["siFrom"] = -3,
                ["siTo"] = 2,
                ["damageable"] = false,
                ["shielded"] = true,
                ["opensWhen"] = "cleared:yard",
                ["room"] = "boss"
            }
        };
        root["types"] = new JsonObject
        {
            ["bomberjet"] = new JsonObject { ["name"] = "Bomber Jet", ["template"] = "bomberjet", ["ai"] = "generic_chase" },
            ["flakblimp"] = new JsonObject { ["name"] = "Flak Blimp", ["template"] = "flakblimp", ["ai"] = "generic_circle" },
            ["fatblimp"] = new JsonObject { ["name"] = "Overseer Charles", ["template"] = "fatblimp", ["ai"] = "generic_circle", ["boss"] = true }
        };
        root["encounters"] = new JsonArray
        {
            new JsonObject
            {
                ["room"] = "yard",
                ["area"] = "yard",
                ["wakes"] = "onEnter",
                ["enemies"] = new JsonArray
                {
                    Group("bomberjet", (-12, -18), (12, -18)),
                    Group("flakblimp", (0, -9))
                }
            },
            new JsonObject
            {
                ["room"] = "boss",
                ["area"] = "boss",
                ["wakes"] = "onEnter",
                ["boss"] = true,
                ["closesOnEnter"] = true,
                ["enemies"] = new JsonArray { Group("fatblimp", (0, 30)) }
            }
        };
        return document;
    }

    private static void Tiles(FloorGrid floor, int fromA, int toA, int fromB, int toB)
    {
        for (int a = fromA; a <= toA; a++)
            for (int b = fromB; b <= toB; b++)
                floor.SetTile(a, b, true);
    }

    private static JsonObject Area(double minU, double maxU, double minV, double maxV) =>
        new JsonObject { ["minU"] = minU, ["maxU"] = maxU, ["minV"] = minV, ["maxV"] = maxV };

    // Enemies of one type, facing the entrance.
    private static JsonObject Group(string type, params (double U, double V)[] places)
    {
        var pos = new JsonArray();
        foreach ((double u, double v) in places) pos.Add(new JsonObject { ["u"] = u, ["v"] = v, ["rot"] = 135 });
        return new JsonObject { ["type"] = type, ["pos"] = pos };
    }
}
