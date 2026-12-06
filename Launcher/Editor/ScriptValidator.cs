using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// The check of the "script" of a map: the same rules the server applies when it reads the file (MapScript.Validate), found all at once instead
// of the first one, plus warnings for things that probably are not wanted. A map with a script the server refuses is kept as it was
// before, so the editor says it here, while the script is being written. The script of a room is checked by RoomScript instead.
internal static class ScriptValidator
{
    public static List<MapIssue> Check(MapDocument document)
    {
        var issues = new List<MapIssue>();
        JsonNode? node = document.Root["script"];
        if (node == null) return issues;
        if (node is not JsonObject script)
        {
            issues.Add(new MapIssue(IssueLevel.Error, L.T("Script"), L.T("\"script\" must be an object.")));
            return issues;
        }
        new Checker(document, script, issues).Run();
        return issues;
    }

    private sealed class Checker
    {
        private readonly MapDocument document;
        private readonly JsonObject root;
        private readonly JsonObject script;
        private readonly List<MapIssue> issues;
        private readonly Dictionary<ScriptName, HashSet<string>> known = new Dictionary<ScriptName, HashSet<string>>();
        private readonly List<string> stages;

        public Checker(MapDocument document, JsonObject script, List<MapIssue> issues)
        {
            this.document = document;
            this.script = script;
            this.issues = issues;
            root = document.Root;
            var names = new ScriptNamesOfMap(root);
            known[ScriptName.Rule] = Set(names.Rules);
            known[ScriptName.SpawnName] = Set(names.SpawnNames);
            known[ScriptName.Group] = Set(names.Groups);
            known[ScriptName.Alias] = Set(names.Aliases);
            known[ScriptName.Gate] = Set(names.Gates);
            known[ScriptName.Point] = Set(Keys("points"));
            known[ScriptName.PointGroup] = Set(Keys("groups"));
            known[ScriptName.Area] = Set(Keys("areas"));
            known[ScriptName.Line] = Set(Keys("lines"));
            known[ScriptName.Room] = Set(Json.Objects(Json.ArrOrNull(root, "encounters")).Select(r => Json.Str(r, "room")));
            known[ScriptName.Type] = Set(Keys("types"));
            known[ScriptName.Checkpoint] = Set(Json.Objects(Json.ArrOrNull(root, "checkpoints")).Select(c => Json.Str(c, "name")));
            stages = Json.Strings(script["stages"]);
        }

        private static HashSet<string> Set(IEnumerable<string> names) => new HashSet<string>(names.Where(n => n.Length > 0), StringComparer.OrdinalIgnoreCase);

        private IEnumerable<string> Keys(string section) => Json.ObjOrNull(root, section)?.Select(p => p.Key) ?? Enumerable.Empty<string>();

        private void Error(string where, string message) => issues.Add(new MapIssue(IssueLevel.Error, where, message));
        private void Warn(string where, string message) => issues.Add(new MapIssue(IssueLevel.Warning, where, message));

        public void Run()
        {
            Rules();
            Spawns();
            foreach (JsonObject rule in Json.Objects(Json.ArrOrNull(script, "rules"))) Rule(rule);
            Complete();
            Steps();
            Unused();
        }

        // ------------------------------------------------------------------ names

        // A name that must exist: says so when it does not. `kinds` more than one = any of them will do.
        private void Need(string where, string name, params ScriptName[] kinds)
        {
            if (name.Length == 0 || kinds.Any(k => known[k].Contains(name))) return;
            string what = L.T(ScriptRefs.Describe(kinds));
            if (kinds[0] == ScriptName.Group && kinds.Length == 1)
                Error(where, L.F("No spawn makes the group '{0}'.", name));
            else if (kinds[0] == ScriptName.Alias && kinds.Length == 1)
                Error(where, L.F("No spawn has the id '{0}'.", name));
            else
                Error(where, L.F("There is no {0} called '{1}'.", what, name));
        }

        private void NeedFields(string where, JsonObject target, ScriptRefs.Field[] fields)
        {
            foreach (ScriptRefs.Field field in fields)
            {
                // The name, the group and the id of a spawn make names, they do not point to them.
                if (field.Path is "name" or "group" or "id") continue;
                string value = Json.AsString(ScriptJson.Get(target, field.Path));
                if (value.Length == 0) continue;

                // A unit type is the map's (a dungeon) or enemies.json's: only a dungeon that defines its own types can be checked.
                if (field.Kinds[0] == ScriptName.Type)
                {
                    if (document.IsDungeon && known[ScriptName.Type].Count > 0 && !known[ScriptName.Type].Contains(value))
                        Warn(where, L.F("The unit type '{0}' is not one of the types of this map (Units tab).", value));
                    continue;
                }
                Need(where, value, field.Kinds);
            }
        }

        // ------------------------------------------------------------------ rules and spawns

        private void Rules()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonObject rule in Json.Objects(Json.ArrOrNull(script, "rules")))
            {
                string id = Json.Str(rule, "id");
                if (id.Length == 0) Error(L.T("Rules"), L.T("A rule has no id."));
                else if (!seen.Add(id)) Error(L.F("Rule {0}", id), L.T("Two rules have the same id."));
            }
        }

        private void Spawns()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var made = ActionsOf().Select(a => Json.Str(a, "spawn")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (JsonObject spawn in Json.Objects(Json.ArrOrNull(script, "spawns")))
            {
                string name = Json.Str(spawn, "name");
                string label = name.Length > 0 ? name : Json.Str(spawn, "group").Length > 0 ? Json.Str(spawn, "group") : Json.Str(spawn, "type");
                string where = L.F("Spawn {0}", label.Length > 0 ? label : "?");

                if (Json.Str(spawn, "type").Length == 0) Error(where, L.T("The spawn has no unit type."));
                if (name.Length > 0 && !names.Add(name)) Error(where, L.F("Two spawns are named '{0}'.", name));
                string id = Json.Str(spawn, "id");
                if (id.Length > 0 && !ids.Add(id)) Warn(where, L.F("Two spawns have the id '{0}': a unit id names one unit.", id));

                int places = (Json.Str(spawn, "point").Length > 0 ? 1 : 0) + (Json.Str(spawn, "points").Length > 0 ? 1 : 0) + (spawn["ellipse"] != null ? 1 : 0);
                if (Json.Str(spawn, "atUnit").Length > 0 && Json.Str(spawn, "point").Length == 0)
                    Error(where, L.T("\"Where it was\" needs a point for the case that unit was never there."));
                if (places == 0) Error(where, L.T("The spawn needs a place: a point, a group of points or a ring."));
                else if (places > 1) Error(where, L.T("Use only one place: a point, a group of points or a ring."));

                string when = Json.Str(spawn, "when", "start");
                if (!when.Equals("start", StringComparison.OrdinalIgnoreCase) && !when.Equals("manual", StringComparison.OrdinalIgnoreCase))
                    Error(where, L.T("\"When\" must be start or manual."));
                else if (when.Equals("manual", StringComparison.OrdinalIgnoreCase) && name.Length > 0 && !made.Contains(name))
                    Warn(where, L.T("The spawn waits for a \"make the units of a spawn\" action and no rule has one for it: it never appears."));

                NeedFields(where, spawn, ScriptRefs.SpawnFields);
            }
        }

        private IEnumerable<JsonObject> ActionsOf() =>
            Json.Objects(Json.ArrOrNull(script, "rules")).SelectMany(r => Json.Objects(Json.ArrOrNull(r, "do")));

        private void Rule(JsonObject rule)
        {
            string where = L.F("Rule {0}", Json.Str(rule, "id").Length > 0 ? Json.Str(rule, "id") : "?");
            if (rule["when"] is JsonObject when) Condition(where, when);
            var actions = Json.Objects(Json.ArrOrNull(rule, "do")).ToList();
            if (actions.Count == 0) Warn(where, L.T("The rule does nothing: it has no actions."));
            for (int i = 0; i < actions.Count; i++) Action(L.F("{0}, action {1}", where, i + 1), actions[i]);
        }

        private void Condition(string where, JsonObject condition)
        {
            NeedFields(where, condition, ScriptRefs.ConditionFields);
            foreach (string key in new[] { "any", "all" })
            {
                foreach (JsonObject inner in Json.Objects(Json.ArrOrNull(condition, key))) Condition(where, inner);
            }
            if (condition["not"] is JsonObject not) Condition(where, not);
        }

        private void Action(string where, JsonObject action)
        {
            if (action["if"] is JsonObject condition) Condition(where, condition);
            NeedFields(where, action, ScriptRefs.ActionFields);

            int verbs = ScriptVerb.All.Count(v => action.ContainsKey(v.Key));
            if (verbs == 0) Warn(where, L.T("The action has nothing to do: choose what it does."));
            else if (verbs > 1) Warn(where, L.T("The action has more than one verb: the server runs only the first one."));

            foreach (ScriptVerb verb in ScriptVerb.All)
            {
                if (!action.ContainsKey(verb.Key) || verb.Main.Kind != ScriptArgKind.Text) continue;
                if (Json.Str(action, verb.Key).Trim().Length == 0)
                    Warn(where, L.F("The \"{0}\" action has no text.", L.T(verb.Label)));
            }

            if (action["stage"] != null)
            {
                int stage = Json.Int(action, "stage");
                if (stage < 0 || stage >= stages.Count) Error(where, L.F("Stage {0} is not in the list of stages (General).", stage));
            }
            if (Json.Num(action, "delay") < 0) Error(where, L.T("The wait cannot be negative."));

            if (Json.Str(action, "say").Length > 0 && Json.Str(action, "by").Length == 0 && Json.Str(action, "byGate").Length == 0 &&
                !known[ScriptName.Alias].Contains("instructor") && !known[ScriptName.Group].Contains("instructor"))
                Warn(where, L.T("The line has no speaker and no unit has the id \"instructor\": nobody says it."));
            if (Json.Str(action, "guide").Length > 0 && Json.Str(action, "who").Length == 0 &&
                !known[ScriptName.Alias].Contains("instructor") && !known[ScriptName.Group].Contains("instructor"))
                Warn(where, L.T("The guide has no unit and no unit has the id \"instructor\": nobody goes."));
        }

        // ------------------------------------------------------------------ the rest of the script

        private void Complete()
        {
            string rule = Json.Str(script, "completeWhen");
            if (rule.Length > 0 && !known[ScriptName.Rule].Contains(rule))
                Error(L.T("General"), L.F("\"Done when\": there is no rule '{0}'.", rule));
        }

        private void Steps()
        {
            foreach ((string key, JsonObject step) in Json.ObjectProperties(Json.ObjOrNull(script, "steps")))
            {
                string where = L.F("Step {0}", key);
                if (!int.TryParse(key, out _)) Error(where, L.T("The name of a step must be a number."));
                string checkpoint = Json.Str(step, "checkpoint");
                if (checkpoint.Length > 0 && !known[ScriptName.Checkpoint].Contains(checkpoint))
                    Error(where, L.F("There is no checkpoint '{0}'.", checkpoint));
                foreach (string name in Json.Strings(step["done"]).Concat(Json.Strings(step["fire"]))) Need(where, name, ScriptName.Rule);
                foreach (string name in Json.Strings(step["open"])) Need(where, name, ScriptName.Gate);
                foreach (string name in Json.Strings(step["quiet"]).Concat(Json.Strings(step["remove"]))) Need(where, name, ScriptName.Group);
            }
        }

        // Things made and never used: a hint that something was left half done.
        private void Unused()
        {
            var usedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonObject rule in Json.Objects(Json.ArrOrNull(script, "rules")))
            {
                foreach (JsonObject action in Json.Objects(Json.ArrOrNull(rule, "do")))
                {
                    foreach (string key in new[] { "wake", "quiet", "remove", "by", "who" }) usedGroups.Add(Json.Str(action, key));
                }
            }
            foreach (JsonObject spawn in Json.Objects(Json.ArrOrNull(script, "spawns")))
            {
                if (!Json.Bool(spawn, "asleep")) continue;
                string group = Json.Str(spawn, "group");
                if (group.Length == 0 || usedGroups.Contains(group)) continue;
                if (Json.Num(spawn, "wakeRadius") > 0) continue;
                Warn(L.F("Spawn {0}", Json.Str(spawn, "name").Length > 0 ? Json.Str(spawn, "name") : group),
                    L.T("The spawn starts asleep, has no wake radius and no rule wakes its group: it never wakes up (unless a player hits it)."));
            }
        }
    }
}

// The few lists of names the check needs, read without an editor around (ScriptNames needs the editor's context).
internal sealed class ScriptNamesOfMap
{
    private readonly JsonObject root;

    public ScriptNamesOfMap(JsonObject root)
    {
        this.root = root;
    }

    private IEnumerable<JsonObject> Spawns => Json.Objects(Json.ArrOrNull(Json.ObjOrNull(root, "script"), "spawns"));

    public IEnumerable<string> Rules => Json.Objects(Json.ArrOrNull(Json.ObjOrNull(root, "script"), "rules")).Select(r => Json.Str(r, "id"));
    public IEnumerable<string> SpawnNames => Spawns.Select(s => Json.Str(s, "name"));
    public IEnumerable<string> Groups => Spawns.Select(s => Json.Str(s, "group"));
    public IEnumerable<string> Aliases => Spawns.Select(s => Json.Str(s, "id"));

    public IEnumerable<string> Gates =>
        Json.Objects(Json.ArrOrNull(root, "gates")).Concat(Json.Objects(Json.ArrOrNull(root, "sideGates"))).Select(g => Json.Str(g, "name"));
}
