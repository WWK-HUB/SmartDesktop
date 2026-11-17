$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'delegated-review.ps1')
$source=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../docs/reviews/phase-01-20261110.json') -Raw -Encoding utf8
$record=$source|ConvertFrom-Json
Assert-DelegatedReviewRecord $record 1 'WWK-HUB/SmartDesktop'
$entry=$record.entries[0]
$review=[pscustomobject]@{id=$entry.reviewId;commit_id=$entry.headSha;user=[pscustomobject]@{login=$entry.reviewLogin};state='COMMENTED';body='授权 Agent 审查结论：代码检查通过；这不是成员真人签署。'}
if(-not (Test-DelegatedReviewEvidence $record 'A' 58 $entry.headSha @($review))){throw 'Matching delegated review was rejected.'}
if(Test-DelegatedReviewEvidence $null 'A' 58 $entry.headSha @($review)){throw 'Default mode accepted delegation.'}
if(Test-DelegatedReviewEvidence $record 'A' 58 ('f'*40) @($review)){throw 'Stale head accepted.'}
if(Test-DelegatedReviewEvidence $record 'C' 58 $entry.headSha @($review)){throw 'Wrong role accepted.'}
if(Test-DelegatedReviewEvidence $record 'A' 99 $entry.headSha @($review)){throw 'Wrong PR accepted.'}
if(Test-DelegatedReviewEvidence $record 'B' 61 $record.entries[1].headSha @($review)){throw 'Blocked entry accepted.'}
foreach($mutation in @('reviewId','login','state','body','commit')){
    $changed=$review|ConvertTo-Json -Depth 8|ConvertFrom-Json
    switch($mutation){
        'reviewId' {$changed.id=1}
        'login' {$changed.user.login='different-user'}
        'state' {$changed.state='CHANGES_REQUESTED'}
        'body' {$changed.body='No approval.'}
        'commit' {$changed.commit_id='f'*40}
    }
    if(Test-DelegatedReviewEvidence $record 'A' 58 $entry.headSha @($changed)){throw "Invalid review accepted: $mutation"}
}
foreach($mutation in @('phase','repository','humanSignoff','authorization','duplicate')){
    $changed=$source|ConvertFrom-Json
    switch($mutation){
        'phase' {$changed.phase=2}
        'repository' {$changed.repository='other/repository'}
        'humanSignoff' {$changed.authorization.humanSignoff=$true}
        'authorization' {$changed.authorization.quote='not authorized'}
        'duplicate' {$changed.entries[1].role='A'}
    }
    $rejected=$false
    try{Assert-DelegatedReviewRecord $changed 1 'WWK-HUB/SmartDesktop'}catch{$rejected=$true}
    if(-not $rejected){throw "Invalid authorization accepted: $mutation"}
}
Write-Host 'PASS: explicit phase-one delegation matches only its exact PR/head/review; stale, missing, blocked and invalid evidence rejected.'

$phaseTwo = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../docs/reviews/phase-02-20261117.json') -Raw -Encoding utf8 | ConvertFrom-Json
Assert-DelegatedReviewRecord $phaseTwo 2 'WWK-HUB/SmartDesktop'
$rejected = $false
try { Assert-DelegatedReviewRecord $record 2 'WWK-HUB/SmartDesktop' } catch { $rejected = $true }
if(-not $rejected){throw 'Phase-one authorization carried over to phase two.'}
Write-Host 'PASS: phase-two delegation requires its own explicit authorization.'
