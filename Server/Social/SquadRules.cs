// The numbers of the squads: the host's keys of social.json, or the game's own "squad" config where a key says -1 (Squads*.cs use them).
public static class SquadRules
{
    private static ConfigNode Config => ConfigBinary.Get("squad");
    private static SocialSettings Host => SocialSettingsFile.Current;

    public static bool Enabled => Host.SquadMode != "off";

    // true = the game's grouping (distance, flocks, one squad for a dungeon run); false = one squad for everybody of a room.
    public static bool GroupByGame => Host.SquadGrouping == "original";

    // Units between two pilots that fly together (the game's aroundDistanceThreshold, 30).
    public static float AroundDistance => Host.SquadAroundDistance > 0f ? Host.SquadAroundDistance : Math.Max(1f, Config["aroundDistanceThreshold"].AsFloat(30f));

    public static bool FlocksStayTogether => Host.SquadFlocksStayTogether;

    // Seconds between two looks at the squads (squadCheckTimeout, 5).
    public static float CheckSeconds => Host.SquadCheckSeconds > 0f ? Host.SquadCheckSeconds : Math.Max(1f, Config["squadCheckTimeout"].AsFloat(5f));

    public static bool LeaderByXp => Host.SquadLeaderByXp;

    // Seconds before a leader is picked again after the squad changed (pickLeaderWhenGroupChangesTimeout, 60).
    public static float LeaderPickSeconds => Host.SquadLeaderPickSeconds >= 0f ? Host.SquadLeaderPickSeconds : Math.Max(0f, Config["pickLeaderWhenGroupChangesTimeout"].AsFloat(60f));

    // ------------------------------------------------------------------ power levels

    public static bool PowerOn => Host.SquadMode == "full";
    public static bool PowerDamage => Host.SquadPowerDamage;
    public static bool PowerArmor => Host.SquadPowerArmor;
    public static bool CapByTier => Host.SquadPowerCapByTier;
    public static bool NerfByTier => Host.SquadPowerNerfByTier;
    public static bool PowerSolo => Host.SquadPowerSolo;

    // The plugin of a player's game turns the nerf on when this is true (GET /revive/info, "squadNerf"): the game's client has it off.
    public static bool NerfWanted => PowerOn && NerfByTier && PowerDamage;

    // Tiers added to the tier of the place for the cap of the lift (powerCurveBuffTierBump, 2) and for the nerf (powerCurveNerfTierBump, 0).
    public static int BuffBump => Host.SquadPowerBuffTierBump >= 0 ? Host.SquadPowerBuffTierBump : Config["powerCurveBuffTierBump"].AsInt(2);
    public static int NerfBump => Host.SquadPowerNerfTierBump >= 0 ? Host.SquadPowerNerfTierBump : Config["powerCurveNerfTierBump"].AsInt(0);

    // Units within which the strongest pilot counts (powerCurveMaxDistanceToTop, 1000: the client checks the same number).
    public static float MaxDistance => Host.SquadPowerMaxDistance > 0f ? Host.SquadPowerMaxDistance : Math.Max(10f, Config["powerCurveMaxDistanceToTop"].AsFloat(1000f));
}
