using System.Globalization;
using System.Text;
using System.Text.Json;

// Abuse reports: the game's friend list menu "Report" (cheating, chat, other) builds a report and, in the original game, sent it to a
// Sentry project of the developer (SentryIntegration.SendAbuseReport) and only wrote "report sent" in the chat. The Quieter plugin 1.30.0
// sends it here instead: POST /ozy/revive/abuse_report (AbuseReportRelay.cs). The report is added to abuse-reports.txt, a plain file
// of the host (next to network.json), and a line goes to the server log ([ABUSE]) and so to the launcher's console.
// The log and the GIF the game uploads for the report (it always did, to the Ozy upload slot) are in client-uploads\; the links are in the entry.
// What the host does with a report is up to them: nothing is banned or muted by it.
public static class AbuseReports
{
    public const string Route = "/ozy/revive/abuse_report";
    public const string FileName = "abuse-reports.txt";

    private const int MaxBodyBytes = 64 * 1024;
    private const int ReportsPerWindow = 8;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private static readonly object gate = new object();
    private static readonly Dictionary<string, List<DateTime>> recent = new Dictionary<string, List<DateTime>>(StringComparer.Ordinal);

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    // Answers the POST. Returns the HTTP status and the JSON answer.
    public static async Task<(int Status, object Answer)> ReceiveAsync(HttpContext ctx, Action<string, string> log)
    {
        string from = ctx.Connection.RemoteIpAddress?.ToString() ?? "?";
        if (!Allow(from))
        {
            log("ABUSE", "report from " + from + " refused: too many reports in a short time");
            return (429, new { ok = false, error = "too_many_reports" });
        }

        string body;
        try
        {
            body = await ReadBody(ctx.Request.Body);
        }
        catch (InvalidDataException)
        {
            return (413, new { ok = false, error = "too_big" });
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return (400, new { ok = false, error = "invalid_json" });
        }

        using (doc)
        {
            JsonElement r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return (400, new { ok = false, error = "invalid_json" });

            string type = Short(Text(r, "type"), 24);
            if (type.Length == 0) type = "other";
            string reason = Short(Text(r, "reason"), 600);
            string reportedName = Short(Text(r, "reported_name"), 40);
            string reportedAccount = Short(Text(r, "reported_account"), 60);
            string logUrl = Short(Text(r, "player_logs"), 300);
            string gifUrl = Short(Text(r, "bug_gif"), 300);
            string chat = Short(Text(r, "chat"), 4000);

            // The login of the game (X-Session) says who is reporting; what the body says about it is only a claim.
            PlayerSession? session = PlayerSessions.ByTicket(ctx.Request.Headers["X-Session"].ToString());
            string reporter = session != null
                ? session.Name + " (account " + session.Account.IdText + ")"
                : Short(Text(r, "reporter_name"), 40) + " (unverified: no login session)";

            var entry = new StringBuilder();
            entry.Append("=== ").Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" UTC  [")
                .Append(type).AppendLine("] ===");
            entry.Append("Reported: ").Append(reportedName.Length > 0 ? reportedName : "?").Append(" (account ").Append(reportedAccount).AppendLine(")");
            entry.Append("Reporter: ").Append(reporter).Append(" from ").AppendLine(from);
            entry.Append("Reason:   ").AppendLine(reason.Length > 0 ? reason.Replace("\n", " ") : "(none)");
            if (logUrl.Length > 0) entry.Append("Game log: ").AppendLine(logUrl);
            if (gifUrl.Length > 0) entry.Append("GIF:      ").AppendLine(gifUrl);
            if (chat.Length > 0)
            {
                entry.AppendLine("Chat before the report:");
                foreach (string line in chat.Split('\n')) entry.Append("  ").AppendLine(line);
            }
            entry.AppendLine();

            try
            {
                lock (gate) File.AppendAllText(FilePath, entry.ToString(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                log("ABUSE", "could not write " + FilePath + ": " + e.Message);
                return (500, new { ok = false, error = "cannot_write" });
            }

            log("ABUSE", "[" + type + "] " + (session?.Name ?? "?") + " reported " + (reportedName.Length > 0 ? reportedName : "?") + ": " +
                (reason.Length > 0 ? reason.Replace("\n", " ") : "(no reason)") + "  (saved in " + FileName + ")");
            return (200, new { ok = true });
        }
    }

    private static bool Allow(string from)
    {
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            if (recent.Count > 500) recent.Clear();
            if (!recent.TryGetValue(from, out List<DateTime>? times)) recent[from] = times = new List<DateTime>();
            times.RemoveAll(t => now - t > Window);
            if (times.Count >= ReportsPerWindow) return false;
            times.Add(now);
            return true;
        }
    }

    private static async Task<string> ReadBody(Stream stream)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (memory.Length + read > MaxBodyBytes) throw new InvalidDataException("body too big");
            memory.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(memory.ToArray());
    }

    private static string Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    // No control characters (other than line breaks, kept in the chat), at most "max" characters.
    private static string Short(string text, int max)
    {
        var builder = new StringBuilder(Math.Min(text.Length, max));
        foreach (char c in text)
        {
            if (builder.Length >= max) break;
            if (c == '\n' || !char.IsControl(c)) builder.Append(c);
        }
        return builder.ToString().Trim();
    }
}
