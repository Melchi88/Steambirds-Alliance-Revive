using Lidgren.Network;

// The quest pointer in the dungeons: the brown circle at the edge of the screen that points at the unit the mission asks for (the boss
// of "Bomb Factory", Meowza on her throne), with that unit's picture and its distance (the client's Radar; ClientChooseGuidanceTarget:
// Enemies.Guidance.cs). The open world has its own (World\WorldServer.Guidance.cs).
//
// What is from the game: which units a mission asks for and whether its pointer is on (MissionQuests: the goals' units and
// guidanceEnabled, true unless the goal says false; most dungeons say false so the pointer does not give the way away, the boss arenas
// and Meowza say yes), and the timing of the world's pointer: global config questGuidanceInterval (8 s) and questGuidanceHysteresis (15).
// What is rebuilt: the choice itself (the server code that picked the target is not in the client): the nearest live unit of the mission's
// goals, kept until another one is closer by more than the hysteresis, and replaced at once when it dies. dungeons.json "questPointer":
// false turns it off for the whole server.
public static partial class DungeonServer
{
    private static void UpdateGuidance(Session s, double now)
    {
        if (!DungeonCatalog.QuestPointer || s.Server == null) return;
        bool globalOn = !ConfigBinary.Loaded || ConfigBinary.Get("global")["questGuidanceEnabled"].AsBool(true);
        MissionBrief? brief = globalOn ? MissionQuests.ForDungeon(s.Entry.Type) : null;
        List<NetConnection> players = Connected(s);
        if (players.Count == 0) return;
        NetConnection handle = players[0];

        if (brief == null || !brief.Guidance || brief.GoalUnits.Count == 0)
        {
            // Nothing to point at (or the game says not to): a pointer that was set goes away once.
            if (s.Pointer.Count == 0) return;
            foreach (NetConnection member in players) Enemies.SetGuidanceTarget(handle, member, 0, now);
            s.Pointer.Clear();
            return;
        }

        float interval = ConfigBinary.Loaded ? Math.Max(1f, ConfigBinary.Get("global")["questGuidanceInterval"].AsFloat(8f)) : 8f;
        float hysteresis = ConfigBinary.Loaded ? Math.Max(0f, ConfigBinary.Get("global")["questGuidanceHysteresis"].AsFloat(15f)) : 15f;
        bool due = now >= s.PointerNext;
        List<(int Id, string Unit, float X, float Y)>? live = null;

        foreach (NetConnection member in players)
        {
            long peer = member.RemoteUniqueIdentifier;
            s.Pointer.TryGetValue(peer, out int current);
            bool lost = current != 0 && !Enemies.IsAlive(handle, current);
            if (!due && !lost) continue;
            if (!Game.GetPlane(peer, out float px, out float py, out bool alive, out _) || !alive) continue;

            live ??= Enemies.FindUnits(handle, brief.GoalUnits);
            int best = 0;
            float bestDistance = float.MaxValue, heldDistance = float.MaxValue;
            foreach ((int id, _, float x, float y) in live)
            {
                float d = MathF.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                if (id == current) heldDistance = d;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = id;
                }
            }
            // The one the pointer shows stays unless another is closer by more than the hysteresis.
            if (best != 0 && current != 0 && !lost && best != current && bestDistance + hysteresis >= heldDistance) continue;
            if (best == current) continue;
            if (best == 0) s.Pointer.Remove(peer);
            else s.Pointer[peer] = best;
            Enemies.SetGuidanceTarget(handle, member, best, now);
        }
        if (due) s.PointerNext = now + interval;
    }
}
