param([string]$Repository = 'WWK-HUB/SmartDesktop', [switch]$Apply)
$ErrorActionPreference = 'Stop'
# Compatibility entry point. Default is a dry run; explicit -Apply writes GitHub.
& (Join-Path $PSScriptRoot 'sync-backlog.ps1') -Repository $Repository -Apply:$Apply
