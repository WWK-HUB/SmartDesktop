$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'maintainer-mode.ps1')
$source=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../docs/deviations/phase-04-maintainer-20261120.json') -Raw -Encoding utf8
$record=$source|ConvertFrom-Json
Assert-MaintainerModeRecord $record 4 'WWK-HUB/SmartDesktop'
if(-not (Test-MaintainerTaskClosure $record 'A-11' 38 84)){throw 'Recorded deviation closure was not recognised.'}
if(Test-MaintainerTaskClosure $record 'A-11' 38 85){throw 'Closure accepted a PR it does not name.'}
if(Test-MaintainerTaskClosure $record 'A-10' 25 84){throw 'Closure accepted a task it does not name.'}
if(Test-MaintainerTaskClosure $null 'A-11' 38 84){throw 'Default mode accepted maintainer closure.'}
if(Test-MaintainerTaskClosure $record 'A-11' 39 84){throw 'Closure accepted a mismatched issue number.'}
Write-Host 'PASS: single-maintainer ledger links exactly the task, issue and PR it names and nothing else.'

$permanentlyUnmet=@($record.deviations|Where-Object status -eq 'permanently-unmet')
if($permanentlyUnmet.Count -lt 2){throw 'The takeover record must keep the unreachable criteria recorded as permanently unmet, not as met.'}
if(@($permanentlyUnmet|Where-Object {$_.evidence -match 'APPROVED|approved'}).Count -ne 0){throw 'A permanently unmet entry claims an approval it does not have.'}
Write-Host 'PASS: unreachable criteria stay permanently unmet instead of being reworded as passed.'

foreach($mutation in @('quote','date','humanSignoff','roles','mode','phase','repository')){
    $changed=$source|ConvertFrom-Json
    switch($mutation){
        'quote' {$changed.authorization.quote='someone told me to finish it'}
        'date' {$changed.authorization.date='2026-11-19'}
        'humanSignoff' {$changed.authorization.humanSignoff=$true}
        'roles' {$changed.authorization.unavailableReviewRoles=@()}
        'mode' {$changed.mode='delegated'}
        'phase' {$changed.phase=3}
        'repository' {$changed.repository='other/repository'}
    }
    $rejected=$false
    try{Assert-MaintainerModeRecord $changed 4 'WWK-HUB/SmartDesktop'}catch{$rejected=$true}
    if(-not $rejected){throw "Invalid authorization accepted: $mutation"}
}
Write-Host 'PASS: takeover authorization matches only its own quote, date, phase and repository.'

foreach($mutation in @('duplicateRole','noClosures','orphanClosure','duplicateClosure','danglingDeviation','badStatus','emptyCriterion','emptyEvidence','emptyLimitations')){
    $changed=$source|ConvertFrom-Json
    switch($mutation){
        'duplicateRole' {$changed.authorization.unavailableReviewRoles=@('B','C','D','B')}
        'noClosures' {$changed.taskClosures=@()}
        'orphanClosure' {$changed.taskClosures[0].taskId='A-12'}
        'duplicateClosure' {$changed.taskClosures += $changed.taskClosures[0]}
        'danglingDeviation' {$changed.taskClosures[0].issueNumber=39}
        'badStatus' {$changed.deviations[0].status='waived'}
        'emptyCriterion' {$changed.deviations[0].criterion='   '}
        'emptyEvidence' {$changed.deviations[1].evidence=''}
        'emptyLimitations' {$changed.limitations=@()}
    }
    $rejected=$false
    try{Assert-MaintainerModeRecord $changed 4 'WWK-HUB/SmartDesktop'}catch{$rejected=$true}
    if(-not $rejected){throw "Malformed ledger accepted: $mutation"}
}
Write-Host 'PASS: malformed ledgers are rejected instead of silently narrowing what the takeover covers.'

$otherPhase=$source|ConvertFrom-Json
$otherPhase.phase=3
$rejected=$false
try{Assert-MaintainerModeRecord $otherPhase 4 'WWK-HUB/SmartDesktop'}catch{$rejected=$true}
if(-not $rejected){throw 'Phase-four takeover record satisfied a different phase.'}
Write-Host 'PASS: the takeover record is bound to phase four and does not carry over.'
