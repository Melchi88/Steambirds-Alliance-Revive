using Lidgren.Network;

// The active quest: the quest the player tracks with the quest box's [-] (PlayerData.activeQuestId on the client). It decides what the
// quest pointer shows (WorldServer.Guidance.cs) and which quest the HUD box writes.
//
// What is from the game: the two messages, ServerSetPlayerActiveQuest (54190, the player picked one) and ClientReceivePlayerActiveQuest
// (54091, the server sets or clears it), and the field of the welcome. In this build onlyMissionQuestsCanBeActive is true, so the client
// itself only lets a player pick a mission quest or the island mission; a Pub quest taken is listed but never active.
// What is rebuilt: the original server kept the choice per account; here it is saved in account.json ("quests" > activeQuestId) and the
// next welcome carries it back, so it survives a server switch (Rebel City, a dungeon, the open world) and a restart.
//
// An id is kept when it is "" (none), an island quest id (only used again by the welcome of the same open world: the client makes the
// island mission active on its own on the world and Meowza servers) or the instance id of a quest taken. A quest handed in, dropped
// or run out leaves the active slot too (PlayerQuests.Send), and the client is told with 54091.
public static class ActiveQuests
{
    public const ushort MsgClientReceivePlayerActiveQuest = 54091;
    private const string IslandPrefix = "Q-island-";
    private const int MaxLength = 200;

    public static bool IsIsland(string questId) => questId.StartsWith(IslandPrefix, StringComparison.Ordinal);

    // What the welcome carries as activeQuestId. worldDefault is what this server would pick for a player who never chose one (the open
    // world's island mission, "" elsewhere). Needs the account scope.
    public static string ForWelcome(string worldDefault)
    {
        return Accounts.Read(d =>
        {
            string? saved = d.Quests.ActiveQuestId;
            if (saved == null) return worldDefault;
            if (saved.Length == 0) return "";
            if (IsIsland(saved)) return saved == worldDefault ? saved : "";
            return d.Quests.Active.ContainsKey(saved) ? saved : "";
        });
    }

    // The player picked this quest (or none). Returns what was saved. Needs the account scope.
    public static string Set(string? questId)
    {
        string clean = questId ?? "";
        if (clean.Length > MaxLength) clean = "";
        return Accounts.Change(d =>
        {
            d.Quests.ActiveQuestId = clean;
            return clean;
        });
    }

    // After the quests changed: an active quest that is no longer taken (handed in, dropped, run out) is cleared. True when it was.
    // Called inside Accounts.Change by PlayerQuests.Send.
    public static bool ClearIfGone(QuestSave quests)
    {
        string? id = quests.ActiveQuestId;
        if (string.IsNullOrEmpty(id) || IsIsland(id) || quests.Active.ContainsKey(id)) return false;
        quests.ActiveQuestId = "";
        return true;
    }

    // ClientReceivePlayerActiveQuest: the server sets the active quest on the client ("" clears it and the pointer with it).
    public static void Send(NetServer server, NetConnection? connection, string questId)
    {
        if (connection == null || connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientReceivePlayerActiveQuest);
        m.Write(questId);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
