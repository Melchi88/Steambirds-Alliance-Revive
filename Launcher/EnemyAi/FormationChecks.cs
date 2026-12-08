using SteambirdsAi;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.EnemyAi;

// What the Formation tab's Problems list says about the open formation: things that load fine but will not do what the creator
// likely wants (a leader no map can place, a piece that is never born, an AI or a point that is not there). They are warnings:
// the server reads the file the same way.
internal static class FormationChecks
{
    // Page: where the editor goes when the problem is chosen ("leader", "members", "points"); Index: the row of that list (-1 none).
    public sealed record Finding(string Where, string Text, string Page, int Index);

    public static List<Finding> Check(FormationFile file, AiStore ai)
    {
        var found = new List<Finding>();
        string leaderUnit = file.Leader?.Unit ?? "";
        if (leaderUnit.Length == 0)
            found.Add(new Finding(L.T("Leader"), L.T("The leader has no unit, so no map, biome or dungeon can place this formation."), "leader", -1));
        if (file.LeaderAi.Length > 0 && ai.Find(AiKind.Brain, file.LeaderAi) == null)
            found.Add(new Finding(L.T("Leader"), L.F("The leader's AI \"{0}\" is not in the ai folder.", file.LeaderAi), "leader", -1));

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < file.Members.Count; i++)
        {
            FormationMember member = file.Members[i];
            string where = L.F("Member {0}", member.Id.Length > 0 ? member.Id : (i + 1).ToString());
            if (member.Id.Length > 0 && !ids.Add(member.Id))
                found.Add(new Finding(where, L.F("Another member has the id \"{0}\": links and summon places cannot tell them apart.", member.Id), "members", i));
            if (member.Unit.Length == 0)
                found.Add(new Finding(where, L.T("No unit: this piece is not born."), "members", i));
            string memberAi = member.Ai.Trim();
            if (memberAi.Length > 0 && ai.Find(AiKind.Brain, memberAi) == null)
                found.Add(new Finding(where, L.F("The AI \"{0}\" is not in the ai folder.", memberAi), "members", i));
            FormationPlace place = member.Place ?? new FormationPlace();
            if (!string.Equals(place.Kind, "points", StringComparison.OrdinalIgnoreCase)) continue;
            if (file.Points.Count == 0)
                found.Add(new Finding(where, L.T("It walks the points, but this formation has no points (Points tab)."), "members", i));
            else if (place.Point.Trim().Length > 0 && !file.Points.Any(p => p.Id.Equals(place.Point.Trim(), StringComparison.OrdinalIgnoreCase)))
                found.Add(new Finding(where, L.F("It uses the point \"{0}\", which this formation does not have.", place.Point.Trim()), "members", i));
        }
        return found;
    }
}
