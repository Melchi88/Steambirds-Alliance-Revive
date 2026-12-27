# Releasing a version

Last reviewed: 21/12/2026.

The whole path of a version, from the start of its cycle to the next one, so nobody has to work it out again.

**What a release is:** a GitHub release with the tag `x.y.z` (no `v`), the title `Steambirds Alliance Revive x.y.z`, the asset
`SteambirdsLauncher-x.y.z-win-x64.zip` and `docs\notes\release-notes-x.y.z.md` as its description. Publishing it posts the
description on Discord and pings `@updates` (`.github\workflows\github-releases-to-discord.yml`), and installs start to offer the
update. **Publish only when the maintainer says to.**

**Who does what:** building the zip and pushing (steps 6 and 7) are always the maintainer's, by hand, with the `.ps1` scripts.
Someone closing a version for them, an assistant included, stops after the checks and the commit and says what is left.

## At the start of a cycle

Done as soon as the previous version is out, so the welcome page of a test build lists the changes as they are made.

1. Bump `<Version>` in `Launcher\SteambirdsLauncher.csproj`.
2. Create `docs\notes\update-notes-x.y.z.md` (the full log) and `docs\notes\release-notes-x.y.z.md` (the short text), both with the
   line `**Status: not released.**` near the top. A build of that version shows them on its welcome page, marked in progress.
3. Change the version lines: `CLAUDE.md` (*Where things stand* and the "in progress" rule) and the status line of `CHECKLIST.md`.
4. While the version is worked on, every change to the game, the server, the launcher or the editors gets a line in the update
   notes, and in the release notes when players notice it. Docs-only changes get none.
5. If the cycle grows into a bigger release (a patch `0.18.1` that becomes `0.19.0`), rename both notes files and change the
   version in the places above.

A change to the plugin bumps its version too: `QuieterPlugin\QuieterPlugin.cs` (`Version` and the change comment),
`Launcher\Core\QuieterConfig.cs` (`FallbackVersion`), `CLAUDE.md`, `CHECKLIST.md` and both notes files. The export plugin
(`ExportPlugin\ExportPlugin.cs`, `Version`) moves only when the export changes; its version heads the data files it writes.

## Releasing

### 1. The tree

```powershell
git status
```

```powershell
.\"pull from github.ps1"
```

### 2. Credits

Everybody who is not the maintainer and whose work goes in this version is thanked by name: code, pull requests, maps, rooms,
enemy AI, formations, loot tables, art, research. Replace `0.18.0` and the date with the last release and its date.

```powershell
git fetch --tags
```

```powershell
git log 0.18.0..HEAD --format="%an" | Sort-Object -Unique
```

```powershell
gh pr list --state merged --search "merged:>=2026-12-20" --json number,author,title
```

Authors of the content changed since the last release (AI, formations, maps and rooms carry `author`; community maps are also
named `..._by_<name>`):

```powershell
git diff --name-only 0.18.0 -- Server/maps Server/ai Server/procedural_dungeons Server/loot_tables | Where-Object { $_ -like "*.json" -and (Test-Path $_) } | ForEach-Object { Select-String -Path $_ -Pattern '"author":\s*"([^"]+)"' -List } | Group-Object { $_.Matches[0].Groups[1].Value } | ForEach-Object { "== $($_.Name): $($_.Count) file(s)"; $_.Group.Path }
```

Write them in:

- `release-notes-x.y.z.md`, a `## Thanks` section at the top, one paragraph per person:
  `**Thank you, Name ([@handle](https://github.com/handle)).** What they did (pull request [#N](url)).`
- `update-notes-x.y.z.md`, the same.
- `README.md` > *Credits*, for a new person or source.

### 3. The notes

- Read both notes files against `git log`: nothing missing, nothing that did not ship.
- The release notes are for players: short, what changes for them, and *Updating from* the previous version. Keep the file
  under 4,096 characters: the workflow that posts it on Discord cuts the description there. *(reviewed 26/12/2026)*
- **Launcher translations:** fill the texts that `es.json`, `fr.json` and `zh-CN.json` are missing (`Launcher\lang\README.md`),
  until this reports no errors. A warning is worth reading: it can be a command or a file name that was translated by mistake.
  *(reviewed 25/12/2026)*

  ```powershell
  python -I tools\check_translations.py
  ```
- Set the status line of **both** files to `**Status: released (dd/mm/yyyy).**`. Do it before building: an unreleased log is shown
  as in progress by its own build and hidden by every other one.
- `CHECKLIST.md`: state of what changed, the summary table recomputed, the status line.
- `CLAUDE.md` > *Where things stand*: released version and date.

### 4. Checks

```powershell
dotnet build Server\SteambirdsServer.csproj -nologo -v q -clp:ErrorsOnly
```

```powershell
dotnet build Launcher\SteambirdsLauncher.csproj -nologo -v q -clp:ErrorsOnly
```

```powershell
dotnet build QuieterPlugin\QuieterPlugin.csproj -c Release -nologo -v q -clp:ErrorsOnly
dotnet build ExportPlugin\SteambirdsExport.csproj -c Release -nologo -v q -clp:ErrorsOnly
```

```powershell
dotnet build GameFiles\SteambirdsGameFiles.csproj -nologo -v q -clp:ErrorsOnly
```

The launcher's self-tests (each prints `ok` and exits 0), from `Launcher\bin\Debug\net8.0-windows`:
`SteambirdsLauncher.exe --notes-selftest`, `--controller-selftest`, `--self-update-selftest`, `--quieter-config-selftest`.

### 5. Commit

When the maintainer asks for it, with a message that starts with the version:

```powershell
git add -A
```

```powershell
git commit -m "x.y.z: what changed"
```

### 6. The zip (the maintainer)

```powershell
.\"Build launcher release.ps1"
```

It takes the version from the launcher project, stops on an AI file with no origin or on a game file in the package, and writes
`Release\SteambirdsLauncher-x.y.z-win-x64.zip`. Read its `Launcher\dist\server vs Server` section: a map or AI that exists only in
the testing copy, or that git has not committed, does not reach anyone. Ask the maintainer before bringing one in (keep only the
newest version of a unit's AI).

### 7. Push (the maintainer)

```powershell
.\"Push to GitHub.ps1" "x.y.z"
```

It builds the testing copy first and stops if that fails, and commits what is still uncommitted. If it had to pull new
commits from GitHub, build the zip again.

### 8. Publish (on the maintainer's word)

```powershell
gh release create x.y.z "Release\SteambirdsLauncher-x.y.z-win-x64.zip" --title "Steambirds Alliance Revive x.y.z" --notes-file docs\notes\release-notes-x.y.z.md --target main
```

A wrong text is fixed by editing the release on GitHub; the workflow's manual run (*Releases to Discord* > *Run workflow*, with the
tag) posts it again.

### 9. After

- `gh release view x.y.z`: the asset is there and the release is the latest.
- The Discord post arrived.
- A launcher of the previous version offers the update (welcome page > *Check now*).
- Start the next cycle (above).
