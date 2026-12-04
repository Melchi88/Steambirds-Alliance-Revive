# Steambirds Alliance Revive 0.11.1

On top of 0.11.0 (04/12/2026). Client **201219.1413** is unchanged; plugin **Steambirds Quieter 1.28.0**. Everything rebuilt without original data is a reconstruction.
Released 04/12/2026. Full log: `docs/update-notes-0.11.1.md`.

## Launcher

- **A redesigned welcome page:** whether this launcher is current, the notes of the latest release (and of a newer patch when one exists), and PLAY / CREATE cards that open those tabs.
- **Ko-fi next to Discord** on the welcome page and in Settings > Community (https://ko-fi.com/vithor14).
- **Header PLAY and CREATE stay centered** and keep a steady width while they load.
- **Configure the Quieter plugin** from the Client tab (fixes, what the logs hide, files it writes). Changes apply the next time the game opens.

## Play

- **Speed engines work again.** The old Sport Engine line (`engine_speed_1..10`) is restored to its pre-201219 tiers and superspeed curve, so a tier 1 drop no longer blocks better engines. The tutorial crate drops one of four engines (speed, destruction, power, repair). Not played yet.
- **Dungeon modifiers.** Each dungeon run rolls one of the game's modifiers (one help, one hurt). Server > Maps and dungeons can turn them off. Not played yet.

## Open world

- **Imperial Palace is the endgame margin around the whole map**, not only the far north-east corner. The other zones shrink into the inner land. The world built in advance is replaced the next time the server starts.

## Build

- **The release script lists** what differs between the testing copy (`Launcher\dist\server`) and the repository before it builds the zip.

## Still needs a game test

The speed engines, dungeon modifiers and the new Imperial Palace layout were checked in the editors and on the server, not in a full game session. Please try them and report what breaks.
