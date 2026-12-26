using Lidgren.Network;

// ServerRequestQuestGoalSourceInfo (12007): the line under a goal of the quest window, "Found in mission: X" with the time of the
// next one ("now" or a countdown). The client asks for every goal it shows and answers nothing when the reply has no source.
//
// What the game's data gives: the missions (the dungeons of the carrier list) and their quest, whose goals are units. So a goal that
// kills, collects from or meets a unit that a mission of this server's carrier list has as its goal gets that mission as its source;
// the source is "now" while the dungeon is open and a countdown while it is scheduled (dungeons.json opensAt). The original server
// also pointed crafting goals at the quests that make the item and open-world missions at the goals of the Workshop recipes: that
// table is not in the client, so those goals show no source (the same as before this answer existed).
//
// The game's global "questGoalSourceThresholdHideCommon" (10): a unit that is the goal of more missions than this is "common" and the
// goal shows no source (a hint that names ten places is no hint).
public static class QuestGoalSources
{
    public const ushort MsgServerRequestQuestGoalSourceInfo = 12007;
    private const ushort MsgRpcReply = 52428;
    private const byte SourceMission = 0;      // QuestGoalSourceInfo.Type.MISSION

    // What a goal points at.
    public readonly record struct Source(string MissionId, bool IsNow, DateTime? NextTime);

    // The source of a goal, or null for "no hint". goalUnits: the units of the goal (kill, collect, encounter).
    public static Source? Find(IReadOnlyCollection<string> goalUnits)
    {
        if (goalUnits.Count == 0 || !ConfigBinary.Loaded) return null;
        int threshold = Math.Max(1, ConfigBinary.Get("global")["questGoalSourceThresholdHideCommon"].AsInt(10));

        var matches = new List<(string Terrain, string MissionId)>();
        foreach (KeyValuePair<string, string> pair in MissionTransport.ConfigIds())
        {
            MissionBrief? brief = MissionQuests.ForDungeon(pair.Key);
            if (brief == null || !brief.GoalUnits.Any(u => goalUnits.Contains(u, StringComparer.Ordinal))) continue;
            matches.Add((pair.Key, pair.Value));
        }
        if (matches.Count == 0 || matches.Count > threshold) return null;

        // The one that is open now wins, else the one that opens first, else the first (no time to show).
        List<MissionTransport.MissionRef> open = MissionTransport.Available();
        foreach ((string terrain, string missionId) in matches)
            if (open.Any(m => string.Equals(m.Type, terrain, StringComparison.OrdinalIgnoreCase))) return new Source(missionId, true, null);
        List<MissionTransport.MissionRef> later = MissionTransport.Upcoming();
        MissionTransport.MissionRef? soonest = later.Where(m => matches.Any(x => string.Equals(x.Terrain, m.Type, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(m => m.StartUtc).FirstOrDefault();
        if (soonest != null) return new Source(soonest.ConfigId, false, soonest.StartUtc);
        return new Source(matches[0].MissionId, false, null);
    }

    // The units of a goal of a quest the player has (a quest instance id or a config id). Empty = nothing to look for.
    private static IReadOnlyCollection<string> GoalUnits(string questId, int goalIndex)
    {
        QuestDef? def = QuestCatalog.Get(QuestCatalog.Parse(questId).ConfigId);
        if (def == null || goalIndex < 0 || goalIndex >= def.Goals.Count) return Array.Empty<string>();
        return def.Goals[goalIndex].Units;
    }

    // The message is positioned after the id: string questInstanceId, int goalIndex, ushort rpcId.
    public static void Answer(NetServer server, NetConnection connection, string role, NetIncomingMessage msg)
    {
        string questId = msg.ReadString() ?? "";
        int goalIndex = msg.ReadInt32();
        ushort rpc = msg.ReadUInt16();
        Source? source = Find(GoalUnits(questId, goalIndex));

        NetOutgoingMessage r = server.CreateMessage();
        r.Write(MsgRpcReply);
        r.Write(rpc);
        r.Write(true);
        // QuestGoalMissionInfoSerializer: byte sourceType, string sourceConfigId, bool isNow, bool hasNextTime, long ticks when it has one.
        r.Write(SourceMission);
        r.Write(source?.MissionId ?? "");
        r.Write(source?.IsNow ?? false);
        bool hasNext = source?.NextTime != null;
        r.Write(hasNext);
        if (hasNext) r.Write(source!.Value.NextTime!.Value.ToUniversalTime().Ticks);
        server.SendMessage(r, connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
