# Steambirds Alliance Revive 0.12.0

**Status: not released.** Changes for 0.12.0 go here until the release.

Base: 0.11.0 (04/12/2026). Client **201219.1413**. Steambirds Quieter **1.28.0**.

## Launcher

- **The Client tab configures the Quieter plugin.** The Game sub-tab has Configure next to Install plugin, and a Quieter sub-tab lists every option: the fixes (music, Flock Hall, death window, class abilities, dropping cargo, login without Steam, the open-world radar), what the logs hide, and the files the plugin writes. They are the keys of `BepInEx\config\local.steambirds.quieter.cfg`. A change applies the next time the game opens. While the game is open the switches stay off, because the plugin writes that file again when it closes. Restore defaults turns every known option back on and leaves any key the plugin added that this launcher does not know yet.

## Open world

- **Imperial Palace is a margin around the whole map.** It was only the far north-east corner. The other eleven zones keep the same arrangement and shrink into the inner 86% of the land, and the land outside that, all the way around, is Imperial Palace (`highmountains`). The north-east part still reaches further in. The border wiggles like the other zone borders (`Server\World\WorldZones.cs`). The world built in advance is replaced the next time the server starts.

## Build

- **The release script shows what the testing copy has that the repository does not.** `Build launcher release.ps1` compares `Launcher\dist\server` with `Server\` before it compiles, and repeats the list at the end. For maps, AI, loot tables and procedural dungeons it counts and lists files that are only in `dist`, files that differ (the zip keeps the `Server\` copy, and says which one is newer) and files under `Server\` that git has not committed. Host settings that differ are named on one line. The zip is still built from `Server\`. An AI that is only in `dist`, or that sits in `Server\ai` but was never committed, does not reach anyone else (`docs\adding-content-to-the-release.md`).
