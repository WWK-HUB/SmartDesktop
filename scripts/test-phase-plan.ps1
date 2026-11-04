$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path $PSScriptRoot -Parent
$testRoot=Join-Path $root ('artifacts/phase-validation-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($testRoot)|Out-Null
$taskSource=[IO.File]::ReadAllText((Join-Path $root 'docs/tasks/task-cards.json'))
$planSource=[IO.File]::ReadAllText((Join-Path $root 'docs/phases/phase-plan.json'))
$cases=@(
    @{name='valid-expanded';expected='PASS:';change={param($tasks,$plan)}},
    @{name='cross-role-wait';expected='Same-phase cross-role dependency';change={param($tasks,$plan) ($tasks|Where-Object id -eq 'A-01').dependencies=@('B-01')}},
    @{name='future-phase-wait';expected='Future-phase dependency';change={param($tasks,$plan) ($tasks|Where-Object id -eq 'A-01').dependencies=@('B-03')}},
    @{name='same-role-reversed';expected='Same-role execution order invalid';change={param($tasks,$plan) ($tasks|Where-Object id -eq 'C-01').dependencies=@('C-02')}},
    @{name='unscheduled-task';expected='Unscheduled task';change={param($tasks,$plan) $plan.phases[1].roles.C=@('C-05');$plan.phases[1].requiredIssueIds=@($plan.phases[1].requiredIssueIds|Where-Object {$_ -ne 'C-06'})}},
    @{name='deferred-dependency';expected='Development depends on deferred task';change={param($tasks,$plan) ($tasks|Where-Object id -eq 'A-01').dependencies=@('B-08')}},
    @{name='deferred-scheduled';expected='Non-development task scheduled';change={param($tasks,$plan) $plan.phases[3].roles.B=@('B-08');$plan.phases[3].requiredIssueIds+=@('B-08')}},
    @{name='deferred-list-mismatch';expected='Deferred list mismatch';change={param($tasks,$plan) $plan.deferredIssueIds=@($plan.deferredIssueIds|Where-Object {$_ -ne 'B-08'})}},
    @{name='unnecessary-delay';expected='Task scheduled later than earliest independent phase';change={param($tasks,$plan)
        $plan.phases[1].roles.C=@('C-05');$plan.phases[1].requiredIssueIds=@($plan.phases[1].requiredIssueIds|Where-Object {$_ -ne 'C-06'})
        $plan.phases[2].roles.C=@('C-06');$plan.phases[2].requiredIssueIds+=@('C-06');($tasks|Where-Object id -eq 'C-06').phase=3
    }},
    @{name='scope-overlap';expected='Role write paths overlap';change={param($tasks,$plan) $plan.phase1WritePaths.B+=@('src/SmartDesktop.Contracts/')}},
    @{name='shared-fixture-write';expected='Phase one writes shared baseline';change={param($tasks,$plan) $plan.phase1WritePaths.C+=@('fixtures/')}},
    @{name='personal-number-order';expected='Personal numbering is not continuous';change={param($tasks,$plan) $plan.phases[1].roles.A=@('A-04','A-06','A-05')}}
)
foreach($case in $cases){
    $tasks=$taskSource|ConvertFrom-Json;$plan=$planSource|ConvertFrom-Json
    & $case.change $tasks $plan
    $taskFile=Join-Path $testRoot 'tasks.json';$planFile=Join-Path $testRoot 'plan.json'
    [IO.File]::WriteAllText($taskFile,($tasks|ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($planFile,($plan|ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
    $old=$ErrorActionPreference;$ErrorActionPreference='Continue'
    try{$output=& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'validate-phase-plan.ps1') -TaskFile $taskFile -PlanFile $planFile 2>&1;$code=$LASTEXITCODE}
    finally{$ErrorActionPreference=$old}
    $success=$case.name -eq 'valid-expanded'
    if(($success -and $code -ne 0)-or(-not $success -and $code -eq 0)-or($output|Out-String)-notmatch [regex]::Escape($case.expected)){throw "Phase regression $($case.name): $output"}
    Write-Host "PASS phase case: $($case.name)"
}
Write-Host 'PASS: development plan accepted; eleven invalid dependency/order/scope/packing plans rejected.'
