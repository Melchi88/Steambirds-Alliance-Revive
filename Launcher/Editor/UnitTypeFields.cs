using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsShared;

namespace SteambirdsLauncher.Editor;

// The fields of a unit type (an entry of a map's "types", or of enemies.json) that more than one editor offers: the Unit types page of the map
// editor and the Enemy types list of the Enemy AI tab build their forms from the same specs, so a label, a help and a game value beside a box
// are written once. The server reads every key here from the type (Server\Enemies.Config.cs and Enemies.UnitData.cs). A field left out of a
// type keeps the value of the game (or of the server's own default, which the note beside the box says).
internal static class UnitTypeFields
{
    // ------------------------------------------------------------------ what the game says about the type's unit

    // The game's data for the unit the type is made of. "template" may name several ("a|b": the first the game has wins); an auto: choice
    // is picked by the server when the unit is made, so it has no value to show.
    public static UnitGameData? GameDataOf(JsonObject type)
    {
        string template = Json.Str(type, "template");
        foreach (string raw in template.Split('|'))
        {
            string option = raw.Trim();
            if (option.Length == 0 || option.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) continue;
            UnitGameData? data = UnitGameCatalog.Find(option);
            if (data != null) return data;
        }
        return null;
    }

    // The note beside a box: what the game says for the type's unit, or nothing when the game data is not loaded or the unit is not known.
    private static string GameValueNote(JsonObject type, Func<UnitGameData, string> note)
    {
        UnitGameData? data = GameDataOf(type);
        return data == null ? "" : note(data);
    }

    private static string Num(float value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    // ------------------------------------------------------------------ role

    public static IEnumerable<FieldSpec> RoleFlags()
    {
        yield return new FieldSpec("passesWalls", "Passes through walls", FieldKind.Bool)
        {
            Paired = true,
            Help = "The unit flies through the walls of the map instead of being stopped and sliding along them (a ghost, a digger). It matters where walls stop the enemies: the host's setting \"Enemies stop at walls\" turns the walls off for everyone."
        };
        yield return new FieldSpec("bossMinion", "Counts as a boss minion", FieldKind.Bool)
        {
            Paired = true,
            Help = "An escort or a part that comes with a boss: its loot follows the host's \"Loot of summons and formation pieces\" setting (by default only health and steam packs drop). The units a boss or an event boss summons already count; a unit that merely stands next to a boss in a map does not, unless this is on."
        };
    }

    // ------------------------------------------------------------------ aim and built-in behaviors

    public static FieldSpec AimLead() => new FieldSpec("aimLead", "Aim lead", FieldKind.OptionalNumber)
    {
        Min = 0,
        Max = 5,
        Increment = 0.1,
        Help = "How far ahead of a moving pilot the unit aims: 0 shoots where the pilot is now, 1 where the pilot will be when the bullet arrives if it keeps its course, in between a part of that. Empty = 0. The Aim lead of a state of its AI (Weapons) wins when it sets one.",
        Note = _ => L.T("Empty: 0")
    };

    // The two ranges of the built-in flights (no AI file, or a state that flies with one of them).
    public static IEnumerable<FieldSpec> BuiltinRanges()
    {
        yield return new FieldSpec("preferredDistance", "Preferred distance", FieldKind.OptionalNumber)
        {
            Min = 2,
            Max = 500,
            Help = "How close a unit with no AI file (or in a state that flies with a built-in flight: chase, circle, patrol, escort...) comes to the pilot before it circles. Empty = 12. The states of an AI file have their own Distance.",
            Note = _ => L.T("Empty: 12")
        };
        yield return new FieldSpec("aggroRadius", "Starts attacking within", FieldKind.OptionalNumber)
        {
            Min = 0,
            Max = 1000,
            Help = "A unit with no AI file, or in a state that flies with a built-in flight, starts to attack when a pilot comes this close, and goes on attacking. 0 = from any distance. Empty = 60. A unit with an AI file decides by itself when it fights.",
            Note = _ => L.T("Empty: 60")
        };
    }

    // ------------------------------------------------------------------ the game's rules for the unit

    public static IEnumerable<FieldSpec> GameRules()
    {
        yield return FieldSpec.Header("Game rules");
        yield return new FieldSpec("spawnInvulnerabilitySeconds", "Spawn protection (s)", FieldKind.OptionalNumber)
        {
            Min = 0,
            Max = 100000,
            Help = "Seconds the unit takes no damage after it appears. Empty = the game's own value for its game unit (shown beside the box; a game value above 10 seconds counts as 1 second). 0 = no protection. For a unit that must never be hurt use Invulnerable.",
            Note = obj => GameValueNote(obj, SpawnProtectionNote)
        };
        yield return new FieldSpec("minionCap", "Summon limit", FieldKind.OptionalNumber)
        {
            Min = 0,
            Max = 500,
            Help = "The most countable minions this unit may have alive at once from its AI's summons (it waits until some die). Empty = the game's value, which only the Combat Sim master has; every other unit is not limited. 0 = no limit.",
            Note = obj => GameValueNote(obj, data => data.HasMinionCap ? L.F("Game: {0}", data.MinionCap.ToString(CultureInfo.CurrentCulture)) : L.T("Game: no limit"))
        };
        yield return new FieldSpec("healthRegenRate", "Regeneration (health/s)", FieldKind.OptionalNumber)
        {
            Min = 0,
            Max = 100000,
            Increment = 0.1,
            Help = "Health the unit gets back every second, as the game counts it: points of health at the first tier, which the tier of the unit multiplies (a higher tier regenerates more) and the health multiplier of the type and of the host scale like its health. Empty = the game's value for its game unit (shown beside the box). 0 = no regeneration. A unit that is downed or dying does not regenerate.",
            Note = obj => GameValueNote(obj, data => data.HealthRegenRate > 0f ? L.F("Game: {0}", Num(data.HealthRegenRate)) : L.T("Game: none"))
        };
        yield return TriState("visibleToAi", "Seen by the AI",
            "Whether the sensors of the enemy AI see the unit: the turrets and mines of the pilots, and the units that look for a target or for a unit of a type near, skip a unit that is not seen. The game hides props, markers and parts this way. Empty = as the game has it (shown beside the box). An \"Instead of the players\" choice of this type still goes for it.",
            data => data.VisibleToAi);
        yield return TriState("staysActive", "Never freezes",
            "A unit freezes (it stops thinking and shooting) when no pilot is within the freeze distance of the host (Server > Open world and Server > Maps and dungeons). Yes = this unit keeps running wherever the pilots are. No = it freezes like any other unit, even if the game says it never does. Empty = as the game has it (shown beside the box).",
            data => data.StaysActive);
        yield return TriState("countsAsKill", "Counts as a kill",
            "Whether the unit counts as a kill (the kills of a dungeon, the counters of the open world) and as one of its summoner's minions for the summon limit. The game does not count chests, markers, hazards and props. Empty = as the game has it (shown beside the box).",
            data => data.IsCountable);
        yield return new FieldSpec("effectImmunities", "Immune to effects", FieldKind.StringList)
        {
            Help = "The status effects the unit shrugs off, separated by commas: Slow, Jam, Burn, Silence, Weaken, Sicken, Confuse, Blind, Shielded, Scaled, Lightning, Water, Poison, Bash, Teleporting. The list replaces the one of the game. Write none to make it immune to nothing. Empty = the game's list (shown beside the box; 200 units are immune to Confuse, so they cannot be stunned).",
            Note = obj =>
            {
                List<string> unknown = UnitRuleOverrides.UnknownEffects(Json.Strings(obj["effectImmunities"]));
                if (unknown.Count > 0) return L.F("Not an effect of the game: {0}", string.Join(", ", unknown));
                return GameValueNote(obj, data => data.EffectImmunities.Count > 0 ? L.F("Game: {0}", string.Join(", ", data.EffectImmunities)) : L.T("Game: none"));
            }
        };
    }

    // true, false or not written (the game's own value, shown in the note).
    private static FieldSpec TriState(string key, string label, string help, Func<UnitGameData, bool> game)
    {
        return new FieldSpec(key, label, FieldKind.Choice)
        {
            Help = help,
            Placeholder = "(as the game has it)",
            Choices = () => new[] { "yes", "no" },
            ChoiceLabel = id => L.T(id == "yes" ? "Yes" : "No"),
            AllowEmpty = true,
            PlainIds = true,
            Reader = data => data[key] is JsonValue value && value.TryGetValue(out bool on) ? (on ? "yes" : "no") : "",
            Writer = (data, text) =>
            {
                if (text == "yes") data[key] = true;
                else if (text == "no") data[key] = false;
                else data.Remove(key);
            },
            Note = obj => GameValueNote(obj, data => game(data) ? L.T("Game: yes") : L.T("Game: no"))
        };
    }

    private static string SpawnProtectionNote(UnitGameData data)
    {
        float seconds = data.SpawnInvulnerabilitySeconds;
        if (seconds <= 0f) return L.T("Game: none");
        if (SpawnProtection.IsCapped(seconds))
            return L.F("Game: {0} s, counts as {1} s", Num(seconds), Num(SpawnProtection.CappedSeconds));
        return L.F("Game: {0} s", Num(seconds));
    }

    // ------------------------------------------------------------------ the paint of the client

    // The marks the client paints on a unit through its flags (Enemies.StatusFlagsOf on the server): the same pictures it shows for the effects
    // on a plane. The server compares the name without caring about the case.
    public static readonly string[] StatusPaints =
    {
        "shielded", "slow", "jam", "burn", "silence", "weaken", "sicken", "confuse", "blind", "scaled", "bash", "damageBoosted", "damageResisted",
        "externalShielded", "safe", "teleporting"
    };

    public static FieldSpec StatusPaint() => new FieldSpec("statusEffect", "Status paint", FieldKind.Choice)
    {
        Placeholder = "(none)",
        Choices = () => StatusPaints,
        AllowEmpty = true,
        PlainIds = true,
        Help = "A mark the client paints on the unit from the start: the same pictures the game shows for the effects on a plane. Only the picture changes (the unit is not slowed or hurt), except for Shielded and External shield: the client treats the unit as shielded, so bullets are stopped on it and do no damage while the paint shows. Empty = none. An AI state may also paint a shield (the shield of the state)."
    };

    // ------------------------------------------------------------------ what it leaves when it dies (a wreck)

    // The wreck: a still, untouchable unit that plays effects where the unit died and then explodes. Without a unit here the unit just explodes.
    public static IEnumerable<FieldSpec> DeathWreck()
    {
        yield return FieldSpec.Header("Wreck (death sequence)");
        yield return new FieldSpec("deathUnit", "Wreck unit", FieldKind.UnitTree)
        {
            Help = "The unit left behind where this one dies: a still, untouchable unit that plays the death sequence and then explodes (ufoDEATH for the Ambassador). A unit type of this map or a game unit. Empty = the unit just explodes, and the other fields of this group are not used."
        };
        yield return new FieldSpec("deathSeconds", "Wreck lasts (s)", FieldKind.OptionalNumber)
        {
            Min = 0.5,
            Max = 600,
            Increment = 0.5,
            Help = "How long the wreck stays before it explodes, with the effects of its sequence playing. Empty = 6 seconds.",
            Note = _ => L.T("Empty: 6 s")
        };
        yield return new FieldSpec("deathSequence", "Effects of the sequence", FieldKind.LineList)
        {
            Lines = 5,
            Help = "One effect per line: the seconds after the wreck appears, a space and the name of an effect of the game (instantEffects), for example 0.3 epicDeath1. Empty = the sequence of the Ambassador: explosionBossInitial, explosionBossDebris and deathAnimation at once, then epicDeath1 at 0.3 s, epicDeath2 at 2.1 s, epicDeath4 at 3.9 s and epicDeath3 at 5.1 s. A line that says none instead of an effect is skipped. Also played by a map script that starts the death sequence of a unit."
        };
        yield return new FieldSpec("deathEffect", "One more effect", FieldKind.EditableChoice)
        {
            Placeholder = "(none)",
            Choices = () => EditorAssets.InstantEffectNames,
            PlainIds = true,
            Help = "An effect of the game (instantEffects) played the moment the wreck appears, besides the sequence. Empty = none."
        };
        yield return new FieldSpec("deathState", "Wreck state", FieldKind.OptionalNumber)
        {
            Min = 0,
            Max = 255,
            Help = "The state number of the wreck unit for the client: some units draw another picture for each state. 0 or empty = the state the unit is born in.",
            Note = _ => L.T("Empty: 0")
        };
    }
}
