namespace SteambirdsShared;

// What the game's own unit files ("Units/<folder>/<file>" of the configBinary) say about a unit and the server, the simulator and the
// launcher's editors have to honor: spawn protection, regeneration, who may target it, when it keeps running, how it arrives, whether it
// counts. One definition for the three programs: the server reads the configBinary with its reader, the launcher with its own, and both
// fill this table (UnitGameCatalog) through the same IUnitFields, so they can never disagree on a key or a default.
// docs\enemies.md ("Unit data of the game") says what each field does.

// The fields of one unit file as a reader gives them. The server and the launcher each wrap their ConfigNode in this.
public interface IUnitFields
{
    bool Has(string key);
    string Text(string key, string fallback);
    float Number(string key, float fallback);
    bool Flag(string key, bool fallback);
    List<string> List(string key);
}

public sealed class UnitGameData
{
    public string Name = "";
    public int Tier;
    // Multiplier of the unit's tier on its health (tierConfig.healthTiers): health regeneration is given per unit of base health.
    public float HealthMultiplier = 1f;

    // Seconds the unit cannot be damaged after it appears (0 = none). The game gives it the Shielded effect: see SpawnProtection.
    public float SpawnInvulnerabilitySeconds;
    // false: the enemy AI's sensors skip it, so turrets, mines and allies never pick it as a target (ProximitySensor).
    public bool VisibleToAi = true;
    // Health per second per point of base health; the unit regenerates HealthRegenRate x HealthMultiplier points per second.
    public float HealthRegenRate;

    // "deactivateAfterDelay" (the default: frozen when no player is near), "never", "ai_delayed" or "despawn".
    public string Deactivation = "deactivateAfterDelay";
    public float DelayBeforeDeactivationSeconds = 1f;
    public float DelayDeactivationForSeconds = 1f;
    // Active from the moment it appears, wherever the players are.
    public bool ActivateOnSpawn;

    // The effect the client plays when the unit's art is made (SpawnEffect, TurretSpawn).
    public string SpawnEffect = "";
    // The launch pod: the unit is hidden and untouchable for SpawnDuration seconds while the pod lands.
    public bool UseSpawnDuration;
    public float SpawnDuration = 3f;
    public string SpawnPfxPrefab = "EnemyLaunchPod";
    public bool SpawnPfxRotateRandomly = true;

    // Counts as a kill and as one of its summoner's minions (false for chests, markers, hazards and props).
    public bool IsCountable = true;
    // The most countable minions this unit may have alive at once; HasMinionCap says the game states it (only the Combat Sim master).
    public int MinionCap = 20;
    public bool HasMinionCap;
    // Loot-worthy kills are tracked on this unit (only meowza2DEATH): the game has no reader for it, see docs\enemies.md.
    public bool TrackLootWorthyKills;
    // How close a pilot has to come for a quest "encounter" goal on this unit; null = the global minimum or the camera radius.
    public float? QuestEncounterDistance;
    public float CameraZoomRadius;

    // Shown by the AI editor only (other systems apply them): the leash and the effects the unit shrugs off.
    public bool HasMaxHomeDistance;
    public float MaxHomeDistance = 50f;
    public List<string> EffectImmunities = new List<string>();

    // Points of health the unit regenerates per second at the health the game gives it.
    public float RegenPerSecond => Math.Max(0f, HealthRegenRate) * Math.Max(0f, HealthMultiplier);

    // never or activateOnSpawn: it keeps running when no player is near.
    public bool StaysActive => ActivateOnSpawn || Deactivation.Equals("never", StringComparison.OrdinalIgnoreCase);

    // A copy to put a unit type's own values on (UnitRuleOverrides.Apply): the entry of the table is shared and never changed.
    public UnitGameData Copy()
    {
        var copy = (UnitGameData)MemberwiseClone();
        copy.EffectImmunities = new List<string>(EffectImmunities);
        return copy;
    }

    public static UnitGameData Read(string name, IUnitFields f, float healthMultiplier)
    {
        var d = new UnitGameData
        {
            Name = name,
            Tier = (int)f.Number("tier", 0f),
            HealthMultiplier = healthMultiplier,
            SpawnInvulnerabilitySeconds = Math.Max(0f, f.Number("spawnInvulnerabilitySeconds", 0f)),
            VisibleToAi = f.Flag("isVisibleToAI", true),
            HealthRegenRate = f.Number("healthRegenRate", 0f),
            Deactivation = f.Text("deactivationType", "deactivateAfterDelay"),
            DelayBeforeDeactivationSeconds = f.Number("delayBeforeDeactivation", 1f),
            DelayDeactivationForSeconds = f.Number("delayDeactivationForSeconds", 1f),
            ActivateOnSpawn = f.Flag("activateOnSpawn", false),
            SpawnEffect = f.Text("spawnEffect", ""),
            UseSpawnDuration = f.Flag("useSpawnDuration", false),
            SpawnDuration = f.Number("spawnDuration", 3f),
            SpawnPfxPrefab = f.Text("spawnPFXPrefab", "EnemyLaunchPod"),
            SpawnPfxRotateRandomly = f.Flag("spawnPFXRotateRandomly", true),
            IsCountable = f.Flag("isCountable", true),
            HasMinionCap = f.Has("minionCap"),
            TrackLootWorthyKills = f.Flag("trackLootWorthyKills", false),
            CameraZoomRadius = f.Number("cameraZoomRadius", 0f),
            HasMaxHomeDistance = f.Has("maxHomeDistance")
        };
        if (d.HasMinionCap) d.MinionCap = (int)f.Number("minionCap", 20f);
        if (f.Has("questEncounterDistance")) d.QuestEncounterDistance = f.Number("questEncounterDistance", 0f);
        if (d.HasMaxHomeDistance) d.MaxHomeDistance = f.Number("maxHomeDistance", 50f);
        d.EffectImmunities = f.List("effectImmunities");
        return d;
    }
}

// The table of every unit of the game, by template name (the server and the launcher each fill it once per configBinary).
public static class UnitGameCatalog
{
    private static readonly object Gate = new object();
    private static Dictionary<string, UnitGameData> units = new Dictionary<string, UnitGameData>(StringComparer.OrdinalIgnoreCase);

    // The whole table was rebuilt from a configBinary (a copy of a different one replaces it).
    public static void Replace(Dictionary<string, UnitGameData> fresh)
    {
        lock (Gate) units = new Dictionary<string, UnitGameData>(fresh, StringComparer.OrdinalIgnoreCase);
    }

    public static int Count
    {
        get { lock (Gate) return units.Count; }
    }

    // The data of the unit with this template name, or null when the game data is not loaded or the unit is not in it.
    public static UnitGameData? Find(string? templateName)
    {
        if (string.IsNullOrEmpty(templateName)) return null;
        lock (Gate) return units.TryGetValue(templateName, out UnitGameData? found) ? found : null;
    }

    // tierConfig.healthTiers in tier order: the multiplier of a tier (as UnitScript.ImportConfig takes it: the tier, 0 when negative).
    public static float HealthMultiplierOf(IList<float> healthTiers, int tier)
    {
        if (healthTiers.Count == 0) return 1f;
        return healthTiers[Math.Clamp(tier, 0, healthTiers.Count - 1)];
    }

    // The distance a quest encounter goal on this unit needs: the unit's own value, else the larger of its camera radius and the global
    // minimum (global.questEncounterDistanceMin, 22 in build 201219).
    public static float QuestEncounterDistanceOf(string? templateName, float globalMinimum, float fallback)
    {
        UnitGameData? data = Find(templateName);
        if (data == null) return fallback;
        return data.QuestEncounterDistance ?? Math.Max(data.CameraZoomRadius, globalMinimum);
    }
}

// Spawn protection: the game gives a unit that appears the Shielded effect for spawnInvulnerabilitySeconds (UnitScript.Init ->
// makeInvulnerable), and no damage gets through while it lasts. The values run from 0.1 s to 100,000,000 s. Up to 10 s they are the real
// protection of that unit (most units 1 or 2 s). Above that the number only says "for its whole life" (the phoenix egg 20 s, the orbitroid
// 51 s and, from a minute on, walls and gates, spawners, hazards and props that the original server's script released or killed, and the
// parts of bosses it opened by phase): that script is in no game file, and our maps, AI files and formations already say what is
// indestructible (the "invulnerable" flag, SetInvulnerable, a shield state). The maintainer's rule (22/12/2026): every game value above
// 10 s counts as 1 s, so those units are born with a short protection and nothing becomes unkillable. A unit type can still ask for any
// value on its own ("spawnInvulnerabilitySeconds").
public static class SpawnProtection
{
    // A game value above this many seconds is not the unit's real protection...
    public const float CapFromSeconds = 10f;

    // ...and counts as this many seconds.
    public const float CappedSeconds = 1f;

    public static bool IsCapped(float gameSeconds) => gameSeconds > CapFromSeconds;

    // The seconds that apply to a unit: the type's own value (any, 0 = none) or else the game's value, a capped one as CappedSeconds.
    public static float Seconds(UnitGameData? data, float? typeValue)
    {
        if (typeValue.HasValue) return Math.Max(0f, typeValue.Value);
        if (data == null || data.SpawnInvulnerabilitySeconds <= 0f) return 0f;
        return IsCapped(data.SpawnInvulnerabilitySeconds) ? CappedSeconds : data.SpawnInvulnerabilitySeconds;
    }
}
