param([switch]$UpdateLocks, [switch]$WpfSmoke)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    function Invoke-DotNet([string[]]$CommandArgs) {
        & dotnet @CommandArgs
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($CommandArgs -join ' ') failed ($LASTEXITCODE)" }
    }
    $version = (& dotnet --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Install the .NET SDK specified in global.json.' }
    Write-Host "SDK: $version; Mode: Mock only"
    & (Join-Path $PSScriptRoot 'validate-backlog.ps1') -RequirePublished
    & (Join-Path $PSScriptRoot 'validate-phase-plan.ps1')
    & (Join-Path $PSScriptRoot 'test-backlog-validation.ps1')
    & (Join-Path $PSScriptRoot 'test-phase-plan.ps1')
    & (Join-Path $PSScriptRoot 'test-delegated-review.ps1')
    & (Join-Path $PSScriptRoot 'test-maintainer-mode.ps1')
    if ($UpdateLocks) { Invoke-DotNet @('restore', 'SmartDesktop.sln', '--force-evaluate') }
    else { Invoke-DotNet @('restore', 'SmartDesktop.sln', '--locked-mode') }
    Invoke-DotNet @('build', 'SmartDesktop.sln', '-c', 'Release', '--no-restore')
    $runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')
    $testDir = Join-Path $root "artifacts/TestResults/$runId"
    Invoke-DotNet @('test', 'SmartDesktop.sln', '-c', 'Release', '--no-build', '--no-restore', '--logger', 'trx', '--results-directory', $testDir)
    Invoke-DotNet @('run', '--project', 'tools/SmartDesktop.DevHarness', '-c', 'Release', '--no-build', '--no-restore', '--', 'all')
    if ($WpfSmoke) {
        Invoke-DotNet @('run', '--project', 'src/SmartDesktop.App', '-c', 'Release', '--no-build', '--no-restore', '--', '--smoke')
    }
    & git diff --check
    if ($LASTEXITCODE -ne 0) { throw 'Unstaged whitespace check failed.' }
    & git diff --cached --check
    if ($LASTEXITCODE -ne 0) { throw 'Staged whitespace check failed.' }
    Write-Host 'PASS: preparation baseline verified. G1/G2/G3 and individual onboarding remain separate.'
}
finally { Pop-Location }
