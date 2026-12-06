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
            // Sunday Highlands: "Double XP in Robot Factory".
            new EventBonus { Event = "event_daily_sunday", Zones = new List<string> { "Robot Factory" } },
            // Monday Chill: "Double XP on all ice missions".
            new EventBonus { Event = "event_daily_monday", Dungeons = new List<string> { "DungeonIce" } },
            // Tuesday Medicine: "Double XP in medical zone".
            new EventBonus { Event = "event_daily_tuesday", Zones = new List<string> { "Hospital Area" } },
            // Wednesday Brimstone: "Double XP on all fire missions".
            new EventBonus { Event = "event_daily_wednesday", Dungeons = new List<string> { "DungeonFire" } },
            // Thursday Ruins: "Double XP in archeology zone".
            new EventBonus { Event = "event_daily_thursday", Zones = new List<string> { "Egyptian Dig" } },
            // Friday Nobility: "Double XP in Noble Estates".
            new EventBonus { Event = "event_daily_friday", Zones = new List<string> { "Noble Estates" } },
            // Saturday Worship: "Double XP in Imperial Palace".
            new EventBonus { Event = "event_daily_saturday", Zones = new List<string> { "Imperial Palace" } }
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
}
