using Lidgren.Network;

// ClientTriggerAction (12005): the server asks the client to press one of its own keys for the pilot, after a countdown the client writes
// in the chat ("auto_teleport_prepare", "auto_teleport_step", "auto_teleport_start" of the game's texts).
//
// The only action the client has is 7, the teleport key: it flies the pilot to the target of the quest pointer (or to the squad leader),
// the same as pressing the teleport key, so the client's own rules apply (a place with "localTeleportOff", a target that is too near,
// a plane in the middle of something). The client keeps pressing for `hold` seconds, so a short refusal does not lose it.
public static class ClientActions
{
    public const ushort MsgClientTriggerAction = 12005;
    public const int ActionTeleport = 7;

    // wait: seconds of countdown (the client counts them out in the chat), hold: seconds the key is held down after it.
    public static bool AutoTeleport(NetServer server, NetConnection connection, float wait, float hold)
    {
        if (connection.Status != NetConnectionStatus.Connected) return false;
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientTriggerAction);
        m.Write(Math.Clamp(wait, 0f, 600f));
        m.Write(Math.Clamp(hold, 0.1f, 60f));
        m.Write(ActionTeleport);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        return true;
    }
}
