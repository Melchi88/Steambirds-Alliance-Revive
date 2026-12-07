using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Text;
using System.Threading;
using Backend;
using BepInEx.Logging;
using HarmonyLib;

// 1.31.0: what happens to a GIF after the game saved it (the recorder itself is in GifRecorder.cs).
//
//  - Every GIF the game saves for the player (the Capture GIF key, and the clip of a destroyed plane) stays in the game's data folder,
//    %USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\GifCapture-<time>.gif, with a small GifCapture-<time>.json next to it that says
//    what it is: a death or a clip saved by key, when, where in the game (the place, the dungeon's name), the plane and its level, and which
//    server the player was on. The launcher's Client > GIFs page lists them. The game's own death flow uploads the clip to the server's
//    upload folder and deletes the file (TriggerDeathGif -> SBABackendHelper.CreateUserUpload "death", deleteOnComplete); that upload is
//    replaced here (BeforeUpload), because the game's own "death" upload is off in build 201219 (config global.captureAndUploadDeathGif is
//    false; GameConfigTweaks.cs turns it on while the recorder is on) and, turned on, it would delete the player's own copy.
//  - A death clip is also sent to the server the player is on, as a copy, when that server keeps death clips (GET /revive/info says
//    "deathClips": true) and is not on this PC: POST <OZY_URL>/revive/death_clip with the game's login ticket (X-Session) and how long ago the
//    plane was destroyed (X-Death-Age-Ms), so the host can match the clip to the death it saw. On the host's own PC nothing is sent: the
//    host's launcher (Server > Deaths) reads this folder. A clip saved by key is never sent.
//  - A bug or abuse report's clip (TriggerBugGif) is left to the game: it uploads it and deletes it, and no json is written for it.
public static class GifClips
{
    private sealed class Clip
    {
        public string Kind = "clip";          // "death" or "clip"
        public DateTime TimeUtc = DateTime.UtcNow;
        public string Player = "";
        public string Plane = "";             // the plane class id ("heavy_fighter")
        public int PlaneLevel;
        public string Place = "";             // the server role: nexus, world, dungeon, tutorial, combatsim
        public string Where = "";             // the dungeon's name
        public string Reason = "";            // the game's KillReason ("DestroyedFromDamage")
        public string Server = "";            // host:port of the server's HTTP API
        public bool Local;                    // the server runs on this PC
        public bool Sent;                     // a copy reached the host's death-clips folder
    }

    private static ManualLogSource log;
    private static readonly object gate = new object();
    private static readonly Dictionary<string, Clip> saved = new Dictionary<string, Clip>(StringComparer.OrdinalIgnoreCase);
    private static Clip pendingDeath;
    private static bool savingDeath;
    private static bool savingBug;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            Patch(harmony, AccessTools.Method(typeof(GameClient), "OnPlayerPlaneDied"), nameof(BeforePlaneDied), null);
            Patch(harmony, AccessTools.Method(typeof(GameClient), "TriggerDeathGif"), nameof(BeforeDeathGif), nameof(AfterDeathGif));
            Patch(harmony, AccessTools.Method(typeof(GameClient), "TriggerBugGif"), nameof(BeforeBugGif), nameof(AfterBugGif));
            Patch(harmony, AccessTools.Method(typeof(SBABackendHelper), "CreateUserUpload"), nameof(BeforeUpload), null);
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: not all patches applied: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static void Patch(Harmony harmony, MethodBase method, string prefix, string finalizer)
    {
        if (method == null)
        {
            log.LogWarning("GIF clips: " + prefix + " has no method to patch (the game build changed?).");
            return;
        }
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(GifClips), prefix),
            finalizer: finalizer == null ? null : new HarmonyMethod(typeof(GifClips), finalizer));
    }

    // ------------------------------------------------------------------ what the game does

    // The plane is destroyed: the game is about to forget the plane record, so what the clip says about the plane is taken now.
    private static void BeforePlaneDied(GameClient __instance, KillReason reason)
    {
        try
        {
            if (!KillInfo.reasonIsDestroyed(reason)) return;
            Clip clip = Snapshot(__instance, "death");
            clip.Reason = reason.ToString();
            lock (gate) pendingDeath = clip;
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: the death was not noted: " + e.GetType().Name + " " + e.Message);
        }
    }

    // TriggerDeathGif and TriggerBugGif call SaveGif at once, so a flag around them says which clip SaveGif is saving.
    private static void BeforeDeathGif() { savingDeath = true; }
    private static void AfterDeathGif() { savingDeath = false; }
    private static void BeforeBugGif() { savingBug = true; }
    private static void AfterBugGif() { savingBug = false; }

    // Called by GifRecorder's prefix of GameClient.SaveGif: the callback also writes the json next to the file.
    internal static void Wrap(GameClient client, ref Action<string> callback)
    {
        if (savingBug) return;
        try
        {
            Clip clip = null;
            if (savingDeath)
            {
                lock (gate)
                {
                    clip = pendingDeath;
                    pendingDeath = null;
                }
            }
            if (clip == null) clip = Snapshot(client, savingDeath ? "death" : "clip");

            Action<string> original = callback;
            callback = filename =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(filename))
                    {
                        lock (gate) saved[filename] = clip;
                        WriteSidecar(filename, clip);
                    }
                }
                catch (Exception e)
                {
                    log.LogWarning("GIF clips: the details of " + filename + " were not saved: " + e.GetType().Name + " " + e.Message);
                }
                if (original != null) original(filename);
            };
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: not wrapped: " + e.GetType().Name + " " + e.Message);
        }
    }

    // SBABackendHelper.CreateUserUpload for a death clip. False = the game's own upload (and the delete of the file) does not run.
    private static bool BeforeUpload(string path, string file, ref UTask<string> __result)
    {
        if (path != "death") return true;
        try
        {
            Offer(file);
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: the death clip was not offered to the server: " + e.GetType().Name + " " + e.Message);
        }
        var done = new UTask<string>("DeathClip");
        done.CompleteResult(null);
        __result = done;
        return false;
    }

    // ------------------------------------------------------------------ what the clip says

    private static Clip Snapshot(GameClient client, string kind)
    {
        var clip = new Clip { Kind = kind, TimeUtc = DateTime.UtcNow };
        try
        {
            PlayerRecord record = client != null ? client.GetLocalPlayerRecord() : null;
            if (record != null)
            {
                if (record.playerData != null) clip.Player = record.playerData.playerName ?? "";
                PlaneRecord plane = record.currentPlaneRecord;
                if (plane != null)
                {
                    clip.Plane = plane.planeClass ?? "";
                    clip.PlaneLevel = plane.level;
                }
            }
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: the plane of the clip is unknown: " + e.GetType().Name + " " + e.Message);
        }

        try
        {
            if (client != null)
            {
                clip.Place = client.ConnectedServerRole.ToString().ToLowerInvariant();
                if (clip.Place == "dungeon")
                {
                    string name = TextMachine.GetDungeonNameOrNull(client.ConnectedServerScenario);
                    if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(client.ConnectedServerProcName))
                        name = TextMachine.GetReadableServerName(client.ConnectedServerProcName);
                    clip.Where = name ?? "";
                }
            }
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: the place of the clip is unknown: " + e.GetType().Name + " " + e.Message);
        }

        try
        {
            string ozy = AbuseReportRelay.OzyBase();
            Uri uri;
            if (ozy.Length > 0 && Uri.TryCreate(ozy, UriKind.Absolute, out uri))
            {
                clip.Server = uri.Host + ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
                clip.Local = IsThisPc(uri.Host);
            }
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: the server of the clip is unknown: " + e.GetType().Name + " " + e.Message);
        }
        return clip;
    }

    // The server's address is this PC: loopback, "localhost" or one of the addresses of this PC's own network cards (a LAN or VPN address).
    private static bool IsThisPc(string host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        IPAddress ip;
        if (!IPAddress.TryParse(host, out ip)) return false;
        if (IPAddress.IsLoopback(ip)) return true;
        try
        {
            foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
            {
                foreach (UnicastIPAddressInformation own in card.GetIPProperties().UnicastAddresses)
                    if (own.Address.Equals(ip)) return true;
            }
        }
        catch { }
        return false;
    }

    private static void WriteSidecar(string gifPath, Clip clip)
    {
        string json = "{" +
            AbuseReportRelay.Pair("kind", clip.Kind) + "," +
            AbuseReportRelay.Pair("time", clip.TimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)) + "," +
            AbuseReportRelay.Pair("player", clip.Player) + "," +
            AbuseReportRelay.Pair("plane", clip.Plane) + "," +
            "\"planeLevel\":" + clip.PlaneLevel.ToString(CultureInfo.InvariantCulture) + "," +
            AbuseReportRelay.Pair("place", clip.Place) + "," +
            AbuseReportRelay.Pair("where", clip.Where) + "," +
            AbuseReportRelay.Pair("reason", clip.Reason) + "," +
            AbuseReportRelay.Pair("server", clip.Server) + "," +
            "\"local\":" + (clip.Local ? "true" : "false") + "," +
            "\"sent\":" + (clip.Sent ? "true" : "false") +
            "}";

        string path = Path.ChangeExtension(gifPath, ".json");
        string temp = path + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
    }

    // ------------------------------------------------------------------ the copy for the server

    private static void Offer(string file)
    {
        Clip clip;
        lock (gate)
        {
            if (!saved.TryGetValue(file, out clip)) return;
            saved.Remove(file);
        }

        if (clip.Local)
        {
            log.LogInfo("Death clip saved on this PC (the server is here too, so nothing is sent): " + file);
            return;
        }
        string ozy = AbuseReportRelay.OzyBase();
        GameClient client = GameClient.Instance;
        string ticket = client != null && client.Persist != null ? client.Persist.ClientSession_GetSessionTicket() ?? "" : "";
        if (ozy.Length == 0 || ticket.Length == 0)
        {
            log.LogInfo("Death clip saved on this PC; it was not sent: the game has no server address or login.");
            return;
        }
        ThreadPool.QueueUserWorkItem(_ => Send(file, clip, ozy, ticket));
    }

    private static void Send(string file, Clip clip, string ozy, string ticket)
    {
        try
        {
            string info = Get(ozy + "/revive/info");
            if (info == null || info.IndexOf("\"deathClips\":true", StringComparison.Ordinal) < 0)
            {
                log.LogInfo("Death clip stays on this PC: the server does not keep death clips.");
                return;
            }

            byte[] body = File.ReadAllBytes(file);
            var request = (HttpWebRequest)WebRequest.Create(ozy + "/revive/death_clip");
            request.Method = "POST";
            request.ContentType = "image/gif";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.ServicePoint.Expect100Continue = false;
            request.Headers["X-Session"] = ticket;
            request.Headers["X-Death-Age-Ms"] = ((long)(DateTime.UtcNow - clip.TimeUtc).TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
            request.ContentLength = body.Length;
            using (Stream stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                clip.Sent = true;
                WriteSidecar(file, clip);
                log.LogInfo("Death clip sent to the server (" + body.Length / 1024 + " KB): " + response.StatusCode + ".");
            }
        }
        catch (WebException e)
        {
            var response = e.Response as HttpWebResponse;
            if (response == null)
            {
                log.LogWarning("Death clip could not reach the server: " + e.Message);
                return;
            }
            // The server answers 403 to a game on its own PC: this clip belongs to the host's launcher, not to a copy.
            if ((int)response.StatusCode == 403)
            {
                clip.Local = true;
                try { WriteSidecar(file, clip); } catch { }
                log.LogInfo("Death clip stays on this PC: the server says the game runs on its own PC.");
                return;
            }
            log.LogInfo("The server did not keep the death clip: " + (int)response.StatusCode + " " + response.StatusDescription + ".");
        }
        catch (Exception e)
        {
            log.LogWarning("Death clip not sent: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static string Get(string url)
    {
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = 5000;
            request.ReadWriteTimeout = 5000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
                return reader.ReadToEnd();
        }
        catch
        {
            return null;
        }
    }
}
