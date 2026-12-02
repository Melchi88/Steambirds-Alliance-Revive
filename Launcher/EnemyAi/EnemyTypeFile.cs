using System.Text;
using System.Text.Json;

namespace SteambirdsLauncher.EnemyAi;

// Reads and writes one entry of the "types" object in enemies.json without touching the comments in the rest of the file.
internal static class EnemyTypeFile
{
    public sealed class Row
    {
        public string Id = "";
        public string Name = "";
        public string Template = "auto:weak";
        public string Ai = "";
        public string DeathUnit = "";
        public bool Boss;
    }

    public static string Path => System.IO.Path.Combine(Core.LauncherPaths.ServerFolder, "enemies.json");

    public static List<Row> Read()
    {
        var list = new List<Row>();
        if (!File.Exists(Path)) return list;
        using JsonDocument doc = JsonDocument.Parse(Core.TextFiles.ReadShared(Path), new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        if (!doc.RootElement.TryGetProperty("types", out JsonElement types) || types.ValueKind != JsonValueKind.Object) return list;
        foreach (JsonProperty prop in types.EnumerateObject())
        {
            JsonElement value = prop.Value;
            list.Add(new Row
            {
                Id = prop.Name,
                Name = Text(value, "name"),
                Template = Text(value, "template").Length == 0 ? "auto:weak" : Text(value, "template"),
                Ai = Text(value, "ai"),
                DeathUnit = Text(value, "deathUnit"),
                Boss = value.TryGetProperty("boss", out JsonElement boss) && boss.ValueKind == JsonValueKind.True
            });
        }
        list.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    // Saves one type. A type that is already in the file keeps every field the form does not show (behavior, health, effects, formation,
    // death sequence...) and its comments: only name, template, ai, boss and deathUnit are changed in place.
    public static void Save(Row row)
    {
        string text = Core.TextFiles.ReadKeepingBom(Path, out bool bom);
        if (!TryObject(text, "types", out int start, out int end))
            throw new FormatException("enemies.json has no types object.");
        string body = text.Substring(start, end - start);
        if (TryProperty(body, row.Id, out _, out int valueStart, out int valueEnd))
            body = body.Substring(0, valueStart) + Merge(body.Substring(valueStart, valueEnd - valueStart), row) + body.Substring(valueEnd);
        else
        {
            int close = body.LastIndexOf('}');
            int lastEnd = LastValueEnd(body);
            string raw = Merge("{ }", row);
            string entry = "\"" + Escape(row.Id) + "\": " + raw;
            // Added after the last type (ahead of a comment on its line), or inside an empty "types".
            body = lastEnd >= 0
                ? body.Substring(0, lastEnd) + ",\r\n    " + entry + body.Substring(lastEnd)
                : body.Substring(0, close).TrimEnd() + "\r\n    " + entry + "\r\n  " + body.Substring(close);
        }
        Core.TextFiles.WriteAtomic(Path, text.Substring(0, start) + body + text.Substring(end), bom);
    }

    public static void Delete(string id)
    {
        string text = Core.TextFiles.ReadKeepingBom(Path, out bool bom);
        if (!TryObject(text, "types", out int start, out int end)) return;
        string body = text.Substring(start, end - start);
        if (!TryProperty(body, id, out int keyStart, out _, out int valueEnd)) return;
        int cut = keyStart;
        while (cut > 0 && (body[cut - 1] == ' ' || body[cut - 1] == '\t')) cut--;
        if (cut > 0 && body[cut - 1] == '\n') cut--;
        if (cut > 0 && body[cut - 1] == '\r') cut--;
        int after = valueEnd;
        while (after < body.Length && (body[after] == ' ' || body[after] == '\t')) after++;
        if (after < body.Length && body[after] == ',') after++;
        // A note at the end of the line goes with the type.
        int note = after;
        while (note < body.Length && (body[note] == ' ' || body[note] == '\t')) note++;
        if (note + 1 < body.Length && body[note] == '/' && body[note + 1] == '/')
        {
            while (note < body.Length && body[note] != '\n' && body[note] != '\r') note++;
            after = note;
        }
        body = body.Substring(0, cut) + body.Substring(after);
        Core.TextFiles.WriteAtomic(Path, text.Substring(0, start) + body + text.Substring(end), bom);
    }

    // Sets the AI of one enemy type without changing the rest of enemies.json or removing comments.
    // A formation and an AI are alternatives, so setting an AI turns the type's formation field off.
    public static void SetAi(string id, string ai)
    {
        string text = Core.TextFiles.ReadKeepingBom(Path, out bool bom);
        if (!TryObject(text, "types", out int start, out int end))
            throw new FormatException("enemies.json has no types object.");
        string body = text.Substring(start, end - start);
        if (!TryProperty(body, id, out _, out int valueStart, out int valueEnd))
            throw new FormatException("enemies.json has no type \"" + id + "\".");

        string typeObject = body.Substring(valueStart, valueEnd - valueStart);
        typeObject = SetProperty(typeObject, "ai", Quote(ai), true);
        typeObject = RemoveProperty(typeObject, "formation");
        body = body.Substring(0, valueStart) + typeObject + body.Substring(valueEnd);
        Core.TextFiles.WriteAtomic(Path, text.Substring(0, start) + body + text.Substring(end), bom);
    }

    // The type object with the five fields of the form set (the rest of the object is kept as it is). Name and template are always
    // written; ai, boss and deathUnit only when they have a value or the object already has the field (so a cleared one is reset).
    private static string Merge(string typeObject, Row row)
    {
        string text = SetProperty(typeObject, "name", Quote(row.Name.Length == 0 ? row.Id : row.Name), true);
        text = SetProperty(text, "template", Quote(row.Template.Length == 0 ? "auto:weak" : row.Template), true);
        text = SetProperty(text, "ai", Quote(row.Ai), row.Ai.Length > 0);
        text = SetProperty(text, "boss", row.Boss ? "true" : "false", row.Boss);
        text = SetProperty(text, "deathUnit", Quote(row.DeathUnit), row.DeathUnit.Length > 0);
        return text;
    }

    private static string Quote(string text) => "\"" + Escape(text) + "\"";

    private static string RemoveProperty(string objectText, string key)
    {
        if (!TryProperty(objectText, key, out int keyStart, out _, out int valueEnd))
            return objectText;
        int cut = keyStart;
        while (cut > 0 && (objectText[cut - 1] == ' ' || objectText[cut - 1] == '\t')) cut--;
        if (cut > 0 && objectText[cut - 1] == '\n') cut--;
        if (cut > 0 && objectText[cut - 1] == '\r') cut--;

        int after = valueEnd;
        while (after < objectText.Length && (objectText[after] == ' ' || objectText[after] == '\t')) after++;
        if (after < objectText.Length && objectText[after] == ',') after++;
        int note = after;
        while (note < objectText.Length && (objectText[note] == ' ' || objectText[note] == '\t')) note++;
        if (note + 1 < objectText.Length && objectText[note] == '/' && objectText[note + 1] == '/')
        {
            while (note < objectText.Length && objectText[note] != '\n' && objectText[note] != '\r') note++;
            after = note;
        }
        return objectText.Substring(0, cut) + objectText.Substring(after);
    }

    // Sets a field of an object text: in place when the field is there, else added after the last field when addWhenMissing.
    private static string SetProperty(string objectText, string key, string rawValue, bool addWhenMissing)
    {
        if (TryProperty(objectText, key, out _, out int valueStart, out int valueEnd))
            return objectText.Substring(0, valueStart) + rawValue + objectText.Substring(valueEnd);
        if (!addWhenMissing) return objectText;
        int last = LastValueEnd(objectText);
        if (last >= 0) return objectText.Substring(0, last) + ", \"" + key + "\": " + rawValue + objectText.Substring(last);
        int open = objectText.IndexOf('{');
        if (open < 0) return objectText;
        return objectText.Substring(0, open + 1) + " \"" + key + "\": " + rawValue + objectText.Substring(open + 1);
    }

    // Where the last field of an object ends (-1 when it has none): the place to add one, ahead of a comment on that line.
    private static int LastValueEnd(string objectText)
    {
        int i = 0;
        int depth = 0;
        int last = -1;
        while (i < objectText.Length)
        {
            i = SkipTrivia(objectText, i);
            if (i >= objectText.Length) break;
            char c = objectText[i];
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { depth--; i++; continue; }
            if (c == '[') { i = SkipValue(objectText, i); continue; }
            if (c != '"') { i++; continue; }
            int at = i;
            ReadString(objectText, ref i);
            int after = SkipTrivia(objectText, i);
            if (after < objectText.Length && objectText[after] == ':')
            {
                i = SkipValue(objectText, SkipTrivia(objectText, after + 1));
                if (depth == 1) last = i;
            }
            else i = at + 1;
        }
        return last;
    }

    private static string Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

    // The object value of a top-level key. start/end cover the braces.
    private static bool TryObject(string text, string key, out int start, out int end)
    {
        start = end = 0;
        int i = 0;
        int depth = 0;
        while (i < text.Length)
        {
            i = SkipTrivia(text, i);
            if (i >= text.Length) return false;
            char c = text[i];
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { depth--; i++; continue; }
            if (c == '[') { i = SkipValue(text, i); continue; }
            if (c != '"') { i++; continue; }
            int keyAt = i;
            string name = ReadString(text, ref i);
            int after = SkipTrivia(text, i);
            if (depth == 1 && name == key && after < text.Length && text[after] == ':')
            {
                after = SkipTrivia(text, after + 1);
                if (after >= text.Length || text[after] != '{') return false;
                start = after;
                end = SkipValue(text, after);
                return true;
            }
            if (after < text.Length && text[after] == ':') i = SkipValue(text, SkipTrivia(text, after + 1));
            else i = keyAt + 1;
        }
        return false;
    }

    // A property of an object. keyStart is the opening quote of the name. valueStart/valueEnd cover the value.
    private static bool TryProperty(string objectText, string key, out int keyStart, out int valueStart, out int valueEnd)
    {
        keyStart = valueStart = valueEnd = 0;
        int i = 0;
        int depth = 0;
        while (i < objectText.Length)
        {
            i = SkipTrivia(objectText, i);
            if (i >= objectText.Length) return false;
            char c = objectText[i];
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { depth--; i++; continue; }
            if (c == '[') { i = SkipValue(objectText, i); continue; }
            if (c != '"') { i++; continue; }
            int at = i;
            string name = ReadString(objectText, ref i);
            int after = SkipTrivia(objectText, i);
            if (depth == 1 && name.Equals(key, StringComparison.Ordinal) && after < objectText.Length && objectText[after] == ':')
            {
                valueStart = SkipTrivia(objectText, after + 1);
                valueEnd = SkipValue(objectText, valueStart);
                keyStart = at;
                return true;
            }
            if (after < objectText.Length && objectText[after] == ':') i = SkipValue(objectText, SkipTrivia(objectText, after + 1));
            else i = at + 1;
        }
        return false;
    }

    private static int SkipTrivia(string text, int i)
    {
        while (i < text.Length)
        {
            char c = text[i];
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
                i = Math.Min(text.Length, i + 2);
                continue;
            }
            break;
        }
        return i;
    }

    private static string ReadString(string text, ref int i)
    {
        var value = new StringBuilder();
        i++;
        while (i < text.Length)
        {
            char c = text[i++];
            if (c == '\\' && i < text.Length) { value.Append(text[i++]); continue; }
            if (c == '"') break;
            value.Append(c);
        }
        return value.ToString();
    }

    private static int SkipValue(string text, int i)
    {
        if (i >= text.Length) return i;
        char c = text[i];
        if (c == '"') { ReadString(text, ref i); return i; }
        if (c == '{' || c == '[')
        {
            char close = c == '{' ? '}' : ']';
            int depth = 0;
            while (i < text.Length)
            {
                char d = text[i];
                if (d == '"') { ReadString(text, ref i); continue; }
                i++;
                if (d == c) depth++;
                else if (d == close && --depth == 0) return i;
            }
            return i;
        }
        // A number, true, false or null: up to a separator or a comment, without the spaces before it.
        int start = i;
        while (i < text.Length && text[i] != ',' && text[i] != '}' && text[i] != ']' && text[i] != '\n' &&
               !(text[i] == '/' && i + 1 < text.Length && (text[i + 1] == '/' || text[i + 1] == '*'))) i++;
        while (i > start && (text[i - 1] == ' ' || text[i - 1] == '\t' || text[i - 1] == '\r')) i--;
        return i;
    }
}
