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

    // What the damage of a pilot above the power of the place is multiplied by (the game's damagePowerCurveDiffToNerf graph), as
    // GameClient.RecalcPowerCurveMods does when its shouldNerfByTier is on. 1 = not lowered.
    public static float NerfFactor(float self, float quest)
    {
        if (self <= quest) return 1f;
        float[] xs = Config["damagePowerCurveDiffToNerfLinearGraphX"].Items.Select(n => n.AsFloat(0f)).ToArray();
        float[] ys = Config["damagePowerCurveDiffToNerfLinearGraphY"].Items.Select(n => n.AsFloat(1f)).ToArray();
        if (xs.Length == 0 || xs.Length != ys.Length) return 1f;
        float x = self - quest;
        if (x <= xs[0]) return ys[0];
        for (int i = 1; i < xs.Length; i++)
        {
            if (x <= xs[i]) return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / Math.Max(0.001f, xs[i] - xs[i - 1]);
        }
        return ys[^1];
    }

    // Tiers added to the tier of the place for the cap of the lift (powerCurveBuffTierBump, 2) and for the nerf (powerCurveNerfTierBump, 0).
    public static int BuffBump => Host.SquadPowerBuffTierBump >= 0 ? Host.SquadPowerBuffTierBump : Config["powerCurveBuffTierBump"].AsInt(2);
    public static int NerfBump => Host.SquadPowerNerfTierBump >= 0 ? Host.SquadPowerNerfTierBump : Config["powerCurveNerfTierBump"].AsInt(0);

    // Units within which the strongest pilot counts (powerCurveMaxDistanceToTop, 1000: the client checks the same number).
    public static float MaxDistance => Host.SquadPowerMaxDistance > 0f ? Host.SquadPowerMaxDistance : Math.Max(10f, Config["powerCurveMaxDistanceToTop"].AsFloat(1000f));
}
