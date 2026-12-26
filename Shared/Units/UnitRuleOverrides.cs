namespace SteambirdsShared;

// What a unit type (an entry of a map's "types" or of enemies.json) may say in place of the game's own unit data for the unit it is made
// from (UnitGameData). Every field is optional and a field left out keeps the game's value, so a type written before these fields existed
// plays as it always did. The server applies them when a unit is made (Enemies.UnitData.cs), the editors show the game's value beside
// each one. docs\enemies.md ("Unit data of the game") says what each rule does.
public sealed class UnitRuleOverrides
{
    // Health per second per point of base health, as the game's healthRegenRate (0 = none).
    public float? HealthRegenRate;
    // false: the enemy AI's sensors skip the unit (turrets and mines of the player never pick it).
    public bool? VisibleToAi;
    // true: it keeps running when no pilot is near; false: it freezes like any unit (UnitGameData.StaysActive).
    public bool? StaysActive;
    // false: it is not a kill and not one of its summoner's minions (chests, markers, props).
    public bool? CountsAsKill;
    // The names of the effects the unit shrugs off (Slow, Burn, Confuse...). An empty list = none. It replaces the game's list.
    public IReadOnlyList<string>? EffectImmunities;

    public bool Any => HealthRegenRate.HasValue || VisibleToAi.HasValue || StaysActive.HasValue || CountsAsKill.HasValue || EffectImmunities != null;

    // A copy of the game's data with these values put over it. The table's own entry is shared by every unit of that template, so it is
    // never changed.
    public UnitGameData Apply(UnitGameData data)
    {
        UnitGameData copy = data.Copy();
        if (HealthRegenRate.HasValue) copy.HealthRegenRate = Math.Max(0f, HealthRegenRate.Value);
        if (VisibleToAi.HasValue) copy.VisibleToAi = VisibleToAi.Value;
        if (CountsAsKill.HasValue) copy.IsCountable = CountsAsKill.Value;
        if (StaysActive.HasValue)
        {
            copy.ActivateOnSpawn = StaysActive.Value;
            if (!StaysActive.Value && copy.Deactivation.Equals("never", StringComparison.OrdinalIgnoreCase))
                copy.Deactivation = "deactivateAfterDelay";
        }
        if (EffectImmunities != null) copy.EffectImmunities = new List<string>(EffectImmunities);
        return copy;
    }

    // The effects a type may name, as the game spells them (the same names as the client's effect list, EnemyStatus on the server).
    public static readonly string[] KnownEffects =
    {
        "Slow", "Jam", "Burn", "Silence", "Weaken", "Sicken", "Confuse", "Blind", "Shielded", "Scaled", "Lightning", "Water", "Poison", "Bash",
        "Teleporting"
    };

    // The names of a list that are not an effect of the game (a typo would otherwise be left out without a word).
    public static List<string> UnknownEffects(IEnumerable<string> names)
    {
        var unknown = new List<string>();
        foreach (string raw in names)
        {
            string name = (raw ?? "").Trim();
            // "none" is how a type says it is immune to nothing.
            if (name.Length == 0 || name.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
            bool known = false;
            foreach (string effect in KnownEffects)
            {
                if (string.Equals(effect, name, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
            }
            if (!known) unknown.Add(name);
        }
        return unknown;
    }
}
