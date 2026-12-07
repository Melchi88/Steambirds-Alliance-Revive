using System.Text;
using System.Text.RegularExpressions;

// Brings a world.json written by an older server up to the keys of this one, in place, once, when the server starts.
// Only the lines of the keys that changed are touched: every value and comment the host wrote stays as it is.
//
// edgeWall (true / false) became edgeMode ("wall" / "none", and the new "nexus") plus edgeNexusDistance. The server would read an old file
// anyway (WorldSettingsFile.ReadEdgeMode), but the launcher's settings page only lists the keys that are in the file, so without this
// the new switch would never show up in an existing install.
internal static class WorldSettingsUpgrade
{
    private static readonly Regex OldSwitch = new Regex(@"^([ \t]*)""edgeWall""[ \t]*:[ \t]*(true|false)", RegexOptions.Multiline);
    private static readonly Regex MarginLine = new Regex(@"^([ \t]*)""edgeMargin""[^\r\n]*", RegexOptions.Multiline);

    // The comment the old default file had above edgeWall; replaced only when the host left it as it was.
    private const string OldComment =
        "// Invisible wall at the edge of the world: a plane closer than edgeMargin units to the border is stopped and put back.";

    // The comment of the new default file (WorldSettingsFile.DefaultFileText).
    private static readonly string[] NewComment =
    {
        "// What happens to a plane that flies out of the world:",
        "//   \"wall\"  an invisible wall: a plane closer than edgeMargin units to the border is stopped and put back inside.",
        "//   \"nexus\" no wall: a plane that goes edgeNexusDistance units past the border is sent back to Rebel City (what the original",
        "//           server did when a player flew out of the map).",
        "//   \"none\"  no limit: the plane flies on past the border."
    };

    public static void Run(string path, Action<string, string> log)
    {
        try
        {
            if (!File.Exists(path)) return;
            byte[] bytes = File.ReadAllBytes(path);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));

            string upgraded = UpgradeEdge(text);
            if (upgraded == text) return;

            string temp = path + ".tmp";
            File.WriteAllText(temp, upgraded, new UTF8Encoding(bom));
            File.Move(temp, path, true);
            log("WORLD", path + ": edgeWall is now edgeMode (same behavior) and edgeNexusDistance was added; the rest of the file is untouched");
        }
        catch (Exception e)
        {
            log("WORLD", "could not update the edge keys of " + path + " (" + e.Message + "): the server reads the old edgeWall key instead");
        }
    }

    // The text of a world.json with the old edge keys changed to the new ones (the same text when it has nothing to change).
    internal static string UpgradeEdge(string text)
    {
        if (text.Contains("\"edgeMode\"", StringComparison.Ordinal)) return text;
        Match old = OldSwitch.Match(text);
        if (!old.Success) return text;

        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string mode = old.Groups[2].Value == "false" ? WorldSettings.EdgeModes.None : WorldSettings.EdgeModes.Wall;
        string result = OldSwitch.Replace(text, m => m.Groups[1].Value + "\"edgeMode\": \"" + mode + "\"", 1);

        // The comment above it, when the host did not write their own.
        result = result.Replace(OldComment, string.Join(newline + old.Groups[1].Value, NewComment));

        // The new distance goes right under edgeMargin, with the same indent.
        if (!result.Contains("\"edgeNexusDistance\"", StringComparison.Ordinal))
            result = MarginLine.Replace(result, m => m.Value + newline + m.Groups[1].Value + "\"edgeNexusDistance\": 20,", 1);
        return result;
    }
}
