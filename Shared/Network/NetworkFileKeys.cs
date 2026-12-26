using System.Text;
using System.Text.Json;

namespace SteambirdsShared;

// The network.json of an older server lacks the keys added since (nexusCount, maxPlayersPerNexus, nexusCombat...). The server reads a
// missing key as its default value, but the launcher's Server > Network and multiplayer page only shows the keys a file has, so the
// host could not see or change them. Each key of the default file (NetworkFileDefaults.Text) that the host's file lacks is written into
// it, with its comment and its default value, right after the key that comes before it in the default file (or after the last key of
// the file). Nothing else changes: the host's values, comments and order stay as they were. A file that is not valid JSON is left alone,
// and the new text is only written when the result reads back as valid JSON.
// Compiled into the server (at startup, ServerNetworkSettings.cs) and the launcher (when it builds Server > Network and multiplayer,
// NetworkPage.cs), so the new switches show up before the server of the new version has run once.
public static class NetworkFileKeys
{
    private static readonly JsonReaderOptions ReaderOptions = new JsonReaderOptions
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonDocumentOptions DocumentOptions = new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    // One top-level key of a file: the bytes where the key starts and where its value ends.
    private readonly record struct KeySpan(string Key, int KeyStart, int ValueEnd);

    // The keys it added (empty when the file had them all, or could not be changed).
    public static List<string> AddMissing(string path, string defaultText, Action<string, string>? log, string category = "NETWORK")
    {
        var added = new List<string>();
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            string newline = Encoding.UTF8.GetString(bytes).Contains("\r\n") ? "\r\n" : "\n";
            List<(string Key, List<string> Lines)> defaults = DefaultBlocks(defaultText);

            for (int i = 0; i < defaults.Count; i++)
            {
                List<KeySpan> keys = ReadKeys(bytes);
                if (keys.Count == 0) return added;
                if (keys.Any(k => string.Equals(k.Key, defaults[i].Key, StringComparison.OrdinalIgnoreCase))) continue;

                // After the nearest key that comes before it in the default file, else after the last key of the file.
                KeySpan anchor = keys[keys.Count - 1];
                for (int j = i - 1; j >= 0; j--)
                {
                    int at = keys.FindIndex(k => string.Equals(k.Key, defaults[j].Key, StringComparison.OrdinalIgnoreCase));
                    if (at < 0) continue;
                    anchor = keys[at];
                    break;
                }

                // A key with its own comment gets a blank line before it, like in the default file; one without (combatSimPort) does not.
                string lead = defaults[i].Lines.Count > 1 ? newline + newline : newline;
                bytes = InsertAfter(bytes, anchor.ValueEnd, lead + string.Join(newline, defaults[i].Lines).Replace("\r\n", "\n").Replace("\n", newline));
                added.Add(defaults[i].Key);
            }
            if (added.Count == 0) return added;

            using (JsonDocument.Parse(bytes.AsMemory(Bom(bytes)), DocumentOptions))
            {
                // Throws when the result is not valid JSON: then the file stays as it was.
            }
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
            log?.Invoke(category, Path.GetFileName(path) + ": added the key(s) " + string.Join(", ", added) +
                " with their default values (the file came from an older version); the launcher shows them now");
            return added;
        }
        catch (Exception e)
        {
            log?.Invoke(category, "could not add the new keys to " + path + " (" + e.Message + "): the server uses their default values");
            return new List<string>();
        }
    }

    // The new key goes on its own lines below the value of the anchor key; the comma rules keep the file valid JSON whether the anchor
    // had a comma, a // comment after it, or other keys on the same line.
    // "text" starts with its own line break(s).
    private static byte[] InsertAfter(byte[] bytes, int valueEnd, string text)
    {
        int lineEnd = Array.IndexOf(bytes, (byte)'\n', valueEnd);
        if (lineEnd < 0) lineEnd = bytes.Length;
        int lineCut = lineEnd > valueEnd && bytes[lineEnd - 1] == (byte)'\r' ? lineEnd - 1 : lineEnd;
        string rest = Encoding.UTF8.GetString(bytes, valueEnd, lineCut - valueEnd).Trim();
        bool comma = rest.StartsWith(",", StringComparison.Ordinal);
        string afterComma = comma ? rest.Substring(1).TrimStart() : rest;

        var result = new List<byte>(bytes.Length + text.Length + 4);
        if (afterComma.Length == 0 || afterComma.StartsWith("//", StringComparison.Ordinal))
        {
            // The value ends its line: "value," + the rest of the line, then the new key (with a comma when more keys follow).
            result.AddRange(bytes.Take(valueEnd));
            if (!comma) result.Add((byte)',');
            result.AddRange(bytes.Skip(valueEnd).Take(lineCut - valueEnd));
            result.AddRange(Encoding.UTF8.GetBytes(text + (comma ? "," : "")));
            result.AddRange(bytes.Skip(lineCut));
        }
        else
        {
            // Something else follows on the same line (another key, or the closing brace): the new key goes right after the value.
            result.AddRange(bytes.Take(valueEnd));
            result.AddRange(Encoding.UTF8.GetBytes("," + text));
            result.AddRange(bytes.Skip(valueEnd));
        }
        return result.ToArray();
    }

    // The top-level keys of a file, in order. Throws when it is not a JSON object.
    private static List<KeySpan> ReadKeys(byte[] bytes)
    {
        int offset = Bom(bytes);
        var reader = new Utf8JsonReader(new ReadOnlySpan<byte>(bytes, offset, bytes.Length - offset), ReaderOptions);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) throw new FormatException(Msg.T("the file is not a JSON object"));

        var keys = new List<KeySpan>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 0) break;
            if (reader.TokenType != JsonTokenType.PropertyName) throw new FormatException(Msg.F("unexpected {0}", reader.TokenType));
            string key = reader.GetString() ?? "";
            int start = (int)reader.TokenStartIndex + offset;
            if (!reader.Read()) throw new FormatException(Msg.F("the file ends after \"{0}\"", key));
            if (reader.TokenType == JsonTokenType.StartObject || reader.TokenType == JsonTokenType.StartArray) reader.Skip();
            keys.Add(new KeySpan(key, start, (int)reader.BytesConsumed + offset));
        }
        return keys;
    }

    // Each top-level key of the default file with the // comment lines right above it and its own lines, one or more (without the comma).
    private static List<(string Key, List<string> Lines)> DefaultBlocks(string defaultText)
    {
        string text = defaultText.Replace("\r\n", "\n");
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        var blocks = new List<(string, List<string>)>();
        foreach (KeySpan key in ReadKeys(bytes))
        {
            string head = Encoding.UTF8.GetString(bytes, 0, key.ValueEnd);
            int lineStart = head.LastIndexOf('\n', Encoding.UTF8.GetCharCount(bytes, 0, key.KeyStart)) + 1;
            var lines = new List<string> { head.Substring(lineStart) };
            int end = lineStart - 1;
            while (end > 0)
            {
                int start = text.LastIndexOf('\n', end - 1) + 1;
                string line = text.Substring(start, end - start);
                if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal)) break;
                lines.Insert(0, line);
                end = start - 1;
            }
            blocks.Add((key.Key, lines));
        }
        return blocks;
    }

    private static int Bom(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
}
