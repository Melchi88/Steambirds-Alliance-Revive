# Always run in the folder where this script is saved.
# One maintainer: updates local main from GitHub without committing or pushing local changes.
Set-Location -Path $PSScriptRoot

$branch = ((git rev-parse --abbrev-ref HEAD) | Out-String).Trim()
if (-not $branch -or $branch -eq "HEAD") {
    Write-Host "ERROR: no branch is checked out (detached HEAD). Check out main and run this again." -ForegroundColor Red
    Read-Host -Prompt "Press Enter to close"
    exit 1
}

if ($branch -ne "main") {
    $leftBehind = ((git rev-list --count "main..$branch") | Out-String).Trim()
    if ($leftBehind -and $leftBehind -ne "0") {
        Write-Host "ERROR: $branch has $leftBehind commit(s) that are not on main." -ForegroundColor Red
        Write-Host "Move them onto main first (git checkout main; git merge $branch), then run this again." -ForegroundColor Red
        Read-Host -Prompt "Press Enter to close"
        exit 1
    }
    Write-Host "Switching from $branch to main. This script only updates main." -ForegroundColor Yellow
    git checkout main
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: could not switch to main. The pull was not done." -ForegroundColor Red
        Read-Host -Prompt "Press Enter to close"
        exit 1
    }
}

Write-Host "Branch: main" -ForegroundColor Cyan

# Check for uncommitted local changes before pulling
$status = git status --porcelain
$stashed = $false
if ($status) {
    Write-Host "Uncommitted local changes detected. Stashing temporarily..." -ForegroundColor Yellow
    git stash push -u -m "Auto-stash before pull.ps1"
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: could not stash local changes. Pull aborted to avoid losing work." -ForegroundColor Red
        Read-Host -Prompt "Press Enter to close"
        exit 1
    }
    $stashed = $true
}

Write-Host "Pulling latest changes from GitHub (pull --rebase origin main)..." -ForegroundColor Cyan
git pull --rebase origin main
if ($LASTEXITCODE -ne 0) {
    Write-Host "ERROR: pull failed (possible conflict). Resolve conflicts manually." -ForegroundColor Red
    if ($stashed) {
        Write-Host "Note: Your local changes are safely saved in 'git stash' (run 'git stash pop' after resolving)." -ForegroundColor Yellow
    }
    Read-Host -Prompt "Press Enter to close"
    exit 1
}

if ($stashed) {
    Write-Host "Restoring stashed local changes..." -ForegroundColor Cyan
    git stash pop
    if ($LASTEXITCODE -ne 0) {
        Write-Host "WARNING: conflicts occurred while restoring local changes. Resolve them manually." -ForegroundColor Red
        Read-Host -Prompt "Press Enter to close"
        exit 1
    }
}

Write-Host "Local main is up to date with GitHub." -ForegroundColor Green
Read-Host -Prompt "Press Enter to close"
