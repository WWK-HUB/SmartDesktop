param([string]$Repository = 'WWK-HUB/SmartDesktop')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') { throw 'Use owner/repository.' }
$root = Split-Path $PSScriptRoot -Parent

# Owner-only bootstrap helper. Ordinary members do not need GitHub CLI.
# Each retry first reads the server; a timed-out create may already have succeeded.
function Invoke-Gh([string[]]$CommandArgs) {
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & gh @CommandArgs 2>&1
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $oldPreference }
    if ($code -ne 0) { throw "GitHub command failed: $($output | Out-String)" }
    return ($output | Out-String).Trim()
}
function Get-Issues {
    $json = Invoke-Gh @('issue', 'list', '--repo', $Repository, '--state', 'all', '--limit', '500', '--json', 'number,title,url')
    $parsed = $json | ConvertFrom-Json
    foreach ($item in $parsed) {
        if ($item.number -isnot [int] -and $item.number -isnot [long]) { throw 'Unexpected issue list shape.' }
        Write-Output $item
    }
}
$tasks = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/task-cards.json') -Raw -Encoding utf8 | ConvertFrom-Json
$milestones = (Invoke-Gh @('api', "repos/$Repository/milestones?state=all&per_page=100")) | ConvertFrom-Json
$existing = @(Get-Issues)
$mapping = @()
foreach ($task in $tasks) {
    $prefix = '[' + $task.id + '] '
    $found = @($existing | Where-Object { $_.title.StartsWith($prefix, [StringComparison]::Ordinal) })
    if ($found.Count -gt 1) { throw "Duplicate server issues for $($task.id); inspect before proceeding." }
    if ($found.Count -eq 0) {
        $milestone = @($milestones | Where-Object { $_.title -eq $task.milestone })
        if ($milestone.Count -ne 1) { throw "Missing/ambiguous milestone: $($task.milestone)" }
        $dependencies = @($task.dependencies | ForEach-Object {
            $id = $_
            $match = @($mapping | Where-Object { $_.id -eq $id })
            if ($match.Count -eq 1) { "[$id]($($match[0].url))" } else { $id }
        }) -join ', '
        if (-not $dependencies) { $dependencies = 'Independent; complete personal onboarding under TEAM-03.' }
        $lines = @(
            "Role: $($task.role) (actual assignee pending TEAM-01). Priority: $($task.priority).",
            '', 'Baseline: Contracts 2.0-predev.1. Read AGENTS.md, docs/START_HERE.md, role guide and ADR-0001.',
            '', "Scope: $($task.paths)", '', "Dependencies: $dependencies", '', '### Deliverables', ''
        )
        $lines += @($task.deliverables | ForEach-Object { '- [ ] ' + $_ })
        $lines += @('', '### Acceptance', '')
        $lines += @($task.acceptance | ForEach-Object { '- [ ] ' + $_ })
        $lines += @('', '### Evidence and review', '',
            '- [ ] Run scripts/verify.ps1 and distinguish Mock, automated checks and real Windows evidence.',
            '- [ ] Update docs/handoffs, use a task branch and PR, get another member review.',
            '- [ ] Actual assignee/dates pending; never fabricate personal onboarding, review or test results.')
        $bodyFile = [System.IO.Path]::GetTempFileName()
        try {
            [System.IO.File]::WriteAllText($bodyFile, ($lines -join "`n") + "`n", [System.Text.UTF8Encoding]::new($false))
            for ($attempt = 1; $attempt -le 3; $attempt++) {
                try {
                    $created = Invoke-Gh @('issue', 'create', '--repo', $Repository, '--title', ($prefix + $task.title),
                        '--body-file', $bodyFile, '--label', ('role:' + $task.role), '--label', ('priority:' + $task.priority),
                        '--milestone', $task.milestone)
                }
                catch { Write-Warning "Create attempt returned an error for $($task.id); checking server before retry." }
                $existing = @(Get-Issues)
                $found = @($existing | Where-Object { $_.title.StartsWith($prefix, [StringComparison]::Ordinal) })
                if ($found.Count -eq 1) { break }
                if ($found.Count -gt 1) { throw "Duplicate issues detected for $($task.id)." }
            }
            if ($found.Count -ne 1) { throw "Could not create or verify $($task.id)." }
        }
        finally { Remove-Item -LiteralPath $bodyFile -ErrorAction SilentlyContinue }
    }
    $mapping += [pscustomobject]@{ id = $task.id; number = $found[0].number; url = $found[0].url }
    Write-Host "$($task.id): $($found[0].url)"
}
if (@($mapping | Select-Object -ExpandProperty number -Unique).Count -ne $tasks.Count) {
    throw 'Task-to-issue mapping is not one-to-one.'
}
$outputFile = Join-Path $root 'docs/tasks/github-issues.json'
[System.IO.File]::WriteAllText($outputFile, ($mapping | ConvertTo-Json -Depth 4) + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "Verified $($mapping.Count) unique task issues; mapping saved to $outputFile"
