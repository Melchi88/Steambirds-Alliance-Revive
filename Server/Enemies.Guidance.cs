using Lidgren.Network;

// Enemies: the quest pointer ("guidance target") of each player.
//
// What is from the game: ClientChooseGuidanceTarget(int shortId) sets GameClient.localPlayerGuidanceTargetId (0 clears it). The
// client's Radar then pins that unit to the edge of the screen when it is off screen (the brown circle with the unit's picture, a
// pointer and the distance) and puts the quest marker over it when it is on screen (Radar.UpdateOnscreenQuestEnemyMarker); the
// MiniRadar has its questIndicator. When that unit dies near the player the client shows "Mission complete"
// (GameClient.ClientKillUnit -> PlayerHud.ShowMissionComplete). The client finds the unit among the ones it knows, so the original
// server made the target "distantly viewed" (EntityHandler.UnmakeEntityDistantlyViewed when it was cleared): the player knows it at
// any distance. Here the interest radius (Enemies.Interest.cs) always keeps a player's guidance target known to that player.
// Who the target is comes from the role (the open world: WorldServer.Guidance.cs).
public static partial class Enemies
{
    private const ushort MsgClientChooseGuidanceTarget = 54088;   // int shortId

    // The player's guidance target (0 = none). The unit is told to the client before the pointer, so the client can find it.
    // `handle` is any connection of the instance; `member` the player the pointer is for.
    public static void SetGuidanceTarget(NetConnection handle, NetConnection member, int shortId, double now)
    {
        lock (Game.Lock)
        {
            Instance? inst = InstanceOf(handle);
            if (inst == null || !inst.Members.Contains(member)) return;
            long peer = member.RemoteUniqueIdentifier;
            if (shortId != 0 && inst.Enemies.TryGetValue(shortId, out Enemy? enemy))
            {
                inst.Guidance[peer] = shortId;
                if (inst.Filtering)
                {
                    HashSet<int> known = KnownOf(inst, peer);
                    if (!known.Contains(shortId))
                    {
                        SendSpawnBatches(inst, new List<Enemy> { enemy }, now, member);
                        known.Add(shortId);
                    }
                }
            }
            else
            {
                shortId = 0;
                inst.Guidance.Remove(peer);
            }
            NetOutgoingMessage m = inst.Server.CreateMessage();
            m.Write(MsgClientChooseGuidanceTarget);
            m.Write(shortId);
            Broadcast(inst, m, member);
        }
    }

    // Is this unit a player's guidance target (the world keeps it where it is while it is)?
    public static bool IsGuidanceTarget(NetConnection handle, int shortId)
    {
        if (shortId == 0) return false;
        lock (Game.Lock)
        {
            Instance? inst = InstanceOf(handle);
            return inst != null && inst.Guidance.ContainsValue(shortId);
        }
    }

    // Living enemies whose unit (the name a quest kill counts: Model.Name) is one of these, at any distance. Wrecks, allies and the
    // pieces of someone else's formation are left out.
    public static List<(int Id, string Unit, float X, float Y)> FindUnits(NetConnection handle, ICollection<string> units)
    {
        var list = new List<(int, string, float, float)>();
        if (units.Count == 0) return list;
        lock (Game.Lock)
        {
            Instance? inst = InstanceOf(handle);
            if (inst == null) return list;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Wreck || enemy.AllyKind != 0 || enemy.FormationMemberId.Length > 0) continue;
                string name = enemy.Model.Name ?? "";
                if (name.Length > 0 && units.Contains(name)) list.Add((enemy.ShortId, name, enemy.X, enemy.Y));
            }
        }
        return list;
    }

    private static bool IsGuidanceTargetOf(Instance inst, long peer, int shortId) =>
        inst.Guidance.TryGetValue(peer, out int target) && target == shortId;
}
