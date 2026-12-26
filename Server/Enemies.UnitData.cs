using System.Text.Json.Serialization;
using SteambirdsShared;

// What the game's own unit data (GameData\UnitData.cs, Shared\Units\UnitGameData.cs) asks of an enemy: spawn protection, regeneration,
// who may target it, whether it counts as a kill or a minion, and when it keeps running without a player near. Every unit is made in
// CreateEnemy (or turned into another one in Become), which calls ApplyUnitData, so the rules hold for every way a unit can appear:
// waves, dungeon rooms, the open world, formations, summons, scripts, wrecks and the player's own turrets. docs\enemies.md has the rules.
public static partial class Enemies
{
    public sealed partial class EnemyType
    {
        // Seconds of spawn protection a unit of this type gets instead of the game's own value (0 = none, any other number as asked,
        // with no cap). Absent = the game's value (SpawnProtection.Seconds). A map type or enemies.json entry may set it.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? SpawnInvulnerabilitySeconds { get; set; }

        // The most countable minions a unit of this type may have alive from its summons (0 = no limit). Absent = the game's value,
        // which only the Combat Sim master has (60); every other unit is not limited.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? MinionCap { get; set; }

        // What this type says instead of the game's own rules for its game unit (Shared\Units\UnitRuleOverrides.cs). Each one is absent =
        // the game's value, so a type written before they existed plays as it always did.
        // Health per second at the unit's tier-1 health, as the game's healthRegenRate (0 = no regeneration).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? HealthRegenRate { get; set; }
        // false: the enemy AI's sensors, the player's turrets and mines never pick the unit.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? VisibleToAi { get; set; }
        // true: the unit keeps running when no pilot is near; false: it freezes like any unit (Enemies.Freeze.cs).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? StaysActive { get; set; }
        // false: the unit is not a kill and not one of its summoner's minions (a chest, a marker, a prop).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? CountsAsKill { get; set; }
        // The names of the effects the unit shrugs off (Slow, Burn, Confuse...). An empty list = none. Replaces the game's list.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string[]? EffectImmunities { get; set; }
        // The bits of that list, worked out once (Enemies.ImmunityMaskOf).
        [JsonIgnore]
        public uint? OwnImmunityMask { get; set; }

        // The values above that are set (null when none is: the game's data is used as it is).
        public UnitRuleOverrides? RuleOverrides()
        {
            var rules = new UnitRuleOverrides
            {
                HealthRegenRate = HealthRegenRate,
                VisibleToAi = VisibleToAi,
                StaysActive = StaysActive,
                CountsAsKill = CountsAsKill,
                EffectImmunities = EffectImmunities
            };
            return rules.Any ? rules : null;
        }
    }

    private sealed partial class Enemy
    {
        // The game's data of the unit's template (null for a test unit of the server or when the game data is not loaded).
        public UnitGameData? Data;
        // Spawn protection: no damage until this time (separate from Invulnerable, a script's flag, and from ShieldUntil, an AI state's shield).
        public double SpawnShieldUntil;
        // The launch pod of a unit that arrives in one (useSpawnDuration): it cannot be touched until the pod has landed.
        public double PodUntil;
        // Health points regenerated per second at this unit's health (healthRegenRate x its tier's health multiplier); 0 = none.
        public float Regen;

        public bool IsCountable => Data == null || Data.IsCountable;
    }

    // Reads the unit's data and arms what it asks for at birth: the spawn protection (with its shield paint), the launch pod and the
    // regeneration. "bornAt" is when the unit is first seen (now, or the end of the gap of a unit that became another one).
    private static void ApplyUnitData(Enemy enemy, double now, double bornAt)
    {
        UnitGameData? data = UnitData.Of(enemy.Model.Name);
        // What the unit's type says instead of the game's rules (regeneration, who sees it, whether it freezes or counts, what it shrugs off).
        UnitRuleOverrides? own = enemy.Type.RuleOverrides();
        if (own != null) data = own.Apply(data ?? new UnitGameData { Name = enemy.Model.Name });
        enemy.Data = data;

        float seconds = SpawnProtection.Seconds(data, enemy.Type.SpawnInvulnerabilitySeconds);
        enemy.SpawnShieldUntil = seconds > 0f ? bornAt + seconds : 0.0;
        if (enemy.SpawnShieldUntil > now) enemy.StatusFlags |= FlagShielded;

        enemy.PodUntil = enemy.Model.Capsule ? bornAt + Math.Max(0.5f, enemy.Model.SpawnDuration) : 0.0;

        // The game's regeneration is per point of base health, scaled the way this unit's health was (type and host multipliers).
        enemy.Regen = data != null && data.HealthRegenRate > 0f && enemy.Model.MaxHp > 0f
            ? data.RegenPerSecond * enemy.MaxHp / enemy.Model.MaxHp
            : 0f;
    }

    // No damage gets through: the spawn protection runs, or the unit is still in the pod that is landing it.
    private static bool Untouchable(Enemy enemy, double now) => now < enemy.SpawnShieldUntil || now < enemy.PodUntil;

    // The enemy AI's sensors, the player's turrets and mines skip a unit the game marks "not visible to AI" (ProximitySensor).
    private static bool IsVisibleToAi(Enemy enemy) => enemy.Data == null || enemy.Data.VisibleToAi;

    private static void Regenerate(Enemy enemy, float dt, double now)
    {
        if (enemy.Health <= 0f || enemy.Health >= enemy.MaxHp || enemy.Downed || enemy.Wreck || enemy.DiesAt >= 0) return;
        float before = enemy.Health;
        // Sicken slows it down (StatusRegenScale: Enemies.Status.cs).
        enemy.Health = Math.Min(enemy.MaxHp, before + enemy.Regen * StatusRegenScale(enemy, now) * dt);
        // The clients are told when the health crosses a whole percent (and every 2 s anyway), not on every tick.
        if ((int)(enemy.Health / enemy.MaxHp * 100f) != (int)(before / enemy.MaxHp * 100f)) enemy.HealthChanged = true;
    }

    // How many of the "count" units a summoner is about to make it may still have: its live countable minions stay under its cap.
    private static int RoomUnderMinionCap(Instance inst, Enemy summoner, int count)
    {
        int cap = summoner.Type.MinionCap ?? (summoner.Data is { HasMinionCap: true } data ? data.MinionCap : 0);
        if (cap <= 0) return count;
        int live = 0;
        foreach (Enemy other in summoner.Summoned ?? NoUnits)
        {
            if (other.DiesAt < 0 && other.IsCountable) live++;
        }
        return Math.Clamp(cap - live, 0, count);
    }

    // True when the game's data counts a unit with this template as a kill (chests, markers, hazards and props are not).
    public static bool CountsAsKill(string? template) => UnitData.Of(template)?.IsCountable ?? true;

    // The same for a unit type: what the type says wins over the game's data of its template.
    public static bool CountsAsKill(EnemyType type) => type.CountsAsKill ?? CountsAsKill(type.Template);

    // The effects the unit shrugs off, as bits of the effect numbers: its type's own list when the type names one, else the game's.
    private static uint ImmunityMaskOf(Enemy enemy)
    {
        string[]? own = enemy.Type.EffectImmunities;
        if (own == null) return EffectImmunities.MaskOf(enemy.Model.Name);
        if (enemy.Type.OwnImmunityMask is uint known) return known;
        uint mask = 0;
        foreach (string name in own)
        {
            int effect = NamedEffects.NumberOf(name);
            if (effect > 0 && effect < 32) mask |= 1u << effect;
        }
        enemy.Type.OwnImmunityMask = mask;
        return mask;
    }

    private static bool ImmuneTo(Enemy enemy, int effect) => (uint)effect < 32 && (ImmunityMaskOf(enemy) & (1u << effect)) != 0;
}
