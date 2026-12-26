using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsShared;

namespace SteambirdsLauncher.Editor;

// The "Hints" check of "Check map...": the same rules the server applies when it reads the map (Shared\Maps\ClientInfoRules.cs), so what
// the Hints tab shows and what the log says cannot differ. An error means the server plays the map without its hints.
internal static class ClientInfoValidator
{
    public static List<MapIssue> Check(MapDocument document)
    {
        var issues = new List<MapIssue>();
        JsonNode? node = document.Root["clientInfo"];
        if (node == null) return issues;
        string where = L.T("Hints");
        if (node is not JsonObject section)
        {
            issues.Add(new MapIssue(IssueLevel.Error, where, L.T("\"clientInfo\" must be an object.")));
            return issues;
        }
        try
        {
            var points = new HashSet<string>(Json.ObjectProperties(Json.ObjOrNull(document.Root, "points")).Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
            foreach (ClientInfoProblem problem in ClientInfoRules.Check(ClientInfoFile.Parse(section.ToJsonString()), name => points.Contains(name)))
                issues.Add(new MapIssue(problem.IsError ? IssueLevel.Error : IssueLevel.Warning, where, problem.ToString()));
        }
        catch (JsonException e)
        {
            issues.Add(new MapIssue(IssueLevel.Error, where, L.F("The section cannot be read: {0}", e.Message)));
        }
        return issues;
    }
}
