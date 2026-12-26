using SteambirdsAi;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.EnemyAi;

// Where a problem of the AI check is in the editor: which state and which section. It reads the place and the text the shared
// check writes (Shared\EnemyAi\AiLibrary*.cs: "brain <id>, state <s>", "brain <id>, death summons", "behavior <id>"...), so the
// shared core does not change; a problem it cannot place opens nothing.
internal static class AiProblemLocator
{
    // Whole = true: a section of the Whole AI page ("about", "unit", "death"); else a state ("" = only the States page) and one of
    // its sections ("state", "behavior", "movement", "weapons", "summons", "look", "transitions"; "" = none).
    public sealed record Place(bool Whole, string State, string Section);

    public static Place? Find(AiProblem problem)
    {
        string where = problem.Where ?? "";
        string text = problem.Text ?? "";
        if (where.StartsWith("behavior ", StringComparison.Ordinal)) return new Place(false, "", MoveOrFire(text));
        if (!where.StartsWith("brain ", StringComparison.Ordinal)) return null;

        if (where.EndsWith(", death summons", StringComparison.Ordinal)) return new Place(true, "", "death");

        int at = where.IndexOf(", state ", StringComparison.Ordinal);
        if (at >= 0)
        {
            string rest = where.Substring(at + ", state ".Length);
            int behavior = rest.IndexOf(" (behavior ", StringComparison.Ordinal);
            string state = behavior >= 0 ? rest.Substring(0, behavior) : rest;
            if (behavior >= 0) return new Place(false, state, "behavior");
            return new Place(false, state, StateSection(text));
        }

        // Problems of the whole AI.
        if (text.StartsWith("killSummonsAfter", StringComparison.Ordinal) || text.StartsWith("deathBark", StringComparison.Ordinal)) return new Place(true, "", "death");
        if (text.StartsWith("firstShotDelay", StringComparison.Ordinal) || text.StartsWith("durationSeconds", StringComparison.Ordinal) ||
            text.StartsWith("loopEffect", StringComparison.Ordinal))
            return new Place(true, "", "unit");
        string quoted = Quoted(text);
        if (text.StartsWith("the state \"", StringComparison.Ordinal) || text.StartsWith("two states are called", StringComparison.Ordinal))
            return new Place(false, quoted, "state");
        return new Place(false, "", "");
    }

    // The place as the list shows it: without the id of the open AI ("state intro", "death summons", "whole AI").
    public static string ShortPlace(AiProblem problem)
    {
        string where = problem.Where ?? "";
        if (!where.StartsWith("brain ", StringComparison.Ordinal)) return where;
        Place? place = Find(problem);
        if (place != null && !place.Whole && place.State.Length > 0) return L.F("state {0}", place.State);
        int comma = where.IndexOf(", ", StringComparison.Ordinal);
        return comma < 0 ? L.T("whole AI") : where.Substring(comma + 2);
    }

    private static string StateSection(string text)
    {
        if (text.StartsWith("a transition goes to", StringComparison.Ordinal) || text.StartsWith("unknown condition", StringComparison.Ordinal) ||
            text.StartsWith("condition ", StringComparison.Ordinal) || text.StartsWith("a random way out", StringComparison.Ordinal) ||
            text.StartsWith("the random way out", StringComparison.Ordinal) || text.StartsWith("a transition has", StringComparison.Ordinal))
            return "transitions";
        // The combat fields of the state form (docs\enemy-ai.md): health, damage, guns fired at once, buffs, reaction time.
        foreach (string key in new[] { "adjustHealth", "setHealth", "damageTaken", "fireNow", "thinkTime", "giveBuff" })
            if (text.StartsWith(key, StringComparison.Ordinal)) return "state";
        if (AiFields.WorldProblemSection(text) is { } worldSection) return worldSection;
        if (text.StartsWith("uses the behavior", StringComparison.Ordinal)) return "behavior";
        if (text.Contains("summon", StringComparison.Ordinal)) return "summons";
        if (text.StartsWith("emote", StringComparison.Ordinal) || text.StartsWith("barkBy", StringComparison.Ordinal) || text.StartsWith("look.", StringComparison.Ordinal)) return "look";
        return MoveOrFire(text);
    }

    private static string MoveOrFire(string text) =>
        text.Contains("fire rate", StringComparison.Ordinal) || text.Contains("of the weapons", StringComparison.Ordinal) ? "weapons" : "movement";

    // The first "..." of the text.
    private static string Quoted(string text)
    {
        int start = text.IndexOf('"');
        int end = start < 0 ? -1 : text.IndexOf('"', start + 1);
        return end > start ? text.Substring(start + 1, end - start - 1) : "";
    }
}
