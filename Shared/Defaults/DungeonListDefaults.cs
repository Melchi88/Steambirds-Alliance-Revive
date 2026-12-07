using System.Text;
using System.Text.Json;

namespace SteambirdsShared;

// New dungeons of a release reach a host's dungeons.json (called by SettingsDefaults.CopyMissing).
//
// dungeons.json is a host setting: it is only created when it is missing, so a host who already has one would never see a dungeon
// that a later release adds (The Urchin's Sea in 0.14.0). Here every entry of defaults\dungeons.json whose "type" the host's file
// does not have is added to the host's "dungeons" list, right after the entry that comes before it in the release (else at the
// end). Nothing else of the host's file changes: the new entry is inserted as text, so the host's values, notes, comments, order,
// line ends and BOM stay as they were, and the result is parsed again before it is written.
//
// Each type is written down once in defaults-delivered.txt ("dungeons.json#DungeonOrbitroid"), when it is added or when the host's
// file already has it: an entry the host deletes by hand afterwards stays deleted. (The launcher never deletes entries; turning a
// dungeon off is "enabled": false.)
public static class DungeonListDefaults
{
    public const string FileName = "dungeons.json";
    private const string RecordPrefix = FileName + "#";

    private static readonly JsonReaderOptions ReaderOptions = new JsonReaderOptions
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private sealed class Element
    {
        public string Type = "";
        public int Start;       // byte index of the "{"
        public int End;         // byte index after the "}"
    }

    // Adds the missing entries. delivered = the lines of defaults-delivered.txt (types written down are added to it and to "added").
    // Returns one text per entry added, for the logs ("dungeons.json + DungeonOrbitroid"). Never throws.
    public static List<string> AddNew(string defaultsFolder, string serverFolder, HashSet<string> delivered, List<string> added)
    {
        var result = new List<string>();
        try
        {
            string source = Path.Combine(defaultsFolder, FileName);
            string target = Path.Combine(serverFolder, FileName);
            if (!File.Exists(source) || !File.Exists(target)) return result;

            byte[] defaults = StripBom(File.ReadAllBytes(source), out _);
            List<Element>? release = ReadList(defaults, out _, out _);
            if (release == null) return result;

            byte[] host = StripBom(File.ReadAllBytes(target), out bool bom);
            List<Element>? current = ReadList(host, out int arrayStart, out int arrayEnd);
            if (current == null) return result;    // the host's file does not read: the server says why, nothing is touched here

            var have = new HashSet<string>(current.Select(e => e.Type), StringComparer.OrdinalIgnoreCase);
            var record = new List<string>();
            string text = Encoding.UTF8.GetString(host);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            bool changed = false;

            for (int i = 0; i < release.Count; i++)
            {
                Element entry = release[i];
                string key = RecordPrefix + entry.Type;
                if (have.Contains(entry.Type))
                {
                    if (!delivered.Contains(key)) record.Add(key);
                    continue;
                }
                if (delivered.Contains(key)) continue;     // the host deleted it

                string entryText = Encoding.UTF8.GetString(defaults, entry.Start, entry.End - entry.Start);
                string releaseIndent = IndentAt(defaults, entry.Start);
                byte[] updated = Insert(host, current, arrayStart, arrayEnd, release, i, entryText, releaseIndent, newline);
                List<Element>? check = ReadList(updated, out int newStart, out int newEnd);
                if (check == null || check.Count != current.Count + 1 ||
                    !check.Any(e => e.Type.Equals(entry.Type, StringComparison.OrdinalIgnoreCase))) continue;   // left alone, tried again next start

                host = updated;
                current = check;
                arrayStart = newStart;
                arrayEnd = newEnd;
                have.Add(entry.Type);
                record.Add(key);
                result.Add(FileName + " + " + entry.Type);
                changed = true;
            }

            if (changed) WriteAtomic(target, host, bom);
            foreach (string key in record)
            {
                if (delivered.Add(key)) added.Add(key);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (JsonException)
        {
        }
        return result;
    }

    // The host's file with the release's entry number "index" put in: after the host's entry of the nearest type that comes before
    // it in the release, else before the nearest one that comes after it, else at the end of the list.
    private static byte[] Insert(byte[] host, List<Element> current, int arrayStart, int arrayEnd, List<Element> release, int index,
        string entryText, string releaseIndent, string newline)
    {
        Element? before = null;
        for (int i = index - 1; i >= 0 && before == null; i--)
            before = current.FirstOrDefault(e => e.Type.Equals(release[i].Type, StringComparison.OrdinalIgnoreCase));
        Element? after = null;
        if (before == null)
        {
            for (int i = index + 1; i < release.Count && after == null; i++)
                after = current.FirstOrDefault(e => e.Type.Equals(release[i].Type, StringComparison.OrdinalIgnoreCase));
        }
        before ??= after == null ? current.LastOrDefault() : null;

        string indent = before != null ? IndentAt(host, before.Start) : after != null ? IndentAt(host, after.Start) : "    ";
        string entry = Reindent(entryText, releaseIndent, indent, newline);
        int at;
        string insert;
        if (before != null)
        {
            at = before.End;                                   // "{...}" + ",\n    {new}" (a comma that followed it now follows the new one)
            insert = "," + newline + indent + entry;
        }
        else if (after != null)
        {
            at = after.Start;                                  // "{new},\n    " + "{...}"
            insert = entry + "," + newline + indent;
        }
        else
        {
            at = arrayStart + 1;                               // an empty list: "[" + "\n    {new}\n  " + "]"
            string closing = IndentAt(host, arrayEnd);
            insert = newline + indent + entry + newline + closing;
        }

        byte[] add = Encoding.UTF8.GetBytes(insert);
        var output = new byte[host.Length + add.Length];
        Buffer.BlockCopy(host, 0, output, 0, at);
        Buffer.BlockCopy(add, 0, output, at, add.Length);
        Buffer.BlockCopy(host, at, output, at + add.Length, host.Length - at);
        return output;
    }

    // The entries of the root's "dungeons" list (those with a "type"). null when the file does not read or has no such list.
    private static List<Element>? ReadList(byte[] json, out int arrayStart, out int arrayEnd)
    {
        arrayStart = -1;
        arrayEnd = -1;
        var list = new List<Element>();
        try
        {
            var reader = new Utf8JsonReader(json, ReaderOptions);
            bool inList = false;
            Element? open = null;
            string pendingProperty = "";
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.PropertyName:
                        pendingProperty = reader.GetString() ?? "";
                        if (!inList && reader.CurrentDepth == 1 && pendingProperty.Equals("dungeons", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) return null;
                            inList = true;
                            arrayStart = (int)reader.TokenStartIndex;
                        }
                        else if (open != null && reader.CurrentDepth == 3 && pendingProperty.Equals("type", StringComparison.OrdinalIgnoreCase))
                        {
                            if (reader.Read() && reader.TokenType == JsonTokenType.String) open.Type = reader.GetString() ?? "";
                        }
                        break;
                    case JsonTokenType.StartObject:
                        if (inList && reader.CurrentDepth == 2) open = new Element { Start = (int)reader.TokenStartIndex };
                        break;
                    case JsonTokenType.EndObject:
                        if (inList && reader.CurrentDepth == 2 && open != null)
                        {
                            open.End = (int)reader.TokenStartIndex + 1;
                            if (open.Type.Length > 0) list.Add(open);
                            open = null;
                        }
                        break;
                    case JsonTokenType.EndArray:
                        if (inList && reader.CurrentDepth == 1)
                        {
                            arrayEnd = (int)reader.TokenStartIndex;
                            inList = false;
                        }
                        break;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return arrayStart >= 0 && arrayEnd > arrayStart ? list : null;
    }

    // The spaces and tabs between the start of the line and the byte at "index" (empty when something else stands before it).
    private static string IndentAt(byte[] json, int index)
    {
        int start = index;
        while (start > 0 && (json[start - 1] == (byte)' ' || json[start - 1] == (byte)'\t')) start--;
        if (start > 0 && json[start - 1] != (byte)'\n') return "";
        return Encoding.UTF8.GetString(json, start, index - start);
    }

    // The release's entry with the host's indentation and line ends (its first line has none: it goes after the indent).
    private static string Reindent(string entry, string from, string to, string newline)
    {
        string[] lines = entry.Replace("\r\n", "\n").Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            if (from.Length > 0 && lines[i].StartsWith(from, StringComparison.Ordinal)) lines[i] = to + lines[i].Substring(from.Length);
        }
        return string.Join(newline, lines);
    }

    private static byte[] StripBom(byte[] bytes, out bool bom)
    {
        bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        return bom ? bytes.AsSpan(3).ToArray() : bytes;
    }

    // A temporary file next to the target, then a replace: a crash never leaves half a dungeons.json.
    private static void WriteAtomic(string path, byte[] content, bool bom)
    {
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            if (bom) stream.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
            stream.Write(content, 0, content.Length);
        }
        File.Move(temp, path, overwrite: true);
    }
}
