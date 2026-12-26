using System.Globalization;
using Lidgren.Network;

// Progression: XP for kills and the plane XP and level changes.
public static partial class PilotProgression
{
    // ------------------------------------------------------------------ kills

    // An enemy of the server was destroyed by this player (Enemies.TakeDamage).
    // templateName/tier/maxHitPoints come from the server's unit catalog (units_config.txt).
    // damageShare: part (0..1) of the enemy's damage that this player dealt. Returns false when the loot of this enemy must be
    // withheld from this player (the after-fight text is shown and the share is under the unit's damage threshold).
    public static bool EnemyKilled(NetServer server, NetConnection connection, string role, string templateName, short templateHash,
        int tier, float maxHitPoints, bool boss, int shortId, float x, float y, float damageShare, double now)
    {
        // The XP goes to the account of the player of this connection (also when the update loop calls this).
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        lock (Game.Lock)
        {
            if (role.Equals(CombatSimServer.Role, StringComparison.OrdinalIgnoreCase))
            {
                CombatSimServer.OnKillXp(server, connection, templateName, tier, maxHitPoints);
                return false;
            }

            ProgressionSettings settings = ProgressionSettingsFile.Current;

            if (settings.KillSkillTrigger)
                ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteTriggerPlayerSkill(m, TriggerOnKill, 0f));

            Accounts.Change(d =>
            {
                d.Pilot.Kills++;
                if (boss) d.Pilot.BossKills++;
                return 0;
            });

            string? characterId = Game.GetPlaneCharacterId(connection);
            float xpMod = DungeonModifiers.XpMultiplier();
            // A running scheduled event (double XP in the zone or the dungeon of the day).
            float eventMod = ScheduledEvents.XpMultiplier(role, connection, x, y);
            xpMod *= eventMod;
            xpMod *= FlockBonus.XpMultiplier(connection);      // a mate of one of the pilot's flocks is near (Social\FlockBonus.cs)
            float rawXp = ProgressionData.EnemyXp(templateName, tier, maxHitPoints) * Math.Max(0f, settings.PlaneXpMultiplier) * xpMod;
            int xp = ProgressionData.RoundToInt(rawXp);

            int awarded = 0;
            if (characterId == null)
            {
                log("XP", "[" + role + "] " + templateName + " killed without a live plane: no XP");
            }
            else if (xp > 0)
            {
                awarded = AwardPlaneXp(server, connection, role, characterId, xp, settings.CapXpPerKill, "kill of " + templateName +
                    " (tier " + tier + ")" + (Math.Abs(xpMod - 1f) > 0.001f ? ", dungeon modifier, event and flock bonus x" + xpMod.ToString("0.##", Inv) : ""), boosted: true);
                // The game's flock numbers read the other way (social.json mateKillXpShare, off by default): the mates near get a share of it.
                if (awarded > 0) FlockBonus.ShareKillXp(server, connection, role, templateName, awarded, settings.CapXpPerKill);
            }

            ProgressionData.UnitXpInfo? unit = ProgressionData.GetUnit(templateName);
            bool showDetails = unit != null ? unit.ShowPostFightDetails : boss;
            bool lootAllowed = true;
            if (settings.PostFightDetails && showDetails)
            {
                float threshold = unit != null && unit.DamageThreshold >= 0f ? unit.DamageThreshold : ProgressionData.DefaultDamageThreshold;
                float share = Math.Clamp(damageShare, 0f, 1f);
                ProgressionMessages.Send(server, connection,
                    m => ProgressionMessages.WriteClientPostFightDetails(m, templateHash, shortId, x, y, share, threshold, awarded));
                lootAllowed = share >= threshold;
                log("XP", "[" + role + "] after-fight of " + templateName + ": " + (share * 100f).ToString("0.##", Inv) + "% of the damage (minimum " +
                    (threshold * 100f).ToString("0.##", Inv) + "%), " + awarded + " XP" + (lootAllowed ? "" : ", no loot"));
            }
            return lootAllowed;
        }
    }

    // Adds plane XP to a plane of the account and tells the client. Returns the XP actually added.
    // cap: GameServer.GetXpActuallyAwarded (half of the current level, or xpLimitForMaxLevel at max level).
    // boosted: the account's XP boost (PlaneXpBoost) applies, as it does to kills in GameServer.GetXpActuallyAwarded.
    public static int AwardPlaneXp(NetServer server, NetConnection connection, string role, string characterId, int amount, bool cap, string reason,
        bool boosted = false)
    {
        lock (Game.Lock)
        {
            PlaneXpResult? result = Accounts.Change(d => AddPlaneXp(d, characterId, boosted ? PlaneXpBoost.Boost(d.Pilot, amount) : amount, cap));
            if (result == null)
            {
                log("XP", "[" + role + "] " + reason + ": plane " + characterId + " is not in the account, XP lost");
                return 0;
            }

            SendPlayerUpdate(server, connection, result.Plane, result.PilotLevel, result.PilotBaselineXp, result.Unlocks, false);
            if (result.HighestLevelsChanged)
                ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteClientUpdateHighestLevels(m, result.HighestLevels));

            string text = "[" + role + "] " + reason + ": +" + result.Awarded + " XP" +
                (result.Awarded < amount ? " (of " + amount + ", per-kill limit)" : "") +
                " -> " + result.Plane.Class + " level " + result.Plane.Level + " (" + result.Plane.Xp + " XP)";
            if (result.LevelBefore != result.Plane.Level) text += " LEVELED UP (was " + result.LevelBefore + ")";
            text += " | pilot rank " + result.PilotLevel + " (" + result.PilotXp + " XP)";
            if (result.PilotLevel > result.PilotLevelBefore) text += " RANKED UP (was " + result.PilotLevelBefore + ")";
            if (result.NewUnlocks.Count > 0) text += " | unlocked: " + string.Join(", ", result.NewUnlocks);
            log("XP", text);
            if (result.PilotLevel > result.PilotLevelBefore) PilotExtras.DeliverCareerRewards(server, connection, role);
            return result.Awarded;
        }
    }

    private sealed class PlaneXpResult
    {
        public Accounts.SavedPlane Plane = null!;
        public int Awarded;
        public int LevelBefore;
        public int PilotLevelBefore;
        public int PilotLevel;
        public int PilotBaselineXp;
        public int PilotXp;
        public List<string> Unlocks = new List<string>();
        public List<string> NewUnlocks = new List<string>();
        public bool HighestLevelsChanged;
        public Dictionary<string, int> HighestLevels = new Dictionary<string, int>();
    }

    private static PlaneXpResult? AddPlaneXp(Accounts.AccountData d, string characterId, int amount, bool cap)
    {
        Accounts.SavedPlane? plane = d.Planes.FirstOrDefault(a => a.CharacterId == characterId);
        if (plane == null) return null;

        ProgressionData.XpTable levels = ProgressionData.PlaneLevels;
        int awarded = Math.Max(0, amount);
        if (cap)
        {
            if (!levels.IsMaxLevel(plane.Level))
            {
                int half = levels.XpFromCurLevelStartToFinish(plane.Xp) / 2;
                if (awarded > half) awarded = Math.Max(1, half);
            }
            else if (ProgressionData.XpLimitForMaxLevel > 0 && awarded > ProgressionData.XpLimitForMaxLevel)
            {
                awarded = ProgressionData.XpLimitForMaxLevel;
            }
        }

        var result = new PlaneXpResult { LevelBefore = plane.Level, Awarded = awarded, PilotLevelBefore = d.Pilot.Level };
        int scoreBefore = ProgressionData.PilotXpFromPlaneXp(d.Pilot.Level, plane.Xp);
        plane.Xp = (int)Math.Min(int.MaxValue, (long)plane.Xp + awarded);
        plane.Level = Math.Max(plane.Level, PlaneLevelFromXp(plane.Xp));

        // The client adds realTimePlaneXPProportion x the new pilot value by itself. With pilotXpMultiplier != 1 the
        // difference goes into the baseline, so the pilot still gets "multiplier" times that.
        float multiplier = Math.Max(0f, ProgressionSettingsFile.Current.PilotXpMultiplier);
        if (multiplier != 1f)
        {
            int scoreAfter = ProgressionData.PilotXpFromPlaneXp(d.Pilot.Level, plane.Xp);
            float extra = (multiplier - 1f) * ProgressionData.RealTimePlaneXpProportion * (scoreAfter - scoreBefore);
            d.Pilot.BaselineXp = (int)Math.Clamp((long)d.Pilot.BaselineXp + ProgressionData.RoundToInt(extra), 0L, int.MaxValue);
        }
        UpdatePilotRank(d);

        List<string> unlocksBefore = new List<string>(d.Pilot.Unlocks);
        result.HighestLevelsChanged = RefreshHighestLevels(d);
        RefreshUnlocks(d);

        result.Plane = plane.Copy();
        result.PilotLevel = d.Pilot.Level;
        result.PilotBaselineXp = d.Pilot.BaselineXp;
        result.PilotXp = ComputedPilotXp(d);
        result.Unlocks = new List<string>(d.Pilot.Unlocks);
        result.NewUnlocks = d.Pilot.Unlocks.Where(u => !unlocksBefore.Contains(u)).ToList();
        result.HighestLevels = new Dictionary<string, int>(d.Pilot.HighestLevels);
        return result;
    }

    // Sets the XP of a plane so it is at the start of "level" (admin command /level).
    public static bool SetPlaneLevel(NetServer server, NetConnection connection, string role, string characterId, int level)
    {
        lock (Game.Lock)
        {
            int target = Math.Clamp(level, 1, ProgressionData.PlaneLevels.TopLevel);
            PlaneXpResult? result = Accounts.Change(d =>
            {
                Accounts.SavedPlane? plane = d.Planes.FirstOrDefault(a => a.CharacterId == characterId);
                if (plane == null) return null;
                var r = new PlaneXpResult { LevelBefore = plane.Level, PilotLevelBefore = d.Pilot.Level };
                plane.Xp = ProgressionData.PlaneLevels.XpFromLevel(target);
                plane.Level = target;
                UpdatePilotRank(d);
                List<string> unlocksBefore = new List<string>(d.Pilot.Unlocks);
                r.HighestLevelsChanged = RefreshHighestLevels(d);
                RefreshUnlocks(d);
                r.Plane = plane.Copy();
                r.PilotLevel = d.Pilot.Level;
                r.PilotBaselineXp = d.Pilot.BaselineXp;
                r.PilotXp = ComputedPilotXp(d);
                r.Unlocks = new List<string>(d.Pilot.Unlocks);
                r.NewUnlocks = d.Pilot.Unlocks.Where(u => !unlocksBefore.Contains(u)).ToList();
                r.HighestLevels = new Dictionary<string, int>(d.Pilot.HighestLevels);
                return r;
            });
            if (result == null) return false;

            SendPlayerUpdate(server, connection, result.Plane, result.PilotLevel, result.PilotBaselineXp, result.Unlocks, false);
            if (result.HighestLevelsChanged)
                ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteClientUpdateHighestLevels(m, result.HighestLevels));
            log("XP", "[" + role + "] /level: " + result.Plane.Class + " level " + result.LevelBefore + " -> " + result.Plane.Level +
                " (" + result.Plane.Xp + " XP) | pilot rank " + result.PilotLevel + " (" + result.PilotXp + " XP)" +
                (result.NewUnlocks.Count > 0 ? " | unlocked: " + string.Join(", ", result.NewUnlocks) : ""));
            if (result.PilotLevel > result.PilotLevelBefore) PilotExtras.DeliverCareerRewards(server, connection, role);
            return true;
        }
    }
}
