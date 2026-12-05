# Quests: what the game has, and a plan

Research of 28/11/2026 (build 201219.1413), after the Workshop crafting (`docs\crafting.md`), which already uses the quest
messages. **Steps 1 to 4 of the plan are implemented** (28/11, compiled and checked offline, not tested in the game): the
Pub quests, the bounties and the daily reward ("Pub quests" and "Bounties and the daily reward" below). English.

## What the client has

The quest configs are in the configBinary (`Quests/*`), with their titles and descriptions in `Texts/en-US/quests`. Like the
crafting recipes, **no quest carries a reward**: the rewards, and which quests each giver offers (`QuestGiverConfig.questTables`
and `permanentQuests` are empty), lived on the original server.

| File | Entries | What it is |
|---|---|---|
| `quests_basic` | 112 | Pub quests by region and tier: `basic_kill_x_<n>_<region>_T<tier>_<unit>` (kill 5 of a unit) and `basic_collect_x_...` (collect 3 quest items, e.g. `quest_ambergris`, dropped by a unit). `requirements`: `tut_complete` and a plane level range (`planeLevelMin`/`Max`). Titles "Hunt: Fire Hunter", "Collect: Guard Turret" |
| `quests_bosses` | 14 | `overworldboss_<unit>`: kill one world boss (tank, clockboss... ufo = the Ambassador). "Bounty: Big Dog" |
| `quests_daily` | 303 | 7 `dailyreward_<day>` (no goal, `autoComplete`, replay after 1 day); 12 boss bounties `bounty_<boss>` (+ `_week5`), each on a day of the `events` calendar, whose text names the reward ("Kill today's bounty and receive White Steel"); 14 squad bounties `bounty2_<day><n>` (kill N with 2+ players nearby: `nearbyPlayersAboveOrEq`); 212 `type: mission` quests (the carrier missions: `DQ_*` hunts, `BA_*` Boss Arena, `dungeon_*`, `SP_*`, `escort_*`) |
| `quests_tutorial` | 7 | `tut_01`, `tut_complete`... (the tutorial missions; `tut_complete` is a requirement of almost everything) |
| `quests_escort`, `quests_test`, `quests_beta` | 1, 17, 5 | escort test, admin tests, beta-only |
| `questGivers` | 4 | `tavern` (Pilot's Pub), `crafter` (Workshop), `test`, `allquests` (admin) |
| `events` | | weekly calendar (`event_daily_<day>`, `event_biweekly_week1and3_<day>`, `_week5_`) that the bounties' `requirements.events` use |

Bounty rewards from the texts: White Steel (Frozen Horror, Doomsday Mechanism), Yellow (Dr. Geckelston, Rei), Blue (High
Priestess Tiffany, Kai), Purple (White Spider, Poison God), Red (Jinn, Traitor Phoenix), Dark Steel (Throne of Meowza, SN-Z).
This is the original source of the steels, and the server pays them again from the bounties (below).

Goal types used: `kill` (units, `target`), `collect` (quest items, optionally dropped by `units` with `unitDropChance`),
`encounter`, `questComplete`, plus the crafting ones (`ingredient`, `currency`).

## Messages (already decoded for crafting, `Server\Crafting\CraftingWire.cs`)

- `ClientReceiveGiverQuests` `54192`: what a giver offers. A non-permanent quest has its own instance id
  (`QuestManager.INSTANCE_PREFIX + configId + "-i-" + seed`), a start and an end time (the window), so daily offers expire.
- `ServerAcceptQuestAtGiver` `54194` (accept), `ServerCheckQuestAtGiver` `54193` (hand in), with `...WithLocatedItems` for items.
- `ClientReceivePlayerQuests` `54090`: the player's quests and `goalProgress` (the client draws progress from it), `prevQuests`
  (history: replay rules, `questComplete` goals), `completedOutcomes`.
- `ClientReceiveQuestRewards` `54198` (reward list of the quest window), `ClientReceiveQuestCompletionInfo` `54196` (splash).
- `ServerSetPlayerActiveQuest` `54190` / `ClientReceivePlayerActiveQuest` `54091` (the tracked quest), guidance
  (`ClientChooseGuidanceTarget` `54088`, `ServerRequestQuestGoalSourceInfo` `12007`).

## Pub quests (implemented)

Code in `Server\Quests\`, host settings in `Server\quests.json`, each account's quests in `account.json` (`quests`: `active` by
instance id with the kills per goal, `done` instance ids kept 30 days, `completed` count).

- **What the client does** (IL of `UGUIQuestGiver`, `QuestManager`, `QuestInstance`, `QuestRequirementsConfig`): the Pub window
  lists the giver's offers and the quests taken whose `completeAtGiver` is `tavern`. It hides an offer whose requirements fail
  (`showInaccessible: false`): plane level of the current plane in `planeLevelMin..Max`, each required quest successful in
  `prevQuests`, and the replay rules (`replayConfig` on the config id, `replayInstance` on the instance id, both `Never` by
  default). Clicking an offer sends `ServerAcceptQuestAtGiver`; clicking a quest taken sends `ServerCheckQuestAtGiver` (hand
  in). Kill progress is `goalProgress`; collect progress is the count of the items in the plane cargo.
- **Offers** (`QuestHandler.Offers`): every day (`dayStartsAtUtcHour`, 8:00 UTC like the game's daily events) each player gets
  `offersPerDay` (4) basic quests and `bossOffersPerDay` (1) world-boss quest, picked at random among the ones their plane
  level can take, seeded by the day and the account (the same list all day). The set is chosen before the quests taken or done today are removed, so taking or handing in a quest never brings a new one in its place (before 28/11 evening it did: the Pub refilled without end). The original counts (`QuestGiverConfig.questTables`: weighted entries, `genCount`, a cron `schedule`, `maxDuration`) are empty in the client; 4 + 1 follows players' memory of "a handful a day". The instance id is `Q-<configId>-i-<day>`
  (`QuestManager.INSTANCE_PREFIX` "Q-"), the offer's window is that day.
- **Time limit and how many**: a player has at most `maxActive` (6) quests taken, whatever the day. A quest taken ends when its offer ends (the next day change at `dayStartsAtUtcHour`, or the bounty's event end) plus `extraHoursToFinish` (0): the client gets that end as `PlayerQuestData.endTime` and hides the quest after it; the server drops it (`QuestSave.DropExpired`, on the next quest message, accept or hand-in), refuses its hand-in and stops counting kills for it, and tells the client once with `completedOutcomes` false (shown as failed). Quests taken before this rule get one day from when they were taken. The original time limits (`QuestConfig.timeLimit`, `QuestTableConfig.maxDuration`) are empty in the client: same day is a reconstruction.
- **History** (`PlayerQuests.Send`, the only sender of `ClientReceivePlayerQuests`, which the client replaces whole): the
  tutorial quests (`tut_01` ... `tut_complete`) count as done once the account finished a tutorial; a quest handed in is kept
  under its instance id, so the same quest can come back on another day.
- **Kills** (`QuestHandler.EnemyKilled`, from `Enemies` for each player that gets the loot): a kill goal counts when the dead
  unit's templateName is one of the goal's units. A collect goal drops its quest item (`quest_ambergris`...) from its units
  with the game's `unitDropChance` (1 = always; `collectDropChanceMultiplier`) until the player owns enough.
- **Hand in**: kill goals full and the collect items in the cargo (then the storage); the items are taken (`consumeItems`).
- **Rewards (a reconstruction, `quests.json` `rewards`)**: plane XP = the kill XP of the goal units times the amount, times
  `planeXpFactor` (3; world-boss quests `bossPlaneXpFactor` 1), at least `minimumPlaneXp`; pilot XP `pilotXpPerTier` (40) and
  `currencyPerTier` (30 newscrap) times the quest tier (world-boss quests x `bossMultiplier` 2); an item from
  `loot_tables\quest_reward.json` (60%: tier 1-2 relative, usable) or `quest_reward_boss.json` (always, one tier above). The
  quest window shows the XP and currency (`ClientReceiveQuestRewards`); the reward splash shows all
  (`ClientReceiveQuestCompletionInfo`). Examples: "Hunt: Fire Hunter" (5 flamers, tier 2) 429 plane XP, 80 pilot XP, 60 newscrap;
  "Bounty: Big Dog" (tier 3) 1060, 240, 180.
- Refusals (another day's offer, a quest not in today's set, plane level, `maxActive` (6) quests taken, not finished) go to the chat.

Testing: finish the tutorial on the account, dock at the Pub with a plane of level 1-8: 6 hunts/collects and 2 bounties. Take
"Hunt: ..." and kill its unit in the open world (the log says `kill of X counts for Q-...`), then hand it in at the Pub.

## Bounties and the daily reward (implemented)

Same code (`Server\Quests\`), same Pub window. `quests.json` `pubQuestFiles` now also lists `quests_daily` (an older
`quests.json` without it keeps only the Pub quests: add it).

- **Which bounty is open** (`QuestEvents.cs`, the game's `events` config, read in UTC): each bounty lists events in
  `requirements.events` (`event_biweekly_week1and3_thursday`: Thursdays on days 1-7 and 15-21, 8:00 for one day;
  `..._week2and4_...`, `..._week5_...` for days 29-31). While one runs, the Pub offers the bounty to everyone whose plane level
  fits; its instance seed is the event's start day and its window the event's. The goals and the tier come from the bounty's
  template (`inherit`), which the catalog now resolves.
- **Boss bounties** (`bounty_<boss>`, 12 + `_week5` copies): kill one boss; a goal with `dungeon` only counts in that dungeon
  terrain (the Frozen Horror in `DungeonIce`...). "Bounty: Throne of Meowza" is an `encounter` of `meowzaDEATH` in
  `DungeonFinalBoss`; "Special Mission: The Dig / The Vaults" are `questComplete` of the dungeon's mission. Both are done when
  that dungeon is finished (`DungeonServer.MarkFinished` -> `QuestHandler.DungeonFinished`; the dungeon comes from the goal's
  `dungeon` or its `portal_<terrain>` guidance target).
- **Squad bounties** (`bounty2_<day><n>`, "Team up with 2 other Steambirds"): kill N of the units, each kill with
  `nearbyPlayersAboveOrEq` (2) other live players of the instance within `squadNearbyRadius` (60). `squadPlayersOverride`
  (-1 = the game's number) lets a small server lower it (0 = alone).
- **Rewards** (`quests.json`): plane XP like a world-boss quest (the kills' XP times `bossPlaneXpFactor` 1), pilot XP and
  newscrap times `bossMultiplier`, and `bountyRewards`: the steel each boss bounty's text names (White Steel for the Frozen
  Horror and the Doomsday Mechanism, Yellow for Dr. Geckelston and Rei, Blue for Tiffany and Kai, Purple for the White Spider
  and the Poison God, Red for Jinn and the Traitor Phoenix, Dark for the Throne of Meowza and SN-Z), 20 each; the two special
  missions 5 of each elemental steel ("receive Elemental Steels"); squad bounties 20 of a steel by weekday (Dark Steel on
  Saturday and Sunday, the "Weekend Bounties" of the Dark Steel text). The amounts and the squad steels are a reconstruction.
  The ingredients arrive in the wallet with the "+N" notification and show in the quest window and the splash.
- **Daily reward** (`dailyreward_<weekday>`: no goal, `autoComplete`): the Pub offers the one of the day (the day starts at
  `dayStartsAtUtcHour`); taking it pays at once `dailyReward` (100 pilot XP, 150 newscrap and an item of `quest_reward` at
  half the plane level), once a day.
- The stand-in `loot_tables\ingredients\steels.json` (bosses dropping steels) was removed.

Example on Saturday 28/11/2026: the Pub offered "Special Mission: The Vaults" (finish The Vaults: 5 of each elemental steel),
"Squad Mission: Sentinel" (7 Sentinels with 2 players near: 20 Dark Steel, 17472 plane XP) and "Daily Reward: Saturday".

## Plan (in order)

1. ~~Pub quests~~ (done above).
2. ~~Boss bounties and squad bounties~~ (done above).
3. ~~Daily reward~~ (done above).
4. ~~Tutorial quests~~ (`tut_01` ... `tut_complete` count as done once a tutorial is finished: `PlayerQuests.Send`).
5. ~~Guidance arrow in the open world~~ (05/12, 0.12.0): `ServerSetPlayerActiveQuest` (`54190`) is read in the open world, and
   the quest pointer (`ClientChooseGuidanceTarget`, `54088`) shows the nearest unit of the active Pub quest's unfinished kill and
   collect goals, or the nearest guard of Meowza for the island mission (`docs/open-world.md`, "The quest pointer";
   `QuestHandler.GuidanceUnits`, `Server\World\WorldServer.Guidance.cs`).
6. Later: carrier missions (`type: mission`, with the Mission Transport), Boss Arena, the active quest outside the open world
   (saved per account, `ClientReceivePlayerActiveQuest`) and the pointer in dungeons (`fallbackGuidanceTargets`).
