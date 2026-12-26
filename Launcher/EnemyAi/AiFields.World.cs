using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// The fields of the world awareness part of the AI files (Shared\EnemyAi\AiModels.World.cs): the line of a state's actions (markers,
// variables, words, removing summons), the extra fields of a condition (the name of a marker, a variable or a word; how many; only the
// units the game counts), and the marker of the "Fly to a marker" move.
internal static partial class AiFields
{
    private static bool ConditionIs(JsonObject data, params string[] types) => types.Contains(Json.Str(data, "type"), StringComparer.Ordinal);

    // The conditions that count units of a kind (the "unit" field of a condition limits them to one).
    private static bool CountsUnits(string type) =>
        type is "typeNear" or "allyNear" or "childrenBelow" or "childrenAtLeast" or "descendantsBelow" or "descendantsAtLeast" or "familyBelow" or "familyAtLeast";

    // The conditions the "Count only this unit" field is about besides the summon ones.
    public static bool UsesUnit(string type) => CountsUnits(type);

    public static IEnumerable<FieldSpec> WorldConditionFields()
    {
        yield return new FieldSpec("name", "Name", FieldKind.Text)
        {
            Help = "The marker (Marker closer than, Marker farther than: \"_HOME_\" is the place the unit was born), the variable (Variable is below, at least, equals) the word (Heard a word) or, for Players with a buff within, the buff of the game (the ids the admin command /buffs lists; empty = any buff) this condition is about. A \"$\" in a marker name stands for this unit's own key, so \"shielded_$\" is a marker only this unit sets and sees. Gray for the other conditions.",
            EnabledWhen = data => AiCatalog.ReadsName(Json.Str(data, "type")) || ConditionIs(data, "buffedEnemiesNear")
        };
        yield return new FieldSpec("amount", "How many", FieldKind.Int)
        {
            Min = 0,
            Max = 50,
            Help = "Units of a kind within / Other enemies within / Players with a buff within: how many have to be near. 0 or 1 = one is enough. Gray for the other conditions.",
            EnabledWhen = data => ConditionIs(data, "typeNear", "allyNear", "buffedEnemiesNear")
        };
        yield return new FieldSpec("countable", "Only counted units", FieldKind.Bool)
        {
            Help = "Skip the units the game does not count as kills or minions (chests, markers, hazards and props). Gray for the conditions that do not count units.",
            EnabledWhen = data => CountsUnits(Json.Str(data, "type"))
        };
    }

    public static IEnumerable<FieldSpec> WorldMoveFields()
    {
        yield return new FieldSpec("move.marker", "Marker to fly to", FieldKind.Text)
        {
            Help = "Fly to a marker: the name of the marker (\"_HOME_\" is the place the unit was born; a \"$\" stands for this unit's own key). The nearest one is used. With none, the unit stays where it is. For an orbit or a wander around a marker, write marker:<name> in Around.",
            EnabledWhen = UsedBy("toMarker")
        };
        yield return Number("move.stopWithin", "Stop within (units)", 0, 0, 200, 0.5,
            "Fly to a marker: the unit settles this close to the marker. 0 = right on it.", UsedBy("toMarker"));
    }

    // One line of a state's "actions" list.
    public static IEnumerable<FieldSpec> ActionLine()
    {
        yield return new FieldSpec("do", "What it does", FieldKind.Choice)
        {
            Choices = () => AiCatalog.ActionKinds.Select(o => o.Id),
            ChoiceLabel = ActionLabel,
            AllowEmpty = false,
            Help = string.Join("\n", AiCatalog.ActionKinds.Select(o => o.Id + ": " + L.T(o.Help))),
            HelpTranslated = true
        };
        yield return new FieldSpec("name", "Name", FieldKind.Text)
        {
            Help = "The marker, the variable or the word. A \"$\" in a marker name stands for this unit's own key (a marker only it sets and sees). Gray for the actions that remove summons.",
            EnabledWhen = data => !Json.Str(data, "do").StartsWith("kill", StringComparison.Ordinal)
        };
        yield return new FieldSpec("value", "Number", FieldKind.Number)
        {
            Increment = 1,
            Help = "Set, add to or subtract from a variable: the number. Gray for the other actions.",
            EnabledWhen = data => Json.Str(data, "do") is "setVariable" or "addVariable" or "subtractVariable"
        };
        yield return new FieldSpec("delay", "Delay (s)", FieldKind.Number)
        {
            Min = 0,
            Max = 600,
            Increment = 0.5,
            Help = "Seconds after the state starts. 0 = the moment it starts, before the ways out are looked at. An action that has not run when the unit leaves the state does not run.",
            EnabledWhen = data => Json.Str(data, "do").Length > 0
        };
        yield return new FieldSpec("angle", "Angle from its nose (degrees)", FieldKind.Number)
        {
            Min = -360,
            Max = 360,
            Increment = 15,
            Help = "Set a marker: where it goes, degrees clockwise from the way the unit points. 0 = ahead. Gray for the other actions.",
            EnabledWhen = data => Json.Str(data, "do") == "setMarker"
        };
        yield return new FieldSpec("distance", "Distance (units)", FieldKind.Number)
        {
            Min = 0,
            Max = 100000,
            Increment = 1,
            Help = "Set a marker: how far from the unit. 0 = on the unit. Gray for the other actions.",
            EnabledWhen = data => Json.Str(data, "do") == "setMarker"
        };
        yield return new FieldSpec("seconds", "Lasts (s)", FieldKind.Number)
        {
            Min = 0,
            Max = 3600,
            Increment = 1,
            Help = "Set a marker: it goes away by itself after this many seconds. 0 = it stays until a Remove a marker, or until the unit is gone.",
            EnabledWhen = data => Json.Str(data, "do") == "setMarker"
        };
        yield return new FieldSpec("to", "Tell", FieldKind.Choice)
        {
            Placeholder = "(the unit that summoned it)",
            Choices = () => AiCatalog.MessageTargets.Select(o => o.Id),
            ChoiceLabel = id => AiCatalog.MessageTargets.FirstOrDefault(o => o.Id == id) is { } o ? id + "  (" + L.T(o.Label) + ")" : id,
            AllowEmpty = true,
            Help = string.Join("\n", AiCatalog.MessageTargets.Select(o => o.Id + ": " + L.T(o.Help))),
            HelpTranslated = true,
            EnabledWhen = data => Json.Str(data, "do") == "send"
        };
        yield return new FieldSpec("radius", "Distance (units, near and room)", FieldKind.Number)
        {
            Min = 0,
            Max = 1000,
            Increment = 5,
            Help = "Tell a word to units within a distance: how far. 0 = 30 units (60 for the room of the open world). Gray for the other targets.",
            EnabledWhen = data => Json.Str(data, "do") == "send" && Json.Str(data, "to") is "near" or "room"
        };
        yield return new FieldSpec("unit", "Only units of kind", FieldKind.Text)
        {
            Help = "Tell a word: only units with this unit name hear it. Empty = any. Gray for the other actions.",
            EnabledWhen = data => Json.Str(data, "do") == "send"
        };
    }

    private static string ActionLabel(string id)
    {
        AiOption? option = AiCatalog.ActionKinds.FirstOrDefault(o => o.Id == id);
        return option == null ? id : id + "  (" + L.T(option.Label) + ")";
    }

    // The packs of states of the behaviors folder this AI includes (AiBrainFile.IncludeStates).
    private static FieldSpec IncludeStatesField() => new FieldSpec("includeStates", "Packs of states it includes", FieldKind.StringList)
    {
        Help = "Ids of packs of states (files of the behaviors folder with a list of states, such as goinghome, goinghome_shielded, goinghome_groupleader, goinghome_die from behaviors\\original). Their states join this AI under their own names. A state called goinghome is where the home leash sends the unit; a pack's last state goes back to this AI's first state. Empty = none."
    };

    public static JsonObject NewAction() => new JsonObject { ["do"] = "setMarker", ["name"] = "" };

    // Keeps a line to the fields its action reads, so a file never carries a number the action ignores.
    public static void NormalizeAction(JsonObject line)
    {
        string kind = Json.Str(line, "do");
        if (kind.StartsWith("kill", StringComparison.Ordinal)) line.Remove("name");
        if (kind != "send") { line.Remove("to"); line.Remove("radius"); line.Remove("unit"); }
        if (kind != "setMarker") { line.Remove("angle"); line.Remove("distance"); line.Remove("seconds"); }
        if (kind is not ("setVariable" or "addVariable" or "subtractVariable")) line.Remove("value");
        foreach (string key in new[] { "delay", "angle", "distance", "seconds", "radius" })
            if (line[key] != null && Json.Num(line, key) == 0) line.Remove(key);
    }

    public static string DescribeAction(JsonObject line)
    {
        string kind = Json.Str(line, "do");
        AiOption? option = AiCatalog.ActionKinds.FirstOrDefault(o => o.Id == kind);
        string text = option == null ? kind : L.T(option.Label);
        string name = Json.Str(line, "name").Trim();
        if (kind is "setVariable" or "addVariable" or "subtractVariable")
            text += " \"" + name + "\" " + Json.Num(line, "value").ToString("0.##", CultureInfo.InvariantCulture);
        else if (kind == "send")
        {
            string to = Json.Str(line, "to").Trim();
            text += " \"" + name + "\" " + L.T("to") + " " + (to.Length == 0 ? "parent" : to);
        }
        else if (name.Length > 0) text += " \"" + name + "\"";
        float delay = (float)Json.Num(line, "delay");
        if (delay > 0f) text += " · " + L.F("after {0} s", delay.ToString("0.##", CultureInfo.InvariantCulture));
        return text;
    }

    public static string SummaryOfActions(JsonObject state)
    {
        int count = Json.ArrOrNull(state, "actions")?.Count ?? 0;
        return count == 0 ? L.T("none") : count == 1 ? L.T("1 action") : L.F("{0} actions", count);
    }

    // The condition as a line of the ways-out list: the name of the marker, the variable or the word with the number.
    public static string? DescribeWorldCondition(JsonObject condition, string label)
    {
        string type = Json.Str(condition, "type");
        string name = Json.Str(condition, "name").Trim();
        string number = Json.Num(condition, "value").ToString("0.##", CultureInfo.InvariantCulture);
        if (type == "receive") return label + " \"" + name + "\"";
        if (AiCatalog.ReadsName(type)) return label + " \"" + name + "\" " + number;
        if (type is "typeNear")
            return label + " \"" + Json.Str(condition, "unit").Trim() + "\" " + number + (Json.Int(condition, "amount") > 1 ? " ×" + Json.Int(condition, "amount") : "");
        if (CountsUnits(type)) return label + " " + number + (Json.Str(condition, "unit").Trim().Length > 0 ? " \"" + Json.Str(condition, "unit").Trim() + "\"" : "");
        if (type == "buffedEnemiesNear")
            return label + " " + number + (name.Length > 0 ? " \"" + name + "\"" : "") + (Json.Int(condition, "amount") > 1 ? " ×" + Json.Int(condition, "amount") : "");
        if (type == "nearParent") return label + " " + number;
        return null;
    }

    // The problem texts of the world awareness part, and the section of the state where they are fixed.
    public static string? WorldProblemSection(string text)
    {
        if (text.StartsWith("the action ", StringComparison.Ordinal) || text.StartsWith("unknown action", StringComparison.Ordinal) ||
            text.StartsWith("send: ", StringComparison.Ordinal) || text.StartsWith("the marker ", StringComparison.Ordinal) ||
            text.StartsWith("sets the marker", StringComparison.Ordinal) || text.StartsWith("tells the word", StringComparison.Ordinal) ||
            text.StartsWith("only the first 31 actions", StringComparison.Ordinal))
            return "actions";
        if (text.StartsWith("waits for the word", StringComparison.Ordinal) || text.StartsWith("looks for the marker", StringComparison.Ordinal))
            return "transitions";
        if (text.StartsWith("flies to the marker", StringComparison.Ordinal) || text.StartsWith("toMarker ", StringComparison.Ordinal))
            return "movement";
        return null;
    }
}
