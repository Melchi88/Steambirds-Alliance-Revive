using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Editor;

// When a name changes (a rule, a group of units, a point, a gate...), everything in the script that points to it follows, like the
// rest of the map does in MapRefactor. Without it a rename leaves the script pointing at nothing and the server refuses the map.
internal static class ScriptRefactor
{
    // What the map file calls a name of the map, as the script sees it.
    public static ScriptName? FromMapName(NameKind kind) => kind switch
    {
        NameKind.UnitType => ScriptName.Type,
        NameKind.Room => ScriptName.Room,
        NameKind.Area => ScriptName.Area,
        NameKind.Line => ScriptName.Line,
        NameKind.Point => ScriptName.Point,
        _ => null
    };

    public static void Rename(JsonObject root, ScriptName kind, string oldName, string newName)
    {
        if (oldName == newName || oldName.Length == 0 || root["script"] is not JsonObject script) return;

        foreach (JsonObject spawn in Json.Objects(Json.ArrOrNull(script, "spawns"))) Replace(spawn, ScriptRefs.SpawnFields, kind, oldName, newName);

        foreach (JsonObject rule in Json.Objects(Json.ArrOrNull(script, "rules")))
        {
            if (kind == ScriptName.Rule && Json.Str(rule, "id") == oldName) rule["id"] = newName;
            if (rule["when"] is JsonObject when) RenameInCondition(when, kind, oldName, newName);
            foreach (JsonObject action in Json.Objects(Json.ArrOrNull(rule, "do")))
            {
                Replace(action, ScriptRefs.ActionFields, kind, oldName, newName);
                if (action["if"] is JsonObject condition) RenameInCondition(condition, kind, oldName, newName);
            }
        }

        if (kind == ScriptName.Rule && Json.Str(script, "completeWhen") == oldName) script["completeWhen"] = newName;

        // speakers: the key is the id of a unit or a group
        if ((kind == ScriptName.Group || kind == ScriptName.Alias) && script["speakers"] is JsonObject speakers && speakers.ContainsKey(oldName) && !speakers.ContainsKey(newName))
            Json.RenameProperty(speakers, oldName, newName);

        foreach (JsonObject step in Json.ObjectProperties(Json.ObjOrNull(script, "steps")).Select(p => p.Value))
        {
            if (kind == ScriptName.Rule) ReplaceInList(step, "done", oldName, newName);
            if (kind == ScriptName.Rule) ReplaceInList(step, "fire", oldName, newName);
            if (kind == ScriptName.Group) ReplaceInList(step, "quiet", oldName, newName);
            if (kind == ScriptName.Group) ReplaceInList(step, "remove", oldName, newName);
            if (kind == ScriptName.Gate) ReplaceInList(step, "open", oldName, newName);
            if (kind == ScriptName.Checkpoint && Json.Str(step, "checkpoint") == oldName) step["checkpoint"] = newName;
        }
    }

    private static void RenameInCondition(JsonObject condition, ScriptName kind, string oldName, string newName)
    {
        Replace(condition, ScriptRefs.ConditionFields, kind, oldName, newName);
        foreach (string key in new[] { "any", "all" })
        {
            foreach (JsonObject inner in Json.Objects(Json.ArrOrNull(condition, key))) RenameInCondition(inner, kind, oldName, newName);
        }
        if (condition["not"] is JsonObject not) RenameInCondition(not, kind, oldName, newName);
    }

    private static void Replace(JsonObject target, ScriptRefs.Field[] fields, ScriptName kind, string oldName, string newName)
    {
        foreach (ScriptRefs.Field field in fields)
        {
            if (!field.Kinds.Contains(kind)) continue;
            if (Json.AsString(ScriptJson.Get(target, field.Path)) == oldName) ScriptJson.Set(target, field.Path, newName);
        }
    }

    private static void ReplaceInList(JsonObject step, string key, string oldName, string newName)
    {
        if (step[key] is not JsonArray list) return;
        for (int i = 0; i < list.Count; i++)
        {
            if (Json.AsString(list[i]) == oldName) list[i] = newName;
        }
    }

    // True when some other spawn still uses the name as its group or its id: renaming one spawn's group must not drag the others' references along.
    public static bool UsedByAnotherSpawn(JsonObject root, JsonObject spawn, string key, string name)
    {
        return Json.Objects(Json.ArrOrNull(Json.ObjOrNull(root, "script"), "spawns"))
            .Any(other => !ReferenceEquals(other, spawn) && Json.Str(other, key) == name);
    }
}
