using Lidgren.Network;

// ClientReceiveIslandQuestNotification (54199, int notificationType = QuestNotifyType): the notice of the island mission
// ("Free <zone> from Imperial control").
//
// What the client does with it (GameClient.ClientReceiveIslandQuestNotification): shows the quest banner of that type with the zone's
// name and, for Completed, sets IslandQuestCompleted, which ticks the last goal ("Take down the Great Leader Meowza", QuestPopupUI) and
// stops the "failed" banner the client shows by itself when the next server it joins comes after DungeonFinalBoss.
// The client already shows New by itself when it joins the world (GameClient.OnWelcome) and Failed when it leaves
// DungeonFinalBoss without Completed, so the server only has to send Completed: when the run of DungeonFinalBoss is won
// (DungeonServer.Finish). Nothing is sent when the client has island quests turned off (the plugin turns them on, GameConfigTweaks.cs).
public static class IslandQuestNotice
{
    public const ushort MsgClientReceiveIslandQuestNotification = 54199;

    // QuestNotifyType of the client.
    public const int New = 0;
    public const int Completed = 1;
    public const int Failed = 2;
    public const int Cancelled = 3;

    public static void Send(NetServer server, NetConnection? connection, int notificationType)
    {
        if (connection == null || connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientReceiveIslandQuestNotification);
        m.Write(notificationType);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
