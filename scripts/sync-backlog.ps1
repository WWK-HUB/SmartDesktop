param([string]$Repository = 'WWK-HUB/SmartDesktop', [switch]$Apply)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') { throw 'Use owner/repository.' }
$root = Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot 'validate-backlog.ps1')
& (Join-Path $PSScriptRoot 'validate-phase-plan.ps1')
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
    # Resolve stable GitHub numbers first: personal IDs may be renumbered/reused.
    $saved = @($publishedMapping | Where-Object id -eq $Task.id)
    if ($saved.Count -gt 1) { throw "Duplicate mapping for $($Task.id)." }
    if ($saved.Count -eq 1) {
        $byNumber = @($Issues | Where-Object number -eq $saved[0].number)
        if ($byNumber.Count -ne 1) { throw "Mapped issue missing for $($Task.id); do not recreate it." }
        return $byNumber[0]
    }
    $found = @($Issues | Where-Object { $_.title.StartsWith('[' + $Task.id + '] ', [StringComparison]::Ordinal) })
    if ($found.Count -gt 1) { throw "Duplicate issue for $($Task.id)." }
    if ($found.Count -eq 1) { return $found[0] }
    return $null
}
$tasks = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/task-cards.json') -Raw -Encoding utf8 | ConvertFrom-Json
$meta = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/backlog-meta.json') -Raw -Encoding utf8 | ConvertFrom-Json
$template = Get-Content -LiteralPath (Join-Path $root 'docs/tasks/ISSUE_BODY_TEMPLATE.md') -Raw -Encoding utf8
$publishedMapping = @()
$mappingFile = Join-Path $root 'docs/tasks/github-issues.json'
if (Test-Path -LiteralPath $mappingFile) { $publishedMapping = Get-Content -LiteralPath $mappingFile -Raw -Encoding utf8 | ConvertFrom-Json }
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
        elseif ($i -eq 6) { 'Course documents, demonstration and final handover only after A-14.' }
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
foreach ($label in @('role:组长','workflow:single-owner')) {
    $null = Invoke-GitHub @('label','create',$label,'--repo',$Repository,'--color','0052CC','--description','AI extension owned by the project owner; disclosed self-review','--force')
}
$phasePlan = Get-Content -LiteralPath (Join-Path $root 'docs/phases/phase-plan.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($number in 0..(($phasePlan.phases|Measure-Object number -Maximum).Maximum)) {
    $label = 'phase:' + $number.ToString('00')
    $null = Invoke-GitHub @('label','create',$label,'--repo',$Repository,'--color','0E8A16','--description','Execution phase; all prior phase PRs must be reviewed and merged','--force')
}
foreach ($label in @('stage:current','stage:later','stage:previous','stage:setup','stage:deferred','scope:development','scope:deferred','scope:setup')) {
    $null = Invoke-GitHub @('label','create',$label,'--repo',$Repository,'--color','0052CC','--description','Current execution availability','--force')
}
function Is-TaskLabel([string]$Name) {
    return $Name -match '^(role:|priority:|track:|phase:|stage:|scope:|workflow:single-owner$)'
}
function Task-Labels($Task) {
    $scope = 'scope:' + $Task.executionScope
    if ($Task.PSObject.Properties.Name -contains 'executionMode' -and $Task.executionMode -eq 'single-owner') {
        return @(('role:' + $Task.role), ('priority:' + $Task.priority), ('track:' + $Task.track), $scope, 'workflow:single-owner')
    }
    if($Task.executionScope -eq 'deferred'){
        return @(('role:' + $Task.role), ('priority:' + $Task.priority), ('track:' + $Task.track), $scope, 'stage:deferred')
    }
    $stage = if ($Task.phase -eq 0) { 'stage:setup' } elseif ($Task.phase -eq $phasePlan.currentPhase) { 'stage:current' } elseif ($Task.phase -lt $phasePlan.currentPhase) { 'stage:previous' } else { 'stage:later' }
    return @(('role:' + $Task.role), ('priority:' + $Task.priority), ('track:' + $Task.track), ('phase:' + ([int]$Task.phase).ToString('00')), $stage, $scope)
}
function Body($Task) {
    $singleOwner = $Task.PSObject.Properties.Name -contains 'executionMode' -and $Task.executionMode -eq 'single-owner'
    $deps = @($Task.dependencies | ForEach-Object {
        if ($map.ContainsKey($_)) { "[$_]($($map[$_].html_url))" } else { "``$_``" }
    }) -join ', '
    $startNote = if ($singleOwner) { $Task.startPolicy }
        elseif ($Task.executionScope -eq 'deferred') { '本卡暂缓，未排入当前33项开发流程。保留原需求和依赖，后续由组长另行开启并重新排期，不自动接在第4阶段后。' }
        elseif ($Task.canStartWithMock) { '本阶段正式开启后，可用已合并 Contracts/Mock 独立开发；同角色本阶段依赖按顺序完成，真实验收不得用Mock冒充。后续阶段未开启前不提前实施。' }
        else { '最终验证使用真实实现和候选产物；依赖未完成时只能准备测试/文档，不能关闭本卡或代填结果。' }
    $note = switch ($Task.track) {
        'product' { '本卡属于完整 P0+P1 产品必需工作，最终汇入 A-14。基础闭环或演示通过不能替代本卡。' }
        'course' { '本卡属于产品验收之后的交付/演示，A-14 未通过不得将课程材料完成当作项目完成。' }
        'optional-ai' { '本卡是设计明确的 P2 可选扩展，有具体分工但不阻塞完整 P0+P1 产品。任何真实外发/付费调用仍须已有明确授权。' }
        default { '本卡是人员、环境或课程条件准备；只由实际参与者补充真人信息，不伪造确认。' }
    }
    if ($singleOwner) { $note = '本 AI 扩展由项目负责人独立完成，不分配 A/B/C/D；仅作负责人自审，不声称独立审查通过。技术依赖、CI、实际授权和实机关卡照常核验，其他暂缓任务不自动开启。' }
    if (-not $deps) { $deps = '无代码前置依赖；成员环境与契约确认仍按 TEAM-01/03 执行。' }
    $phaseRule = if ($singleOwner) { '**AI 扩展独立开发（ADR-0006）：由用户本人统一负责，跨模块按技术依赖连续推进，不等待角色交接、四人起点或旧阶段开启。** 编号保留历史关联，功能和验收须凭真实证据完成。' }
        elseif ($Task.executionScope -eq 'deferred') { '**暂缓：不属于当前开发流程，没有开工阶段。** 当前只做第1～4阶段33项功能开发/集成；本卡待组长后续另排。保留Issue编号与真实进度，未完成不假关闭。' }
        elseif ($Task.phase -eq 0) { '通用准备（不计入33项开发流程）：组长已确认ABCD分工；姓名/账号字段按真实信息补充。各成员的环境检查随第一阶段完成，不等待他人的实现代码。' }
        elseif ($Task.phase -eq $phasePlan.currentPhase) { '当前第' + $Task.phase + '阶段：从同一冻结main提交独立开发；本角色按连续编号在同一阶段分支依次完成多卡，提交一个PR。只用冻结公共边界和本人代码，不取同阶段他人未合并实现。第一阶段A-03仅兼容新增，新API下一阶段才采用。本阶段全部PR审查合并且main CI通过后才进入下一阶段。' }
        elseif ($Task.phase -lt $phasePlan.currentPhase) { '此前第' + $Task.phase + '阶段：保留原验收记录；维护或补修另开Bug，不覆盖真实进度。' }
        else { '后续第' + $Task.phase + '阶段：上一阶段的任务、审查、PR合并和合并后CI全部完成后统一开启。跨角色代码依赖已来自更早阶段；同角色的本阶段连续任务在一个阶段分支内依次完成。' }
    $release = if ($Task.PSObject.Properties.Name -contains 'releaseCriteria') { "### 最终产品必须满足的严格标准`n`n" + (@($Task.releaseCriteria | ForEach-Object { '- [ ] ' + $_ }) -join "`n") + "`n`n本测试执行卡可提交真实失败报告，但不代表产品合格；失败进入C-09修复并复测，A-14前必须核验以上标准。" } else { '' }
    $integration = if ($Task.PSObject.Properties.Name -contains 'integrationAcceptance') { "### 后续联调条件`n`n" + (@($Task.integrationAcceptance | ForEach-Object { '- ' + $_ }) -join "`n") } else { '' }
    $values = @{
        id = $Task.id; title = $Task.title; owner = $Task.ownerRole; workType = $Task.workType
        collaborators = ($Task.collaborators -join ', '); reviewers = ($Task.reviewers -join ', ')
        track = $Task.track; priority = $Task.priority; milestone = $Task.milestone; paths = $Task.paths
        dependencies = $deps; startNote = $startNote; completionNote = $note
        deliverables = (@($Task.deliverables | ForEach-Object { '- [ ] ' + $_ }) -join "`n")
        acceptance = (@($Task.acceptance | ForEach-Object { '- [ ] ' + $_ }) -join "`n")
        requirements = ($Task.requirements -join ', ')
        phaseRule = $phaseRule; phaseTitle = $Task.phaseTitle; releaseCriteria = $release; integrationAcceptance = $integration
        scopeRule = $(if ($singleOwner) { '本卡的 deferred/phase=-1 仅保留原四阶段范围分类，独立开发规则以 ADR-0006 和 executionMode=single-owner 为准；不需重新分配角色。' } else { '只有scope:development属于当前4阶段开发流程，暂缓卡没有开工阶段；优先级/里程碑不表示现在可开始。' })
        reviewRule = $(if ($singleOwner) { '负责人自审；未安排独立他人审查，不生成 APPROVED 或角色代签' } else { ($Task.reviewers -join ', ') + '（实际映射后须由作者之外的人审查）' })
        ownerRule = $(if ($singleOwner) { '用户本人（项目负责人）统一负责，无需填写 A/B/C/D 实施与审查分工；GitHub assignee 保留实际账号，不伪造身份。' } else { '实际姓名、GitHub assignee 和日期待 TEAM-01/02 补充；这不表示无人负责，主责角色如上。' })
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
                labels = @(Task-Labels $task)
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
    $pattern = '(?s)<!-- smartdesktop-managed:start id:[A-Z]+-\d{2} -->.*?<!-- smartdesktop-managed:end -->'
    $historical = $current.state -eq 'closed' -or ($task.phase -gt 0 -and $task.phase -lt $phasePlan.currentPhase)
    $managed = [regex]::Match($oldBody, $pattern)
    $progressText = if ($managed.Success) { $managed.Value } else { $oldBody }
    if (-not $historical -and $progressText -match '\[[xX]\]' -and $progressText.Trim() -ne $desired.Trim()) { throw "Checked progress in #$number; preserve it manually before changing acceptance text." }
    if ($historical) { $desired = $oldBody }
    elseif ($oldBody -match $pattern) {
        $replacement = $desired.TrimEnd()
        $desired = [regex]::Replace($oldBody, $pattern, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $replacement })
    }
    elseif ($current.comments -gt 0 -or $current.state -ne 'open') { throw "Unmanaged issue #$number has human activity; inspect before takeover." }
    $labels = @($current.labels | ForEach-Object { $_.name } | Where-Object { -not (Is-TaskLabel $_) })
    $labels += @(Task-Labels $task)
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
    $actualLabels=@($issue.labels|ForEach-Object {$_.name}|Where-Object {Is-TaskLabel $_}|Sort-Object)
    if(($actualLabels -join '|') -ne (@(Task-Labels $task|Sort-Object) -join '|')){throw "Read-back label mismatch: $($task.id)"}
    $mapping += [pscustomobject]@{ id = $task.id; number = $issue.number; url = $issue.html_url }
}
[System.IO.File]::WriteAllText((Join-Path $root 'docs/tasks/github-issues.json'), ($mapping | ConvertTo-Json -Depth 6) + "`n", [System.Text.UTF8Encoding]::new($false))
Write-Host "PASS: $($mapping.Count) unique issues synchronized and read back; no issue marked complete."
