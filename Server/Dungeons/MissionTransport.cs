using System.Globalization;
using Lidgren.Network;

// Mission Transport: the mega carrier at the end of the main ramp of Rebel City (Nexus building prefab 30, "carrier of the
// missions"). Docking there opens the client's mission list (UGUIMissions), which asks the server for it with
// ServerListMissions (12000) and, when the player picks one, sends ServerMissionJoin (12001).
//
// Here the list holds one mission per open dungeon of dungeons.json (the mission ids of the game's own "missions"
// config: "dungeon_bomb", "DQ_KEB_sneezy"...). The client shows the mission name, tier and quest text from its own texts.
// Picking one answers MissionJoinResult.SWITCH_SERVER and sends the player to the dungeon server, like a dungeon carrier.
//
// The list also carries the account's mission of the tutorial campaign (Quests\TutorialCampaign.cs), first and highlighted,
// in the open world (tut_02, tut_04) or in a dungeon (tut_03, tut_05).
//
// The host chooses how players get into dungeons in dungeons.json "entryMode": "both" (carriers outside the city and
// this list), "portals" (carriers only: the list stays empty) or "missionTransport" (this list only: no carriers).
//
// The rest of the chain of the game's mission messages (MissionUpdates.cs): ClientMissionsChanged (12002) when the list changes, the
// schedule (the "Upcoming" half of the list: a dungeon with a future "opensAt") and ClientMissionsPickFollowUpMission (12003) after a run.
//
// Note: the client hides the missions of a higher tier than the plane while there are missions of the plane's own tier
// (MissionConfig.hideBelowPlaneLevel / defaultQuestTierHideBelowPlaneLevel of the game). That is the game's own rule.
public static class MissionTransport
{
    public const ushort MsgServerListMissions = 12000;
    public const ushort MsgServerMissionJoin = 12001;
    private const ushort MsgRpcReply = 52428;

    // MissionJoinResult of the client.
    private const byte JoinStayOnServer = 0;
    private const byte JoinSwitchServer = 1;
    private const byte JoinError = 2;

    // GeneralID: high part of the mission ids (never 0: GeneralID.IsValid) and of the squad ids.
    private const ulong MissionHigh = 0x1000000000000001UL;
    private const ulong SquadHigh = 0x1000000000000002UL;

    public sealed class MissionRef
    {
        public string Type = "";
        public string ConfigId = "";
        public ulong Low;
        public DateTime StartUtc;         // look-ahead entries only: when the dungeon opens
        public TutorialCampaign.Step? Campaign;   // a mission of the tutorial (the client highlights it)
    }

    private static Dictionary<string, string>? configIds;   // dungeon type -> id of its mission in the game's config

    public static bool IsMissionRpc(ushort id) => id == MsgServerListMissions || id == MsgServerMissionJoin;

    // The message is positioned after the message id. tag: "[nexus]".
    public static void HandleRpc(NetServer server, NetIncomingMessage msg, ushort id, string tag, Action<string, string> log)
    {
        NetConnection connection = msg.SenderConnection;
        // The Nexus has the Mission Transport; a player who just finished a run is offered the list where they stand, to pick the next
        // mission without going back to the city (MissionUpdates.PickFollowUp).
        bool here = tag == "[nexus]" || MissionUpdates.FollowUpOpen(connection);
        bool offered = here && DungeonCatalog.MissionTransportEnabled;
        // The tutorial mission is listed whatever the entryMode: it is the only way to it.
        MissionRef? campaign = here ? CampaignMission() : null;

        if (id == MsgServerListMissions)
        {
            ushort rpc = msg.ReadUInt16();
            List<MissionRef> missions = offered ? Available() : new List<MissionRef>();
            if (campaign != null) missions.Insert(0, campaign);
            List<MissionRef> upcoming = offered ? Upcoming() : new List<MissionRef>();

            NetOutgoingMessage r = server.CreateMessage();
            r.Write(MsgRpcReply);
            r.Write(rpc);
            r.Write(true);
            WriteList(r, missions, upcoming);
            server.SendMessage(r, connection, NetDeliveryMethod.ReliableOrdered, 0);
            log("MISSION", tag + " ServerListMissions -> " + missions.Count + " mission(s)" +
                (missions.Count > 0 ? ": " + string.Join(", ", missions.Select(m => m.ConfigId)) : tag == "[nexus]"
                    ? " (entryMode '" + DungeonCatalog.EntryMode + "')" : " (only the Nexus has the Mission Transport)") +
                (upcoming.Count > 0 ? "; upcoming: " + string.Join(", ", upcoming.Select(m => m.ConfigId + " at " + m.StartUtc.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture))) : ""));
            return;
        }

        // ServerMissionJoin(GeneralID missionId, GeneralID squadId) -> MissionJoinResult
        msg.ReadUInt64();
        ulong low = msg.ReadUInt64();
        msg.ReadUInt64();
        msg.ReadUInt64();
        ushort joinRpc = msg.ReadUInt16();

        if (campaign != null && campaign.Low == low)
        {
            JoinCampaign(server, connection, campaign.Campaign!, joinRpc, tag, log);
            return;
        }

        MissionRef? mission = offered ? Available().FirstOrDefault(m => m.Low == low) : null;
        DungeonCatalog.Entry? entry = mission == null ? null : DungeonCatalog.Find(mission.Type);
        if (entry != null && !entry.IsOpen(DateTime.Now, out _)) entry = null;

        Answer(server, connection, joinRpc, entry != null ? JoinSwitchServer : JoinError);

        if (entry == null)
        {
            log("MISSION", tag + " ServerMissionJoin(" + low.ToString("x") + ") -> ERROR (unknown or closed mission)");
            return;
        }
        log("MISSION", tag + " ServerMissionJoin(" + mission!.ConfigId + ") -> SWITCH_SERVER: " + entry.Label);
        MissionUpdates.Joined(connection);
        DungeonServer.SwitchToDungeon?.Invoke(server, connection, entry.Type, tag + " Mission Transport (" + entry.Label + ")");
    }

    private static void Answer(NetServer server, NetConnection connection, ushort rpc, byte result)
    {
        NetOutgoingMessage answer = server.CreateMessage();
        answer.Write(MsgRpcReply);
        answer.Write(rpc);
        answer.Write(true);
        answer.Write(result);
        server.SendMessage(answer, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }

    // The account's mission of the tutorial, when its place can be played (the open world on, the dungeon open). Needs the account scope.
    private static MissionRef? CampaignMission()
    {
        TutorialCampaign.Step? step = TutorialCampaign.Next();
        if (step == null) return null;
        if (step.InWorld)
        {
            if (!WorldServer.Available(out _)) return null;
        }
        else
        {
            DungeonCatalog.Entry? dungeon = DungeonCatalog.Find(step.Dungeon);
            if (dungeon == null || !dungeon.IsOpen(DateTime.Now, out _)) return null;
        }
        return new MissionRef { Type = step.Dungeon, ConfigId = step.QuestId, Low = Hash("campaign:" + step.QuestId), Campaign = step };
    }

    private static void JoinCampaign(NetServer server, NetConnection connection, TutorialCampaign.Step step, ushort rpc, string tag,
        Action<string, string> log)
    {
        bool stays = step.InWorld && tag == "[world]";      // already in the open world: only the quest is taken
        Answer(server, connection, rpc, stays ? JoinStayOnServer : JoinSwitchServer);
        log("MISSION", tag + " ServerMissionJoin(" + step.QuestId + ") -> " + (stays ? "STAY_ON_SERVER" : "SWITCH_SERVER") + " (tutorial)");
        MissionUpdates.Joined(connection);
        TutorialCampaign.Accept(server, connection, step);
        if (stays) return;
        string reason = tag + " Mission Transport (tutorial " + step.QuestId + ")";
        if (step.InWorld) WorldServer.SwitchToWorld?.Invoke(server, connection, reason);
        else DungeonServer.SwitchToDungeon?.Invoke(server, connection, DungeonCatalog.Find(step.Dungeon)!.Type, reason);
    }

    // Open dungeons that have a mission in the game's config.
    public static List<MissionRef> Available()
    {
        Dictionary<string, string> ids = ConfigIds();
        var list = new List<MissionRef>();
        DateTime now = DateTime.Now;
        foreach (DungeonCatalog.Entry d in DungeonCatalog.All())
        {
            if (!d.IsOpen(now, out _)) continue;
            if (!ids.TryGetValue(d.Type, out string? configId)) continue;
            list.Add(new MissionRef { Type = d.Type, ConfigId = configId, Low = Hash(d.Type) });
        }
        return list;
    }

    // The schedule: turned-on dungeons with a mission that open later ("opensAt" in the future, or the next window of a repeating
    // schedule), the soonest first. The client lists
    // them under the missions ("upcoming") with the time they start; at most lookAheadTotalMaxVisible of the game's config.
    public static List<MissionRef> Upcoming()
    {
        Dictionary<string, string> ids = ConfigIds();
        var list = new List<MissionRef>();
        DateTime now = DateTime.Now;
        foreach (DungeonCatalog.Entry d in DungeonCatalog.All())
        {
            if (!d.Enabled || d.NextOpening(now) is not DateTime opens) continue;
            if (!ids.TryGetValue(d.Type, out string? configId)) continue;
            list.Add(new MissionRef { Type = d.Type, ConfigId = configId, Low = Hash(d.Type), StartUtc = opens.ToUniversalTime() });
        }
        int limit = ConfigBinary.Loaded ? Math.Max(1, ConfigBinary.Get("missions")["lookAheadTotalMaxVisible"].AsInt(5)) : 5;
        return list.OrderBy(m => m.StartUtc).Take(limit).ToList();
    }

    // MissionsAndLookAheadSerializer: count, each MissionData (MissionDataSerializer), count of the upcoming ones and each
    // MissionDataLookAhead (MissionDataLookAheadSerializer: string configId, long start ticks, variable priority).
    private static void WriteList(NetBuffer b, List<MissionRef> missions, List<MissionRef> upcoming)
    {
        long start = DateTime.UtcNow.AddMinutes(-1).Ticks;
        long end = DateTime.UtcNow.AddDays(1).Ticks;

        b.WriteVariableInt32(missions.Count);
        foreach (MissionRef m in missions)
        {
            // The pilots of the run a newcomer would join, and when its join window closes (dungeons.json joinWindowSeconds; no window = far away).
            int joined = 0;
            long joinEnd = end;
            if (m.Campaign == null)
            {
                DungeonServer.JoinInfo(m.Type, out joined, out double windowLeft);
                if (windowLeft > 0) joinEnd = DateTime.UtcNow.AddSeconds(windowLeft).Ticks;
            }
            b.Write(MissionHigh);                  // Id
            b.Write(m.Low);
            b.Write(SquadHigh);                    // SquadId
            b.Write(m.Low);
            b.Write(m.ConfigId);
            b.Write(start);                        // StartTime
            b.WriteVariableInt32(1);               // QuestInstanceSeed
            b.Write(end);                          // QuestEndTime
            b.Write(end);                          // MissionEndTime
            b.Write(joinEnd);                      // SquadJoinEndTime
            b.WriteVariableInt32(joined);          // PeopleJoined
            b.WriteVariableInt32(0);               // PeopleFromFlockJoined
            b.WriteVariableInt32(0);               // FriendsJoined
            b.Write(m.Campaign != null);           // IsHighlighted
            b.WriteVariableInt32(0);               // ListSortPriority (x1024)
            b.WriteVariableInt32(0);               // Progress (x1024)
        }
        b.WriteVariableInt32(upcoming.Count);
        foreach (MissionRef m in upcoming)
        {
            b.Write(m.ConfigId);
            b.Write(m.StartUtc.Ticks);             // StartTime
            b.WriteVariableInt32(0);               // Priority
        }
    }

    // dungeon terrain -> id of its mission in the "missions" file of the game's configBinary (the first one of the terrain).
    public static Dictionary<string, string> ConfigIds()
    {
        if (configIds != null) return configIds;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ConfigNode mission in ConfigBinary.Get("missions")["missions"].Items)
        {
            if (!string.Equals(mission["serverRole"].AsString(""), "Dungeon", StringComparison.OrdinalIgnoreCase)) continue;
            string scenario = mission["scenario"].AsString("");
            string id = mission["id"].AsString("");
            if (scenario.Length == 0 || id.Length == 0 || found.ContainsKey(scenario)) continue;
            found[scenario] = id;
        }
        if (ConfigBinary.Loaded) configIds = found;   // not read yet: try again next time
        return found;
    }

    // Stable, never 0: the same dungeon always gets the same mission id (the client matches the list by id).
    private static ulong Hash(string text)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in text.ToLowerInvariant())
        {
            h ^= c;
            h *= 1099511628211UL;
        }
        return h == 0 ? 1UL : h;
    }
}
