using System.Globalization;
using System.Text.RegularExpressions;

namespace SteambirdsLauncher.Core;

// One report of abuse-reports.txt, which the server appends to (Server\Admin\AbuseReports.cs writes the format this reads):
//   === 2026-12-06 14:03:11 UTC  [cheating] ===
//   Reported: Name (account 123)
//   Reporter: Name (account 456) from 192.168.0.5
//   Reason:   text
//   Game log: url / GIF: url
//   Chat before the report:
//     line
public sealed class AbuseReportEntry
{
    public DateTime? TimeUtc { get; init; }
    public string TimeText { get; init; } = "";
    public string Type { get; init; } = "";
    public string ReportedName { get; init; } = "";
    public string ReportedAccount { get; init; } = "";
    public string Reporter { get; init; } = "";
    public string From { get; init; } = "";
    public string Reason { get; init; } = "";
    public string GameLog { get; init; } = "";
    public string Gif { get; init; } = "";
    public int ChatLines { get; init; }

    // The entry as the server wrote it.
    public string Raw { get; init; } = "";

    // The time on this PC ("2026-12-06 11:03"), or what the file says.
    public string LocalTime => TimeUtc.HasValue ? TimeUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : TimeText;
}

public static class AbuseReportFile
{
    public const string FileName = "abuse-reports.txt";

    private static readonly Regex Header = new Regex(@"^=== (\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}) UTC\s+\[(.*)\] ===\s*$", RegexOptions.Compiled);
    private static readonly Regex ReportedLine = new Regex(@"^Reported:\s*(.*?)\s*\(account (.*)\)\s*$", RegexOptions.Compiled);

    public static string FilePath => LauncherPaths.ServerFile(FileName);

    // The write time and size, to see when the server added a report.
    public static string Stamp()
    {
        try
        {
            var info = new FileInfo(FilePath);
            return info.Exists ? info.LastWriteTimeUtc.Ticks + "/" + info.Length : "";
        }
        catch (IOException)
        {
            return "";
        }
    }

    // The reports in the file, the newest first. A file that does not exist is no reports.
    public static List<AbuseReportEntry> Load()
    {
        if (!File.Exists(FilePath)) return new List<AbuseReportEntry>();
        try
        {
            List<AbuseReportEntry> reports = Parse(TextFiles.ReadLinesShared(FilePath));
            reports.Reverse();
            return reports;
        }
        catch (IOException)
        {
            return new List<AbuseReportEntry>();
        }
    }

    // In the order of the file. Text before the first header is not a report and is left out.
    public static List<AbuseReportEntry> Parse(IReadOnlyList<string> lines)
    {
        var reports = new List<AbuseReportEntry>();
        int start = -1;
        for (int i = 0; i <= lines.Count; i++)
        {
            bool header = i < lines.Count && Header.IsMatch(lines[i]);
            if (i < lines.Count && !header) continue;
            if (start >= 0) reports.Add(ReadEntry(lines, start, i));
            start = header ? i : -1;
        }
        return reports;
    }

    private static AbuseReportEntry ReadEntry(IReadOnlyList<string> lines, int start, int end)
    {
        Match header = Header.Match(lines[start]);
        DateTime? when = DateTime.TryParseExact(header.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime parsed) ? parsed : null;

        string reportedName = "", reportedAccount = "", reporter = "", from = "", reason = "", gameLog = "", gif = "";
        int chat = 0;
        bool inChat = false;
        int last = end;
        while (last > start + 1 && string.IsNullOrWhiteSpace(lines[last - 1])) last--;

        for (int i = start + 1; i < last; i++)
        {
            string line = lines[i];
            if (inChat)
            {
                if (line.Trim().Length > 0) chat++;
                continue;
            }
            if (line.StartsWith("Reported:", StringComparison.Ordinal))
            {
                Match m = ReportedLine.Match(line);
                if (m.Success)
                {
                    reportedName = m.Groups[1].Value;
                    reportedAccount = m.Groups[2].Value;
                }
                else reportedName = line.Substring("Reported:".Length).Trim();
            }
            else if (line.StartsWith("Reporter:", StringComparison.Ordinal))
            {
                string text = line.Substring("Reporter:".Length).Trim();
                int at = text.LastIndexOf(" from ", StringComparison.Ordinal);
                if (at >= 0)
                {
                    reporter = text.Substring(0, at).Trim();
                    from = text.Substring(at + " from ".Length).Trim();
                }
                else reporter = text;
            }
            else if (line.StartsWith("Reason:", StringComparison.Ordinal)) reason = line.Substring("Reason:".Length).Trim();
            else if (line.StartsWith("Game log:", StringComparison.Ordinal)) gameLog = line.Substring("Game log:".Length).Trim();
            else if (line.StartsWith("GIF:", StringComparison.Ordinal)) gif = line.Substring("GIF:".Length).Trim();
            else if (line.StartsWith("Chat before the report:", StringComparison.Ordinal)) inChat = true;
        }

        var raw = new List<string>();
        for (int i = start; i < last; i++) raw.Add(lines[i]);

        return new AbuseReportEntry
        {
            TimeUtc = when,
            TimeText = header.Groups[1].Value + " UTC",
            Type = header.Groups[2].Value.Trim(),
            ReportedName = reportedName,
            ReportedAccount = reportedAccount,
            Reporter = reporter,
            From = from,
            Reason = reason,
            GameLog = gameLog,
            Gif = gif,
            ChatLines = chat,
            Raw = string.Join(Environment.NewLine, raw)
        };
    }
}
