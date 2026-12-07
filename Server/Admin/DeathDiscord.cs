using System.Globalization;
using System.Text.Json;
using SteambirdsShared;

// Discord feed of the deaths: every death on this server can be posted to a Discord channel as "John Doe died in the Bomb Factory at level 12", with the GIF
// of the death attached when there is one and as plain text when there is not. The host sets it up in the launcher (Server > Deaths > Discord,
// discord.json); the webhook address stays on the host's PC. docs\discord-deaths.md.
//
// Flow (the player's game is never asked for anything):
//   DeathClips.Died -> DeathDiscord.Died: the death is known. How it gets its GIF depends on where the player's game runs:
//     - on another PC: the game POSTs a copy to /ozy/revive/death_clip (DeathClips.ReceiveAsync); GifSaved hands it over;
//     - on this PC: the game keeps the GIF in its own folder (%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance); the folder is read in
//       place, nothing is copied, exactly like the launcher's Server > Deaths page does;
//     - no GIF wanted (sendGif off, gifWaitSeconds 0, or the host keeps no death clips): nothing is waited for.
//   Deliver waits at most gifWaitSeconds for the GIF, then puts the death in the queue with the GIF or without it.
//   Pump (DeathDiscord.Sender.cs) posts the queue one message at a time, so a burst of deaths cannot flood the webhook.
// Nothing here can stop or slow a death: the work is on its own tasks and every failure only goes to the log.
public static partial class DeathDiscord
{
    private enum GifSource { None, Upload, LocalFolder }

    // Deaths whose uploaded GIF has not come yet, by death id.
    private static readonly Dictionary<string, TaskCompletionSource<string?>> expecting = new Dictionary<string, TaskCompletionSource<string?>>(StringComparer.Ordinal);
    // Deaths whose lost items are not known yet, by death id (Game.RecordDeath tells them right after the account lost the plane's items).
    private static readonly Dictionary<string, TaskCompletionSource<IReadOnlyList<string>>> expectingItems = new Dictionary<string, TaskCompletionSource<IReadOnlyList<string>>>(StringComparer.Ordinal);
    private static readonly object expectingGate = new object();

    // The items are told a few microseconds after the death is noted (the same call of Game.RecordDeath); this is only for the day that call fails.
    private static readonly TimeSpan ItemsWait = TimeSpan.FromSeconds(5);
    private static Action<string, string> log = (_, _) => { };

    public static void Start(Action<string, string> logger)
    {
        log = logger;
        DiscordSettingsFile.Start(logger);
        StartPump();
    }

    // The settings when the feed would post a death of this kind, else null (switched off, no valid address, practice room, or the host's own
    // game when the host asked for those not to be posted).
    internal static DiscordSettings? SettingsFor(string role, bool combatSim, bool fromThisPc)
    {
        DiscordSettings settings = DiscordSettingsFile.Current;
        if (!settings.Ready) return null;
        if (combatSim) { if (!settings.CombatSim) return null; }
        else if (role == "tutorial" && !settings.Tutorial) return null;
        if (fromThisPc && !settings.OwnDeaths) return null;
        return settings;
    }

    // A plane of this server was destroyed. uploadComes: the player's game is on another PC and the host keeps death clips, so the game will
    // POST the GIF (DeathClips has a waiting entry for it).
    internal static void Died(DeathClipInfo info, DiscordSettings settings, bool fromThisPc, bool uploadComes)
    {
        try
        {
            GifSource source = !settings.SendGif || settings.GifWaitSeconds <= 0 ? GifSource.None
                : fromThisPc ? GifSource.LocalFolder
                : uploadComes ? GifSource.Upload
                : GifSource.None;

            TaskCompletionSource<string?>? upload = null;
            if (source == GifSource.Upload)
            {
                upload = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (expectingGate) expecting[info.Id] = upload;
            }

            var items = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (expectingGate) expectingItems[info.Id] = items;

            int wait = settings.GifWaitSeconds;
            _ = Task.Run(() => Deliver(info, source, upload, items, wait));
        }
        catch (Exception e)
        {
            log("DISCORD", "could not note a death for Discord: " + e.GetType().Name + " " + e.Message);
        }
    }

    // The account lost the plane's items (an empty list: none, or none worth naming): the death waiting for them can be posted.
    internal static void ItemsLost(string id, IReadOnlyList<string> items)
    {
        TaskCompletionSource<IReadOnlyList<string>>? waiting;
        lock (expectingGate)
        {
            if (!expectingItems.Remove(id, out waiting)) return;
        }
        waiting.TrySetResult(items);
    }

    // DeathClips.ReceiveAsync kept the GIF of a death: the death waiting for it (if it still waits) gets the file.
    internal static void GifSaved(string id, string path)
    {
        TaskCompletionSource<string?>? upload;
        lock (expectingGate)
        {
            if (!expecting.Remove(id, out upload)) return;
        }
        upload.TrySetResult(path);
    }

    private static async Task Deliver(DeathClipInfo info, GifSource source, TaskCompletionSource<string?>? upload,
        TaskCompletionSource<IReadOnlyList<string>> itemsTold, int waitSeconds)
    {
        string? gif = null;
        IReadOnlyList<string> lost = Array.Empty<string>();
        try
        {
            if (source == GifSource.Upload && upload != null)
            {
                Task finished = await Task.WhenAny(upload.Task, Task.Delay(TimeSpan.FromSeconds(waitSeconds))).ConfigureAwait(false);
                lock (expectingGate) expecting.Remove(info.Id);
                if (finished == upload.Task) gif = await upload.Task.ConfigureAwait(false);
            }
            else if (source == GifSource.LocalFolder)
            {
                gif = await WaitForLocalGif(info, waitSeconds).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            log("DISCORD", "waiting for the GIF of " + info.Player + " failed: " + e.GetType().Name + " " + e.Message);
        }

        try
        {
            Task finished = await Task.WhenAny(itemsTold.Task, Task.Delay(ItemsWait)).ConfigureAwait(false);
            if (finished == itemsTold.Task) lost = await itemsTold.Task.ConfigureAwait(false);
            else log("DISCORD", "the items lost by " + info.Player + " were not told in time: the post has no list of them");
        }
        catch (Exception e)
        {
            log("DISCORD", "waiting for the lost items of " + info.Player + " failed: " + e.GetType().Name + " " + e.Message);
        }
        lock (expectingGate) expectingItems.Remove(info.Id);

        if (source != GifSource.None && gif == null)
            log("DISCORD", "no GIF of " + info.Description + " in " + waitSeconds + " s: it is posted as text only");
        Enqueue(new Outgoing(info, gif, lost));
    }

    // ------------------------------------------------------------------ the host's own game

    // %USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance: where the game on this PC keeps its GIFs (the Quieter plugin writes a
    // GifCapture-<time>.json next to each one, with kind, time and player).
    internal static string GameFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "SpryFox", "Steambirds Alliance");

    private static async Task<string?> WaitForLocalGif(DeathClipInfo info, int waitSeconds)
    {
        DateTime until = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (true)
        {
            string? found = FindLocalGif(info, GameFolder);
            if (found != null) return found;
            if (DateTime.UtcNow >= until) return null;
            await Task.Delay(1000).ConfigureAwait(false);
        }
    }

    // The GIF the game on this PC saved for this death: kind "death", saved within 15 seconds of the death the server saw, by this player.
    internal static string? FindLocalGif(DeathClipInfo info, string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            DateTime notBefore = info.Time.AddMinutes(-1);
            foreach (string json in Directory.EnumerateFiles(folder, "GifCapture-*.json")
                         .Select(path => (Path: path, Written: File.GetLastWriteTimeUtc(path)))
                         .Where(f => f.Written >= notBefore)
                         .OrderByDescending(f => f.Written)
                         .Take(20)
                         .Select(f => f.Path))
            {
                string gif = Path.ChangeExtension(json, ".gif");
                if (!File.Exists(gif)) continue;
                try
                {
                    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(json));
                    JsonElement r = document.RootElement;
                    if (r.ValueKind != JsonValueKind.Object) continue;
                    if (!Is(r, "kind", "death")) continue;
                    if (r.TryGetProperty("player", out JsonElement player) && player.ValueKind == JsonValueKind.String &&
                        (player.GetString() ?? "").Length > 0 && !string.Equals(player.GetString(), info.Player, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!r.TryGetProperty("time", out JsonElement time) || time.ValueKind != JsonValueKind.String ||
                        !DateTime.TryParse(time.GetString(), CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime savedAt)) continue;
                    if (Math.Abs((savedAt - info.Time).TotalSeconds) > 15) continue;
                    return gif;
                }
                catch (Exception e) when (e is JsonException || e is IOException)
                {
                    // Being written, or edited by hand: the next look sees it whole.
                }
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            // The folder is not readable (the server runs as another user): the death is posted as text.
        }
        return null;
    }

    private static bool Is(JsonElement r, string name, string value) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String &&
        string.Equals(v.GetString(), value, StringComparison.OrdinalIgnoreCase);
}
