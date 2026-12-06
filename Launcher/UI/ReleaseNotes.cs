using System.Reflection;
using System.Text;

namespace SteambirdsLauncher.UI;

// The notes the welcome page shows. The short text is docs\release-notes-<version>.md (what GitHub gets). The long
// text is docs\update-notes-<version>.md, opened from the page. Both are compiled into the exe.
//
// Shown: the latest x.y.0, and the latest x.y.z only when that patch is newer than the x.y.0 (so 0.10.1, which shipped
// inside 0.11.0, stays out of the 0.11.0 page). A version the exe does not have yet is taken from the GitHub release
// text when the update check read one. A log that says it is not released, and a log with no release-notes file, stay hidden.
internal static class ReleaseNotes
{
    internal sealed class Document
    {
        public string VersionText = "";
        public Version Version = new Version(0, 0);
        public string Intro = "";
        public List<Section> Sections = new List<Section>();
        public string? FullLog;
    }

    internal sealed class Section
    {
        public string Title = "";
        public List<Line> Lines = new List<Line>();
    }

    internal readonly record struct Line(string Lead, string Rest);

    private static List<Document>? bundled;

    public static IReadOnlyList<Document> Select(string? remoteVersion, string? remoteBody)
    {
        List<Document> docs = new List<Document>(Bundled());
        string remote = (remoteVersion ?? "").Trim().TrimStart('v', 'V');
        if (remote.Length > 0 && !string.IsNullOrWhiteSpace(remoteBody) && Version.TryParse(remote, out Version? parsed))
        {
            bool have = docs.Any(d => d.Version == parsed);
            if (!have && !Unreleased(remoteBody))
                docs.Add(Parse(remote, remoteBody, fullLog: null));
        }
        return Pick(docs);
    }

    // Newest patch first, then the newest x.y.0. The patch is kept only when it is the newer of the two.
    private static IReadOnlyList<Document> Pick(List<Document> docs)
    {
        Document? major = null;
        Document? patch = null;
        foreach (Document doc in docs)
        {
            if (doc.Version.Build > 0)
            {
                if (patch == null || doc.Version > patch.Version) patch = doc;
            }
            else if (major == null || doc.Version > major.Version) major = doc;
        }
        var picked = new List<Document>();
        if (patch != null && (major == null || patch.Version > major.Version)) picked.Add(patch);
        if (major != null) picked.Add(major);
        return picked;
    }

    private static List<Document> Bundled()
    {
        if (bundled != null) return bundled;
        var docs = new List<Document>();
        Assembly assembly = typeof(ReleaseNotes).Assembly;
        string[] names = assembly.GetManifestResourceNames();
        foreach (string name in names)
        {
            if (!TryVersion(name, "release-notes-", out string version)) continue;
            string text = Read(assembly, name);
            if (Unreleased(text)) continue;
            docs.Add(Parse(version, text, fullLog: null));
        }
        foreach (string name in names)
        {
            if (!TryVersion(name, "update-notes-", out string version)) continue;
            Document? doc = docs.FirstOrDefault(d => d.VersionText == version);
            if (doc == null) continue;
            string text = Read(assembly, name);
            if (Unreleased(text)) continue;
            doc.FullLog = ToPlain(text);
        }
        bundled = docs;
        return docs;
    }

    private static bool TryVersion(string resourceName, string prefix, out string version)
    {
        version = "";
        int at = resourceName.LastIndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        string rest = resourceName[(at + prefix.Length)..];
        if (!rest.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;
        version = rest[..^3];
        return Version.TryParse(version, out _);
    }

    private static string Read(Assembly assembly, string name)
    {
        using Stream? stream = assembly.GetManifestResourceStream(name);
        if (stream == null) return "";
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static bool Unreleased(string text)
    {
        int n = Math.Min(text.Length, 500);
        return text.AsSpan(0, n).Contains("not released", StringComparison.OrdinalIgnoreCase);
    }

    internal static Document Parse(string versionText, string markdown, string? fullLog)
    {
        var doc = new Document { VersionText = versionText, FullLog = fullLog };
        if (Version.TryParse(versionText, out Version? version)) doc.Version = version;
        Section? section = null;
        var para = new StringBuilder();

        void Flush()
        {
            string raw = para.ToString().Trim();
            para.Clear();
            if (raw.Length == 0) return;
            if (section == null)
            {
                string clean = Strip(raw);
                if (clean.Length == 0) return;
                if (doc.Intro.Length > 0) doc.Intro += "\n";
                doc.Intro += clean;
                return;
            }
            section.Lines.Add(SplitLead(raw));
        }

        foreach (string rawLine in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("# ", StringComparison.Ordinal) && !line.StartsWith("## ", StringComparison.Ordinal)) continue;
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                section = new Section { Title = Strip(line[3..]) };
                doc.Sections.Add(section);
                continue;
            }
            if (line.Length == 0 || line.Contains("docs/", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                continue;
            }
            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                Flush();
                section ??= new Section();
                if (!doc.Sections.Contains(section)) doc.Sections.Add(section);
                section.Lines.Add(SplitLead(line[2..].Trim()));
                continue;
            }
            if (para.Length > 0) para.Append(' ');
            para.Append(line);
        }
        Flush();
        return doc;
    }

    private static Line SplitLead(string raw)
    {
        if (raw.StartsWith("**", StringComparison.Ordinal))
        {
            int end = raw.IndexOf("**", 2, StringComparison.Ordinal);
            if (end > 2)
            {
                string lead = Strip(raw[2..end]);
                string rest = Strip(raw[(end + 2)..]);
                // "**A canyon**, rebuilt" keeps the comma on the lead, so the next line does not start with it.
                if (lead.Length > 0 && rest.Length > 0 && rest[0] is ',' or '.' or ';' or ':')
                {
                    lead += rest[0];
                    rest = rest[1..].TrimStart();
                }
                if (lead.Length > 0) return new Line(lead, rest);
            }
        }
        return new Line("", Strip(raw));
    }

    // Drops the markdown the page cannot draw: **bold**, `code` and [label](url).
    internal static string Strip(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '[')
            {
                int end = text.IndexOf(']', i + 1);
                if (end > i && end + 1 < text.Length && text[end + 1] == '(')
                {
                    int close = text.IndexOf(')', end + 2);
                    if (close > end)
                    {
                        sb.Append(text, i + 1, end - i - 1);
                        i = close;
                        continue;
                    }
                }
            }
            if (text[i] == '`') continue;
            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i++;
                continue;
            }
            sb.Append(text[i]);
        }
        return sb.ToString().Trim();
    }

    internal static string ToPlain(string markdown)
    {
        var sb = new StringBuilder(markdown.Length);
        foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("### ", StringComparison.Ordinal)) sb.AppendLine(Strip(line[4..]));
            else if (line.StartsWith("## ", StringComparison.Ordinal)) sb.AppendLine(Strip(line[3..]));
            else if (line.StartsWith("# ", StringComparison.Ordinal)) sb.AppendLine(Strip(line[2..]));
            else if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                sb.AppendLine("• " + Strip(line[2..]));
            else sb.AppendLine(Strip(line));
        }
        return sb.ToString().Trim();
    }

    // SteambirdsLauncher.exe --notes-selftest. Nothing here names the newest release, so the test does not go stale at the next one:
    // the picking rules run on made-up notes, the closed releases (0.11.0, 0.11.2) are looked up by their version, and the cases that
    // read a GitHub release text are built from whatever the exe ships as its newest page.
    public static void SelfTest()
    {
        // Which notes the page picks.
        Expect(Names(Pick(Docs("0.10.0", "0.10.1", "0.11.0", "0.11.2"))) == "0.11.2,0.11.0", "the latest patch sits above the latest x.y.0");
        Expect(Names(Pick(Docs("0.10.0", "0.10.1", "0.11.0"))) == "0.11.0", "a patch older than the x.y.0 (0.10.1 shipped inside 0.11.0) stays out");
        Expect(Names(Pick(Docs("0.11.0", "0.11.1", "0.11.2", "0.12.0"))) == "0.12.0", "the patches of an older x.y.0 stay out");
        Expect(Names(Pick(Docs("0.12.0", "0.12.1", "0.12.2"))) == "0.12.2,0.12.0", "only the newest of several patches shows");
        Expect(Names(Pick(Docs("0.11.2"))) == "0.11.2", "a lone patch shows");
        Expect(Pick(new List<Document>()).Count == 0, "no notes, no page");

        // The markdown the page reads.
        Document sample = Parse("0.1.0", "# Title\n\nA short intro.\n\n## Play\n\n- **A lead**, then the rest [with a link](http://example.test) and `code`.\n- Plain line.\n", fullLog: null);
        Expect(sample.Intro == "A short intro.", "the intro is the text before the first section, got '" + sample.Intro + "'");
        Expect(sample.Sections.Count == 1 && sample.Sections[0].Title == "Play" && sample.Sections[0].Lines.Count == 2, "one section with two lines");
        Line first = sample.Sections[0].Lines[0];
        Expect(first.Lead == "A lead," && first.Rest == "then the rest with a link and code.",
            "the bold lead keeps its comma and the markdown is stripped, got '" + first.Lead + "' / '" + first.Rest + "'");
        Expect(sample.Sections[0].Lines[1].Lead.Length == 0, "a line with no bold lead has no lead");

        // The notes the exe ships.
        IReadOnlyList<Document> current = Select(null, null);
        Expect(current.Count is 1 or 2, "the page shows one or two releases, got " + current.Count);
        Expect(current.All(d => !d.Intro.Contains("docs/", StringComparison.Ordinal)), "no intro points at the docs folder");
        Expect(current.All(d => d.Sections.Count > 0), "every page has sections");
        Expect(current.All(d => !string.IsNullOrEmpty(d.FullLog)), "every shipped release has its long log paired");
        Expect(current[0].Version == current.Max(d => d.Version), "the newest release is first");
        Expect(current[^1].Version.Build == 0, "the x.y.0 is always on the page");

        Document v0110 = Shipped("0.11.0");
        Expect(v0110.Sections.Any(s => s.Title == "Open world"), "0.11.0 open world section");
        Section world = v0110.Sections.First(s => s.Title == "Open world");
        Expect(world.Lines.Count > 0 && world.Lines[0].Lead.StartsWith("Every other player", StringComparison.Ordinal), "the open-world lead");
        Expect(v0110.FullLog?.Contains("Geometric steps", StringComparison.Ordinal) == true, "the 0.11.0 long log is paired");
        Section dig = v0110.Sections.First(s => s.Title == "The Dig");
        Expect(dig.Lines[0].Lead.EndsWith(",", StringComparison.Ordinal) && dig.Lines[0].Rest.StartsWith("rebuilt", StringComparison.Ordinal),
            "punctuation stays on the bold lead");
        Document v0112 = Shipped("0.11.2");
        Expect(!v0112.Intro.Contains("docs/", StringComparison.Ordinal), "the 0.11.2 intro does not point at the docs folder");
        Expect(v0112.Sections.Any(s => s.Title == "Play"), "0.11.2 play section");
        Expect(v0112.FullLog?.Contains("The Dig drill chews through a wall", StringComparison.Ordinal) == true, "the 0.11.2 long log is paired");

        // A GitHub release the update check read, built from the newest page the exe has.
        Document major = current[^1];
        string shown = Names(current);

        Expect(Names(Select("0.1.0", "## Old\n\n- **Old** note.\n")) == shown, "an older release is not shown beside the newer one");

        IReadOnlyList<Document> same = Select("v" + current[0].VersionText, "## Other\n\n- **Other** text.\n");
        Expect(Names(same) == shown && same[0].FullLog != null, "the release the exe already has keeps its own notes (a leading v is ignored)");

        string patchText = major.Version.Major + "." + major.Version.Minor + "." + (Math.Max(current[0].Version.Build, 0) + 1);
        IReadOnlyList<Document> patch = Select(patchText, "## Fixes\n\n- **A fix** for the test.\n");
        Expect(patch.Count == 2 && patch[0].VersionText == patchText && patch[1].VersionText == major.VersionText,
            "a newer patch sits above its release, got " + Names(patch));
        Expect(patch[0].FullLog == null, "a release the exe does not ship has no long log");

        string nextText = major.Version.Major + "." + (major.Version.Minor + 1) + ".0";
        IReadOnlyList<Document> next = Select(nextText, "## Play\n\n- **Something** new.\n");
        Expect(next.Count == 1 && next[0].VersionText == nextText, "a newer release replaces the previous notes, got " + Names(next));

        string laterText = major.Version.Major + "." + (major.Version.Minor + 2) + ".0";
        Expect(Names(Select(laterText, "**Status: not released.**\n\n## Later\n\n- **Not yet.**\n")) == shown, "a log that is not released stays off the page");
        Expect(Names(Select(patchText, "   ")) == shown, "an empty release text adds nothing");
        Expect(Names(Select("not a version", "## Play\n\n- **Text.**\n")) == shown, "a tag that is not a version adds nothing");
    }

    private static string Names(IReadOnlyList<Document> docs) => string.Join(",", docs.Select(d => d.VersionText));

    private static List<Document> Docs(params string[] versions) =>
        versions.Select(v => new Document { VersionText = v, Version = Version.Parse(v) }).ToList();

    // A closed release the exe ships, by its version (the newest page changes with every release; these never do).
    private static Document Shipped(string version) =>
        Bundled().FirstOrDefault(d => d.VersionText == version)
        ?? throw new InvalidOperationException("release notes: the exe does not ship the notes of " + version);

    private static void Expect(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("release notes: " + what);
    }
}
