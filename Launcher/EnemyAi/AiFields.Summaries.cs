using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: the one-line summaries of the sections and the texts of the lists.
internal static partial class AiFields
{
    // ------------------------------------------------------------------ section summaries

    public static string SummaryOfState(JsonObject state, bool first)
    {
        var parts = new List<string> { Json.Str(state, "id", "?") };
        if (first) parts.Add(L.T("first state"));
        string events = SummaryOfEvents(state);
        if (events.Length > 0) parts.Add(events);
        return string.Join(" · ", parts);
    }

    // What happens when the state starts ("chat message · heals 0.5"), "" = nothing.
    public static string SummaryOfEvents(JsonObject state)
    {
        var parts = new List<string>();
        if (Json.Str(state, "message").Length > 0) parts.Add(L.T("chat message"));
        if (Json.Str(state, "bark").Length > 0) parts.Add(L.T("speech"));
        if (Json.Str(state, "emote").Length > 0) parts.Add(L.F("icon {0}", Json.Str(state, "emote")));
        if (Json.Bool(state, "selfDestruct")) parts.Add(L.T("blows up"));
        if (Json.Bool(state, "selfDestruct") && Json.Str(state, "blastKills").Length > 0) parts.Add(L.F("blast destroys {0}", Json.Str(state, "blastKills")));
        if (Json.Bool(state, "selfDestruct") && Json.Bool(state, "noDeathGuns")) parts.Add(L.T("no death guns"));
        if (Json.Bool(state, "lockTarget")) parts.Add(L.T("locks on one player"));
        if (Json.Bool(state, "despawn")) parts.Add(L.T("leaves"));
        if (Json.Bool(state, "despawnSummons"))
            parts.Add(Json.Str(state, "despawnSummonsUnit").Length > 0 ? L.F("{0} summons vanish", Json.Str(state, "despawnSummonsUnit")) : L.T("summons vanish"));
        if (Json.Num(state, "heal") > 0) parts.Add(L.F("heals {0}", Json.Num(state, "heal").ToString("0.##", CultureInfo.InvariantCulture)));
        parts.AddRange(CombatSummary(state));
        if (Json.Str(state, "becomes").Length > 0) parts.Add(L.F("becomes {0}", Json.Str(state, "becomes")));
        return string.Join(" · ", parts);
    }

    public static string SummaryOfMovement(JsonObject? values)
    {
        if (values == null) return "";
        string mode = ModeOf(values);
        JsonObject? move = Json.ObjOrNull(values, "move");
        string text = mode == "builtin" && Json.Str(move, "builtin").Length > 0 ? mode + " " + Json.Str(move, "builtin") : mode;
        if (move != null && move["speed"] != null) text += " · " + L.F("speed {0}", Json.Num(move, "speed").ToString("0.##", CultureInfo.InvariantCulture));
        return text;
    }

    public static string SummaryOfWeapons(JsonObject? values)
    {
        if (values == null) return "";
        if (!FireOn(values)) return L.T("does not shoot");
        JsonObject? fire = Json.ObjOrNull(values, "fire");
        var parts = new List<string> { Json.Bool(fire, "always") ? L.T("always shoots") : L.T("shoots") };
        List<int> guns = Json.Ints(fire?["guns"]).ToList();
        parts.Add(guns.Count == 0 ? L.T("all guns") : L.F("guns {0}", string.Join(" ", guns.Select(g => "#" + g))));
        if (Json.Bool(fire, "oneAtATime")) parts.Add(L.T("one at a time"));
        if (Json.Bool(fire, "sweep")) parts.Add(L.T("sweep"));
        if (fire != null && fire["rateMult"] != null && Math.Abs(Json.Num(fire, "rateMult", 1) - 1) > 1e-6)
            parts.Add(L.F("rate x{0}", Json.Num(fire, "rateMult", 1).ToString("0.##", CultureInfo.InvariantCulture)));
        if (Json.Bool(fire, "reload")) parts.Add(L.T("reloads on start"));
        List<int> dots = Json.Ints(fire?["tracerGuns"]).ToList();
        if (dots.Count > 0) parts.Add(L.F("dots from {0}", string.Join(" ", dots.Select(g => "#" + g))));
        List<int> plain = Json.Ints(fire?["harmlessGuns"]).ToList();
        if (plain.Count > 0) parts.Add(L.F("harmless shots from {0}", string.Join(" ", plain.Select(g => "#" + g))));
        if (Json.Int(fire, "burst") > 0) parts.Add(L.F("bursts of {0}", Json.Int(fire, "burst")));
        parts.AddRange(ShotSummary(fire));
        if (Json.Num(Json.ObjOrNull(values, "contact"), "explodeRadius") > 0) parts.Add(L.T("explodes on contact"));
        return string.Join(" · ", parts);
    }

    public static string SummaryOfSummons(JsonObject state)
    {
        JsonArray? list = Json.ArrOrNull(state, "summons");
        if (list != null && list.Count > 0)
            return list.Count == 1 && list[0] is JsonObject only ? DescribeSummonLine(only) : L.F("{0} lines", list.Count);
        string unit = Json.Str(state, "summon");
        if (unit.Length == 0) return L.T("none");
        int count = state["summonCount"] == null ? 1 : Json.Int(state, "summonCount", 1);
        if (count <= 0) return L.T("none");
        string place = Json.Str(state, "summonPlace").Trim();
        string text = count + " x " + unit + "   " + (place.Length == 0 ? "behind" : place);
        if (!Json.Str(state, "summonOn").Equals("corner", StringComparison.OrdinalIgnoreCase) && Json.Bool(state, "summonKeepTimer"))
            text += "   " + L.T("keeps its timer");
        return text;
    }

    public static string SummaryOfLook(JsonObject state)
    {
        var parts = new List<string>();
        if (Json.Str(state, "effect").Length > 0) parts.Add(L.F("effect {0}", Json.Str(state, "effect")));
        else if (Json.Bool(state, "clearEffect")) parts.Add(L.T("takes the effect off"));
        if (Json.Str(state, "effect2").Length > 0) parts.Add(L.F("second effect {0}", Json.Str(state, "effect2")));
        if (Json.Str(state, "warning").Length > 0) parts.Add(L.F("warning {0}", Json.Str(state, "warning")));
        if (Json.Str(state, "homing").Length > 0) parts.Add(L.F("homing {0}", Json.Str(state, "homing")));
        if (Json.Str(state, "trail").Length > 0) parts.Add(L.F("engine trail {0}", Json.Str(state, "trail")));
        parts.AddRange(VisualSummary(state));
        return parts.Count == 0 ? L.T("keeps its look") : string.Join(" · ", parts);
    }

    public static string SummaryOfShield(JsonObject state)
    {
        if (!Json.Bool(state, "shield")) return L.T("off");
        double seconds = Json.Num(state, "shieldSeconds");
        string effect = Json.Str(state, "shieldEffect");
        return L.T("on") + " · " + (seconds > 0 ? L.F("{0} s", seconds.ToString("0.##", CultureInfo.InvariantCulture)) : L.T("whole state")) + " · " +
               (effect.Length > 0 ? effect : L.T("no bubble"));
    }

    public static string SummaryOfTransitions(JsonObject state)
    {
        int count = Json.ArrOrNull(state, "transitions")?.Count ?? 0;
        return WaysOut(count);
    }

    private static string WaysOut(int count) => count == 0 ? L.T("no way out") : count == 1 ? L.T("1 way out") : L.F("{0} ways out", count);

    // ------------------------------------------------------------------ list texts

    // One row of the list of states, in columns (tab stops): a star on the first state, the name, a mark on the state the simulator
    // runs, what it acts like (the move mode or the behavior), what it adds (summons, shield, effect) and its ways out. A behavior of
    // this AI is shown by its name, without the "<id of the AI>_" its id starts with (embeddedPrefix).
    public static string DescribeState(JsonObject state, bool first, bool running, string embeddedPrefix = "")
    {
        string id = Json.Str(state, "id", "?");
        string behavior = Json.Str(state, "behavior");
        if (embeddedPrefix.Length > 0 && behavior.Length > embeddedPrefix.Length && behavior.StartsWith(embeddedPrefix, StringComparison.OrdinalIgnoreCase))
            behavior = behavior.Substring(embeddedPrefix.Length);
        string what = behavior.Length > 0 ? behavior : ModeOf(state);
        var extras = new List<string>();
        if (Json.Str(state, "summon").Length > 0 || HasSummonList(state)) extras.Add(L.T("summons"));
        if (Json.Bool(state, "shield")) extras.Add(L.T("shield"));
        if (Json.Str(state, "effect").Length > 0) extras.Add(L.T("effect"));
        int transitions = Json.ArrOrNull(state, "transitions")?.Count ?? 0;
        return (first ? "\u2605 " : "     ") + id + (running ? "  \u25B6" : "") + "\t" + what + "\t" + string.Join(" ", extras) + "\t" + WaysOut(transitions);
    }

    // "1 x bombbarrelboom  [new_bombbarrelboom_ai]   here"
    public static string DescribeDeathSummon(JsonObject line)
    {
        string unit = Json.Str(line, "unit");
        if (unit.Length == 0) return L.T("(no unit: leaves nothing)");
        string ai = Json.Str(line, "ai");
        return Json.Int(line, "count", 1) + " x " + unit + (ai.Length > 0 ? "  [" + ai + "]" : "") + "   " + DeathPlaceOf(line);
    }

    public static string DescribeTransition(JsonObject transition)
    {
        string to = WayTarget(transition);
        return "→ " + to + "   " + L.T("when") + " " + DescribeWhen(transition);
    }

    // The conditions of a transition in words ("player within 12 and time in the state 3"), "always" for none.
    public static string DescribeWhen(JsonObject transition)
    {
        List<JsonObject> conditions = Json.Objects(Json.ArrOrNull(transition, "when")).ToList();
        return conditions.Count == 0 ? L.T("always") : string.Join(" " + L.T("and") + " ", conditions.Select(DescribeCondition));
    }

    public static string DescribeCondition(JsonObject condition)
    {
        string type = Json.Str(condition, "type", "always");
        AiOption? option = AiCatalog.ConditionTypes.FirstOrDefault(o => o.Id == type);
        string label = option == null ? type : L.T(option.Label);
        string text = label;
        if (DescribeWorldCondition(condition, label) is { } worldText) text = worldText;
        else if (type is "summonerInState" or "summonInState" or "visited")
        {
            string wanted = Json.Str(condition, "state").Trim();
            text += " " + (wanted.Length == 0 ? "?" : "\"" + wanted + "\"");
        }
        else if (type == "signaled")
        {
            string word = Json.Str(condition, "signal").Trim();
            text += " " + (word.Length == 0 ? "?" : "\"" + word + "\"");
        }
        else if (type is "damageTaken" or "damageTakenPoints" or "playerInArc" or "playersNear")
        {
            text += DescribeCombatCondition(type, condition);
        }
        else if (type != "always" && type != "hasTarget" && type != "hitInState" && type != "summonerDead" && type != "routeDone")
        {
            text += " " + Json.Num(condition, "value").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (type == "timeInState" && Json.Has(condition, "max"))
                text += "–" + Json.Num(condition, "max").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
        text += SummonFilter(type, Json.Str(condition, "unit"), Json.Str(condition, "role"));
        return Json.Bool(condition, "not") ? L.T("not") + " (" + text + ")" : text;
    }

    // The kind a count of summons is limited to, written after the condition: the unit (summonsAtMost, siblingsAtMost, siblingWithin) and
    // the role (summonsAtMost only), as the runtime reads them. "" for every other condition.
    public static string SummonFilter(string type, string? unit, string? role)
    {
        if (type is not ("summonsAtMost" or "siblingsAtMost" or "siblingWithin")) return "";
        string text = string.IsNullOrWhiteSpace(unit) ? "" : " \"" + unit.Trim() + "\"";
        return type != "summonsAtMost" || string.IsNullOrEmpty(role) ? text : text + " (" + L.T("role") + " \"" + role + "\")";
    }
}
