# Explicit, opt-in review evidence. Default phase checks still require other-person approval.
function Assert-DelegatedReviewRecord($Record,[int]$Phase,[string]$Repository){
    if($null -eq $Record -or $Record.schemaVersion -ne 1 -or $Record.phase -ne 1 -or $Phase -ne 1 -or
        $Record.repository -ne $Repository -or $Record.authorization.kind -ne 'explicit-user-delegation' -or
        $Record.authorization.scope -ne 'phase-one-existing-pr-review-and-fix' -or
        $Record.authorization.date -ne '2026-11-10' -or $Record.authorization.quote -ne '全部交给你审查和修复' -or
        $Record.authorization.reviewer -ne 'Codex Agent' -or $Record.authorization.humanSignoff -isnot [bool] -or
        $Record.authorization.humanSignoff){throw 'Invalid or out-of-scope delegated Agent review record.'}
    $entries=@($Record.entries)
    if($entries.Count -ne 4 -or @($entries.role|Select-Object -Unique).Count -ne 4){throw 'Expected four unique phase-one roles.'}
    foreach($entry in $entries){
        if($entry.role -cnotin @('A','B','C','D') -or $entry.prNumber -le 0 -or
            $entry.headSha -cnotmatch '^[a-f0-9]{40}$' -or $entry.reviewId -le 0 -or
            $entry.reviewLogin -notmatch '^[A-Za-z0-9-]+$' -or $entry.decision -cnotin @('accepted','blocked')){
            throw 'Invalid delegated review entry.'
        }
    }
}

function Test-DelegatedReviewEvidence($Record,[string]$Role,[int]$PrNumber,[string]$HeadSha,[object[]]$Reviews){
    if($null -eq $Record){return $false}
    $entry=@($Record.entries|Where-Object {$_.role -ceq $Role -and $_.prNumber -eq $PrNumber -and
        $_.headSha -ceq $HeadSha -and $_.decision -ceq 'accepted'})
    if($entry.Count -ne 1){return $false}
    $matches=@($Reviews|Where-Object {$_.id -eq $entry[0].reviewId -and $_.commit_id -ceq $HeadSha -and
        $_.user.login -ceq $entry[0].reviewLogin -and $_.state -ceq 'COMMENTED' -and
        $_.body.Contains('授权 Agent 审查结论：代码检查通过')})
    return $matches.Count -eq 1
}
