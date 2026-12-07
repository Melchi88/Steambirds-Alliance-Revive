# Pilot and plane progression (server v7; reviewed on 29/11/2026)

Section 3 of the checklist. In the game, XP per kill, level, class unlocks (14/11 and 22/11), the plane change in the hangar, permadeath and healing (23/11) have been checked. Retirement, the XP boost, item rewards and the currency for pilot XP (24/11, `docs/update-notes-0.6.0.md`) have not been played yet. Code in `Server\Progression` and `Server\GameData`, names and comments in English.

## Where the data comes from

The server reads the **configBinary** of the installed game (`Steambirds_Data\StreamingAssets\configBinary`): the single file the client loads all its configs from (DarkConfig, LZMA-compressed). Search order: `Server\data\configBinary`, the `STEAMBIRDS_GAME` folder, the folder above BepInEx and the default folder of depot 386011. Without it the tables of build 190828, built in, apply.

| Data | Config | Use |
|---|---|---|
| Plane levels | `global.xpTargets` (levels 2–20; 225000 XP at 20 in build 201219) | XP → level |
| Pilot ranks | `global.pilotXpTargets` (1–200) | pilot XP → rank |
| Pilot XP of a plane | `pilotScore` (per rank; best rate 250 plane XP : 1 pilot XP) | real time and death |
| Real-time share | `global.realTimePlaneXPProportion` (0.9 in build 201219) | `Pilot.computedXP` |
| XP per kill | `tierConfig.xpTiers` + `Units/*` (`maxHitPoints`, `tier`, `xpMultiplier`) | see the formula |
| Skills | `skills`, `skillTree` | validation at the Pilot School |
| Class unlocks | `unlocks`, `playerclasses.unlockItemId`, `global.startingClassUnlocks` | new classes |
| Buffs | `buffs` | account buffs |
| Class name | `Texts/<language>/planeclasses` | death screen |

Confirmed in the first test (build 201219.1413): 1953 configs, 1641 units, 200 skills in 100 groups, 15 unlock rules, 126 buffs, `pilotScore` with the 200 ranks. `death` comes empty. `career_rewards` has 13 ids without a rank: `career_reward_storage_1..12` (chest) and `career_reward_hangar_1` (hangar slot).

## Rules (from the client code)

- **Kill:** XP = base health × `xpTiers[tier]` × `xpMultiplier` (reconstructed; the formula only existed on the original server, but `xpTiers` ≈ 0.19 × `healthTiers`, so it gives about 19% of the real health). Limit of the original (`GameServer.GetXpActuallyAwarded`, which came whole in the decompilation): at most half of the current level; at the maximum level, `xpLimitForMaxLevel`. It sends `ClientUpdatePlayer` `61589` (bar, level up, new class effect) and `TriggerPlayerSkill(OnKill)` `65038`, which the client never fires by itself. Bosses with `showPostFightDetails` get `ClientPostFightDetails` `61590`, with each player's share of the damage (health actually taken from the enemy ÷ total); below the unit's `damageThreshold` (default 0.5%) the boss does not drop loot for that player.
- **Pilot XP in real time:** the client shows `baselineXP` + `realTimePlaneXPProportion` × `pilotScore(rank, XP)` of **every plane in the hangar** (flying or not). The rank only comes from the server, so the server raises the rank as soon as that total passes the next target, even in flight, and adjusts `baselineXP` so the total does not jump (the conversion table changes with the rank). The meowzaDB calculator (meowzadb.com/xp) describes the same rule for an older build: 65% in real time and the other 35% only when the plane is **retired**. In this build the hangar has the "Retire plane" button (`ServerRetirePlane` `12153`): `Progression\PlaneRetirement.cs` pays the pilot XP that did not count yet and the currency (`pilotXpPer1Currency`), sends `ClientRemovePlane` `55111` and moves the equipped items to storage (22/11, not played).
- **Fall:** the client stays still at the place of the fall waiting for `ClientDeathSummaryInformation` `43727`. With permadeath, the plane leaves the account and its real-time share (90%) goes to `baselineXP`. The rest (10%) only enters if the host turns on `deathPilotXpBonus`. The screen shows class, level, "+pilot XP" (that share plus the bonus), "rank up" and the rank. Closing it fades the camera to black and sends `ServerSendMeToNexus`. That includes a death in Rebel City: the server reconnects the player to the Nexus with no plane, and the selection camera sits on the Hangar (the buildings are sent with the floor).
- **Death rule by build (found 07/12/2026):** every build up to 190911 has `global.usePermadeath` true; 201219, the client of this project, has it false, with `deathUpgradeReduction` 0.5, `defaultItemConditionDegradation` 1 and `itemConditionDegradationTable` (`{0: 2, -4: 1, -5: 0}`). The client only declares these fields, so they were rules of the original server. A fan guide dates the change to the update of 06/11/2019: from then on a downed plane stayed, its items lost condition and some upgrades were lost (`docs/original-game-history.md`). So `"permadeath": true`, the default, is the launch rule, although `progression.json`, `ProgressionSettings.cs` and the launcher's tooltip call it "original"; `false` brings the plane back with everything, with no wear and no upgrade loss. The final build's rule is not built (Open, below).
- **Plane change in the hangar** (`15839`; played on 23/11): the client sends `ServerRequestChangePlayerPlane` `15839` and stops the camera. The server removes the current plane with `KillUnitsBatch` and `KillReason.ChangePlane` (16), which does not count as a death, and creates the chosen one in the same place with another shortId (1000 → 1001…): the client discards a spawn whose id is still alive. The new plane enters 0.25 s later, so the old one leaves in one frame and the new one enters in another. Without this the player is stuck in the hangar.
- **Skills:** points = rank − 1. A group holds a single skill (learning the other returns the points of the first). Group requirements: rank, class level reached (`highestLevels`), or/and/not. Error → `ClientSkillChangeError` `65040`; success → `UpdatePlayerSkills` `65037`.
- **Class unlocks:** `unlocks` rules (always / classLevelGreater) with the highest level of each class. Tested: walker level 9 → paladin.
- **Pre-release classes (0.13.2, plugin 1.32.0):** the game data has two more classes marked `preRelease`, Big Bird (`bigbird`) and Angler (`angler`), the same in every build from 190426 to 201219 and with no unlock rule. The client drops them while it loads its config (`SBConfig.IsPreReleaseContentRestricted` returns a constant true). Steambirds Quieter 1.32.0 patches that check and `IsShowingPreleaseContent` before the configs load (`QuieterPlugin\PreReleasePlanes.cs`), then sets each pre-release class to `hideIfLocked` with its own unlock item `playerclass_<id>` (`Shared\Classes\PreReleaseClasses.cs`, the same rule in the server and the launcher): the game gives Big Bird `playerclass_daggerknight`, Dagger Knight's item. So a pre-release plane shows in the hangar and the Pilot School only for an account that has its item, and only the host gives it: `startingUnlocks` or an account's unlocks (Edit account). `unlockAllClasses` and the launcher's *All* button leave them out, and no redeem code can give them (no item unlocks a class).
  The server spawns them with the `netIdShort` the client computes (`PlayerData.TryGetClassNetId`: the class's `hashOverride`, else the Mono hash of the id; bigbird 29788, angler 24692), and their starting items come from the game data. Every client of a room needs plugin 1.32.0 or newer: `PlayerScript.ApplyEntOptions` throws on another player's class the client does not know. The patch also loads the two pre-release items `anchor_0` and `charge_0`.
  They are prototypes the original game never finished, kept as they are: Big Bird has Raptor's model (`PlayerRaptor`) and Dagger Knight's portrait, the `machinegun_minigun` gun (tier 100, in no loot tier; firing slows the plane to 10% speed and 30% turn) and Paladin's `healaura`. Angler has Engineer's model and portrait, `triple` and `shotgun` guns, and the pre-release `anchor_0`, which spawns `allyanchor`: an invisible ally whose only gun does 0 damage, so the anchor does nothing. Neither class has skills in the skill tree or a description (Big Bird's flavor text is empty).
- **Career rewards:** the client asks for the list (`12159`) but never asks for the delivery (`12161`); the server delivers by itself when the rank is reached (`12162`). Types delivered: PilotXp, PlaneXp, Unlock and Item (22/11: `Items\ItemDelivery`, with a `PendingRewardItems` queue when there is no room).
- **XP boost (22/11):** the consumable `planexpboost` turns on a timed plane XP bonus (`PlaneXpBoost`); the client shows it in the buff list (`ClientUpdatePlayerDataPlaneXpBoost` `48944` and the two fields of the welcome).
- **Portrait:** this build has no screen to choose a portrait; the original server rolled it. In this build all 69 pieces are whole portraits (`portrait_player_A_01` … `W_03`, slot Base), so the roll is of a single base.
- **Nearby players:** `ClientReceiveReliableStats(0, time, count)` every second (radius `reliableStats_nearbyPlayerCountRadius`, the client forgets it after 3 s).

## progression.json (host)

Created with the defaults in the server folder and reread when saved: `planeXpMultiplier`, `pilotXpMultiplier` (multiplies the real-time pilot XP and the bonus), `capXpPerKill`, `permadeath`, `deathPilotXpBonus` (0 = original; 1 = the pilot gets 100% of the plane's value on the fall), `skillLoadoutSlots` (default 3; the original was 1 + store), `hangarSlots` (default 3; the original was 2 + store), `startingPilotLevel`, `startingUnlocks`, `unlockAllClasses`, `unlockClassesByLevel`, `postFightDetails`, `killSkillTrigger`, `randomPortrait`, `validateSkills`, `careerRewards`, `events` (0.13.0: announcements and the double XP of the weekday events, `docs/scheduled-events.md`; the kill XP is multiplied by `ScheduledEvents.XpMultiplier` after the dungeon modifier). Keys the version does not know appear in the log (the old `deathPilotXpShare` is gone).

## Chat commands

`/progression` (help), `/pilot`, `/xp N`, `/level N`, `/rank N`, `/reset_pilot`, `/buff ID`, `/buffs`, `/no_buffs`, `/portrait` (`Chat commands.md`).

## Account

`account.json` gained `Pilot` (rank, `BaselineXp`, loadouts, portrait, buffs, `HighestLevels`, `Unlocks`, rewards delivered, kills) and, in each plane, `Xp`, `Level` and `BankedPilotXp` (the fall bonus already paid, only used with permadeath off).

## Plugin (1.20.0 onward; the current one is 1.24.0)

- `portraits_config.txt` with the portrait pieces (`SteambirdsGameFiles.exe` copies it to `Server\data`).
- Fix: from the 2nd death on, the client reopens the death window with the numbers of the previous death (`DeathWrapupStateMachine.hasDeathStats` never goes back to false). The patch forgets the old numbers when it starts waiting for the new ones.
- 1.23.0, class abilities (`CloudEffectFixes.cs`, config `[Fixes] FixClassAbilities`): applies the damage boost the server sends in `ClientCloudEffect` (factor in `physicalDamage`) with `UnitScript.receiveExternalDamageBoost`, turns on the shield and the damage resistance the same way (`receiveExternalShielded`, `receiveExternalDamageResist`; `Game.CloudEffects.cs`), makes the numbers of boosted shots yellow, shows every poison number (the client drops them for 3 s per unit) and fills the damage of the bash in `ServerReportUnitDamage` (the client sends 0). Server side: `Skills/DamageBoost.cs`, `Skills/CloudDamage.cs`, `Skills/CloudEffectMessage.cs`, `Game.DamageBoost.cs`.

## Open

- Check in the game the formula of XP per kill and the speed of leveling.
- The rank of each career reward (the 13 ids exist, the ranks are not in the configBinary).
- Equipment saved on death (`DeathLootConfig.salvageRandomEquipment`): done as a host option (`deathSalvageRandomEquipment` in `items.json`); it still needs a test.
- The death rule of build 201219 (see *Death rule by build*): the plane stays, its items lose condition (`ItemCatalog.DegradedCondition` already does the step, today only for salvaged items) and the upgrades shrink by `deathUpgradeReduction` (0.5). Not built. The data does not say which items wore (the equipped ones only, or the cargo too), whether the upgrades meant are the plane's permanent ones (`upgrade_*`, kept in `_accumulatedItems`), or how a half was rounded.
- Multiplayer: `IncrementPlayerStats` `879` for healing other players; the trigger relay (`TriggerOtherPlayerSkill`) exists since 22/11, not tested with two PCs.
- Currency for pilot XP (`pilotXpPer1Currency`, `pilotXpCurrencyAwardThreshold`, `pilotXpCurrencyId`, `ClientNotificationGiveCurrencyForPilotXp` `54391`): done on 24/11. It applies on retirement and on the plane's fall (`PlaneRetirement.PayCurrencyForPilotXp`); it counts only the part that did not count in real time and was not paid before. It still needs a test in the game and a check of the real `pilotXpCurrencyId` of the configBinary (the log of the fall and of the retirement shows the id used).
