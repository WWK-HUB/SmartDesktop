param([switch]$RequirePublished)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
$tasks = @(Get-Content -LiteralPath (Join-Path $root 'docs/tasks/task-cards.json') -Raw -Encoding utf8 | ConvertFrom-Json)
if ($tasks.Count -eq 1 -and $tasks[0] -is [array]) { $tasks = @($tasks[0]) }
$meta = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/backlog-meta.json') -Raw -Encoding utf8 | ConvertFrom-Json
$index = @{}
foreach ($task in $tasks) {
    if ($task.id -notmatch '^[A-Z]+-\d{2}$' -or $index.ContainsKey($task.id)) { throw "Invalid/duplicate task ID: $($task.id)" }
    $index[$task.id] = $task
    if ($task.ownerRole -notin @('A','B','C','D','组长')) { throw "Unknown owner: $($task.id)" }
    if ($task.track -notin @('setup','product','course','optional-ai')) { throw "Unknown track: $($task.id)" }
    if ($task.priority -notin @('P0','P1','P2')) { throw "Unknown priority: $($task.id)" }
    if ($task.milestone -notin $meta.milestones) { throw "Unknown milestone: $($task.id)" }
    if ($task.track -eq 'product' -and (-not $task.requiredForProduct -or $task.role -eq 'Team')) { throw "Product responsibility missing: $($task.id)" }
    if ($task.track -ne 'product' -and $task.requiredForProduct) { throw "Non-product task marked required: $($task.id)" }
    $singleOwner = $false
    if ($task.PSObject.Properties.Name -contains 'executionMode') {
        if ($task.executionMode -ne 'single-owner' -or $task.id -notin @('A-17','C-11','C-12') -or
            $task.track -ne 'optional-ai' -or $task.requiredForProduct -or
            $task.role -ne '组长' -or $task.ownerRole -ne '组长' -or
            $task.executionScope -ne 'deferred' -or $task.phase -ne -1 -or
            @($task.collaborators).Count -ne 0 -or @($task.reviewers).Count -ne 0 -or
            $task.PSObject.Properties.Name -notcontains 'reviewPolicy' -or $task.reviewPolicy -ne 'self-review-disclosed' -or
            $task.PSObject.Properties.Name -notcontains 'ownershipDecision' -or
            $task.ownershipDecision -ne 'docs/decisions/ADR-0006-ai-single-owner-workflow.md') {
            throw "Invalid single-owner policy: $($task.id)"
        }
        $singleOwner = $true
        Write-Host "DEVIATION: $($task.id) uses disclosed owner self-review; no independent approval is claimed."
    }
    elseif ($task.PSObject.Properties.Name -contains 'reviewPolicy' -or $task.PSObject.Properties.Name -contains 'ownershipDecision') {
        throw "Orphan ownership policy: $($task.id)"
    }
    if (-not $singleOwner -and $task.track -ne 'setup' -and $task.ownerRole -in $task.reviewers) { throw "Self review: $($task.id)" }
    if (@($task.deliverables).Count -eq 0 -or @($task.acceptance).Count -eq 0 -or
        (-not $singleOwner -and @($task.reviewers).Count -eq 0)) { throw "Incomplete task: $($task.id)" }
}
$visiting = @{}
$finished = @{}
function Visit([string]$Id) {
    if (-not $index.ContainsKey($Id)) { throw "Unknown dependency: $Id" }
    if ($visiting.ContainsKey($Id)) { throw "Dependency cycle at $Id" }
    if ($finished.ContainsKey($Id)) { return }
    $visiting[$Id] = $true
    foreach ($dependency in $index[$Id].dependencies) { Visit $dependency }
    $visiting.Remove($Id)
    $finished[$Id] = $true
}
foreach ($task in $tasks) { Visit $task.id }
function Ancestors([string]$Id, [hashtable]$Seen) {
    foreach ($dependency in $index[$Id].dependencies) {
        if (-not $Seen.ContainsKey($dependency)) { $Seen[$dependency] = $true; Ancestors $dependency $Seen }
    }
}
$required = @{}
Ancestors $meta.productGate $required
foreach ($task in $tasks) {
    if ($task.requiredForProduct -and $task.id -ne $meta.productGate -and -not $required.ContainsKey($task.id)) { throw "Product task bypasses acceptance gate: $($task.id)" }
    if ($task.track -eq 'optional-ai' -and $required.ContainsKey($task.id)) { throw "Optional AI blocks product: $($task.id)" }
    if ($task.track -eq 'course') {
        $ancestors = @{}; Ancestors $task.id $ancestors
        if (-not $ancestors.ContainsKey($meta.productGate)) { throw "Course delivery bypasses product acceptance: $($task.id)" }
    }
}
foreach ($requirement in $meta.requiredRequirements) {
    if (@($tasks | Where-Object { $_.requiredForProduct -and $_.id -ne $meta.productGate -and $requirement -in $_.requirements }).Count -eq 0) { throw "Unowned requirement: $requirement" }
}
foreach ($area in $meta.requiredCoverageAreas) {
    if (@($tasks | Where-Object { $_.requiredForProduct -and $area -in $_.coverageAreas }).Count -eq 0) { throw "Uncovered product area: $area" }
}
$mappingFile = Join-Path $root 'docs/tasks/github-issues.json'
if (Test-Path -LiteralPath $mappingFile) {
    $mapping = Get-Content -LiteralPath $mappingFile -Raw -Encoding utf8 | ConvertFrom-Json
    $numbers = @{}; $mappedIds = @{}
    foreach ($item in $mapping) {
        if (-not $index.ContainsKey($item.id) -or $numbers.ContainsKey([string]$item.number) -or $mappedIds.ContainsKey($item.id) -or $item.url -ne ('https://github.com/WWK-HUB/SmartDesktop/issues/' + $item.number)) { throw 'Invalid task-to-issue mapping.' }
        $numbers[[string]$item.number] = $true
        $mappedIds[$item.id] = $true
    }
    if ($RequirePublished -and @($mapping).Count -ne $tasks.Count) { throw 'Some tasks have not been published/mapped.' }
}
elseif ($RequirePublished) { throw 'Published issue mapping is missing.' }
Write-Host "PASS: $($tasks.Count) tasks; DAG valid; required product coverage owned; course follows $($meta.productGate); optional AI isolated."
