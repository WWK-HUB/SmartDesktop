param([switch]$Verify, [string]$Member = 'unassigned')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    if ($Member -notmatch '^(A|B|C|D|unassigned)$') { throw 'Member must be A/B/C/D/unassigned.' }
    $sdk = (& dotnet --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Required .NET SDK is unavailable; see docs/ENVIRONMENT.md.' }
    $gitVersion = (& git --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Git is unavailable.' }
    $branch = (& git branch --show-current | Out-String).Trim()
    $commit = (& git rev-parse --verify --quiet HEAD | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { $commit = 'not-yet-committed' }
    $isWindows = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
    $osCaption = [Environment]::OSVersion.VersionString
    if ($isWindows) {
        try { $osCaption = (Get-CimInstance Win32_OperatingSystem).Caption } catch { }
    }
    $report = [ordered]@{
        member = $Member; checkedAtUtc = [DateTime]::UtcNow.ToString('o'); os = $osCaption
        isWindows = $isWindows; is64Bit = [Environment]::Is64BitOperatingSystem
        sdk = $sdk; git = $gitVersion; branch = $branch; commit = $commit
        buildAndMockChecks = 'not-run'; manualUiCheck = 'pending'; realWindowsGates = 'not-run'
    }
    if ($Verify) {
        & (Join-Path $PSScriptRoot 'verify.ps1')
        $report.buildAndMockChecks = 'passed'
    }
    $dir = Join-Path $root 'artifacts/onboarding'
    [System.IO.Directory]::CreateDirectory($dir) | Out-Null
    $file = Join-Path $dir "doctor-$Member.json"
    $report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $file -Encoding utf8
    Write-Host "Report: $file"
    if (-not $isWindows -or -not [Environment]::Is64BitOperatingSystem) { throw 'The WPF baseline requires Windows x64.' }
    Write-Host 'Manual follow-up: run the WPF demo and post a redacted result on TEAM-03. This is not G1/G2/G3 evidence.'
}
finally { Pop-Location }
