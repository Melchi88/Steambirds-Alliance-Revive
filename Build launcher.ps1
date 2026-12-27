# Build launcher.ps1
# Builds the full launcher into C:\Steambirds\Launcher\dist, ready to run without dotnet and without typing commands:
#   dist\SteambirdsLauncher.exe        launcher (Client, Server and Settings tabs)
#   dist\lang\                         launcher languages (copied from Launcher\lang; English is built into the .exe)
#   dist\server\SteambirdsServer.exe   server (started by the launcher's Server tab), with maps, data and configs
#   dist\plugin\QuieterPlugin.dll      Steambirds Quieter plugin, which the launcher copies into the game's BepInEx folder
#   dist\plugin\SteambirdsExport.dll   the export mode of SteambirdsGameFiles.exe, in the game only while it runs
#   dist\editor-assets\                game pictures for the Map editor tab (copied from Launcher\editor-assets)
#   dist\SteambirdsGameFiles.exe       takes configBinary, the plugin's data files and the map editor pictures from the
#                                      player's own copy of the game (GameFiles\README.md); writes server\data and editor-assets
#   dist\recomplauncher.json           manifest of RecompLauncher (docs\recomplauncher.md)
# The .exe files are self-contained: whoever receives the dist folder does not need to install .NET.
#
# Run it again whenever the server, plugin or launcher code changes. Data copied into dist\server:
#   - maps, procedural_dungeons (rooms), ai (enemy AI files), loot_tables and the configs (progression.json, items.json,
#     network.json...): created ONLY when dist does not have the file. When a file is already in dist and its content differs
#     from Server\, the build opens a window with the differences: for each file, keep the dist version or take the project's
#     (the dist copy goes to dist\server\_backup\<date> first). Closing the window keeps every dist version. Any other folder
#     of Server\ without code is picked up automatically with the same rule.
#   - data and catalog (generated from the game, not edited by hand) and the README files: also replaced when the Server
#     file is newer, after the dist version goes to dist\server\_backup\<date>. appsettings.json is always copied.
#   - accounts: the server keeps one per player in server\accounts\<key> (account.json, inventory.json, acceptances.json).
#     The accounts folder is never copied (dist keeps its own).
#   - game data: configBinary (from the installed game, Steambirds_Data\StreamingAssets) and portraits_config.txt
#     (from the game's BepInEx folder) go to dist\server\data, so a host PC WITHOUT the game still has items, loot,
#     XP tables, skills and unlocks. dist is in .gitignore: these game files never go to GitHub.
#
# Before compiling, it looks for duplicated .cs files ("Name-1.cs" copies, and the same file in two folders, such as
# LootDrops.cs in the root and in Items\), which make the build fail with CS0101/CS0111. Shared\EnemyAi (the enemy AI
# core compiled into BOTH the server and the launcher) is checked together with each of them.
# Everything shown on screen is also written to Launcher\build\build.log.

# -ForPush: how "Push to GitHub.ps1" runs it. The questions about the files are still asked; the pauses and the "open the
# launcher" question are left out, and the exit code says whether the build worked (0) or not (1).
param([switch]$ForPush)

$root = $PSScriptRoot
if (-not $root) { $root = "C:\Steambirds" }
$serverFolder      = Join-Path $root "Server"
$pluginFolder      = Join-Path $root "QuieterPlugin"
$exportFolder      = Join-Path $root "ExportPlugin"
$gameFilesFolder   = Join-Path $root "GameFiles"
$sharedFolder      = Join-Path $root "Shared"
$launcherFolder    = Join-Path $root "Launcher"
$buildFolder       = Join-Path $launcherFolder "build"
$distFolder        = Join-Path $launcherFolder "dist"
$duplicatesFolder  = Join-Path $root "_duplicates"
$buildLog          = Join-Path $buildFolder "build.log"

New-Item -ItemType Directory -Force -Path $buildFolder | Out-Null
$script:log = New-Object System.IO.StreamWriter($buildLog, $false, (New-Object System.Text.UTF8Encoding($false)))
$script:log.AutoFlush = $true

# dotnet 8 writes its messages in UTF-8; without this, PowerShell reads them as code page 850 and the accents break.
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

function Say($text, $color) {
    if ($color) { Write-Host $text -ForegroundColor $color } else { Write-Host $text }
    $script:log.WriteLine([string]$text)
}

function Fail($text) {
    Say ""
    Say "ERROR: $text" Red
    Say "The full build log is in: $buildLog" Yellow
    $script:log.Dispose()
    if (-not $ForPush) { Read-Host "Press Enter to close" }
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

# ---------------------------------------------------------------- duplicated .cs files

# Copies "Name-1.cs", "Name (1).cs", "Name - Copia.cs", "Name - Copy.cs" next to "Name.cs" (the same rule as Clean project.ps1).
function FindCopies($folder) {
    $found = @()
    $files = @(Get-ChildItem -LiteralPath $folder -Filter "*.cs" -File -ErrorAction SilentlyContinue)
    foreach ($file in $files) {
        $name = $file.BaseName
        $withoutSuffix = $name -replace '(-\d+| \(\d+\)| - C.pia( \(\d+\))?| - Copy( \(\d+\))?)$', ''
        if ($withoutSuffix -eq $name) { continue }
        $original = Join-Path $folder ($withoutSuffix + ".cs")
        if (Test-Path -LiteralPath $original) {
            $found += New-Object PSObject -Property @{ Copy = $file.FullName; Original = $original }
        }
    }
    return $found
}

function CodeFolders($project) {
    $folders = @((Get-Item -LiteralPath $project))
    $folders += @(Get-ChildItem -LiteralPath $project -Directory -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(bin|obj|\.vs)(\\|$)' })
    return $folders
}

function ResolveCopies($project) {
    if (-not (Test-Path -LiteralPath $project)) { return }
    foreach ($folder in (CodeFolders $project)) {
        $duplicates = @(FindCopies $folder.FullName)
        if ($duplicates.Count -eq 0) { continue }

        Say ""
        Say "WARNING: duplicated .cs files in $($folder.FullName)" Yellow
        foreach ($pair in $duplicates) {
            $original = Get-Item -LiteralPath $pair.Original
            $copy = Get-Item -LiteralPath $pair.Copy
            $newer = $original.Name
            if ($copy.LastWriteTime -gt $original.LastWriteTime) { $newer = $copy.Name }
            Say ("  {0}  ({1:dd/MM/yyyy HH:mm:ss}, {2} bytes)" -f $original.Name, $original.LastWriteTime, $original.Length)
            Say ("  {0}  ({1:dd/MM/yyyy HH:mm:ss}, {2} bytes)  -> newer: {3}" -f $copy.Name, $copy.LastWriteTime, $copy.Length, $newer)
        }
        $answer = Read-Host "Keep only the newest of each pair? The other one goes to $duplicatesFolder (Y/N)"
        if ($answer -notmatch '^[yYsS]') {
            Say "Nothing was moved. If the build fails, delete the extra copy."
            continue
        }
        New-Item -ItemType Directory -Force -Path $duplicatesFolder | Out-Null
        foreach ($pair in $duplicates) {
            if (-not (Test-Path -LiteralPath $pair.Copy)) { continue }
            $original = Get-Item -LiteralPath $pair.Original
            $copy = Get-Item -LiteralPath $pair.Copy
            $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
            if ($copy.LastWriteTime -gt $original.LastWriteTime) {
                Move-Item -LiteralPath $original.FullName -Destination (Join-Path $duplicatesFolder ($stamp + "-" + $original.Name)) -Force
                Move-Item -LiteralPath $copy.FullName -Destination $pair.Original -Force
                Say "  $($original.Name): kept the version that was in $($copy.Name)"
            }
            else {
                Move-Item -LiteralPath $copy.FullName -Destination (Join-Path $duplicatesFolder ($stamp + "-" + $copy.Name)) -Force
                Say "  $($copy.Name): moved to $duplicatesFolder"
            }
        }
    }
}

# The same file (identical content) in two folders of the project: the compiler reads both and the class is duplicated.
# The copy deepest in the folders stays (e.g. Items\LootDrops.cs); the others go to _duplicates.
# Files with the same name and different content only give a warning (they may be different classes).
# Takes several project folders and checks them together: the server and the launcher both compile Shared\EnemyAi.
function ResolveSameFileInTwoFolders([string[]]$projects) {
    $files = @()
    foreach ($project in $projects) {
        if (-not (Test-Path -LiteralPath $project)) { continue }
        $files += @(Get-ChildItem -LiteralPath $project -Filter "*.cs" -File -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -notmatch '\\(bin|obj|\.vs)\\' })
    }
    $groups = @($files | Group-Object Name | Where-Object { $_.Count -gt 1 })
    foreach ($group in $groups) {
        $hashes = @($group.Group | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } | Select-Object -Unique)
        Say ""
        if ($hashes.Count -gt 1) {
            Say "WARNING: $($group.Name) exists in more than one folder, with different content:" Yellow
            foreach ($file in $group.Group) {
                Say ("  {0}  ({1:dd/MM/yyyy HH:mm:ss}, {2} bytes)" -f $file.FullName, $file.LastWriteTime, $file.Length)
            }
            Say "  If they are the same class, the build fails with CS0101: delete the one in the wrong place."
            continue
        }

        $sorted = @($group.Group | Sort-Object @{ Expression = { $_.FullName.Split('\').Count }; Descending = $true }, @{ Expression = { $_.LastWriteTime }; Descending = $true })
        $keep = $sorted[0]
        $extra = @($sorted | Select-Object -Skip 1)
        Say "WARNING: $($group.Name) is in more than one folder, with the same content (the class is duplicated):" Yellow
        Say "  keep:   $($keep.FullName)"
        foreach ($file in $extra) { Say "  extra:  $($file.FullName)" }
        $answer = Read-Host "Move the extra copies to $duplicatesFolder ? (Y/N)"
        if ($answer -notmatch '^[yYsS]') {
            Say "Nothing was moved. The build will fail while both copies exist."
            continue
        }
        New-Item -ItemType Directory -Force -Path $duplicatesFolder | Out-Null
        foreach ($file in $extra) {
            $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
            Move-Item -LiteralPath $file.FullName -Destination (Join-Path $duplicatesFolder ($stamp + "-" + $file.Name)) -Force
            Say "  moved: $($file.FullName)"
        }
    }
}

# ---------------------------------------------------------------- programs open

# The launcher and the dist server must be closed so the .exe files can be replaced.
function CloseDistPrograms() {
    $openProcesses = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $path = $null
        try { $path = $_.Path } catch { }
        $path -and $path.StartsWith($distFolder, [StringComparison]::OrdinalIgnoreCase)
    })
    if ($openProcesses.Count -eq 0) { return }

    Say ""
    Say "Programs in the dist folder are open (they must be closed so the files can be updated):" Yellow
    foreach ($p in $openProcesses) { Say ("  {0} (process {1})" -f $p.ProcessName, $p.Id) }
    $answer = Read-Host "Close them now? (Y/N)"
    if ($answer -notmatch '^[yYsS]') { Fail "close the launcher (and its server) and run the build again." }
    foreach ($p in $openProcesses) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 2
}

# ---------------------------------------------------------------- copying the server data

$script:newFiles = 0
$script:updated = 0
$script:unchanged = 0
$script:kept = @()
# Folders of Server\ that are generated from the game: nobody edits them by hand, so a newer project copy replaces dist's.
$generatedFolders = @("data", "catalog")
$copyStamp = Get-Date -Format "yyyyMMdd-HHmmss"
$distServerFolder = Join-Path $distFolder "server"
$backupFolder = Join-Path $distServerFolder ("_backup\" + $copyStamp)

function SameContent($a, $b) {
    $itemA = Get-Item -LiteralPath $a
    $itemB = Get-Item -LiteralPath $b
    if ($itemA.Length -ne $itemB.Length) { return $false }
    return (Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash
}

# Copies when the target does not exist or is older (keeping the target's version in _backup first).
function CopyIfNewer($source, $target, $relative) {
    if (Test-Path -LiteralPath $target) {
        $o = Get-Item -LiteralPath $source
        $d = Get-Item -LiteralPath $target
        if ($o.LastWriteTimeUtc -le $d.LastWriteTimeUtc -or (SameContent $source $target)) {
            $script:unchanged++
            return
        }
        $backup = Join-Path $backupFolder $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $backup) | Out-Null
        Copy-Item -LiteralPath $target -Destination $backup -Force
        Copy-Item -LiteralPath $source -Destination $target -Force
        $script:updated++
        Say "  updated: $relative (the previous version is in server\_backup\$copyStamp)"
        return
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath $source -Destination $target -Force
    $script:newFiles++
}

# For the files a player makes or changes (rooms, maps, AI, loot tables, settings): creates the file when dist does not have
# it. A file that is already there and differs is listed; the window after the copy asks which version to keep.
function CopyIfMissing($source, $target, $relative) {
    if (Test-Path -LiteralPath $target) {
        if (SameContent $source $target) { $script:unchanged++ }
        else {
            $script:kept = @($script:kept) + @([pscustomobject]@{
                Relative = $relative
                Source = $source
                Target = $target
            })
        }
        return
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath $source -Destination $target -Force
    $script:newFiles++
}

function TestBinaryFile($path) {
    $stream = [System.IO.File]::Open($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $buffer = New-Object byte[] 8000
        $read = $stream.Read($buffer, 0, $buffer.Length)
        for ($i = 0; $i -lt $read; $i++) {
            if ($buffer[$i] -eq 0) { return $true }
        }
        return $false
    }
    finally { $stream.Dispose() }
}

function Format-FileStamp($path) {
    $item = Get-Item -LiteralPath $path
    $size = if ($item.Length -ge 1MB) { "{0:N1} MB" -f ($item.Length / 1MB) }
        elseif ($item.Length -ge 1KB) { "{0:N0} KB" -f ($item.Length / 1KB) }
        else { "{0} bytes" -f $item.Length }
    return "{0}  ·  {1}" -f $item.LastWriteTime.ToString("dd/MM/yyyy HH:mm"), $size
}

function NewerSide($source, $target) {
    $a = (Get-Item -LiteralPath $source).LastWriteTimeUtc
    $b = (Get-Item -LiteralPath $target).LastWriteTimeUtc
    if ($a -gt $b) { return "Project" }
    if ($b -gt $a) { return "Testing copy" }
    return "Same time"
}

function KeepLabel($value) {
    if ($value -eq "project") { return "Use project" }
    return "Keep testing copy"
}

# Diff lines for the window: Kind is meta, del (only in the project), add (only in the testing copy) or ctx.
function Get-DiffLines($source, $target) {
    $result = New-Object System.Collections.Generic.List[object]
    if ((TestBinaryFile $source) -or (TestBinaryFile $target)) {
        $result.Add([pscustomobject]@{ Kind = "meta"; Text = "These files are not text, so there is no line comparison." })
        $result.Add([pscustomobject]@{ Kind = "meta"; Text = "Project:      " + (Format-FileStamp $source) })
        $result.Add([pscustomobject]@{ Kind = "meta"; Text = "Testing copy: " + (Format-FileStamp $target) })
        return $result
    }
    $raw = @()
    if (Get-Command git -ErrorAction SilentlyContinue) {
        $raw = @(& git -c core.safecrlf=false diff --no-index --unified=3 -- $source $target 2>&1 | ForEach-Object { "$_" })
    }
    if ($raw.Count -eq 0) {
        $left = @(Get-Content -LiteralPath $source -ErrorAction SilentlyContinue)
        $right = @(Get-Content -LiteralPath $target -ErrorAction SilentlyContinue)
        $max = [Math]::Max($left.Count, $right.Count)
        $shown = 0
        for ($i = 0; $i -lt $max; $i++) {
            $a = if ($i -lt $left.Count) { $left[$i] } else { $null }
            $b = if ($i -lt $right.Count) { $right[$i] } else { $null }
            if ($a -ceq $b) { continue }
            if ($null -ne $a) { $result.Add([pscustomobject]@{ Kind = "del"; Text = "- " + $a }) }
            if ($null -ne $b) { $result.Add([pscustomobject]@{ Kind = "add"; Text = "+ " + $b }) }
            $shown++
            if ($shown -ge 2000) {
                $result.Add([pscustomobject]@{ Kind = "meta"; Text = "Diff cut at 2000 changed lines." })
                break
            }
        }
        if ($result.Count -eq 0) {
            $result.Add([pscustomobject]@{ Kind = "meta"; Text = "The files differ, but no line difference was found (line endings or encoding)." })
        }
        return $result
    }
    $shown = 0
    foreach ($line in $raw) {
        if ($line -match '^(diff --git |index |--- |\+\+\+ )') { continue }
        $kind = "ctx"
        if ($line.StartsWith("@@")) { $kind = "meta" }
        elseif ($line.StartsWith("-")) { $kind = "del" }
        elseif ($line.StartsWith("+")) { $kind = "add" }
        $result.Add([pscustomobject]@{ Kind = $kind; Text = $line })
        $shown++
        if ($shown -ge 4000) {
            $result.Add([pscustomobject]@{ Kind = "meta"; Text = "Diff cut at 4000 lines." })
            break
        }
    }
    if ($result.Count -eq 0) {
        $result.Add([pscustomobject]@{ Kind = "meta"; Text = "The files differ, but no line difference was found (line endings or encoding)." })
    }
    return $result
}

function Show-DiffLines($box, $source, $target) {
    $box.Clear()
    foreach ($line in (Get-DiffLines $source $target)) {
        $box.SelectionStart = $box.TextLength
        $box.SelectionLength = 0
        switch ($line.Kind) {
            "del" {
                $box.SelectionColor = [System.Drawing.Color]::FromArgb(140, 32, 32)
                $box.SelectionBackColor = [System.Drawing.Color]::FromArgb(255, 236, 236)
            }
            "add" {
                $box.SelectionColor = [System.Drawing.Color]::FromArgb(22, 96, 52)
                $box.SelectionBackColor = [System.Drawing.Color]::FromArgb(230, 245, 232)
            }
            "meta" {
                $box.SelectionColor = [System.Drawing.Color]::FromArgb(90, 84, 72)
                $box.SelectionBackColor = [System.Drawing.Color]::FromArgb(245, 242, 234)
            }
            default {
                $box.SelectionColor = [System.Drawing.Color]::FromArgb(40, 38, 34)
                $box.SelectionBackColor = [System.Drawing.Color]::White
            }
        }
        $box.AppendText($line.Text + "`n")
    }
    $box.SelectionStart = 0
    $box.ScrollToCaret()
}

function Add-CardBorder($panel) {
    $panel.Add_Paint({
        param($sender, $e)
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(210, 204, 190))
        $e.Graphics.DrawRectangle($pen, 0, 0, $sender.ClientSize.Width - 1, $sender.ClientSize.Height - 1)
        $pen.Dispose()
    })
}

function New-FlatButton($text) {
    $button = New-Object System.Windows.Forms.Button
    $button.Text = $text
    $button.AutoSize = $true
    $button.FlatStyle = "Flat"
    $button.FlatAppearance.BorderColor = [System.Drawing.Color]::FromArgb(196, 188, 172)
    $button.BackColor = [System.Drawing.Color]::FromArgb(255, 252, 246)
    $button.ForeColor = [System.Drawing.Color]::FromArgb(40, 38, 34)
    $button.Padding = New-Object System.Windows.Forms.Padding(8, 2, 8, 2)
    $button.Margin = New-Object System.Windows.Forms.Padding(0, 0, 8, 0)
    return $button
}

function Update-DiffSummary {
    $keep = 0
    $take = 0
    foreach ($key in @($script:diffChoice.Keys)) {
        if ($script:diffChoice[$key] -eq "project") { $take++ } else { $keep++ }
    }
    $script:diffSummary.Text = "{0} keep the testing copy    ·    {1} use the project" -f $keep, $take
}

function Fill-DiffList {
    $filter = ""
    if ($script:diffFilter) { $filter = $script:diffFilter.Text.Trim() }
    $keepRelative = $null
    if ($script:diffList.SelectedItems.Count -gt 0) { $keepRelative = [string]$script:diffList.SelectedItems[0].Tag }
    $script:diffList.BeginUpdate()
    $script:diffList.Items.Clear()
    $restore = $null
    foreach ($relative in @($script:diffOrder)) {
        $file = $script:diffFiles[$relative]
        $name = [System.IO.Path]::GetFileName($relative)
        $folder = [System.IO.Path]::GetDirectoryName($relative)
        if (-not $folder) { $folder = "" }
        if ($filter.Length -gt 0 -and $relative.IndexOf($filter, [StringComparison]::OrdinalIgnoreCase) -lt 0) { continue }
        $item = New-Object System.Windows.Forms.ListViewItem($name)
        [void]$item.SubItems.Add($folder)
        [void]$item.SubItems.Add((NewerSide $file.Source $file.Target))
        [void]$item.SubItems.Add((KeepLabel $script:diffChoice[$relative]))
        $item.Tag = $relative
        if ($script:diffChoice[$relative] -eq "project") {
            $item.ForeColor = [System.Drawing.Color]::FromArgb(140, 84, 16)
        }
        else {
            $item.ForeColor = [System.Drawing.Color]::FromArgb(28, 84, 58)
        }
        [void]$script:diffList.Items.Add($item)
        if ($keepRelative -and $relative -eq $keepRelative) { $restore = $item }
    }
    $script:diffList.EndUpdate()
    if ($restore) { $restore.Selected = $true }
    elseif ($script:diffList.Items.Count -gt 0 -and $script:diffList.SelectedItems.Count -eq 0) {
        $script:diffList.Items[0].Selected = $true
    }
    Update-DiffSummary
}

function Show-SelectedDiff {
    if ($script:diffList.SelectedItems.Count -eq 0) {
        $script:diffTitle.Text = "Pick a file"
        $script:diffMetaDist.Text = ""
        $script:diffMetaProject.Text = ""
        $script:diffBox.Clear()
        return
    }
    $relative = [string]$script:diffList.SelectedItems[0].Tag
    $file = $script:diffFiles[$relative]
    $script:diffTitle.Text = $relative
    $script:diffMetaDist.Text = Format-FileStamp $file.Target
    $script:diffMetaProject.Text = Format-FileStamp $file.Source
    $pick = $script:diffChoice[$relative]
    # The two choices sit in different cards, so they are not one radio group: set both here.
    $wasFilling = $script:diffFilling
    $script:diffFilling = $true
    $script:diffKeepDist.Checked = ($pick -ne "project")
    $script:diffUseProject.Checked = ($pick -eq "project")
    $script:diffFilling = $wasFilling
    Show-DiffLines $script:diffBox $file.Source $file.Target
}

# Window: every file that exists in Server\ and in dist\server with different content. Returns a map relative -> "project" or "dist".
# Closing the window keeps the testing copy. A missing window (no desktop) also keeps the testing copy.
function ChooseKeptVersions($files) {
    $choice = @{}
    foreach ($file in $files) { $choice[$file.Relative] = "dist" }
    try {
        Add-Type -AssemblyName System.Windows.Forms
        Add-Type -AssemblyName System.Drawing
    }
    catch {
        Say "  WARNING: the difference window could not open. Every testing copy was kept." Yellow
        return $choice
    }

    [System.Windows.Forms.Application]::EnableVisualStyles()
    $cream = [System.Drawing.Color]::FromArgb(245, 242, 234)
    $ink = [System.Drawing.Color]::FromArgb(40, 38, 34)
    $muted = [System.Drawing.Color]::FromArgb(110, 104, 94)

    $form = New-Object System.Windows.Forms.Form
    $form.Text = "Which server files should the test copy keep?"
    $form.StartPosition = "CenterScreen"
    $form.Width = 1180
    $form.Height = 760
    $form.MinimumSize = New-Object System.Drawing.Size(900, 560)
    $form.MinimizeBox = $false
    $form.BackColor = $cream
    $form.Font = New-Object System.Drawing.Font("Segoe UI", 9)

    $header = New-Object System.Windows.Forms.Panel
    $header.Dock = "Top"
    $header.Height = 78
    $header.BackColor = [System.Drawing.Color]::FromArgb(30, 31, 37)
    $header.Padding = New-Object System.Windows.Forms.Padding(18, 12, 18, 8)

    $title = New-Object System.Windows.Forms.Label
    $title.AutoSize = $true
    $title.ForeColor = [System.Drawing.Color]::White
    $title.Font = New-Object System.Drawing.Font("Segoe UI", 14, [System.Drawing.FontStyle]::Bold)
    $title.Text = "Which server files should the test copy keep?"
    $title.Location = New-Object System.Drawing.Point(18, 12)

    $subtitle = New-Object System.Windows.Forms.Label
    $subtitle.AutoSize = $false
    $subtitle.ForeColor = [System.Drawing.Color]::FromArgb(210, 206, 196)
    $subtitle.Location = New-Object System.Drawing.Point(20, 42)
    $subtitle.Size = New-Object System.Drawing.Size(1100, 28)
    $subtitle.Anchor = "Top, Left, Right"
    $subtitle.Text = "These files differ between Server\ and Launcher\dist\server. The testing copy is what the launcher runs. Closing this window keeps every testing copy."

    $header.Controls.Add($title)
    $header.Controls.Add($subtitle)

    $footer = New-Object System.Windows.Forms.Panel
    $footer.Dock = "Bottom"
    $footer.Height = 56
    $footer.BackColor = [System.Drawing.Color]::FromArgb(236, 231, 220)
    $footer.Padding = New-Object System.Windows.Forms.Padding(16, 10, 16, 10)

    $summary = New-Object System.Windows.Forms.Label
    $summary.AutoSize = $true
    $summary.ForeColor = $ink
    $summary.Location = New-Object System.Drawing.Point(16, 18)
    $summary.Text = ""

    $continue = New-FlatButton "Continue build"
    $continue.Anchor = "Top, Right"
    $continue.BackColor = [System.Drawing.Color]::FromArgb(232, 184, 74)
    $continue.FlatAppearance.BorderColor = [System.Drawing.Color]::FromArgb(196, 148, 42)
    $continue.Font = New-Object System.Drawing.Font("Segoe UI", 9, [System.Drawing.FontStyle]::Bold)
    $continue.DialogResult = [System.Windows.Forms.DialogResult]::OK
    $continue.Location = New-Object System.Drawing.Point(1020, 12)
    $continue.AutoSize = $false
    $continue.Width = 140
    $continue.Height = 32

    $footer.Controls.Add($summary)
    $footer.Controls.Add($continue)
    $footer.Add_Resize({
        $continue.Left = $footer.ClientSize.Width - $continue.Width - 16
    })

    $split = New-Object System.Windows.Forms.SplitContainer
    $split.Dock = "Fill"
    $split.BackColor = $cream
    # A new SplitContainer is 150 x 100 px: the real minimums are set once the window has its size.
    $split.Panel1MinSize = 25
    $split.Panel2MinSize = 25
    $split.Panel1.Padding = New-Object System.Windows.Forms.Padding(12, 10, 6, 10)
    $split.Panel2.Padding = New-Object System.Windows.Forms.Padding(6, 10, 12, 10)

    $leftTop = New-Object System.Windows.Forms.Panel
    $leftTop.Dock = "Top"
    $leftTop.Height = 96
    $leftTop.BackColor = $cream

    $filterLabel = New-Object System.Windows.Forms.Label
    $filterLabel.Location = New-Object System.Drawing.Point(0, 0)
    $filterLabel.Size = New-Object System.Drawing.Size(400, 18)
    $filterLabel.ForeColor = $muted
    $filterLabel.Text = "Filter the files"

    $filter = New-Object System.Windows.Forms.TextBox
    $filter.Location = New-Object System.Drawing.Point(0, 20)
    $filter.Size = New-Object System.Drawing.Size(400, 26)
    $filter.Anchor = "Top, Left, Right"

    $keepAll = New-FlatButton "Keep every testing copy"
    $keepAll.Location = New-Object System.Drawing.Point(0, 54)
    $useAll = New-FlatButton "Use the project for every file"
    $useAll.Location = New-Object System.Drawing.Point(168, 54)

    $leftTop.Controls.Add($filterLabel)
    $leftTop.Controls.Add($filter)
    $leftTop.Controls.Add($keepAll)
    $leftTop.Controls.Add($useAll)
    $script:diffFilterBox = $filter
    $script:diffLeftTop = $leftTop
    $leftTop.Add_Resize({
        $script:diffFilterBox.Width = [Math]::Max(120, $script:diffLeftTop.ClientSize.Width)
    })

    $list = New-Object System.Windows.Forms.ListView
    $list.Dock = "Fill"
    $list.View = "Details"
    $list.FullRowSelect = $true
    $list.HideSelection = $false
    $list.MultiSelect = $false
    $list.BorderStyle = "FixedSingle"
    $list.BackColor = [System.Drawing.Color]::White
    [void]$list.Columns.Add("File", 150)
    [void]$list.Columns.Add("Folder", 120)
    [void]$list.Columns.Add("Newer", 90)
    [void]$list.Columns.Add("Choice", 110)

    $split.Panel1.Controls.Add($list)
    $split.Panel1.Controls.Add($leftTop)

    $right = New-Object System.Windows.Forms.Panel
    $right.Dock = "Fill"
    $right.BackColor = $cream

    $fileTitle = New-Object System.Windows.Forms.Label
    $fileTitle.Dock = "Top"
    $fileTitle.Height = 24
    $fileTitle.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
    $fileTitle.ForeColor = $ink
    $fileTitle.Text = ""

    $cards = New-Object System.Windows.Forms.TableLayoutPanel
    $cards.Dock = "Top"
    $cards.Height = 112
    $cards.ColumnCount = 2
    $cards.RowCount = 1
    [void]$cards.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 50)))
    [void]$cards.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 50)))
    $cards.Padding = New-Object System.Windows.Forms.Padding(0, 4, 0, 6)

    $distCard = New-Object System.Windows.Forms.Panel
    $distCard.Dock = "Fill"
    $distCard.BackColor = [System.Drawing.Color]::White
    $distCard.Padding = New-Object System.Windows.Forms.Padding(10, 8, 10, 6)
    $distCard.Margin = New-Object System.Windows.Forms.Padding(0, 0, 6, 0)
    $keepDist = New-Object System.Windows.Forms.RadioButton
    $keepDist.Text = "Keep the testing copy"
    $keepDist.AutoSize = $true
    $keepDist.Font = New-Object System.Drawing.Font("Segoe UI", 9, [System.Drawing.FontStyle]::Bold)
    $keepDist.ForeColor = [System.Drawing.Color]::FromArgb(28, 84, 58)
    $keepDist.Location = New-Object System.Drawing.Point(10, 8)
    $metaDist = New-Object System.Windows.Forms.Label
    $metaDist.AutoSize = $true
    $metaDist.ForeColor = $muted
    $metaDist.Location = New-Object System.Drawing.Point(28, 34)
    $distNote = New-Object System.Windows.Forms.Label
    $distNote.AutoSize = $true
    $distNote.ForeColor = $muted
    $distNote.Location = New-Object System.Drawing.Point(28, 54)
    $distNote.Text = "Launcher\dist\server  ·  what the test server runs"
    $distCard.Controls.Add($keepDist)
    $distCard.Controls.Add($metaDist)
    $distCard.Controls.Add($distNote)
    Add-CardBorder $distCard

    $projectCard = New-Object System.Windows.Forms.Panel
    $projectCard.Dock = "Fill"
    $projectCard.BackColor = [System.Drawing.Color]::White
    $projectCard.Padding = New-Object System.Windows.Forms.Padding(10, 8, 10, 6)
    $projectCard.Margin = New-Object System.Windows.Forms.Padding(6, 0, 0, 0)
    $useProject = New-Object System.Windows.Forms.RadioButton
    $useProject.Text = "Use the project copy"
    $useProject.AutoSize = $true
    $useProject.Font = New-Object System.Drawing.Font("Segoe UI", 9, [System.Drawing.FontStyle]::Bold)
    $useProject.ForeColor = [System.Drawing.Color]::FromArgb(140, 84, 16)
    $useProject.Location = New-Object System.Drawing.Point(10, 8)
    $metaProject = New-Object System.Windows.Forms.Label
    $metaProject.AutoSize = $true
    $metaProject.ForeColor = $muted
    $metaProject.Location = New-Object System.Drawing.Point(28, 34)
    $projectNote = New-Object System.Windows.Forms.Label
    $projectNote.AutoSize = $true
    $projectNote.ForeColor = $muted
    $projectNote.Location = New-Object System.Drawing.Point(28, 54)
    $projectNote.Text = "Server\  ·  the testing copy is backed up first"
    $projectCard.Controls.Add($useProject)
    $projectCard.Controls.Add($metaProject)
    $projectCard.Controls.Add($projectNote)
    Add-CardBorder $projectCard

    [void]$cards.Controls.Add($distCard, 0, 0)
    [void]$cards.Controls.Add($projectCard, 1, 0)

    $legend = New-Object System.Windows.Forms.Label
    $legend.Dock = "Top"
    $legend.Height = 22
    $legend.ForeColor = $muted
    $legend.Text = "Red lines are only in the project. Green lines are only in the testing copy."

    $diffBox = New-Object System.Windows.Forms.RichTextBox
    $diffBox.Dock = "Fill"
    $diffBox.ReadOnly = $true
    $diffBox.ScrollBars = "Both"
    $diffBox.WordWrap = $false
    $diffBox.DetectUrls = $false
    $diffBox.Font = New-Object System.Drawing.Font("Consolas", 9)
    $diffBox.BackColor = [System.Drawing.Color]::White
    $diffBox.BorderStyle = "FixedSingle"

    $right.Controls.Add($diffBox)
    $right.Controls.Add($legend)
    $right.Controls.Add($cards)
    $right.Controls.Add($fileTitle)
    $split.Panel2.Controls.Add($right)

    $form.Controls.Add($split)
    $form.Controls.Add($footer)
    $form.Controls.Add($header)
    $form.AcceptButton = $continue

    # WinForms calls the handlers later, outside this function, so the controls and the choices live in script scope.
    $script:diffChoice = $choice
    $script:diffFiles = @{}
    $script:diffOrder = @($files | ForEach-Object { $_.Relative } | Sort-Object)
    $script:diffList = $list
    $script:diffBox = $diffBox
    $script:diffFilter = $filter
    $script:diffSummary = $summary
    $script:diffTitle = $fileTitle
    $script:diffMetaDist = $metaDist
    $script:diffMetaProject = $metaProject
    $script:diffKeepDist = $keepDist
    $script:diffUseProject = $useProject
    $script:diffFilling = $false
    foreach ($file in $files) { $script:diffFiles[$file.Relative] = $file }

    $list.Add_SelectedIndexChanged({
        if ($script:diffFilling) { return }
        Show-SelectedDiff
    })
    $filter.Add_TextChanged({
        $script:diffFilling = $true
        Fill-DiffList
        $script:diffFilling = $false
        Show-SelectedDiff
    })
    $keepDist.Add_CheckedChanged({
        if ($script:diffFilling -or -not $script:diffKeepDist.Checked) { return }
        Set-DiffChoice "dist" $false
    })
    $useProject.Add_CheckedChanged({
        if ($script:diffFilling -or -not $script:diffUseProject.Checked) { return }
        Set-DiffChoice "project" $false
    })
    $keepAll.Add_Click({ Set-DiffChoice "dist" $true })
    $useAll.Add_Click({ Set-DiffChoice "project" $true })

    $script:diffFilling = $true
    Fill-DiffList
    $script:diffFilling = $false
    Show-SelectedDiff
    $continue.Left = $footer.ClientSize.Width - $continue.Width - 16
    $form.Add_Shown({
        $width = $script:diffSplit.Width
        if ($width -gt 700) {
            $script:diffSplit.Panel1MinSize = 280
            $script:diffSplit.Panel2MinSize = 360
            $script:diffSplit.SplitterDistance = [Math]::Max(320, [int]($width * 0.42))
        }
        $script:diffFilterBox.Width = [Math]::Max(120, $script:diffLeftTop.ClientSize.Width)
    })
    $script:diffSplit = $split

    $result = $form.ShowDialog()
    $choice = $script:diffChoice
    $form.Dispose()
    if ($result -ne [System.Windows.Forms.DialogResult]::OK) {
        foreach ($file in $files) { $choice[$file.Relative] = "dist" }
        Say "  Difference window closed: every testing copy was kept."
    }
    return $choice
}

function Set-DiffChoice($value, $all) {
    if ($all) {
        foreach ($relative in @($script:diffChoice.Keys)) { $script:diffChoice[$relative] = $value }
    }
    elseif ($script:diffList.SelectedItems.Count -gt 0) {
        $script:diffChoice[[string]$script:diffList.SelectedItems[0].Tag] = $value
    }
    else { return }
    $script:diffFilling = $true
    Fill-DiffList
    $script:diffFilling = $false
    Show-SelectedDiff
}

function ApplyKeptChoices($files, $choice) {
    $keptNow = @()
    foreach ($file in $files) {
        $pick = $choice[$file.Relative]
        if ($pick -eq "project") {
            $backup = Join-Path $backupFolder $file.Relative
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $backup) | Out-Null
            Copy-Item -LiteralPath $file.Target -Destination $backup -Force
            Copy-Item -LiteralPath $file.Source -Destination $file.Target -Force
            $script:updated++
            Say "  updated from the project: $($file.Relative) (the dist version is in server\_backup\$copyStamp)"
        }
        else {
            $keptNow += $file.Relative
            Say "  kept dist: $($file.Relative)"
        }
    }
    $script:kept = $keptNow
}

function CopyServerData() {
    Say ""
    Say "=== Server data -> dist\server ===" Cyan

    # Data folders: the ones without code (maps, data, loot_tables, items...). A new data folder is picked up automatically.
    $ignore = @("bin", "obj", "Properties", "client-uploads", "death-clips", ".vs", "_backup", "accounts", "maptest")
    $folders = @(Get-ChildItem -LiteralPath $serverFolder -Directory | Where-Object {
        ($ignore -notcontains $_.Name) -and
        -not (Get-ChildItem -LiteralPath $_.FullName -Filter "*.cs" -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1)
    })
    foreach ($folder in $folders) {
        $files = @(Get-ChildItem -LiteralPath $folder.FullName -File -Recurse -ErrorAction SilentlyContinue)
        foreach ($file in $files) {
            $relative = $file.FullName.Substring($serverFolder.Length).TrimStart('\')
            $target = Join-Path $distServerFolder $relative
            if (($generatedFolders -contains $folder.Name) -or ($file.Extension -ieq ".md")) { CopyIfNewer $file.FullName $target $relative }
            else { CopyIfMissing $file.FullName $target $relative }
        }
        Say ("  folder {0}: {1} file(s)" -f $folder.Name, $files.Count)
    }

    # Files in the root: configs (.json) and texts (.md). appsettings.json always comes from the project.
    $rootFiles = @(Get-ChildItem -LiteralPath $serverFolder -File | Where-Object {
        (@(".json", ".md") -contains $_.Extension.ToLowerInvariant()) -and
        ($_.Name -ne "appsettings.Development.json") -and ($_.Name -ne "appsettings.json") -and ($_.Name -ne "flocks.json") -and
        ($_.Name -ne "discord.json") -and ($_.Name -ne "discord-status.json")
    })
    foreach ($file in $rootFiles) {
        $target = Join-Path $distServerFolder $file.Name
        if ($file.Extension -ieq ".md") { CopyIfNewer $file.FullName $target $file.Name }
        else { CopyIfMissing $file.FullName $target $file.Name }
    }
    $appsettings = Join-Path $serverFolder "appsettings.json"
    if (Test-Path -LiteralPath $appsettings) { Copy-Item -LiteralPath $appsettings -Destination $distServerFolder -Force }

    # Accounts: one per player in server\accounts (never copied).
    $distAccountsFolder = Join-Path $distServerFolder "accounts"
    if (Test-Path -LiteralPath $distAccountsFolder) {
        $accountCount = @(Get-ChildItem -LiteralPath $distAccountsFolder -Directory -ErrorAction SilentlyContinue).Count
        Say "  accounts: $accountCount player account(s) in server\accounts (kept)"
    }

    if ($script:kept.Count -gt 0) {
        Say ("  {0} file(s) of dist\server differ from Server\. The difference window asks which version to keep." -f $script:kept.Count) Yellow
        $choice = ChooseKeptVersions $script:kept
        ApplyKeptChoices $script:kept $choice
    }

    Say ("  {0} new file(s), {1} updated, {2} unchanged, {3} kept as they are in dist" -f $script:newFiles, $script:updated, $script:unchanged, $script:kept.Count)
    if ($script:kept.Count -gt 0) {
        Say "  These files of dist\server were kept:" Yellow
        foreach ($name in $script:kept) { Say "    $name" }
    }
}

# ---------------------------------------------------------------- game data from the installed game

# Installed game folder: STEAMBIRDS_GAME first, then the default Steam depot folder. $null when not found.
function FindGameFolder() {
    $candidates = @()
    if ($env:STEAMBIRDS_GAME) { $candidates += $env:STEAMBIRDS_GAME }
    # Steam folder from the registry (like the launcher's GameInstall), then the default Steam folder.
    $steam = (Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -Name SteamPath -ErrorAction SilentlyContinue).SteamPath
    if (-not $steam) { $steam = (Get-ItemProperty -Path "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam" -Name InstallPath -ErrorAction SilentlyContinue).InstallPath }
    if ($steam) { $candidates += (Join-Path ($steam -replace '/', '\') "steamapps\content\app_386010\depot_386011") }
    $candidates += "C:\Program Files (x86)\Steam\steamapps\content\app_386010\depot_386011"
    foreach ($folder in $candidates) {
        if ($folder -and (Test-Path -LiteralPath (Join-Path $folder "Steambirds_Data\StreamingAssets\configBinary"))) {
            return $folder
        }
    }
    return $null
}

# Copies a game file into dist\server\data when it is missing there or when its content changed.
function CopyGameFile($source, $fileName) {
    $targetFolder = Join-Path $distServerFolder "data"
    $target = Join-Path $targetFolder $fileName
    New-Item -ItemType Directory -Force -Path $targetFolder | Out-Null
    if ((Test-Path -LiteralPath $target) -and (SameContent $source $target)) {
        Say "  data\$fileName : unchanged"
        return
    }
    Copy-Item -LiteralPath $source -Destination $target -Force
    $sizeKb = [math]::Round((Get-Item -LiteralPath $target).Length / 1KB)
    Say "  data\$fileName : copied from the game ($sizeKb KB)"
}

# The server reads configBinary straight from the installed game. On a host PC without the game it had no
# configBinary at all: no item catalog (no loot, no reforge, no recycling), built-in XP tables, no skill
# validation and only the walker unlocked. Copying it into the package fixes that for any host.
function CopyGameDataToServer() {
    Say ""
    Say "=== Game data -> dist\server\data ===" Cyan
    $gameFolder = FindGameFolder
    if (-not $gameFolder) {
        Say "  WARNING: game not found (set STEAMBIRDS_GAME). The package has no configBinary: a host without the game gets no items, loot or XP tables." Yellow
        return
    }
    Say "  game: $gameFolder"
    CopyGameFile (Join-Path $gameFolder "Steambirds_Data\StreamingAssets\configBinary") "configBinary"

    # Pilot portrait pieces, written in the game's BepInEx folder by the plugin's export mode (SteambirdsGameFiles.exe opens the game once).
    $portraits = Join-Path $gameFolder "BepInEx\portraits_config.txt"
    $projectPortraits = Join-Path $serverFolder "data\portraits_config.txt"
    if (Test-Path -LiteralPath $projectPortraits) {
        Say "  data\portraits_config.txt : comes from Server\data"
    }
    elseif (Test-Path -LiteralPath $portraits) {
        CopyGameFile $portraits "portraits_config.txt"
    }
    else {
        Say "  WARNING: portraits_config.txt is not in the game's BepInEx folder (run SteambirdsGameFiles.exe once: the plugin only writes it in export mode since 1.31.0): the pilot has no portrait." Yellow
    }
}

# ---------------------------------------------------------------- launcher languages

# Launcher\lang -> dist\lang. Copies when the file is missing in dist or when the project's file is newer.
# A file in dist that is newer than the project's one (translation edited directly in dist) is kept, with a warning.
# The *.missing.json files are generated by the launcher in dist and never leave the project.
function CopyLanguages() {
    $source = Join-Path $launcherFolder "lang"
    $target = Join-Path $distFolder "lang"
    if (-not (Test-Path -LiteralPath $source)) {
        Say "  WARNING: $source does not exist; the launcher will run in English only." Yellow
        return
    }
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    $copied = 0
    $unchangedCount = 0
    $files = @(Get-ChildItem -LiteralPath $source -File | Where-Object { $_.Name -notlike "*.missing.json" })
    foreach ($file in $files) {
        $dest = Join-Path $target $file.Name
        if (Test-Path -LiteralPath $dest) {
            $current = Get-Item -LiteralPath $dest
            if (SameContent $file.FullName $dest) { $unchangedCount++; continue }
            if ($current.LastWriteTimeUtc -gt $file.LastWriteTimeUtc) {
                Say "  WARNING: dist\lang\$($file.Name) is newer than the project's copy and was kept (copy it to Launcher\lang if it is the right version)." Yellow
                continue
            }
        }
        Copy-Item -LiteralPath $file.FullName -Destination $dest -Force
        $copied++
    }
    Say ("  lang: {0} file(s) copied, {1} unchanged" -f $copied, $unchangedCount)
}

# Launcher\editor-assets -> dist\editor-assets: the game's pictures (floor pieces and units, small PNGs), the list of
# floor piece names (ground_assets.txt) and thumbs.json, which the Map editor tab draws. They are generated from the
# game by SteambirdsGameFiles.exe. Without them the editor still works (shapes and flat colors).
function CopyEditorAssets() {
    $source = Join-Path $launcherFolder "editor-assets"
    $target = Join-Path $distFolder "editor-assets"
    if (-not (Test-Path -LiteralPath $source)) {
        Say "  WARNING: $source does not exist; the map editor will draw shapes and flat colors instead of the game pictures." Yellow
        return
    }
    $copied = 0
    $unchangedCount = 0
    $files = @(Get-ChildItem -LiteralPath $source -File -Recurse)
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($source.Length).TrimStart('\')
        $dest = Join-Path $target $relative
        if (Test-Path -LiteralPath $dest) {
            # The copy in dist may be newer than this one: SteambirdsGameFiles.exe writes the pictures straight into dist\editor-assets.
            # An older file here must never replace it. (An old thumbs.json put back over the new one lists far fewer units than the
            # pictures next to it, and every unit missing from it showed a dotted square.)
            $existing = Get-Item -LiteralPath $dest
            if ($existing.LastWriteTimeUtc -ge $file.LastWriteTimeUtc -or (SameContent $file.FullName $dest)) { $unchangedCount++; continue }
        }
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $dest -Force
        $copied++
    }
    Say ("  editor-assets: {0} file(s) copied, {1} unchanged or newer in dist" -f $copied, $unchangedCount)
}

# ================================================================ start

Say "=== BUILD STEAMBIRDS LAUNCHER ===" Cyan
Say "Date: $(Get-Date -Format 'dd/MM/yyyy HH:mm:ss')"
Say "Project folder: $root"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail "the dotnet command was not found. Install the .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0)."
}
Say "dotnet: $((& dotnet --version 2>&1) -join ' ')"

if (-not (Test-Path -LiteralPath (Join-Path $serverFolder "SteambirdsServer.csproj"))) { Fail "SteambirdsServer.csproj not found in $serverFolder" }
if (-not (Test-Path -LiteralPath (Join-Path $launcherFolder "SteambirdsLauncher.csproj"))) { Fail "SteambirdsLauncher.csproj not found in $launcherFolder" }
# Both csproj files compile ..\Shared\EnemyAi\*.cs: without the folder the wildcard matches nothing and the build
# fails with a flood of "type not found" errors.
if (-not (Test-Path -LiteralPath (Join-Path $sharedFolder "EnemyAi"))) { Fail "Shared\EnemyAi not found in $sharedFolder (the server and the launcher both compile it)." }
# Same for ..\Shared\Procedural\*.cs (procedural dungeons: rooms, corridors, layout checks).
if (-not (Test-Path -LiteralPath (Join-Path $sharedFolder "Procedural"))) { Fail "Shared\Procedural not found in $sharedFolder (the server and the launcher both compile it)." }

ResolveCopies $serverFolder
ResolveCopies $pluginFolder
ResolveCopies $exportFolder
ResolveCopies $launcherFolder
ResolveCopies $gameFilesFolder
ResolveCopies $sharedFolder
ResolveSameFileInTwoFolders @($serverFolder, $sharedFolder)
ResolveSameFileInTwoFolders @($launcherFolder, $sharedFolder)

CloseDistPrograms

# ---------------------------------------------------------------- server
# The server and the launcher are published ready-to-run and not compressed (see PublishExe in "Build launcher release.ps1"): they start
# much faster that way, for more room on the disk. Ready-to-run needs the crossgen2 package, which dotnet gets from NuGet the first time.
$serverOutput = Join-Path $buildFolder "server"
if (Test-Path -LiteralPath $serverOutput) { Remove-Item -LiteralPath $serverOutput -Recurse -Force }
$exitCode = RunDotnet "Server (SteambirdsServer)" @(
    "publish", (Join-Path $serverFolder "SteambirdsServer.csproj"),
    "-c", "Release", "-r", "win-x64", "--self-contained", "true",
    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:PublishReadyToRun=true",
    "-p:DebugType=none", "-o", $serverOutput)
if ($exitCode -ne 0) { Fail "the server build failed (look for the lines with 'error' above)." }
$serverExe = Join-Path $serverOutput "SteambirdsServer.exe"
if (-not (Test-Path -LiteralPath $serverExe)) { Fail "the server publish did not create $serverExe" }

# ---------------------------------------------------------------- plugin (optional: the server and the game run without it)
$pluginDll = Join-Path $pluginFolder "bin\Release\net46\QuieterPlugin.dll"
if (Test-Path -LiteralPath (Join-Path $pluginFolder "QuieterPlugin.csproj")) {
    $exitCode = RunDotnet "Plugin (QuieterPlugin)" @("build", (Join-Path $pluginFolder "QuieterPlugin.csproj"), "-c", "Release")
    if ($exitCode -ne 0) { Say "WARNING: the plugin did not build; the launcher uses the last compiled dll, if there is one." Yellow }
}
$exportDll = Join-Path $exportFolder "bin\Release\net46\SteambirdsExport.dll"
if (Test-Path -LiteralPath (Join-Path $exportFolder "SteambirdsExport.csproj")) {
    $exitCode = RunDotnet "Export plugin (SteambirdsExport)" @("build", (Join-Path $exportFolder "SteambirdsExport.csproj"), "-c", "Release")
    if ($exitCode -ne 0) { Say "WARNING: the export plugin did not build; dist uses the last compiled dll, if there is one." Yellow }
}

# ---------------------------------------------------------------- launcher
$launcherOutput = Join-Path $buildFolder "launcher"
if (Test-Path -LiteralPath $launcherOutput) { Remove-Item -LiteralPath $launcherOutput -Recurse -Force }
$exitCode = RunDotnet "Launcher (SteambirdsLauncher)" @(
    "publish", (Join-Path $launcherFolder "SteambirdsLauncher.csproj"),
    "-c", "Release", "-r", "win-x64", "--self-contained", "true",
    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:PublishReadyToRun=true",
    "-p:DebugType=none", "-o", $launcherOutput)
if ($exitCode -ne 0) { Fail "the launcher build failed (look for the lines with 'error' above)." }
$launcherExe = Join-Path $launcherOutput "SteambirdsLauncher.exe"
if (-not (Test-Path -LiteralPath $launcherExe)) { Fail "the launcher publish did not create $launcherExe" }

# ---------------------------------------------------------------- game files tool (optional: the launcher runs without it)
$gameFilesExe = $null
if (Test-Path -LiteralPath (Join-Path $gameFilesFolder "SteambirdsGameFiles.csproj")) {
    $gameFilesOutput = Join-Path $buildFolder "gamefiles"
    if (Test-Path -LiteralPath $gameFilesOutput) { Remove-Item -LiteralPath $gameFilesOutput -Recurse -Force }
    $exitCode = RunDotnet "Game files tool (SteambirdsGameFiles)" @(
        "publish", (Join-Path $gameFilesFolder "SteambirdsGameFiles.csproj"),
        "-c", "Release", "-r", "win-x64", "--self-contained", "true",
        "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true",
        "-p:DebugType=none", "-o", $gameFilesOutput)
    if ($exitCode -ne 0) { Say "WARNING: the game files tool did not build; dist keeps the previous SteambirdsGameFiles.exe, if there is one." Yellow }
    else { $gameFilesExe = Join-Path $gameFilesOutput "SteambirdsGameFiles.exe" }
}

# ---------------------------------------------------------------- assemble the dist folder
Say ""
Say "=== Assembling $distFolder ===" Cyan
New-Item -ItemType Directory -Force -Path $distFolder | Out-Null
New-Item -ItemType Directory -Force -Path $distServerFolder | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $distFolder "plugin") | Out-Null

Copy-Item -LiteralPath $launcherExe -Destination $distFolder -Force
Copy-Item -LiteralPath $serverExe -Destination $distServerFolder -Force
Say "  SteambirdsLauncher.exe and server\SteambirdsServer.exe copied"
if ($gameFilesExe -and (Test-Path -LiteralPath $gameFilesExe)) {
    Copy-Item -LiteralPath $gameFilesExe -Destination $distFolder -Force
    Say "  SteambirdsGameFiles.exe copied"
}

if (Test-Path -LiteralPath $pluginDll) {
    Copy-Item -LiteralPath $pluginDll -Destination (Join-Path $distFolder "plugin") -Force
    Say "  plugin\QuieterPlugin.dll copied"
}
else {
    Say "  WARNING: $pluginDll does not exist; the launcher will run without the plugin." Yellow
}
if (Test-Path -LiteralPath $exportDll) {
    Copy-Item -LiteralPath $exportDll -Destination (Join-Path $distFolder "plugin") -Force
    Say "  plugin\SteambirdsExport.dll copied"
}
else {
    Say "  WARNING: $exportDll does not exist; SteambirdsGameFiles.exe cannot take the game files." Yellow
}

$docPath = Join-Path $launcherFolder "README.md"
if (Test-Path -LiteralPath $docPath) { Copy-Item -LiteralPath $docPath -Destination $distFolder -Force }

# RecompLauncher support: the manifest goes next to the launcher exe, as in the release zip (docs\recomplauncher.md), so
# "Add a build" in RecompLauncher's developer tools can point at this folder.
$recompManifest = Join-Path $root "recomplauncher.json"
if (Test-Path -LiteralPath $recompManifest) { Copy-Item -LiteralPath $recompManifest -Destination $distFolder -Force }

CopyLanguages

CopyEditorAssets

CopyServerData

CopyGameDataToServer

$launcherSizeMb = [math]::Round((Get-Item -LiteralPath (Join-Path $distFolder "SteambirdsLauncher.exe")).Length / 1MB, 1)
$serverSizeMb = [math]::Round((Get-Item -LiteralPath (Join-Path $distServerFolder "SteambirdsServer.exe")).Length / 1MB, 1)
Say ""
Say "Launcher ready in: $distFolder" Green
Say "  SteambirdsLauncher.exe ($launcherSizeMb MB) and server\SteambirdsServer.exe ($serverSizeMb MB)"
Say "  Launcher settings, logs and reports stay inside that folder."
$script:log.Dispose()
if ($ForPush) { exit 0 }

$openNow = Read-Host "Open the launcher now? (Y/N)"
if ($openNow -match '^[yYsS]') {
    Start-Process -FilePath (Join-Path $distFolder "SteambirdsLauncher.exe") -WorkingDirectory $distFolder
}
Read-Host "everything ok?"