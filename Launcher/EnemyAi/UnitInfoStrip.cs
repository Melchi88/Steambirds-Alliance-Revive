using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;
using SteambirdsShared;

namespace SteambirdsLauncher.EnemyAi;

// The "unit info" line of the Enemy AI tab: what the game's own data says about the unit being edited that changes a fight, read only.
// It sits under the context bar and lists only what the unit has (spawn protection, regeneration, hidden from the AI, stays active,
// return-home distance, immunities, launch pod, does not count), each with a short help on hover. A unit with none of them gets one line
// that says so. Nothing here is edited: the AI, the unit type and the world rows decide what the creator can change.
internal sealed class UnitInfoStrip
{
    private readonly ToolTip tip;
    private string shownFor = "\0";

    public UnitInfoStrip(ToolTip tip)
    {
        this.tip = tip;
        Bar = new ContextBar { Visible = false };
    }

    // The control to dock in the tab.
    public ContextBar Bar { get; }

    // Shows the data of the game unit with this template name (empty = no unit: the strip hides itself). A unit type may say other values
    // for some of the rules (rules) and for the spawn protection (spawnProtect): the strip shows what the unit will really do.
    public void SetUnit(string? templateName, UnitRuleOverrides? rules = null, float? spawnProtect = null)
    {
        string name = templateName ?? "";
        string key = name + "|" + (rules == null ? "" : RuleKey(rules)) + "|" + (spawnProtect?.ToString("R", CultureInfo.InvariantCulture) ?? "");
        if (key == shownFor) return;
        shownFor = key;
        bool changed = rules != null || spawnProtect.HasValue;

        Bar.Start.SuspendLayout();
        foreach (Control old in Bar.Start.Controls.Cast<Control>().ToList())
        {
            tip.SetToolTip(old, null);
            Bar.Start.Controls.Remove(old);
            old.Dispose();
        }

        Bar.Visible = name.Length > 0;
        if (name.Length > 0)
        {
            Bar.Start.Controls.Add(ContextBar.Item(changed ? L.T("The game's data for this unit, with this type's own values") : L.T("The game's data for this unit"), true));
            UnitGameData? data = UnitGameCatalog.Find(name);
            if (data != null && rules != null) data = rules.Apply(data);
            List<(string Text, string Help)> rows = data == null ? new List<(string, string)>() : RowsOf(data, spawnProtect);
            // The element of its shots (Burn, Slow...): a unit's guns can carry different ones, so the strip names them.
            if (EditorAssets.Current.Units.TryGetValue(name, out GameUnit? shooter))
            {
                string effects = GunBulletText.EffectsOf(shooter.Guns);
                if (effects.Length > 0) rows.Add((L.F("Shots carry: {0}", effects), GunBulletText.EffectsHelp(shooter.Guns)));
            }
            if (data == null)
                Bar.Start.Controls.Add(ContextBar.Item(UnitGameCatalog.Count == 0
                    ? L.T("not loaded (set the game folder in Settings)")
                    : L.T("not a unit of the game, so it has no rules of its own"), false, true));
            else if (rows.Count == 0)
                Bar.Start.Controls.Add(ContextBar.Item(L.T("no special rules: it takes damage, can be targeted and sleeps like any other unit."), false, true));
            foreach ((string text, string help) in rows)
            {
                Label item = ContextBar.Item(text);
                tip.SetToolTip(item, help);
                Bar.Start.Controls.Add(item);
            }
        }
        Bar.Start.ResumeLayout(true);
        Bar.PerformLayout();
    }

    private static string Num(float value) =>
        value >= 1000f ? value.ToString("N0", CultureInfo.CurrentCulture) : value.ToString("0.##", CultureInfo.CurrentCulture);

    private static string RuleKey(UnitRuleOverrides r) =>
        string.Join(",", r.HealthRegenRate?.ToString("R", CultureInfo.InvariantCulture), r.VisibleToAi, r.StaysActive, r.CountsAsKill,
            r.EffectImmunities == null ? null : string.Join("+", r.EffectImmunities));

    // What a unit's data changes in a fight, in plain words with units. Only what the unit has. spawnProtect: the seconds the unit type
    // says instead of the game's (any value, 0 = none).
    internal static List<(string Text, string Help)> RowsOf(UnitGameData d, float? spawnProtect = null)
    {
        var rows = new List<(string, string)>();

        if (spawnProtect.HasValue)
        {
            if (spawnProtect.Value > 0f)
                rows.Add((L.F("Spawn protection: {0} s", Num(spawnProtect.Value)),
                    L.T("The unit type sets how many seconds the unit takes no damage after it appears (it is painted shielded). The server and the simulator apply it.")));
        }
        else if (d.SpawnInvulnerabilitySeconds > 0f)
        {
            if (SpawnProtection.IsCapped(d.SpawnInvulnerabilitySeconds))
                rows.Add((L.F("Spawn protection: {0} s", Num(SpawnProtection.CappedSeconds)),
                    L.F("The game's value is {0} s, which only means the original server's script kept this unit unhurtable until it released it. Every game value above 10 s counts as 1 s here: the unit is painted shielded for that second. A unit type can set its own seconds.", Num(d.SpawnInvulnerabilitySeconds))));
            else
                rows.Add((L.F("Spawn protection: {0} s", Num(d.SpawnInvulnerabilitySeconds)),
                    L.T("The game gives the unit this many seconds without taking damage after it appears (it is painted shielded). The server and the simulator apply it.")));
        }

        if (d.RegenPerSecond > 0f)
            rows.Add((L.F("Regenerates: {0} health per second", Num(d.RegenPerSecond)),
                L.T("The game gives this unit health back every second (its regeneration times the health multiplier of its tier). The server and the simulator apply it.")));

        if (!d.VisibleToAi)
            rows.Add((L.T("Hidden from the AI"),
                L.T("Turrets, mines and allies never pick this unit as a target, and the AI's sensors skip it.")));

        if (d.StaysActive)
            rows.Add((d.ActivateOnSpawn ? L.T("Active from the moment it appears") : L.T("Stays active when nobody is near"),
                L.T("The game keeps this unit running even when no player is close. The server does not put it to sleep by distance (a map script can still hold it).")));

        if (d.HasMaxHomeDistance)
            rows.Add((L.F("Return-home distance: {0} units", Num(d.MaxHomeDistance)),
                L.T("The game pulls this unit back home when it is drawn farther than this from where it started.")));

        if (d.EffectImmunities.Count > 0)
            rows.Add((L.F("Immune to: {0}", string.Join(", ", d.EffectImmunities)),
                L.T("Status effects this unit shrugs off.")));

        if (d.UseSpawnDuration)
            rows.Add((L.F("Arrives in a launch pod: {0} s", Num(d.SpawnDuration)),
                L.T("The unit is hidden and cannot be hurt while its pod lands. The game draws the pod; the server holds the unit until it opens.")));

        if (!d.IsCountable)
            rows.Add((L.T("Does not count"),
                L.T("The game does not count this unit as a kill, or toward its summoner's minion limit (chests, markers, hazards and props).")));

        if (d.HasMinionCap)
            rows.Add((L.F("Summon limit: {0} minions alive", d.MinionCap.ToString(CultureInfo.CurrentCulture)),
                L.T("The most countable minions this unit may have alive from its summons at once.")));

        return rows;
    }
}
