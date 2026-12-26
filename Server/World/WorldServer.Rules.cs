using Lidgren.Network;
using SteambirdsShared;

// The world rules of the 0.20.0 batch that live in the world server: the island timer, the guards of Meowza by level and the group size
// of the difficulty scaling. The settings are in WorldSettings.Rules.cs; docs\open-world.md ("Island timer", "Difficulty") has the rules.
public static partial class WorldServer
{
    private sealed partial class Session
    {
        // When the next unit a biome keeps may be spawned (enemies.bossGapSeconds).
        public double NextKeptAt;
        // The island timer: when it ends (0 = not started yet, -1 = it ended), when the island's end comes after the warning (0 = not
        // yet, -1 = done: the pilots go home, or to Meowza when IslandToMeowza), and whether the last-minute warning went out.
        public double IslandFinalAt;
        public double IslandRestartAt;
        public bool IslandWarned;
        public bool IslandToMeowza;
    }

    // ------------------------------------------------------------------ the island timer

    // triggerFinalPhaseAfterTimeout of the original server, rebuilt: an island that has had pilots for islandTimerSeconds (plus a random
    // part) ends, either by sending everybody back to Rebel City after a wait ("restart", the game's own restartOverworldInsteadOfMeowza)
    // or by sending everybody to Meowza ("meowza"). The next pilot to come in finds a new world, since an empty world is discarded.
    // Both ways warn first: the chat says what is coming and when (islandTimerWaitSeconds), and again 60 seconds before. The old servers sent
    // everybody to Meowza with no word and the new pilots died without knowing why, so the Meowza way says it plainly.
    private static void UpdateIslandTimer(Session s, double now, Action<string, string> log)
    {
        WorldSettings w = WorldSettingsFile.Current;

        if (s.IslandRestartAt > 0)
        {
            if (now >= s.IslandRestartAt)
            {
                s.IslandRestartAt = -1;
                if (s.IslandToMeowza)
                {
                    SendIslandToMeowza(s, now, w, log);
                    return;
                }
                List<NetConnection> members = Connected(s);
                log("WORLD", "[world] the island timer ran out: " + members.Count + " pilot(s) go back to Rebel City, the next world is a new one");
                if (ReturnToNexus != null)
                    foreach (NetConnection member in members) ReturnToNexus(s.Server, member, "[world] the island timer ran out");
            }
            else if (!s.IslandWarned && s.IslandRestartAt - now <= 60.0)
            {
                s.IslandWarned = true;
                int left = (int)Math.Ceiling(s.IslandRestartAt - now);
                Chat(s, s.IslandToMeowza
                    ? "In " + left + " seconds everyone still on this island is taken to The Great Leader's Command Center, a boss fight. Fly back to Rebel City now to stay out of it!"
                    : "This island is lost in " + left + " seconds. Fly back to Rebel City!");
            }
            return;
        }
        if (s.IslandFinalAt < 0 || w.IslandTimerSeconds <= 0f) return;
        // The island only ages with pilots in it.
        if (Connected(s).Count == 0) return;

        if (s.IslandFinalAt == 0)
        {
            s.IslandFinalAt = now + w.IslandTimerSeconds + Random.Shared.NextDouble() * w.IslandTimerRandomSeconds;
            log("WORLD", "[world] island timer: this island ends in " + (int)(s.IslandFinalAt - now) + " seconds (" + w.IslandTimerAction + ")");
            return;
        }
        if (now < s.IslandFinalAt) return;
        s.IslandFinalAt = -1;

        bool toMeowza = w.IslandTimerAction == WorldSettings.TimerMeowza;
        if (toMeowza && (!w.MeowzaTransport || s.MeowzaAt != 0))
        {
            log("WORLD", "[world] island timer: the time is up, but the trip to Meowza is off or already on its way");
            return;
        }

        // The warning first, for both ways: the pilots know what is coming and how long they have.
        s.IslandToMeowza = toMeowza;
        s.IslandRestartAt = now + w.IslandTimerWaitSeconds;
        s.IslandWarned = w.IslandTimerWaitSeconds <= 60f;      // a short wait is one warning: the one-minute warning would only repeat it
        string wait = w.IslandTimerWaitSeconds >= 120f ? (int)Math.Ceiling(w.IslandTimerWaitSeconds / 60f) + " minutes" : (int)w.IslandTimerWaitSeconds + " seconds";
        Chat(s, toMeowza
            ? "The Imperial forces are closing in: in " + wait + " everyone still on this island is taken to The Great Leader's Command Center, a boss fight. " +
              "Fly back to Rebel City to stay out of it!"
            : "The Imperial forces are closing in: this island is lost in " + wait + ". Fly back to Rebel City!");
        log("WORLD", "[world] island timer: the time is up, the pilots " + (toMeowza ? "go to " + MeowzaDungeon : "go back to Rebel City") + " in " + (int)w.IslandTimerWaitSeconds + " seconds");
    }

    // The end of a "meowza" island: the trip starts (the Meowza server, WorldServer.Meowza.cs, switches everybody MeowzaDelay seconds later).
    private static void SendIslandToMeowza(Session s, double now, WorldSettings w, Action<string, string> log)
    {
        if (!w.MeowzaTransport || s.MeowzaAt != 0)
        {
            log("WORLD", "[world] island timer: the warning ran out, but the trip to Meowza is off or already on its way");
            return;
        }
        s.MeowzaAt = now + MeowzaDelay;
        Chat(s, "The time of this island is up! Everyone goes to The Great Leader's Command Center in " + (int)MeowzaDelay + " seconds.");
        log("WORLD", "[world] island timer: the warning ran out, the players go to " + MeowzaDungeon + " in " + (int)MeowzaDelay + " seconds");
    }

    // ------------------------------------------------------------------ the guards of Meowza by level

    // A boss the zones keep guards Meowza when its tier is at least meowzaGuardMinTier, or, with meowzaGuardLevel set, when the game's island
    // list (islandQuestEnemies: islandMin and islandMax of the unit catalog) has that level in the unit's window.
    private static bool IsGuardUnit(Enemies.UnitSummary info, WorldSettings settings) =>
        settings.MeowzaGuardLevel > 0
            ? info.IslandMin >= 0 && settings.MeowzaGuardLevel >= info.IslandMin && settings.MeowzaGuardLevel <= info.IslandMax
            : info.Tier >= settings.MeowzaGuardMinTier;

    // ------------------------------------------------------------------ difficulty: the size of a group

    // The followers a group gets with the difficulty scaling on: the party that wakes the site is the pilots within the radius of the
    // pilot nearest to it. A group the host gave exact counts for is not scaled (the caller only asks for a random group).
    private static int DifficultyGroupSize(Session s, Site site, int size)
    {
        DifficultySettings d = WorldSettingsFile.Current.Difficulty;
        if (size <= 1 || !DifficultyRules.IsActive(d) || d.GroupSizePerPlayer <= 0f) return size;
        List<(NetConnection Connection, float X, float Y)> players = Players(s);
        if (players.Count < 2) return size;

        float bestX = 0f, bestY = 0f, best2 = float.MaxValue;
        foreach ((NetConnection _, float x, float y) in players)
        {
            float dx = x - site.X, dy = y - site.Y;
            float d2 = dx * dx + dy * dy;
            if (d2 < best2)
            {
                best2 = d2;
                bestX = x;
                bestY = y;
            }
        }
        float r2 = d.Radius * d.Radius;
        int party = 0;
        foreach ((NetConnection _, float x, float y) in players)
        {
            float dx = x - bestX, dy = y - bestY;
            if (dx * dx + dy * dy <= r2) party++;
        }
        return DifficultyRules.GroupSize(d, size, party);
    }
}
