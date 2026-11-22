$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
$testRoot = Join-Path $root ('artifacts/backlog-validation-' + [Guid]::NewGuid().ToString('N'))
$scriptDir = Join-Path $testRoot 'scripts'
$dataDir = Join-Path $testRoot 'docs/tasks'
[System.IO.Directory]::CreateDirectory($scriptDir) | Out-Null
[System.IO.Directory]::CreateDirectory($dataDir) | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'validate-backlog.ps1') -Destination $scriptDir
Copy-Item -LiteralPath (Join-Path $root 'docs/tasks/backlog-meta.json') -Destination $dataDir
$original = [System.IO.File]::ReadAllText((Join-Path $root 'docs/tasks/task-cards.json'))
$cases = @(
    @{ name='valid'; expected='PASS:'; exit=0; change={param($t)} },
    @{ name='cycle'; expected='Dependency cycle'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01').dependencies=@('A-04')} },
    @{ name='missing-dependency'; expected='Unknown dependency'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01').dependencies=@('MISSING-99')} },
    @{ name='premature-course'; expected='Course delivery bypasses product acceptance'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-15').dependencies=@('TEAM-02')} },
    @{ name='optional-blocker'; expected='Optional AI blocks product'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-14').dependencies+=@('A-17')} },
    @{ name='uncovered-area'; expected='Uncovered product area'; exit=1; change={param($t) $x=$t | Where-Object id -eq 'C-02'; $x.coverageAreas=@($x.coverageAreas | Where-Object {$_ -ne 'deterministic-layout'})} },
    @{ name='orphan-product-task'; expected='Product task bypasses acceptance gate'; exit=1; change={param($t) $x=$t | Where-Object id -eq 'A-11'; $x.dependencies=@($x.dependencies | Where-Object {$_ -ne 'C-06'})} },
    @{ name='single-owner-wrong-owner'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-17').ownerRole='A'} },
    @{ name='single-owner-assigned-reviewer'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'C-11').reviewers=@('B')} },
    @{ name='single-owner-assigned-collaborator'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'C-12').collaborators=@('D')} },
    @{ name='single-owner-wrong-decision'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-17').ownershipDecision='docs/decisions/ADR-0004-single-maintainer-mode.md'} },
    @{ name='single-owner-missing-decision'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-17').PSObject.Properties.Remove('ownershipDecision')} },
    @{ name='single-owner-fake-approval'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'C-11').reviewPolicy='approved'} },
    @{ name='single-owner-outside-ai'; expected='Invalid single-owner policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01') | Add-Member -NotePropertyName executionMode -NotePropertyValue 'single-owner'} },
    @{ name='single-owner-orphan-policy'; expected='Orphan ownership policy'; exit=1; change={param($t) ($t | Where-Object id -eq 'C-12').PSObject.Properties.Remove('executionMode')} },
    @{ name='ordinary-task-missing-review'; expected='Incomplete task'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01').reviewers=@()} },
    @{ name='ordinary-task-self-review'; expected='Self review'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01').reviewers=@('A')} }
)
foreach ($case in $cases) {
    $fixture = $original | ConvertFrom-Json
    & $case.change $fixture
    [System.IO.File]::WriteAllText((Join-Path $dataDir 'task-cards.json'),($fixture | ConvertTo-Json -Depth 20),[System.Text.UTF8Encoding]::new($false))
    $oldPreference=$ErrorActionPreference; $ErrorActionPreference='Continue'
    try { $output=& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $scriptDir 'validate-backlog.ps1') 2>&1; $code=$LASTEXITCODE }
    finally { $ErrorActionPreference=$oldPreference }
    $text=$output | Out-String
    if (($case.exit -eq 0 -and $code -ne 0) -or ($case.exit -ne 0 -and $code -eq 0) -or $text -notmatch [regex]::Escape($case.expected)) {
        throw "Validator regression: $($case.name); exit=$code; $text"
    }
    Write-Host "PASS validator case: $($case.name)"
}
Write-Host "PASS: valid plan accepted; $($cases.Count - 1) invalid plans rejected for the intended reason, including single-owner scope and disclosure."

# Load only pure rendering functions; do not invoke GitHub or the sync entry point.
$tokens = $null; $parseErrors = $null
$syncAst = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'sync-backlog.ps1'), [ref]$tokens, [ref]$parseErrors)
if (@($parseErrors).Count -ne 0) { throw 'Backlog sync script has parse errors.' }
foreach ($functionName in @('Body','Task-Labels','Is-TaskLabel')) {
    $definitions = @($syncAst.FindAll({param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $functionName}, $true))
    if ($definitions.Count -ne 1) { throw "Missing or duplicate renderer: $functionName" }
    . ([scriptblock]::Create($definitions[0].Extent.Text))
}
$map = @{}
$phasePlan = Get-Content -LiteralPath (Join-Path $root 'docs/phases/phase-plan.json') -Raw -Encoding utf8 | ConvertFrom-Json
$template = [System.IO.File]::ReadAllText((Join-Path $root 'docs/tasks/ISSUE_BODY_TEMPLATE.md'))
$renderTasks = $original | ConvertFrom-Json
foreach ($task in $renderTasks) {
    $body = Body $task
    $labels = @(Task-Labels $task)
    $readbackLabels = @($labels | Where-Object { Is-TaskLabel $_ })
    if ($readbackLabels.Count -ne $labels.Count) { throw "Managed label readback lost a label: $($task.id)" }
    $existingLabels = @($labels) + @('keep-human-label','workflow:human-defined')
    $nextLabels = @($existingLabels | Where-Object { -not (Is-TaskLabel $_) }) + $labels
    if ($nextLabels.Count -ne ($labels.Count + 2) -or $nextLabels -notcontains 'workflow:human-defined') {
        throw "Label sync duplicates managed labels or removes human labels: $($task.id)"
    }
    if ($task.id -in @('A-17','C-11','C-12')) {
        if ($body -notmatch 'ADR-0006' -or $body -notmatch '负责人自审' -or
            $body -match '须由作者之外的人审查|本卡待组长后续另排|有具体分工' -or
            $labels -notcontains 'workflow:single-owner' -or $labels -notcontains 'role:组长' -or
            $labels -contains 'stage:deferred') { throw "Single-owner sync regression: $($task.id)" }
    }
    elseif ($body -notmatch '须由作者之外的人审查' -or $labels -contains 'workflow:single-owner') {
        throw "Ordinary task review policy changed: $($task.id)"
    }
}
Write-Host 'PASS: all 54 issue bodies render offline; only the three AI tasks use single-owner wording and labels.'
