using Lidgren.Network;

// The AI condition buffedEnemiesNear (Shared\EnemyAi\AiWorld.cs, docs\enemy-ai.md "Who is near"): how many players near a unit carry a buff
// of the game. The buffs live in each player's account (PilotExtras.AddBuff), so an instance keeps a copy of who has what, read when an
// AI asks and at most once a second, and the count only walks the pilots that have any.
public static partial class Enemies
{
    private sealed partial class Instance
    {
        // The ids of the buffs of each pilot that has any (the peer of the connection to the ids), and when they were read.
        public readonly Dictionary<long, string[]> PilotBuffs = new Dictionary<long, string[]>();
        public double PilotBuffsAt = double.MinValue;
    }

    private static readonly string[] NoBuffs = Array.Empty<string>();

    private static void RefreshPilotBuffs(Instance inst, double now)
    {
        if (now - inst.PilotBuffsAt < 1.0) return;
        inst.PilotBuffsAt = now;
        inst.PilotBuffs.Clear();
        foreach (NetConnection member in inst.Members.ToList())
        {
            if (PlayerSessions.AccountOf(member) == null) continue;
            string[] ids;
            using (Accounts.UseFor(member))
            {
                ids = Accounts.Read(d => d.Pilot.Buffs.Count == 0 ? NoBuffs : d.Pilot.Buffs.Select(b => b.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            }
            if (ids.Length > 0) inst.PilotBuffs[member.RemoteUniqueIdentifier] = ids;
        }
    }

    // The live players within "radius" of the unit that carry the buff (empty = any buff), counted up to "stopAt".
    private static int CountBuffedPilots(Instance inst, Enemy enemy, string buff, float radius, int stopAt, double now)
    {
        if (radius <= 0f) return 0;
        RefreshPilotBuffs(inst, now);
        if (inst.PilotBuffs.Count == 0) return 0;

        float r2 = radius * radius;
        int found = 0;
        foreach (KeyValuePair<long, string[]> pair in inst.PilotBuffs)
        {
            if (!inst.Tracks.TryGetValue(pair.Key, out PlayerTrack? track) || !track.Has || !track.Alive) continue;
            float dx = track.X - enemy.X, dy = track.Y - enemy.Y;
            if (dx * dx + dy * dy > r2) continue;
            if (buff.Length > 0 && !HasBuff(pair.Value, buff)) continue;
            if (++found >= stopAt) return found;
        }
        return found;
    }

    private static bool HasBuff(string[] ids, string buff)
    {
        foreach (string id in ids)
            if (string.Equals(id, buff, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
