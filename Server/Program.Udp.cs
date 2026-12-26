using System.Net;
using Lidgren.Network;

// Program (part): one UDP server per role (Nexus, tutorial, dungeon) and its update loop.
// Several Nexus: the role Nexus has one UDP server per Nexus (nexusIndex 0 is the first one, Network\NexusRooms.cs).

public static partial class Program
{
    static void StartUdp(int port, byte role, int nexusIndex = 0)
    {
        // What the log, the console commands and the server statistics call this UDP server: the role, or "nexus 2" for an extra Nexus.
        string label = role == RoleNexus && nexusIndex > 0 ? "nexus " + (nexusIndex + 1) : RoleName(role);
        var cfg = new NetPeerConfiguration(AppId) { Port = port, MaximumConnections = 128 };
        cfg.EnableMessageType(NetIncomingMessageType.ConnectionApproval);
        cfg.EnableMessageType(NetIncomingMessageType.StatusChanged);
        cfg.EnableMessageType(NetIncomingMessageType.Data);
        cfg.EnableMessageType(NetIncomingMessageType.DebugMessage);
        cfg.EnableMessageType(NetIncomingMessageType.WarningMessage);
        cfg.EnableMessageType(NetIncomingMessageType.ErrorMessage);
        cfg.EnableMessageType(NetIncomingMessageType.UnconnectedData);

        var server = new NetServer(cfg);
        server.Start();
        if (role == RoleNexus) NexusRooms.Register(server, nexusIndex);
        Log("UDP", $"[{label}] listening on port {port}");

        new Thread(() =>
        {
            int loopErrors = 0;
            while (true)
            {
                double loopStart = Clock.Elapsed.TotalSeconds;
                // One turn of this server. An exception that is not caught inside one of the updates below ends the turn, not the server:
                // on a thread of its own it would close the whole program, and every other server and every player with it.
                try
                {
                    NetIncomingMessage? msg;
                    while ((msg = server.ReadMessage()) != null)
                    {
                        switch (msg.MessageType)
                        {
                            case NetIncomingMessageType.ConnectionApproval:
                            {
                                var hail = msg.ReadBytes(msg.LengthBytes);
                                IPAddress remote = PlayerSessions.Normalize(msg.SenderEndPoint.Address);
                                // network.json "allowOtherPlayers": false -> only this PC's game gets in.
                                if (!ServerNetworkSettingsFile.OpenToOtherPcs && !PlayerSessions.IsThisPc(remote))
                                {
                                    Log("UDP", $"[{label}] connection from {msg.SenderEndPoint} refused: network.json allowOtherPlayers = false");
                                    msg.SenderConnection.Deny("This server only accepts players from its own PC");
                                    break;
                                }
                                Log("UDP", $"[{label}] approval from {msg.SenderEndPoint} hail={Convert.ToHexString(hail)}");
                                var response = server.CreateMessage();
                                response.Write(ProtocolVersion);
                                msg.SenderConnection.Approve(response);
                                break;
                            }
                            case NetIncomingMessageType.StatusChanged:
                            {
                                var status = (NetConnectionStatus)msg.ReadByte();
                                Log("UDP", $"[{label}] status {msg.SenderEndPoint}: {status} ({msg.ReadString()})");

                                // Connection closed: the session summary comes out and the player's state is discarded.
                                if (status == NetConnectionStatus.Disconnected)
                                {
                                    var connection = msg.SenderConnection;
                                    PlayerSession? whoLeft = PlayerSessions.Of(connection);
                                    using (Accounts.UseFor(connection))
                                    {
                                        PlayerRelay.Left(connection);
                                        Squads.Left(connection, Log);
                                        SocialHandler.PlayerLeft(connection);
                                        SecureTrade.PlayerLeft(connection);
                                        Game.Disconnected(connection, Log);
                                        Enemies.Disconnected(connection, Log);
                                        CombatSimServer.Disconnected(connection);
                                        Tutorial.Disconnected(connection, Log);
                                        DungeonServer.Disconnected(connection, Log);
                                        WorldServer.Disconnected(connection, Log);
                                        PilotProgression.Disconnected(connection);
                                        LootDrops.Disconnected(connection);
                                        AdminHandler.Disconnected(connection);
                                    }
                                    PlayerSessions.Unbind(connection);
                                    if (role == RoleNexus && connection != null)
                                        ForgetWelcomedInNexus(connection.RemoteUniqueIdentifier);
                                    if (whoLeft != null)
                                    {
                                        bool stillOnline = PlayerSessions.IsOnline(whoLeft.Account, null);
                                        Log("PLAYER", $"{whoLeft.Name} left the {label}" +
                                            (stillOnline ? " (still online on another server)" : $"; {PlayerSessions.OnlineCount()} player(s) online"));
                                        if (!stillOnline && role == RoleNexus)
                                            TellOthers(server, connection, $"{whoLeft.Name} left the server.");
                                    }
                                }
                                break;
                            }
                            case NetIncomingMessageType.Data:
                            {
                                // An error in a handler becomes a log line; the UDP thread keeps going.
                                var received = msg;
                                MessageLog.RunSafe($"data from {received.SenderEndPoint} [{label}]",
                                    () => HandleData(server, received, role), t => Log("ERROR", t));
                                break;
                            }
                            // Outside any connection: only the launcher's router port test (Shared\Network\PortProbe.cs).
                            case NetIncomingMessageType.UnconnectedData:
                                AnswerPortProbe(server, msg);
                                break;
                            case NetIncomingMessageType.DebugMessage:
                            case NetIncomingMessageType.WarningMessage:
                            case NetIncomingMessageType.ErrorMessage:
                                Log("UDP", $"{msg.MessageType}: {msg.ReadString()}");
                                break;
                        }
                        server.Recycle(msg);
                    }

                    // Commands typed in the server console (launcher: Server > Console) for the players of this server.
                    ConsoleCommands.Run(server, RoleName(role), Clock.Elapsed.TotalSeconds, Log, label);

                    // Enemies of this server: AI, shots, waves and UpdateUnitsBatch (20 times per second).
                    Enemies.Update(server, RoleName(role), Clock.Elapsed.TotalSeconds, Log);

                    // Tutorial script: rooms, gates, boss, crates and the portal to the Nexus.
                    if (role == RoleTutorial)
                        Tutorial.Update(server, Clock.Elapsed.TotalSeconds, Log);

                    // Dungeon: rooms, gates, bosses, exit (DungeonServer).
                    if (role == RoleDungeon)
                    {
                        DungeonServer.Update(server, Clock.Elapsed.TotalSeconds, Log);
                        DungeonServer.PublishCounts(Clock.Elapsed.TotalSeconds);
                    }

                    // Open world: regions, enemies near the players and the dungeon carriers (WorldServer).
                    if (role == RoleWorld)
                    {
                        WorldServer.Update(server, Clock.Elapsed.TotalSeconds, Log);
                        PortalCounts.PublishWorld(server.ConnectionsCount);
                    }

                    // Squads of the open world and of the dungeon runs: who flies with whom, the leader and the power levels (Social\Squads.cs).
                    if (role == RoleWorld || role == RoleDungeon)
                        Squads.Update(server, Clock.Elapsed.TotalSeconds, Log);

                    if (role == RoleCombatSim)
                        CombatSimServer.Update(server, Clock.Elapsed.TotalSeconds, Log);

                    // Carrier missions: the players of the Nexus are told when the list of missions changes (MissionUpdates).
                    if (role == RoleNexus)
                    {
                        MissionUpdates.Update(server, Clock.Elapsed.TotalSeconds, Log);
                        // The quest arrow of the city: the carrier of the dungeon the tracked mission needs (Quests\NexusQuestPointer.cs).
                        NexusQuestPointer.Update(server, Clock.Elapsed.TotalSeconds, Log);
                    }

                    // The players on the portals this server made (ClientReceivePortalUpdate), when a number changed.
                    PortalCounts.Update(server, Clock.Elapsed.TotalSeconds);

                    // The drop ships of the dungeon keys: doors open, countdown over, gone (KeyCarriers).
                    if (role == RoleNexus)
                        KeyCarriers.Update(server, Clock.Elapsed.TotalSeconds, Log);

                    // Sale stalls: the signs follow who sees each vendor; a stall whose vendor is gone closes.
                    SaleStalls.Update(server, Clock.Elapsed.TotalSeconds, Log);

                    // The shots of this turn (the enemies' and the other players') go out as one GunFire or one GunFireBatch per player.
                    GunFireBatcher.Flush(server);

                    // Scheduled events: tells the planes when one starts or ends (ScheduledEvents).
                    ScheduledEvents.Update(server, RoleName(role), Clock.Elapsed.TotalSeconds, Log);

                    // Progression: players near each plane (ClientReceiveReliableStats), once per second.
                    PilotProgression.Update(server, Clock.Elapsed.TotalSeconds);

                    // Loot bags whose time ran out leave the world.
                    LootDrops.Update(server, Clock.Elapsed.TotalSeconds);

                    // Server statistics: how long this turn took (/stats and the game's server time chart).
                    ServerStats.Tick(server, label, Clock.Elapsed.TotalSeconds, Clock.Elapsed.TotalSeconds - loopStart);
                }
                catch (Exception e)
                {
                    // The first ones in full, then one in a thousand: a fault that comes back every turn must not fill the log (200 turns a second).
                    loopErrors++;
                    if (loopErrors <= 20 || loopErrors % 1000 == 0)
                        Log("ERROR", $"[{label}] turn of the server failed ({loopErrors} so far): {e.GetType().Name}: {e.Message}{Environment.NewLine}{e.StackTrace}");
                }

                Thread.Sleep(5);
            }
        }) { IsBackground = true }.Start();
    }

    // The launcher's router port test (Shared\Network\PortProbe.cs): a short answer to whoever asked, through the same way back.
    static void AnswerPortProbe(NetServer server, NetIncomingMessage msg)
    {
        if (!ServerNetworkSettingsFile.OpenToOtherPcs && !PlayerSessions.IsThisPc(PlayerSessions.Normalize(msg.SenderEndPoint.Address))) return;
        if (msg.LengthBytes > 64) return;
        string? answer = SteambirdsShared.PortProbe.Answer(System.Text.Encoding.ASCII.GetString(msg.ReadBytes(msg.LengthBytes)), ServerNetworkSettingsFile.InstanceId);
        if (answer == null) return;
        NetOutgoingMessage reply = server.CreateMessage();
        reply.Write(System.Text.Encoding.ASCII.GetBytes(answer));
        server.SendUnconnectedMessage(reply, msg.SenderEndPoint);
    }
}
