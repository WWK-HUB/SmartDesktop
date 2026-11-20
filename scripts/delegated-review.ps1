# Explicit, opt-in review evidence. Default phase checks still require other-person approval.
function Assert-DelegatedReviewRecord($Record,[int]$Phase,[string]$Repository){
    $authorizationByPhase = @{
        1 = @{ Scope = 'phase-one-existing-pr-review-and-fix'; Date = '2026-11-10'; Quote = '全部交给你审查和修复'; Roles = @('A','B','C','D') }
        2 = @{ Scope = 'phase-two-existing-pr-review-and-fix'; Date = '2026-11-17'; Quote = '现在给你最高权限，由你全权负责。审查四个PR，修复存在的问题，然后合并'; Roles = @('A','B','C','D') }
        4 = @{ Scope = 'phase-four-integration-and-gate-evidence-review'; Date = '2026-11-20'; Quote = '你授权我给第4阶段补委托审查记录'; Roles = @('A') }
    }
    $expected = $authorizationByPhase[$Phase]
    if($null -eq $expected -or $null -eq $Record -or $Record.schemaVersion -ne 1 -or $Record.phase -ne $Phase -or
        $Repository -cne 'WWK-HUB/SmartDesktop' -or $Record.repository -cne $Repository -or
        $Record.authorization.kind -cne 'explicit-user-delegation' -or
        $Record.authorization.scope -cne $expected.Scope -or $Record.authorization.date -cne $expected.Date -or
        $Record.authorization.quote -cne $expected.Quote -or $Record.authorization.reviewer -cne 'Codex Agent' -or
        $Record.authorization.humanSignoff -isnot [bool] -or $Record.authorization.humanSignoff){
        throw 'Invalid or out-of-scope delegated Agent review record.'
    }
    $entries=@($Record.entries)
    $expectedRoles=@($expected.Roles)
    if($entries.Count -ne $expectedRoles.Count -or
        @($entries.role|Select-Object -Unique).Count -ne $expectedRoles.Count -or
        @($entries.role|Where-Object {$expectedRoles -cnotcontains $_}).Count -ne 0){
        throw 'Delegated review entries do not match the roles planned for this phase.'
    }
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
