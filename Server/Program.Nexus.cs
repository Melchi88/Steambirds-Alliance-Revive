using Lidgren.Network;

// Program (part): several Nexus (Network\NexusRooms.cs). Which Nexus a player is sent to, and the options menu's "Teleport to other Nexus".

public static partial class Program
{
    // The Nexus a switch to "the Nexus" goes to: the one asked for, else the one the player was in last. Without a request, a full Nexus
    // is replaced by the first one with room (a player coming back from a dungeon is never sent to a door that refuses them).
    static int ChooseNexus(NetConnection connection, int? wanted)
    {
        PlayerSession? session = PlayerSessions.Of(connection);
        int index = wanted ?? session?.NexusIndex ?? 0;
        if (index < 0 || index >= NexusRooms.Count) index = 0;
        if (wanted == null && NexusRooms.Several && !NexusRooms.HasRoom(index, session?.Account))
        {
            int other = NexusRooms.FirstWithRoom(session?.Account);
            if (other >= 0 && other != index)
            {
                Log("NEXUS", $"{PlayerSessions.NameOf(connection)}: {NexusRooms.Name(index)} is full, sent to {NexusRooms.Name(other)} instead");
                index = other;
            }
        }
        if (session != null) session.NexusIndex = index;
        return index;
    }

    // ServerSendMeToOtherNexus(procId): the player picked another Nexus in the options menu (only offered while they are in one).
    // The client already started to leave ("returning to the Nexus") when it sent this, so a refusal still sends a switch: back to the
    // Nexus they are in, which is the same as reconnecting.
    static void SwitchNexus(NetServer server, NetConnection connection, byte role, string procId)
    {
        string who = PlayerSessions.NameOf(connection);
        if (role != RoleNexus)
        {
            Log("NEXUS", $"[{RoleName(role)}] {who} asked for the Nexus '{procId}' from outside a Nexus: ignored");
            return;
        }

        int current = NexusRooms.IndexOf(server);
        int target = NexusRooms.IndexOfProcId(procId);
        if (target < 0)
        {
            Log("NEXUS", $"{who} asked for the unknown Nexus '{procId}' ({NexusRooms.Count} Nexus run on this server)");
            WorldObjects.SendChat(server, connection, "That Nexus does not exist (any more).");
            SendToNexus(server, connection, "[nexus] unknown Nexus asked for, staying", current);
            return;
        }
        if (target == current)
        {
            SendToNexus(server, connection, $"[nexus] {who} picked the Nexus they are in ({NexusRooms.Label(current)})", current);
            return;
        }
        if (!NexusRooms.HasRoom(target, Accounts.Current))
        {
            Log("NEXUS", $"{who} wanted {NexusRooms.Name(target)}, but it is full ({NexusRooms.Capacity} player(s))");
            WorldObjects.SendChat(server, connection, $"{NexusRooms.Name(target)} is full.");
            SendToNexus(server, connection, $"[nexus] {NexusRooms.Name(target)} is full, staying", current);
            return;
        }
        SendToNexus(server, connection, $"[nexus] {who} switched from {NexusRooms.Label(current)} to {NexusRooms.Label(target)}", target);
    }
}
