$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    & dotnet restore src/SmartDesktop.App --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet run --project src/SmartDesktop.App -c Release --no-restore -- --mock
    if ($LASTEXITCODE -ne 0) { throw 'Demo failed.' }
}
finally { Pop-Location }
