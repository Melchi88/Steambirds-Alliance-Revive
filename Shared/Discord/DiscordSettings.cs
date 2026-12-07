using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SteambirdsShared;

// discord.json: the host's setting for posting every death to a Discord channel (docs\discord-deaths.md). The file holds the webhook address, which
// is a password for that channel, so it is only on the host's PC: the release does not carry it, git ignores it, RecompLauncher's save list leaves
// it out and nothing sends it to a player. The launcher's Server > Deaths > Discord tab writes it; the server reads it again when it changes.
// Compiled into the server (Server\Admin\DiscordSettingsFile.cs) and the launcher (Launcher\UI\DiscordFeedPage.cs).
public sealed class DiscordSettings
{
    public const string FileName = "discord.json";
    public const string DefaultMessage = "**{player}** died in **{theplace}** at level {level}";
    // The first wording of the sentence, written by the builds made while the feed was being tested: a file that still holds it gets the current one.
    public const string FirstDefaultMessage = "**{player}** died in **{place}**, level {level}";
    public const string DefaultLostItemsMessage = "Lost: {items}";
    public const string DefaultBotName = "Steambirds deaths";

    // The switch of the feed. Off: nothing is posted (the address stays saved).
    public bool Enabled { get; set; }

    public string WebhookUrl { get; set; } = "";

    // The name the messages come from in the channel (Discord shows it instead of the webhook's own name).
    public string BotName { get; set; } = DefaultBotName;

    // The sentence posted for a death: {player} {place} {theplace} {plane} {level} {pilot} {reason}.
    public string Message { get; set; } = DefaultMessage;

    // Say which items the death cost: when the plane was lost and items went with it (the equipped items and the cargo that were not saved to
    // the storage), a second line, LostItemsMessage, lists them. Nothing is added when no item was lost.
    public bool ShowLostItems { get; set; }

    // That line: {items} is the list (Heavy Cannon, Repair Kit x2).
    public string LostItemsMessage { get; set; } = DefaultLostItemsMessage;

    // Attach the GIF of the death when there is one. Without a GIF only the sentence is posted.
    public bool SendGif { get; set; } = true;

    // How long a death waits for its GIF (the player's game saves and sends it a few seconds after the crash); then it is posted as text.
    public int GifWaitSeconds { get; set; } = 20;

    // A GIF bigger than this is not attached (the text is posted). Discord takes 10 MB on a server without boosts.
    public int MaxUploadMegabytes { get; set; } = 8;

    // The deaths of the host's own game (the one running on the PC of the server).
    public bool OwnDeaths { get; set; } = true;

    // The Combat Sim and the Training Grounds are practice.
    public bool CombatSim { get; set; }
    public bool Tutorial { get; set; }

    // Switched on and the address is a real Discord webhook.
    public bool Ready => Enabled && DiscordWebhook.TryNormalizeUrl(WebhookUrl, out _, out _);

    public DiscordSettings Clone() => (DiscordSettings)MemberwiseClone();

    public void Fix()
    {
        WebhookUrl = (WebhookUrl ?? "").Trim();
        BotName = (BotName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(Message) || Message.Trim() == FirstDefaultMessage) Message = DefaultMessage;
        Message = Message.Trim();
        if (string.IsNullOrWhiteSpace(LostItemsMessage)) LostItemsMessage = DefaultLostItemsMessage;
        LostItemsMessage = LostItemsMessage.Trim();
        GifWaitSeconds = Math.Clamp(GifWaitSeconds, 0, 120);
        MaxUploadMegabytes = Math.Clamp(MaxUploadMegabytes, 1, 100);
    }

    // ------------------------------------------------------------------ reading

    public static DiscordSettings Parse(string text)
    {
        var settings = new DiscordSettings();
        using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (document.RootElement.ValueKind != JsonValueKind.Object) return settings;

        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            JsonElement v = property.Value;
            switch (property.Name.ToLowerInvariant())
            {
                case "enabled": settings.Enabled = Bool(v, false); break;
                case "webhookurl": settings.WebhookUrl = Text(v); break;
                case "botname": settings.BotName = Text(v); break;
                case "message": settings.Message = Text(v); break;
                case "showlostitems": settings.ShowLostItems = Bool(v, false); break;
                case "lostitemsmessage": settings.LostItemsMessage = Text(v); break;
                case "sendgif": settings.SendGif = Bool(v, true); break;
                case "gifwaitseconds": settings.GifWaitSeconds = Int(v, 20); break;
                case "maxuploadmegabytes": settings.MaxUploadMegabytes = Int(v, 8); break;
                case "owndeaths": settings.OwnDeaths = Bool(v, true); break;
                case "combatsim": settings.CombatSim = Bool(v, false); break;
                case "tutorial": settings.Tutorial = Bool(v, false); break;
            }
        }
        settings.Fix();
        return settings;
    }

    private static bool Bool(JsonElement v, bool fallback) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => bool.TryParse(v.GetString(), out bool b) ? b : fallback,
        _ => fallback
    };

    private static int Int(JsonElement v, int fallback)
    {
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d)) return (int)Math.Round(d);
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return n;
        return fallback;
    }

    private static string Text(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    // ------------------------------------------------------------------ writing

    // The raw JSON text of each value, by key (what the launcher hands to JsoncFile.ApplyChanges to keep the comments of an existing file).
    public Dictionary<string, string> RawValues() => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["enabled"] = Flag(Enabled),
        ["webhookUrl"] = Quote(WebhookUrl),
        ["botName"] = Quote(BotName),
        ["message"] = Quote(Message),
        ["showLostItems"] = Flag(ShowLostItems),
        ["lostItemsMessage"] = Quote(LostItemsMessage),
        ["sendGif"] = Flag(SendGif),
        ["gifWaitSeconds"] = GifWaitSeconds.ToString(CultureInfo.InvariantCulture),
        ["maxUploadMegabytes"] = MaxUploadMegabytes.ToString(CultureInfo.InvariantCulture),
        ["ownDeaths"] = Flag(OwnDeaths),
        ["combatSim"] = Flag(CombatSim),
        ["tutorial"] = Flag(Tutorial)
    };

    // A whole new file, with the comments that explain every key.
    public string ToFileText(string newline = "\r\n")
    {
        string[] lines =
        {
            "// Discord feed: every death on this server is posted to a Discord channel, with the GIF of the death when there is one.",
            "// Set it up in the launcher: Server > Deaths > Discord (the steps to get the webhook address are there too; docs\\discord-deaths.md).",
            "// The webhook address is a PASSWORD for the channel: it stays in this file, on this PC. Do not share this file; it is never sent to players",
            "// and never goes into a release. The server reads the file again by itself when it changes.",
            "{",
            "  // The switch. false: nothing is posted (the address below stays saved).",
            "  \"enabled\": " + Flag(Enabled) + ",",
            "",
            "  // Discord: channel settings > Integrations > Webhooks > New Webhook > Copy Webhook URL.",
            "  \"webhookUrl\": " + Quote(WebhookUrl) + ",",
            "",
            "  // The name the messages come from in the channel (a name with \"discord\" or \"clyde\" in it is refused by Discord, so it is not used).",
            "  \"botName\": " + Quote(BotName) + ",",
            "",
            "  // The sentence posted for a death. {player} {place} (Bomb Factory) {theplace} (the Bomb Factory, Rebel City) {plane} {level} (the plane's)",
            "  // {pilot} (the pilot's level) {reason}. **bold** works.",
            "  \"message\": " + Quote(Message) + ",",
            "",
            "  // true: when the plane is lost and items go with it (the equipped items and the cargo that the storage did not save), a second line says which.",
            "  // Nothing is added when no item was lost. The starter gear is not listed. Item names are in English.",
            "  \"showLostItems\": " + Flag(ShowLostItems) + ",",
            "",
            "  // That second line. {items} is the list: Heavy Cannon, Repair Kit x2",
            "  \"lostItemsMessage\": " + Quote(LostItemsMessage) + ",",
            "",
            "  // Attach the GIF of the death when there is one. false, or no GIF: only the sentence is posted.",
            "  \"sendGif\": " + Flag(SendGif) + ",",
            "",
            "  // Seconds a death waits for its GIF before it is posted as text only (0 = do not wait).",
            "  \"gifWaitSeconds\": " + GifWaitSeconds.ToString(CultureInfo.InvariantCulture) + ",",
            "",
            "  // A GIF bigger than this (megabytes) is not attached. Discord takes 10 MB on a server without boosts.",
            "  \"maxUploadMegabytes\": " + MaxUploadMegabytes.ToString(CultureInfo.InvariantCulture) + ",",
            "",
            "  // Post the deaths of the game running on this PC too.",
            "  \"ownDeaths\": " + Flag(OwnDeaths) + ",",
            "",
            "  // The Combat Sim and the Training Grounds are practice: no post unless you turn these on.",
            "  \"combatSim\": " + Flag(CombatSim) + ",",
            "  \"tutorial\": " + Flag(Tutorial),
            "}"
        };
        return string.Join(newline, lines) + newline;
    }

    private static string Flag(bool value) => value ? "true" : "false";

    private static string Quote(string text) => JsonSerializer.Serialize(text ?? "", new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
