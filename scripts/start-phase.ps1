param([Parameter(Mandatory=$true)][ValidateSet('A','B','C','D')][string]$Role,
      [Parameter(Mandatory=$true)][int]$Phase,
      [string]$BaseCommit,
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
if($BaseCommit -and $BaseCommit -notmatch '^[a-fA-F0-9]{7,40}$'){throw 'BaseCommit override must be a commit SHA.'}
Push-Location $root
try{
    if(git status --porcelain){throw 'Working tree is not clean; preserve and coordinate existing work first.'}
    if(-not $Offline){git fetch origin; if($LASTEXITCODE -ne 0){throw 'Fetch failed.'}}
    $baseRef=if($BaseCommit){$BaseCommit}else{'origin/main'}
    $resolved=(& git rev-parse ($baseRef+'^{commit}')|Out-String).Trim()
    if($LASTEXITCODE -ne 0){throw 'Base commit unavailable.'}
    git merge-base --is-ancestor $resolved origin/main
    if($LASTEXITCODE -ne 0){throw 'Base commit is not part of origin/main.'}
    $remotePlan=(& git show ($resolved+':docs/phases/phase-plan.json')|Out-String)|ConvertFrom-Json
    if($LASTEXITCODE -ne 0 -or $remotePlan.currentPhase -ne $Phase -or ($remotePlan|ConvertTo-Json -Depth 30 -Compress) -ne ($plan|ConvertTo-Json -Depth 30 -Compress)){
        throw 'Local phase plan differs from the selected main baseline. Update main and read the current plan before starting.'
    }
    $branch='phase/'+$Phase.ToString('00')+'-'+$Role.ToLowerInvariant()
    git switch -c $branch $resolved
    if($LASTEXITCODE -ne 0){throw 'Cannot create phase branch; inspect existing work before retrying.'}
    $dir=Join-Path $root 'artifacts/phase-context'
    [System.IO.Directory]::CreateDirectory($dir)|Out-Null
    @{phase=$Phase;role=$Role;baseCommit=$resolved;branch=$branch;issues=$ids}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $dir ($branch.Replace('/','-')+'.json')) -Encoding utf8
    $mapping=Get-Content (Join-Path $root 'docs/tasks/github-issues.json') -Raw -Encoding utf8|ConvertFrom-Json
    $closeLines=@($ids|ForEach-Object {
        $id=$_;$record=@($mapping|Where-Object id -eq $id)
        if($record.Count -ne 1){throw "Issue mapping missing or ambiguous: $id"}
        'Closes #'+$record[0].number
    })
    $prFile=Join-Path $dir ($branch.Replace('/','-')+'-pr.md')
    $body=@("角色：$Role", "阶段：$Phase", "Phase-Base: $resolved", '', '本阶段任务：'+($ids -join ', '), '')+$closeLines+@('', '实现行为：待填写', '验证命令与真实结果：待填写', '未完成与限制：待填写', "交接记录：docs/handoffs/phase-$($Phase.ToString('00'))-$Role.md", '', '请对应角色审查最终提交；不代填审查结论。')
    $body -join "`r`n"|Set-Content -LiteralPath $prFile -Encoding utf8
    Write-Host "Ready $branch. Complete in order: $($ids -join ', ')."
    Write-Host "PR description generated: $prFile . Fill in results and copy it into the GitHub PR; keep the generated baseline line."
    Write-Host 'Tell the leader your branch is ready. Start merging only after all implementation roles have created their phase branches.'
}
finally{Pop-Location}
