using System.Collections.Concurrent;
using System.Text.Json;
using Lidgren.Network;
using SteambirdsShared;

// Death clips: the GIF of a player's death, kept by the host. The player's own game records it (the Quieter plugin turns on the game's GIF
// recorder, QuieterPlugin\GifRecorder.cs and GifClips.cs) and keeps it in its own folder; this is only the host's copy of the deaths of
// players who joined from another PC.
//
// Flow:
//   Game.RecordDeath -> Died: takes a snapshot (player, plane, level, place) and keeps it waiting for that login session (3 minutes).
//   The player's game POSTs the GIF to /ozy/revive/death_clip with its login ticket (X-Session) and how long ago the plane was destroyed
//   (X-Death-Age-Ms) -> ReceiveAsync matches it to the waiting death, checks it and writes <id>.gif and <id>.json in death-clips ->
//   Prune keeps the folder inside death-clips.json's limits.
// The server never asks for a clip and never takes one without a death it saw: a clip with no waiting death, a second clip for the same
// death, a game with no login session, or one running on this PC (its clip is in its own folder, which the host's launcher reads, so
// nothing is copied twice) is refused. Server > Deaths of the launcher reads this folder (and the host's own game's folder) directly.
// The Discord feed (Admin\DeathDiscord.cs) hangs on the same two moments: Died (the death is known) and the end of ReceiveAsync (the GIF is here).
public static partial class DeathClips
{
    public const string Folder = "death-clips";

    // The game of a player on the host's own PC calls the same address; the plugin only asks it for the path under /ozy.
    public const string Route = "/ozy/revive/death_clip";

    private static readonly TimeSpan WaitLife = TimeSpan.FromMinutes(3);

    // How far apart (milliseconds) the death the server saw and the death the game says it is sending may be.
    private const double MatchWithinMs = 15000;

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private sealed class Waiting
    {
        public DeathClipInfo Info = new DeathClipInfo();
        public DateTime ExpiresAt;
    }

    // Deaths whose clip has not come yet, by login ticket.
    private static readonly Dictionary<string, List<Waiting>> waiting = new Dictionary<string, List<Waiting>>(StringComparer.Ordinal);
    private static readonly object waitingGate = new object();
    private static readonly object folderGate = new object();
    private static int counter;
    private static Action<string, string> log = (_, _) => { };

    public static string FolderPath => Path.Combine(Directory.GetCurrentDirectory(), Folder);

    // The server keeps death clips (what GET /revive/info tells the games).
    public static bool Accepting => DeathClipSettingsFile.Current.Enabled;

    public static void Start(Action<string, string> logger)
    {
        log = logger;
        DeathClipSettingsFile.Start(logger);
        // The Discord feed of the deaths (Admin\DeathDiscord.cs, discord.json).
        DeathDiscord.Start(logger);
    }

    // The plane of this player was destroyed (Game.RecordDeath, before the account loses the plane, so the level is still known).
    // Never throws: a clip must not get in the way of the death itself. Returns the id of the death when it was noted (for a clip, the Discord
    // feed or both), else null: Game.RecordDeath hands that id to ItemsLost once the account has lost the plane's items.
    public static string? Died(NetConnection connection, string rawRole, string? characterId, string? planeClass, long peer,
        int reasonCode, bool hasPosition, float x, float y)
    {
        try
        {
            DeathClipSettings settings = DeathClipSettingsFile.Current;
            string role = rawRole.Trim('[', ']');
            bool combatSim = CombatSimServer.IsSimRole(rawRole);

            PlayerSession? session = PlayerSessions.Of(connection);
            if (session == null) return null;
            bool fromThisPc = session.FromThisPc;

            // The copy of the clip: only for a game on another PC (a game on the host's own PC keeps its clip in its own folder, nothing
            // is waiting for a copy), only when the host keeps clips, and not for practice rooms unless the host asks for them.
            bool keepClip = settings.Enabled && !fromThisPc && (combatSim ? settings.CombatSim : role != "tutorial" || settings.Tutorial);
            // The Discord feed has its own switches (discord.json) and posts the death with a GIF, or as text when there is none.
            DiscordSettings? feed = DeathDiscord.SettingsFor(role, combatSim, fromThisPc);
            if (!keepClip && feed == null) return null;

            string planeName = "";
            int planeLevel = 0;
            int pilotLevel = 0;
            using (Accounts.Scope scope = Accounts.UseFor(connection))
            {
                pilotLevel = Accounts.Pilot().Level;
                Accounts.SavedPlane? plane = Accounts.GetPlane(characterId);
                string language = Game.GetLanguage(connection);
                if (plane != null)
                {
                    planeLevel = plane.Level;
                    planeName = ProgressionData.ClassDisplayName(plane.Class, plane.Variant, language);
                }
                else if (!string.IsNullOrEmpty(planeClass))
                {
                    planeName = ProgressionData.ClassDisplayName(planeClass, "default", language);
                }
            }

            (string place, string where) = combatSim ? ("combatsim", "Combat Sim") : PlayerStatus.PlaceOf(role, peer, session);
            DateTime now = DateTime.UtcNow;
            // The id is plain ASCII (the player's name is not in it) and unique for this run: it is a file name.
            string id = "death" + now.ToString("yyyyMMddHHmmss") + Interlocked.Increment(ref counter).ToString("D4");

            var info = new DeathClipInfo
            {
                Id = id,
                Time = now,
                Player = session.Name,
                Plane = planeName,
                PlaneLevel = planeLevel,
                PilotLevel = pilotLevel,
                Place = place,
                Where = where,
                Reason = CopperReader.Name(CopperReader.DeathReasonNames, reasonCode),
                X = hasPosition ? x : 0f,
                Y = hasPosition ? y : 0f
            };
            info.Description = Describe(info);

            // Before the clip can arrive: the feed must already wait for it when the game's POST comes.
            if (feed != null) DeathDiscord.Died(info, feed, fromThisPc, uploadComes: keepClip);
            if (!keepClip) return id;

            lock (waitingGate)
            {
                foreach (string ticket in waiting.Keys.ToList())
                {
                    waiting[ticket].RemoveAll(w => w.ExpiresAt < now);
                    if (waiting[ticket].Count == 0) waiting.Remove(ticket);
                }
                if (!waiting.TryGetValue(session.Ticket, out List<Waiting>? list))
                    waiting[session.Ticket] = list = new List<Waiting>();
                list.Add(new Waiting { Info = info, ExpiresAt = now + WaitLife });
            }
            return id;
        }
        catch (Exception e)
        {
            log("DEATHCLIP", "could not note a death for its clip: " + e.GetType().Name + " " + e.Message);
            return null;
        }
    }

    // The account has lost the plane's items (Game.RecordDeath, after InventoryHandler.PlaneDestroyed): the Discord feed can say which ones.
    // noted is what Died returned; an empty list means nothing was lost. Never throws.
    public static void ItemsLost(string? noted, IReadOnlyList<string> items)
    {
        if (noted != null) DeathDiscord.ItemsLost(noted, items);
    }

    // "John Doe died in the Bomb Factory at level 12" (the plane's level).
    public static string Describe(DeathClipInfo info)
    {
        string text = info.Player + " died";
        if (info.Where.Length > 0 || info.Place.Length > 0) text += " in " + DiscordDeathText.ThePlaceName(info.Place, info.Where);
        if (info.PlaneLevel > 0) text += " at level " + info.PlaneLevel;
        return text;
    }

    // The game POSTed the GIF of a death. The answer is the HTTP status and a small JSON: 200 saved, 401 no login session, 403 the game is on this
    // PC, 404 no death of this player is waiting for a clip, 413 bigger than maxClipMegabytes, 415 not a GIF, 503 the host turned clips off.
    public static async Task<(int Status, object Answer)> ReceiveAsync(HttpContext context)
    {
        DeathClipSettings settings = DeathClipSettingsFile.Current;
        if (!settings.Enabled) return (503, new { ok = false, error = "disabled" });

        HttpRequest request = context.Request;
        PlayerSession? session = PlayerSessions.ByTicket(request.Headers["X-Session"].ToString());
        if (session == null) return (401, new { ok = false, error = "no_session" });
        if (session.FromThisPc || PlayerSessions.IsThisPc(context.Connection.RemoteIpAddress))
            return (403, new { ok = false, error = "this_pc" });

        long limit = settings.MaxClipMegabytes * 1024L * 1024L;
        if (request.ContentLength > limit)
        {
            log("DEATHCLIP", "clip of " + session.Name + " refused: " + request.ContentLength + " bytes is over the limit of " + limit);
            return (413, new { ok = false, error = "too_big" });
        }

        double ageMs = double.TryParse(request.Headers["X-Death-Age-Ms"].ToString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double asked) ? Math.Max(0, asked) : -1;
        Waiting? death = TakeWaiting(session.Ticket, ageMs);
        if (death == null)
        {
            log("DEATHCLIP", "clip of " + session.Name + " refused: no death of theirs is waiting for one (a practice room, an older death or a repeated send)");
            return (404, new { ok = false, error = "no_recent_death" });
        }

        DeathClipInfo info = death.Info;
        string folder = FolderPath;
        Directory.CreateDirectory(folder);
        string part = Path.Combine(folder, info.Id + ".part");
        long total = 0;
        byte[] head = new byte[4];
        int headLength = 0;
        try
        {
            await using (FileStream file = File.Create(part))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await request.Body.ReadAsync(buffer.AsMemory())) > 0)
                {
                    if (headLength < head.Length)
                    {
                        int take = Math.Min(head.Length - headLength, read);
                        Array.Copy(buffer, 0, head, headLength, take);
                        headLength += take;
                    }
                    total += read;
                    if (total > limit)
                    {
                        log("DEATHCLIP", "clip of " + session.Name + " refused: more than " + limit + " bytes");
                        file.Close();
                        File.Delete(part);
                        return (413, new { ok = false, error = "too_big" });
                    }
                    await file.WriteAsync(buffer.AsMemory(0, read));
                }
            }

            if (total == 0 || headLength < 4 || head[0] != (byte)'G' || head[1] != (byte)'I' || head[2] != (byte)'F')
            {
                log("DEATHCLIP", "clip of " + session.Name + " refused: not a GIF (" + total + " bytes)");
                File.Delete(part);
                return (415, new { ok = false, error = "not_gif" });
            }

            info.Bytes = total;
            lock (folderGate)
            {
                File.Move(part, Path.Combine(folder, info.Id + ".gif"), overwrite: true);
                File.WriteAllText(Path.Combine(folder, info.Id + ".json"), JsonSerializer.Serialize(info, JsonOptions));
                Prune();
            }
            log("DEATHCLIP", "saved the clip: " + info.Description + " (" + total / 1024 + " KB, " + Path.Combine(folder, info.Id + ".gif") + ")");
            // The Discord feed may be waiting for this GIF (it posts the death with it).
            DeathDiscord.GifSaved(info.Id, Path.Combine(folder, info.Id + ".gif"));
            return (200, new { ok = true, id = info.Id });
        }
        catch (Exception e)
        {
            log("DEATHCLIP", "could not save the clip of " + session.Name + ": " + e.GetType().Name + " " + e.Message);
            try { File.Delete(part); } catch { }
            return (500, new { ok = false, error = "server_error" });
        }
    }

    // The death of this login that the game says it is sending a clip of: the one whose time is closest to "now minus the age the game
    // reports" (within 15 seconds), or the newest one when the game does not say. The death leaves the list: one clip per death.
    private static Waiting? TakeWaiting(string ticket, double ageMs)
    {
        lock (waitingGate)
        {
            if (!waiting.TryGetValue(ticket, out List<Waiting>? list)) return null;
            DateTime now = DateTime.UtcNow;
            list.RemoveAll(w => w.ExpiresAt < now);

            Waiting? best = null;
            if (ageMs < 0)
            {
                best = list.OrderByDescending(w => w.Info.Time).FirstOrDefault();
            }
            else
            {
                DateTime target = now - TimeSpan.FromMilliseconds(ageMs);
                double bestGap = double.MaxValue;
                foreach (Waiting w in list)
                {
                    double gap = Math.Abs((w.Info.Time - target).TotalMilliseconds);
                    if (gap < bestGap && gap <= MatchWithinMs)
                    {
                        best = w;
                        bestGap = gap;
                    }
                }
            }

            if (best != null) list.Remove(best);
            if (list.Count == 0) waiting.Remove(ticket);
            return best;
        }
    }

    // Keeps the folder inside keepClips and keepDays. Called with folderGate held.
    private static void Prune()
    {
        try
        {
            DeathClipSettings settings = DeathClipSettingsFile.Current;
            List<DeathClipInfo> all = ReadAll();
            DateTime limit = settings.KeepDays > 0 ? DateTime.UtcNow.AddDays(-settings.KeepDays) : DateTime.MinValue;
            for (int i = 0; i < all.Count; i++)
            {
                if (i >= settings.KeepClips || all[i].Time < limit) Delete(all[i].Id);
            }
            // Slots that never got their file (a crash in the middle of an upload).
            foreach (string stray in Directory.EnumerateFiles(FolderPath, "*.part"))
            {
                if (File.GetLastWriteTimeUtc(stray) < DateTime.UtcNow.AddHours(-1)) File.Delete(stray);
            }
        }
        catch (Exception e)
        {
            log("DEATHCLIP", "could not tidy the death-clips folder: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static void Delete(string id)
    {
        foreach (string extension in new[] { ".gif", ".json" })
        {
            try { File.Delete(Path.Combine(FolderPath, id + extension)); } catch { }
        }
    }

    // Every clip that has both its files, the newest first.
    internal static List<DeathClipInfo> ReadAll()
    {
        var all = new List<DeathClipInfo>();
        if (!Directory.Exists(FolderPath)) return all;
        foreach (string json in Directory.EnumerateFiles(FolderPath, "*.json"))
        {
            try
            {
                DeathClipInfo? info = JsonSerializer.Deserialize<DeathClipInfo>(File.ReadAllText(json), JsonOptions);
                if (info == null || info.Id.Length == 0) continue;
                if (!File.Exists(Path.Combine(FolderPath, info.Id + ".gif"))) continue;
                all.Add(info);
            }
            catch
            {
                // A file in the middle of being written, or edited by hand: left out of this list.
            }
        }
        all.Sort((a, b) => b.Time.CompareTo(a.Time));
        return all;
    }
}

// What the server knows about one death clip (the .json next to the .gif, and one entry of GET /revive/deaths).
public sealed class DeathClipInfo
{
    public string Id { get; set; } = "";

    // When the plane was destroyed (UTC).
    public DateTime Time { get; set; }

    public string Player { get; set; } = "";

    // The plane's class and variant as the player sees them ("Walker"), its level and the pilot's rank at the moment of the crash.
    public string Plane { get; set; } = "";
    public int PlaneLevel { get; set; }
    public int PilotLevel { get; set; }

    // "nexus", "world", "dungeon" or "tutorial", and the name of the place ("Bomb Factory").
    public string Place { get; set; } = "";
    public string Where { get; set; } = "";

    // The game's KillReason ("DestroyedFromDamage") and the last position the plane reported.
    public string Reason { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }

    public long Bytes { get; set; }

    // "John Doe died in the Bomb Factory at level 12".
    public string Description { get; set; } = "";
}
