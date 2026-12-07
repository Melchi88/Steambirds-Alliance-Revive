# Steambirds Alliance Revive 0.13.2

**Status: released (07/12/2026).** English notes for GitHub. Full log: `docs/update-notes-0.13.2.md`.

On top of 0.13.1 (07/12/2026). Client **201219.1413** is unchanged. Plugin **Steambirds Quieter 1.33.0** (was 1.31.0): PLAY installs it in the game by itself.

## Thanks

**Thank you, Yebin.** The Urchin's Sea is played in Yebin's arena for the Urchin (`dungeon_orbitroid_by_yebin`), a map made from scratch: its floor, walls, boss and exit are Yebin's.

## Dungeons

- **The Urchin's Sea.** The game's hidden tier 10 dungeon is back, in Yebin's arena for the Urchin (see the thanks above). The way in is the game's own: when Golden Rei dies, a Mysterious Spiky Box appears at the end of The Three Brothers, and a Pain Idol (crafted at the Workshop) used next to it opens a carrier to The Urchin's Sea for the whole run. A carrier in the Nexus and in the Mission Transport also goes there.
- **New dungeons reach existing installs.** An update now adds a dungeon of the release to the host's own `dungeons.json` once, and keeps every value, comment and order the host had. A dungeon the host deletes stays deleted.

## Multiplayer

- **Nexus combat, a host option.** A new switch in Server > Network and multiplayer > Nexus lets players shoot and use every skill in the Nexus, seen by the other players there, still with no damage between players. Off by default, as in the original game. Players who want to shoot need plugin 1.33.0.
- **network.json gets the keys it lacks.** An older file now shows every setting in the launcher.

## Planes

- **Big Bird and Angler can be flown.** The game's two unfinished pre-release planes fly when the host gives them (Server > New account defaults, or an account's unlocks). They are kept as the game left them. Every player of the server needs plugin 1.32.0 or newer.

## Deaths

- **The host's own deaths get their GIF on Discord.** The plugin now makes the GIF of a death itself, so a switch of server right after the crash (a dungeon sending the player back to the Nexus) no longer loses it.

## Launcher

- **Client: Servers and game on one page.** The server list on the left (a colored dot for each server's state) and the pilot, game and plugin cards on the right, right above PLAY.
- **The community server is in every launcher.** Every search asks it, and the servers typed in Connect by IP, over HTTP, so an internet server shows online even when its search port is closed.
- **PLAY updates the Quieter plugin by itself.** It installs the launcher's plugin when the game has none or an older one.
- **Smaller fixes.** Dagger Knight stays ticked in the starting unlocks, the chosen server keeps its highlight, and lists no longer keep a stray horizontal scroll bar after the window shrinks.

## Editors

- **An AI with no states no longer throws.** The unit holds still, in the Enemy AI simulator and on the server. Reloading an AI keeps a shielded state's shield.
