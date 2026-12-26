# Quests: what the game has, and a plan

Last reviewed: 20/12/2026.

Research on build 201219.1413, after the Workshop crafting (`docs\crafting.md`), which already uses the quest
messages. **Steps 1 to 4 of the plan are implemented** (compiled and checked offline, not tested in the game): the
Pub quests, the bounties and the daily reward ("Pub quests" and "Bounties and the daily reward" below).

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
  tutorial quests count as done once the account finished a tutorial, except while the first mission is still open (below):
  `tut_01`, each later mission once it is finished, `tut_complete` (also from the start unless `campaignLocksPub`) and
  `tut_campaign` after `tut_05` (`TutorialCampaign.History`). A quest handed in is kept under its instance id, so the same quest can come back on another day.

## First mission

The game's `quests_tutorial` quest `tut_01` ("First Mission") is a permanent mission: kill 3 of `trainA01` (texts: Scavenger
Convoy), requirement `finishedTutorial`, played on the open world (`missions` entry `tut_01`, `serverRole: World`, scenario
`Basic`). The sergeant's lines are the conversations `tut_01_start` and `tut_01_complete`. The last line of the completion
talk tells the pilot to teleport to Rebel City.

`Server\Quests\FirstMission.cs` assigns that quest when the walker tutorial is left and the mission is not done yet, sends
the pilot to the open world, tracks the kills (the same path as a Pub kill goal; the pointer uses it too) and, at 3, plays
`tut_01_complete` and then switches to the Nexus. Until then a Nexus login is sent back to the world. City Ruins already
keeps two trains and replaces one immediately (`WorldBiomeMinimum`), so the third kill is a convoy that came back; if the
host set that minimum to 0, the pointer still brings one in on the beach. The later missions, `tut_02` to `tut_05`, are in
`docs\tutorial-campaign.md` (0.16.0); by default the Pub still opens after `tut_01`. An account that
finished the walker before this mission existed is not sent back. `/reset_tutorial`, or leaving the tutorial again, starts the
mission over.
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
4. ~~Tutorial quests~~ (`tut_01` in 0.15.0, `tut_02` to `tut_05` in 0.16.0: `docs\tutorial-campaign.md`).
5. ~~Guidance arrow in the open world~~ (05/12, 0.12.0): `ServerSetPlayerActiveQuest` (`54190`) is read in the open world, and
   the quest pointer (`ClientChooseGuidanceTarget`, `54088`) shows the nearest unit of the active Pub quest's unfinished kill and
   collect goals, or the nearest guard of Meowza for the island mission (`docs/open-world.md`, "The quest pointer";
   `QuestHandler.GuidanceUnits`, `Server\World\WorldServer.Guidance.cs`).
6. ~~The active quest outside the open world (saved per account, `ClientReceivePlayerActiveQuest`), the pointer in dungeons
   (`fallbackGuidanceTargets`), the mission lines, the carrier-mission messages, squads, conversations and batch barks~~ (06/12,
   0.13.0: "Active quest, mission quests, conversations and squads" below).
7. Later: the open-world missions (`DQ_*`, `type: mission` with a `World` server role) and Boss Arena as a mission.
   ~~The answer of `ServerRequestQuestGoalSourceInfo` (`12007`)~~ is done (0.20.0, "Goal source info" and "What each quest field means"
   below); the squads' power levels (`13505`) are done too (0.20.0, `docs/social.md`).

## Active quest, mission quests, conversations and squads

Code in `Server\Quests\` (`ActiveQuests.cs`, `MissionQuests.cs`, `QuestDialogues.cs`, `Conversations.cs`, `BatchSpeech.cs`),
`Server\Dungeons\` (`MissionTransport.cs`, `MissionUpdates.cs`, `DungeonServer.Guidance.cs`) and `Server\Social\Squads*.cs`.
Compiled and the data checked against the game's `configBinary`; not played yet.

- **Active quest** (`54190` / `54091`). The player's choice is saved per account (`account.json`, `quests.activeQuestId`: `null` = never
  chosen, `""` = none) on every server, and the welcome carries it (`PlayerData.activeQuestId`). A never-chosen account starts the open
  world on its island mission, as before. An island id is only used again by the welcome of the same world (the client makes the island
  mission active by itself on the world and Meowza servers); anything else must be a quest the account has taken. When a quest is
  handed in, dropped or runs out (`PlayerQuests.Send`), an active quest that is gone is cleared and the client is told with
  `ClientReceivePlayerActiveQuest`, so the quest box and the pointer clear. This build has `onlyMissionQuestsCanBeActive` true, so the
  client never lets a Pub quest be active: only a mission quest or the island mission can be.
- **Mission quest of a dungeon** (`MissionQuests`). The `missions` config gives each dungeon terrain a `questId`
  (`dungeon_bomb`, `dungeon_finalboss_01`, `BA_tank_3boss`...) and the quest holds the goals (`encounter` / `kill` of a unit) and the
  game's own `guidanceEnabled`. A dungeon has no quest instance on this server (the mission is picked from the carrier or the list,
  not taken at a giver), so only these three things are used: the start line, the closing line and the pointer. The Dig is the
  exception (0.17.3): entering it sends `dungeon_rescue_01` as the tracked quest, and the quest leaves when the drill is destroyed
  or when every goal is done (`docs/the-dig.md`).
- **Quest dialogues** (`7334`). `ClientShowQuestDialogueOnEvent(questId, "onStart", 0)` makes the client play the Sergeant's lines of
  `Texts/<language>/quests` (`dialogueOnStart`, `dialogueOnComplete`...) over the player's plane. Sent when a player's plane first
  appears in a run (not on a respawn) and, with `onComplete`, when the dungeon is completed. Checked against the game's texts: only the start lines of three dungeons play, `dungeon_finalboss_01` (Meowza's throne room, `DungeonFinalBoss`), `dungeon_thief_01` (The Thief) and `dungeon_rescue_01` (the rescue dungeon). No quest of a dungeon has a `dialogueOnComplete` in this build, so the closing call sends nothing there yet (it is ready for a quest that has one). The other quests of the 53 that have lines are tutorial, escort and open-world hunt missions.
- **Quest pointer in dungeons** (`DungeonServer.Guidance.cs`). The nearest live unit of the mission's goals (and its
  `fallbackGuidanceTargets`: Meowza's goal is her wreck `meowzaDEATH`, the pointer goes to `meowza`), with the world's timing
  (`questGuidanceInterval` 8 s, `questGuidanceHysteresis` 15, a dead target replaced at once). Only where the game's goal says
  `guidanceEnabled` (true by default). In the game's `missions` data the pointer is on for Meowza (both throne rooms), The Three Brothers, The Sneezy and The Thief, and off for the other dungeons of the list (Bomb Factory, Ice, Fire, the arenas, the snake, the temple, the eye, the space dungeon, the grind, the obstacle course): those get no pointer. The goal unit of Meowza's second room and of The Three Brothers is a wreck (`meowza2DEATH`) and a reward box (`3brothers_reward`) that may only exist at the end of the run, and the pointer only shows while such a unit is in the room, so it may stay dark there until the server has one (not checked in the game). `dungeons.json` `questPointer: false` turns it off.
- **Quest pointer in the Rebel City** (`Quests\NexusQuestPointer.cs`, 0.20.0). While the quest a player tracks has a goal that is not done and
  names a dungeon ("dungeon.id", or the `portal_<terrain>` entry of its `fallbackGuidanceTargets`: `portal_DungeonRescue` is The Dig,
  `portal_DungeonThief` is The Vaults, and the bounties done in one dungeon), the arrow of the game points at that dungeon's carrier in the city,
  when the city has it for that player (`inNexus`, open, `entryMode` with carriers). It goes by `ClientChooseGuidanceTarget` `54088` naming the
  carrier's unit, is cleared when the mission is done, dropped or changed, and is sent again every 20 s because the client forgets it when the
  player changes the tracked quest. The original server's rule for when to point is not known: this is a reconstruction. `dungeons.json`
  `nexusQuestPointer` (default `true`) turns it off. Only the Nexus does it; the open world and the dungeons keep their own pointers. *(reviewed 23/12/2026)*
- **Carrier missions** (`MissionTransport`, `MissionUpdates`). The list gained the schedule: the `Upcoming` half holds the turned-on
  dungeons with a future `opensAt` or the next window of their repeating schedule (at most `lookAheadTotalMaxVisible` 5, soonest first). Every `missionListUpdatePeriod` (10 s) the
  Nexus compares what the list holds with what it held and sends `ClientMissionsChanged` (`12002`) to its players when it differs
  (a dungeon opens, the host turns one on or off, `entryMode` changes), which makes an open mission window ask again. When a dungeon is
  completed every player gets `ClientMissionsPickFollowUpMission` (`12003`, "press the missions key": the client's opt-in banner for
  `pickFollowUpTimeout` 600 s); while it is up the dungeon server answers the list and the join like the Nexus, so the next mission can
  be picked before the exit carrier takes the player back. Nothing is sent when `entryMode` is `portals`.
  The game's `missions` data has no times (the original server scheduled the missions). A fan guide says that after the
  "Together" update (12/03/2020) the Meowza fight was offered on the carrier once an hour: a dungeon entry may repeat its window
  (`repeatEveryMinutes`, `openForMinutes`, off by default; `docs/dungeon-server.md`, *A repeating schedule*; `docs/original-game-history.md`) *(reviewed 23/12/2026)*.
- **Conversations** (`27100`-`27103`, `Conversations.cs`). `ServerRequestConversation` (the client wanted one it may not start by
  itself) is answered with `ClientStartConversation` when the id is one of the game's 62; `/conversation ID` (admin command) starts any
  of them; `ServerReportConversationStart/End` are logged (`[CONVERSATION]`). 58 of the 62 are `clientTriggerable` and start from the
  client's own hints and buffs. The four only a server started (`mission_already_completed`, `skydungeonfail`, `skydungeonfail_boss`,
  `test`) need content the server does not have.
- **Batch barks** (`7333`, `BatchSpeech.cs`). One message with several lines said by one unit. The format and the list (count + 1) are
  the client's; the delays are rebuilt (each line starts `dialogueDefaultDelay` -2.5 s before the end of the line before it, with the
  lifetime the client gives the text). A dungeon map's `barks` entry written `"keyA|keyB|keyC"` is said as one batch (`DungeonServer.Bark`);
  a key the texts do not have is left out. `docs/map-format.md`.
- **Squads** (`13500`-`13505`, `Squads*.cs`; rebuilt in 0.20.0: who is grouped, who leads and the power levels are the host's choice, `docs/social.md`,
  *Squads*). The first version, kept as the `room` grouping, made the open world and each dungeon instance (the rooms of `PlayerRelay`, not the Nexus or the
  tutorial) one squad: the first player in leads, the next ones are added (`ClientSquadJoined` to the newcomer,
  `ClientSquadUpdated ADD_MEMBER` to the others), and when the leader goes the next in line takes over (`SET_LEADER`). The game's config (`squad`, `showNonSquadPlayersInRadar` false, in its `configBinary`) makes the client draw only the players of its squad on the radar and the minimap outside the Nexus. The squad is what puts the other players of a room on the radar and gives `/tp` its "squad leader" (since Steambirds Quieter 1.31.0 the plugin no longer lifts the squad rule itself: it only lifts the distance cutoff and the cap, `PlayerRadarAnyDistance`; not seen in the game). `ServerSquadRequestToLeave` leaves the squad (`ClientSquadLeft`), `ServerSquadRequestToJoin`
  joins it again. The original grouped by distance (30 units), flock and mission (the `original` grouping rebuilds it) and sent `ClientSquadSetPowerLevel`
  (`13505`: damage and armor factors that even out planes of different levels; sent since 0.20.0 in the `full` mode).
  A fan guide (`docs/original-game-history.md`) says the leader was the player with the most XP (the data only says the server
  picked one when the group changed, `pickLeaderWhenGroupChanges`; the project leads with the most XP), that low-level players were buffed near high-level ones (the
  `13505` power curves) and that a player outside the leader's radius got a zoomed camera. The client does that zoom and a warning
  by itself (`SquadLostWarning`, `SquadRadius`, `GameClient`): a member farther from the leader than the terrain's
  `squadClientZoomInDistance` (else `clientDefaultZoomInDistance` 30) sees the "lost squad" warning and the camera zooms in by
  `clientZoomInMod` 0.99, down to 0.98 over 50 more units; every member sees a pulsing circle around the leader, scaled to that
  distance. The boss fight terrains (the arenas, both Meowza rooms, The Three Brothers, The Urchin's Sea) set 1000. With the
  `room` grouping a whole room is one squad, so a player more than 30 units from the leader in the open world or in another dungeon probably gets that
  warning; the `original` grouping keeps a squad within chains of 30 units, so it hardly does (not checked in the game).

## Goal source info (`12007`)

`ServerRequestQuestGoalSourceInfo(questInstanceId, goalIndex)` is asked by the quest window for every goal it draws, to write "Found in mission:
X" under it with "now" or a countdown. The answer (`QuestGoalSources.cs`) points a goal that kills, collects from or meets a unit at the mission
of this server's carrier list whose own quest has that unit as its goal (`missions` config + `MissionQuests`): "now" while the dungeon is open,
else the time of the soonest one scheduled (`dungeons.json` `opensAt`), else no time. A unit that is the goal of more missions than the
game's `questGoalSourceThresholdHideCommon` (10) is "common" and shows no source. The other half of the original answer, the crafting quests
that make an ingredient and the open-world missions that drop it, lived in the original server's tables, so those goals show nothing (what the
server answered before). Reading the shipped data, almost every goal of the Pub quests names open-world units, so the line shows for the few
that are also the goal of a dungeon mission. *(reviewed 21/12/2026)*

## What each quest field means for this server

Audit of the fields of `Quests/*` and the quest keys of `global` (0.20.0). A field is **used** when the server reads it, **client** when only
the game's own client acts on it (the server needs to do nothing), and **mission** when it belongs to the mission quests of the carrier
list (the 212 `type: mission` quests of `quests_daily`: `DQ_*`, `BA_*`, `dungeon_*`, `SP_*`, `escort_*`), which this server does not run as quest
instances: a dungeon mission is picked from the carrier or the list, and `MissionQuests` only uses its start line, its closing line and its pointer.
*(reviewed 21/12/2026)*

| Field | State |
|---|---|
| `type`, `source`, `template`, `obsolete`, `inherit`, `tier`, `requirements` (`planeLevelMin/Max`, `quests`, `events`), `goals` (`kill`, `collect`, `encounter`, `questComplete`; `units`, `items`, `target`, `unitDropChance`, `consumeItems`, `dungeon`, `nearbyPlayersAboveOrEq`, `fallbackGuidanceTargets`, `guidanceEnabled`), `autoComplete`, `dialogueOnStart` | used |
| `replayConfig`, `replayInstance`, `replayConfigTimeout`, `permanent` | used through the shape of the Pub: a giver quest that is not permanent has the game's defaults `replayConfig` Immediate and `replayInstance` Never, which is "each daily instance can be taken once and the same quest comes back as another instance". The only Pub quests that set it are the 7 `dailyreward_<weekday>` (`afterTimeout`, one day on the config id): each weekday has its own config id and is offered once a week, so the one-instance-a-day rule is already stricter. Mission and test quests use the other values (`UntilSuccessful`...); they would matter if missions became quest instances |
| `showInaccessible`, `listSortPriority`, `interestingToAcquire`, `invisible`, `category`, `rewardTier`, `rewardCategory`, `rewardDestination`, `overrideTypeTranslationKey`, `allowedEnv`, `testersOnly` | client (the Pub window hides, sorts and labels by itself; test and beta quests are not in `pubQuestFiles`) |
| `activeRequirements` | client (`QuestInstance.CanActivate`: the quest box says "reach plane level N to activate"). Only mission quests and two test quests have it |
| `limitToLocation`, `joinActivateUnits`, `joinActivateGoalUnits`, `joinTimeout`, `joinIfNoPlayers`, `joinRequirements`, `activateTimeout`, `squadProgressSharing`, `squadStartsNearbyQuestTarget`, `timeLimit`, `modUnits` | mission (and a few test quests): needs the mission quest instance the original server ran |
| `global`: `questJoinMinTimeLeft`, `questNoPlayerDeleteTimeout`, `questInstance*`, `questListUpdatePeriod`, `questUpdatePeriod`, `questSpawning*`, `nexusRemovesUnfinishedMissionQuests`, `noSquadRemovesUnfinishedMissionQuests`, `nexusSpawnQuestHelpers`, `questNearbyUnitsActivateSystemEnabled`, `questItemDropDamageNotNearby`, `questKillGoalDamageNotNearby` | the timers and rules of that quest instance engine: nothing in the client reads them. The tracked mission here (The Dig's `dungeon_rescue_01`) already leaves with the run, which is what the two "removes unfinished mission quests" keys did |
| `global`: `questGoalSourceThresholdHideCommon` | used by the goal source info above |
| `global`: `questEndTimeLow`, `questEndTimeWarn`, `questNotificationTime`, `questTriggerRecentTime`, `onlyMissionQuestsCanBeActive`, `completelyDisableIslandQuests`, `questEncounterDistance*` | client (the quest box colors, the notice length, the checks of `CanAcceptQuest`; the island quests are the open world's: `docs/open-world.md`) |

The conversations (`27100`-`27103`) and the quick chat lines are the client's (a conversation is started by the client's own hints; the server
answers `ServerRequestConversation`); the only server half of the quick chat is the speed limit (`docs/social.md`). The pilot class and skill
fields the server never reads are the client's too: `basicTutorial`, `additionalTutorial`, `sortKey`, `totalUpgradeCap`, `itemActionCombo`,
`permanentActionsBasedOnItems`, `aimSecondaryRange` and the two `damageMultiplierWhen...Superspeeding` of the plane classes (the plane's own
client computes its damage), and `passives` and `volatileConditions` of the skills (the plugin and the client run the skill effects; the
server checks points, requirements and top level). *(reviewed 21/12/2026)*
