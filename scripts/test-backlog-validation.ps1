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
    @{ name='cycle'; expected='Dependency cycle'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01').dependencies=@('A-02')} },
    @{ name='missing-dependency'; expected='Unknown dependency'; exit=1; change={param($t) ($t | Where-Object id -eq 'A-01').dependencies=@('MISSING-99')} },
    @{ name='premature-course'; expected='Course delivery bypasses product acceptance'; exit=1; change={param($t) ($t | Where-Object id -eq 'REL-01').dependencies=@('TEAM-02')} },
    @{ name='optional-blocker'; expected='Optional AI blocks product'; exit=1; change={param($t) ($t | Where-Object id -eq 'ACC-01').dependencies+=@('AI-01')} },
    @{ name='uncovered-area'; expected='Uncovered product area'; exit=1; change={param($t) $x=$t | Where-Object id -eq 'C-02'; $x.coverageAreas=@($x.coverageAreas | Where-Object {$_ -ne 'deterministic-layout'})} },
    @{ name='orphan-product-task'; expected='Product task bypasses acceptance gate'; exit=1; change={param($t) $x=$t | Where-Object id -eq 'INT-02'; $x.dependencies=@($x.dependencies | Where-Object {$_ -ne 'C-06'})} }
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
Write-Host 'PASS: valid plan accepted; six distinct invalid plans rejected for the intended reason.'
