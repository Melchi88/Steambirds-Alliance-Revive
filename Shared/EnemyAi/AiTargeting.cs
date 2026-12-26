namespace SteambirdsAi;

// Which player a unit looks at, aims at and chases when several fly in its room (AiBrainFile.TargetPriority). Alone in a room there is only
// one to pick. The original server chose its targets in code nobody has; what is known is that the old Meowza went for the pilots whose
// gear was the most supercharged, to make them lose it. The server (Server\Enemies.Targeting.cs) does the choosing; the simulator has one
// player, so for it every priority is the same.
public enum AiTargetPriority
{
    // The closest live plane. The default, and what a missing value means.
    Nearest,
    // The pilot whose equipped items are the most supercharged, then the one with the highest tiers.
    StrongestGear,
    // The pilot with the smallest share of health left.
    LowestHealth,
    // One pilot at random, picked again every few seconds.
    Random
}

public static class AiTargeting
{
    public static readonly AiOption[] Priorities =
    {
        new AiOption("nearest", "the nearest pilot",
            "The unit looks at, aims at and chases the closest live plane. What every unit does when this is empty."),
        new AiOption("strongestGear", "the best equipped pilot",
            "The pilot with the most supercharged items equipped (an item the Workshop supercharged), and among equal ones the one whose equipped items have the highest tiers. The Meowza of the old versions went for them to make them lose the gear. The ones of the game's Meowza fights have it."),
        new AiOption("lowestHealth", "the pilot with the least health",
            "The pilot with the smallest share of health left, the one the unit is most likely to finish."),
        new AiOption("random", "a random pilot",
            "One pilot at random, kept for 8 seconds (or until that plane falls) and then picked again.")
    };

    // Seconds a random pick lasts.
    public const double RandomSeconds = 8.0;

    public static string IdOf(AiTargetPriority priority) => priority switch
    {
        AiTargetPriority.StrongestGear => "strongestGear",
        AiTargetPriority.LowestHealth => "lowestHealth",
        AiTargetPriority.Random => "random",
        _ => "nearest"
    };

    // Empty means nearest. known false = the text names no priority (nearest is used).
    public static AiTargetPriority Parse(string? id, out bool known)
    {
        known = true;
        string text = (id ?? "").Trim();
        if (text.Length == 0) return AiTargetPriority.Nearest;
        foreach (AiTargetPriority priority in Enum.GetValues(typeof(AiTargetPriority)))
            if (string.Equals(IdOf(priority), text, StringComparison.OrdinalIgnoreCase)) return priority;
        known = false;
        return AiTargetPriority.Nearest;
    }
}
