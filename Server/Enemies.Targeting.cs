using Lidgren.Network;
using SteambirdsAi;

// Which pilot a unit looks at when several fly in its room (AiBrainFile.TargetPriority, Shared\EnemyAi\AiTargeting.cs; docs\enemy-ai.md,
// "Which player it goes for"). With one pilot there is nothing to choose; with several, a unit goes for the nearest one unless its AI says
// otherwise and the host has not turned that off (dungeons.json and world.json "aiTargetPriority"). A state with lockTarget keeps its pilot.
public static partial class Enemies
{
    private sealed partial class Enemy
    {
        // The pilot a "random" pick holds on to, and until when.
        public long RandomPeer;
        public double RandomUntil;
    }

    // Seconds between two reads of a pilot's gear and of its health.
    private const double GearSeconds = 5.0;
    private const double HealthSeconds = 1.0;

    // True when the unit's AI chose a pilot and the unit now looks at it; false = the caller looks at the nearest.
    private static bool FocusByPriority(Instance inst, Enemy enemy, double now)
    {
        AiBrain? brain = enemy.Ai?.Brain;
        if (brain == null || brain.TargetPriority == AiTargetPriority.Nearest || !TargetPriorityOn(inst, now)) return false;

        float radius = brain.TargetRadius;
        if (brain.TargetPriority == AiTargetPriority.Random) return FocusRandom(inst, enemy, radius, now);

        PlayerTrack? best = null;
        double bestScore = double.NegativeInfinity;
        float bestDistance = float.MaxValue;
        foreach (PlayerTrack t in inst.Tracks.Values)
        {
            if (!t.Has || !t.Alive) continue;
            float distance = Distance(enemy.X, enemy.Y, t.X, t.Y);
            if (radius > 0f && distance > radius) continue;
            double score = brain.TargetPriority == AiTargetPriority.StrongestGear ? GearScoreOf(inst, t, now) : -HealthShareOf(t, now);
            if (score > bestScore || (score == bestScore && distance < bestDistance))
            {
                best = t;
                bestScore = score;
                bestDistance = distance;
            }
        }
        if (best == null) return false;
        Focus(inst, best);
        return true;
    }

    // One pilot at random among the live ones within the radius, kept for AiTargeting.RandomSeconds or until that plane falls or goes away.
    private static bool FocusRandom(Instance inst, Enemy enemy, float radius, double now)
    {
        if (enemy.RandomPeer != 0 && now < enemy.RandomUntil && inst.Tracks.TryGetValue(enemy.RandomPeer, out PlayerTrack? held) && held.Has && held.Alive &&
            (radius <= 0f || Distance(enemy.X, enemy.Y, held.X, held.Y) <= radius))
        {
            Focus(inst, held);
            return true;
        }

        var candidates = new List<PlayerTrack>(inst.Tracks.Count);
        foreach (PlayerTrack t in inst.Tracks.Values)
        {
            if (!t.Has || !t.Alive) continue;
            if (radius > 0f && Distance(enemy.X, enemy.Y, t.X, t.Y) > radius) continue;
            candidates.Add(t);
        }
        if (candidates.Count == 0)
        {
            enemy.RandomPeer = 0;
            return false;
        }
        PlayerTrack pick = candidates[Random.Shared.Next(candidates.Count)];
        enemy.RandomPeer = pick.Peer;
        enemy.RandomUntil = now + AiTargeting.RandomSeconds;
        Focus(inst, pick);
        return true;
    }

    // The gear of a pilot (GearPower), read again every few seconds: an item changes hands rarely and a read walks the inventory.
    private static int GearScoreOf(Instance inst, PlayerTrack track, double now)
    {
        if (now - track.GearAt < GearSeconds) return track.GearScore;
        track.GearAt = now;
        track.GearScore = 0;
        NetConnection? member = null;
        foreach (NetConnection m in inst.Members)
        {
            if (m.RemoteUniqueIdentifier != track.Peer) continue;
            member = m;
            break;
        }
        if (member == null || PlayerSessions.AccountOf(member) == null) return 0;
        if (!Game.GetPlayerStatus(track.Peer, out Game.PlayerStatus status) || string.IsNullOrEmpty(status.CharacterId)) return 0;

        string characterId = status.CharacterId;
        using (Accounts.UseFor(member))
        {
            track.GearScore = InventoryStore.Read(d => d.Planes.TryGetValue(characterId, out StoredInventory? plane) ? GearPower.Of(plane) : 0);
        }
        return track.GearScore;
    }

    // The share of health a pilot has left (0 to 1); a pilot whose health the server has not heard of counts as full.
    private static double HealthShareOf(PlayerTrack track, double now)
    {
        if (now - track.HealthAt < HealthSeconds) return track.HealthShare;
        track.HealthAt = now;
        track.HealthShare = Game.GetPlayerStatus(track.Peer, out Game.PlayerStatus status) && status.HasHealth ? Math.Clamp(status.Health, 0f, 1f) : 1.0;
        return track.HealthShare;
    }
}
