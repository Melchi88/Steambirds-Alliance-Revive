using System.Net;
using Lidgren.Network;

// Program (part): sending the client to another server (Nexus, dungeon) and creating the player's plane in the world.

public static partial class Program
{
    // The client leaves by itself right after a switch message ("Switching to other server"), but over a bad link its
    // disconnect packet can get lost (23/11 test, a player on another continent): the old connection then lingered in the room
    // until the 25 s timeout. If it is still connected a few seconds later, the server closes it.
    static void DisconnectIfStillHere(NetConnection connection)
    {
        Task.Delay(6000).ContinueWith(_ =>
        {
            if (connection.Status == NetConnectionStatus.Connected) connection.Disconnect("Switching to other server");
        });
    }

    // A player on another PC was sent to another server of this host, but never showed up there: the usual cause is a UDP port that is
    // not forwarded in the router (23/11 test: the open world port was closed and the player just stayed disconnected, with no
    // message anywhere). The host gets a warning in the console that names the port. Players on this PC are not checked.
    static void WatchArrival(string accountId, string playerName, IPEndPoint destination, byte targetRole, string place)
    {
        if (IPAddress.IsLoopback(destination.Address)) return;
        Task.Delay(20000).ContinueWith(_ =>
        {
            Presence.Here? here = Presence.Find(accountId);
            if (here != null && here.Role == targetRole) return;
            Log("NETWORK", $"WARNING: {playerName} was sent to the {place} server ({destination}) and did not arrive within 20 s. " +
                $"If the player did not simply quit, UDP port {destination.Port} is probably not forwarded in the router " +
                "(or the firewall blocks it): forward every UDP port of the Connection page, not only the HTTP one.");
        });
    }

    // Switches the client to the Nexus. With a live plane ClientSwitchToServerWithPlane goes out: the client stores the
    // characterId and, at the Nexus, requests the spawn of that plane by itself (the same plane of the tutorial).
    // Several Nexus: "nexus" is the Nexus to go to (null = the one the player was in last, Program.Nexus.cs).
    static void SendToNexus(NetServer server, NetConnection connection, string reason, int? nexus = null)
    {
        // Also called by the update loop (tutorial and dungeon exit): the account is the one of this connection's player.
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        // A Combat Sim death must not carry the temporary plane back. The hangar plane is the one they docked with.
        string? characterId = CombatSimServer.HangarCharacter(connection) ?? Game.GetPlaneCharacterId(connection);
        Accounts.SavedPlane? plane = Accounts.GetPlane(characterId);
        int index = ChooseNexus(connection, nexus);
        IPEndPoint destination = PlayerSessions.AddressFor(connection, NexusRooms.Address(index));
        string hostName = NexusRooms.Several ? NexusRooms.Name(index) : "Nexus";

        var swap = server.CreateMessage();
        if (plane != null)
        {
            PlayerData.WriteClientSwitchToServerWithPlane(swap, destination, NexusRooms.HostId(index), hostName, BuildVersion, NexusTags,
                Accounts.AccountId, plane.CharacterId, plane.Class, plane.Variant, plane.Level, plane.Xp);
        }
        else
        {
            PlayerData.WriteClientSwitchToServer(swap, destination, NexusRooms.HostId(index), hostName, BuildVersion, NexusTags);
        }
        int bytes = swap.LengthBytes;
        server.SendMessage(swap, connection, NetDeliveryMethod.ReliableOrdered, 0);
        DisconnectIfStillHere(connection);
        WatchArrival(Accounts.AccountIdText, PlayerSessions.NameOf(connection), destination, RoleNexus, "Nexus");
        Log("NEXUS", $"{reason} -> {(plane != null ? "ClientSwitchToServerWithPlane" : "ClientSwitchToServer")} to {destination} " +
            $"({PlayerSessions.NameOf(connection)}, {bytes} bytes{(plane != null ? $", plane {plane.Class}/{plane.Variant} {plane.CharacterId}" : ", no plane")}" +
            $"{(NexusRooms.Several ? ", " + NexusRooms.Name(index) : "")})");
    }

    // Switches the client to the dungeon server, with the plane, for the dungeon "type" (client terrain, e.g. DungeonBomb).
    // The next connection of this account to the dungeon server gets that dungeon (DungeonServer.SetPending).
    static void SendToDungeon(NetServer server, NetConnection connection, string type, string reason)
    {
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        DungeonServer.SetPending(Accounts.AccountIdText, type);
        string? characterId = Game.GetPlaneCharacterId(connection);
        // Map test mode: the player never spawned a plane in the Nexus, so the plane of the test loadout (else the account's first) goes along.
        if (characterId == null && MapTest.Active) characterId = MapTest.TestPlaneId(Log);
        Accounts.SavedPlane? plane = Accounts.GetPlane(characterId);
        IPEndPoint destination = PlayerSessions.AddressFor(connection, DungeonAddress);

        var swap = server.CreateMessage();
        if (plane != null)
        {
            PlayerData.WriteClientSwitchToServerWithPlane(swap, destination, HostIdDungeon, type, BuildVersion, null,
                Accounts.AccountId, plane.CharacterId, plane.Class, plane.Variant, plane.Level, plane.Xp);
        }
        else
        {
            PlayerData.WriteClientSwitchToServer(swap, destination, HostIdDungeon, type, BuildVersion);
        }
        int bytes = swap.LengthBytes;
        server.SendMessage(swap, connection, NetDeliveryMethod.ReliableOrdered, 0);
        DisconnectIfStillHere(connection);
        WatchArrival(Accounts.AccountIdText, PlayerSessions.NameOf(connection), destination, RoleDungeon, "dungeon");
        Log("DUNGEON", $"{reason} -> {(plane != null ? "ClientSwitchToServerWithPlane" : "ClientSwitchToServer")} to {destination} " +
            $"({type}, {PlayerSessions.NameOf(connection)}, {bytes} bytes{(plane != null ? $", plane {plane.Class}/{plane.Variant}" : ", no plane")})");
    }

    // The walker tutorial is over. The game's first mission (kill 3 Scavenger Convoys, Quests\FirstMission.cs) is played
    // in the open world; Rebel City comes after it. An account that already finished that mission goes to the Nexus,
    // which is also the fallback when the world cannot be built.
    static void LeaveTutorial(NetServer server, NetConnection connection, string reason)
    {
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        string version = Tutorial.Requested();
        Accounts.MarkDungeonFinished(version);
        // The first mission follows the basic training; a second training goes back to Rebel City.
        if (Tutorial.IsBasic(version) && FirstMission.ShouldEnterWorld())
        {
            FirstMission.Begin();
            if (WorldServer.Available(out string why))
            {
                SendToWorld(server, connection, reason);
                return;
            }
            Log("TUTORIAL", reason + ": the open world is unavailable (" + why + "), so the first mission waits and this pilot goes to the Nexus");
        }
        SendToNexus(server, connection, reason);
    }

    // Switches the client to the open world server (terrain "Basic"), with the plane.
    static void SendToWorld(NetServer server, NetConnection connection, string reason)
    {
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        string? characterId = Game.GetPlaneCharacterId(connection);
        Accounts.SavedPlane? plane = Accounts.GetPlane(characterId);
        IPEndPoint destination = PlayerSessions.AddressFor(connection, WorldAddress);
        string name = WorldServer.ShownName();

        var swap = server.CreateMessage();
        if (plane != null)
        {
            PlayerData.WriteClientSwitchToServerWithPlane(swap, destination, HostIdWorld, name, BuildVersion, null,
                Accounts.AccountId, plane.CharacterId, plane.Class, plane.Variant, plane.Level, plane.Xp);
        }
        else
        {
            PlayerData.WriteClientSwitchToServer(swap, destination, HostIdWorld, name, BuildVersion);
        }
        int bytes = swap.LengthBytes;
        server.SendMessage(swap, connection, NetDeliveryMethod.ReliableOrdered, 0);
        DisconnectIfStillHere(connection);
        WatchArrival(Accounts.AccountIdText, PlayerSessions.NameOf(connection), destination, RoleWorld, "open world");
        Log("WORLD", $"{reason} -> {(plane != null ? "ClientSwitchToServerWithPlane" : "ClientSwitchToServer")} to {destination} " +
            $"({PlayerSessions.NameOf(connection)}, {bytes} bytes{(plane != null ? $", plane {plane.Class}/{plane.Variant}" : ", no plane")})");
    }

    // Switches the client to the Combat Sim server with the temporary plane (mode, version and seed on the record).
    static void SendToCombatSim(NetServer server, NetConnection connection, string terrain)
    {
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        CombatSimBuilds.SimPlane? plane = CombatSimServer.PendingPlane(Accounts.AccountIdText);
        IPEndPoint destination = PlayerSessions.AddressFor(connection, CombatSimAddress);
        var swap = server.CreateMessage();
        if (plane != null)
        {
            PlayerData.WriteClientSwitchToServerWithSimPlane(swap, destination, HostIdCombatSim, terrain, BuildVersion,
                new[] { "combatsim" }, Accounts.AccountId, plane);
        }
        else
        {
            PlayerData.WriteClientSwitchToServer(swap, destination, HostIdCombatSim, terrain, BuildVersion, new[] { "combatsim" });
        }
        int bytes = swap.LengthBytes;
        server.SendMessage(swap, connection, NetDeliveryMethod.ReliableOrdered, 0);
        DisconnectIfStillHere(connection);
        WatchArrival(Accounts.AccountIdText, PlayerSessions.NameOf(connection), destination, RoleCombatSim, "Combat Sim");
        Log("COMBATSIM", $"join -> {(plane != null ? "ClientSwitchToServerWithPlane" : "ClientSwitchToServer")} to {destination} " +
            $"({terrain}, {PlayerSessions.NameOf(connection)}, {bytes} bytes{(plane != null ? $", plane {plane.PlaneClass}/{plane.Variant} {plane.ModeId}" : "")})");
    }

    // Creates the player's plane in the world (SpawnUnitsBatch) and tells the game state, the progression, the enemies and the
    // tutorial. Used by the normal spawn (ServerRequestSpawnPlayerPlane) and by the plane swap in the hangar.
    // position: null = the server's spawn point (tutorial hangar or the Rebel City eagle).
    // spawnDelay: added to the clock in the spawnTime. -1 = the client creates it at once; positive = the client waits that time
    // (the plane swap uses it so the old plane leaves before the new one enters).
    // The plane takes a new id (PlaneSpawn.NewPlaneShortId): its owner and the other players of the room know it by that id.
    static void SpawnPlane(NetServer server, NetConnection connection, byte role, string characterId,
        (float X, float Y, float Rot)? position, float spawnDelay, string origin)
    {
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        var idBytes = PlayerData.FromBase64Url(characterId);
        if (idBytes == null)
        {
            Log("SPAWN", $"[{RoleName(role)}] invalid characterId '{characterId}', spawn cancelled ({origin})");
            return;
        }

        var record = Accounts.GetPlane(characterId);
        CombatSimBuilds.SimPlane? simPlane = role == RoleCombatSim ? CombatSimServer.LivePlane(connection) : null;
        if (simPlane != null)
        {
            record = new Accounts.SavedPlane
            {
                CharacterId = simPlane.CharacterId,
                Class = simPlane.PlaneClass,
                Variant = simPlane.Variant,
                Level = simPlane.Level,
                Xp = simPlane.Xp,
                Decoration = simPlane.Decoration
            };
            characterId = simPlane.CharacterId;
        }
        else if (record == null)
        {
            Log("SPAWN", "characterId is not in the account, using walker/default");
            record = new Accounts.SavedPlane { CharacterId = characterId, Class = "walker", Variant = "default" };
        }

        if (!PlayerData.TryGetClassNetId(record.Class, out var netClass) ||
            !PlayerData.VariantNetIdShort.TryGetValue(record.Variant, out var netVariant))
        {
            Log("SPAWN", $"class '{record.Class}' or variant '{record.Variant}' has no netIdShort, spawn cancelled ({origin})");
            return;
        }

        var options = server.CreateMessage();
        // The unit options carry the look the plane is drawn with: the client makes it from the plane's decoration, or the class colors
        // plus the variant's own (Decoration.GetPlaneOrDefaultDecoration). Without it a variant skin never shows on the plane.
        SavedDecoration look = record.Decoration ?? PlaneDecoration.Default(record.Class, record.Variant);
        PlayerData.WritePlaneOptions(options, netClass, netVariant, Accounts.AccountId, idBytes, look);
        Log("SPAWN", $"look of {record.Class}/{record.Variant}: {PlaneDecoration.Describe(look)}");

        var peerId = connection.RemoteUniqueIdentifier;
        var currentTime = (float)Clock.Elapsed.TotalSeconds;
        // In the tutorial the plane spawns in the hangar (or at the last checkpoint, after a fall);
        // in the Nexus, on top of the eagle of the Rebel City square. On a plane swap, where the old plane was.
        float spawnX, spawnY, spawnRot;
        if (position != null)
        {
            (spawnX, spawnY, spawnRot) = position.Value;
        }
        else if (role == RoleTutorial)
        {
            Tutorial.SpawnPoint(connection, out spawnX, out spawnY, out spawnRot);
        }
        else if (role == RoleDungeon)
        {
            DungeonServer.SpawnPoint(connection, out spawnX, out spawnY, out spawnRot);
        }
        else if (role == RoleWorld)
        {
            WorldServer.SpawnPoint(connection, out spawnX, out spawnY, out spawnRot);
        }
        else if (role == RoleCombatSim)
        {
            CombatSimServer.SpawnPoint(connection, out spawnX, out spawnY, out spawnRot);
        }
        else
        {
            Nexus.SpawnPoint(out spawnX, out spawnY, out spawnRot);
        }

        // UnitConfig of the plane: the class's planeName (walkerClassPlane, playerPlane...). It says whether the plane flies in
        // 8 directions or always forward and whether the guns follow the mouse.
        var model = PlayerPlaneTemplates.ForClass(record.Class);

        int shortId = PlaneSpawn.NewPlaneShortId();
        var response = server.CreateMessage();
        PlaneSpawn.WritePlaneSpawn(response, peerId, shortId, currentTime + spawnDelay, spawnX, spawnY, spawnRot, options,
            model.Hash, record.Variant);
        int spawnBytes = response.LengthBytes;
        server.SendMessage(response, connection, NetDeliveryMethod.ReliableOrdered, 0);
        Log("SPAWN", $"SpawnUnitsBatch sent ({origin}; {PlayerSessions.NameOf(connection)}; {spawnBytes} bytes, options {options.LengthBytes}B, unit {shortId}, " +
            $"class={record.Class}/{netClass}, variant={record.Variant}/{netVariant}, model {model.Describe()}, time {currentTime:F2}s, peer {peerId:X16}, " +
            $"pos ({spawnX:0.#}, {spawnY:0.#}))");

        // The game state (Game) now knows which unit is this player's plane.
        Game.PlaneCreated(connection, RoleName(role), shortId, spawnX, spawnY, Clock.Elapsed.TotalSeconds, characterId, record.Class);
        // Multiplayer: the plane appears for the other players of the server, and theirs for this one.
        PlayerRelay.PlaneSpawned(connection, shortId, characterId, idBytes, record.Class, netClass, netVariant, model.Hash,
            Accounts.Pilot().Level, spawnX, spawnY, spawnRot, Clock.Elapsed.TotalSeconds, look, Log);
        // Progression: statistics of nearby players (pilot skills) from now on.
        PilotProgression.PlaneSpawned(server, connection, RoleName(role), characterId, Clock.Elapsed.TotalSeconds);

        if (role == RoleTutorial)
        {
            // Tutorial: the script (Tutorial) starts or continues from where it stopped.
            Tutorial.PlaneSpawned(server, connection, Clock.Elapsed.TotalSeconds, Log);
        }
        else if (role == RoleDungeon)
        {
            // Dungeon: the gates spawn and the first room waits for the player (or the progress continues after a fall).
            DungeonServer.PlaneSpawned(server, connection, Clock.Elapsed.TotalSeconds, Log);
        }
        else if (role == RoleWorld)
        {
            // Open world: the carriers and units that already exist, and the name of the region.
            WorldServer.PlaneSpawned(server, connection, Clock.Elapsed.TotalSeconds, Log);
        }
        else if (role == RoleCombatSim)
        {
            CombatSimServer.PlaneSpawned(server, connection, Clock.Elapsed.TotalSeconds, Log);
        }
        else
        {
            // Nexus: encounters of enemies.json for "nexus" (if any) and the arrival message. With Nexus combat on, the players of this
            // Nexus share one enemy instance, so everybody sees the turrets and mines (Network\NexusCombat.cs).
            bool sharing = NexusCombat.ShareEnemies(server, connection, Clock.Elapsed.TotalSeconds, Log);
            Enemies.PlayerPlaneSpawned(server, connection, RoleName(role), Clock.Elapsed.TotalSeconds, Log);
            if (sharing) Enemies.SendStateTo(connection, Clock.Elapsed.TotalSeconds);
            if (MarkWelcomedInNexus(peerId))
            {
                // Buildings already went out when the player joined (the plane-selection camera needs the Hangar).
                // Carriers of the dungeons open in dungeons.json (entering takes you to the dungeon server).
                DungeonCatalog.SendNexusPortals(server, connection, Clock.Elapsed.TotalSeconds, Log);
                // The drop ships other players summoned with a key.
                KeyCarriers.SendTo(server, connection, Clock.Elapsed.TotalSeconds);
                // The portal to the open world (world.json).
                WorldServer.SendNexusPortal(server, connection, Clock.Elapsed.TotalSeconds, Log);
                WorldObjects.SendChat(server, connection,
                    $"Welcome to {Nexus.Name}! The stores, the Workshop and the Pub are open. Type /help to see the chat commands.");
                ServerNetworkSettings network = ServerNetworkSettingsFile.Current;
                if (!string.IsNullOrWhiteSpace(network.WelcomeMessage)) WorldObjects.SendChat(server, connection, network.WelcomeMessage);
                if (network.NexusCombat)
                    WorldObjects.SendChat(server, connection,
                        "Nexus combat is on: shoot and use your skills here, the other pilots see them (needs Steambirds Quieter 1.33.0 or newer).");
                // Several Nexus: which one this is (the others cannot see these players) and how to change.
                if (NexusRooms.Several)
                {
                    int here = NexusRooms.IndexOf(server);
                    WorldObjects.SendChat(server, connection,
                        $"You are in {NexusRooms.Name(here)} ({NexusRooms.PlayersIn(here)}/{NexusRooms.Capacity} players). " +
                        "The options menu (Teleport to other Nexus) lists the other Nexus.");
                }
                List<string> online = PlayerSessions.OnlineNames();
                if (online.Count > 1)
                {
                    WorldObjects.SendChat(server, connection, 
                        $"{network.ServerName}: {online.Count} players online ({string.Join(", ", online)}). /players lists them.");
                }
            }
        }
    }
}
