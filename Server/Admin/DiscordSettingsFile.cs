using SteambirdsShared;

// discord.json of the host (Shared\Discord\DiscordSettings.cs): read when the server starts and again when the file changes (checked at most once
// a second). Unlike the other host settings the server never makes this file: it holds the webhook address, a password for the Discord channel, and
// the launcher's Server > Deaths > Discord tab is where it is written. No file means the feed is off. The address is never logged whole.
public static class DiscordSettingsFile
{
    private static readonly object gate = new object();
    private static DiscordSettings current = new DiscordSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), DiscordSettings.FileName);

    public static DiscordSettings Current
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddSeconds(1);
                    ReloadIfChanged(false);
                }
                return current;
            }
        }
    }

    public static void Start(Action<string, string> logger)
    {
        lock (gate)
        {
            log = logger;
            ReloadIfChanged(true);
        }
    }

    private static void ReloadIfChanged(bool atStart)
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                // The file was removed: the feed is off again.
                if (readAt != DateTime.MinValue)
                {
                    readAt = DateTime.MinValue;
                    current = new DiscordSettings();
                    log("DISCORD", DiscordSettings.FileName + " is gone: the Discord feed is off");
                }
                return;
            }

            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;

            DiscordSettings read = DiscordSettings.Parse(File.ReadAllText(FilePath));
            current = read;
            string state = !read.Enabled ? "OFF"
                : read.Ready ? "on, posting to " + DiscordWebhook.Mask(read.WebhookUrl)
                : "on, but the webhook address is missing or is not a Discord webhook: nothing is posted";
            log("DISCORD", (atStart ? "" : "read again: ") + DiscordSettings.FileName + ": feed " + state +
                (read.Enabled ? ", GIF " + (read.SendGif ? "attached when there is one (waits up to " + read.GifWaitSeconds + " s)" : "never attached") : ""));
        }
        catch (Exception e)
        {
            log("DISCORD", "error in " + DiscordSettings.FileName + " (" + e.Message + "): keeping the previous settings");
        }
    }
}
