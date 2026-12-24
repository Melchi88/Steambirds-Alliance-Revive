using Lidgren.Network;

// The targets of the tutorial missions played in the open world (Quests\TutorialCampaign.cs): the unit of the mission's kill goal
// (tut_02: the Com Platform; tut_04: the Depot Guardian), in the zone of the mission's tier, with the formation the host has for
// that unit (ai\formations). The quest pointer of the mission then finds it like any goal unit.
//
// What is from the game: the units, the mission's tier and "triangulated location" (the sergeant's talks). What is rebuilt: where the
// target stands and how it comes back. It is created when a pilot on the mission flies in the world and there is none, a little way
// off; destroyed, it comes back after a while for the pilots who still have the mission.
public static partial class WorldServer
{
    private const float CampaignMinDistance = 90f;
    private const float CampaignMaxDistance = 220f;
    private const double CampaignRespawnSeconds = 20.0;

    private sealed class CampaignTarget
    {
        public int LeaderId;
        public string Group = "";
        public double ReadyAt;
    }

    private static void UpdateCampaign(Session s, List<(NetConnection Connection, float X, float Y)> players, double now,
        Action<string, string> log)
    {
        NetConnection? handle = Connected(s).FirstOrDefault();
        if (handle == null || s.Map == null) return;

        foreach (CampaignTarget target in s.CampaignTargets.Values)
        {
            if (target.LeaderId == 0 || Enemies.IsAlive(handle, target.LeaderId)) continue;
            // Dead: what came with it goes too.
            Enemies.RemoveGroup(handle, target.Group, true, now);
            target.LeaderId = 0;
            target.ReadyAt = now + CampaignRespawnSeconds;
        }

        foreach ((NetConnection connection, float px, float py) in players)
        {
            TutorialCampaign.Step? step;
            using (Accounts.UseFor(connection)) step = TutorialCampaign.Taken();
            if (step == null || !step.InWorld) continue;
            if (!s.CampaignTargets.TryGetValue(step.QuestId, out CampaignTarget? target))
                s.CampaignTargets[step.QuestId] = target = new CampaignTarget();
            if (target.LeaderId != 0 || now < target.ReadyAt) continue;
            SpawnCampaignTarget(s, handle, connection, step, target, px, py, now, log);
        }
    }

    private static void SpawnCampaignTarget(Session s, NetConnection handle, NetConnection pilot, TutorialCampaign.Step step,
        CampaignTarget target, float px, float py, double now, Action<string, string> log)
    {
        QuestDef? def = QuestCatalog.Get(step.QuestId);
        string name = def != null && def.Goals.Count > 0 && def.Goals[0].Units.Count > 0 ? def.Goals[0].Units[0] : "";
        Enemies.UnitSummary? unit = name.Length == 0 ? null : Enemies.FindUnit(name);
        // No spot or no unit: not every tick.
        target.ReadyAt = now + 5.0;
        if (def == null || unit == null)
        {
            log("WORLD", "[world] the target of " + step.QuestId + " is not in the game's catalog");
            return;
        }
        if (!FindCampaignSpot(s, px, py, def.Tier, out float x, out float y, out WorldData.Region? region)) return;

        string key = EnsureBossType(unit.Name, WorldSettingsFile.Current.Enemies, true, region!.Name);
        string group = "campaign:" + step.QuestId + ":" + (int)now;
        float rotation = (float)(random.NextDouble() * 360.0 - 180.0);
        int id = Enemies.CreateFromScript(s.Server, handle, Role, key, x, y, rotation, group, null, null, now, log);
        if (id == 0) return;
        var pieces = new List<int>();
        Enemies.CopyFormationMemberIds(handle, id, pieces);
        int escorts = pieces.Count;
        target.LeaderId = id;
        target.Group = group;
        // Known at any distance (the arrow on the radar), like an event boss.
        Enemies.SetAlwaysKnown(handle, id, true);
        s.GuidanceNext.Clear();
        WorldObjects.SendChat(s.Server, pilot, "Mission target located in " + region.ZoneName + ". " +
            Direction(x, y, new List<(NetConnection, float, float)> { (pilot, px, py) }));
        log("WORLD", "[world] target of " + step.QuestId + " (" + unit.Name + ") in " + region.ZoneName + " at " + x.ToString("0") +
            ", " + y.ToString("0") + (escorts > 0 ? " with " + escorts + " escort(s)" : ""));
    }

    // Free land 90 to 220 units from the pilot, out of the safe zone and the boss arenas, in a zone of the mission's tier when
    // there is one in reach (else any zone).
    private static bool FindCampaignSpot(Session s, float px, float py, int tier, out float x, out float y, out WorldData.Region? region)
    {
        WorldMap map = s.Map!;
        WorldSettings settings = WorldSettingsFile.Current;
        float safe = settings.Spawn.SafeZoneRadius + 30f;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            double angle = random.NextDouble() * Math.PI * 2.0;
            float distance = CampaignMinDistance + (float)random.NextDouble() * (CampaignMaxDistance - CampaignMinDistance);
            float tx = px + (float)Math.Sin(angle) * distance;
            float ty = py + (float)Math.Cos(angle) * distance;
            if (MathF.Sqrt(tx * tx + ty * ty) > s.Radius - settings.EdgeMargin - 20f) continue;
            if ((tx - settings.Spawn.X) * (tx - settings.Spawn.X) + (ty - settings.Spawn.Y) * (ty - settings.Spawn.Y) < safe * safe) continue;
            if (!map.IsOpenLand(tx, ty, 10f)) continue;
            WorldData.Region? found = map.RegionOfPoint(tx, ty);
            if (found == null || found.Tier <= 0 || (attempt < 300 && found.Tier != tier)) continue;
            if (s.Sites.Any(site => site.Arena.Length > 0 && (site.X - tx) * (site.X - tx) + (site.Y - ty) * (site.Y - ty) < 45f * 45f)) continue;
            if (WorldArenas.At(map, tx, ty, settings.BossArenaSafeZone) != null) continue;
            if (NearQuietGround(s, tx, ty, settings.BossArenaSafeZone)) continue;
            x = tx;
            y = ty;
            region = found;
            return true;
        }
        x = 0f;
        y = 0f;
        region = null;
        return false;
    }
}
