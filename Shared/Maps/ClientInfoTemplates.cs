using System.Text.Json.Nodes;

namespace SteambirdsShared;

// The ready-made events of the "Hints and events" editors (the map editor's tab and Server > Open world): a creator picks what should
// happen and the editor writes the event of the client's event system for it (trigger, once-key, condition, reactions), ready to be
// adjusted. They are plain "clientInfo" events (Shared\Maps\ClientInfoFile.cs), so nothing here is special to the server.
public sealed record ClientTemplate(string Id, string Title, string Description, bool NeedsSpot);

public static class ClientInfoTemplates
{
    // The radius around a spot, in map units (a tile is 12): about two tiles.
    public const float SpotRadius = 24f;

    public static readonly IReadOnlyList<ClientTemplate> All = new List<ClientTemplate>
    {
        new("hint_at_spot", "Hint when the pilot reaches a spot",
            "A tip written on the ground beside the plane the first time the pilot flies near the spot.", true),
        new("bubble_at_spot", "Speech bubble when the pilot reaches a spot",
            "A speech bubble over the plane the first time the pilot flies near the spot.", true),
        new("conversation_at_spot", "Conversation when the pilot reaches a spot",
            "Opens one of the game's conversations the first time the pilot flies near the spot.", true),
        new("fireworks_at_spot", "Fireworks when the pilot reaches a spot",
            "Fireworks around the plane the first time the pilot flies near the spot.", true),
        new("welcome_message", "Message in the chat when the pilot joins",
            "A line in the chat panel each time the pilot joins (once per session).", false),
        new("tip_on_pickup", "Tip the first time the pilot picks something up",
            "A tip beside the plane the first time the pilot picks up an item.", false)
    };

    public static ClientTemplate? ById(string id) => All.FirstOrDefault(t => t.Id == id);

    // The event of a template. `name` is its note and the stem of its once-key; the spot is a named point of the map, or u and v when
    // `point` is empty (the open world has no named points).
    public static JsonObject Create(string id, string name, string? point, float u, float v)
    {
        string key = OnceKeyOf(name);
        switch (id)
        {
            case "hint_at_spot":
                return Event(name, "repeatEvery_1", key, AtSpot(point, u, v),
                    Reaction("lore_text_hint", "Your hint goes here", f0: 3f, f1: 9f, f2: 8f));
            case "bubble_at_spot":
                return Event(name, "repeatEvery_1", key, AtSpot(point, u, v),
                    Reaction("dialog_hint", "Your words go here", f0: 6f));
            case "conversation_at_spot":
                return Event(name, "repeatEvery_1", key, AtSpot(point, u, v),
                    Reaction("conversation", asset: "intro-pub"));
            case "fireworks_at_spot":
                return Event(name, "repeatEvery_1", key, AtSpot(point, u, v), Reaction("fireworks"));
            case "welcome_message":
                return Event(name, "welcome", "", null, Reaction("chat", "Welcome! Your message goes here."));
            case "tip_on_pickup":
                return Event(name, "pickup_item", key, null, Reaction("lore_text_hint", "Your tip goes here", f0: 3f, f1: 9f, f2: 8f));
            default:
                return Event(name, "", "", null);
        }
    }

    // A blank event: the author picks the trigger.
    public static JsonObject Blank(string name) => Event(name, "", "", null);

    public static string OnceKeyOf(string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
            text.Append(char.IsLetterOrDigit(c) ? c : '_');
        return text.Length == 0 ? "event" : text.ToString();
    }

    // The condition "the plane is near the spot".
    public static JsonObject AtSpot(string? point, float u, float v)
    {
        var near = new JsonObject { ["code"] = "PlayerNearPos", ["value2"] = SpotRadius };
        if (!string.IsNullOrWhiteSpace(point)) near["point"] = point;
        else
        {
            near["u"] = u;
            near["v"] = v;
        }
        return new JsonObject { ["code"] = "And", ["sub"] = new JsonArray(near) };
    }

    private static JsonObject Event(string name, string trigger, string onceKey, JsonObject? when, params JsonObject[] reactions)
    {
        var result = new JsonObject { ["note"] = name, ["trigger"] = trigger };
        if (onceKey.Length > 0) result["onceKey"] = onceKey;
        if (when != null) result["when"] = when;
        var list = new JsonArray();
        foreach (JsonObject r in reactions) list.Add(r);
        result["do"] = list;
        return result;
    }

    // A reaction with the numbers that are not zero (the client reads a missing number as 0).
    public static JsonObject Reaction(string type, string parameter = "", string asset = "", float f0 = 0f, float f1 = 0f, float f2 = 0f)
    {
        var r = new JsonObject { ["type"] = type };
        if (parameter.Length > 0) r["parameter"] = parameter;
        if (asset.Length > 0) r["asset"] = asset;
        if (f0 != 0f) r["f0"] = f0;
        if (f1 != 0f) r["f1"] = f1;
        if (f2 != 0f) r["f2"] = f2;
        return r;
    }

    // A reaction of the type with the catalog's default numbers (what the editor writes when someone adds a reaction).
    public static JsonObject NewReaction(string type)
    {
        var r = new JsonObject { ["type"] = type };
        ClientReactionInfo? info = ClientInfoCatalog.ReactionByType(type);
        if (info == null) return r;
        foreach (ClientField field in info.Fields)
        {
            if (field.Kind == ClientFieldKind.Text) continue;
            if (field.Default != 0f) r[field.Slot] = field.Default;
        }
        return r;
    }

    // A condition with the catalog's default numbers.
    public static JsonObject NewCondition(string codeName)
    {
        var c = new JsonObject { ["code"] = codeName };
        ClientConditionInfo? info = ClientInfoCatalog.ConditionOf(codeName);
        if (info == null) return c;
        foreach (ClientField field in info.Fields)
        {
            if (field.Kind == ClientFieldKind.Text) continue;
            if (field.Default != 0f) c[field.Slot] = field.Default;
        }
        return c;
    }
}
