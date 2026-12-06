using Lidgren.Network;

// Conversations: the full-screen talks of the game (the Sergeant, the pub owl, the Workshop penguin...) from the client's
// "conversations" config (62 of them: intro-pub, tut_01_start, meowza-new-player, dungeonmod_*, skydungeonfail...).
//
// What is from the game: the four messages and their rules (client: GameClient.ClientStartConversation, StartConversationWithClientTrigger).
//   ClientStartConversation 27100 (server -> client): open the conversation by id; the client queues it while another one is open.
//   ServerRequestConversation 27101 (client -> server): the client wanted a conversation that is not `clientTriggerable`, so only the
//     server may start it ("Conversation isn't client-triggerable, so need to request from server first").
//   ServerReportConversationStart / End 27102 / 27103: the client reports when one opens and closes (its own fixed time and the server
//     time it chose), so the server can follow what a player is watching.
// A `clientTriggerable` conversation is started by the client itself (the hints of the ClientMapInfo, buffs, the idle warnings), so those
// never need the server. What is rebuilt: the original GameServer.TriggerConversation / ServerRequestConversation bodies are empty in the
// client; here a request for any conversation the game has is answered by starting it, a player can be sent one with /conversation
// (admin command) and the mission of a dungeon can play its own (QuestDialogues is the other half: the quest's lines as speech bubbles).
public static class Conversations
{
    public const ushort MsgClientStartConversation = 27100;
    public const ushort MsgServerRequestConversation = 27101;
    public const ushort MsgServerReportConversationStart = 27102;
    public const ushort MsgServerReportConversationEnd = 27103;

    private static readonly object gate = new object();
    private static Dictionary<string, bool>? known;      // id -> clientTriggerable

    // The conversation ids of the game (sorted), for /conversation.
    public static List<string> Ids()
    {
        Load();
        lock (gate) return known!.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    public static bool Exists(string id)
    {
        Load();
        lock (gate) return known!.ContainsKey(id);
    }

    public static bool IsClientTriggerable(string id)
    {
        Load();
        lock (gate) return known!.TryGetValue(id, out bool triggerable) && triggerable;
    }

    private static void Load()
    {
        lock (gate)
        {
            if (known != null && (known.Count > 0 || !ConfigBinary.Loaded)) return;
            var found = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (ConfigNode conversation in ConfigBinary.Get("conversations")["conversations"].Items)
            {
                string id = conversation["id"].AsString("");
                if (id.Length > 0) found[id] = conversation["clientTriggerable"].AsBool(false);
            }
            known = found;
        }
    }

    // ClientStartConversation: opens the conversation on the player's client. False for an id the game does not have (the client would
    // skip it silently) or a connection that is gone.
    public static bool Start(NetServer server, NetConnection connection, string id, Action<string, string> log)
    {
        if (connection.Status != NetConnectionStatus.Connected) return false;
        if (!Exists(id))
        {
            log("CONVERSATION", PlayerSessions.NameOf(connection) + ": '" + id + "' is not a conversation of the game, not started");
            return false;
        }
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientStartConversation);
        m.Write(id);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        log("CONVERSATION", PlayerSessions.NameOf(connection) + ": started '" + id + "'");
        return true;
    }

    // The three messages of the client. The message is positioned after the message id.
    public static bool Handle(NetServer server, NetIncomingMessage msg, ushort msgId, string role, Action<string, string> log)
    {
        if (msgId != MsgServerRequestConversation && msgId != MsgServerReportConversationStart && msgId != MsgServerReportConversationEnd)
            return false;
        string id = msg.ReadString() ?? "";
        string who = PlayerSessions.NameOf(msg.SenderConnection);

        if (msgId == MsgServerRequestConversation)
        {
            bool started = Start(server, msg.SenderConnection, id, log);
            log("CONVERSATION", "[" + role + "] " + who + " asked for '" + id + "'" + (started ? "" : ": refused (not in the game's list)"));
            return true;
        }

        // ServerReportConversationStart / End: string id, float clientFixedTime, float clientChosenServerTime.
        float fixedTime = msg.ReadFloat();
        float serverTime = msg.ReadFloat();
        log("CONVERSATION", "[" + role + "] " + who + (msgId == MsgServerReportConversationStart ? " opened '" : " closed '") + id + "' (client time " +
            fixedTime.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ", server time " +
            serverTime.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ")");
        return true;
    }
}
