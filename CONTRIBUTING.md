# Contributing

Last reviewed: 20/12/2026.

Thank you for helping. This project is maintained by the community, so the rules below keep the code readable for
the next person and keep the game's files out of the repository. To talk to the community first, join the
[Discord](https://discord.gg/sNwTk7T4mu).

## Before you start

1. Read [README.md](README.md) (installation) and [CHECKLIST.md](CHECKLIST.md) (what is done and what is next).
2. Pick a checklist item, or open an issue describing what you want to change. For a large change, talk first.
3. Build the project once (see the README) so you know the tools work on your PC.

## Ground rules

- **Never commit game files**: assets, DLLs, `configBinary`, decompiled code, `Server\data\`, `Server\catalog\`, accounts, logs. The
  `.gitignore` covers the usual ones; check `git status` before committing. *(reviewed 21/12/2026)*
- **English everywhere**: identifiers, file and folder names, comments, log messages, map and settings field names, the
  ids and notes inside maps, README/CONTRIBUTING files, `docs\` and the update notes. The only Portuguese text of the
  project is the launcher's translation, `lang\pt-BR.json` (the other translations are beside it). There is no compatibility layer for the old Portuguese names.
- **Data, not code**: maps, enemies, dungeons, loot and settings live in files that the server reads and reloads. Do not
  hardcode content in C# when it can be a file the host or the community can edit.
- **Stay close to the original game.** Anything rebuilt without original data must be marked as a reconstruction (in the
  file that holds it, or in a comment) and, when it makes sense, be configurable. This is the community's version: the best of
  the old and the new builds, with options to customize; by default the newer build's additions apply, without its removals. *(reviewed 21/12/2026)*
- **Community content keeps working.** From 0.18.x on, a new version reads the maps, rooms, AI, formations and loot tables
  made with an older one as they are. Add fields as optional, with the old behavior when absent, and never drop or rename one
  without still reading the old name. *(reviewed 21/12/2026)*
- **Split big files.** A file over about 40 KB is split when it next needs changing, or when that makes sense: `partial`
  classes split by topic (see `Server\Enemies*.cs`, `Server\Game*.cs`, `Server\Program*.cs`) or a new file per topic, in the
  folder of the area (`Items`, `Dungeons`, `World`, `Social`, `Stores`...). *(reviewed 21/12/2026)*

## Code

- C# 12 / .NET 8 for the server and the launcher; .NET Framework 4.6 for the BepInEx plugin (the game runs on it).
- Nullable reference types are on. Do not silence warnings with `!` when a real check is possible.
- Use the existing helpers (`Json`, `TextFiles`, `ConfigBinary`, `Maps`) instead of writing new ones. In the launcher,
  use the themed controls and `Ui.*` (`Launcher\UI\Controls`) instead of plain WinForms controls, and put every text
  through `L.T(...)` / `L.F(...)` with its translation in `Launcher\lang\pt-BR.json` and `_template.json` (the Spanish,
  French and Chinese files are filled at the end of each version).
- Comments explain *why* (the game's behavior, the protocol rule, the reconstruction), not what the code does.
- Log lines start with a tag in capitals in square brackets, like `[ENEMY]`, `[MAP]`, `[DUNGEON]`. Keep the tags in English.

## Build and test

Build every project you touched, from the project folder:

```powershell
dotnet build Server\SteambirdsServer.csproj -nologo -v q -clp:ErrorsOnly
dotnet build Launcher\SteambirdsLauncher.csproj -nologo -v q -clp:ErrorsOnly
dotnet build QuieterPlugin\QuieterPlugin.csproj -c Release -nologo -v q -clp:ErrorsOnly
dotnet build ExportPlugin\SteambirdsExport.csproj -c Release -nologo -v q -clp:ErrorsOnly
dotnet build GameFiles\SteambirdsGameFiles.csproj -nologo -v q -clp:ErrorsOnly
```

The plugin needs the game's DLLs (see `CLAUDE.md`, "Build and verify"). To run what you built, use the launcher:
`.\"Build launcher.ps1"` puts everything in `Launcher\dist` and the server and the game are started from its Server and
Client tabs. Do not share `Launcher\dist` as it is (it holds your accounts and logs); the release zip comes from
`.\"Build launcher release.ps1"`.

The build must finish with no errors. Warnings are welcome to fix, but they do not block a change.

Tests in the game are manual. When your change touches gameplay, say in the pull request:

- what you tested (the map, the dungeon, the plane, the chat command);
- what you saw in `server-report.txt` (search for your log tag; do not paste the whole file).

Before you share a report or a log, remove the account data: `server-report.txt` includes the accounts' `account.json`
files, which hold Steam IDs.

## Maps and dungeons

- A map is a `.json` file in `Server\maps\`. The format is in `docs\map-format.md` (all field names in English).
- Enemy AI and behaviors are `.json` files in `Server\ai\` (format: `Server\ai\README.md`); loot tables are files in
  `Server\loot_tables\` (`README.md` there); the host settings are `Server\*.json` (`dungeons.json`, `world.json`,
  `stores.json`, `social.json`...).
- Edit maps with the launcher's map editor, or by hand, and open them in the editor to check them (the validator lists
  errors and warnings). Say in the pull request when a map was changed by hand.
- Every enemy AI, behavior and formation file says who made it and how: `author` and `madeBy` (`hand`, `assisted`,
  `original`, `batch`; `Server\ai\README.md`, *Who made a file*). The editors do not save a file without them, and the
  release build stops on one.

## Documentation

- Update [CHECKLIST.md](CHECKLIST.md) when the state of an area changes (done, partial, missing). Keep its style.
- Design notes in `docs\` are snapshots (all in English): when they disagree with the code, the code and the checklist are
  right. Update the note when your change affects it, and fix what you notice is wrong. *(reviewed 21/12/2026)*
- Review dates are per paragraph: a reviewed paragraph ends with *(reviewed dd/mm/yyyy)*, and the *Last reviewed* date of the
  doc covers the paragraphs without one. Other dates in a text (when something was added or tested) are history, not review
  dates. *(reviewed 21/12/2026)*
- Update the README when a command, a path or a requirement changes. Keep use (playing, hosting, creating) and development
  apart, as the launcher keeps PLAY and CREATE. *(reviewed 21/12/2026)*
- A change to the game, the server, the launcher or the editors gets a line in the update notes of the version in progress
  (`docs\notes\update-notes-<version>.md`), and in its release notes when players notice it. Docs-only changes get none. *(reviewed 21/12/2026)*

## Commits and pull requests

- Clear messages in English that start with the version they are for, for example
  `0.19.0: enemies: split scripts into a partial class`. A commit may cover more than one subject. *(reviewed 21/12/2026)*
- Describe the change, the reason, what you tested and what is still missing in the pull request.

## License of contributions

By contributing (code, maps, rooms, enemy AI, formations, loot tables, text or art) you agree that your work is published
under the project's [MIT license](LICENSE). Never contribute files of the game itself. Content made with others says who
made it (`author`), and every contributor is thanked in the notes of the release that carries their work. *(reviewed 21/12/2026)*

## Reporting bugs

Open an issue with: the game build and the launcher version, what you did, what you expected, what happened, and the
lines of `server-report.txt` around the problem (without account data). Screenshots help with the map editor and the
launcher.

## Code of conduct

Be kind and specific. The people reviewing this work are volunteers, and so are the people reporting bugs.
