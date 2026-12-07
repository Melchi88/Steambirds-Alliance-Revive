using System.Text;

namespace SteambirdsShared;

// What the server knows about one death, as far as the message needs it.
public sealed class DiscordDeathFacts
{
    public string Player { get; init; } = "";
    public string Plane { get; init; } = "";
    public int PlaneLevel { get; init; }
    public int PilotLevel { get; init; }

    // "nexus", "world", "dungeon", "tutorial" or "combatsim", and the name of the place ("Bomb Factory", "Rebel City").
    public string Place { get; init; } = "";
    public string Where { get; init; } = "";

    // The game's own reason ("DestroyedFromDamage").
    public string Reason { get; init; } = "";

    // The names of the items this death cost (the same name once for each item: "Repair Kit", "Repair Kit"). Empty: nothing was lost.
    public IReadOnlyList<string> LostItems { get; init; } = Array.Empty<string>();

    // The made-up death the settings page and the test message show.
    public static DiscordDeathFacts Sample { get; } = new DiscordDeathFacts
    {
        Player = "John Doe", Plane = "Walker", PlaneLevel = 12, PilotLevel = 9, Place = "dungeon", Where = "Bomb Factory", Reason = "DestroyedFromDamage",
        LostItems = new[] { "Heavy Cannon", "Plasma Engine", "Repair Kit", "Repair Kit" }
    };
}

// The text posted for a death, made from the host's templates (discord.json > message and lostItemsMessage). Message: {player} {place} {theplace}
// {plane} {level} {pilot} {reason}. Lost items line: {items}. What goes into a {...} comes from players and the game, so it is escaped (no
// formatting, links or mentions of their own); the templates are the host's and keep their **bold**. Compiled into the server and the launcher
// (the page shows a preview).
public static class DiscordDeathText
{
    public static readonly string[] Placeholders = { "player", "place", "theplace", "plane", "level", "pilot", "reason" };

    // At most this many different items are named in the line; the rest is "+3 more".
    private const int MaxNamedItems = 15;

    // Where it happened, without an article: the name of the place ("Bomb Factory", "Rebel City"), else the kind of place.
    public static string PlaceName(string place, string where)
    {
        if (where.Trim().Length > 0) return where.Trim();
        return place.Trim('[', ']').ToLowerInvariant() switch
        {
            "nexus" => "Rebel City",
            "world" => "Open World",
            "dungeon" => "Dungeon",
            "tutorial" => "Training Grounds",
            "combatsim" => "Combat Sim",
            _ => "Game"
        };
    }

    // Where it happened, as it reads after "died in": "the Bomb Factory", "Rebel City", "the Open World", "Meowza's Throne Room".
    // The rule is for English: a host who writes the sentence in another language uses {place}, which has no article.
    public static string ThePlaceName(string place, string where)
    {
        string kind = place.Trim('[', ']').ToLowerInvariant();
        string name = where.Trim();
        if (name.Length == 0)
        {
            return kind switch
            {
                "nexus" => "Rebel City",
                "world" => "the Open World",
                "dungeon" => "a dungeon",
                "tutorial" => "the Training Grounds",
                "combatsim" => "the Combat Sim",
                _ => "the game"
            };
        }

        if (name.StartsWith("The ", StringComparison.OrdinalIgnoreCase)) return "the " + name.Substring(4);
        switch (kind)
        {
            case "dungeon":
            case "tutorial":
            case "combatsim":
                // A name with a possessive is a proper name already ("Meowza's Throne Room").
                return name.Contains('\'') ? name : "the " + name;
            case "world":
                // The host's own name for the world stays as it is; the default one takes the article.
                return name.Equals("Open World", StringComparison.OrdinalIgnoreCase) ? "the Open World" : name;
            default:
                // The Nexus is "Rebel City" (and "Rebel City (Nexus 2)"): a city has no article.
                return name;
        }
    }

    // "DestroyedFromDamage" -> "destroyed from damage".
    public static string Humanize(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return "";
        var builder = new StringBuilder(reason.Length + 6);
        foreach (char c in reason.Trim())
        {
            if (char.IsUpper(c) && builder.Length > 0) builder.Append(' ');
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString().Replace('_', ' ');
    }

    // The sentence of the death alone (the first line of the post).
    public static string Render(string? template, DiscordDeathFacts facts) =>
        DiscordWebhook.Limit(Fill(string.IsNullOrWhiteSpace(template) ? DiscordSettings.DefaultMessage : template, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["player"] = Value(facts.Player, "someone"),
            ["place"] = DiscordWebhook.Escape(PlaceName(facts.Place, facts.Where)),
            ["theplace"] = DiscordWebhook.Escape(ThePlaceName(facts.Place, facts.Where)),
            ["plane"] = Value(facts.Plane, "plane"),
            ["level"] = facts.PlaneLevel > 0 ? facts.PlaneLevel.ToString() : "?",
            ["pilot"] = facts.PilotLevel > 0 ? facts.PilotLevel.ToString() : "?",
            ["reason"] = DiscordWebhook.Escape(Humanize(facts.Reason))
        }).Trim());

    // The whole post: the sentence and, when the host wants it and the death cost items, a second line that lists them.
    public static string Compose(DiscordSettings settings, DiscordDeathFacts facts)
    {
        string text = Render(settings.Message, facts);
        if (settings.ShowLostItems && facts.LostItems.Count > 0)
        {
            string line = Fill(string.IsNullOrWhiteSpace(settings.LostItemsMessage) ? DiscordSettings.DefaultLostItemsMessage : settings.LostItemsMessage,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["items"] = ItemList(facts.LostItems) }).Trim();
            if (line.Length > 0) text += "\n" + line;
        }
        return DiscordWebhook.Limit(text);
    }

    // "Heavy Cannon, Repair Kit x2": the same name counted once, in the order the first of each came; past MaxNamedItems different ones: "+3 more".
    public static string ItemList(IReadOnlyList<string> names)
    {
        var counts = new List<KeyValuePair<string, int>>();
        foreach (string raw in names)
        {
            string name = raw.Trim();
            if (name.Length == 0) continue;
            int at = counts.FindIndex(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) counts[at] = new KeyValuePair<string, int>(counts[at].Key, counts[at].Value + 1);
            else counts.Add(new KeyValuePair<string, int>(name, 1));
        }

        var parts = new List<string>();
        foreach (KeyValuePair<string, int> pair in counts.Take(MaxNamedItems))
            parts.Add(DiscordWebhook.Escape(pair.Key) + (pair.Value > 1 ? " x" + pair.Value : ""));
        string text = string.Join(", ", parts);
        int more = counts.Skip(MaxNamedItems).Sum(p => p.Value);
        if (more > 0) text += ", +" + more + " more";
        return text;
    }

    // Replaces {name} with its value; a {word} the table does not know is left as it was written.
    private static string Fill(string text, Dictionary<string, string> values)
    {
        var builder = new StringBuilder(text.Length + 32);
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '{')
            {
                int close = text.IndexOf('}', i + 1);
                if (close > i && values.TryGetValue(text.Substring(i + 1, close - i - 1), out string? value))
                {
                    builder.Append(value);
                    i = close + 1;
                    continue;
                }
            }
            builder.Append(text[i]);
            i++;
        }
        return builder.ToString();
    }

    private static string Value(string text, string fallback) =>
        text.Trim().Length > 0 ? DiscordWebhook.Escape(text.Trim()) : fallback;
}