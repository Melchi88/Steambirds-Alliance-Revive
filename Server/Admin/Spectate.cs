using Lidgren.Network;

// Spectator camera and viewpoints. The game's /spectate and /follow commands are done by the client itself (ChatManager): /spectate asks
// ServerSpectate `17500` (RPC, answers a bool) and, when the answer is true, turns the camera loose from the plane and hides the corner
// HUD; the arrow keys (or the right mouse button) move the camera and every step is told to the server (ServerMoveViewpoint `34455`);
// /follow NAME asks ServerViewpointFollow `14265` (RPC, answers the short id of the unit) and the camera then follows that unit.
// In the original server all of these were empty (the answers were always "no" and 0): the camera is the whole feature, and what the
// server owes it is the "potentially visible set" - the units around the viewpoint, which here is Enemies.Interest (the open world)
// and the dungeon's enemy view (the rooms). This is what moves the viewpoint there.
//
// A player who is dead also has a viewpoint (the client sends ServerCreateViewpointUnitAtPosition `3276` where the plane fell and
// ServerRemoveViewportUnit `3761` when the next plane is chosen): the view stays where the plane died instead of following nothing.
//
// Who may spectate: the same people who may use the chat commands (network.json "chatCommands": everyone, host, none).
// The plane of a spectator stays in the world where it was (enemies can still shoot it): spectate with /god on, or in the Nexus.
public static class Spectate
{
    public const ushort RpcSpectate = 17500;
    public const ushort RpcFollow = 14265;
    public const ushort MsgMoveViewpoint = 34455;
    public const ushort MsgCreateViewpoint = 3276;
    public const ushort MsgRemoveViewpoint = 3761;

    private const float Limit = 8000f;                      // the farthest viewpoint accepted (the open world is far smaller)

    private enum FollowKind { None, Player, Unit }

    private sealed class State
    {
        public bool Spectating;
        public bool HasViewpoint;                           // a free camera, or the place where the plane died
        public float X;
        public float Y;
        public FollowKind Follow;
        public int FollowId;                                // the id the player's own client knows the unit by
    }

    private static readonly Dictionary<long, State> states = new Dictionary<long, State>();

    // The messages this module answers. Non-RPC messages come with no answer; the two RPCs answer here.
    public static bool Handles(ushort id) =>
        id == RpcSpectate || id == RpcFollow || id == MsgMoveViewpoint || id == MsgCreateViewpoint || id == MsgRemoveViewpoint;

    // Same rule as the chat commands: network.json "chatCommands".
    private static bool Allowed(NetConnection connection)
    {
        string who = ServerNetworkSettingsFile.NormalizedCommands(ServerNetworkSettingsFile.Current.ChatCommands);
        PlayerSession? session = PlayerSessions.Of(connection);
        return who == "everyone" || (who == "host" && session != null && session.FromThisPc);
    }

    public static bool Handle(NetServer server, NetIncomingMessage msg, ushort id, string role, Action<string, string> log)
    {
        if (!Handles(id)) return false;
        NetConnection connection = msg.SenderConnection;
        long peer = connection.RemoteUniqueIdentifier;
        string who = PlayerSessions.NameOf(connection);

        lock (Game.Lock)
        {
            switch (id)
            {
                case RpcSpectate:
                {
                    ushort rpc = msg.ReadUInt16();
                    bool allowed = Allowed(connection);
                    if (allowed)
                    {
                        State state = StateOf(peer);
                        state.Spectating = true;
                        state.HasViewpoint = false;
                        state.Follow = FollowKind.None;
                        WorldObjects.SendChat(server, connection, "Spectator mode on. Move the camera with the arrow keys or the right mouse button, " +
                            "/follow NAME to follow a pilot or a unit (an unknown name frees the camera). Your plane stays where it is.");
                    }
                    SocialWire.ReplyBool(server, connection, rpc, allowed);
                    log("SPECTATE", role + " " + who + " /spectate -> " + (allowed ? "on" : "refused (network.json chatCommands)"));
                    return true;
                }

                case RpcFollow:
                {
                    string name = (msg.ReadString() ?? "").Trim();
                    ushort rpc = msg.ReadUInt16();
                    int answer = 0;
                    string found = "";
                    if (Allowed(connection))
                    {
                        State state = StateOf(peer);
                        state.Spectating = true;
                        answer = Resolve(connection, state, name, out found);
                        if (answer == 0) state.Follow = FollowKind.None;
                    }
                    NetOutgoingMessage reply = server.CreateMessage();
                    InventoryWire.WriteRpcInt(reply, rpc, answer);
                    server.SendMessage(reply, connection, NetDeliveryMethod.ReliableOrdered, 0);
                    log("SPECTATE", role + " " + who + " /follow '" + name + "' -> " + (answer != 0 ? found + " (unit " + answer + ")" : "nobody: free camera"));
                    if (answer == 0 && name.Length > 0 && Allowed(connection))
                        WorldObjects.SendChat(server, connection, "No pilot or unit called '" + name + "' here: the camera is free.");
                    return true;
                }

                case MsgMoveViewpoint:
                {
                    float x = msg.ReadSingle();
                    float y = msg.ReadSingle();
                    if (!float.IsFinite(x) || !float.IsFinite(y) || !Allowed(connection)) return true;
                    State state = StateOf(peer);
                    state.Spectating = true;                 // a client that stayed in spectator mode across a server switch
                    state.HasViewpoint = true;
                    state.X = Math.Clamp(x, -Limit, Limit);
                    state.Y = Math.Clamp(y, -Limit, Limit);
                    state.Follow = FollowKind.None;
                    return true;
                }

                case MsgCreateViewpoint:
                {
                    float x = msg.ReadSingle();
                    float y = msg.ReadSingle();
                    if (!float.IsFinite(x) || !float.IsFinite(y)) return true;
                    State state = StateOf(peer);
                    if (!state.Spectating)
                    {
                        state.HasViewpoint = true;           // where the plane died
                        state.X = Math.Clamp(x, -Limit, Limit);
                        state.Y = Math.Clamp(y, -Limit, Limit);
                    }
                    return true;
                }

                case MsgRemoveViewpoint:
                {
                    if (states.TryGetValue(peer, out State? state) && !state.Spectating) states.Remove(peer);
                    return true;
                }
            }
        }
        return true;
    }

    private static State StateOf(long peer)
    {
        if (!states.TryGetValue(peer, out State? state)) states[peer] = state = new State();
        return state;
    }

    // The id the player's client knows the named unit by: a pilot of the same room (by name), or an enemy (by id or unit name).
    // 0 = none (an empty or unknown name).
    private static int Resolve(NetConnection connection, State state, string name, out string found)
    {
        found = "";
        if (name.Length == 0) return 0;

        // Their own plane: the camera goes back to it.
        if (PlayerSessions.NameOf(connection).Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            int own = Game.GetPlaneShortId(connection);
            if (own != 0)
            {
                state.Follow = FollowKind.Player;
                state.FollowId = own;
                found = "your plane";
                return own;
            }
        }

        if (PlayerRelay.FindPlayerByName(connection, name, out int relayId, out string playerName))
        {
            state.Follow = FollowKind.Player;
            state.FollowId = relayId;
            found = playerName;
            return relayId;
        }

        // Several units can share a name: the nearest one to the camera (or to the plane when the camera was never moved) is the one.
        float nearX = state.X, nearY = state.Y;
        if (!state.HasViewpoint && Game.GetPlane(connection.RemoteUniqueIdentifier, out float planeX, out float planeY, out _, out _))
        {
            nearX = planeX;
            nearY = planeY;
        }
        if (Enemies.FindUnit(connection, name, nearX, nearY, out int unit, out string typeName))
        {
            state.Follow = FollowKind.Unit;
            state.FollowId = unit;
            found = typeName;
            return unit;
        }
        return 0;
    }

    // Where this player's view is when it is not their plane: a spectator's camera (or the unit they follow), or the place their plane
    // died. False = the plane is the viewpoint (the usual case). Called every tick by the enemy interest and the dungeon's enemy view.
    public static bool TryViewpoint(NetConnection connection, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        lock (Game.Lock)
        {
            if (states.Count == 0 || !states.TryGetValue(connection.RemoteUniqueIdentifier, out State? state)) return false;
            if (state.Spectating && state.Follow == FollowKind.Player && PlayerRelay.PositionOfRelayId(connection, state.FollowId, out x, out y)) return true;
            if (state.Spectating && state.Follow == FollowKind.Unit && Enemies.PositionOf(connection, state.FollowId, out x, out y)) return true;
            if (state.Spectating && state.Follow == FollowKind.Player && state.FollowId == Game.GetPlaneShortId(connection)) return false;
            if (!state.HasViewpoint) return false;
            x = state.X;
            y = state.Y;
            return true;
        }
    }

    // The connection ended (it dropped or switched to another server): the spectator state is not kept.
    public static void Disconnected(NetConnection? connection)
    {
        if (connection == null) return;
        lock (Game.Lock) states.Remove(connection.RemoteUniqueIdentifier);
    }
}
