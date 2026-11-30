using Lidgren.Network;
using SteambirdsShared;

// Buildings of a dungeon map: the storage carrier ("buildings" with prefab 21 in the map file).
//
// The client has a "StorageCarrier" prefab (prefab_table.txt, 21): a StorageBuilding, the script of the Storage of the Nexus,
// with the art of a small carrier full of crates. A plane that flies into it docks and gets the window of its storage (cargo
// of the plane <-> storage of the account) and nothing else. The original game put one in the room before a boss (the
// entrance of Meowza's Command Center), so the players could change gear before the fight. Nothing in the game's data says
// where or for how long it stayed (the original server spawned it by prefab id, like the Portal), so this is a reconstruction:
// the map says where (the editor's Storage carrier tool) and, optionally, when it leaves ("leavesWhen" / "leavesAfter").
//
// Everything the carrier needs already worked in a dungeon: the dock is done by the client, and the inventory messages
// (swap, move, sort...) are answered by InventoryHandler whatever the server role is.
public static partial class DungeonServer
{
    // The dungeon starts: every building of the map that works in a dungeon appears for the players of the instance.
    private static void SpawnBuildings(Session s, double now, Action<string, string> log)
    {
        List<DungeonMapData.BuildingDef>? defs = s.Data?.File.Buildings;
        if (defs == null) return;

        foreach (DungeonMapData.BuildingDef def in defs)
        {
            if (!DungeonBuildings.IsAllowed(def.Prefab)) continue;
            new Maps.Point(def.U, def.V, def.Rot).World(out float x, out float y);
            var building = new BuildingState { Def = def, Id = WorldObjects.NewShortId(), X = x, Y = y, Rotation = def.Rot };
            s.Buildings.Add(building);
            s.Objects.Add((building.Id, x, y));
            foreach (NetConnection member in Connected(s)) SendBuilding(s, member, building, now);
            log("DUNGEON", "[dungeon] " + building.Label + " " + building.Id + " at (" + Maps.Num(x) + ", " + Maps.Num(y) + ")" +
                (def.LeavesAfter > 0f ? ", leaves after " + Maps.Num(def.LeavesAfter) + " s" : "") +
                (def.LeavesWhen.Length > 0 ? ", leaves when " + def.LeavesWhen : ""));
        }
    }

    // A player that joined a running dungeon gets the buildings that are still there.
    private static void SendBuildingsTo(Session s, NetConnection member, double now)
    {
        foreach (BuildingState building in s.Buildings.Where(b => !b.Gone)) SendBuilding(s, member, building, now);
    }

    private static void SendBuilding(Session s, NetConnection member, BuildingState building, double now)
    {
        WorldObjects.SendBuilding(s.Server, member, building.Id, building.Def.Prefab, building.X, building.Y, building.Rotation, null, now);
    }

    // A building leaves when its time is up or its condition is true.
    private static void UpdateBuildings(Session s, double now, Action<string, string> log)
    {
        foreach (BuildingState building in s.Buildings)
        {
            if (building.Gone) continue;
            string reason = "";
            if (building.Def.LeavesAfter > 0f && now - s.StartedAt >= building.Def.LeavesAfter)
                reason = Maps.Num(building.Def.LeavesAfter) + " s";
            else if (building.Def.LeavesWhen.Length > 0 &&
                     DungeonMapData.Check(building.Def.LeavesWhen, n => RoomCleared(s, n), t => s.DeadTypes.Contains(t)))
                reason = "condition " + building.Def.LeavesWhen;
            if (reason.Length == 0) continue;

            building.Gone = true;
            s.Objects.RemoveAll(o => o.Id == building.Id);
            foreach (NetConnection member in Connected(s))
                WorldObjects.SendRemoval(s.Server, member, building.Id, building.X, building.Y, WorldObjects.ReasonFizzled, now);
            Chat(s, Capitalize(building.Label) + " has left.");
            log("DUNGEON", "[dungeon] " + building.Label + " " + building.Id + " left (" + reason + ")");
        }
    }
}
