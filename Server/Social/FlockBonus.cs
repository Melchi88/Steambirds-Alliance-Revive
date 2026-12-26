using System.Globalization;
using Lidgren.Network;

// Two rules of the game's "guilds" config that the client only declares (its GuildsConfig / GuildsHelpers hold the numbers, the original
// server applied them):
//
// 1. nearbyMatePlaneXpBonus (10) and nearbyMateRadius (20): the plane XP of a kill is 10% bigger for each mate of one of the player's flocks
//    within 20 units. The game only declares the two numbers, so how they are applied is a reconstruction: the bonus counts for each mate
//    (as the maintainer decided on 22/12/2026) up to a cap (50%). social.json: "nearbyMateXpBonus" (percent per mate, -1 = the game's,
//    0 = off), "nearbyMateRadius" (units, -1 = the game's) and "nearbyMateXpCap" (percent, -1 = no cap).
//    The same two numbers can also mean a share of the mates' kills: "mateKillXpShare" (percent, 0 = off) is what each mate within
//    "mateKillXpRadius" units gets of the plane XP a pilot was given for a kill (ShareKillXp).
//
// 2. zombie flocks (GuildsHelpers.CalcIsZombie): a flock is a zombie when its health (FlockRules.Health) is at most the game's
//    zombieHealthThreshold (0.3, that is three active pilots at most) and it is older than zombieMinAge (86400 s). The server tells the
//    members with ClientNotifyZombieFlock (12004); the client's "notify_zombie_flock" event of Rebel City, which is in the game's own map
//    info, plays the Sergeant's "zombie-flock" talk ("your flock is getting dusty... join a more active one", at most once a day on the
//    client). It is sent when a pilot arrives in the Nexus with such a default flock. social.json "zombieFlockMode": "off" (the default),
//    "onePilot" (health 0.1: a flock with one active pilot at most) or "game" (the game's 0.3).
public static class FlockBonus
{
    public const ushort MsgClientNotifyZombieFlock = 12004;

    public const string ZombieOff = "off";
    public const string ZombieOnePilot = "onePilot";
    public const string ZombieGame = "game";

    private static ConfigNode Config => ConfigBinary.Get("guilds");
    private static SocialSettings Host => SocialSettingsFile.Current;

    public static int XpBonusPercent => Host.NearbyMateXpBonus >= 0 ? Host.NearbyMateXpBonus : Math.Max(0, Config["nearbyMatePlaneXpBonus"].AsInt(10));
    public static float MateRadius => Host.NearbyMateRadius > 0f ? Host.NearbyMateRadius : Math.Max(1f, Config["nearbyMateRadius"].AsFloat(20f));
    // The most the per-mate bonus can reach, in percent (-1 = no cap).
    public static int XpBonusCap => Host.NearbyMateXpCap;
    public static float KillShareRadius => Host.MateKillXpRadius > 0f ? Host.MateKillXpRadius : MateRadius;
    public static long ZombieMinAge => Math.Max(0, Config["zombieMinAge"].AsInt(86400));

    // "off", "onePilot" or "game": anything else (a typo in the file) counts as off.
    public static string NormalizeZombieMode(string? mode)
    {
        string text = (mode ?? "").Trim();
        if (text.Equals(ZombieGame, StringComparison.OrdinalIgnoreCase)) return ZombieGame;
        if (text.Equals(ZombieOnePilot, StringComparison.OrdinalIgnoreCase)) return ZombieOnePilot;
        return ZombieOff;
    }

    public static string ZombieMode => NormalizeZombieMode(Host.ZombieFlockMode);

    // The health a flock must be at or under to be a zombie: the game's number, or the health of a flock with one active pilot (the
    // game's factor for each of the first active pilots, a little more so the float sum 1 x 0.1 is never above it).
    public static float ZombieThreshold => ZombieMode == ZombieOnePilot
        ? Math.Max(0f, Config["healthFactorMinActive"].AsFloat(0.1f)) + 0.0001f
        : Config["zombieHealthThreshold"].AsFloat(0.3f);

    // ------------------------------------------------------------------ 1. nearby flock mates

    // The pilots of the same room who share an active flock with this one, whose plane is flying within `radius` units of this plane.
    // Empty with flocks off, with no plane flying or with no flock.
    private static List<NetConnection> MatesNear(NetConnection connection, float radius)
    {
        var found = new List<NetConnection>();
        if (!FlockRules.Enabled) return found;
        string? me = PlayerSessions.AccountOf(connection)?.IdText;
        if (me == null) return found;
        if (!Game.GetPlane(connection.RemoteUniqueIdentifier, out float x, out float y, out bool alive, out _) || !alive) return found;

        List<NetConnection> mates = PlayerRelay.RoomMates(connection);
        if (mates.Count == 0) return found;
        List<Flock> mine = FlockStore.MembershipsOf(me);
        if (mine.Count == 0) return found;
        foreach (NetConnection other in mates)
        {
            if (ReferenceEquals(other, connection)) continue;
            if (!Game.GetPlane(other.RemoteUniqueIdentifier, out float ox, out float oy, out bool otherAlive, out _) || !otherAlive) continue;
            float dx = ox - x, dy = oy - y;
            if (dx * dx + dy * dy > radius * radius) continue;
            string? them = PlayerSessions.AccountOf(other)?.IdText;
            if (them != null && mine.Any(f => f.ActiveMember(them) != null)) found.Add(other);
        }
        return found;
    }

    // Multiplier of the plane XP of a kill by this player: 1 + bonus / 100, where the bonus is the percent of each mate of one of their
    // flocks who is near, up to the cap (nearbyMateXpCap, -1 = none).
    public static float XpMultiplier(NetConnection connection)
    {
        int percent = XpBonusPercent;
        if (percent <= 0) return 1f;
        int mates = MatesNear(connection, MateRadius).Count;
        if (mates == 0) return 1f;
        long bonus = (long)percent * mates;
        int cap = XpBonusCap;
        if (cap >= 0) bonus = Math.Min(bonus, cap);
        return 1f + bonus / 100f;
    }

    // A pilot was given `awarded` plane XP for a kill: each mate of one of their flocks within mateKillXpRadius gets mateKillXpShare percent of
    // it too (0 = off). The share is plane XP of the mate's own plane; it never starts a share of its own.
    public static void ShareKillXp(NetServer server, NetConnection killer, string role, string template, int awarded, bool capPerKill)
    {
        int percent = Host.MateKillXpShare;
        if (percent <= 0 || awarded <= 0) return;
        int share = (int)Math.Round(awarded * (double)percent / 100.0);
        if (share <= 0) return;
        string killerName = PlayerSessions.NameOf(killer);
        foreach (NetConnection mate in MatesNear(killer, KillShareRadius))
        {
            using Accounts.Scope scope = Accounts.UseFor(mate);
            string? characterId = Game.GetPlaneCharacterId(mate);
            if (characterId == null) continue;
            PilotProgression.AwardPlaneXp(server, mate, role, characterId, share, capPerKill,
                "share of the kill of " + template + " by " + killerName + " (" + percent + "% of " + awarded + ")");
        }
    }

    // ------------------------------------------------------------------ 2. zombie flocks

    public static bool IsZombie(Flock flock, long now)
    {
        if (flock.Created <= 0 || now - flock.Created <= ZombieMinAge) return false;
        return FlockRules.Health(flock, now) <= ZombieThreshold;
    }

    // A pilot arrived in the Nexus: their default flock is told to the client as a zombie when it is one.
    public static void NotifyIfZombie(NetServer server, NetConnection connection, string roleName, Accounts.Account account, Action<string, string> log)
    {
        if (ZombieMode == ZombieOff || !FlockRules.Enabled || !roleName.Trim('[', ']').Equals("nexus", StringComparison.OrdinalIgnoreCase)) return;
        if (connection.Status != NetConnectionStatus.Connected) return;
        string saved = SocialStore.DefaultFlockOf(account);
        Flock? flock = saved.Length == 0 ? null : FlockStore.Get(saved);
        if (flock == null || flock.ActiveMember(account.IdText) == null) return;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (!IsZombie(flock, now)) return;

        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientNotifyZombieFlock);
        SocialWire.WriteIdText(m, flock.Id);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        log("FLOCK", account.Name + ": the flock '" + flock.Name + "' is inactive (health " + FlockRules.Health(flock, now).ToString("0.##", CultureInfo.InvariantCulture) +
            ", at most " + ZombieThreshold.ToString("0.##", CultureInfo.InvariantCulture) + " in mode " + ZombieMode + ", and older than a day): zombie-flock talk sent");
    }
}
