using Lidgren.Network;

// ClientReceivePlayerQuests: the client REPLACES its quest dictionaries with each message, so every sender goes through here and
// the message always carries everything: the Pub quests taken (account.json), the crafting recipes paid in part (inventory.json)
// and the history the quest requirements read (prevQuests: the tutorial quests once a tutorial is done, the Pub quests handed in).
public static class PlayerQuests
{
    // completedNow: quest ids that just left the list as a success (a recipe crafted, a quest handed in). Returns how many quests
    // the player has in progress.
    public static int Send(NetServer server, NetConnection? connection, IEnumerable<string>? completedNow)
    {
        if (connection == null || connection.Status != NetConnectionStatus.Connected) return 0;

        var current = new List<CraftingWire.Progress>(CraftingHandler.CurrentProgress());
        var previous = new Dictionary<string, (long Ticks, bool Successful)>(StringComparer.Ordinal);

        bool activeCleared = false;
        (List<CraftingWire.Progress> pub, Dictionary<string, long> done, bool tutorial, List<string> expired) = Accounts.Change(d =>
        {
            // Quests whose time ran out leave the list here, and go out once as a failed outcome.
            d.Quests.DropExpired(DateTime.UtcNow.Ticks);
            var gone = new List<string>(d.Quests.Expired);
            d.Quests.Expired.Clear();
            // The active quest follows the list: one that was handed in, dropped or ran out is not active any more.
            activeCleared = ActiveQuests.ClearIfGone(d.Quests);
            var list = new List<CraftingWire.Progress>();
            foreach (KeyValuePair<string, ActiveQuest> p in d.Quests.Active)
            {
                QuestDef? def = QuestCatalog.Get(p.Value.ConfigId);
                if (def == null) continue;
                float[] paid = new float[def.Goals.Count];
                // The server's count for kill, encounter and questComplete goals (the client reads them from goalProgress:
                // QuestGoalInstance.GetCompletionFactor). Collect goals stay 0: the client adds the items in the cargo itself.
                for (int i = 0; i < paid.Length && i < p.Value.Progress.Count; i++)
                    paid[i] = def.Goals[i].Type == "collect" ? 0f : p.Value.Progress[i];
                list.Add(new CraftingWire.Progress
                {
                    Key = p.Key, ConfigId = def.Id, Seed = p.Value.Seed, Giver = QuestCatalog.PubGiver, Paid = paid,
                    EndTicks = p.Value.EndTicks > 0 ? p.Value.EndTicks : DateTime.MaxValue.Ticks
                });
            }
            return (list, new Dictionary<string, long>(d.Quests.Done), d.FinishedDungeons.Count > 0, gone);
        });
        current.AddRange(pub);

        if (tutorial)
        {
            foreach (string id in QuestCatalog.TutorialQuests) previous[id] = (DateTime.UtcNow.AddDays(-1).Ticks, true);
        }
        foreach (KeyValuePair<string, long> d in done) previous[d.Key] = (d.Value, true);

        var outcomes = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (string id in expired) outcomes[id] = false;      // the client shows "quest failed"
        if (completedNow != null)
        {
            foreach (string id in completedNow)
            {
                outcomes[id] = true;
                if (!previous.ContainsKey(id)) previous[id] = (DateTime.UtcNow.Ticks, true);
            }
        }

        NetOutgoingMessage m = server.CreateMessage();
        CraftingWire.WritePlayerQuests(m, current, previous, outcomes);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        if (activeCleared)
        {
            // The client clears its quest box and the pointer; the open world's pointer goes with it.
            ActiveQuests.Send(server, connection, "");
            WorldServer.ActiveQuestChanged(connection, "", 0.0);       // the pointer is chosen again on the next tick (no-op outside the open world)
        }
        return current.Count;
    }
}
