# Build launcher release.ps1
# Builds the zip of the launcher for GitHub Releases: everything a PC that has never run the project needs, and nothing else.
#
#   Release\SteambirdsLauncher-<version>-win-x64.zip
#     SteambirdsLauncher\SteambirdsLauncher.exe     the launcher (self-contained: nobody needs .NET installed)
#     SteambirdsLauncher\SteambirdsGameFiles.exe    takes the game files from the player's own copy of the game
#     SteambirdsLauncher\plugin\QuieterPlugin.dll   the plugin the launcher / SteambirdsGameFiles.exe install in the game
#     SteambirdsLauncher\plugin\SteambirdsExport.dll  the export mode, in the game only while SteambirdsGameFiles.exe runs
#     SteambirdsLauncher\lang\                      launcher languages (English is built in)
#     SteambirdsLauncher\server\SteambirdsServer.exe  the server the launcher starts, next to appsettings.json
#     SteambirdsLauncher\server\defaults\           everything a player may change: the host settings (network.json,
#                                                    progression.json, items.json...), maps\, procedural_dungeons\, ai\ and
#                                                    loot_tables\. The launcher, the server and SteambirdsGameFiles.exe create each
#                                                    file in server\ when it is missing; settings are never replaced, maps,
#                                                    AI, rooms and loot tables follow the release (release-content.txt)
#     SteambirdsLauncher\recomplauncher.json        the manifest of RecompLauncher (docs\recomplauncher.md), next to the exe
#     SteambirdsLauncher\README.md, SteambirdsGameFiles-README.md, LICENSE
#
# NO game file goes into the zip: configBinary, the data files of the plugin (units_config.txt...), the item catalog and the
# map editor pictures (editor-assets) belong to the game. Each player makes them from their own copy with
# SteambirdsGameFiles.exe. Player accounts, launcher settings, logs and backups stay out too.
# Before zipping, the script checks the package for those files and stops if it finds one.
# It also stops, before building, when an enemy AI, behavior or formation file does not say how it was made ("madeBy").
#
# Before building, the script compares Launcher\dist\server with Server\ (maps, ai, loot tables, procedural dungeons
# and the host settings). It lists files that are only in the testing copy, files that differ (the zip keeps the
# Server\ copy) and files under Server\ that git has not committed. The zip is still built from Server\.
#
# Usage:  .\"Build launcher release.ps1"                       (version = the one in Launcher\SteambirdsLauncher.csproj)
#         .\"Build launcher release.ps1" -Version 0.7.0
#         .\"Build launcher release.ps1" -Version 0.7.0 -NoPause
# Everything shown on screen is also written to Release\build\release.log.

param(
    [string]$Version = "",
    [switch]$NoPause
)

$root = $PSScriptRoot
if (-not $root) { $root = "C:\Steambirds" }
$serverFolder     = Join-Path $root "Server"
$pluginFolder     = Join-Path $root "QuieterPlugin"
$exportFolder     = Join-Path $root "ExportPlugin"
$gameFilesFolder  = Join-Path $root "GameFiles"
$sharedFolder     = Join-Path $root "Shared"
$launcherFolder   = Join-Path $root "Launcher"
$releaseFolder    = Join-Path $root "Release"
$buildFolder      = Join-Path $releaseFolder "build"
$logFile          = Join-Path $buildFolder "release.log"

# Data folders of Server\ that go into the release. A new data folder must be added here on purpose (the script warns
# about folders without code that are not in this list), so nothing private or from the game leaks by accident.
# Players edit these files, so they go into server\defaults\ (Shared\Defaults\SettingsDefaults.cs): they follow the release on
# an update, removals included (ReleaseContent.cs, which reads the list written below). Only their README files stay next to the
# server.
$releaseFolders   = @("maps", "loot_tables", "ai", "procedural_dungeons")

# Host settings in the root of Server\: they go into server\defaults\ of the release, never next to the server. An update that
# unpacks over the folder (RecompLauncher does) would replace the values the host chose; the server, the launcher and SteambirdsGameFiles.exe copy each
# file to server\ when it is missing (Shared\Defaults\SettingsDefaults.cs). A new host setting must be added here on purpose.
$hostSettingFiles = @("combatsim.json", "crafting.json", "death-clips.json", "dungeons.json", "enemies.json", "items.json", "network.json", "progression.json", "quests.json", "redeem-codes.json", "social.json", "stores.json", "unit-origins.json", "world.json")

# Files in the root of Server\ that go into the release as they are, next to the server (not host settings).
$serverRootFiles = @("appsettings.json")

# Files in the root of Server\ that never go into the release: development settings, account files and what the server writes
# while it runs (the open world and the flocks). They are not defaults.
$excludedRootFiles = @("appsettings.Development.json", "account.json", "inventory.json", "acceptances.json", "flocks.json", "redeemed-codes.json",
    "world-map.json", "world-live.json", "world-enemy-defaults.json", "world-enemies.json", "world-request-result.json",
    "discord.json", "discord-status.json")

# Folders of Server\ that are known and never released: build output, game data, accounts, logs, backups.
$knownPrivateFolders = @("bin", "obj", "Properties", ".vs", "data", "catalog", "accounts", "client-uploads", "death-clips", "logs", "_backup", "maptest")

New-Item -ItemType Directory -Force -Path $buildFolder | Out-Null
$script:log = New-Object System.IO.StreamWriter($logFile, $false, (New-Object System.Text.UTF8Encoding($false)))
$script:log.AutoFlush = $true

# dotnet 8 writes its messages in UTF-8; without this, PowerShell reads them as code page 850 and the accents break.
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

function Say($text, $color) {
    if ($color) { Write-Host $text -ForegroundColor $color } else { Write-Host $text }
    $script:log.WriteLine([string]$text)
}

function Pause-IfInteractive($text) {
    if (-not $NoPause) { Read-Host $text | Out-Null }
}

function Fail($text) {
    Say ""
    Say "ERROR: $text" Red
    Say "The full log is in: $logFile" Yellow
    $script:log.Dispose()
    Pause-IfInteractive "Press Enter to close"
    exit 1
}

# Runs dotnet showing and recording the output. Returns the exit code.
function RunDotnet($title, [string[]]$arguments) {
    Say ""
    Say "=== $title ===" Cyan
    Say ("dotnet " + ($arguments -join " "))
    & dotnet @arguments 2>&1 | ForEach-Object { Say ("$_") }
    return $LASTEXITCODE
}

# Self-contained single-file publish of a project into a folder. Returns the exe path (stops the script on failure).
# $fast = the server and the launcher, which people open all the time: published ready-to-run (compiled ahead of time, so nothing is
# compiled while the program starts) and not compressed (a compressed single file is unpacked in memory at every start, and the
# runtime cannot use the ready-to-run code of what it unpacked). The launcher opens about three times faster and the server about
# a third faster, for about 100 MB more on the disk and about 10 MB more in the zip (which compresses them itself). The game files tool
# runs once, so it stays small. Ready-to-run needs the crossgen2 package, which dotnet downloads from NuGet the first time.
function PublishExe($title, $project, $exeName, $output, [bool]$fast = $false) {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
    $speed = if ($fast) { @("-p:PublishReadyToRun=true") } else { @("-p:EnableCompressionInSingleFile=true") }
    $exitCode = RunDotnet $title (@(
        "publish", $project,
        "-c", "Release", "-r", "win-x64", "--self-contained", "true",
        "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true") + $speed + @(
        "-p:DebugType=none", "-o", $output))
    if ($exitCode -ne 0) { Fail "the build of $exeName failed (look for the lines with 'error' above)." }
    $exe = Join-Path $output $exeName
    if (-not (Test-Path -LiteralPath $exe)) { Fail "the publish did not create $exe" }
    return $exe
}

# ---------------------------------------------------------------- duplicated .cs files (they break the build)

# "Name-1.cs", "Name (1).cs", "Name - Copia.cs", "Name - Copy.cs" next to "Name.cs", and the same file in two
# folders of one project. Only reported here: "Build launcher.ps1" offers to move them.
function FindDuplicatedCode([string[]]$projects) {
    $found = @()
    $files = @()
    foreach ($project in $projects) {
        if (-not (Test-Path -LiteralPath $project)) { continue }
        $files += @(Get-ChildItem -LiteralPath $project -Filter "*.cs" -File -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -notmatch '\\(bin|obj|\.vs|build|dist)\\' })
    }
    foreach ($file in $files) {
        $name = $file.BaseName
        $withoutSuffix = $name -replace '(-\d+| \(\d+\)| - C.pia( \(\d+\))?| - Copy( \(\d+\))?)$', ''
        if ($withoutSuffix -eq $name) { continue }
        if (Test-Path -LiteralPath (Join-Path $file.DirectoryName ($withoutSuffix + ".cs"))) { $found += $file.FullName }
    }
    # Same name and same content in two folders: the class is compiled twice.
    $groups = @($files | Group-Object Name | Where-Object { $_.Count -gt 1 })
    foreach ($group in $groups) {
        $hashes = @($group.Group | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } | Select-Object -Unique)
        if ($hashes.Count -gt 1) { continue }
        $found += ("{0} (same file in: {1})" -f $group.Name, (($group.Group | ForEach-Object { $_.DirectoryName }) -join ", "))
    }
    return $found
}

# ---------------------------------------------------------------- who made the enemy AI

# Every AI, behavior and formation file says how it was made (Shared\EnemyAi\AiCredits.cs): the ones that do not.
function FindAiWithoutOrigin([string]$serverFolder) {
    foreach ($part in "brains", "behaviors", "formations") {
        $folder = Join-Path $serverFolder "ai\$part"
        if (-not (Test-Path -LiteralPath $folder)) { continue }
        Get-ChildItem -LiteralPath $folder -Filter "*.json" -File -Recurse |
            Where-Object { (Get-Content -LiteralPath $_.FullName -Raw) -notmatch '"madeBy"\s*:\s*"(hand|assisted|original|batch)"' } |
            ForEach-Object { $_.FullName.Substring($serverFolder.Length + 1) }
    }
}

# ---------------------------------------------------------------- copying

$script:copiedFiles = 0

function CopyFileTo($source, $target) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath $source -Destination $target -Force
    $script:copiedFiles++
}

# ---------------------------------------------------------------- dist\server vs Server

# Lines repeated at the end of the build: AI (and other content) that the zip will not match, or that git has not committed.
$script:distAttention = @()

function SameBytes($a, $b) {
    $itemA = Get-Item -LiteralPath $a
    $itemB = Get-Item -LiteralPath $b
    if ($itemA.Length -ne $itemB.Length) { return $false }
    return (Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash
}

# Paths of the files inside a folder, relative to that folder. Empty when the folder does not exist.
function RelativeFiles($folder) {
    if (-not (Test-Path -LiteralPath $folder)) { return @() }
    $prefix = $folder.TrimEnd('\') + '\'
    return @(Get-ChildItem -LiteralPath $folder -File -Recurse -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "Thumbs.db" -and $_.Name -ne "desktop.ini" } |
        ForEach-Object { $_.FullName.Substring($prefix.Length) })
}

# One line: when each copy was written, how big it is, and which one is newer.
function DescribePair($distPath, $serverPath) {
    $distItem = Get-Item -LiteralPath $distPath
    $serverItem = Get-Item -LiteralPath $serverPath
    $distNewer = ""
    $serverNewer = ""
    if ($distItem.LastWriteTimeUtc -gt $serverItem.LastWriteTimeUtc) { $distNewer = " (newer)" }
    elseif ($serverItem.LastWriteTimeUtc -gt $distItem.LastWriteTimeUtc) { $serverNewer = " (newer)" }
    return ("dist {0}  {1} bytes{2}; Server {3}  {4} bytes{5}" -f `
        $distItem.LastWriteTime.ToString("dd/MM/yyyy HH:mm"), $distItem.Length, $distNewer, `
        $serverItem.LastWriteTime.ToString("dd/MM/yyyy HH:mm"), $serverItem.Length, $serverNewer)
}

# An AI path, either "ai\brains\..." or a git line that names Server/ai/.
function IsAiPath([string]$text) {
    return $text -match '(?i)(^|[\\/])ai[\\/]'
}

# Prints how the testing copy differs from the folder the zip is built from, and what git has not committed.
# The release still copies Server\; this only tells the host what would be left behind.
function ShowDistAgainstServer() {
    $distServer = Join-Path $launcherFolder "dist\server"
    Say ""
    Say "=== Launcher\dist\server vs Server ===" Cyan
    Say "The zip is built from Server\. A file that is only in Launcher\dist\server, or that git has not committed under Server\, does not reach anyone else."

    if (-not (Test-Path -LiteralPath $distServer)) {
        Say "  Launcher\dist\server does not exist, so an AI you tested cannot be compared." Yellow
        $script:distAttention = @("Launcher\dist\server does not exist")
        return
    }

    $onlyDist = @()
    $onlyServer = @()
    $different = @()
    foreach ($name in $releaseFolders) {
        $distDir = Join-Path $distServer $name
        $serverDir = Join-Path $serverFolder $name
        $distSet = @{}
        foreach ($rel in @(RelativeFiles $distDir)) { $distSet[$rel.ToLowerInvariant()] = $rel }
        $serverSet = @{}
        foreach ($rel in @(RelativeFiles $serverDir)) { $serverSet[$rel.ToLowerInvariant()] = $rel }
        foreach ($key in $distSet.Keys) {
            $shown = Join-Path $name $distSet[$key]
            if (-not $serverSet.ContainsKey($key)) { $onlyDist += $shown }
            else {
                $distFile = Join-Path $distDir $distSet[$key]
                $serverFile = Join-Path $serverDir $serverSet[$key]
                if (-not (SameBytes $distFile $serverFile)) { $different += $shown }
            }
        }
        foreach ($key in $serverSet.Keys) {
            if (-not $distSet.ContainsKey($key)) { $onlyServer += (Join-Path $name $serverSet[$key]) }
        }
    }

    $settingsDiffer = @()
    foreach ($name in @($hostSettingFiles + $serverRootFiles)) {
        $distFile = Join-Path $distServer $name
        $serverFile = Join-Path $serverFolder $name
        $inDist = Test-Path -LiteralPath $distFile
        $inServer = Test-Path -LiteralPath $serverFile
        if ($inDist -and $inServer) {
            if (-not (SameBytes $distFile $serverFile)) { $settingsDiffer += $name }
        }
        elseif ($inDist) { $onlyDist += $name }
        elseif ($inServer) { $onlyServer += $name }
    }

    $gitOk = $false
    $gitLines = @()
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        Say "  git was not found, so uncommitted files were not checked." Yellow
    }
    else {
        $gitPaths = @($releaseFolders | ForEach-Object { "Server/$_" })
        $gitPaths += @($hostSettingFiles | ForEach-Object { "Server/$_" })
        $gitPaths += @($serverRootFiles | ForEach-Object { "Server/$_" })
        $raw = @(& git -C $root status --porcelain -- @gitPaths 2>&1)
        if ($LASTEXITCODE -ne 0) {
            Say "  git status failed, so uncommitted files were not checked." Yellow
        }
        else {
            $gitOk = $true
            # Two status characters, then a space ("?? path", " M path"). Warnings do not match.
            $gitLines = @($raw | ForEach-Object { "$_".TrimEnd() } | Where-Object { $_ -match '^.. ' })
        }
    }

    $aiOnlyDist = @($onlyDist | Where-Object { IsAiPath $_ } | Sort-Object)
    $aiOnlyServer = @($onlyServer | Where-Object { IsAiPath $_ } | Sort-Object)
    $aiDifferent = @($different | Where-Object { IsAiPath $_ } | Sort-Object)
    $aiGit = @($gitLines | Where-Object { IsAiPath $_ })
    $otherOnlyDist = @($onlyDist | Where-Object { -not (IsAiPath $_) } | Sort-Object)
    $otherOnlyServer = @($onlyServer | Where-Object { -not (IsAiPath $_) } | Sort-Object)
    $otherDifferent = @($different | Where-Object { -not (IsAiPath $_) } | Sort-Object)
    $otherGit = @($gitLines | Where-Object { -not (IsAiPath $_) })

    $aiProblem = ($aiGit.Count -gt 0) -or ($aiOnlyDist.Count -gt 0) -or ($aiDifferent.Count -gt 0) -or ($aiOnlyServer.Count -gt 0) -or (-not $gitOk)
    $notCommitted = if ($gitOk) { $aiGit.Count } else { "not checked" }
    Say ""
    Say "AI:" 
    Say ("  {0} not committed, {1} only in dist, {2} different, {3} only in Server." -f $notCommitted, $aiOnlyDist.Count, $aiDifferent.Count, $aiOnlyServer.Count) $(if ($aiProblem) { "Yellow" } else { "Green" })
    if (-not $aiProblem) {
        Say "  dist\server\ai matches Server\ai, and every AI file there is committed." Green
    }
    else {
        if ($aiGit.Count -gt 0) {
            Say "  Not committed:" Yellow
            foreach ($line in $aiGit) {
                Say "    $line" Yellow
                $script:distAttention += "not committed: $line"
            }
        }
        if ($aiOnlyDist.Count -gt 0) {
            Say "  Only in Launcher\dist\server (not in the zip, not in the repository):" Yellow
            foreach ($rel in $aiOnlyDist) {
                Say "    $rel" Yellow
                $script:distAttention += "only in dist: $rel"
            }
        }
        if ($aiDifferent.Count -gt 0) {
            Say "  Different (the zip keeps the Server\ copy):" Yellow
            foreach ($rel in $aiDifferent) {
                Say "    $rel" Yellow
                Say ("      " + (DescribePair (Join-Path $distServer $rel) (Join-Path $serverFolder $rel)))
                $script:distAttention += "different: $rel"
            }
        }
        if ($aiOnlyServer.Count -gt 0) {
            Say "  Only in Server\ (in the zip, missing from the testing copy):" Yellow
            foreach ($rel in $aiOnlyServer) {
                Say "    $rel" Yellow
                $script:distAttention += "only in Server: $rel"
            }
        }
    }

    $otherProblem = ($otherOnlyDist.Count -gt 0) -or ($otherOnlyServer.Count -gt 0) -or ($otherDifferent.Count -gt 0) -or ($otherGit.Count -gt 0)
    Say ""
    Say "Maps, loot tables and procedural dungeons:"
    if (-not $otherProblem) {
        Say "  those folders match, and git has every file of them committed." Green
    }
    else {
        if ($otherGit.Count -gt 0) {
            Say "  Not committed:" Yellow
            foreach ($line in $otherGit) {
                Say "    $line" Yellow
                $script:distAttention += "not committed: $line"
            }
        }
        if ($otherOnlyDist.Count -gt 0) {
            Say "  Only in Launcher\dist\server (not in the zip):" Yellow
            foreach ($rel in $otherOnlyDist) {
                Say "    $rel" Yellow
                $script:distAttention += "only in dist: $rel"
            }
        }
        if ($otherDifferent.Count -gt 0) {
            Say "  Different (the zip keeps the Server\ copy):" Yellow
            foreach ($rel in $otherDifferent) {
                Say "    $rel" Yellow
                Say ("      " + (DescribePair (Join-Path $distServer $rel) (Join-Path $serverFolder $rel)))
                $script:distAttention += "different: $rel"
            }
        }
        if ($otherOnlyServer.Count -gt 0) {
            Say "  Only in Server\ (in the zip, missing from the testing copy):" Yellow
            foreach ($rel in $otherOnlyServer) {
                Say "    $rel" Yellow
                $script:distAttention += "only in Server: $rel"
            }
        }
    }

    if ($settingsDiffer.Count -gt 0) {
        Say ""
        Say ("Host settings that differ (dist is this PC; the zip uses Server\): " + ($settingsDiffer -join ", "))
    }
}

# ---------------------------------------------------------------- game files check

# Files that belong to the game or to the players and must never be in a public zip.
function FindForbiddenFiles($folder) {
    $forbiddenNames = @("configBinary", "ground_assets.txt", "thumbs.json", "item_catalog.json", "item_catalog.md",
        "account.json", "inventory.json", "acceptances.json", "launcher.json", "server-report.txt", "discord.json", "discord-status.json")
    $forbiddenExtensions = @(".assets", ".ress", ".resource", ".bundle", ".unity3d", ".ogg", ".wav", ".glb", ".fbx", ".png", ".jpg", ".pdb", ".log")
    $forbiddenFolders = @("accounts", "maptest", "data", "catalog", "client-uploads", "death-clips", "_backup", "logs", "editor-assets", "BepInEx")
    $found = @()
    foreach ($file in @(Get-ChildItem -LiteralPath $folder -File -Recurse -Force)) {
        $relative = $file.FullName.Substring($folder.Length).TrimStart('\')
        $parts = $relative.Split('\')
        $badFolder = @($parts | Select-Object -SkipLast 1 | Where-Object { $forbiddenFolders -contains $_ }).Count -gt 0
        $badName = ($forbiddenNames -contains $file.Name) -or ($file.Name -like "*_config.txt") -or ($file.Name -like "*.missing.json")
        $badExtension = $forbiddenExtensions -contains $file.Extension.ToLowerInvariant()
        $badDll = ($file.Extension -ieq ".dll") -and ($relative -ine "plugin\QuieterPlugin.dll") -and ($relative -ine "plugin\SteambirdsExport.dll")
        if ($badFolder -or $badName -or $badExtension -or $badDll) { $found += $relative }
    }
    return $found
}

# ================================================================ start

Say "=== BUILD STEAMBIRDS LAUNCHER RELEASE ===" Cyan
Say "Date: $(Get-Date -Format 'dd/MM/yyyy HH:mm:ss')"
Say "Project folder: $root"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail "the dotnet command was not found. Install the .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0)."
}
Say "dotnet: $((& dotnet --version 2>&1) -join ' ')"

$serverProject     = Join-Path $serverFolder "SteambirdsServer.csproj"
$launcherProject   = Join-Path $launcherFolder "SteambirdsLauncher.csproj"
$gameFilesProject  = Join-Path $gameFilesFolder "SteambirdsGameFiles.csproj"
$pluginProject     = Join-Path $pluginFolder "QuieterPlugin.csproj"
$exportProject     = Join-Path $exportFolder "SteambirdsExport.csproj"
foreach ($project in @($serverProject, $launcherProject, $gameFilesProject, $pluginProject, $exportProject)) {
    if (-not (Test-Path -LiteralPath $project)) { Fail "$project not found" }
}
# The server and the launcher both compile ..\Shared\EnemyAi\*.cs: without the folder the build fails.
if (-not (Test-Path -LiteralPath (Join-Path $sharedFolder "EnemyAi"))) { Fail "Shared\EnemyAi not found in $sharedFolder (the server and the launcher compile it)." }
# ...and ..\Shared\Procedural\*.cs (procedural dungeons).
if (-not (Test-Path -LiteralPath (Join-Path $sharedFolder "Procedural"))) { Fail "Shared\Procedural not found in $sharedFolder (the server and the launcher compile it)." }

# Version of the release (goes in the zip name): the launcher's own version unless one is given.
if (-not $Version) {
    $match = [regex]::Match((Get-Content -LiteralPath $launcherProject -Raw), '<Version>([^<]+)</Version>')
    $defaultVersion = if ($match.Success) { $match.Groups[1].Value.Trim() } else { Get-Date -Format "yyyy.MM.dd" }
    if ($NoPause) { $Version = $defaultVersion }
    else {
        $answer = Read-Host "Release version (Enter = $defaultVersion)"
        if ($answer -and $answer.Trim()) { $Version = $answer.Trim() } else { $Version = $defaultVersion }
    }
}
if ($Version -notmatch '^[0-9A-Za-z._-]+$') { Fail "invalid version '$Version' (use letters, digits, '.', '-' or '_')" }
$packageName = "SteambirdsLauncher-$Version-win-x64"
Say "Version: $Version"

$duplicates = @()
$duplicates += @(FindDuplicatedCode @($serverFolder, $sharedFolder))
$duplicates += @(FindDuplicatedCode @($launcherFolder, $sharedFolder))
$duplicates += @(FindDuplicatedCode @($gameFilesFolder))
$duplicates += @(FindDuplicatedCode @($pluginFolder))
$duplicates += @(FindDuplicatedCode @($exportFolder))
if ($duplicates.Count -gt 0) {
    Say ""
    Say "Duplicated .cs files (the build fails with CS0101/CS0111):" Yellow
    foreach ($item in $duplicates) { Say "  $item" }
    Fail "delete the extra copies (or run Build launcher.ps1, which offers to move them) and run this script again."
}

$noOrigin = @(FindAiWithoutOrigin $serverFolder)
if ($noOrigin.Count -gt 0) {
    Say ""
    Say "Enemy AI files that do not say how they were made (madeBy: hand, assisted, original or batch):" Yellow
    foreach ($item in $noOrigin) { Say "  $item" }
    Fail "say how each one was made (in the launcher: Settings > Units > AI files) and run this script again."
}

# Before the long builds, so a missing or uncommitted AI is visible in time to stop.
ShowDistAgainstServer

# ---------------------------------------------------------------- builds
$serverExe     = PublishExe "Server (SteambirdsServer)" $serverProject "SteambirdsServer.exe" (Join-Path $buildFolder "server") $true
$launcherExe   = PublishExe "Launcher (SteambirdsLauncher)" $launcherProject "SteambirdsLauncher.exe" (Join-Path $buildFolder "launcher") $true
$gameFilesExe  = PublishExe "Game files tool (SteambirdsGameFiles)" $gameFilesProject "SteambirdsGameFiles.exe" (Join-Path $buildFolder "gamefiles")

# Both plugins must be built now: the game files tool depends on the export plugin.
$pluginDll = Join-Path $pluginFolder "bin\Release\net46\QuieterPlugin.dll"
$exitCode = RunDotnet "Plugin (QuieterPlugin)" @("build", $pluginProject, "-c", "Release")
if ($exitCode -ne 0) { Fail "the plugin build failed (it needs the game's DLLs in the game folder; see QuieterPlugin.csproj)." }
if (-not (Test-Path -LiteralPath $pluginDll)) { Fail "the plugin build did not create $pluginDll" }
$exportDll = Join-Path $exportFolder "bin\Release\net46\SteambirdsExport.dll"
$exitCode = RunDotnet "Export plugin (SteambirdsExport)" @("build", $exportProject, "-c", "Release")
if ($exitCode -ne 0) { Fail "the export plugin build failed (it needs the game's DLLs in the game folder)." }
if (-not (Test-Path -LiteralPath $exportDll)) { Fail "the export plugin build did not create $exportDll" }

# ---------------------------------------------------------------- package folder
Say ""
Say "=== Package folder ===" Cyan
$stageRoot = Join-Path $buildFolder "stage"
$stage = Join-Path $stageRoot "SteambirdsLauncher"
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

CopyFileTo $launcherExe (Join-Path $stage "SteambirdsLauncher.exe")
CopyFileTo $gameFilesExe (Join-Path $stage "SteambirdsGameFiles.exe")
CopyFileTo $pluginDll (Join-Path $stage "plugin\QuieterPlugin.dll")
CopyFileTo $exportDll (Join-Path $stage "plugin\SteambirdsExport.dll")
CopyFileTo $serverExe (Join-Path $stage "server\SteambirdsServer.exe")
Say "  SteambirdsLauncher.exe, SteambirdsGameFiles.exe, the two plugins and server\SteambirdsServer.exe"

# Languages (the *.missing.json files are generated by the launcher and never leave the project).
$langSource = Join-Path $launcherFolder "lang"
$langCount = 0
foreach ($file in @(Get-ChildItem -LiteralPath $langSource -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike "*.missing.json" })) {
    CopyFileTo $file.FullName (Join-Path $stage ("lang\" + $file.Name))
    $langCount++
}
Say "  lang\: $langCount file(s)"

# Server data: the folders the server reads from its own folder. Players change these files (the launcher's editors write them),
# so a file in the zip next to the server would replace their work on every update: they go into server\defaults\, from where each
# one is created in server\ only when missing (SettingsDefaults). The README files are ours and stay next to the server.
$stageServer = Join-Path $stage "server"
$stageDefaults = Join-Path $stageServer "defaults"
foreach ($name in $releaseFolders) {
    $source = Join-Path $serverFolder $name
    if (-not (Test-Path -LiteralPath $source)) { Say "  WARNING: Server\$name does not exist" Yellow; continue }
    $files = @(Get-ChildItem -LiteralPath $source -File -Recurse -ErrorAction SilentlyContinue)
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($serverFolder.Length).TrimStart('\')
        $base = if ($file.Extension -ieq ".md") { $stageServer } else { $stageDefaults }
        CopyFileTo $file.FullName (Join-Path $base $relative)
    }
    Say ("  server\defaults\{0}\: {1} file(s)" -f $name, $files.Count)
}

# The list of the release's content (maps, AI files and formations, rooms, loot tables): an update unpacks over the old folder,
# so only this list says that a file was dropped (Shared\Defaults\ReleaseContent.cs deletes it on the installs that were given it).
$contentFiles = @(foreach ($name in $releaseFolders) {
    Get-ChildItem -LiteralPath (Join-Path $stageDefaults $name) -File -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "_dungeonhost.json" } |
        ForEach-Object { $_.FullName.Substring($stageDefaults.Length).TrimStart('\') }
})
if ($contentFiles.Count -eq 0) { Fail "no maps, AI, rooms or loot tables were staged in server\defaults: the release would have no content list." }
[System.IO.File]::WriteAllLines((Join-Path $stageDefaults "release-content.txt"), [string[]]($contentFiles | Sort-Object))
Say "  server\defaults\release-content.txt: $($contentFiles.Count) file(s)"

# A procedural dungeon needs its _dungeonassets.json (the creator's settings); its _dungeonhost.json is the host's and recomplauncher.json lists it in "saves".
$stageDungeons = Join-Path $stageDefaults "procedural_dungeons"
$hostFilesOfDungeons = @()
if (Test-Path -LiteralPath $stageDungeons) {
    foreach ($file in @(Get-ChildItem -LiteralPath $stageDungeons -Recurse -File -Filter "_dungeonhost.json")) {
        $hostFilesOfDungeons += ($file.FullName.Substring($stageDefaults.Length).TrimStart('\') -replace '\\', '/')
    }
    foreach ($dungeon in @(Get-ChildItem -LiteralPath $stageDungeons -Directory)) {
        if (-not (Test-Path -LiteralPath (Join-Path $dungeon.FullName "_dungeonassets.json"))) { Say "  WARNING: Server\procedural_dungeons\$($dungeon.Name) has no _dungeonassets.json" Yellow }
    }
}

# Data folders without code that are neither released nor known as private: maybe a new folder the server needs.
$unknownFolders = @(Get-ChildItem -LiteralPath $serverFolder -Directory | Where-Object {
    ($releaseFolders -notcontains $_.Name) -and ($knownPrivateFolders -notcontains $_.Name) -and (-not $_.Name.StartsWith("_")) -and
    -not (Get-ChildItem -LiteralPath $_.FullName -Filter "*.cs" -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1)
})
foreach ($folder in $unknownFolders) {
    Say "  WARNING: Server\$($folder.Name) has no code and is not in the release. If the server needs it, add it to `$releaseFolders in this script." Yellow
}

$rootJson = @(Get-ChildItem -LiteralPath $serverFolder -File -Filter "*.json" | Where-Object { $excludedRootFiles -notcontains $_.Name })
$defaultFiles = @($rootJson | Where-Object { $hostSettingFiles -contains $_.Name })
$serverRoot = @($rootJson | Where-Object { $serverRootFiles -contains $_.Name })
foreach ($file in $defaultFiles) { CopyFileTo $file.FullName (Join-Path $stageServer ("defaults\" + $file.Name)) }
foreach ($file in $serverRoot) { CopyFileTo $file.FullName (Join-Path $stageServer $file.Name) }
Say ("  server\defaults\: {0}" -f (($defaultFiles | ForEach-Object { $_.Name }) -join ", "))
Say ("  server\: {0}" -f (($serverRoot | ForEach-Object { $_.Name }) -join ", "))
foreach ($name in $hostSettingFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $serverFolder $name))) { Fail "Server\$name is a host setting of the release but does not exist." }
}
foreach ($file in @($rootJson | Where-Object { ($hostSettingFiles -notcontains $_.Name) -and ($serverRootFiles -notcontains $_.Name) })) {
    Say "  WARNING: Server\$($file.Name) is not in the release. If it is a host setting, add it to `$hostSettingFiles in this script." Yellow
}

foreach ($doc in @(@((Join-Path $launcherFolder "README.md"), "README.md"), @((Join-Path $gameFilesFolder "README.md"), "SteambirdsGameFiles-README.md"), @((Join-Path $root "LICENSE"), "LICENSE"))) {
    if (Test-Path -LiteralPath $doc[0]) { CopyFileTo $doc[0] (Join-Path $stage $doc[1]) }
}
Say "  README.md, SteambirdsGameFiles-README.md and LICENSE"

# RecompLauncher support: the manifest goes at the top of the package, next to the launcher exe, so players get it with the
# release (a file that is only in the repo does nothing for them). docs\recomplauncher.md says what it does.
$manifestSource = Join-Path $root "recomplauncher.json"
if (-not (Test-Path -LiteralPath $manifestSource)) { Fail "recomplauncher.json was not found in $root (RecompLauncher reads it from the top of the package)." }
try { $manifest = Get-Content -LiteralPath $manifestSource -Raw | ConvertFrom-Json }
catch { Fail "recomplauncher.json is not valid JSON: $($_.Exception.Message)" }
if ($manifest.format -ne 1) { Fail "recomplauncher.json: format must be 1." }
# The host file of every shipped procedural dungeon is a save (the player's choices survive an update).
foreach ($hostFile in $hostFilesOfDungeons) {
    $wanted = "{data}/server/" + $hostFile
    if (@($manifest.saves) -notcontains $wanted) { Say "  WARNING: recomplauncher.json has no save for $wanted (an update would put the shipped file back)" Yellow }
}
CopyFileTo $manifestSource (Join-Path $stage "recomplauncher.json")
# Every program the manifest starts must be in the package, or Play does nothing.
$present = @($manifest.start.program | Where-Object { Test-Path -LiteralPath (Join-Path $stage $_) })
if ($present.Count -eq 0) { Fail "recomplauncher.json: start.program ($($manifest.start.program -join ', ')) is not in the package." }
Say "  recomplauncher.json (start: $($manifest.start.program -join ', '))"

# ---------------------------------------------------------------- no game files, no accounts
$forbidden = @(FindForbiddenFiles $stage)
if ($forbidden.Count -gt 0) {
    Say ""
    Say "Files that must not be published (game data, accounts, settings or logs):" Red
    foreach ($item in $forbidden) { Say "  $item" }
    Fail "the package has files of the game or of players. Remove them from the source folders and run again."
}
Say "  checked: no game files, accounts or logs in the package"

# ---------------------------------------------------------------- zip
Say ""
Say "=== Zip ===" Cyan
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = Join-Path $releaseFolder "$packageName.zip"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
try {
    # includeBaseDirectory: the zip opens into a "SteambirdsLauncher" folder.
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $true)
}
catch {
    Fail "could not create the zip: $($_.Exception.Message)"
}

$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$hashFile = "$zipPath.sha256.txt"
Set-Content -LiteralPath $hashFile -Value "$hash  $packageName.zip" -Encoding Ascii
$sizeMb = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)

if ($script:distAttention.Count -gt 0) {
    Say ""
    Say "Reminder — Launcher\dist\server is not what this zip ships, or a file under Server\ is not committed:" Yellow
    foreach ($line in $script:distAttention) { Say "  $line" Yellow }
}

Say ""
Say "Release ready: $zipPath ($sizeMb MB, $script:copiedFiles files)" Green
Say "  SHA-256: $hash (also in $(Split-Path -Leaf $hashFile))"
Say "  Publish it in GitHub: Releases > Draft a new release > attach the zip."
Say "  On a PC without the project: unzip and open SteambirdsLauncher.exe; its setup window downloads the game and prepares its files."
Say "  RecompLauncher: the zip carries recomplauncher.json at the top (docs\recomplauncher.md). Play opens the launcher, which sets the game up."
Say "  The zip is in .gitignore (*.zip and /Release/): it never goes in a commit."
$script:log.Dispose()

if (-not $NoPause) {
    $openNow = Read-Host "Open the Release folder? (Y/N)"
    if ($openNow -match '^[yYsS]') { Start-Process -FilePath "explorer.exe" -ArgumentList "`"$releaseFolder`"" }
}
