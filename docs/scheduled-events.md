# Scheduled events

Code: `Server\Events\ScheduledEvents.cs` (the runner, the announcements, the `/events` command and the XP bonus),
`Server\Events\EventSettings.cs` (the `events` section of `progression.json`), `Server\Quests\QuestEvents.cs` (the calendar).
Written in 0.13.0.

## What the game has

- **The calendar.** The `events` config of the `configBinary` (29 events) in the shape of `ScheduledEvent`: `Times` (`StartsAt` and
  `RunsFor`), `IsVisibleToClient`, and the lore settings. `StartsAt` is a crontab, or a dictionary (`dayOfWeek`, `day`, `hour`, `minute`)
  read like `ScheduledTime.CrontabFromDoc`. The events are
  - `event_daily_<weekday>`: from 08:00 UTC for 23 hours, one per weekday: Sunday Highlands, Monday Chill, Tuesday Medicine, Wednesday
    Brimstone, Thursday Ruins, Friday Nobility and Saturday Worship;
  - `event_biweekly_week1and3_<weekday>`, `week2and4_<weekday>` and `week5_<weekday>`: the bounty of the day (Throne of Meowza, Dr.
    Geckelston, High Priestess Tiffany, White Spider, The Frozen Horror, Jinn, SN-Z, Kai, Doomsday Mechanism, Poison God, Traitor
    Phoenix, Rei) and on Saturday the special mission (The Dig, The Vaults). The bounties read them (`docs/quests.md`);
  - `test_event`, which the client hides (`IsVisibleToClient: false`).
- **The texts.** `Texts/en-US/events`: `title`, `description`, `header_image`, `starting_server_message` and `ending_server_message`.
  The bounty weeks have no start or end message.
- **The list.** `UGUIUpcomingEventsList` (the options menu's "Upcoming events", and once at the Nexus after login unless the player turned
  "news" off) is built by the client from its own copy of the `events` and `news` configs and the clock of the player's PC
  (`ScheduleRunner`, `global`: `daysIntoFutureToShowEvents` 2, `daysIntoPastToShowNews` 7). It needs nothing from the server.
- **The announcement.** `ClientReceiveText(text = event id, type)` with `EventStarted` (2) or `EventEnded` (3): the client shows the start or end
  text of that event as lore text near the plane (`GameClient.ClientReceiveText` -> `LoreText.SetupEventStart/End`) when the event is visible.
- **The rewards** promised by the texts of the weekday events: superior salvage and double XP in a place each day ("Robot Factory", "ice
  missions", "medical zone", "fire missions", "archeology zone", "Noble Estates", "Imperial Palace"). The places and the numbers are on the
  original server only.

## What the server does

- **Announces.** Each UDP server (Nexus, world, dungeon, tutorial, Combat Sim) checks the calendar every 5 seconds (UTC) and, when an
  event with a text starts or ends, sends `ClientReceiveText` to every connected plane. A player who comes into the Nexus or the open
  world while an event is on (12 seconds after connecting, once per server) gets the start text of the running ones. The server log
  (`[EVENTS]`) says what is running when it starts and when an event starts or ends.
- **`/events`** lists what runs now and the next four events (UTC), from the game's titles.
- **Double XP.** `PilotProgression.EnemyKilled` multiplies the XP of a kill by `ScheduledEvents.XpMultiplier`: the product of the `xpMultiplier` of
  every running event whose `bonuses` entry covers the place, which is the zone of the open world under the dead enemy (`zones`: zone
  name, region name or base) or the type of the dungeon (`dungeons`); with both lists empty the bonus is everywhere. It is rebuilt from the
  texts: Sunday Robot Factory, Monday ice dungeon (`DungeonIce`), Tuesday Hospital Area, Wednesday fire dungeon (`DungeonFire`), Thursday
  Egyptian Dig, Friday Noble Estates, Saturday Imperial Palace; all x2.
- **Popup set pieces.** An event boss of the open world may name `requiredEvents` and then only appears while one of them runs
  (`docs/open-world.md`).
- `progression.json` > `events`: `enabled` (off: no announcement and no bonus; the bounties still read the calendar), `announce` and `bonuses`.

## Not done

- **Superior salvage.** The loot of the weekday events is not changed; only the XP.
- The news (`news` config) are shown by the client with links to the original's site, which is gone.
- Not played in the game yet: the lore text appearing when an event starts, and the bonus XP in each place.
