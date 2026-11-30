using System.Globalization;

// Damage boost of the damage clouds and blasts (walker "Attack Area" = damageboostblast*, damageboost* clouds).
//
// In the original game the boost lives on the client: DamageCloudScript.applyAllyEffect calls
// UnitScript.receiveExternalDamageBoost(effect, bufftime) when the cloud touches an ally plane, the main gun damage
// is multiplied by "effect" for "bufftime" seconds (UnitScript.CalcVisibleDamageModifer) and the client tells the
// server with ServerReportDamageBoost (13949).
//
// On this server the client never applied it: the logs show no ServerReportDamageBoost and the hits after the
// blast keep the same damage (1.74 before and after). So the server keeps the boost itself:
//  - every damage cloud/blast created by Game becomes a zone (position, radius, life time);
//  - a player whose plane is inside a zone (same room) gets the boost for "bufftime" seconds, refreshed
//    while he stays inside, like OnTriggerStay2D refreshes it on the client;
//  - the player and everybody who sees the plane get ClientCloudEffect(damageboost) while it is inside (Due, Game.DamageBoost.cs). It carries the
//    boost factor: the plugin (CloudEffectFixes.cs, 1.23.0) applies it with UnitScript.receiveExternalDamageBoost, so the game
//    itself fires stronger shots, shows the higher number and the "damageBoostEffect" sparkle (a synced flag of the plane);
//  - that client then reports ServerReportDamageBoost: its hits already carry the boost and the server does not multiply them;
//  - a client without the plugin never reports, and the server multiplies its ServerReportBulletHit (Game.Shots.cs) as before.
public static class DamageBoost
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // How often a plane inside a zone gets the boost again (seconds). It never goes below what the shortest buff (aura, 0.2 s) needs:
    // the buff time sent covers the wait for the next one.
    private const double ResendInterval = 0.5;
    private const double ShortResendInterval = 0.25;

    // TimedFadeEffect.DamageBoostDecay of the client: after the buff time the strength falls to 1 at this rate per second.
    private const float ClientDecayPerSecond = 0.5f;

    // Extra distance accepted around a zone (plane collider radius and position lag).
    private const float ZoneMargin = 0.6f;

    private sealed class Zone
    {
        public string Room = "";
        public string CloudName = "";
        public float X;
        public float Y;
        public float Radius;
        public double Until;
        public float Factor;
        public float BuffTime;
        // Aura attached to its owner (assault "damageAura"): the zone moves with the owner's plane.
        public long FollowPeer;
    }

    private sealed class PlayerBoost
    {
        public float Factor = 1f;
        public double ServerUntil;
        public double ClientUntil;
        public int BoostedHits;
        public double NextSend;
        public bool SendOnce;      // the owner of a new cloud gets it even if he already left the circle
        public float BuffTime;
    }

    private static readonly object gate = new object();
    private static readonly List<Zone> zones = new List<Zone>();
    private static readonly Dictionary<long, PlayerBoost> players = new Dictionary<long, PlayerBoost>();

    // Effect and buff time of a cloud from the configBinary ("clouds"). Only damage clouds/blasts give a boost.
    public static bool TryGetCloud(string cloudName, out float factor, out float buffTime)
    {
        factor = 1f;
        buffTime = 0f;
        if (!ConfigBinary.Loaded || string.IsNullOrEmpty(cloudName)) return false;
        ConfigNode cloud = ConfigBinary.Get("clouds")[cloudName];
        if (cloud.IsMissing) return false;
        string prefab = cloud["cloudPrefab"].AsString("");
        if (prefab != "damageCloud" && prefab != "damageBlast" && prefab != "damageAura") return false;
        factor = cloud["effect"].AsFloat(1f);
        buffTime = cloud["bufftime"].AsFloat(0f);
        return factor > 1f && buffTime > 0f;
    }

    // Called when Game creates a cloud/blast. The owner is inside it right away. "room" = the map instance (Game.BoostRoom).
    public static void CloudCreated(long ownerPeer, string room, string role, string cloudName, float x, float y, float radius,
        float lifetime, double now, Action<string, string> log, bool followOwner = false)
    {
        if (!TryGetCloud(cloudName, out float factor, out float buffTime)) return;

        lock (gate)
        {
            zones.Add(new Zone
            {
                Room = room,
                CloudName = cloudName,
                X = x,
                Y = y,
                Radius = Math.Max(0.5f, radius),
                Until = now + Math.Max(0.1f, lifetime),
                Factor = factor,
                BuffTime = buffTime,
                FollowPeer = followOwner ? ownerPeer : 0
            });
            Grant(ownerPeer, factor, buffTime, now);
            PlayerBoost b = Get(ownerPeer);
            b.SendOnce = true;
            b.NextSend = 0;
        }

        log("SKILL", role + " damage bonus of '" + cloudName + "': x" + factor.ToString("0.##", Inv) + " for " +
            buffTime.ToString("0.#", Inv) + "s on allies within the radius " + radius.ToString("0.#", Inv) +
            " (sent to the clients; the server multiplies the hits of the ones without the plugin)");
    }

    // ServerReportDamageBoost from the client: it applied the boost itself, so its damage numbers are boosted.
    public static void ClientReported(long peer, float factor, float clock, double now)
    {
        lock (gate)
        {
            PlayerBoost b = Get(peer);
            // The strength fades after the countdown: until it is back to 1 the client still boosts.
            double fade = Math.Max(0f, factor - 1f) / ClientDecayPerSecond;
            b.ClientUntil = Math.Max(b.ClientUntil, now + Math.Max(0f, clock) + fade);
        }
    }

    // False when there is nothing to check: no zone and no boost waiting to be sent.
    public static bool Active
    {
        get { lock (gate) return zones.Count > 0 || players.Values.Any(b => b.SendOnce); }
    }

    // Called several times per second for each plane of a room (Game.TickDamageBoosts). True when the boost has to be sent to the
    // clients now: the plane is inside a zone (or just created one) and the last send is old enough.
    public static bool Due(long peer, string room, float x, float y, double now, out float factor, out float buffTime)
    {
        factor = 1f;
        buffTime = 0f;
        lock (gate)
        {
            zones.RemoveAll(z => z.Until < now);
            bool inside = TouchZones(peer, room, x, y, now);
            if (!players.TryGetValue(peer, out PlayerBoost? b) || (!inside && !b.SendOnce) || b.ServerUntil <= now || now < b.NextSend)
                return false;

            double interval = b.BuffTime < 1f ? ShortResendInterval : ResendInterval;
            b.NextSend = now + interval;
            b.SendOnce = false;
            factor = b.Factor;
            buffTime = Math.Max((float)(b.ServerUntil - now), (float)interval + 0.1f);
            return true;
        }
    }

    // Grants the boost of every zone this point is in. True if it is in one. Called with the gate held.
    private static bool TouchZones(long peer, string room, float x, float y, double now)
    {
        bool inside = false;
        foreach (Zone z in zones)
        {
            if (z.Room != room) continue;
            if (z.FollowPeer != 0 && Game.GetPlane(z.FollowPeer, out float ax, out float ay, out _, out _))
            {
                z.X = ax;
                z.Y = ay;
            }
            float dx = x - z.X;
            float dy = y - z.Y;
            float r = z.Radius + ZoneMargin;
            if (dx * dx + dy * dy > r * r) continue;
            Grant(peer, z.Factor, z.BuffTime, now);
            inside = true;
        }
        return inside;
    }

    // Damage multiplier for one bullet hit of this player right now.
    public static float Multiplier(long peer, string room, bool hasPosition, float x, float y, double now)
    {
        lock (gate)
        {
            zones.RemoveAll(z => z.Until < now);
            if (hasPosition) TouchZones(peer, room, x, y, now);

            if (!players.TryGetValue(peer, out PlayerBoost? b)) return 1f;
            if (b.ClientUntil > now) return 1f;      // client already multiplied
            if (b.ServerUntil <= now) return 1f;
            b.BoostedHits++;
            return b.Factor;
        }
    }

    // Number of hits boosted by the server so far (for the log summary).
    public static int BoostedHits(long peer)
    {
        lock (gate)
        {
            return players.TryGetValue(peer, out PlayerBoost? b) ? b.BoostedHits : 0;
        }
    }

    public static void Forget(long peer)
    {
        lock (gate)
        {
            players.Remove(peer);
        }
    }

    private static void Grant(long peer, float factor, float buffTime, double now)
    {
        PlayerBoost b = Get(peer);
        double until = now + buffTime;
        // TimedFadeEffect.Set: a stronger boost replaces a weaker one; the same strength just refreshes the time.
        if (b.ServerUntil <= now || factor >= b.Factor)
        {
            b.Factor = factor;
            b.BuffTime = buffTime;
            b.ServerUntil = Math.Max(b.ServerUntil <= now ? 0 : b.ServerUntil, until);
        }
    }

    private static PlayerBoost Get(long peer)
    {
        if (!players.TryGetValue(peer, out PlayerBoost? b))
        {
            b = new PlayerBoost();
            players[peer] = b;
        }
        return b;
    }
}
