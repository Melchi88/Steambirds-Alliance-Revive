# Scheduled events

Last reviewed: 20/12/2026.

Code: `Server\Events\ScheduledEvents.cs` (the runner, the announcements, the `/events` command and the XP bonus),
`Server\Events\EventSettings.cs` (the `events` section of `progression.json`), `Server\Quests\QuestEvents.cs` (the calendar).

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
- **Superior salvage (0.20.0).** `LootDrops` asks `ScheduledEvents.LootBonusAt` for the place of the dead enemy (the same `zones` and `dungeons` as
  the XP; the bonuses of every running event that covers it add up: the tiers add, the chances multiply) and the `LootContext` carries the result into
  `LootTables.DrawDef`. The items of the draw are `lootTierBonus` tiers higher (the draw still tops out at tier 10). A roll that names the place, the
  catalyst of a zone or of a dungeon in the `extra` tables (`loot_tables\ingredients\`), has its chance multiplied by `materialChanceMultiplier`
  and gives `materialExtraAmount` more units. The weekday events give 1, 2 and 1; the numbers are the project's, the original server's are in no
  game file. A bonus that lacks the keys (a file from before 0.20.0) gets those values, and 0 (1 for the multiplier) turns each part off. The
  server log shows the bonus of a drop (`event salvage: tier +1, materials x2 +1`). *(reviewed 23/12/2026)*
- **Popup set pieces.** An event boss of the open world may name `requiredEvents` and then only appears while one of them runs
  (`docs/open-world.md`).
- `progression.json` > `events`: `enabled` (off: no announcement and no bonus; the bounties still read the calendar), `announce` and `bonuses` (each one:
  `event`, `zones`, `dungeons`, `xpMultiplier`, `lootTierBonus`, `materialChanceMultiplier` and `materialExtraAmount`).

## Not done

- **The news** (`news` config) need nothing: the client lists only the news of the last `daysIntoPastToShowNews` (7) days of the PC's clock and the newest entry
  of the config is from 13/03/2019, so none shows today and no dead link can appear. *(reviewed 23/12/2026)*
- Not played in the game yet: the lore text appearing when an event starts, and the bonus XP in each place.
