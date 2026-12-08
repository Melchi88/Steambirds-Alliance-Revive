# Steambirds Alliance Revive 0.14.0

**Status: released (08/12/2026).** English notes for GitHub. Full log: `docs/update-notes-0.14.0.md`.

On top of 0.13.2 (07/12/2026). Client **201219.1413** is unchanged. Plugin **Steambirds Quieter 1.34.0** (was 1.33.0): PLAY installs it in the game by itself. Run `SteambirdsGameFiles.exe` again to get the pictures of the new *Icon over the head* list.

## Multiplayer

- **Turrets and mines belong to the right plane.** Every plane now has one id, the same on every screen. An engineer's *teleport to turret* finds only their own turrets, and an enemy's homing shot names the same plane for everybody.

## Launcher

- **Nexus combat shows up before the server has run.** The launcher adds the settings an older `network.json` lacks as soon as Server > Network and multiplayer opens.
- **The enemies of each biome can be edited again.** The AI, Formation and Amount cells of Server > Open world stay open after a click.

## Editors

- **A new layout for Enemy AI and Formation.** A menu bar, a context bar with the AI picker, a left panel that folds away (units and enemy types), one simulator toolbar, and a panel at the bottom with the problems, the log and the routes. An AI is two pages, *States* and *Whole AI*, in sections that fold. Panel sizes are remembered, and everything fits at 1366x768. Nothing was taken away, and the files are written the same way.
- **A state can summon several kinds of unit.** The summons are edited in one place, the Enemy AI tab; Formation's *Phase summons* lists them with *Edit in Enemy AI*.
- **New AI options.** *Always shoots*; a *random* summon place, and every place says what it does; *Kill all summons when the leader dies*; units left where a unit dies; the first shot delay, a lifetime and *Does not count to clear the room* in the AI itself; *Icon over the head*, with the game's own pictures (the red ! of the original enemies).
- **Easier editing.** Behavior files are edited and opened in the editor, F2 renames what has the focus, the fields a choice does not read are hidden or gray (a setting), and Formation has a problems panel.
- **Fixes.** Two states never share a name, a link edit marks the formation unsaved, and the launcher in Portuguese has no English texts left in these tabs.
