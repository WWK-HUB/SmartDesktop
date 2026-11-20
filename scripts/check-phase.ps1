param([Parameter(Mandatory=$true)][int]$Phase,[switch]$CheckRemote,[string]$Repository='WWK-HUB/SmartDesktop',[string]$DelegatedReviewRecord='',[string]$MaintainerModeRecord='')
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$'){throw 'Use owner/repository.'}
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'delegated-review.ps1')
$delegatedRecord=$null
if($DelegatedReviewRecord){
    $recordPath=if([IO.Path]::IsPathRooted($DelegatedReviewRecord)){$DelegatedReviewRecord}else{Join-Path $root $DelegatedReviewRecord}
    $delegatedRecord=Get-Content -LiteralPath $recordPath -Raw -Encoding utf8|ConvertFrom-Json
    Assert-DelegatedReviewRecord $delegatedRecord $Phase $Repository
}
. (Join-Path $PSScriptRoot 'maintainer-mode.ps1')
$maintainerRecord=$null
if($MaintainerModeRecord){
    if($DelegatedReviewRecord){throw 'Pass either -DelegatedReviewRecord or -MaintainerModeRecord, not both.'}
    $maintainerPath=if([IO.Path]::IsPathRooted($MaintainerModeRecord)){$MaintainerModeRecord}else{Join-Path $root $MaintainerModeRecord}
    $maintainerRecord=Get-Content -LiteralPath $maintainerPath -Raw -Encoding utf8|ConvertFrom-Json
    Assert-MaintainerModeRecord $maintainerRecord $Phase $Repository
    Write-Host 'MODE: single-maintainer ledger accepted. Peer review is unavailable and is reported as a disclosed deviation, never as a passed review.'
}
& (Join-Path $PSScriptRoot 'validate-phase-plan.ps1')
$plan=Get-Content (Join-Path $root 'docs/phases/phase-plan.json') -Raw -Encoding utf8|ConvertFrom-Json
$entry=$plan.phases|Where-Object number -eq $Phase
if($null -eq $entry){throw 'Unknown phase.'}
if($null -ne $maintainerRecord){
    foreach($closure in @($maintainerRecord.taskClosures)){
        if(@($entry.requiredIssueIds) -cnotcontains $closure.taskId){throw "Single-maintainer ledger names a task outside phase $Phase : $($closure.taskId)"}
    }
}
$map=Get-Content (Join-Path $root 'docs/tasks/github-issues.json') -Raw -Encoding utf8|ConvertFrom-Json
foreach($role in @('A','B','C','D')){Write-Host "$role : $(@($entry.roles.$role) -join ', ')"}
if(-not $CheckRemote){Write-Host 'Plan preview only. -CheckRemote checks GitHub tasks, merged role PRs, other-person approval and main CI; it changes no state.';return}
function Read-GitHub([string[]]$CommandArgs){
    $value=& gh @CommandArgs
    if($LASTEXITCODE -ne 0){throw 'GitHub read failed.'}
    $parsed=($value|Out-String)|ConvertFrom-Json
    foreach($item in $parsed){Write-Output $item}
}
$problems=@()
$baselines=@()
$prs=@(Read-GitHub @('pr','list','--repo',$Repository,'--state','all','--limit','500','--json','number,url,state,headRefName,baseRefName'))
foreach($role in @('A','B','C','D')){
    $ids=@($entry.roles.$role);if($ids.Count -eq 0){continue}
    $branch='phase/'+$Phase.ToString('00')+'-'+$role.ToLowerInvariant()
    $found=@($prs|Where-Object {$_.headRefName -eq $branch -and $_.baseRefName -eq 'main' -and $_.state -eq 'MERGED'})
    if($found.Count -ne 1){$problems+="Missing/ambiguous merged role PR: $branch";continue}
    $pr=Read-GitHub @('pr','view',[string]$found[0].number,'--repo',$Repository,'--json','number,url,body,author,headRefOid,mergeCommit,files,statusCheckRollup')
    $baseMatch=[regex]::Match($pr.body,'(?im)^Phase-Base:\s*([0-9a-f]{40})\s*$')
    if(-not $baseMatch.Success){$problems+="Missing Phase-Base full SHA: PR#$($pr.number)"}
    else{
        $baseSha=$baseMatch.Groups[1].Value; $baselines+=$baseSha
        $relation=Read-GitHub @('api',"repos/$Repository/compare/$baseSha...$($pr.headRefOid)")
        if($relation.status -notin @('ahead','identical')){$problems+="PR does not descend from announced phase baseline: #$($pr.number)"}
    }
    $reviews=@(Read-GitHub @('api',"repos/$Repository/pulls/$($pr.number)/reviews?per_page=100"))
    $decisions=@($reviews|Where-Object {$_.state -in @('APPROVED','CHANGES_REQUESTED','DISMISSED')}|Group-Object {$_.user.login}|ForEach-Object {$_.Group|Sort-Object submitted_at|Select-Object -Last 1})
    $approvals=@($decisions|Where-Object {$_.state -eq 'APPROVED' -and $_.commit_id -eq $pr.headRefOid -and $_.user.login -ne $pr.author.login -and $_.user.login -notmatch '\[bot\]$'})
    $hasDelegatedReview=Test-DelegatedReviewEvidence $delegatedRecord $role $pr.number $pr.headRefOid $reviews
    $hasMaintainerReview=$null -ne $maintainerRecord
    if($approvals.Count -eq 0 -and -not $hasDelegatedReview -and -not $hasMaintainerReview){$problems+="No recorded other-person approval or matching explicit delegated review: PR#$($pr.number)"}
    if($hasDelegatedReview){Write-Host "REVIEW: PR#$($pr.number) has explicitly delegated Agent review at this head; not human signoff."}
    if($hasMaintainerReview -and $approvals.Count -eq 0){Write-Host "DEVIATION: PR#$($pr.number) has no other-person approval because the review roles are unavailable; recorded in the single-maintainer ledger, not signed as a peer review."}
    if(@($decisions|Where-Object state -eq 'CHANGES_REQUESTED').Count -gt 0){$problems+="Outstanding change request: PR#$($pr.number)"}
    if(@($pr.statusCheckRollup).Count -eq 0){$problems+="No CI checks: PR#$($pr.number)"}
    foreach($check in $pr.statusCheckRollup){
        if($check.PSObject.Properties.Name -contains 'conclusion'){
            if($check.status -ne 'COMPLETED' -or $check.conclusion -ne 'SUCCESS'){$problems+="CI not successful: PR#$($pr.number)"}
        }
        elseif($check.PSObject.Properties.Name -contains 'state'){if($check.state -ne 'SUCCESS'){$problems+="Status not successful: PR#$($pr.number)"}}
        else{$problems+="Unknown CI status: PR#$($pr.number)"}
    }
    if($Phase -eq 1){
        foreach($file in $pr.files){
            $allowed=$false
            foreach($prefix in $plan.phase1WritePaths.$role){if($file.path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){$allowed=$true}}
            if($file.path -match '\.(csproj|sln)$' -or $file.path -like '*packages.lock.json'){$allowed=$false}
            if(-not $allowed){$problems+="Outside phase-one role scope: PR#$($pr.number) $($file.path)"}
        }
    }
    foreach($id in $ids){
        $record=@($map|Where-Object id -eq $id)
        if($record.Count -ne 1){$problems+="Missing mapping: $id";continue}
        $issue=Read-GitHub @('api',"repos/$Repository/issues/$($record[0].number)")
        if($issue.state -ne 'closed'){$problems+="Task still open: $id #$($issue.number)"}
        if($pr.body -notmatch ('(?i)(Closes|Fixes|Resolves)\s+#'+$issue.number+'\b')){
            if(Test-MaintainerTaskClosure $maintainerRecord $id $issue.number $pr.number){Write-Host "DEVIATION: $id #$($issue.number) is linked to PR#$($pr.number) by the single-maintainer ledger, not by a closure line, because the merged PR deliberately said Refs."}
            else{$problems+="Task not linked by closure line: $id PR#$($pr.number)"}
        }
    }
}
if(@($baselines|Select-Object -Unique).Count -gt 1){$problems+='Roles used different phase baselines.'}
$main=Read-GitHub @('api',"repos/$Repository/commits/main")
$runs=@(Read-GitHub @('run','list','--repo',$Repository,'--branch','main','--limit','30','--json','headSha,status,conclusion,workflowName'))
$successful=@($runs|Where-Object {$_.headSha -eq $main.sha -and $_.workflowName -eq 'Baseline CI' -and $_.status -eq 'completed' -and $_.conclusion -eq 'success'})
if($successful.Count -eq 0){$problems+='Latest merged main has no successful Baseline CI.'}
if($problems.Count){$problems|ForEach-Object {Write-Host "WAIT: $_"};throw 'Phase gate not passed. Do not advance currentPhase.'}
if($null -ne $maintainerRecord){
    Write-Host "PASS: phase $Phase GitHub gates in single-maintainer mode. Role PRs merged, task links resolved, issues closed and latest main CI green. Review and task-link deviations are listed above. Windows gate evidence requires a separate check."
}else{
    Write-Host "PASS: phase $Phase role PRs reviewed/merged, task links closed and merged main CI green. Review basis may be explicit delegation, never a substitute for real Windows gates. Leader must still verify actual evidence before advancing the plan."
}
