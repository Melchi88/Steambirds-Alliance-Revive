using System.Text.Json.Nodes;

namespace SteambirdsLauncher.EnemyAi;

// The AI the tutorial of the Enemy AI editor loads: wait, attack, run away when hurt. It is made for no unit (nothing picks
// it up by itself) and is only written if the person saves it.
internal static class AiExample
{
    public const string Id = "example_hunter";

    public static JsonObject Build() => new JsonObject
    {
        ["name"] = Id,
        ["author"] = "",
        ["description"] = "Example of the tutorial: waits, attacks when a player comes near and runs when it is badly hurt.",
        ["initial"] = "wait",
        ["states"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "wait",
                ["move"] = new JsonObject { ["mode"] = "wander", ["distance"] = 10, ["interval"] = 5, ["speed"] = 0.45 },
                ["fire"] = new JsonObject { ["enabled"] = false },
                ["transitions"] = new JsonArray(Way("attack", new JsonObject { ["type"] = "playerWithin", ["value"] = 60 }))
            },
            new JsonObject
            {
                ["id"] = "attack",
                ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["deviation"] = 30, ["speed"] = 0.7, ["farSpeed"] = 1 },
                ["fire"] = new JsonObject { ["enabled"] = true },
                ["transitions"] = new JsonArray(
                    Way("run away", new JsonObject { ["type"] = "healthBelow", ["value"] = 0.3 }),
                    Way("wait", new JsonObject { ["type"] = "hasTarget", ["not"] = true }))
            },
            new JsonObject
            {
                ["id"] = "run away",
                ["move"] = new JsonObject { ["mode"] = "flee", ["speed"] = 1 },
                ["fire"] = new JsonObject { ["enabled"] = false },
                ["transitions"] = new JsonArray(Way("attack", new JsonObject { ["type"] = "timeInState", ["value"] = 4 }))
            })
    };

    private static JsonObject Way(string to, JsonObject condition) => new JsonObject { ["to"] = to, ["when"] = new JsonArray(condition) };
}
