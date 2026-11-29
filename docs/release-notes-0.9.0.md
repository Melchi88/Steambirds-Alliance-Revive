# Steambirds Alliance Revive 0.9.0

On top of 0.8.1. Client **201219.1413** and plugin **1.22.0** are unchanged. Everything rebuilt without original data is a reconstruction.
This text is a draft: check it against `docs/update-notes-0.9.0.md` (the full log) before publishing.

## Thanks

**Thank you, Melchi ([@Melchi88](https://github.com/Melchi88)).** Pull requests [#7](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/7) and
[#8](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/8) brought the meowzaDB drop rates of 40 bosses and minibosses, Workshop crafting,
the ingredient drops and the Pilot's Pub quests, and made the plugin build find the game through Steam's registry path.

## Items, crafting and quests

- **Workshop crafting:** the game's 398 recipes (copper tier upgrades, SPEC and ELEM, unique weapons, boss trails, nanites, bundles, conversions).
  What each recipe makes only lived on the original server, so it is rebuilt from the recipe names and `crafting.json`. Nanites can be paid in parts.
- **Ingredient drops:** copper, dungeon and island catalysts and boss ingredients drop on kills (`loot_tables\ingredients`, `items.json` `extraLootTables`). Rates are a reconstruction.
- **Pilot's Pub quests:** the game's hunts, collects and world-boss quests, boss and squad bounties on the game's event calendar, and the daily reward.
  A fixed daily set per player, at most 6 taken. Settings in `quests.json`.
- **Boss drops from meowzaDB:** 40 units, one loot table each.

Crafting, drops and quests were played only in part (a collect quest, a crafting run, The Vaults bounty, the daily reward). Boss bounties in their dungeons,
Throne of Meowza and squad bounties are not tested yet.

## Enemy AI and formations

- Real gun patterns from the game's own data in the simulator and on the server (spread, sprinklers, weapon sync).
- Fixes to the AI editors: units lists that agree, the AI field no longer saving its label, the enemy types window keeping the rest of the type, unit pictures no longer turning into dotted squares.

## RecompLauncher

- The release zip now carries `recomplauncher.json`: [RecompLauncher](https://recomplauncher.com) can install the project, ask for your game folder and run `SteambirdsGameFiles.exe --prepare` for you. The classic flow (unzip, run `SteambirdsLauncher.exe`) is unchanged.
- Host settings (`progression`, `items`, `crafting`, `quests`...) now ship in `server\defaults\` and are only created when missing, so an update never replaces yours. This also helps anyone who updates by hand.

## Other

- The ten design notes that were in Portuguese, and the shipped maps, are now in English.
- `README.md` has the RecompLauncher badge. Full log: `docs/update-notes-0.9.0.md`.
