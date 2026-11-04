param([string]$Repository = 'WWK-HUB/SmartDesktop', [switch]$Apply)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') { throw 'Use owner/repository.' }
$root = Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot 'validate-backlog.ps1')
function Invoke-GitHub([string[]]$CommandArgs) {
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { $output = & gh @CommandArgs 2>&1; $code = $LASTEXITCODE }
    finally { $ErrorActionPreference = $old }
    if ($code -ne 0) { throw "GitHub command failed: $($output | Out-String)" }
    return ($output | Out-String).Trim()
}
function Json-Api([string]$Path, [string]$Method, $Payload) {
    $file = [System.IO.Path]::GetTempFileName()
    try {
        [System.IO.File]::WriteAllText($file, ($Payload | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
        return ((Invoke-GitHub @('api', $Path, '--method', $Method, '--input', $file)) | ConvertFrom-Json)
    }
    finally { Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue }
}
function Read-Issues {
    for ($page = 1; $page -le 20; $page++) {
        $items = (Invoke-GitHub @('api', "repos/$Repository/issues?state=all&per_page=100&page=$page")) | ConvertFrom-Json
        foreach ($item in $items) {
            if ($item.PSObject.Properties.Name -notcontains 'pull_request') { Write-Output $item }
        }
        if (@($items).Count -lt 100) { return }
    }
    throw 'Issue pagination limit reached.'
}
function Find-TaskIssue($Task, $Issues) {
    $found = @($Issues | Where-Object { $_.title.StartsWith('[' + $Task.id + '] ', [StringComparison]::Ordinal) })
    if ($found.Count -gt 1) { throw "Duplicate issue for $($Task.id)." }
    if ($found.Count -eq 1) { return $found[0] }
    return $null
}
$tasks = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/task-cards.json') -Raw -Encoding utf8 | ConvertFrom-Json
$meta = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/backlog-meta.json') -Raw -Encoding utf8 | ConvertFrom-Json
$template = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/ISSUE_BODY_TEMPLATE.md') -Raw -Encoding utf8
$issues = @(Read-Issues)
$map = @{}
foreach ($task in $tasks) { $found = Find-TaskIssue $task $issues; if ($null -ne $found) { $map[$task.id] = $found } }
Write-Host "Backlog plan: $($tasks.Count) tasks; $($map.Count) existing; $($tasks.Count - $map.Count) new."
if (-not $Apply) { Write-Host 'Dry run only. Use -Apply to create/update issues and milestones.'; return }
$artifactDir = Join-Path $root 'artifacts/backlog-sync'
[System.IO.Directory]::CreateDirectory($artifactDir) | Out-Null
[System.IO.File]::WriteAllText((Join-Path $artifactDir ('before-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '.json')),
    ($issues | ConvertTo-Json -Depth 30), [System.Text.UTF8Encoding]::new($false))
$milestones = (Invoke-GitHub @('api', "repos/$Repository/milestones?state=all&per_page=100")) | ConvertFrom-Json
$milestoneNumbers = @{}
for ($i = 0; $i -lt $meta.milestones.Count; $i++) {
    $title = $meta.milestones[$i]
    $known = @($milestones | Where-Object { $_.title -eq $title })
    $description = if ($i -eq 5) { 'Product acceptance gate. All required P0+P1 functions, quality and package evidence must pass before course delivery.' }
        elseif ($i -eq 6) { 'Course documents, demonstration and final handover only after ACC-01.' }
        elseif ($i -eq 7) { 'Optional P2 AI extension; not a dependency of mandatory product or course acceptance.' }
        else { 'Complete-product work breakdown. See task dependencies and docs/PLAN.md. No invented due dates.' }
    if ($known.Count -eq 1) { $milestoneNumbers[$title] = [int]$known[0].number; continue }
    if ($known.Count -gt 1) { throw "Duplicate milestone: $title" }
    if ($i -lt 5) {
        $number = $i + 1
        $result = Json-Api "repos/$Repository/milestones/$number" 'PATCH' @{ title = $title; description = $description }
    }
    else { $result = Json-Api "repos/$Repository/milestones" 'POST' @{ title = $title; description = $description; state = 'open' } }
    $milestoneNumbers[$title] = [int]$result.number
}
foreach ($label in @('priority:P2','track:setup','track:product','track:course','track:optional-ai')) {
    $null = Invoke-GitHub @('label','create',$label,'--repo',$Repository,'--color','0052CC','--description','Backlog scope classification','--force')
}
function Body($Task) {
    $deps = @($Task.dependencies | ForEach-Object {
        if ($map.ContainsKey($_)) { "[$_]($($map[$_].html_url))" } else { "``$_``" }
    }) -join ', '
    $startNote = if ($Task.canStartWithMock) { '可先使用共同 Contracts/Mock 独立开发；最终完成仍须满足以上依赖和本卡真实验收，不把 Mock 当产品。' }
        else { '最终验证使用真实实现和候选产物；依赖未完成时只能准备测试/文档，不能关闭本卡或代填结果。' }
    $note = switch ($Task.track) {
        'product' { '本卡属于完整 P0+P1 产品必需工作，最终汇入 ACC-01。基础闭环或演示通过不能替代本卡。' }
        'course' { '本卡属于产品验收之后的交付/演示，ACC-01 未通过不得将课程材料完成当作项目完成。' }
        'optional-ai' { '本卡是设计明确的 P2 可选扩展，有具体分工但不阻塞完整 P0+P1 产品。任何真实外发/付费调用仍须已有明确授权。' }
        default { '本卡是人员、环境或课程条件准备；只由实际参与者补充真人信息，不伪造确认。' }
    }
    if (-not $deps) { $deps = '无代码前置依赖；成员环境与契约确认仍按 TEAM-01/03 执行。' }
    $values = @{
        id = $Task.id; title = $Task.title; owner = $Task.ownerRole
        collaborators = ($Task.collaborators -join ', '); reviewers = ($Task.reviewers -join ', ')
        track = $Task.track; priority = $Task.priority; milestone = $Task.milestone; paths = $Task.paths
        dependencies = $deps; startNote = $startNote; completionNote = $note
        deliverables = (@($Task.deliverables | ForEach-Object { '- [ ] ' + $_ }) -join "`n")
        acceptance = (@($Task.acceptance | ForEach-Object { '- [ ] ' + $_ }) -join "`n")
        requirements = ($Task.requirements -join ', ')
    }
    $body = $template
    foreach ($key in $values.Keys) { $body = $body.Replace('{{' + $key + '}}', [string]$values[$key]) }
    if ($body -match '\{\{[^}]+\}\}') { throw "Unexpanded template: $($Task.id)" }
    return $body.TrimEnd() + "`n"
}
# Create new IDs first. Timeout is reconciled from the server before any retry.
foreach ($task in $tasks) {
    if ($map.ContainsKey($task.id)) { continue }
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        try {
            $created = Json-Api "repos/$Repository/issues" 'POST' @{
                title = '[' + $task.id + '] ' + $task.title; body = (Body $task)
                milestone = $milestoneNumbers[$task.milestone]
                labels = @(('role:' + $task.role), ('priority:' + $task.priority), ('track:' + $task.track))
            }
            $map[$task.id] = $created; break
        }
        catch {
            $issues = @(Read-Issues); $found = Find-TaskIssue $task $issues
            if ($null -ne $found) { $map[$task.id] = $found; break }
            if ($attempt -eq 3) { throw }
        }
    }
    Write-Host "Created $($task.id) #$($map[$task.id].number)"
}
# Resolve all forward links, update existing IDs in place, preserve state/assignees/comments.
$expectedBodies = @{}
foreach ($task in $tasks) {
    $number = $map[$task.id].number
    $current = (Invoke-GitHub @('api', "repos/$Repository/issues/$number")) | ConvertFrom-Json
    $desired = Body $task
    $oldBody = [string]$current.body
    $pattern = '(?s)<!-- smartdesktop-managed:start id:' + [regex]::Escape($task.id) + ' -->.*?<!-- smartdesktop-managed:end -->'
    if ($oldBody -match '\[[xX]\]' -and $oldBody.Trim() -ne $desired.Trim()) { throw "Checked progress in #$number; preserve it manually before changing acceptance text." }
    if ($oldBody -match $pattern) {
        $replacement = $desired.TrimEnd()
        $desired = [regex]::Replace($oldBody, $pattern, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $replacement })
    }
    elseif ($current.comments -gt 0 -or $current.state -ne 'open') { throw "Unmanaged issue #$number has human activity; inspect before takeover." }
    $labels = @($current.labels | ForEach-Object { $_.name } | Where-Object { $_ -notmatch '^(role:|priority:|track:)' })
    $labels += @(('role:' + $task.role), ('priority:' + $task.priority), ('track:' + $task.track))
    $expectedBodies[$task.id] = $desired
    $title = '[' + $task.id + '] ' + $task.title
    $sameLabels = (@($current.labels | ForEach-Object { $_.name } | Sort-Object) -join '|') -eq (@($labels | Sort-Object) -join '|')
    if ($oldBody.Trim() -ne $desired.Trim() -or $current.title -ne $title -or $current.milestone.number -ne $milestoneNumbers[$task.milestone] -or -not $sameLabels) {
        $null = Json-Api "repos/$Repository/issues/$number" 'PATCH' @{ title = $title; body = $desired; milestone = $milestoneNumbers[$task.milestone]; labels = $labels }
        Write-Host "Updated $($task.id) #$number"
    }
    else { Write-Host "Unchanged $($task.id) #$number" }
}
$final = @(Read-Issues)
$mapping = @()
foreach ($task in $tasks) {
    $issue = Find-TaskIssue $task $final
    if ($null -eq $issue -or $issue.title -ne ('[' + $task.id + '] ' + $task.title) -or $issue.body.Trim() -ne $expectedBodies[$task.id].Trim()) { throw "Read-back mismatch: $($task.id)" }
    $mapping += [pscustomobject]@{ id = $task.id; number = $issue.number; url = $issue.html_url }
}
[System.IO.File]::WriteAllText((Join-Path $root 'docs/tasks/github-issues.json'), ($mapping | ConvertTo-Json -Depth 6) + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "PASS: $($mapping.Count) unique issues synchronized and read back; no issue marked complete."
