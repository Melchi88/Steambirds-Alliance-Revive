using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: reading, normalizing and describing summon lines.
internal static partial class AiFields
{
    // ------------------------------------------------------------------ summon lines

    // The keys of the single summon line a state keeps in itself ("summon", "summonCount"...).
    public static readonly string[] SingleSummonKeys =
        { "summon", "summonAi", "summonRole", "summonPlace", "summonCount", "summonEvery", "summonKeepTimer", "summonMax", "summonDistance", "summonAngle", "summonFacing", "summonTurn", "summonOn" };

    // A line of a "summons" list summons something: a unit (or a summoned piece of the formation, which names one) and an amount.
    private static bool LineLive(JsonObject data) =>
        (Json.Str(data, "unit").Length > 0 || AiSummonEntry.IsMemberPlace(LinePlaceOf(data))) && LineCount(data) > 0;

    private static int LineCount(JsonObject data) => data["count"] == null ? 1 : Json.Int(data, "count", 1);

    private static bool LineRepeats(JsonObject data) =>
        LineLive(data) && !Json.Str(data, "on").Equals("corner", StringComparison.OrdinalIgnoreCase);

    private static string LinePlaceOf(JsonObject data)
    {
        string place = Json.Str(data, "place").Trim().ToLowerInvariant();
        return place.Length == 0 ? "behind" : place;
    }

    // Places that spread the units at a distance: every place but here, a formation point and a formation piece.
    private static bool LineSpreads(JsonObject data)
    {
        string place = LinePlaceOf(data);
        return !place.StartsWith("point:", StringComparison.Ordinal) && !AiSummonEntry.IsHere(place) && !AiSummonEntry.IsMemberPlace(place);
    }

    // The id of a place picked from the labeled list ("ring  (evenly on a circle)" is "ring").
    private static string PlaceIdOf(string value)
    {
        string id = value.Trim();
        int label = id.IndexOf("  (", StringComparison.Ordinal);
        if (label > 0 && id.EndsWith(")", StringComparison.Ordinal)) id = id.Substring(0, label).Trim();
        return id;
    }

    // Choosing a summoned piece of the formation as the place fills what the line leaves empty from that piece: unit, AI and role.
    private static void FillFromMember(JsonObject line, string place, FormationFile? formation)
    {
        if (!AiSummonEntry.IsMemberPlace(place) || formation == null) return;
        string id = place.Substring(AiSummonEntry.MemberPrefix.Length).Trim();
        FormationMember? member = formation.Members.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (member == null) return;
        if (Json.Str(line, "unit").Length == 0 && member.Unit.Length > 0) line["unit"] = member.Unit;
        if (Json.Str(line, "role").Trim().Length == 0) line["role"] = member.Role.Length > 0 ? member.Role : member.Id;
        if (Json.Str(line, "ai").Length == 0 && member.Ai.Length > 0) line["ai"] = member.Ai;
    }

    // Writes every key of a summon line, in the order and with the values the Formation tab wrote: a line edited here and a line
    // edited there are the same file.
    public static void NormalizeSummonLine(JsonObject line)
    {
        line["unit"] = Json.Str(line, "unit");
        line["ai"] = Json.Str(line, "ai");
        line["role"] = Json.Str(line, "role").Trim();
        string place = Json.Str(line, "place").Trim();
        line["place"] = place.Length == 0 ? "behind" : place;
        line["count"] = Json.Int(line, "count", 1);
        if (Json.Str(line, "on").Equals("corner", StringComparison.OrdinalIgnoreCase)) line["on"] = "corner";
        else line.Remove("on");
        line["every"] = Json.Num(line, "every");
        if (Json.Bool(line, "keepTimer")) line["keepTimer"] = true;
        else line.Remove("keepTimer");
        string timer = Json.Str(line, "timer").Trim();
        if (timer.Length > 0) line["timer"] = timer;
        else line.Remove("timer");
        if (Json.Num(line, "delay") > 0) line["delay"] = Json.Num(line, "delay");
        else line.Remove("delay");
        if (Json.Bool(line, "afterGone")) line["afterGone"] = true;
        else line.Remove("afterGone");
        line["max"] = Json.Int(line, "max");
        line["distance"] = Json.Num(line, "distance", 5);
        string facing = Json.Str(line, "facing").Trim().ToLowerInvariant();
        line["angle"] = Json.Num(line, "angle");
        if (Json.Num(line, "gap") > 0) line["gap"] = Json.Num(line, "gap");
        else line.Remove("gap");
        line["facing"] = AiSummonEntry.IsFacing(facing) ? facing : "";
        line["turn"] = Json.Num(line, "turn");
        if (Json.Bool(line, "relative")) line["relative"] = true;
        else line.Remove("relative");
        foreach (string key in new[] { "arcFrom", "arcTo", "within" })
        {
            if (Json.Num(line, key) != 0) line[key] = Json.Num(line, key);
            else line.Remove(key);
        }
    }

    // A new line of a "summons" list: the unit of the first piece of the AI's formation, else none yet.
    public static JsonObject NewSummonLine(FormationFile? formation)
    {
        string unit = formation?.Members.Select(m => m.Unit).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)) ?? "";
        return new JsonObject
        {
            ["unit"] = unit, ["ai"] = "", ["role"] = "", ["place"] = "behind",
            ["count"] = 1, ["every"] = 0, ["max"] = 0, ["distance"] = 5, ["angle"] = 0, ["facing"] = "", ["turn"] = 0
        };
    }

    // True when the state keeps its summons as a list of lines (a state with one line keeps it in its own "summon..." fields).
    public static bool HasSummonList(JsonObject? state) => (Json.ArrOrNull(state, "summons")?.Count ?? 0) > 0;

    // Moves the state's single line into a "summons" list (the list replaces those fields; the runtime reads one or the other),
    // as the Formation tab did. The list is returned, empty when the state summoned nothing.
    public static JsonArray EnsureSummonList(JsonObject state)
    {
        JsonArray? list = Json.ArrOrNull(state, "summons");
        if (list != null && list.Count > 0) return list;
        list = new JsonArray();
        if (Json.Str(state, "summon").Length > 0) list.Add(SingleLineOf(state));
        state["summons"] = list;
        foreach (string key in SingleSummonKeys) state.Remove(key);
        return list;
    }

    // The state's single line (its own "summon..." fields) as a line of a list.
    private static JsonObject SingleLineOf(JsonObject state)
    {
        var line = new JsonObject
        {
            ["unit"] = Json.Str(state, "summon"),
            ["ai"] = Json.Str(state, "summonAi"),
            ["role"] = Json.Str(state, "summonRole"),
            ["place"] = Json.Str(state, "summonPlace").Length == 0 ? "behind" : Json.Str(state, "summonPlace"),
            ["count"] = Json.Int(state, "summonCount", 1),
            ["every"] = Json.Num(state, "summonEvery"),
            ["max"] = Json.Int(state, "summonMax"),
            ["distance"] = Json.Num(state, "summonDistance", 5),
            ["angle"] = Json.Num(state, "summonAngle"),
            ["facing"] = Json.Str(state, "summonFacing"),
            ["turn"] = Json.Num(state, "summonTurn"),
            ["on"] = Json.Str(state, "summonOn")
        };
        if (Json.Bool(state, "summonKeepTimer")) line["keepTimer"] = true;
        return line;
    }

    // The summon lines of a state, to read them (the Formation tab's Summons tab): its list, or its single line as a
    // copy. The state is not changed.
    public static IEnumerable<JsonObject> SummonLinesOf(JsonObject state)
    {
        if (HasSummonList(state)) return Json.Objects(Json.ArrOrNull(state, "summons"));
        return Json.Str(state, "summon").Length > 0 ? new[] { SingleLineOf(state) } : Array.Empty<JsonObject>();
    }

    // "3 x ambassador_cat  [ai]   around  role pod"
    public static string DescribeSummonLine(JsonObject line)
    {
        string unit = Json.Str(line, "unit");
        string place = LinePlaceOf(line);
        if (unit.Length == 0 && !AiSummonEntry.IsMemberPlace(place)) return L.T("(no unit: summons nothing)");
        string ai = Json.Str(line, "ai");
        string role = Json.Str(line, "role");
        bool corner = Json.Str(line, "on").Equals("corner", StringComparison.OrdinalIgnoreCase);
        // The landing point of a thrown unit, by its name alone: lines that differ only in it must read differently.
        string to = Json.Str(line, "to");
        to = to.Substring(to.LastIndexOfAny(new[] { '/', ':' }) + 1);
        return LineCount(line) + " x " + (unit.Length > 0 ? unit : place) + (ai.Length > 0 ? "  [" + ai + "]" : "") + "   " + place +
               (to.Length > 0 ? "   " + L.F("lands at {0}", to) : "") +
               (role.Length > 0 ? "   " + L.T("role") + " " + role : "") +
               (corner ? "   " + L.T("at each corner") : "") +
               (corner ? "" : Json.Str(line, "timer").Length > 0 ? "   " + L.F("shared timer {0}", Json.Str(line, "timer"))
                   : Json.Bool(line, "keepTimer") ? "   " + L.T("keeps its timer") : "") +
               (!corner && Json.Num(line, "delay") > 0 ? "   " + L.F("first after {0}s", Json.Num(line, "delay")) : "") +
               (!corner && Json.Bool(line, "afterGone") ? "   " + L.T("again after the last is gone") : "") +
               (Json.Num(line, "arcFrom") != 0 || Json.Num(line, "arcTo") != 0
                   ? "   " + L.F("player at {0} to {1} degrees", Json.Num(line, "arcFrom"), Json.Num(line, "arcTo")) : "") +
               (Json.Num(line, "within") > 0 ? "   " + L.F("player within {0}", Json.Num(line, "within")) : "");
    }
}
