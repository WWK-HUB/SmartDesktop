param([Parameter(Mandatory=$true)][ValidateSet('A','B','C','D')][string]$Role,
      [Parameter(Mandatory=$true)][int]$Phase,
      [Parameter(Mandatory=$true)][string]$BaseCommit,
      [switch]$Offline)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot 'validate-phase-plan.ps1')
$plan=Get-Content (Join-Path $root 'docs/phases/phase-plan.json') -Raw -Encoding utf8|ConvertFrom-Json
if($Phase -ne $plan.currentPhase){throw 'This phase is not open. The leader advances currentPhase only after the previous phase gate passes.'}
$entry=$plan.phases|Where-Object number -eq $Phase
$ids=@($entry.roles.$Role)
if($ids.Count -eq 0){throw 'No implementation issue for this role in this phase; review/support only.'}
if($BaseCommit -notmatch '^[a-fA-F0-9]{7,40}$'){throw 'Use the same main commit SHA announced by the leader, not a branch name.'}
Push-Location $root
try{
    if(git status --porcelain){throw 'Working tree is not clean; preserve and coordinate existing work first.'}
    if(-not $Offline){git fetch origin; if($LASTEXITCODE -ne 0){throw 'Fetch failed.'}}
    $resolved=(& git rev-parse ($BaseCommit+'^{commit}')|Out-String).Trim()
    if($LASTEXITCODE -ne 0){throw 'Base commit unavailable.'}
    git merge-base --is-ancestor $resolved origin/main
    if($LASTEXITCODE -ne 0){throw 'Base commit is not part of origin/main.'}
    $branch='phase/'+$Phase.ToString('00')+'-'+$Role.ToLowerInvariant()
    git switch -c $branch $resolved
    if($LASTEXITCODE -ne 0){throw 'Cannot create phase branch; inspect existing work before retrying.'}
    $dir=Join-Path $root 'artifacts/phase-context'
    [System.IO.Directory]::CreateDirectory($dir)|Out-Null
    @{phase=$Phase;role=$Role;baseCommit=$resolved;branch=$branch;issues=$ids}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $dir ($branch.Replace('/','-')+'.json')) -Encoding utf8
    Write-Host "Ready $branch from $resolved. Complete in order: $($ids -join ', '). One role-phase PR; do not start the next phase."
}
finally{Pop-Location}
