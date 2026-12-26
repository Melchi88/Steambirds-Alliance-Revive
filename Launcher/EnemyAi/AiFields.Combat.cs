using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// The combat vocabulary that came from the original scripts, in the forms of the Enemy AI editor (docs\enemy-ai.md, "Combat vocabulary of
// the original scripts"): the damage a state lets through, health set or hurt, a gun fired at once, a sound, a buff for the players,
// the reaction time, the damage and arc conditions, random ways out, and the slowest speed, turn rate and push of a move. Every field is
// optional, and a file without them runs as it always did. The engine is Shared\EnemyAi\AiRuntime.Combat.cs and AiLibrary.Combat.cs.
internal static partial class AiFields
{
    private static string Short(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ movement

    public static IEnumerable<FieldSpec> CombatMovement()
    {
        yield return Number("move.minSpeed", "Slowest speed (units/s)", 0, 0, 200, 0.5,
            "The slowest the unit flies in this state, in game units per second (the original minSpeed). A move that would go slower, and a sharp turn, goes at this speed instead. 0 = the unit's own. Gray for a state that holds still.",
            data => ModeOf(data) != "hold");
        yield return Number("move.turnRate", "Turn rate (degrees/s)", 0, 0, 1440, 5,
            "How fast the unit may turn in this state, in degrees per second (the original maxTurnRate). 0 = the unit's own rate. Turn multiplier still multiplies it.");
        yield return new FieldSpec("move.avoidance", "Push from other units", FieldKind.OptionalNumber)
        {
            Min = 0, Max = 5, Increment = 0.25,
            Help = "How hard the other units push this one away when they come closer than 4 units (the original SetAvoidance): 1 = like every unit, 0 = it flies through them, 2 = twice as hard. Empty = 1. Only the server pushes units apart: the simulator shows no difference."
        };
    }

    // ------------------------------------------------------------------ state

    // Under "While it lasts": the damage the state lets through, health and the reaction time.
    public static IEnumerable<FieldSpec> CombatHealth()
    {
        yield return FieldSpec.Header("Damage, health and reactions");
        yield return new FieldSpec("damageTaken", "Damage taken (x)", FieldKind.OptionalNumber)
        {
            Min = 0, Max = 10, Increment = 0.05,
            Help = "The share of each hit the unit takes while the state lasts: 1 = all of it, 0.5 = half, 0.1 = a tenth, 0 = none, 2 = double (the original SetDamageReceivedMultiplier). The ladder that makes a boss take less damage as more players come near is in Whole AI > The unit. Empty = all of it. A shield still ignores everything, so this is gray while the shield is up all the state.",
            EnabledWhen = data => !(Json.Bool(data, "shield") && Json.Num(data, "shieldSeconds") <= 0)
        };
        yield return Number("adjustHealth", "Health gained or lost (-1 to 1)", 0, -1, 1, 0.05,
            "When the state starts the unit gains (positive) or loses (negative) this share of its maximum health: -0.25 hurts it by a quarter, 0.5 gives half back, the same as Health given back (the original AdjustHealthBy). A hurt that takes all of its health blows the unit up like Blows up when it starts (no XP, no loot). 0 = none.");
        yield return new FieldSpec("setHealth", "Health set to (0-1)", FieldKind.OptionalNumber)
        {
            Min = 0, Max = 1, Increment = 0.05,
            Help = "When the state starts the unit's health becomes this share of its maximum: 0.5 = half (the original AdjustHealthTo). Done before Health gained or lost. 0 blows the unit up. Empty = the health is left as it is."
        };
        yield return new FieldSpec("markDamage", "Start the damage count here", FieldKind.Bool)
        {
            Help = "The damage conditions with From the damage mark count the damage the unit takes from the last state that has this on (the original MarkStartOfReceivedPercentageDamage). Without any mark they count from the unit's birth."
        };
        yield return new FieldSpec("thinkTime", "Reaction time (s)", FieldKind.OptionalNumber)
        {
            Min = 0, Max = 60, Increment = 0.25,
            Help = "Seconds between two checks of the ways out (the original SetThinkTime): the unit reacts that slowly. The first check is when the state starts; a short condition such as Hit in the last can pass between two checks. Empty or 0 = checked every moment."
        };
    }

    // Under "When it starts": what the state does once, to the room.
    public static IEnumerable<FieldSpec> CombatStart()
    {
        yield return new FieldSpec("fireNow", "Fire these guns at once", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            EmptyMeansNone = true,
            Compact = true,
            Help = "Checked mounts fire one shot, at once, when the state starts, whatever their cooldown and the guns the state shoots (the original FireGunNow). Each shot aims the way a death gun does: at the player when the arc of the mount lets it. None checked = nothing is fired."
        };
        yield return new FieldSpec("sound", "Sound for the players", FieldKind.EditableChoice)
        {
            Placeholder = "(no sound)",
            Choices = () => AiCatalog.GameSounds,
            PlainIds = true,
            Help = "A sound of the game's audio bank, played for the players of the room when the state starts (the original Audio). The list holds the names the game's own code plays; any other name of the bank works too, and a name the game does not have plays nothing. Empty = no sound."
        };
        yield return new FieldSpec("giveBuffs", "Buffs given to the players", FieldKind.StringList)
        {
            Help = "Buffs of the game given to the players near the unit when the state starts (the original GiveBuff): the ids the admin command /buffs lists, such as a curse of the Temple Cultists or Meowza's silence. A player who has one already does not get it again. Empty = none."
        };
        yield return Number("giveBuffRadius", "Buffs reach (units)", 0, 0, 500, 5,
            "How near a player has to be to get the buffs. 0 = every live player of the room. Gray while Buffs given is empty.",
            data => Json.ArrOrNull(data, "giveBuffs")?.Count > 0);
    }

    // ------------------------------------------------------------------ the whole AI

    // The Whole AI page, "The unit": the resistance ladder of the original bosses, which belongs to the unit whatever its state.
    public static IEnumerable<FieldSpec> CombatWhole()
    {
        yield return new FieldSpec("crowdResistance.steps", "Resistance ladder (players, damage taken)", FieldKind.MultiText)
        {
            Lines = 5,
            Reader = ReadCrowdSteps,
            Writer = WriteCrowdSteps,
            Help = "The more players are near the unit, the less damage it takes (the original bosses' DynamicBossDifficulty). One step per line: the number of players, then the share of each hit the unit takes from that many players on, such as \"3 0.9\". The highest step reached counts, and it multiplies Damage taken of the state. The original bosses used 3 0.9, 5 0.8, 7 0.7, 9 0.6, 11 0.5, 13 0.4, 15 0.3, 17 0.2, 23 0.15, 29 0.12 and 36 0.1. Empty = no ladder in this file: a boss, miniboss or boss part still gets the game's ladder from its role, and a resistance set for the unit in Settings > Units wins over this ladder."
        };
        yield return new FieldSpec("targetPriority", "Goes for", FieldKind.Choice)
        {
            Placeholder = "(the nearest)",
            Choices = () => AiTargeting.Priorities.Select(o => o.Id),
            ChoiceLabel = id => AiTargeting.Priorities.FirstOrDefault(o => o.Id == id)?.Label ?? id,
            PlainIds = true,
            Help = "Which player the unit looks at, aims at and chases when several fly in its room: the nearest (every unit's default), the best equipped (most supercharged items, then the highest tiers: the Meowza of the old versions), the one with the least health, or a random one kept for 8 seconds. A state with Lock on one player keeps its player whatever this says. The host can turn it off for a dungeon or for the open world (Server > Maps and dungeons, Server > Open world): every unit then goes for the nearest. The simulator has one player, so it shows no difference. Empty = the nearest."
        };
        yield return Number("targetRadius", "Goes for: pilots within (units)", 0, 0, 5000, 10,
            "Only the pilots within this distance are looked at by Goes for; with none inside, the unit goes for the nearest. 0 = every pilot of the room (a dungeon). Keep it set for a unit of the open world, where the room is the whole map. Gray while Goes for is empty or the nearest.",
            data => Json.Str(data, "targetPriority").Length > 0 && Json.Str(data, "targetPriority") != "nearest");
        yield return Number("crowdResistance.radius", "Ladder: players count within (units)", 30, 1, 500, 5,
            "How near a player has to be to count for the ladder. The original bosses counted within 30. Gray while the ladder is empty.",
            data => Json.ArrOrNull(Json.ObjOrNull(data, "crowdResistance"), "steps")?.Count > 0);
    }

    private static string ReadCrowdSteps(JsonObject root)
    {
        if (Json.ObjOrNull(root, "crowdResistance")?["steps"] is not JsonArray steps) return "";
        return string.Join("\r\n", Json.Objects(steps).Select(s => Json.Int(s, "players") + " " + Short(Json.Num(s, "damageTaken", 1))));
    }

    private static void WriteCrowdSteps(JsonObject root, string text)
    {
        var steps = new JsonArray();
        foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split(new[] { ' ', ',', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int players)) continue;
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double share)) continue;
            steps.Add(new JsonObject { ["players"] = players, ["damageTaken"] = share });
        }
        JsonObject crowd = root["crowdResistance"] as JsonObject ?? new JsonObject();
        if (steps.Count == 0)
        {
            // No steps, no ladder: the radius alone would only be reported as a ladder that does nothing.
            root.Remove("crowdResistance");
            return;
        }
        crowd["steps"] = steps;
        root["crowdResistance"] = crowd;
    }

    // ------------------------------------------------------------------ conditions

    private static bool IsDamageCondition(JsonObject data) => Json.Str(data, "type") is "damageTaken" or "damageTakenPoints";

    public static IEnumerable<FieldSpec> CombatCondition()
    {
        yield return Number("seconds", "Within the last (s)", 0, 0, 600, 0.5,
            "Damage conditions: count only the damage of the last this many seconds. 0 = since this state started. Gray for every other condition.", IsDamageCondition);
        yield return new FieldSpec("fromMark", "From the damage mark", FieldKind.Bool)
        {
            Help = "Damage conditions: count from the last state that has Start the damage count here, instead of from the start of this state. Gray when Within the last is set, and for every other condition.",
            EnabledWhen = data => IsDamageCondition(data) && Json.Num(data, "seconds") <= 0
        };
        yield return Number("arcFrom", "Arc from (degrees)", 0, -180, 180, 5,
            "Player inside an arc: where the arc starts, in degrees clockwise from the unit's nose (0 = ahead, 90 = its right wing, 180 = behind). From above to wraps behind the unit (135 to -135 is the whole back). 0 and 0 = any side. Gray for every other condition.",
            data => Json.Str(data, "type") == "playerInArc");
        yield return Number("arcTo", "Arc to (degrees)", 0, -180, 180, 5,
            "Player inside an arc: where the arc ends. Gray for every other condition.", data => Json.Str(data, "type") == "playerInArc");
        yield return new FieldSpec("count", "Players (count)", FieldKind.Int)
        {
            Min = 1, Max = 100, Default = 1,
            Help = "Players near: how many players have to be within the value of the unit. Gray for every other condition.",
            EnabledWhen = data => Json.Str(data, "type") == "playersNear"
        };
    }

    // " 0.3 within 5 s" / " -30..30 degrees, within 20" / " 30 (at least 3)": what follows the name of a combat condition.
    public static string DescribeCombatCondition(string type, JsonObject condition)
    {
        double value = Json.Num(condition, "value");
        switch (type)
        {
            case "damageTaken":
            case "damageTakenPoints":
            {
                string text = " " + Short(value);
                double seconds = Json.Num(condition, "seconds");
                if (seconds > 0) text += " " + L.F("within {0} s", Short(seconds));
                else if (Json.Bool(condition, "fromMark")) text += " " + L.T("from the mark");
                return text;
            }
            case "playerInArc":
            {
                string text = " " + Short(Json.Num(condition, "arcFrom")) + ".." + Short(Json.Num(condition, "arcTo")) + "\u00B0";
                if (value > 0) text += ", " + L.F("within {0}", Short(value));
                return text;
            }
            case "playersNear":
                return " " + Short(value) + " (" + L.F("at least {0}", Math.Max(1, Json.Int(condition, "count", 1))) + ")";
        }
        return "";
    }

    // ------------------------------------------------------------------ random ways out

    public static IEnumerable<FieldSpec> TransitionOption(Func<IEnumerable<string>> stateIds)
    {
        yield return new FieldSpec("to", "State", FieldKind.Choice)
        {
            Choices = stateIds,
            AllowEmpty = false,
            Help = "A state the unit may go to when the conditions are true."
        };
        yield return Number("weight", "Weight", 1, 0, 1000, 1,
            "How likely this state is next to the others of the list: 4 and 1 = four times in five. 0 = never picked.");
    }

    public static JsonObject NewOption(string to) => new JsonObject { ["to"] = to, ["weight"] = 1 };

    public static string DescribeOption(JsonObject option)
    {
        return "\u2192 " + Json.Str(option, "to", "?") + "   " + L.F("weight {0}", Short(Json.Num(option, "weight", 1)));
    }

    // Where a way out goes in words: the state, or "a 25%, b 75%" for a random one. The share is the weight over the sum of the weights.
    public static string WayTarget(JsonObject transition)
    {
        List<JsonObject> options = Json.Objects(Json.ArrOrNull(transition, "options")).ToList();
        if (options.Count == 0) return Json.Str(transition, "to", "?");
        if (options.Count == 1) return Json.Str(options[0], "to", "?");
        double sum = options.Sum(o => Math.Max(0, Json.Num(o, "weight", 1)));
        return string.Join(", ", options.Select(o =>
            Json.Str(o, "to", "?") + " " + Short(sum > 0 ? Math.Max(0, Json.Num(o, "weight", 1)) * 100.0 / sum : 0) + "%"));
    }

    // Every state a way out may go to ("to" for a plain one, the options for a random one).
    public static IEnumerable<string> WayTargets(JsonObject transition)
    {
        List<JsonObject> options = Json.Objects(Json.ArrOrNull(transition, "options")).ToList();
        if (options.Count == 0) return new[] { Json.Str(transition, "to") };
        return options.Select(o => Json.Str(o, "to"));
    }

    // A state was renamed: the states of the random ways out follow.
    public static void RenameInOptions(JsonObject transition, string oldId, string newId)
    {
        foreach (JsonObject option in Json.Objects(Json.ArrOrNull(transition, "options")))
            if (Json.Str(option, "to") == oldId) option["to"] = newId;
    }

    // ------------------------------------------------------------------ summaries

    // What the state does with the vocabulary above, in short words ("takes 0.5x damage", "loses 0.25 health", "fires 2 guns").
    public static IEnumerable<string> CombatSummary(JsonObject state)
    {
        if (Json.Has(state, "damageTaken")) yield return L.F("takes {0}x damage", Short(Json.Num(state, "damageTaken", 1)));
        double adjust = Json.Num(state, "adjustHealth");
        if (adjust > 0) yield return L.F("gains {0} health", Short(adjust));
        else if (adjust < 0) yield return L.F("loses {0} health", Short(-adjust));
        if (Json.Has(state, "setHealth")) yield return L.F("health set to {0}", Short(Json.Num(state, "setHealth")));
        int mounts = Json.ArrOrNull(state, "fireNow")?.Count ?? 0;
        if (mounts > 0) yield return L.F("fires {0} gun(s) at once", mounts);
        string sound = Json.Str(state, "sound").Trim();
        if (sound.Length > 0) yield return L.F("sound {0}", sound);
        List<string> buffs = Json.Strings(Json.ArrOrNull(state, "giveBuffs")).Where(b => b.Trim().Length > 0).ToList();
        if (buffs.Count > 0) yield return L.F("gives {0}", string.Join(", ", buffs));
        if (Json.Bool(state, "markDamage")) yield return L.T("marks the damage count");
        if (Json.Num(state, "thinkTime") > 0) yield return L.F("reacts every {0} s", Short(Json.Num(state, "thinkTime")));
    }
}
