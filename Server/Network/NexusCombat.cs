using Lidgren.Network;

// Nexus combat: network.json "nexusCombat" (off by default, Server > Network and multiplayer > Nexus in the launcher).
//
// In the original game the Nexus is peaceful, and the client itself keeps it so: from the Nexus it never sends a shot (GunFire), the
// plane input, a maneuver other than docking or a cloud skill, and its secondary weapon slot does nothing there (UnitScript,
// EntityHandler). The original server had nothing to show. With the switch on:
//  - the game of a player with Steambirds Quieter 1.33.0 lets the plane shoot and use every skill in the Nexus and sends them like
//    anywhere else (QuieterPlugin\NexusCombat.cs). It asks the host through GET /revive/info ("nexusCombat") when it arrives at the
//    Nexus and every 30 seconds there;
//  - the server shows them to the other players of the same Nexus with what it already does in the other rooms: the shots and the
//    bullet hits through PlayerRelay, the clouds through Game.CreateCloud, the maneuvers through the plane state of the updates;
//  - the players of one Nexus share one enemy instance (ShareEnemies), as in a dungeon or the open world, so a turret or a mine is
//    seen by everybody there and not only by its owner. A player who arrived while the switch was off keeps an instance of their own
//    until they come back to the Nexus.
// With the switch off, a shot, a cloud or an ally made in the Nexus is shown to nobody (Blocks), whatever the game sends.
// There is no damage between players: the planes of the players are one team, in the Nexus as everywhere else.
public static class NexusCombat
{
    // Player.Role of the Nexus servers (every Nexus of NexusRooms is "nexus").
    private const string NexusRole = "[nexus]";

    public static bool On => ServerNetworkSettingsFile.Current.NexusCombat;

    // True for an action made in the Nexus while Nexus combat is off: the server shows it to nobody.
    public static bool Blocks(string playerRole) => playerRole == NexusRole && !On;

    // A plane spawns in the Nexus (before Enemies.PlayerPlaneSpawned). With Nexus combat on, a player who has no enemy instance yet joins
    // the one of another player of the same Nexus. Returns true when it joined one: the caller then sends what the instance already has
    // (Enemies.SendStateTo), as a dungeon does for a player who joins a running instance.
    public static bool ShareEnemies(NetServer server, NetConnection connection, double now, Action<string, string> log)
    {
        if (!On || Enemies.HasInstance(connection)) return false;
        foreach (NetConnection mate in PlayerRelay.RoomMates(connection))
        {
            if (!Enemies.HasInstance(mate)) continue;
            Enemies.AddMember(server, mate, connection, "nexus", now);
            log("ENEMY", "[nexus] Nexus combat: " + PlayerSessions.NameOf(connection) + " shares the enemy instance of " +
                PlayerSessions.NameOf(mate) + " (turrets and mines are seen by every player of this Nexus)");
            return true;
        }
        return false;
    }
}
