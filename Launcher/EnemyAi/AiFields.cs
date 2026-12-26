using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// The fields of the AI forms (JsonForm specs) and the texts of the lists. Keys are the names used in the AI files.
internal static partial class AiFields
{
    public static IEnumerable<FieldSpec> Info()
    {
        yield return new FieldSpec("author", "Author", FieldKind.Text) { Help = "Who made it (shown to whoever you share the file with)." };
        yield return new FieldSpec("description", "Description", FieldKind.MultiText) { Help = "What it does, in a few words." };
        yield return new FieldSpec("madeBy", "How it was made", FieldKind.Choice)
        {
            Choices = () => AiCredits.MadeBy.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCredits.LabelOf(id)),
            PlainIds = true,
            // Every file says how it was made: no empty entry that would take it out again.
            AllowEmpty = false,
            Help = "By a person, or with an AI assistant: from a person's description, converted from the original game's files, or in batch and not reviewed."
        };
        yield return new FieldSpec("basedOn", "Based on", FieldKind.Text) { Help = "What it was made from: a video, the wiki, your memory of the game." };
    }

    // The look a state turns on: an effect, homing bullets. The Look section of the editor.
    public static IEnumerable<FieldSpec> Look()
    {
        yield return new FieldSpec("effect", "Visual effect from here on", FieldKind.Effect)
        {
            EmptyText = "(keeps the one it has)",
            Catalog = AssetCatalog.StateEffects,
            Help = "A client effect (statefulEffects, e.g. detectionZone_1) the unit shows from this state on. Click it to see a picture of each one. Empty = keeps the one it has. none = takes off the one it wears."
        };
        yield return new FieldSpec("effect2", "Second visual effect", FieldKind.Effect)
        {
            EmptyText = "(keeps the one it has)",
            Help = "A second client effect, shown together with the first one and with a shield's look: the game has two slots per unit. Empty = keeps the one it has."
        };
        yield return new FieldSpec("clearEffect", "Takes the effect off", FieldKind.Bool)
        {
            Help = "On = this state takes off the visual effects the unit has from an earlier state, the second one too. Gray while Visual effect from here on names one.",
            EnabledWhen = data => Json.Str(data, "effect").Length == 0
        };
        yield return new FieldSpec("warning", "Warning effect", FieldKind.EditableChoice)
        {
            Placeholder = "(none)",
            Choices = () => WarningCircles.Select(c => c.Id),
            ChoiceLabel = WarningLabel,
            PlainIds = true,
            Writer = (data, value) => WritePlaceTo(data, "warning", value),
            DropDownWidth = 480,
            Help = "A short effect of the game (instantEffects) played on the unit when the state starts, and again while it lasts. The list has the striped red circles that warn of a blast; you can type another name. It is only a picture: put it on the state before the one that blows up. Empty = none."
        };
        yield return Number("warningEvery", "Warning again every (s)", 1, 0, 60, 0.05,
            "Seconds between two plays. The red circles last 1 second, so 1 or a little less keeps them on. 0 = only when the state starts. Gray while Warning effect is empty or it plays at each corner.",
            data => WarningUsed(data) && Json.Str(data, "warningOn").Length == 0);
        yield return new FieldSpec("warningOn", "Warning plays again", FieldKind.Choice)
        {
            Placeholder = "(on a timer)",
            Choices = () => AiCatalog.WarningTimes.Select(o => o.Id),
            ChoiceLabel = id => L.T(AiCatalog.WarningTimes.FirstOrDefault(o => o.Id == id)?.Label ?? id),
            AllowEmpty = true,
            PlainIds = true,
            Help = "Empty = every Warning again every seconds. corner = each time the move reaches a corner instead: a path reaches one of its points, a zigzag dash ends or a steps move ends a straight step (Kai's booster sound at each red circle). It always plays when the state starts. Gray while Warning effect is empty.",
            EnabledWhen = WarningUsed
        };
        yield return new FieldSpec("homing", "Homing bullets", FieldKind.Choice)
        {
            Placeholder = "(keeps what the unit has)",
            Choices = () => new[] { "on", "off" },
            AllowEmpty = true,
            Help = "on / off: turns the homing bullets on or off from this state on. Empty = keeps what the unit has."
        };
        yield return new FieldSpec("trail", "Engine trail", FieldKind.Choice)
        {
            Choices = () => new[] { SteambirdsShared.EngineTrails.DarkSmoke, SteambirdsShared.EngineTrails.DarkSmokeSlow },
            ChoiceLabel = id => id == SteambirdsShared.EngineTrails.DarkSmokeSlow ? L.T("Slow engine smoke") : L.T("Engine smoke"),
            AllowEmpty = true,
            EmptyText = "(none)",
            Help = "The engine plume the unit leaves while this state lasts (the purple trail of a dash). Engine smoke is the one on the Rhino. Slow engine smoke is the softer one. Empty plays nothing. Any unit can use either, including one the game does not give smoke of its own. The line under this field says what smoke the open unit already has. It needs Steambirds Quieter 1.35.0 in the game.",
            Note = _ => AiUnitBase.EngineSmokeText()
        };
        foreach (FieldSpec spec in VisualLook()) yield return spec;
    }

    // The striped red circles of the game's instantEffects that warn of a blast, and how far each one reaches (the game's own pictures,
    // measured). Any other name can be typed.
    private static readonly (string Id, string Radius)[] WarningCircles =
    {
        ("dangerCircle_1", "3"), ("dangerCircle_2", "6"), ("dangerCircle_2_1", "6.6"), ("dangerCircle_3", "9"),
        ("dangerRect_1", ""), ("dangerRect_2", ""), ("dangerRect_3", ""),
        ("enemyDashMild", ""), ("enemyDashMedium", ""), ("enemyDashHot", ""), ("enemyDashDeadly", "")
    };

    private static string WarningLabel(string id)
    {
        foreach ((string circle, string radius) in WarningCircles)
        {
            if (circle != id) continue;
            if (id.StartsWith("dangerCircle", StringComparison.Ordinal)) return id + "  (" + L.F("Striped red circle that reaches {0} units", radius) + ")";
            if (id.StartsWith("dangerRect", StringComparison.Ordinal)) return id + "  (" + L.T("Red rectangle ahead of the unit") + ")";
            return id + "  (" + L.T("Booster sound of a sudden dash or turn, no picture") + ")";
        }
        return id;
    }

    private static bool WarningUsed(JsonObject data) => Json.Str(data, "warning").Length > 0;

    private static FieldSpec Number(string key, string label, double def, double min, double max, double step, string help, Func<JsonObject, bool>? enabledWhen = null,
        Func<JsonObject, string>? note = null)
    {
        return new FieldSpec(key, label, FieldKind.Number) { Default = def, Min = min, Max = max, Increment = step, Help = help, EnabledWhen = enabledWhen, Note = note };
    }

    // The note beside a number of "move": it is read from the move object the field lives in, with the default the field shows when the
    // file does not have it.
    private static Func<JsonObject, string> MoveNote(string key, double def, Func<JsonObject, double, string> note)
    {
        return data => note(data, Json.Num(Json.ObjOrNull(data, "move"), key, def));
    }

    // The movement mode of a behavior (or of a state with its own values); an empty one is "orbit", like the file reader.
    private static string ModeOf(JsonObject data)
    {
        string mode = Json.Str(Json.ObjOrNull(data, "move"), "mode");
        return mode.Length > 0 ? mode : "orbit";
    }

    private static string ShapeOf(JsonObject data)
    {
        string shape = Json.Str(Json.ObjOrNull(data, "move"), "shape");
        return shape.Length > 0 ? shape : "square";
    }

    private static bool StepsCustom(JsonObject data) =>
        ModeOf(data) == "steps" && ShapeOf(data).Equals("custom", StringComparison.OrdinalIgnoreCase);

    private static bool OrbitLocked(JsonObject data) => ModeOf(data) == "orbit" && Json.Bool(Json.ObjOrNull(data, "move"), "lock");

    private static bool OrbitCloses(JsonObject data)
    {
        if (!OrbitLocked(data)) return false;
        JsonObject? move = Json.ObjOrNull(data, "move");
        return Json.Num(move, "revolve") > 0 && (Json.Num(move, "closeSeconds") > 0 || Json.Num(move, "closeRate") > 0);
    }

    // Spin is the orbit direction, and the way a shape turns. Grid picks the side itself.
    private static bool StepsOrOrbitSpin(JsonObject data)
    {
        string mode = ModeOf(data);
        if (mode is "orbit" or "orbitLeader" or "arc") return true;
        return mode == "steps" && !ShapeOf(data).Equals("grid", StringComparison.OrdinalIgnoreCase);
    }

    private static bool CourseTurns(JsonObject data) =>
        ModeOf(data) == "course" && Json.Str(Json.ObjOrNull(data, "move"), "side").Length > 0;

    // A movement field is active only for the modes that read it (the list is the "Uses:" of each mode in AiCatalog.MoveModes);
    // for the others it is greyed out.
    // The moves that can sway while they fly (AiRuntime.SwaysAlong).
    private static bool Sways(JsonObject data) =>
        ModeOf(data) is "orbit" or "orbitLeader" or "approach" or "straight" or "wander" or "flee" or "home" or "path";

    private static Func<JsonObject, bool> UsedBy(params string[] modes) => data => modes.Contains(ModeOf(data), StringComparer.Ordinal);

    // Conditions that read the number in "value". The others (always, has a player, summoner's state, a hit since the state started) do not.
    private static bool ConditionReadsValue(JsonObject data)
    {
        string type = Json.Str(data, "type");
        return type is not ("always" or "hasTarget" or "summonerInState" or "summonInState" or "summonerDead" or "hitInState" or "signaled" or "visited" or "routeDone" or "receive");
    }

    // The weapon fields are read only while the unit shoots ("enabled" is on when it is missing, as in the file reader).
    private static bool FireOn(JsonObject data) => Json.Bool(Json.ObjOrNull(data, "fire"), "enabled", true);

    // Always shoots ignores the range: the field that sets when a shot starts goes gray.
    private static bool BurstUsed(JsonObject data) => FireOn(data) && Json.Int(Json.ObjOrNull(data, "fire"), "burst") > 0;

    private static bool RangeUsed(JsonObject data) => FireOn(data) &&
        (!Json.Bool(Json.ObjOrNull(data, "fire"), "always") || Json.Ints(Json.ObjOrNull(data, "fire")?["tracerGuns"]).Any());

    // The length of a turn is only read while the guns take turns.
    private static bool TurnsOn(JsonObject data) => FireOn(data) && Json.Bool(Json.ObjOrNull(data, "fire"), "oneAtATime");

    // A summon line does nothing without a unit, or with amount 0 (the runtime skips that line).
    private static bool SummonLive(JsonObject data)
    {
        if (Json.Str(data, "summon").Length == 0) return false;
        return data["summonCount"] == null || Json.Int(data, "summonCount", 1) > 0;
    }

    private static string SummonPlaceOf(JsonObject data)
    {
        string place = Json.Str(data, "summonPlace").Trim();
        return place.Length == 0 ? "behind" : place;
    }

    private static bool SummonRepeats(JsonObject data)
    {
        if (!SummonLive(data)) return false;
        return !Json.Str(data, "summonOn").Equals("corner", StringComparison.OrdinalIgnoreCase);
    }

    private static bool SummonDistance(JsonObject data)
    {
        if (!SummonLive(data)) return false;
        string place = SummonPlaceOf(data);
        return !place.StartsWith("point:", StringComparison.OrdinalIgnoreCase) && !AiSummonEntry.IsHere(place) && !AiSummonEntry.IsMemberPlace(place);
    }

    // "random  (random spot inside the circle)": the id, then what it does. Formation places say what they are.
    private static string PlaceLabel(string place)
    {
        AiOption? option = AiCatalog.SummonPlace(place);
        string what = option != null ? L.T(option.Label)
            : place.StartsWith("point:", StringComparison.OrdinalIgnoreCase) ? L.T("on a point of a formation")
            : AiSummonEntry.IsMemberPlace(place) ? L.T("in a summoned piece of the leader's formation")
            : "";
        return what.Length == 0 ? place : place + "  (" + what + ")";
    }

    // The place (or another id picked from a labeled list) as it is stored: the id, never the text shown next to it (a label typed
    // over or left in the box).
    private static void WritePlace(JsonObject data, string value) => WritePlaceTo(data, "summonPlace", value);

    private static void WritePlaceTo(JsonObject data, string key, string value)
    {
        string id = value.Trim();
        int label = id.IndexOf("  (", StringComparison.Ordinal);
        if (label > 0 && id.EndsWith(")", StringComparison.Ordinal)) id = id.Substring(0, label).Trim();
        if (id.Length == 0) data.Remove(key);
        else data[key] = id;
    }

    // A death summon line leaves nothing without a unit, or with amount 0 (the file reader skips that line).
    private static bool DeathLineLive(JsonObject data)
    {
        if (Json.Str(data, "unit").Length == 0) return false;
        return data["count"] == null || Json.Int(data, "count", 1) > 0;
    }

    // An empty place of a death summon is "here", the spot where the unit died.
    private static string DeathPlaceOf(JsonObject data)
    {
        string place = Json.Str(data, "place").Trim().ToLowerInvariant();
        return place.Length == 0 ? "here" : place;
    }

    private const string AngleHelp =
        "Where slot 0 of a ring sits, in degrees on the map (0 = up, 90 = right, clockwise). The other slots follow, evenly apart. Gray for every other place, and when this line summons nothing.";

    private const string TurnHelp =
        "Degrees added to Facing, clockwise (90 turns the units to the right of that heading). With a fixed heading on the map it is the heading itself: 0 = up the map, 90 = right, 180 = down. Gray while Facing is the unit's own way, and when this line summons nothing.";

    // "Facing": which way the summoned units point. The stored value is empty for the unit's own way, shown as "default".
    private static FieldSpec FacingField(string key, Func<JsonObject, bool> live) => new FieldSpec(key, "Facing", FieldKind.Choice)
    {
        Choices = () => new[] { "default" }.Concat(AiCatalog.SummonFacings.Where(o => o.Id.Length > 0).Select(o => o.Id)),
        ChoiceLabel = FacingLabel,
        PlainIds = true,
        AllowEmpty = false,
        Reader = data => AiSummonEntry.IsFacing(Json.Str(data, key)) ? Json.Str(data, key).Trim().ToLowerInvariant() : "default",
        Writer = (data, value) =>
        {
            string id = PlaceIdOf(value).ToLowerInvariant();
            if (AiSummonEntry.IsFacing(id)) data[key] = id;
            else data.Remove(key);
        },
        Help = "Which way the summoned units point. default: each unit is born the way its type is (facing the player, or up the map for a fixed pattern). same: the way the summoner points, so a summon flies off in the summoner's direction. away: straight out from the summoner. toward: at the summoner. map: a fixed heading, set by Turn. Gray when this line summons nothing.",
        EnabledWhen = live
    };

    private static string FacingLabel(string id)
    {
        AiOption? option = AiCatalog.SummonFacing(id == "default" ? "" : id);
        return option == null ? id : id + "  (" + L.T(option.Label) + ")";
    }

    private static bool FacingUsesTurn(string facing) => AiSummonEntry.IsFacing(facing);

    private static bool ShieldOn(JsonObject data) => Json.Bool(data, "shield");
}
