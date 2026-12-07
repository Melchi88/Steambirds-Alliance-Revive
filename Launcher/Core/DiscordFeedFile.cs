using System.Globalization;
using System.Text.Json;
using SteambirdsShared;

namespace SteambirdsLauncher.Core;

// How the server's last post to Discord went (discord-status.json, written by Server\Admin\DeathDiscord.Sender.cs; it holds no address).
public sealed class DiscordStatus
{
    // Local time of the last attempt.
    public DateTime Time { get; init; }
    public bool Ok { get; init; }
    public string Failure { get; init; } = "";
    public string Detail { get; init; } = "";

    // The sentence of the death it tried to post ("John Doe died in the Bomb Factory at level 12").
    public string Text { get; init; } = "";
    public bool WithGif { get; init; }
    public int Posted { get; init; }
    public int Failed { get; init; }
}

// discord.json of the server folder, read and written by Server > Deaths > Discord (the format and its rules are Shared\Discord\DiscordSettings.cs,
// the same code the server reads it with). The server reads the file again by itself, so a saved change applies at once.
public static class DiscordFeedFile
{
    public static string FilePath => LauncherPaths.ServerFile(DiscordSettings.FileName);
    public static string StatusPath => LauncherPaths.ServerFile("discord-status.json");

    public static bool Exists => File.Exists(FilePath);

    // The saved settings, or the defaults when there is no file yet. A file that cannot be read throws (the page shows why and offers nothing to save).
    public static DiscordSettings Load()
    {
        if (!File.Exists(FilePath)) return new DiscordSettings();
        return DiscordSettings.Parse(TextFiles.ReadKeepingBom(FilePath, out _));
    }

    // Changes whenever the file changes (a cheap check for a page that refreshes itself).
    public static string Stamp() => Stamp(FilePath) + "|" + Stamp(StatusPath);

    private static string Stamp(string path) =>
        File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture) : "-";

    // Writes the settings. An existing file keeps its comments (only the values are replaced); a missing or unreadable one is made again with the
    // comments that explain every key.
    public static void Save(DiscordSettings settings)
    {
        settings.Fix();
        if (DiscordWebhook.TryNormalizeUrl(settings.WebhookUrl, out string normal, out _)) settings.WebhookUrl = normal;

        string text;
        if (File.Exists(FilePath))
        {
            try
            {
                string old = TextFiles.ReadKeepingBom(FilePath, out _);
                text = JsoncFile.ApplyChanges(old, settings.RawValues(), out List<string> missing);
                if (missing.Count > 0) text = settings.ToFileText();
            }
            catch (Exception e) when (e is FormatException || e is JsonException)
            {
                text = settings.ToFileText();
            }
        }
        else
        {
            text = settings.ToFileText();
        }
        TextFiles.WriteAtomic(FilePath, text, withBom: false);
    }

    public static DiscordStatus? ReadStatus()
    {
        try
        {
            if (!File.Exists(StatusPath)) return null;
            using JsonDocument document = JsonDocument.Parse(TextFiles.ReadShared(StatusPath));
            JsonElement r = document.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;

            DateTime time = DateTime.MinValue;
            if (r.TryGetProperty("time", out JsonElement t) && t.ValueKind == JsonValueKind.String &&
                DateTime.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
                time = utc.ToLocalTime();
            if (time == DateTime.MinValue) return null;
            return new DiscordStatus
            {
                Time = time,
                Ok = Flag(r, "ok"),
                Failure = Text(r, "failure"),
                Detail = Text(r, "detail"),
                Text = Text(r, "text"),
                WithGif = Flag(r, "withGif"),
                Posted = Number(r, "posted"),
                Failed = Number(r, "failed")
            };
        }
        catch (Exception e) when (e is JsonException || e is IOException)
        {
            return null;
        }
    }

    // Whether the server keeps death clips (death-clips.json > enabled). Without them a death for a player on another PC has no GIF to attach, so
    // the Discord feed posts only the text. Null when the file cannot be read.
    public static bool? DeathClipsKept()
    {
        try
        {
            string path = LauncherPaths.ServerFile("death-clips.json");
            if (!File.Exists(path)) return true;
            using JsonDocument document = JsonDocument.Parse(TextFiles.ReadShared(path), JsoncFile.ParseOptions);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("enabled", out JsonElement e) && e.ValueKind == JsonValueKind.False) return false;
            return true;
        }
        catch (Exception e) when (e is JsonException || e is IOException)
        {
            return null;
        }
    }

    private static string Text(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Flag(JsonElement r, string name) => r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static int Number(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
}
