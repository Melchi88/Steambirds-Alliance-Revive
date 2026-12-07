using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SteambirdsShared;

// Why a post to Discord did not work (the launcher turns each one into a sentence in the player's language; the server logs Detail).
public enum DiscordFailure
{
    None,
    BadUrl,          // the text is not a Discord webhook address
    Network,         // Discord could not be reached
    Timeout,         // Discord did not answer in time
    UnknownWebhook,  // 401 / 404: the webhook was deleted or the address is wrong
    TooBig,          // the GIF is over the size Discord takes for this server
    RateLimited,     // 429 and the wait asked for was too long
    Refused,         // another 4xx: Discord did not like the message
    Server           // 5xx
}

public sealed class DiscordResult
{
    public bool Ok { get; init; }
    public int Status { get; init; }
    public DiscordFailure Failure { get; init; }

    // What Discord (or the network) said, in English, with the webhook address taken out.
    public string Detail { get; init; } = "";

    public static DiscordResult Success(int status) => new DiscordResult { Ok = true, Status = status };
}

// One message for a webhook: the text and, optionally, one GIF attached to it.
public sealed class DiscordPost
{
    public string Content { get; init; } = "";
    public string? UserName { get; init; }
    public byte[]? File { get; init; }
    public string FileName { get; init; } = "death.gif";
}

// A Discord webhook: how its address is checked, how a message is made safe and how it is posted. Compiled into the server (it posts the deaths)
// and the launcher (Server > Deaths > Discord checks the address and sends the test message), so the two cannot disagree. docs\discord-deaths.md.
public static class DiscordWebhook
{
    public const int MaxContentLength = 2000;

    // Discord refuses a bot name that has one of these in it.
    private static readonly string[] ForbiddenInName = { "discord", "clyde", "everyone", "here" };

    private static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "discord.com", "ptb.discord.com", "canary.discord.com", "discordapp.com", "ptb.discordapp.com", "canary.discordapp.com"
    };

    private static readonly Regex PathPattern = new Regex(@"^/api(?:/v\d+)?/webhooks/(?<id>\d{15,25})/(?<token>[A-Za-z0-9_\-]{20,150})/?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // The HttpClient both the server and the launcher post with. The user agent is generic on purpose: nothing about the host or the project is told
    // to Discord besides the message itself (Discord refuses clients that send no user agent at all).
    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeathFeed/1.0");
        return client;
    }

    // ------------------------------------------------------------------ the address

    // "https://discord.com/api/webhooks/<id>/<token>" (what Discord's Copy Webhook URL gives). Anything else is refused, so a typo or a
    // pasted link never makes the server send a message to some other address. A query or a fragment is dropped.
    public static bool TryNormalizeUrl(string? text, out string url, out string error)
    {
        url = "";
        error = "";
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0)
        {
            error = "empty";
            return false;
        }
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) ||
            !uri.IsDefaultPort || uri.UserInfo.Length > 0)
        {
            error = "not a Discord webhook address";
            return false;
        }
        Match match = PathPattern.Match(uri.AbsolutePath);
        if (!match.Success)
        {
            error = "not a Discord webhook address";
            return false;
        }
        url = "https://discord.com/api/webhooks/" + match.Groups["id"].Value + "/" + match.Groups["token"].Value;
        return true;
    }

    // What may be shown or logged of an address: the id and the first letters of the token. The token is the password of the channel.
    public static string Mask(string? text)
    {
        if (!TryNormalizeUrl(text, out string url, out _)) return "(not a webhook address)";
        string[] parts = url.Split('/');
        string token = parts[^1];
        return "discord.com/api/webhooks/" + parts[^2] + "/" + token.Substring(0, Math.Min(4, token.Length)) + "...";
    }

    // The name the messages are posted under. Discord refuses a name with "discord" or "clyde" in it, so those fall back to null (the
    // webhook's own name in Discord is used).
    public static string? UsableBotName(string? name)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed.Length > 80) trimmed = trimmed.Substring(0, 80);
        foreach (string word in ForbiddenInName)
            if (trimmed.Contains(word, StringComparison.OrdinalIgnoreCase)) return null;
        return trimmed;
    }

    // ------------------------------------------------------------------ the text

    // A name taken from a player or the game, safe to put inside a message: no formatting, links, mentions or emoji from the name itself.
    public static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var builder = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            if (c == '\r' || c == '\n' || c == '\t') builder.Append(' ');
            else if (char.IsControl(c)) continue;
            else if ("\\*_~|`>#[]()<:@".IndexOf(c) >= 0) builder.Append('\\').Append(c);
            else builder.Append(c);
        }
        return builder.ToString();
    }

    public static string Limit(string text) =>
        text.Length <= MaxContentLength ? text : text.Substring(0, MaxContentLength - 3) + "...";

    // ------------------------------------------------------------------ posting

    // Posts one message. Waits and tries again when Discord says "too many requests" (up to 30 seconds each time), once more on a 5xx.
    // Never throws and never puts the address in what it returns. The caller owns the HttpClient (a test hands in its own handler).
    public static async Task<DiscordResult> SendAsync(HttpClient http, string webhookUrl, DiscordPost post, CancellationToken cancel = default)
    {
        if (!TryNormalizeUrl(webhookUrl, out string url, out _))
            return new DiscordResult { Failure = DiscordFailure.BadUrl, Detail = "not a Discord webhook address" };

        int serverTries = 0;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url + "?wait=true") { Content = Build(post) };
                using HttpResponseMessage response = await http.SendAsync(request, cancel).ConfigureAwait(false);
                int status = (int)response.StatusCode;
                if (response.IsSuccessStatusCode) return DiscordResult.Success(status);

                string body = "";
                try { body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false); } catch { }
                (string message, int code, double retryAfter) = ReadError(body);

                if (status == 429)
                {
                    if (retryAfter <= 0 && response.Headers.RetryAfter?.Delta is TimeSpan delta) retryAfter = delta.TotalSeconds;
                    if (retryAfter <= 0) retryAfter = 2;
                    if (retryAfter > 30 || attempt == 4)
                        return new DiscordResult { Status = status, Failure = DiscordFailure.RateLimited, Detail = "Discord asked to wait " + retryAfter.ToString("0.#") + " seconds" };
                    await Task.Delay(TimeSpan.FromSeconds(retryAfter + 0.2), cancel).ConfigureAwait(false);
                    continue;
                }
                if (status == 413 || code == 40005)
                    return new DiscordResult { Status = status, Failure = DiscordFailure.TooBig, Detail = "the GIF is bigger than this Discord server takes" };
                if (status == 401 || status == 404)
                    return new DiscordResult { Status = status, Failure = DiscordFailure.UnknownWebhook, Detail = "Discord does not know this webhook (deleted, or the address is wrong)" };
                if (status >= 500)
                {
                    if (++serverTries >= 2)
                        return new DiscordResult { Status = status, Failure = DiscordFailure.Server, Detail = "Discord answered " + status };
                    await Task.Delay(TimeSpan.FromSeconds(2), cancel).ConfigureAwait(false);
                    continue;
                }
                return new DiscordResult { Status = status, Failure = DiscordFailure.Refused, Detail = message.Length > 0 ? message : "Discord answered " + status };
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                return new DiscordResult { Failure = DiscordFailure.Timeout, Detail = "Discord did not answer in time" };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                return new DiscordResult { Failure = DiscordFailure.Network, Detail = Redact(e.GetType().Name + ": " + e.Message, url) };
            }
        }
        return new DiscordResult { Failure = DiscordFailure.Server, Detail = "Discord did not take the message" };
    }

    private static HttpContent Build(DiscordPost post)
    {
        string json = PayloadJson(post);
        if (post.File == null || post.File.Length == 0)
            return new StringContent(json, Encoding.UTF8, "application/json");

        var form = new MultipartFormDataContent();
        form.Add(new StringContent(json, Encoding.UTF8, "application/json"), "payload_json");
        var file = new ByteArrayContent(post.File);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/gif");
        form.Add(file, "files[0]", post.FileName);
        return form;
    }

    // allowed_mentions with nothing in parse: no @everyone, @here, role or user in the text can ping anybody.
    public static string PayloadJson(DiscordPost post)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("content", Limit(post.Content));
            string? name = UsableBotName(post.UserName);
            if (name != null) writer.WriteString("username", name);
            writer.WritePropertyName("allowed_mentions");
            writer.WriteStartObject();
            writer.WriteStartArray("parse");
            writer.WriteEndArray();
            writer.WriteEndObject();
            if (post.File != null && post.File.Length > 0)
            {
                writer.WriteStartArray("attachments");
                writer.WriteStartObject();
                writer.WriteNumber("id", 0);
                writer.WriteString("filename", post.FileName);
                writer.WriteEndObject();
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static (string Message, int Code, double RetryAfter) ReadError(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            string message = root.TryGetProperty("message", out JsonElement m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? "" : "";
            int code = root.TryGetProperty("code", out JsonElement c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out int n) ? n : 0;
            double retry = root.TryGetProperty("retry_after", out JsonElement r) && r.ValueKind == JsonValueKind.Number ? r.GetDouble() : 0;
            return (message, code, retry);
        }
        catch (JsonException)
        {
            return ("", 0, 0);
        }
    }

    // Takes the address (and its token) out of a text that is going to be logged or shown.
    internal static string Redact(string text, string url)
    {
        string result = text.Replace(url, "[webhook]");
        int at = url.LastIndexOf('/');
        if (at > 0 && at < url.Length - 1) result = result.Replace(url.Substring(at + 1), "[token]");
        return result;
    }
}
