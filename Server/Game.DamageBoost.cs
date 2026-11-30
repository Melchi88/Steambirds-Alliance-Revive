using Lidgren.Network;

// Damage boost of the skill clouds, the part that knows the planes: see Skills\DamageBoost.cs.
public static partial class Game
{
    // Map instance of a connection (two dungeon instances share coordinates). Outside a room (tutorial) the role is enough.
    private static string BoostRoom(NetConnection? connection, string role) => PlayerRelay.RoomOf(connection) ?? role;

    // Called from Handle on every message of the server of this role: sends the boost to the planes that stand in a damage cloud,
    // and to the players who see them. Each one has its own send clock (DamageBoost.Due).
    private static void TickDamageBoosts(NetServer server, string roleName, double now)
    {
        if (!DamageBoost.Active) return;
        string role = "[" + roleName + "]";
        foreach (Player p in players.Values)
        {
            if (p.Role != role || !p.HasPosition || !p.PlaneAlive || p.PlaneShortId == 0) continue;
            NetConnection? connection = ConnectionOf(server, p.Peer);
            if (connection == null) continue;
            if (!DamageBoost.Due(p.Peer, BoostRoom(connection, role), p.X, p.Y, now, out float factor, out float buffTime)) continue;

            CloudEffectMessage.Send(connection, CloudEffectMessage.TypeDamageBoost, factor, p.PlaneShortId, p.X, p.Y, buffTime);
            foreach (var (observer, relayId) in PlayerRelay.Observers(connection))
                CloudEffectMessage.Send(observer, CloudEffectMessage.TypeDamageBoost, factor, relayId, p.X, p.Y, buffTime);
        }
    }
}
