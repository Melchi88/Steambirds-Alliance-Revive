# Steambirds Alliance Revive 0.13.0

**Status: released (06/12/2026).** English notes for GitHub. Full log: `docs/update-notes-0.13.0.md`.

Base: 0.12.0 (05/12/2026). Client **201219.1413**. Steambirds Quieter **1.31.0**.

## Multiplayer and social

- **Several Nexus.** A host can run up to 8 Rebel City rooms (`network.json`: `nexusCount`, `extraNexusPort`, `maxPlayersPerNexus`), each with its own players.
- **Accounts can move between hosts.** Server > Players > Accounts can export an account to a `.sbaccount` file and import it on another host.
- **Squads on the radar.** The server now sends squads, so the other players of the open world and of a dungeon show on the radar and the minimap.
- **Sale stalls, spectating and redeem codes.** A vendor opens a stall with `/stall` (or the plugin's F6 key) and other pilots trade with them. `/spectate` works. Redeem codes are the host's own list (`redeem-codes.json`: rewards, uses, dates).
- **Abuse reports go to the host.** The friend list's report is no longer sent to the original developer; the server writes it to `abuse-reports.txt`, and the launcher lists them under Server > Abuse reports.
- **Skill clouds.** A player who joins later sees the clouds that are already in the room, and the game's shot batch message is sent like the original server did.

## Enemies, quests and the open world

- **Enemies stop at walls** in dungeons, in the tutorial and in the open world (`enemies.json` > `wallCollision`, and `passesWalls` per unit).
- **Original-style AI for 21 more world bosses**, built from the names of their gun groups. Hosts can still pick another AI for any of them.
- **Event bosses and a live event calendar.** Kraken, Race Boss, White Spider, Kaiju, Raijin, Lightning Boss and the Treasure Ship now appear in the open world. The weekday events are announced (`/events`) and give double XP in their place.
- **Quests.** The active quest is kept per account. Dungeon missions play the Sergeant's lines and show the quest arrow, the Mission Transport list updates when a dungeon opens, and the game's conversations and batch barks work.
- **The edge of the world is a setting** (`world.json` > `edgeMode`): an invisible wall, a trip back to Rebel City, or no limit.
- **Island mission:** the last goal is ticked when the Great Leader's run is won.

## Map editor

- **Script tab.** A map's script (rules, spawns, stages, speakers, the completion rule) is edited in the editor, with no JSON by hand.
- **Appearance rebuilt around the terrain.** A table of all 68 terrains with filters, a card with its palette, floor and walls, and the terrain applies at once (Ctrl+Z undoes it). Floor pieces have a frequency (`floor.pieceWeights`).
- **View > Floor and wall look.** Fog tint on the floor, wall contrast, a shadow, an outline and a light edge make floors and walls easy to tell apart. It only changes how the editor draws.
- Ctrl+Z and Ctrl+Y work from the side panels, and renaming from a text box updates what points to the name.

## Launcher

- **Server and Client tabs are grouped** by what the host decides (Monitor, Game rules, Loot and economy, Players, World, Network), and long settings pages are split into titled groups.
- **Client > GIFs and Server > Deaths.** Every death is saved as a GIF on the player's PC, and a copy goes to a server on another PC. Both pages play them with their details.
- **RecompLauncher support.** One data folder (`--data`), `--game <folder>`, game controller navigation and the setup step `SteambirdsGameFiles.exe --prepare`.

## Steambirds Quieter 1.31.0

- **A leaner plugin.** It only does what the client alone can do. The Flock Hall art switch, the diagnostics and the telemetry patch are gone, the radar and island mission are values of the game's own config, and the server's data files are written only in export mode.
- **GIF recorder switched on**, with the death GIFs described above.
