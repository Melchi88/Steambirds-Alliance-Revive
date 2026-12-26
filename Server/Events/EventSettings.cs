// Host settings of the scheduled events: the "events" section of progression.json (ProgressionSettings.Events).
// The calendar itself is the game's own (the "events" config of the configBinary, read in UTC by QuestEvents); this only says what the
// server does while an event runs. ScheduledEvents.cs does it.
public sealed class EventSettings
{
    // false: the calendar is still read (the bounties use it) but no event announces itself or gives a bonus.
    public bool Enabled { get; set; } = true;

    // The start and the end of an event are shown near every plane (the game's lore text of the event, ClientReceiveText
    // EventStarted / EventEnded). A player who comes into the Nexus or the open world during an event is told it is on.
    public bool Announce { get; set; } = true;

    // What a running event gives. The game's own texts promise "double XP" and "superior salvage" for the weekday events, in a place
    // each day (a zone of the open world or a type of dungeon); the places are not in any game file and were rebuilt from those texts.
    public List<EventBonus> Bonuses { get; set; } = DefaultBonuses();

    public static List<EventBonus> DefaultBonuses()
    {
        return new List<EventBonus>
        {
            // Sunday Highlands: "Double XP" and "Superior salvage in Robot Factory".
            Weekday("event_daily_sunday", new List<string> { "Robot Factory" }, null),
            // Monday Chill: "Double XP on all ice missions" and "Superior salvage on ice missions".
            Weekday("event_daily_monday", null, new List<string> { "DungeonIce" }),
            // Tuesday Medicine: "Double XP in medical zone" and "Superior salvage in medical zone".
            Weekday("event_daily_tuesday", new List<string> { "Hospital Area" }, null),
            // Wednesday Brimstone: "Double XP on all fire missions" and "Superior salvage on fire missions".
            Weekday("event_daily_wednesday", null, new List<string> { "DungeonFire" }),
            // Thursday Ruins: "Double XP in archeology zone" and "Superior salvage in archeology zone".
            Weekday("event_daily_thursday", new List<string> { "Egyptian Dig" }, null),
            // Friday Nobility: "Double XP in Noble Estates" and "Superior salvage in the Noble Estates".
            Weekday("event_daily_friday", new List<string> { "Noble Estates" }, null),
            // Saturday Worship: "Double XP in Imperial Palace" and "Superior salvage in Imperial Palace".
            Weekday("event_daily_saturday", new List<string> { "Imperial Palace" }, null)
        };
    }

    // One weekday event as the game's texts promise it: double XP and superior salvage (item tier +1, the place's catalysts twice as
    // likely and one more unit of them) in a zone of the open world or a type of dungeon. The loot numbers are the project's: the
    // original server's are in no game file.
    private static EventBonus Weekday(string id, List<string>? zones, List<string>? dungeons)
    {
        return new EventBonus
        {
            Event = id,
            Zones = zones ?? new List<string>(),
            Dungeons = dungeons ?? new List<string>(),
            LootTierBonus = 1,
            MaterialChanceMultiplier = 2f,
            MaterialExtraAmount = 1
        };
    }

    public void Fix()
    {
        Bonuses ??= new List<EventBonus>();
        Bonuses.RemoveAll(b => b == null || string.IsNullOrWhiteSpace(b.Event));
        foreach (EventBonus bonus in Bonuses)
        {
            bonus.Event = bonus.Event.Trim();
            bonus.Zones ??= new List<string>();
            bonus.Dungeons ??= new List<string>();
            bonus.XpMultiplier = Math.Clamp(bonus.XpMultiplier, 0f, 100f);
            bonus.LootTierBonus = Math.Clamp(bonus.LootTierBonus, 0, 5);
            bonus.MaterialChanceMultiplier = Math.Clamp(bonus.MaterialChanceMultiplier, 0f, 100f);
            bonus.MaterialExtraAmount = Math.Clamp(bonus.MaterialExtraAmount, 0, 20);
        }
    }
}

public sealed class EventBonus
{
    // Id of the event in the game's "events" config ("event_daily_sunday").
    public string Event { get; set; } = "";

    // Where the XP applies: zones of the open world (the name the zone has in the game's texts, or the name of its region) and dungeon
    // types ("DungeonIce"). Both empty = everywhere.
    public List<string> Zones { get; set; } = new List<string>();
    public List<string> Dungeons { get; set; } = new List<string>();

    // Multiplies the XP of every kill there (2 = double XP).
    public float XpMultiplier { get; set; } = 2f;

    // "Superior salvage" (the weekday events' texts), in the same places as the XP. A bonus that lacks these keys (a progression.json from
    // before 0.20.0, or one the host wrote with only the XP) gets the weekday values below, so a host that updates has the events the game's
    // texts promise; 0 (1 for the multiplier) turns each part off.
    // LootTierBonus: the items of the loot rolled there are this many tiers higher (0 = no change; the draw still tops out at tier 10).
    public int LootTierBonus { get; set; } = 1;

    // The materials of that place: the catalysts that only drop in the zone or in the dungeon. Their chance is multiplied by
    // MaterialChanceMultiplier (1 = no change) and every drop of one gives MaterialExtraAmount more units (0 = none).
    public float MaterialChanceMultiplier { get; set; } = 2f;
    public int MaterialExtraAmount { get; set; } = 1;
}
