[CmdletBinding()]
param(
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+-rc\.[1-9][0-9]*$')]
    [string]$CandidateVersion = '0.1.0-rc.1',
    [string]$ArtifactsRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts'),
    [string]$RestoreSource
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent

function Invoke-CheckedNative([string]$Program, [string[]]$CommandArgs) {
    & $Program @CommandArgs
    if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}

Push-Location $repo
try {
    $revision = Invoke-CheckedNative git @('rev-parse', '--verify', 'HEAD')
    $sdkVersion = Invoke-CheckedNative dotnet @('--version')
    $name = "SmartDesktop-$CandidateVersion-win-x64-$($revision.Substring(0, 12))"
    $artifactRoot = [System.IO.Path]::GetFullPath($ArtifactsRoot)
    $destination = Join-Path $artifactRoot $name
    if (Test-Path -LiteralPath $destination) { throw "Candidate already exists at $destination." }

    # The regular dependency lockfiles describe a build without a runtime identifier.
    # Restore win-x64 in a Git snapshot so NuGet cannot rewrite the checkout's lockfiles.
    $work = Join-Path $artifactRoot ('.work-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null
    $sourceArchive = Join-Path $work 'source.zip'
    $source = Join-Path $work 'src-snapshot'
    $output = Join-Path $work $name
    $app = Join-Path $output 'app'
    Invoke-CheckedNative git @('archive', '--format=zip', "--output=$sourceArchive", $revision)
    Expand-Archive -LiteralPath $sourceArchive -DestinationPath $source

    $publishArgs = @(
        'publish', 'src/SmartDesktop.App/SmartDesktop.App.csproj', '-c', 'Release',
        '-r', 'win-x64', '--self-contained', 'true', '-p:RestoreLockedMode=false',
        '-p:DebugType=None', '-p:DebugSymbols=false', "-p:SourceRevisionId=$revision",
        "-p:InformationalVersion=$CandidateVersion+$revision",
        '-p:IncludeSourceRevisionInInformationalVersion=false', '-o', $app
    )
    if ($RestoreSource) {
        $publishArgs += @('--source', $RestoreSource)
    }
    Push-Location $source
    try { Invoke-CheckedNative dotnet $publishArgs | Out-Host }
    finally { Pop-Location }

    foreach ($file in @('SmartDesktop.App.exe', 'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'PresentationFramework.dll')) {
        if (!(Test-Path -LiteralPath (Join-Path $app $file) -PathType Leaf)) {
            throw "Publish is missing $file."
        }
    }
    $runtime = Get-Content -LiteralPath (Join-Path $app 'SmartDesktop.App.runtimeconfig.json') -Raw | ConvertFrom-Json
    $frameworks = @($runtime.runtimeOptions.includedFrameworks)
    foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')) {
        if ($framework -notin $frameworks.name) { throw "Publish did not include $framework." }
    }

    $trialGuide = Join-Path $source 'docs/TRIAL_GUIDE.txt'
    if (Test-Path -LiteralPath $trialGuide -PathType Leaf) {
        Copy-Item -LiteralPath $trialGuide -Destination (Join-Path $app 'README-试用.txt')
    }

    $packageFiles = @(Get-ChildItem -LiteralPath $app -Recurse -File | Sort-Object FullName | ForEach-Object {
        [ordered]@{
            path = [IO.Path]::GetRelativePath($app, $_.FullName).Replace('\', '/')
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        }
    })
    [ordered]@{ product = 'SmartDesktop'; version = 1; files = $packageFiles } | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath (Join-Path $app 'smartdesktop-package.json') -Encoding utf8

    $archiveName = "$name.zip"
    $archive = Join-Path $output $archiveName
    Compress-Archive -Path (Join-Path $app '*') -DestinationPath $archive
    $metadata = [ordered]@{
        candidate = $CandidateVersion
        sourceCommit = $revision
        builtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        sdk = $sdkVersion
        configuration = 'Release'
        runtimeIdentifier = 'win-x64'
        selfContained = $true
        defaultMode = 'Native'
        includedFrameworks = $frameworks
        archive = $archiveName
        archiveBytes = (Get-Item -LiteralPath $archive).Length
        archiveSha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
        unpackedBytes = (Get-ChildItem -LiteralPath $app -Recurse -File | Measure-Object Length -Sum).Sum
        executableSha256 = (Get-FileHash -LiteralPath (Join-Path $app 'SmartDesktop.App.exe') -Algorithm SHA256).Hash
    }
    $metadata | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'build-info.json') -Encoding utf8
    Get-ChildItem -LiteralPath $output -Recurse -File | Sort-Object FullName | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash,
            [System.IO.Path]::GetRelativePath($output, $_.FullName).Replace('\', '/')
    } | Set-Content -LiteralPath (Join-Path $output 'sha256-manifest.txt') -Encoding utf8
    [System.IO.Directory]::Move($output, $destination)
    Write-Output $destination
}
finally {
    Pop-Location
    if ($null -ne (Get-Variable -Name work -ValueOnly -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath $work)) {
        # Delete only the per-run staging directory created under the selected artifact root.
        $resolvedWork = (Resolve-Path -LiteralPath $work).ProviderPath
        if ($resolvedWork -eq $work -and (Split-Path $resolvedWork -Parent) -eq $artifactRoot) {
            Remove-Item -LiteralPath $resolvedWork -Recurse -Force
        }
    }
}
