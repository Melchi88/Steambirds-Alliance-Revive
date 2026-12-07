using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;

// 1.30.0: the game's abuse report (friend list > Report: cheating, chat or other) never reached a server of ours. The client sends it
// to a Sentry project of the original developer (SentryIntegration.SendAbuseReport, a DSN written in the code) and only prints
// "report sent" in the chat. This sends it to the host of the server the player is on instead: a POST to
// <OZY_URL>/revive/abuse_report, which the server writes in abuse-reports.txt. Nothing is sent to Sentry for an abuse report any more.
// The log and the GIF the game uploads for the report already go to the same server (client-uploads folder); their links are in the report.
public static class AbuseReportRelay
{
    private static ManualLogSource log;
    private static readonly Regex Tags = new Regex("<[^>]*>", RegexOptions.Compiled);

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        Type type = AccessTools.TypeByName("ErrorTrackingIntegration");
        var method = type != null ? AccessTools.Method(type, "SendAbuseReport") : null;
        if (method == null)
        {
            log.LogWarning("Abuse reports to the host off: ErrorTrackingIntegration.SendAbuseReport not found.");
            return;
        }
        try
        {
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(AbuseReportRelay), nameof(SendToHost)));
            log.LogInfo("Abuse reports go to the host of the server (abuse-reports.txt), not to Sentry.");
        }
        catch (Exception e)
        {
            log.LogWarning("Abuse reports to the host off: " + e.GetType().Name + " " + e.Message);
        }
    }

    // False = the game's own method (Sentry) does not run.
    private static bool SendToHost(RemotePlayerData reportedUser, string type, string reason, string chatHistory,
        Dictionary<string, string> fields)
    {
        try
        {
            string url = ReportUrl();
            if (url.Length == 0)
            {
                log.LogWarning("Abuse report not sent: the game has no server address (OZY_URL).");
                return false;
            }

            GameClient client = GameClient.Instance;
            string reporterAccount = "";
            string reporterName = "";
            string ticket = "";
            if (client != null && client.Persist != null)
            {
                reporterAccount = client.Persist.ClientSession_GetAccountId().ToString();
                reporterName = client.Persist.ClientSession_GetUsername() ?? "";
                ticket = client.Persist.ClientSession_GetSessionTicket() ?? "";
            }

            string json = "{" +
                Pair("type", type) + "," +
                Pair("reason", reason) + "," +
                Pair("reported_name", reportedUser != null ? reportedUser.playerName : "") + "," +
                Pair("reported_account", reportedUser != null ? reportedUser.accountId.ToString() : "") + "," +
                Pair("reporter_name", reporterName) + "," +
                Pair("reporter_account", reporterAccount) + "," +
                Pair("player_logs", Field(fields, "player_logs")) + "," +
                Pair("bug_gif", Field(fields, "bug_gif")) + "," +
                Pair("chat", LastLines(chatHistory, 30)) +
                "}";

            byte[] body = Encoding.UTF8.GetBytes(json);
            ThreadPool.QueueUserWorkItem(_ => Post(url, ticket, body));
        }
        catch (Exception e)
        {
            log.LogWarning("Abuse report not sent: " + e.GetType().Name + " " + e.Message);
        }
        return false;
    }

    private static string ReportUrl()
    {
        string ozy = OzyBase();
        return ozy.Length == 0 ? "" : ozy + "/revive/abuse_report";
    }

    // The address of the server's HTTP API as this game knows it (the OZY_URL the launcher gave it), without a trailing slash.
    // Shared with GifClips.cs, which talks to the same server.
    internal static string OzyBase()
    {
        string ozy = "";
        try
        {
            GameClient client = GameClient.Instance;
            if (client != null && client.EntHand != null && client.EntHand.gameConfig != null) ozy = client.EntHand.gameConfig.OzyUrl ?? "";
        }
        catch { }
        if (ozy.Length == 0) ozy = EnvVars.OzyUrl ?? "";
        return ozy.TrimEnd('/');
    }

    private static void Post(string url, string ticket, byte[] body)
    {
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = "application/json; charset=utf-8";
            request.Timeout = 8000;
            request.ReadWriteTimeout = 8000;
            if (ticket.Length > 0) request.Headers["X-Session"] = ticket;
            request.ContentLength = body.Length;
            using (Stream stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
                log.LogInfo("Abuse report sent to the host: " + response.StatusCode + " " + reader.ReadToEnd());
        }
        catch (Exception e)
        {
            log.LogWarning("Abuse report could not reach the host: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static string Field(Dictionary<string, string> fields, string key)
    {
        string value;
        return fields != null && fields.TryGetValue(key, out value) && value != null ? value : "";
    }

    // The last lines of the chat the game wrote (it keeps them with color tags), without the tags.
    private static string LastLines(string chat, int count)
    {
        if (string.IsNullOrEmpty(chat)) return "";
        string[] lines = chat.Split('\n');
        int start = Math.Max(0, lines.Length - count);
        var builder = new StringBuilder();
        for (int i = start; i < lines.Length; i++)
        {
            if (builder.Length > 0) builder.Append('\n');
            builder.Append(Tags.Replace(lines[i], ""));
        }
        return builder.ToString();
    }

    internal static string Pair(string key, string value)
    {
        return "\"" + key + "\":\"" + Escape(value ?? "") + "\"";
    }

    internal static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (c < ' ') builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else builder.Append(c);
                    break;
            }
        }
        return builder.ToString();
    }
}
