using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Text;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using Moments.Encoder;
using UnityEngine;

// What happens to a GIF of the player (the recorder itself is switched on in GifRecorder.cs).
//
//  - Every GIF the game saves for the player (the Capture GIF key, and the clip of a destroyed plane) stays in the game's data folder,
//    %USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\GifCapture-<time>.gif, with a small GifCapture-<time>.json next to it that says
//    what it is: a death or a clip saved by key, when, where in the game (the place, the dungeon's name), the plane and its level, and which
//    server the player was on. The launcher's Client > GIFs page lists them, and the server on this PC reads the deaths there (its Discord feed).
//  - 1.31.1: the GIF of a death is made here, not by the game. The game's own flow (OnPlayerPlaneDied -> 0.4 s -> TriggerDeathGif ->
//    Recorder.Save) turns the recorded pictures into GIF frames in a coroutine of the camera's recorder, one picture per frame, and only then
//    starts the encoder; a dungeon sends the player back to the Nexus about 2.5 s after the crash, and in that switch the clip never got
//    written (no file, no word in the log: the host's own deaths, all in dungeons, never had a GIF). Here the pictures are copied out of the
//    recorder in one go, 0.4 s after the crash like the game did, and a thread of this plugin encodes and writes the file, so nothing of it
//    depends on the camera, a coroutine or the server switch. The game's TriggerDeathGif does nothing any more (it would upload the file to
//    the original developer's backend and delete it). Every death says in the log what became of its GIF.
//  - A death clip is also sent to the server the player is on, as a copy, when that server keeps death clips (GET /revive/info says
//    "deathClips": true) and is not on this PC: POST <OZY_URL>/revive/death_clip with the game's login ticket (X-Session) and how long ago the
//    plane was destroyed (X-Death-Age-Ms), so the host can match the clip to the death it saw. On the host's own PC nothing is sent: the
//    host's launcher (Server > Deaths) and the server's Discord feed read this folder. A clip saved by key is never sent.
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

    // The game waited this long after the crash before it saved the death GIF, so the explosion is in it.
    private const float DeathDelay = 0.4f;

    // The game calls OnPlayerPlaneDied twice for one crash (EntityHandler.LocalKillUnit, then GameClient itself); the second call no
    // longer has the plane, so it is the same death and is left out.
    private const float SameDeathWithin = 2f;

    private static ManualLogSource log;
    private static bool applied;
    private static bool savingBug;

    // The death whose GIF is due (main thread only).
    private static Clip pendingDeath;
    private static float deathDueAt;
    private static float lastDeathAt = -100f;

    // Moments.Recorder's own fields: the ring of pictures and the settings of the GIF.
    private static FieldInfo framesField;
    private static FieldInfo repeatField;
    private static FieldInfo qualityField;
    private static FieldInfo fpsField;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            framesField = AccessTools.Field(typeof(Moments.Recorder), "m_Frames");
            repeatField = AccessTools.Field(typeof(Moments.Recorder), "m_Repeat");
            qualityField = AccessTools.Field(typeof(Moments.Recorder), "m_Quality");
            fpsField = AccessTools.Field(typeof(Moments.Recorder), "m_FramePerSecond");
            if (framesField == null) log.LogWarning("GIF clips: Moments.Recorder.m_Frames not found, deaths get no GIF (the game build changed?).");

            Patch(harmony, AccessTools.Method(typeof(GameClient), "OnPlayerPlaneDied"), nameof(BeforePlaneDied), null);
            Patch(harmony, AccessTools.Method(typeof(GameClient), "TriggerDeathGif"), nameof(SkipGameDeathGif), null);
            Patch(harmony, AccessTools.Method(typeof(GameClient), "TriggerBugGif"), nameof(BeforeBugGif), nameof(AfterBugGif));
            applied = true;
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

    // The plane is destroyed: the game is about to forget the plane record, so what the clip says about the plane is taken now, and the
    // GIF is due in 0.4 s (Tick).
    private static void BeforePlaneDied(GameClient __instance, KillReason reason)
    {
        try
        {
            if (!KillInfo.reasonIsDestroyed(reason)) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastDeathAt < SameDeathWithin) return;
            lastDeathAt = now;

            Clip clip = Snapshot(__instance, "death");
            clip.Reason = reason.ToString();
            pendingDeath = clip;
            deathDueAt = now + DeathDelay;
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: the death was not noted: " + e.GetType().Name + " " + e.Message);
        }
    }

    // The game's own death GIF: replaced by SaveDeath. False = it does not run.
    private static bool SkipGameDeathGif() { return false; }

    // TriggerBugGif calls SaveGif at once, so a flag around it says that SaveGif is saving the clip of a report (left to the game).
    private static void BeforeBugGif() { savingBug = true; }
    private static void AfterBugGif() { savingBug = false; }

    // Called by GifRecorder's prefix of GameClient.SaveGif (the Capture GIF key): the callback also writes the json next to the file.
    internal static void Wrap(GameClient client, ref Action<string> callback)
    {
        if (savingBug) return;
        try
        {
            Clip clip = Snapshot(client, "clip");
            Action<string> original = callback;
            callback = filename =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(filename)) WriteSidecar(filename, clip);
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

    // ------------------------------------------------------------------ the GIF of a death

    // Called from QuieterPlugin.Update.
    public static void Tick()
    {
        if (!applied || pendingDeath == null || Time.realtimeSinceStartup < deathDueAt) return;
        Clip clip = pendingDeath;
        pendingDeath = null;
        try
        {
            SaveDeath(clip);
        }
        catch (Exception e)
        {
            log.LogWarning("No death GIF: " + e.GetType().Name + " " + e.Message);
        }
    }

    // Main thread: copies the recorder's pictures (the last 7 seconds) and hands them to a thread that writes the GIF.
    private static void SaveDeath(Clip clip)
    {
        Camera camera = Camera.main;
        Moments.Recorder recorder = camera != null ? camera.GetComponent<Moments.Recorder>() : null;
        string why = null;
        Queue<RenderTexture> queue = null;
        if (recorder == null || !recorder.isActiveAndEnabled) why = "the recorder is off";
        else if (recorder.State != Moments.RecorderState.Recording) why = "the recorder is " + recorder.State.ToString().ToLowerInvariant();
        else
        {
            queue = framesField != null ? framesField.GetValue(recorder) as Queue<RenderTexture> : null;
            if (queue == null) why = "the recorder's pictures cannot be read";
            else if (queue.Count == 0) why = "the recorder has no picture yet";
        }
        if (why != null)
        {
            log.LogInfo("No death GIF: " + why + ".");
            return;
        }

        List<GifFrame> frames = TakeFrames(queue);
        if (frames.Count == 0)
        {
            log.LogInfo("No death GIF: none of the recorder's pictures could be read.");
            return;
        }

        int fps = Math.Max(1, ReadInt(fpsField, recorder, 8));
        int repeat = ReadInt(repeatField, recorder, 0);
        int quality = ReadInt(qualityField, recorder, 50);
        string folder = string.IsNullOrEmpty(recorder.SaveFolder) ? Application.persistentDataPath : recorder.SaveFolder;
        string path = Path.Combine(folder, "GifCapture-" + DateTime.Now.ToString("yyyyMMddHHmmssffff", CultureInfo.InvariantCulture) + ".gif");

        // The server and the login are read now: the game may be switching servers by the time the file is written.
        string ozy = AbuseReportRelay.OzyBase();
        string ticket = "";
        GameClient client = GameClient.Instance;
        if (client != null && client.Persist != null) ticket = client.Persist.ClientSession_GetSessionTicket() ?? "";

        var worker = new Thread(() => Encode(path, frames, Mathf.RoundToInt(1000f / fps), repeat, quality, clip, ozy, ticket));
        worker.Priority = System.Threading.ThreadPriority.BelowNormal;
        worker.Start();
    }

    // The recorder's pictures as GIF frames, oldest first. The recorder keeps recording into an empty ring; the pictures taken here are
    // released (the game's own save never released them).
    private static List<GifFrame> TakeFrames(Queue<RenderTexture> queue)
    {
        var frames = new List<GifFrame>(queue.Count);
        RenderTexture previous = RenderTexture.active;
        Texture2D target = null;
        try
        {
            while (queue.Count > 0)
            {
                RenderTexture source = queue.Dequeue();
                if (source == null) continue;
                try
                {
                    if (target == null)
                    {
                        target = new Texture2D(source.width, source.height, TextureFormat.RGB24, false)
                        {
                            hideFlags = HideFlags.HideAndDontSave,
                            wrapMode = TextureWrapMode.Clamp,
                            filterMode = FilterMode.Bilinear,
                            anisoLevel = 0
                        };
                    }
                    // A picture of another size (the window was resized while recording) cannot share the GIF.
                    if (source.width != target.width || source.height != target.height) continue;
                    RenderTexture.active = source;
                    target.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
                    target.Apply();
                    frames.Add(new GifFrame { Width = target.width, Height = target.height, Data = target.GetPixels32() });
                }
                finally
                {
                    UnityEngine.Object.Destroy(source);
                }
            }
        }
        finally
        {
            RenderTexture.active = previous;
            if (target != null) UnityEngine.Object.Destroy(target);
        }
        return frames;
    }

    private static int ReadInt(FieldInfo field, object owner, int fallback)
    {
        try
        {
            if (field != null && field.GetValue(owner) is int value) return value;
        }
        catch { }
        return fallback;
    }

    // Worker thread: writes the GIF (into a .part file first, so the launcher and the server never read half of it), then its json, then
    // sends the copy when the server is on another PC.
    private static void Encode(string path, List<GifFrame> frames, int delayMs, int repeat, int quality, Clip clip, string ozy, string ticket)
    {
        string part = path + ".part";
        try
        {
            var encoder = new GifEncoder(repeat, quality);
            encoder.SetDelay(delayMs);
            encoder.Start(part);
            foreach (GifFrame frame in frames) encoder.AddFrame(frame);
            encoder.Finish();
            File.Move(part, path);
            WriteSidecar(path, clip);
        }
        catch (Exception e)
        {
            log.LogWarning("No death GIF: it could not be written (" + e.GetType().Name + " " + e.Message + ").");
            try { File.Delete(part); } catch { }
            return;
        }

        string size = (new FileInfo(path).Length / 1024).ToString(CultureInfo.InvariantCulture) + " KB, " + frames.Count + " frames";
        if (clip.Local)
        {
            log.LogInfo("Death GIF saved (" + size + "); the server is on this PC, so nothing is sent: " + path);
            return;
        }
        if (ozy.Length == 0 || ticket.Length == 0)
        {
            log.LogInfo("Death GIF saved (" + size + "); it was not sent: the game has no server address or login: " + path);
            return;
        }
        log.LogInfo("Death GIF saved (" + size + "): " + path);
        Send(path, clip, ozy, ticket);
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

    // Worker thread (Encode).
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

    // A short GET to the server (null when it does not answer). Worker threads only; shared with NexusCombat.cs.
    internal static string Get(string url)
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
