param([Parameter(Mandatory = $true)][string]$TaskId, [switch]$Offline)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($TaskId -notmatch '^[A-Z]+-\d{2}$') { throw 'Use a task ID such as A-01 or TEAM-03.' }
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if (git status --porcelain) { throw 'Working tree is not clean. Commit or coordinate your existing changes first.' }
    if (-not $Offline) {
        & git fetch origin
        if ($LASTEXITCODE -ne 0) { throw 'Fetch failed.' }
    }
    & git switch main
    if ($LASTEXITCODE -ne 0) { throw 'Cannot switch to main.' }
    if (-not $Offline) {
        & git merge --ff-only origin/main
        if ($LASTEXITCODE -ne 0) { throw 'main diverged. Ask the integration owner; do not reset or force-push.' }
    }
    $branch = 'task/' + $TaskId.ToLowerInvariant()
    & git switch -c $branch
    if ($LASTEXITCODE -ne 0) { throw "Cannot create $branch; inspect existing branches before continuing." }
    Write-Host "Ready: $branch. Read the issue and relevant AGENTS.md before editing."
}
finally { Pop-Location }
