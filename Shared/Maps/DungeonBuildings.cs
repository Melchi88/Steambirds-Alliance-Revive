namespace SteambirdsShared;

// Which buildings a dungeon map may place ("buildings" in a dungeon_*.json).
//
// In the Nexus map "buildings" are the buildings of Rebel City (any prefab of the client). In a dungeon only the storage
// carrier works: it is the "StorageCarrier" prefab of the client, a StorageBuilding (the same script as the Storage of the
// Nexus) with the art of a small carrier full of crates. A plane that flies into it docks and gets the window of its storage,
// nothing else. The original game put one in the room before a boss (Meowza's entrance), so the players could change gear.
//
// Compiled into the server (it sends the carrier) and the launcher (the map editor places and checks it), so the two cannot
// disagree about which prefabs a dungeon accepts.
public static class DungeonBuildings
{
    // Index of the "StorageCarrier" prefab in prefab_table.txt of the client (build 201219.1413).
    public const int StorageCarrier = 21;

    // The name given to a storage carrier placed from the editor.
    public const string StorageCarrierName = "storage carrier";

    // Prefabs a dungeon may place. Anything else in a dungeon map is ignored by the server (and warned by the editor).
    public static bool IsAllowed(int prefab) => prefab == StorageCarrier;
}
