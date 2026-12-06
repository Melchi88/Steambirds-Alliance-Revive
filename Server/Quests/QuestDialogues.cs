using Lidgren.Network;

// ClientShowQuestDialogueOnEvent (7334): the Sergeant's lines of a quest ("dialogueOnStart", "dialogueOnComplete"...), which the
// client reads from its own texts (QuestInstance.QueueDialogOnEvent -> TextMachine.GetQuestDialogue) and plays as a batch of
// speech bubbles over a unit (shortId 0 = the player's own plane).
//
// What is from the game: the lines, the event names and the message. What is rebuilt: when the events happen. The original server
// raised them from the quest's life (accepted, goal done, quest done). Here a dungeon is the one place where a quest is run without a
// quest instance, so the mission of the dungeon (MissionQuests) says its start line when a pilot's plane first appears in a run and
// its completion line when the run is finished. A dungeon without such lines in the texts says nothing.
public static class QuestDialogues
{
    public const ushort MsgClientShowQuestDialogueOnEvent = 7334;

    public const string OnStart = "onStart";
    public const string OnComplete = "onComplete";

    // Whether the game's texts have this event for the quest ("dialogue" + the event name with a capital letter).
    public static bool Has(string configId, string eventName)
    {
        if (configId.Length == 0 || eventName.Length == 0 || !ConfigBinary.Loaded) return false;
        string key = "dialogue" + char.ToUpperInvariant(eventName[0]) + eventName.Substring(1);
        return !ConfigBinary.Get("Texts/en-US/quests")[configId][key].IsMissing;
    }

    // Sends the lines of the quest's event to the player. False when the texts have none (nothing is sent).
    public static bool Show(NetServer server, NetConnection connection, string configId, string eventName, int shortId = 0)
    {
        if (connection.Status != NetConnectionStatus.Connected || !Has(configId, eventName)) return false;
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientShowQuestDialogueOnEvent);
        m.Write(configId);
        m.Write(eventName);
        m.Write(shortId);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        return true;
    }

    // The start line of the mission of this dungeon terrain, for a player whose plane just appeared in it.
    public static bool Briefing(NetServer server, NetConnection connection, string terrain, Action<string, string> log)
    {
        MissionBrief? brief = MissionQuests.ForDungeon(terrain);
        if (brief == null || !Show(server, connection, brief.QuestId, OnStart)) return false;
        log("QUEST", "[dungeon] " + PlayerSessions.NameOf(connection) + ": dialogue " + OnStart + " of " + brief.QuestId);
        return true;
    }

    // The completion line of the mission of this dungeon terrain, when the run is finished.
    public static bool Closing(NetServer server, NetConnection connection, string terrain, Action<string, string> log)
    {
        MissionBrief? brief = MissionQuests.ForDungeon(terrain);
        if (brief == null || !Show(server, connection, brief.QuestId, OnComplete)) return false;
        log("QUEST", "[dungeon] " + PlayerSessions.NameOf(connection) + ": dialogue " + OnComplete + " of " + brief.QuestId);
        return true;
    }
}
