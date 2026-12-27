# Steambirds Alliance Revive 0.20.0

**Status: released (26/12/2026).** English notes for GitHub. Full log: `docs/notes/update-notes-0.20.0.md`.

On top of 0.19.0. Client **201219.1413**. Plugin **Steambirds Quieter 1.46.0**: PLAY installs it.

## Thanks

**Thank you, Zacharias Xenakis ([@Xarishark](https://github.com/Xarishark)).** Under RecompLauncher, players now see only the game's Discord status, not a second one, and its page says what the PC needs (pull request [#15](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/15)).

## Play

- **Enemies follow the game's rules:** status effects (slow, confuse, burn...) work on them, new ones are shielded for a moment and some regenerate.
- **Bosses** take less damage the more pilots are near (a host can change it per unit). Meowza goes for the best-equipped pilot.
- **Open world:** no group spawns beside your plane, distant enemies stand still until someone comes, and leashed ones turn back. An island timer and a difficulty option are there, off.
- **Dungeons:** a pilot limit per run, live counts on the portals, Meowza's Throne and The Three Brothers chain to the next one, and Rebel City points at your mission's dungeon.
- **Death:** a new server uses the last build's rule: the plane stays in the hangar, its items wear one level and half of its upgrades are lost.
- **Squads** show on the radar and even out their power: weaker pilots are lifted, stronger ones lowered to the place's tier.
- **Store:** a daily Sales shelf and a free "Buy currency" window.
- **Also:** flockmates nearby give bonus XP, mines slow enemies, Highlands robots lay laser towers, The Dig's supply chests stay shielded until you are close, and weekday events give better loot.

## Editors

- A step-by-step **tutorial in every editor**, with animated diagrams and ready-made examples.
- **Enemy AI:** many more conditions and actions, markers and variables, size, opacity and tint per state, a new weapon list and Undo/Redo.
- **Map editor:** a *Hints* tab (the game's hints, bubbles and fireworks) and a *Next dungeon* section.

## Launcher and server

- **Spanish, French and Simplified Chinese** (translated with AI: tell us what reads wrong).
- **Help for every setting** of the Client and Server tabs (**F1**), with tutorials to play and to host.
- **New settings:** pages for Crafting, Sales and Quests, and more for the open world and the dungeons.
- **Network page:** tests your router ports and shows your public IP when they are open.
- **A lighter server tick** in a busy open world.
- **Leaner Quieter plugin:** nothing is sent to the original developer anymore. The chat filter switch (the game has its own), the F6 stall key (use `/stall`) and the unlimited radar are gone.

## Updating from 0.19.0

The update brings the release's maps, enemy AI, formations, rooms and loot tables; copies you changed go to `server\_backup\update-<date>`. Your settings stay, so a server you already host keeps its old death rule, its old squads and no Sales shelf: turn the new ones on in the Server tab.
