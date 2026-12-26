using Lidgren.Network;

// The quest pointer in the Rebel City: while the mission a player tracks needs a dungeon (The Dig, The Vaults, a bounty that has to be
// done in one dungeon...), the arrow of the game points at that dungeon's carrier in the city.
//
// What is from the game: the goals of those quests name the dungeon, either with "dungeon.id" or with a fallbackGuidanceTargets entry
// "portal_<terrain>" (portal_DungeonRescue is "Special Mission: The Dig", portal_DungeonThief is "Special Mission: The Vaults"), and the
// client's Radar can pin any unit it knows, a Portal included, when ClientChooseGuidanceTarget (54088) names it (Enemies.Guidance.cs).
// What is rebuilt: the original server's rule for when to point. Here: the quest the player tracks (the quest box's [-]) has a goal that
// is not done and names a dungeon, and the city has the carrier of that dungeon for this player (dungeons.json "inNexus", open, entryMode
// with carriers). The pointer is cleared when the mission is done, dropped or changed, and sent again now and then, because the client
// forgets it when the player changes the tracked quest. dungeons.json "nexusQuestPointer" turns it off.
public static class NexusQuestPointer
{
    private const ushort MsgClientChooseGuidanceTarget = 54088;   // int shortId (0 = none)
    private const double CheckSeconds = 1.0;
    private const double RepeatSeconds = 20.0;

    private sealed class Sent
    {
        public string Key = "";
        public double At;
    }

    private static readonly Dictionary<long, Sent> sent = new Dictionary<long, Sent>();
    private static double next;

    // Called in every turn of the Nexus loop; it looks at the players once a second.
    public static void Update(NetServer server, double now, Action<string, string> log)
    {
        if (now < next) return;
        next = now + CheckSeconds;

        List<NetConnection> connections = server.Connections.ToList();
        foreach (long peer in sent.Keys.ToList())
        {
            if (!connections.Any(c => c.RemoteUniqueIdentifier == peer)) sent.Remove(peer);
        }

        bool on = DungeonCatalog.NexusQuestPointer && DungeonCatalog.PortalsEnabled;
        foreach (NetConnection connection in connections)
        {
            if (connection.Status != NetConnectionStatus.Connected) continue;
            long peer = connection.RemoteUniqueIdentifier;
            sent.TryGetValue(peer, out Sent? before);
            if (!on && before == null) continue;
            if (PlayerSessions.AccountOf(connection) == null) continue;      // not logged in yet: Accounts.UseFor would read another player's data

            string questId = "";
            int portal = 0;
            if (on)
            {
                string terrain = "";
                using (Accounts.Scope scope = Accounts.UseFor(connection))
                {
                    long nowTicks = DateTime.UtcNow.Ticks;
                    terrain = Accounts.Read(d =>
                    {
                        questId = d.Quests.ActiveQuestId ?? "";
                        return TargetTerrain(d.Quests, nowTicks);
                    });
                }
                if (terrain.Length > 0) portal = PortalCounts.DungeonPortalOf(connection, terrain);
            }

            string key = portal == 0 ? "" : questId + "|" + portal;
            if (before == null && key.Length == 0) continue;
            if (before != null && before.Key == key && (key.Length == 0 || now - before.At < RepeatSeconds)) continue;

            NetOutgoingMessage m = server.CreateMessage();
            m.Write(MsgClientChooseGuidanceTarget);
            m.Write(portal);
            server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
            if (key.Length == 0) sent.Remove(peer);
            else sent[peer] = new Sent { Key = key, At = now };
            if (before == null || before.Key != key)
                log("QUEST", "[nexus] " + PlayerSessions.NameOf(connection) + ": the quest pointer " + (portal == 0 ? "is cleared" : "points at the carrier " + portal + " (" + questId + ")"));
        }
    }

    // The dungeon the tracked quest still needs, "" when there is none: the first goal that is not done and names a dungeon.
    private static string TargetTerrain(QuestSave quests, long nowTicks)
    {
        string? id = quests.ActiveQuestId;
        if (string.IsNullOrEmpty(id) || ActiveQuests.IsIsland(id)) return "";
        if (!quests.Active.TryGetValue(id, out ActiveQuest? active)) return "";
        if (active.EndTicks > 0 && active.EndTicks <= nowTicks) return "";
        QuestDef? def = QuestCatalog.Get(QuestCatalog.Parse(id).ConfigId);
        if (def == null) return "";
        for (int i = 0; i < def.Goals.Count; i++)
        {
            QuestGoalDef goal = def.Goals[i];
            if (goal.Type == "collect" || goal.FinishDungeon.Length == 0) continue;
            int have = i < active.Progress.Count ? (int)active.Progress[i] : 0;
            if (have < goal.Target) return goal.FinishDungeon;
        }
        return "";
    }
}
