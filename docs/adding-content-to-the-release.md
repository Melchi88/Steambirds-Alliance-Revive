# Adding content to the release

How a map, room, AI, loot table or setting (yours or one from the community) gets into the release zip, and how it becomes the
default. The example used here is the community Nexus by Ulisesvolador, the default since 0.11.0.

Written on 03/12/2026. When this note and `Build launcher release.ps1` disagree, the script is right.

## 1. Where things are

| Folder | What it is |
|---|---|
| `Server\` (the repository) | **The source of the release.** Only what is here is published |
| `Launcher\dist\server\` | Your testing copy. The launcher's editors write here. Never published |
| `server\defaults\` (inside the zip) | Where the release puts everything a player may change |

Something made in the launcher is in `dist` only. **Copy it to `Server\`** or it does not ship:

```powershell
Copy-Item C:\Steambirds\Launcher\dist\server\maps\my_map.json C:\Steambirds\Server\maps\
```

`Build launcher.ps1` never replaces a file that `dist` already has (it lists the ones that differ). To test the project's
version of a file, delete it in `dist` and build again.

`Build launcher release.ps1` prints the comparison before it compiles, and again at the end. For `maps`, `ai`,
`loot_tables` and `procedural_dungeons` it lists what is only in `dist`, what differs (the zip keeps the `Server\` copy,
and which file is newer) and what git has not committed under `Server\`. Host settings that differ are named on one line:
`dist` is this PC, the zip uses `Server\`. An AI that exists only in `dist`, or a file under `Server\ai` that is still
untracked, is not on GitHub and does not reach anyone else. The zip is still built from `Server\`.

## 2. What the zip takes

| From `Server\` | In the zip | Notes |
|---|---|---|
| `maps\`, `procedural_dungeons\`, `ai\`, `loot_tables\` | `server\defaults\<folder>\` | every file; the `README.md` files stay next to the server |
| host settings: `combatsim`, `crafting`, `dungeons`, `enemies`, `items`, `network`, `progression`, `quests`, `social`, `stores`, `unit-origins`, `world` (`.json`) | `server\defaults\` | the list is `$hostSettingFiles` in the script |
| `appsettings.json` | `server\` | replaced by every update |

Also in the zip: the launcher, the server, `SteambirdsGameFiles.exe`, the plugin, `Launcher\lang\`, `recomplauncher.json`,
the READMEs and the LICENSE.

**Never in the zip:** game files (pictures, audio, DLLs, `configBinary`, `server\data`, `editor-assets`), accounts, logs,
backups, and the files the server writes while it runs (`flocks.json`, `world-map.json`, `world-live.json`,
`world-enemies.json`, `world-enemy-defaults.json`). So the enemy lists edited in *Server > Open world* do **not** ship.
The script stops when it finds a forbidden file in the package.

A **new folder** of data has to be added to `$releaseFolders`, a **new settings file** to `$hostSettingFiles` and to `saves`
in `recomplauncher.json`. The script warns about both.

## 3. A community map, step by step (the new Nexus)

1. **Name the file.** Put it in `Server\maps\`. The file name is the id of the map (lower case, underscores):
   `nexus_by_ulisesvolador.json`. The `"id"` inside must be the same, or the server logs a warning.
   A Nexus or tutorial map must not start with `dungeon` or `map_maker`: the launcher does not offer those for them.
2. **English only.** Names, ids and notes inside the file. The community Nexus came with `Loja (Store)`, `Oficina (Workshop)`
   and notes in Portuguese; they were translated before it became the default.
3. **Credit the author** in the map's `"note"` (and in the file name if they like). Be sure they agree to publish it under the
   project's license.
4. **Check it has what the original has.** For a Nexus: `spawn`, `collisions` and the nine buildings, by `prefab`: Store 24
   (with `"store": "store_general"`), Storage 14, Pilot's Pub 23, Workshop 26, Flock Hall 28, Hangar 12, Pilot School 27,
   Combat Sim 29, Mission Transport 30. Format: `docs\map-format.md`.
5. **Test it.** Build, pick it in *Server > Maps and dungeons*, start the server and fly: dock at every building, check the
   walls and that no building is out of reach. Reading the file is not a test.
6. **Make it the default** (section 4).
7. **Write it down:** a line in the update notes of the version in progress, and `CHECKLIST.md` if a state changed.

## 4. Making a map the default

| Default of | In `Server\dungeons.json` | In the code |
|---|---|---|
| Nexus | `"nexusMap"` | `Shared\Maps\DefaultMaps.cs` (`Nexus`): used by the server and the launcher when the field is empty or names a missing file |
| Tutorial | `"tutorialMap"` | `DefaultTutorialMap` in `Server\Dungeons\DungeonCatalog.cs` **and** `Launcher\Core\DungeonCatalogFile.cs` |
| A dungeon | `"map"` of its entry in `"dungeons"` | nothing |
| A procedural dungeon | `"procedural": true` and `"proceduralFolder"` of its entry | nothing |

Keep the old map in the project: hosts can still choose it.

## 5. Other kinds of content

- **Dungeon map:** `Server\maps\dungeon_<name>.json`, then point the dungeon's `"map"` at it.
- **Procedural rooms:** `Server\procedural_dungeons\<dungeon>\<start|common|loot|miniboss|boss|trophy>\<id>.json`
  (`docs\procedural-dungeons.md`). A new dungeon folder needs `_dungeonassets.json` and `_dungeonhost.json`, and a line for
  its `_dungeonhost.json` in `saves` of `recomplauncher.json`.
- **Enemy AI:** brains in `Server\ai\brains\` (`generic`, `world`, `dungeons\<name>`), behaviors in `ai\behaviors\`, formations
  in `ai\formations\` (`Server\ai\README.md`). The file name is the id. Bring every file the AI refers to. A file exported with
  *File > Export* is a package: read it with *File > Import...* and copy the files that creates; a package dropped into
  `brains\` does not load. Do not keep `_Version2` copies.
- **Loot tables:** `Server\loot_tables\<id>.json` (`Server\loot_tables\README.md`).
- **Settings:** `Server\*.json`. They are the values of a **new** install.
- **Launcher texts:** `L.T(...)` plus the entry in `Launcher\lang\pt-BR.json` and `_template.json`.

## 6. What reaches players who already have the project

An update only **creates** what is missing in `server\` (`docs\recomplauncher.md`):

| You change in the release | On an existing install |
|---|---|
| add a new file (map, room, AI...) | it appears |
| change a file that already shipped | **nothing**: the player keeps theirs (deleting theirs brings the new one if it is a setting; for data, also remove its line from `server\defaults-delivered.txt`) |
| remove or rename a file | the old one stays |
| change a setting, such as `"nexusMap"` | **nothing**: their `dungeons.json` stays |
| add a dungeon to `Server\dungeons.json` (a new `type`) | the entry is added to their `dungeons.json`, after the one before it in yours (`Shared\Defaults\DungeonListDefaults.cs`); a later change to that entry does not reach them |

So the new default Nexus reaches new installs by itself. Players who already have the project get the map file, and have to
pick it in *Server > Maps and dungeons*: say so in the release notes. To get a corrected version of a map to everyone, ship it
under a new name.

## 7. Release

1. Build what you touched (commands in `CLAUDE.md`, "Build and verify").
2. Test with the launcher:

```powershell
& "C:\Steambirds\Build launcher.ps1"
```

3. Close the update notes and write the short release text (`docs\release-notes-<version>.md`).
4. Make the zip, and read the comparison it prints first (and again at the end): AI and other files that are only in
   `dist`, that differ, or that git has not committed. The zip still comes from `Server\`. Also read its warnings:

```powershell
& "C:\Steambirds\Build launcher release.ps1"
```

5. Unzip it into an empty folder, run `SteambirdsGameFiles.exe`, open the launcher and check that `server\maps\` was filled and
   the new content is there.
6. Commit and push:

```powershell
& "C:\Steambirds\Push to GitHub.ps1" "Release <version>"
```

7. In GitHub: *Releases > Draft a new release*, attach `Release\SteambirdsLauncher-<version>-win-x64.zip`.
