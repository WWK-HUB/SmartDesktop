param([string]$TaskFile, [string]$PlanFile)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path $PSScriptRoot -Parent
if(-not $TaskFile){$TaskFile=Join-Path $root 'docs/tasks/task-cards.json'}
if(-not $PlanFile){$PlanFile=Join-Path $root 'docs/phases/phase-plan.json'}
$tasks=Get-Content -LiteralPath $TaskFile -Raw -Encoding utf8|ConvertFrom-Json
$plan=Get-Content -LiteralPath $PlanFile -Raw -Encoding utf8|ConvertFrom-Json
$index=@{}; foreach($task in $tasks){$index[$task.id]=$task}
$scheduled=@{}; $numbers=@{}
foreach($phase in $plan.phases){
    if($numbers.ContainsKey([int]$phase.number)){throw 'Duplicate phase number.'}
    $numbers[[int]$phase.number]=$true
    $ids=@()
    foreach($role in @('A','B','C','D')){
        $ordered=@($phase.roles.$role)
        for($i=0;$i -lt $ordered.Count;$i++){
            $id=$ordered[$i]
            if(-not $index.ContainsKey($id)-or $scheduled.ContainsKey($id)){throw "Unknown/duplicate scheduled task: $id"}
            $task=$index[$id]; $scheduled[$id]=$true; $ids+=$id
            if($task.executionScope -ne 'development'){throw "Non-development task scheduled: $id"}
            if($task.ownerRole -ne $role -or $task.phase -ne $phase.number){throw "Phase/owner mismatch: $id"}
            foreach($depId in $task.dependencies){
                if(-not $index.ContainsKey($depId)){throw "Unknown dependency: $depId"}
                $dep=$index[$depId]
                if($dep.executionScope -eq 'deferred'){throw "Development depends on deferred task: $id -> $depId"}
                if($dep.phase -gt $task.phase){throw "Future-phase dependency: $id -> $depId"}
                if($dep.phase -eq $task.phase){
                    if($dep.ownerRole -ne $role){throw "Same-phase cross-role dependency: $id -> $depId"}
                    $position=[Array]::IndexOf($ordered,$depId)
                    if($position -lt 0 -or $position -ge $i){throw "Same-role execution order invalid: $id -> $depId"}
                }
            }
        }
    }
    if((@($ids|Sort-Object)-join '|') -ne (@($phase.requiredIssueIds|Sort-Object)-join '|')){throw 'Phase role list and gate list differ.'}
}
foreach($task in $tasks){
    if($task.executionScope -notin @('development','deferred','setup')){throw 'Unknown execution scope.'}
    if($task.executionScope -eq 'development' -and -not $scheduled.ContainsKey($task.id)){throw "Unscheduled task: $($task.id)"}
    if($task.executionScope -eq 'deferred' -and $task.phase -ne -1){throw 'Deferred task has an execution phase.'}
    if(($task.track -eq 'setup') -ne ($task.executionScope -eq 'setup')){throw 'Setup scope mismatch.'}
    if($task.track -eq 'setup' -and $task.phase -ne 0){throw 'Setup task has an execution phase.'}
}
$deferred=@($tasks|Where-Object executionScope -eq 'deferred'|ForEach-Object {$_.id}|Sort-Object)
if(($deferred -join '|') -ne (@($plan.deferredIssueIds|Sort-Object) -join '|')){throw 'Deferred list mismatch.'}
$setup=@($tasks|Where-Object executionScope -eq 'setup'|ForEach-Object {$_.id}|Sort-Object)
if(($setup -join '|') -ne (@($plan.setupIds|Sort-Object) -join '|')){throw 'Setup list mismatch.'}
if(-not $numbers.ContainsKey([int]$plan.currentPhase)){throw 'Current phase missing.'}
$first=$plan.phases|Where-Object number -eq 1
$expectedFirst=@{A=@('A-01','A-02','A-03');B=@('B-01','B-02');C=@('C-01','C-02','C-03','C-04');D=@('D-01','D-02','D-03')}
foreach($role in @('A','B','C','D')){
    if((@($first.roles.$role)-join ',') -ne ($expectedFirst[$role]-join ',')){throw 'Phase one must contain the twelve independent role tasks.'}
    $sequence=0
    foreach($phase in @($plan.phases|Sort-Object number)){
        foreach($id in $phase.roles.$role){
            $sequence++
            if($id -ne ($role+'-'+$sequence.ToString('00'))){throw "Personal numbering is not continuous in execution order: $role $id"}
        }
    }
}
# All same-role work may be chained before the stage merge gate. A cross-role
# dependency must be available on the preceding frozen baseline.
$earliest=@{}; $visiting=@{}
function Earliest-Phase([string]$Id){
    if($earliest.ContainsKey($Id)){return [int]$earliest[$Id]}
    if($visiting.ContainsKey($Id)){throw 'Dependency cycle in phase plan.'}
    $task=$index[$Id]
    if($task.executionScope -eq 'setup'){return 0}
    if($task.executionScope -ne 'development'){throw 'Earliest phase requested for deferred task.'}
    $visiting[$Id]=$true; $value=1
    foreach($depId in $task.dependencies){
        $dep=$index[$depId]
        $needed=Earliest-Phase $depId
        if($dep.executionScope -ne 'setup' -and $dep.ownerRole -ne $task.ownerRole){$needed++}
        $value=[Math]::Max($value,$needed)
    }
    $visiting.Remove($Id);$earliest[$Id]=$value
    return $value
}
foreach($id in $scheduled.Keys){
    $minimum=Earliest-Phase $id
    if($index[$id].phase -ne $minimum){throw "Task scheduled later than earliest independent phase: $id; expected $minimum"}
}
$seenPaths=@()
foreach($role in @('A','B','C','D')){
    foreach($path in $plan.phase1WritePaths.$role){
        if($path -match '(^|/)\.\.(/|$)' -or $path -match '^[A-Za-z]:'){throw 'Write path is not repository-relative.'}
        foreach($protected in $plan.sharedReadOnlyInPhase1){if($path.StartsWith($protected,[StringComparison]::OrdinalIgnoreCase)){throw 'Phase one writes shared baseline.'}}
        foreach($other in $seenPaths){if($path.StartsWith($other.path,[StringComparison]::OrdinalIgnoreCase)-or $other.path.StartsWith($path,[StringComparison]::OrdinalIgnoreCase)){throw 'Role write paths overlap.'}}
        $seenPaths+=@{role=$role;path=$path}
    }
}
Write-Host "PASS: $($scheduled.Count) development tasks in $($numbers.Count) earliest independent phases; $($deferred.Count) deferred; continuous personal numbering; phase one has twelve tasks in disjoint role scopes."
