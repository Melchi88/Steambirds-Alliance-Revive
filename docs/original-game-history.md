# The original game: history and community sources

Last reviewed: 20/12/2026.

What two community documents say about how the game changed while it was hosted, checked against the game data on
07/12/2026. Use it to tell which era a rule belongs to: the client is build 201219 (after every update below), while the
older builds in `VersoesAntigas\` (190426 to 190911) are from before the first big update.

## Sources

- **"Steambirds Alliance Fan Guide" by Ulisesvolador** (a `.docx` shared by players; it warns that its information may be
  inaccurate, since there were few official sources). The timeline of the updates since launch, the weapon types and tiers,
  where each tier dropped, and the planes with their skills. Its numbers marked "(?)" are guesses. Not kept in the repository
  (it is full of game screenshots).
- **"SBA weapon information wiki backup"** (a `.docx` copy of the fan wiki's weapon pages): shots, damage, rate of fire,
  range, clip and description of every weapon, by type and tier. Nothing in it is new to the project: the server reads the
  same values from the configBinary. The "Variants" of an ultra-rare weapon are its crafted tiers (`docs/crafting.md`). Its notes
  on mechanics the client runs by itself:
  - Swords (Paladin, Vampire): the plane moves 20% slower while the blade is out; a multishot boost makes one damage tick hit
    twice; the tip hits from 3.25 to 6.5 units and the blade from 1 to 4 (an enemy in the overlap takes both).
  - Arcs (Merlin, Shieldmaiden): lock on to one enemy 4.2 to 6.75 units away in a 60° cone ahead; the lock breaks when the target
    dies or goes far, the clip empties or the player stops firing.
  - Phantom Curtain was called Hawkeye Sniper; it lowers the damage multiplier by 80% and jams on hit.
- **Videos** the guide lists, not used by the project yet: weapon patterns `youtu.be/yJ4UytpvlSo`, a special wasp
  `youtu.be/Tq6Nmt3Pn7g`, Medic gameplay `youtu.be/_O5RLG6yGXk`, `youtu.be/3Plsp6b6JWA`, `youtu.be/A_gpoeMCj98`, and the
  channel `youtube.com/@zemzemmerson` (many gameplay videos). Other videos already used: `docs/nexus-rebel-city.md`, `docs/the-dig.md`.

## Timeline of the hosted game (from the fan guide)

| Date | Update | What changed |
|---|---|---|
| 22/08/2019 | Official launch | Lag and disconnections; the player count fell from 1400+ to about 100. Build 190828 is from six days later. |
| 29/08/2019 | Small QoL update | Temple of Bast: enemy stats, altar rooms and new enemies. Engineer changes, server fixes. The day after build 190828, so that build's data predates the altar rooms. |
| 06/11/2019 | First post-launch mega update | Weapon changes, the Military Academy dungeon, flocks, the Combat Sim (ranked; the top places got items), and a softer permadeath: items only got worse stats on death and some upgrades were lost. |
| 17/12/2019 | Vampire update | The Vampire plane and the Combat Sim's Survival mode. |
| 12/03/2020 | "Together" update | Squads: a leader (the player with the most XP) with a radius around it, debuffs and a big camera zoom outside it, and a buff for low-level players near high-level ones in dangerous dungeons, missions and boss fights. Speed engines removed. Crafting of tier 9 and 10 weapons removed (copper only for crafted weapons). Islands removed as the way to play: missions are picked at the carrier in Rebel City, dungeons no longer drop from bosses, Boss Arena added, the Meowza fight offered once an hour. |
| 08/06/2020 | Urchin update | The last update: the Urchin boss. |
| 19/02/2021 | Shutdown | Announced on the game's Discord on 09/02/2021; the servers went down on the morning (US time) of 19/02/2021. |

The project mixes eras on purpose in a few places: speed engines are patched back to their pre-"Together" behavior
(`docs/items-and-loot.md`), and the open world is played as islands.

## Checked against the game data (07/12/2026)

- **Death rule.** `global.usePermadeath` is `true` in every old build (190426, 190609, 190709, 190828, 190911) and `false` in
  201219, which also has `deathUpgradeReduction` 0.5, `defaultItemConditionDegradation` 1 and `itemConditionDegradationTable`
  `{0: 2, -4: 1, -5: 0}`. The client only declares these fields (`GlobalConfig`), so they were rules of the original server. This
  matches the guide's softer permadeath of 06/11/2019. The server's `"permadeath": true` is the launch rule and `false`, the default of a new install since 0.20.0, is the
  final build's rule with its wear and upgrade loss as options (`docs/progression.md`, *The death rule*). *(reviewed 23/12/2026)*
- **Squads.** The 201219 `squad` config has the leader rules (`pickLeaderWhenGroupChanges`, `aroundDistanceThreshold` 30,
  `durationLeaderWithoutOthersToDemote` 20), the camera zoom (`clientDefaultZoomInDistance` 30, `clientZoomInMod` 0.99 down to
  `clientZoomInModEnd` 0.98 over `clientZoomInModDistance` 50: only 1 to 2% in this build) and the power curves of the low-level buff
  (`damagePowerCurve`, `armorPowerCurve` and their `DiffToInc` / `DiffToNerf` graphs, message `13505`). The terrains of the boss fights
  (`DungeonBossArena`, `DungeonArena1`, `DungeonArena2`, `Dungeon3Brothers`, `DungeonFinalBoss`, `DungeonFinalBoss2`,
  `DungeonOrbitroid`) set `squadClientZoomInDistance` 1000. The data does not say how the leader was picked; the guide says the
  player with the most XP. What the project does: `docs/social.md` (Squads).
- **Meowza once an hour.** The game's `missions` data lists `dungeon_finalboss_01` / `_02` with no times: the original server
  scheduled the missions. Not rebuilt (`docs/quests.md`, Carrier missions).
- **Where weapons dropped** (guide): tier 0 is a new plane's gear; tiers 1 to 8 came from island enemies and minibosses; tiers 9
  and 10 were a common drop of island bosses, Meowza 1 and 2, The Three Brothers and level 20 dungeons; elemental weapons came from
  elemental bosses and some treasure rooms (uncommon); special weapons from bosses, the Combat Sim and treasure rooms (very rare).
  The bosses already use the rates of meowzaDB (`docs/dungeon-server.md`); this is a guide for the rebuilt tables
  (`normal.json`, `dungeon_chest*.json`).

## Claims not confirmed

- A healing skill received during the fall animation saves the plane: no dying state was found in the client code.
- The Combat Sim gave items to the top places: in 201219 its rewards are gold, gems and a trail (`docs/combat-sim.md`); items may
  belong to an earlier version.
- The skill durations of the guide (most marked "?").
