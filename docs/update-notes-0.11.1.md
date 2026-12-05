# Steambirds Alliance Revive 0.11.1

**Status: released (04/12/2026).** English notes for GitHub: `release-notes-0.11.1.md`. Later changes go to `update-notes-0.11.2.md`, then `update-notes-0.12.0.md`.

Base: 0.11.0 (04/12/2026). Client **201219.1413**. Steambirds Quieter **1.28.0**.

## Launcher

- **Header PLAY / CREATE divider stays put.** The PLAY side reserves the width of Client + Server from the start, so opening PLAY does not move the divider before CREATE. The PLAY button sits against that divider, the same distance as CREATE. CREATE shows LOADING in place while the editors build. The server and game pills stay on the left; their space is reserved once the status text exists, so showing them does not shove the divider.
- **Ko-fi sits next to Discord.** The welcome page and Settings > Community have a quiet button with Ko-fi's cup. It opens https://ko-fi.com/vithor14. The cup is Ko-fi's own mark (`Branding/kofi-cup.png`), kept in color, the same way the Discord logo is.
- **The welcome page.** It opens with a short question, then whether this launcher is current: up to date, a newer release (with Update), the check failed, or not checked yet. Check now looks again. The release page stays one click away. Your settings, maps, rooms and enemy AI are not replaced. PLAY and CREATE on the page open those tabs, the same as the header buttons. What's new is the short notes of the latest release (`docs/release-notes-<version>.md`, compiled into the exe). A newer patch is listed above that release when one exists; an older patch that shipped inside the release (0.10.1) is not listed again. Full update log opens the long notes. The notes stay in English. When the check finds a release this build does not have, that release's GitHub text is what the page shows.
- **The Client tab configures the Quieter plugin.** The Game sub-tab has Configure next to Install plugin, and a Quieter sub-tab lists every option: the fixes (music, Flock Hall, death window, class abilities, dropping cargo, login without Steam, the open-world radar), what the logs hide, and the files the plugin writes. They are the keys of `BepInEx\config\local.steambirds.quieter.cfg`. A change applies the next time the game opens. While the game is open the switches stay off, because the plugin writes that file again when it closes. Restore defaults turns every known option back on and leaves any key the plugin added that this launcher does not know yet.

## Tutorial

- **Legacy speed engines restored, and back in the tutorial crate.** Build 201219 marks `engine_speed_1..10` as obsolete tier 999 with small superspeed gains. The project now patches them back to their old behavior from depots 190426..190911: tier 1..10, not obsolete, superspeed x1.07..x1.70 (`QuieterPlugin\QuieterPlugin.cs`, `Server\Items\ItemCatalog.cs`). This fixes auto-equip and comparisons (a speed engine no longer blocks normal engines as "worse"), and speed engines are included again in tier-based server item buckets and random engine rolls. `loot_tables\tutorial_walker_chest.json` now drops one of four engines (speed, destruction, power, repair), with equal chance.

## Open world

- **Imperial Palace is a margin around the whole map.** It was only the far north-east corner. The other eleven zones keep the same arrangement and shrink into the inner 86% of the land, and the land outside that, all the way around, is Imperial Palace (`highmountains`). The north-east part still reaches further in. The border wiggles like the other zone borders (`Server\World\WorldZones.cs`). The world built in advance is replaced the next time the server starts.

## Dungeons

- **Dungeon modifiers.** Each dungeon run rolls one modifier from the game's `dungeonmod_*` buffs (one change that helps and one that hurts). Everyone in that run gets the same one. The game shows the notice when the plane spawns and applies the stat changes itself; Fast Learner's extra XP is applied by the server. The list follows the dungeon loot difficulty (normal, difficult or lethal). Broken Axis is one roll, and the plane gets the version for how it flies. The modifier ends when the player leaves the dungeon. Server > Maps and dungeons > Dungeon settings has the switch (`dungeons.json` `modifiers`, on by default). A map test does not roll one.

## Build

- **The release script shows what the testing copy has that the repository does not.** `Build launcher release.ps1` compares `Launcher\dist\server` with `Server\` before it compiles, and repeats the list at the end. For maps, AI, loot tables and procedural dungeons it counts and lists files that are only in `dist`, files that differ (the zip keeps the `Server\` copy, and says which one is newer) and files under `Server\` that git has not committed. Host settings that differ are named on one line. The zip is still built from `Server\`. An AI that is only in `dist`, or that sits in `Server\ai` but was never committed, does not reach anyone else (`docs\adding-content-to-the-release.md`).
