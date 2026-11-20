# Explicit, opt-in single-maintainer evidence. The default phase check still requires other-person approval.
# This mode is used only when the members who would review can no longer take part. It records that fact and
# the resulting deviations; it never presents a self-review as a peer review and never waives CI, baselines,
# scope or the real Windows gates.
function Get-MaintainerAuthorization([int]$Phase) {
    $authorizationByPhase = @{
        4 = @{ Date = '2026-11-20'; Quote = '其他成员因不可抗力因素，无法继续推进项目，接下来由我这个组长全权推进项目，请你修改工作规则，说明原因，并继续推进，我全权交付给你推进' }
    }
    return $authorizationByPhase[$Phase]
}

function Assert-MaintainerModeRecord($Record, [int]$Phase, [string]$Repository) {
    $expected = Get-MaintainerAuthorization $Phase
    if ($null -eq $expected -or $null -eq $Record -or $Record.schemaVersion -ne 1 -or
        $Record.mode -cne 'single-maintainer' -or $Record.phase -ne $Phase -or
        $Repository -cne 'WWK-HUB/SmartDesktop' -or $Record.repository -cne $Repository -or
        $Record.authorization.kind -cne 'leader-takeover' -or
        $Record.authorization.date -cne $expected.Date -or $Record.authorization.quote -cne $expected.Quote -or
        $Record.authorization.agent -cne 'Codex Agent' -or
        $Record.authorization.humanSignoff -isnot [bool] -or $Record.authorization.humanSignoff) {
        throw 'Invalid or out-of-scope single-maintainer record.'
    }
    $unavailable = @($Record.authorization.unavailableReviewRoles)
    if ($unavailable.Count -eq 0) { throw 'Single-maintainer record must name the review roles that became unavailable.' }
    foreach ($role in $unavailable) {
        if ($role -cnotin @('A', 'B', 'C', 'D')) { throw 'Single-maintainer record names an unknown review role.' }
    }
    if (@($unavailable | Select-Object -Unique).Count -ne $unavailable.Count) { throw 'Single-maintainer record repeats a review role.' }

    $closures = @($Record.taskClosures)
    if ($closures.Count -eq 0) { throw 'Single-maintainer record must state which tasks it links without a PR closure line.' }
    $seen = @{}
    foreach ($closure in $closures) {
        if ($closure.taskId -cnotmatch '^[A-Z]+-\d{2}$' -or $closure.issueNumber -le 0 -or $closure.prNumber -le 0 -or
            $closure.basis -cne 'recorded-deviation') {
            throw 'Invalid single-maintainer task closure.'
        }
        if ($seen.ContainsKey($closure.taskId)) { throw 'Duplicate single-maintainer task closure.' }
        $seen[$closure.taskId] = $true
    }

    $deviationKeys = @{}
    $deviations = @($Record.deviations)
    if ($deviations.Count -eq 0) { throw 'Single-maintainer record must carry a deviation entry per task it links.' }
    foreach ($deviation in $deviations) {
        if ($deviation.taskId -cnotmatch '^[A-Z]+-\d{2}$' -or $deviation.issueNumber -le 0 -or
            $deviation.status -cnotin @('met-by-single-maintainer', 'permanently-unmet') -or
            [string]::IsNullOrWhiteSpace($deviation.criterion) -or
            [string]::IsNullOrWhiteSpace($deviation.reason) -or
            [string]::IsNullOrWhiteSpace($deviation.evidence)) {
            throw 'Invalid single-maintainer deviation entry.'
        }
        $deviationKeys[$deviation.taskId + '#' + $deviation.issueNumber] = $true
    }
    foreach ($closure in $closures) {
        if (-not $deviationKeys.ContainsKey($closure.taskId + '#' + $closure.issueNumber)) {
            throw 'Every single-maintainer task closure needs a matching deviation entry.'
        }
    }
    if (@($Record.limitations | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }).Count -eq 0) {
        throw 'Single-maintainer record must state its limitations.'
    }
}

function Test-MaintainerTaskClosure($Record, [string]$TaskId, [int]$IssueNumber, [int]$PrNumber) {
    if ($null -eq $Record) { return $false }
    $closure = @($Record.taskClosures | Where-Object {
            $_.taskId -ceq $TaskId -and $_.issueNumber -eq $IssueNumber -and
            $_.prNumber -eq $PrNumber -and $_.basis -ceq 'recorded-deviation'
        })
    return $closure.Count -eq 1
}
