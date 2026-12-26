using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SteambirdsShared;

// One thing found in a "clientInfo" section. An error would send the client something it reads wrongly (or nothing); a warning is
// something that works but probably is not what the author meant (the event can never run, or runs over and over).
public sealed record ClientInfoProblem(bool IsError, string Where, string Text)
{
    public override string ToString() => Where.Length > 0 ? Where + ": " + Text : Text;
}

// The checks of a "clientInfo" section. The server refuses a map file (or world.json section) with errors and the map editor shows
// both errors and warnings, so the two cannot disagree.
public static class ClientInfoRules
{
    [ThreadStatic] private static Func<string, bool>? points;

    public const int MaxEvents = 400;
    public const int MaxDepth = 8;
    public const int MaxReactions = 40;

    // The first error as text, or null. What the server checks when it reads the map.
    public static string? FirstError(ClientInfoFile? info, Func<string, bool>? hasPoint = null)
    {
        ClientInfoProblem? error = Check(info, hasPoint).FirstOrDefault(p => p.IsError);
        return error?.ToString();
    }

    // hasPoint says whether the map has a point of that name (null: the place has no named points, as the open world).
    public static List<ClientInfoProblem> Check(ClientInfoFile? info, Func<string, bool>? hasPoint = null)
    {
        points = hasPoint;
        var problems = new List<ClientInfoProblem>();
        if (info == null) return problems;

        if (info.Mode.Length > 0 && !string.Equals(info.Mode, ClientInfoFile.ModeAdd, StringComparison.OrdinalIgnoreCase) && !info.Replaces)
            problems.Add(new ClientInfoProblem(true, "mode", Msg.F("\"{0}\" is not a mode: use \"add\" or \"replace\"", info.Mode)));

        List<ClientEventFile> events = info.Events ?? new List<ClientEventFile>();
        if (events.Count > MaxEvents)
            problems.Add(new ClientInfoProblem(true, "events", Msg.F("there are {0} events; the most one place can have is {1}", events.Count, MaxEvents)));

        var onceKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (ClientEventFile e in events)
            if (!string.IsNullOrWhiteSpace(e.OnceKey)) onceKeys.Add(e.OnceKey);

        for (int i = 0; i < events.Count && i < MaxEvents; i++)
            CheckEvent(problems, events[i], "event " + (i + 1), info, onceKeys);

        foreach (string key in info.PersistentKeys ?? new List<string>())
        {
            if (string.IsNullOrWhiteSpace(key)) problems.Add(new ClientInfoProblem(true, "persistentKeys", Msg.T("a key is empty")));
            else if (!onceKeys.Contains(key) && info.Replaces)
                problems.Add(new ClientInfoProblem(false, "persistentKeys", Msg.F("no event uses the once-key '{0}'", key)));
        }
        return problems;
    }

    private static void CheckEvent(List<ClientInfoProblem> into, ClientEventFile e, string where, ClientInfoFile info, HashSet<string> onceKeys)
    {
        string trigger = (e.Trigger ?? "").Trim();
        if (trigger.Length == 0)
        {
            into.Add(new ClientInfoProblem(true, where, Msg.T("has no trigger")));
            trigger = "";
        }
        else
        {
            where += " (" + trigger + ")";
            if (LooksTimed(trigger) && !ClientInfoCatalog.IsTimed(trigger, out _, out _))
            {
                // ClientEventManager.ParseAndPrepareTimedTriggers hands every trigger that starts with repeatEvery / each / onceAfter / after to
                // int.Parse(text after the first "_"): a name without that number throws and the client sets up none of the events.
                into.Add(new ClientInfoProblem(true, where, Msg.T("starts like a timer but is not repeatEvery_N or onceAfter_N with N a whole number above 0 (the client stops reading the events of the place on it); use another name")));
            }
            else if (!ClientInfoCatalog.IsKnown(trigger, out _))
            {
                into.Add(new ClientInfoProblem(false, where, Msg.T("the client never raises this trigger as far as we know, so the event may never run")));
            }
        }

        if (e.WaitSeconds < 0) into.Add(new ClientInfoProblem(true, where, Msg.T("the wait cannot be negative")));
        else if (e.WaitSeconds > 0 && string.IsNullOrWhiteSpace(e.WaitKey))
            into.Add(new ClientInfoProblem(false, where, Msg.F("waits {0} s but has no wait key, so every event without a key shares the same wait", e.WaitSeconds)));
        else if (e.WaitSeconds == 0 && !string.IsNullOrWhiteSpace(e.WaitKey))
            into.Add(new ClientInfoProblem(false, where, Msg.T("has a wait key but no seconds, so it does not wait")));

        ClientInfoTriggerFacts facts = ClientInfoTriggerFacts.Of(trigger);
        if (e.When != null) CheckCondition(into, e.When, where, facts, info, onceKeys, 1);

        List<ClientReactionFile> reactions = e.Do ?? new List<ClientReactionFile>();
        if (reactions.Count == 0) into.Add(new ClientInfoProblem(false, where, Msg.T("has no reactions, so nothing happens")));
        if (reactions.Count > MaxReactions) into.Add(new ClientInfoProblem(true, where, Msg.F("has {0} reactions; the most is {1}", reactions.Count, MaxReactions)));
        bool repeats = !facts.Once && string.IsNullOrWhiteSpace(e.OnceKey) && (e.WaitSeconds <= 0 || string.IsNullOrWhiteSpace(e.WaitKey)) && !UsesOnceKeyCondition(e.When);
        for (int i = 0; i < reactions.Count && i < MaxReactions; i++)
            CheckReaction(into, reactions[i], where + ", reaction " + (i + 1), facts, repeats);
    }

    // The client's test is on the whole trigger name (StartsWith), not on the part before the "_".
    private static bool LooksTimed(string trigger) =>
        trigger.StartsWith("repeatEvery", StringComparison.Ordinal) || trigger.StartsWith("each", StringComparison.Ordinal) ||
        trigger.StartsWith("onceAfter", StringComparison.Ordinal) || trigger.StartsWith("after", StringComparison.Ordinal);

    private static bool UsesOnceKeyCondition(ClientConditionFile? c)
    {
        if (c == null) return false;
        ClientConditionInfo? info = ClientInfoCatalog.ConditionOf(c.Code);
        if (info != null && (info.Code == 14 || info.Code == 15)) return true;
        return (c.Sub ?? new List<ClientConditionFile>()).Any(UsesOnceKeyCondition);
    }

    private static void CheckCondition(List<ClientInfoProblem> into, ClientConditionFile c, string where, ClientInfoTriggerFacts facts,
        ClientInfoFile info, HashSet<string> onceKeys, int depth)
    {
        ClientConditionInfo? kind = ClientInfoCatalog.ConditionOf(c.Code);
        if (kind == null)
        {
            into.Add(new ClientInfoProblem(true, where, string.IsNullOrWhiteSpace(c.Code)
                ? Msg.T("a condition has no code")
                : Msg.F("a condition has the code '{0}', which the client does not have", c.Code)));
            return;
        }
        if (depth > MaxDepth)
        {
            into.Add(new ClientInfoProblem(true, where, Msg.F("conditions are nested more than {0} levels deep", MaxDepth)));
            return;
        }
        foreach (float v in new[] { c.Value0, c.Value1, c.Value2 })
            if (float.IsNaN(v) || float.IsInfinity(v))
                into.Add(new ClientInfoProblem(true, where, Msg.F("{0} has a number that is not valid", kind.Name)));

        switch (kind.Code)
        {
            case 8 when Math.Floor(c.Value0) < 1:
                into.Add(new ClientInfoProblem(true, where, Msg.T("TriggerNth needs a number of 1 or more (the client divides by it)")));
                break;
            case 1 or 2 when (c.Sub?.Count ?? 0) == 0:
                into.Add(new ClientInfoProblem(false, where, Msg.F("{0} has no conditions inside, so it is never true", kind.Name)));
                break;
            case 3 when (c.Sub?.Count ?? 0) == 0:
                into.Add(new ClientInfoProblem(false, where, Msg.T("Not has no condition inside, so it is never true")));
                break;
            case 5:
                into.Add(new ClientInfoProblem(false, where, Msg.T("a False condition: this event never runs")));
                break;
            case 12 when !facts.HasPosition:
                into.Add(new ClientInfoProblem(false, where, Msg.T("PlayerPlaneNearby measures from where the trigger happened, and this trigger has no place (it counts from the world origin)")));
                break;
            case 13 or 14 or 15 or 32 or 33 when string.IsNullOrWhiteSpace(c.Name):
                into.Add(new ClientInfoProblem(false, where, Msg.F("{0} needs a name", kind.Name)));
                break;
        }
        if ((kind.Code == 14 || kind.Code == 15) && info.Replaces && !string.IsNullOrWhiteSpace(c.Name) && !onceKeys.Contains(c.Name))
            into.Add(new ClientInfoProblem(false, where, Msg.F("no event of this info uses the once-key '{0}'", c.Name)));

        if (kind.Code == 31) CheckSpot(into, where, kind.Name, c.Point, c.U, c.V, c.Value0 != 0f || c.Value1 != 0f);
        else if (!string.IsNullOrWhiteSpace(c.Point) || c.U.HasValue || c.V.HasValue)
            into.Add(new ClientInfoProblem(false, where, Msg.F("{0} has no spot, so the point or the u and v written here are ignored", kind.Name)));
        if (kind.Code == 31 && c.Value2 <= 0f)
            into.Add(new ClientInfoProblem(false, where, Msg.T("PlayerNearPos has a radius of 0, so the plane is never near")));

        foreach (ClientConditionFile sub in c.Sub ?? new List<ClientConditionFile>())
            CheckCondition(into, sub, where, facts, info, onceKeys, depth + 1);
    }

    private static void CheckReaction(List<ClientInfoProblem> into, ClientReactionFile r, string where, ClientInfoTriggerFacts facts, bool repeats)
    {
        string type = (r.Type ?? "").Trim();
        if (type.Length == 0)
        {
            into.Add(new ClientInfoProblem(true, where, Msg.T("has no type")));
            return;
        }
        where += " (" + type + ")";
        if (!ClientInfoCatalog.IsKnownReaction(type))
        {
            into.Add(new ClientInfoProblem(false, where, Msg.F("the client has no reaction called '{0}'; it is ignored", type)));
            return;
        }
        foreach (float v in new[] { r.F0, r.F1, r.F2, r.Rotation })
            if (float.IsNaN(v) || float.IsInfinity(v))
                into.Add(new ClientInfoProblem(true, where, Msg.T("has a number that is not valid")));

        bool needsText = type.StartsWith("lore_text", StringComparison.Ordinal) || type == "chat" || type == "dialog_hint";
        if (needsText && string.IsNullOrWhiteSpace(r.Parameter))
            into.Add(new ClientInfoProblem(false, where, Msg.T("has no text")));
        switch (type)
        {
            case "show_hint" or "hide_hint":
                if (string.IsNullOrWhiteSpace(r.Parameter)) into.Add(new ClientInfoProblem(false, where, Msg.T("has no hint name")));
                else if (!ClientInfoCatalog.HintNames.Contains(r.Parameter))
                    into.Add(new ClientInfoProblem(false, where, Msg.F("the game's screen only has the hints {0}; '{1}' shows nothing", string.Join(", ", ClientInfoCatalog.HintNames), r.Parameter)));
                break;
            case "dialogue_text":
                if (string.IsNullOrWhiteSpace(r.Asset)) into.Add(new ClientInfoProblem(false, where, Msg.T("has no line: it needs a key of the game's bark texts")));
                break;
            case "conversation":
                if (string.IsNullOrWhiteSpace(r.Asset)) into.Add(new ClientInfoProblem(false, where, Msg.T("has no conversation id")));
                break;
            case "dialog_hint":
                if (!facts.HasUnit) into.Add(new ClientInfoProblem(false, where, Msg.T("needs a trigger that comes with a unit (the bubble goes over it); this trigger has none, so nothing shows")));
                break;
            case "lore_text_relative_pos":
                if (!facts.HasPosition && !facts.Timer)
                    into.Add(new ClientInfoProblem(false, where, Msg.T("this trigger has no place, so the text goes next to the world origin")));
                if (facts.Timer) CheckSpot(into, where, Msg.T("the floor text"), r.Point, r.U, r.V, r.F0 != 0f || r.F1 != 0f);
                else if (!string.IsNullOrWhiteSpace(r.Point) || r.U.HasValue || r.V.HasValue)
                    into.Add(new ClientInfoProblem(false, where, Msg.T("a spot (point, u, v) only works on a timer trigger; here the x and y offsets are from where the trigger happens")));
                break;
        }
        if (type != "lore_text_relative_pos" && (!string.IsNullOrWhiteSpace(r.Point) || r.U.HasValue || r.V.HasValue))
            into.Add(new ClientInfoProblem(false, where, Msg.T("has a spot (point, u, v), which this reaction does not use")));
        if (repeats && RepeatsAnnoy(type))
            into.Add(new ClientInfoProblem(false, where, Msg.T("can run again and again: give the event a once-key, or a wait key with seconds")));
    }

    // A spot written as a point of the map or as u and v; raw world numbers (value0 and value1 or f0 and f1) still work.
    private static void CheckSpot(List<ClientInfoProblem> into, string where, string what, string? point, float? u, float? v, bool hasRaw)
    {
        if (!string.IsNullOrWhiteSpace(point))
        {
            if (points == null)
                into.Add(new ClientInfoProblem(true, where, Msg.F("{0} names the point '{1}', but this place has no named points: write u and v", what, point)));
            else if (!points(point))
                into.Add(new ClientInfoProblem(true, where, Msg.F("{0} names the point '{1}', which the map does not have", what, point)));
        }
        else if (u.HasValue != v.HasValue)
            into.Add(new ClientInfoProblem(true, where, Msg.F("{0} has only one of u and v", what)));
        else if (!u.HasValue && !hasRaw)
            into.Add(new ClientInfoProblem(false, where, Msg.F("{0} has no spot (point, or u and v), so it is at the world origin", what)));
        foreach (float n in new[] { u ?? 0f, v ?? 0f })
            if (float.IsNaN(n) || float.IsInfinity(n)) into.Add(new ClientInfoProblem(true, where, Msg.F("{0} has a spot that is not valid", what)));
    }

    // Reactions that are a nuisance when they run on every trigger. The floor texts are exempt: the client does not make a text that is already there.
    private static bool RepeatsAnnoy(string type) =>
        type is "conversation" or "dialogue_text" or "chat" or "fireworks" or "dialog_hint" or "show_hint" or "lore_text" or "lore_text_higher" or "lore_text_hint" or "lore_text_hint_higher" or "lore_text_territory";
}

// What a trigger comes with (its place, the unit) and whether it can only happen once.
public readonly record struct ClientInfoTriggerFacts(bool HasUnit, bool HasPosition, bool Timer, bool Once)
{
    public static ClientInfoTriggerFacts Of(string trigger)
    {
        // TriggerAtPos0WithLocalPlayer: the world origin as the place, the local pilot's plane as the unit (a speech bubble works).
        if (ClientInfoCatalog.IsTimed(trigger, out bool repeats, out _)) return new ClientInfoTriggerFacts(true, false, true, !repeats);
        if (ClientInfoCatalog.IsKnown(trigger, out ClientTriggerInfo? t) && t != null)
            return new ClientInfoTriggerFacts(t.HasUnit, t.HasPosition, false, t.Name is "welcome" or "tutorial_first_crash" or "tutorial_supercharge_crash");
        return new ClientInfoTriggerFacts(false, false, false, false);
    }
}
