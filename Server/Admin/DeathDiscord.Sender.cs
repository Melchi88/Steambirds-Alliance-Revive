using System.Text.Json;
using System.Threading.Channels;
using SteambirdsShared;

// The posting half of the Discord feed (DeathDiscord.cs decides what is posted and when): one queue, one worker, one message at a time.
public static partial class DeathDiscord
{
    private sealed record Outgoing(DeathClipInfo Info, string? GifPath, IReadOnlyList<string> LostItems);

    // More than this waiting (Discord is unreachable, or a very busy server): the newest deaths are not posted, and the log says so.
    private const int MaxQueued = 50;

    // A small pause between two posts: Discord allows about five a second per webhook, and a death feed has no hurry.
    private static readonly TimeSpan PostGap = TimeSpan.FromMilliseconds(700);

    private static readonly Channel<Outgoing> queue = Channel.CreateUnbounded<Outgoing>(new UnboundedChannelOptions { SingleReader = true });
    // Not readonly only so that a test can hand in a client that never leaves the machine.
    private static HttpClient http = DiscordWebhook.CreateClient();
    private static int queued;
    private static int posted;
    private static int failed;
    private static bool pumpStarted;

    private static void StartPump()
    {
        if (pumpStarted) return;
        pumpStarted = true;
        _ = Task.Run(Pump);
    }

    private static void Enqueue(Outgoing item)
    {
        if (Interlocked.Increment(ref queued) > MaxQueued)
        {
            Interlocked.Decrement(ref queued);
            log("DISCORD", "queue full (" + MaxQueued + " waiting): not posted: " + item.Info.Description);
            return;
        }
        queue.Writer.TryWrite(item);
    }

    private static async Task Pump()
    {
        await foreach (Outgoing item in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await Post(item).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                log("DISCORD", "could not post " + item.Info.Description + ": " + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                Interlocked.Decrement(ref queued);
            }
            await Task.Delay(PostGap).ConfigureAwait(false);
        }
    }

    private static async Task Post(Outgoing item)
    {
        // Read again here, not when the death happened: the host may have changed the sentence or switched the feed off meanwhile.
        DiscordSettings settings = DiscordSettingsFile.Current;
        if (!settings.Ready)
        {
            log("DISCORD", "not posted (the feed is off now): " + item.Info.Description);
            return;
        }

        DeathClipInfo info = item.Info;
        var facts = new DiscordDeathFacts
        {
            Player = info.Player, Plane = info.Plane, PlaneLevel = info.PlaneLevel, PilotLevel = info.PilotLevel,
            Place = info.Place, Where = info.Where, Reason = info.Reason, LostItems = item.LostItems
        };
        string content = DiscordDeathText.Compose(settings, facts);
        byte[]? gif = ReadGif(item.GifPath, settings.MaxUploadMegabytes);

        DiscordResult result = await DiscordWebhook.SendAsync(http, settings.WebhookUrl,
            new DiscordPost { Content = content, UserName = settings.BotName, File = gif }).ConfigureAwait(false);
        bool withGif = gif != null;

        // Discord takes less than the host's limit (a smaller server): the death is still posted, as text.
        if (!result.Ok && result.Failure == DiscordFailure.TooBig && gif != null)
        {
            log("DISCORD", "Discord does not take a GIF of " + gif.Length / 1024 + " KB here: posting the text only (lower maxUploadMegabytes in discord.json)");
            withGif = false;
            result = await DiscordWebhook.SendAsync(http, settings.WebhookUrl,
                new DiscordPost { Content = content, UserName = settings.BotName }).ConfigureAwait(false);
        }

        if (result.Ok)
        {
            Interlocked.Increment(ref posted);
            log("DISCORD", "posted: " + info.Description + (withGif ? " (with its GIF, " + gif!.Length / 1024 + " KB)" : " (text only)"));
        }
        else
        {
            Interlocked.Increment(ref failed);
            log("DISCORD", "could not post " + info.Description + ": " + result.Failure + (result.Detail.Length > 0 ? " (" + result.Detail + ")" : ""));
        }
        WriteStatus(info, result, withGif);
    }

    // The GIF as bytes, or null when there is none, it is over the host's limit or it cannot be read (the death is then posted as text).
    private static byte[]? ReadGif(string? path, int limitMegabytes)
    {
        if (path == null) return null;
        try
        {
            long limit = limitMegabytes * 1024L * 1024L;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length == 0) return null;
            if (stream.Length > limit)
            {
                log("DISCORD", "the GIF is " + stream.Length / 1024 + " KB, over maxUploadMegabytes (" + limitMegabytes + "): posting the text only");
                return null;
            }
            var bytes = new byte[stream.Length];
            int read = 0;
            while (read < bytes.Length)
            {
                int n = stream.Read(bytes, read, bytes.Length - read);
                if (n <= 0) break;
                read += n;
            }
            if (read < bytes.Length || bytes.Length < 6 || bytes[0] != (byte)'G' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F') return null;
            return bytes;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            log("DISCORD", "could not read the GIF (" + e.Message + "): posting the text only");
            return null;
        }
    }

    // discord-status.json: how the last post went, for the launcher's Discord tab (written next to discord.json; it holds no address).
    private static void WriteStatus(DeathClipInfo info, DiscordResult result, bool withGif)
    {
        try
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "discord-status.json");
            string json = JsonSerializer.Serialize(new
            {
                time = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                ok = result.Ok,
                failure = result.Ok ? "" : result.Failure.ToString(),
                detail = result.Ok ? "" : result.Detail,
                text = info.Description,
                withGif,
                posted,
                failed
            }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e)
        {
            log("DISCORD", "could not write discord-status.json: " + e.Message);
        }
    }
}
