using System.Text.Json;

namespace SteambirdsLauncher.Core;

// The default of every host settings file of the server, for the "Reset to defaults" buttons of the Server tab.
//
// The default is the project's own copy of the file (Server\<name>.json, the one the release zip carries in server\defaults\), built
// into the launcher, so it is the same for a build from the project tree, a release install and RecompLauncher, and the server needs not
// be running. A reset keeps a copy of the host's file in server\_backup first, and puts back only the keys a page owns (the comments of
// the host's file stay); a page that edits a whole file (stores.json, dungeons.json, redeem-codes.json) puts the whole file back.
public static class ServerDefaults
{
    private const string ResourcePrefix = "server-defaults/";

    public sealed class Result
    {
        // How many settings (or 1 for a whole file) were different and are now the default; 0 = it already was the default.
        public int Changed { get; init; }
        public string BackupPath { get; init; } = "";
        public string? Error { get; init; }
        public List<string> Keys { get; init; } = new List<string>();
    }

    // The text of the default file, or null when the launcher has none for that name.
    public static string? TextOf(string fileName)
    {
        using Stream? stream = typeof(ServerDefaults).Assembly.GetManifestResourceStream(ResourcePrefix + fileName);
        if (stream == null) return null;
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static bool Has(string fileName) => TextOf(fileName) != null;

    // The default text of one key of a file, or null when the default file does not have it.
    public static string? RawDefault(string fileName, string key)
    {
        string? text = TextOf(fileName);
        if (text == null) return null;
        try
        {
            return JsoncFile.ReadTopLevel(text).FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.RawValue;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Whether two values written in JSON are the same (1 and 1.0 are, whatever the layout).
    public static bool SameJson(string a, string b)
    {
        try
        {
            using JsonDocument left = JsonDocument.Parse(a, JsoncFile.ParseOptions);
            using JsonDocument right = JsonDocument.Parse(b, JsoncFile.ParseOptions);
            return Same(left.RootElement, right.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // The keys of a file (or of one object inside it, objectKey) that the include test accepts and whose value is not the default.
    // A key the host's file lacks is already the default (the server uses its built-in value), so it is not listed.
    public static List<string> Differing(string fileName, Func<string, bool> include, string? objectKey = null)
    {
        return Compare(fileName, include, objectKey, out _, out _).Select(c => c.Key).ToList();
    }

    // Puts the default value back on the keys the include test accepts; the other keys and the comments of the file stay.
    public static Result ResetKeys(string fileName, Func<string, bool> include, string? objectKey = null)
    {
        try
        {
            List<(string Key, string Raw)> differing = Compare(fileName, include, objectKey, out string hostText, out bool hasBom);
            if (differing.Count == 0) return new Result();

            string path = LauncherPaths.ServerFile(fileName);
            string newline = hostText.Contains("\r\n") ? "\r\n" : "\n";
            var changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string key, string raw) in differing) changes[key] = raw.Replace("\r\n", "\n").Replace("\n", newline);

            string backup = Backup(path);
            string result = objectKey == null
                ? JsoncFile.ApplyChanges(hostText, changes, out List<string> missing)
                : JsoncFile.ApplyChangesIn(hostText, objectKey, changes, out missing);
            if (missing.Count > 0)
                return new Result { Error = L.F("{0}: the key(s) {1} are not in the file.", fileName, string.Join(", ", missing)) };
            TextFiles.WriteAtomic(path, result, hasBom);
            return new Result { Changed = differing.Count, BackupPath = backup, Keys = differing.Select(d => d.Key).ToList() };
        }
        catch (Exception e)
        {
            return new Result { Error = e.Message };
        }
    }

    // Whether a file is already the default (same values; comments and layout do not count). A missing file counts as not.
    public static bool IsDefault(string fileName)
    {
        try
        {
            string path = LauncherPaths.ServerFile(fileName);
            string? text = TextOf(fileName);
            if (text == null || !File.Exists(path)) return false;
            using JsonDocument host = JsonDocument.Parse(TextFiles.ReadKeepingBom(path, out _), JsoncFile.ParseOptions);
            using JsonDocument wanted = JsonDocument.Parse(text, JsoncFile.ParseOptions);
            return Same(host.RootElement, wanted.RootElement);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Replaces the whole file with the default one (a copy of the old one is kept first).
    public static Result ResetFile(string fileName)
    {
        try
        {
            string? text = TextOf(fileName);
            if (text == null) return new Result { Error = L.F("The launcher has no default for {0}.", fileName) };
            string path = LauncherPaths.ServerFile(fileName);
            if (File.Exists(path) && IsDefault(fileName)) return new Result();
            string backup = File.Exists(path) ? Backup(path) : "";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            TextFiles.WriteAtomic(path, text, false);
            return new Result { Changed = 1, BackupPath = backup };
        }
        catch (Exception e)
        {
            return new Result { Error = e.Message };
        }
    }

    // server\_backup\<name>.<date>-<time>.before-reset<ext>
    private static string Backup(string path)
    {
        string folder = LauncherPaths.ServerFile("_backup");
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".before-reset" + Path.GetExtension(path));
        File.Copy(path, target, overwrite: true);
        return target;
    }

    private static List<(string Key, string Raw)> Compare(string fileName, Func<string, bool> include, string? objectKey, out string hostText, out bool hasBom)
    {
        hostText = "";
        hasBom = false;
        string? defaultText = TextOf(fileName);
        if (defaultText == null) throw new InvalidOperationException(L.F("The launcher has no default for {0}.", fileName));
        string path = LauncherPaths.ServerFile(fileName);
        if (!File.Exists(path)) throw new FileNotFoundException(L.F("File not found: {0}. The server creates it with the default values the first time it starts.", path));
        hostText = TextFiles.ReadKeepingBom(path, out hasBom);

        List<JsoncProperty> wanted = Properties(defaultText, objectKey);
        List<JsoncProperty> have = Properties(hostText, objectKey);
        var result = new List<(string, string)>();
        foreach (JsoncProperty property in wanted)
        {
            if (!include(property.Key)) continue;
            JsoncProperty? mine = have.FirstOrDefault(h => h.Key.Equals(property.Key, StringComparison.OrdinalIgnoreCase));
            if (mine == null) continue;
            using JsonDocument a = JsonDocument.Parse(mine.RawValue, JsoncFile.ParseOptions);
            using JsonDocument b = JsonDocument.Parse(property.RawValue, JsoncFile.ParseOptions);
            if (!Same(a.RootElement, b.RootElement)) result.Add((mine.Key, property.RawValue.Trim()));
        }
        return result;
    }

    // The top-level properties of a file, or of the object named objectKey inside it.
    private static List<JsoncProperty> Properties(string text, string? objectKey)
    {
        List<JsoncProperty> top = JsoncFile.ReadTopLevel(text);
        if (objectKey == null) return top;
        JsoncProperty? inner = top.FirstOrDefault(p => p.Key.Equals(objectKey, StringComparison.OrdinalIgnoreCase));
        return inner == null || inner.Kind != JsoncKind.Object ? new List<JsoncProperty>() : JsoncFile.ReadTopLevel(inner.RawValue);
    }

    // The same value: numbers by their number (1 and 1.0 are equal), everything else by its content, whatever the layout.
    private static bool Same(JsonElement a, JsonElement b)
    {
        if (a.ValueKind != b.ValueKind) return false;
        switch (a.ValueKind)
        {
            case JsonValueKind.Number:
                return a.TryGetDecimal(out decimal x) && b.TryGetDecimal(out decimal y) ? x == y : a.GetDouble() == b.GetDouble();
            case JsonValueKind.String:
                return a.GetString() == b.GetString();
            case JsonValueKind.Array:
                if (a.GetArrayLength() != b.GetArrayLength()) return false;
                using (JsonElement.ArrayEnumerator left = a.EnumerateArray())
                using (JsonElement.ArrayEnumerator right = b.EnumerateArray())
                {
                    while (left.MoveNext() && right.MoveNext())
                        if (!Same(left.Current, right.Current)) return false;
                }
                return true;
            case JsonValueKind.Object:
                var mine = a.EnumerateObject().ToList();
                var theirs = b.EnumerateObject().ToList();
                if (mine.Count != theirs.Count) return false;
                foreach (JsonProperty property in mine)
                {
                    if (!b.TryGetProperty(property.Name, out JsonElement other) || !Same(property.Value, other)) return false;
                }
                return true;
            default:
                return true;   // true, false and null: the kind says it all
        }
    }
}
