using System.Globalization;
using Lidgren.Network;

// Progression: what the destruction of a plane costs and the pilot wipe.
public static partial class PilotProgression
{
    // ------------------------------------------------------------------ death

    // The player's plane was really destroyed (KillReason Destroyed..DestroyedFromDamage or NoDamage).
    // Always sends ClientDeathSummaryInformation: without it the client stays on the crash site forever.
    // A plane change in the hangar (KillReason.ChangePlane) never gets here.
    public static void PlaneDestroyed(NetServer server, NetConnection connection, string role, string? characterId, string? planeClass)
    {
        using Accounts.Scope accountScope = Accounts.UseFor(connection);
        lock (Game.Lock)
        {
            if (sessions.TryGetValue(connection.RemoteUniqueIdentifier, out Session? session)) session.PlaneAlive = false;

            ProgressionSettings settings = ProgressionSettingsFile.Current;
            DeathResult result = Accounts.Change(d => ApplyDeath(d, characterId, settings));

            string className = ProgressionData.ClassDisplayName(result.PlaneClass ?? planeClass ?? "walker", result.PlaneVariant ?? "default",
                Game.GetLanguage(connection));
            ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteClientDeathSummaryInformation(m, result.PlaneXp,
                result.PlaneLevel, className, result.PilotLevelBefore, result.PilotLevelAfter, result.PilotXpDelta, result.PilotXpTotal, false));
            ProgressionMessages.Send(server, connection, m => ProgressionMessages.WriteClientUpdatePlayer(m, "", 0, 0,
                result.PilotBaselineXp, result.PilotLevelAfter, result.Unlocks, false));

            // Buffs the plane had started end with it: the next plane must not inherit them.
            PilotExtras.PlaneBuffsEnded(server, connection, role, characterId);

            // Iron (the game's pilotXpCurrencyId) for the pilot XP the fall pays, like the retirement does.
            PlaneRetirement.PayCurrencyForPilotXp(server, connection, result.Currency, result.CurrencyXp);

            if (result.PlaneKept != null)
            {
                // Permadeath off: the client already took the plane out of its list (OnPlayerPlaneDied); it comes back.
                Accounts.SavedPlane kept = result.PlaneKept;
                byte[] account = Accounts.AccountId;
                ProgressionMessages.Send(server, connection, m => PlayerData.WriteClientAddPlane(m, account, kept.CharacterId, kept.Class,
                    kept.Variant, kept.Level, kept.Xp));
            }

            if (result.Missing)
            {
                log("DEATH", "[" + role + "] plane " + (characterId ?? "?") + " destroyed, but it was not in the account: death screen without XP");
            }
            else
            {
                log("DEATH", "[" + role + "] " + result.PlaneClass + " level " + result.PlaneLevel + " (" + result.PlaneXp + " XP) destroyed: +" +
                    result.PilotXpDelta + " pilot XP" + (result.PilotXpBonus > 0 ? " (" + result.PilotXpBonus + " of fall bonus)" : "") +
                    (result.Currency > 0 ? ", +" + result.Currency + " " + ProgressionData.PilotXpCurrencyId : "") +
                    ", rank " + result.PilotLevelBefore + " -> " + result.PilotLevelAfter +
                    " (" + result.PilotXpTotal + " XP)" + (result.PlaneKept != null ? "; the plane stays in the hangar (permadeath off)" :
                    "; the plane left the account"));
            }

            if (result.PilotLevelAfter > result.PilotLevelBefore)
                PilotExtras.DeliverCareerRewards(server, connection, role);
        }
    }

    private sealed class DeathResult
    {
        public bool Missing;
        public string? PlaneClass;
        public string? PlaneVariant;
        public int PlaneXp;
        public int PlaneLevel = 1;
        public int PilotLevelBefore;
        public int PilotLevelAfter;
        // The death screen line "+X pilot XP": the real-time share the plane had already given (it stays with the
        // pilot) plus the bonus of deathPilotXpBonus.
        public int PilotXpDelta;
        public int PilotXpBonus;
        // Currency for the pilot XP of the fall (pilotXpPer1Currency) and the XP it is counted on.
        public int Currency;
        public int CurrencyXp;
        public int PilotXpTotal;
        public int PilotBaselineXp;
        public List<string> Unlocks = new List<string>();
        public Accounts.SavedPlane? PlaneKept;
    }

    private static DeathResult ApplyDeath(Accounts.AccountData d, string? characterId, ProgressionSettings settings)
    {
        PilotSave pilot = d.Pilot;
        var result = new DeathResult { PilotLevelBefore = pilot.Level };
        Accounts.SavedPlane? plane = string.IsNullOrEmpty(characterId) ? null : d.Planes.FirstOrDefault(a => a.CharacterId == characterId);
        if (plane == null)
        {
            result.Missing = true;
            result.PilotLevelAfter = pilot.Level;
            result.PilotBaselineXp = pilot.BaselineXp;
            result.PilotXpTotal = ComputedPilotXp(d);
            result.Unlocks = new List<string>(pilot.Unlocks);
            return result;
        }

        // GameServer.PilotXpFromPlaneXp: the pilot rank before the death picks the conversion table.
        float proportion = ProgressionData.RealTimePlaneXpProportion;
        float multiplier = Math.Max(0f, settings.PilotXpMultiplier);
        int planeScore = ProgressionData.PilotXpFromPlaneXp(pilot.Level, plane.Xp);

        // Bonus: part of what does not show in real time (1 - proportion). With permadeath off the plane can fall many
        // times, so BankedPilotXp keeps the value already paid as bonus.
        int unpaid = Math.Max(0, planeScore - plane.BankedPilotXp);
        float bonus = (1f - proportion) * unpaid * multiplier * Math.Clamp(settings.DeathPilotXpBonus, 0f, 10f);

        float kept;
        if (settings.Permadeath)
        {
            // The client stops counting this plane (OnPlayerPlaneDied removes it): its real-time share goes into the baseline.
            kept = proportion * planeScore;
            d.Planes.Remove(plane);
        }
        else
        {
            // The plane comes back to the hangar and keeps counting in real time.
            kept = 0f;
            plane.BankedPilotXp = planeScore;
        }
        pilot.BaselineXp = (int)Math.Clamp((long)pilot.BaselineXp + ProgressionData.RoundToInt(kept + bonus), 0L, int.MaxValue);
        UpdatePilotRank(d);
        pilot.PlanesLost++;

        result.PlaneClass = plane.Class;
        result.PlaneVariant = plane.Variant;
        result.PlaneXp = plane.Xp;
        result.PlaneLevel = plane.Level;
        result.PilotXpDelta = Math.Max(0, ProgressionData.RoundToInt(kept + bonus));
        result.PilotXpBonus = Math.Max(0, ProgressionData.RoundToInt(bonus));
        // Same figure as the retire window: the share that is not counting in real time, without the host's XP multiplier.
        int currencyXp = (int)Math.Floor((1f - proportion) * unpaid);
        int currency = ProgressionData.PilotXpPer1Currency > 0 ? currencyXp / ProgressionData.PilotXpPer1Currency : 0;
        if (currency < ProgressionData.PilotXpCurrencyAwardThreshold) currency = 0;
        result.Currency = currency;
        result.CurrencyXp = currencyXp;
        result.PilotLevelAfter = pilot.Level;
        result.PilotBaselineXp = pilot.BaselineXp;
        result.PilotXpTotal = ComputedPilotXp(d);
        if (!settings.Permadeath) result.PlaneKept = plane.Copy();

        RefreshUnlocks(d);
        result.Unlocks = new List<string>(pilot.Unlocks);
        return result;
    }

    // ServerRecordLevelupUIShown: what the client already showed.
    public static void LevelupUiShown(string role, int lastXpLevelupShown, int lastLevelupShown)
    {
        Accounts.Change(d =>
        {
            d.Pilot.LastXpLevelupShown = lastXpLevelupShown;
            d.Pilot.LastLevelupShown = lastLevelupShown;
            return 0;
        });
        log("PROGRESSION", "[" + role + "] ServerRecordLevelupUIShown: lastXPLevelupShown=" + lastXpLevelupShown +
            ", lastLevelupShown=" + lastLevelupShown);
    }

    // Wipes the pilot (rank, XP and skills; portrait and unlocks stay). Admin command /reset_pilot.
    public static void WipePilot(NetServer server, NetConnection connection, string role)
    {
        lock (Game.Lock)
        {
            int startLevel = Math.Clamp(ProgressionSettingsFile.Current.StartingPilotLevel, 1, ProgressionData.PilotLevels.TopLevel);
            Accounts.Change(d =>
            {
                PilotSave pilot = d.Pilot;
                pilot.Level = startLevel;
                pilot.BaselineXp = BaselineForRankStart(d, startLevel);
                pilot.LastXpLevelupShown = 0;
                pilot.LastLevelupShown = startLevel;
                pilot.SkillLoadouts = new List<Dictionary<string, int>> { new Dictionary<string, int>() };
                pilot.SkillLoadoutNames = new List<string> { "" };
                pilot.SkillLoadoutIndex = 0;
                pilot.CareerRewardsDelivered.Clear();
                foreach (Accounts.SavedPlane plane in d.Planes) plane.BankedPilotXp = 0;
                return 0;
            });
            ProgressionMessages.Send(server, connection, ProgressionMessages.WriteClientWipePilot);
            SendPilotUpdate(server, connection);
            PilotSkills.SendSkills(server, connection);
            log("PROGRESSION", "[" + role + "] pilot reset (rank " + startLevel + ", skills erased)");
        }
    }
}
