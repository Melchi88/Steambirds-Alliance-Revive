using Lidgren.Network;

// The island mission of the open world: "Free <zone> from Imperial control".
//
// What is from the game: the client draws this mission by itself while it is on the world server (ActiveQuestUI.SetupIslandQuest
// and UpdateIslandQuest, texts quest_island_* of Texts/en-US/ui): reach level questIslandQuestRecommendedLevel, "Kill N remaining
// bosses guarding Meowza", "Take down the Great Leader Meowza". N is GameClient.NumWorldBossesRemaining: the bossesRemaining of
// ClientWelcomeMessage, then every ClientSetNumBossesRemaining; the goal is ticked at 0.
// What is rebuilt (which bosses guarded Meowza, about 20 per island, lived on the original server only):
//   - The guards: every boss the zones of this world keep (WorldEnemyLists.Minimums, the same list the boss arenas use) whose unit
//     tier is at least meowzaGuardMinTier of world.json (7). Each one counts once: a guard that comes back after it died does not
//     count again. The count is made when the world is built, so a new world starts the mission again.
//   - The end: when the last guard dies, every player of the world goes to The Great Leader's Command Center (DungeonFinalBoss)
//     after MeowzaDelay seconds (meowzaTransport: false keeps them in the world). Everyone joins the same run of it.
public static partial class WorldServer
{
    public const string MeowzaDungeon = "DungeonFinalBoss";
    private const double MeowzaDelay = 10.0;

    // The island mission's quest id (QuestManager.ISLAND_QUEST_PREFIX "Q-island-" + the server's procId). The world welcome sends it
    // as activeQuestId, so the mission is the one on screen when the player arrives ([-] still cycles to the others). The client only
    // shows it when its global config allows island quests: this build turns them off and the plugin turns them back on
    // (QuieterPlugin\GameConfigTweaks.cs, 1.31.0).
    public static string IslandQuestId(string procId) => "Q-island-" + procId;

    // The procId of the open world server (the welcome and the island quest id use it).
    public const string ProcId = "revive-world-1";

    // The guards of Meowza of a new world.
    private static void BuildGuards(Session s, WorldSettings settings, Action<string, string> log)
    {
        s.GuardsLeft.Clear();
        s.MeowzaAt = 0;
        var names = new List<string>();
        foreach (WorldData.Region region in WorldData.Regions.Where(r => r.SortOrder >= 0))
        {
            // A zone that is not on this map (no spawn site) cannot keep its bosses.
            if (!s.Sites.Any(site => site.Region == region)) continue;
            var bosses = new HashSet<string>(WorldEnemyPools.BossChoicesFor(region).Select(b => b.Name), StringComparer.OrdinalIgnoreCase);
            string hostBoss = WorldEnemyLists.Of(region.Name)?.Boss ?? "";
            if (hostBoss.Length > 0) bosses.Add(hostBoss);
            foreach ((string unit, int count) in WorldEnemyLists.Minimums(region.Name))
            {
                if (!bosses.Contains(unit)) continue;
                if (!Finished(region.Name, unit)) continue;   // it never spawns, so it cannot guard anything
                Enemies.UnitSummary? info = Enemies.FindUnit(unit);
                if (info == null || !IsGuardUnit(info, settings)) continue;
                s.GuardsLeft[KeepKey(region.Name, unit)] = count;
                names.Add(unit + (count > 1 ? " x" + count : "") + " (" + region.Name + ", tier " + info.Tier + ")");
            }
        }
        s.GuardsInitial = s.GuardsLeft.Values.Sum();
        log("WORLD", "[world] island mission: " + s.GuardsInitial + " boss(es) " +
            (settings.MeowzaGuardLevel > 0 ? "of the game's island for level " + settings.MeowzaGuardLevel : "of tier " + settings.MeowzaGuardMinTier + "+") + " guard Meowza" +
            (names.Count > 0 ? ": " + string.Join(", ", names) : ""));
    }

    // Bosses guarding Meowza for the welcome message: how many the world started with and how many are left.
    public static (int Initial, int Remaining) GuardCounts(NetConnection? connection)
    {
        lock (Game.Lock)
        {
            Session? s = session;
            if (s == null || s.Map == null) return (0, 0);
            return (s.GuardsInitial, s.GuardsLeft.Values.Sum());
        }
    }

    // A kept boss died: one guard less when it was one. The last one starts the trip to Meowza.
    private static void GuardKilled(Session s, string regionName, string unit, double now, Action<string, string> log)
    {
        string key = KeepKey(regionName, unit);
        if (!s.GuardsLeft.TryGetValue(key, out int left) || left <= 0) return;
        s.GuardsLeft[key] = left - 1;
        int remaining = s.GuardsLeft.Values.Sum();
        Enemies.RefreshBossCount(Role);
        log("WORLD", "[world] " + unit + " (" + regionName + ") guarding Meowza is down: " + remaining + " of " + s.GuardsInitial + " left");
        if (remaining > 0 || s.MeowzaAt != 0) return;
        if (!WorldSettingsFile.Current.MeowzaTransport)
        {
            s.MeowzaAt = -1;
            log("WORLD", "[world] every boss guarding Meowza is down (meowzaTransport is off: the players stay in the world)");
            return;
        }
        s.MeowzaAt = now + MeowzaDelay;
        Chat(s, "Every boss guarding Meowza is down! Everyone goes to The Great Leader's Command Center in " + (int)MeowzaDelay + " seconds.");
        log("WORLD", "[world] every boss guarding Meowza is down: the players go to " + MeowzaDungeon + " in " + (int)MeowzaDelay + " seconds");
    }

    // Sends every player of the world to Meowza once the time comes.
    private static void UpdateMeowza(Session s, double now)
    {
        if (s.MeowzaAt <= 0 || now < s.MeowzaAt) return;
        s.MeowzaAt = -1;
        if (SwitchToDungeon == null) return;
        foreach (NetConnection member in Connected(s))
            SwitchToDungeon(s.Server, member, MeowzaDungeon, "[world] the bosses guarding Meowza are down");
    }
}
