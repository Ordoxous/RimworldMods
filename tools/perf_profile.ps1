<#
.SYNOPSIS
Plays a running RimWorld for a while and reports what each listed method costs per tick, per frame and at worst.

.DESCRIPTION
Through tools/gabp.ps1, so by default against the player's own game (standalone bridge); pass -Port and -Token for another.
Unpauses at -Speed for -Seconds, pauses again, removes every patch it added (also on failure) and prints a table sorted by
cost per tick. It won't start while a window (such as the Esc menu) forces the game to pause.

Two engines:
- Timer (default): ordo/perf_timer, a Stopwatch around each method. Sees UI code and counts frames and ticks exactly. Each
  timed call costs about 0.3 µs, which inflates methods called millions of times (Pawn.Tick, ThingWithComps.Tick): judge
  those against each other, not as absolute numbers.
- Dpa: Dubs Performance Analyzer through rimworld/dpa_*, which must be active. DPA keeps only its last 2000 ticks (4 s at
  Ultrafast), so this samples and resets every 4 s and adds the samples up. DPA records nothing for OnGUI methods.

-Kinds adds every method ordo/perf_targets lists for a kind (workgivers, jobgivers, mapcomponents, gamecomponents,
worldcomponents, comps, hediffs, needs, things). Verse.TickManager:DoSingleTick is always included, for per-tick figures.

.EXAMPLE
pwsh tools/perf_profile.ps1 -Targets 'Verse.Map:MapPreTick;Verse.Map:MapPostTick;Verse.TickList:Tick'
pwsh tools/perf_profile.ps1 -Kinds mapcomponents,gamecomponents -Seconds 60
pwsh tools/perf_profile.ps1 -Engine Dpa -Kinds workgivers -Targets 'RimWorld.JobGiver_Work:TryIssueJobPackage'
#>
param(
    [string]$Targets = '',
    [string[]]$Kinds = @(),
    [ValidateSet('Timer', 'Dpa')] [string]$Engine = 'Timer',
    [int]$Seconds = 60,
    [ValidateSet('Normal', 'Fast', 'Superfast', 'Ultrafast')] [string]$Speed = 'Ultrafast',
    [int]$Top = 40,
    [string]$OutFile = '',
    [int]$Port = 0,
    [string]$Token = ''
)
$ErrorActionPreference = 'Stop'
$gabp = Join-Path $PSScriptRoot 'gabp.ps1'

function Call($tool, $arguments = @{}) {
    $json = if ($arguments -is [string]) { $arguments } else { $arguments | ConvertTo-Json -Compress -Depth 5 }
    if ($Token) { & $gabp $tool $json -Port $Port -Token $Token | ConvertFrom-Json } else { & $gabp $tool $json | ConvertFrom-Json }
}

$list = @('Verse.TickManager:DoSingleTick')
if ($Targets) { $list += $Targets }
foreach ($kind in ($Kinds -join ',' -split ',' | Where-Object { $_ })) {
    $result = Call ordo/perf_targets @{ kind = $kind }
    if (-not $result.success) { throw "ordo/perf_targets ${kind}: $($result.message)" }
    "$kind : $($result.count) methods"
    $list += $result.targets
}
$all = $list -join ';'

if ((Call rimworld/get_ui_state).windowsForcePause) { throw 'A window (such as the Esc menu) forces the game to pause; close it first' }

$rows = @()
$ticks = 0
$frames = $null
$t0 = (Call rimworld/get_game_info).ticksGame
try {
    if ($Engine -eq 'Timer') {
        $start = Call ordo/perf_timer @{ action = 'start'; targets = $all }
        "timing $($start.patched) targets"; $start.failed | ForEach-Object { "  not found: $_" }
        Call ordo/perf_timer @{ action = 'read'; reset = $true } | Out-Null
        $play = Call rimworld/play_for @{ durationMs = $Seconds * 1000; speed = $Speed }
        $read = Call ordo/perf_timer @{ action = 'read' }
        "play_for: $($play.message)"
        $ticks = $read.ticks
        $frames = "frames $($read.frames), $($read.fps) FPS, $($read.frameMs) ms per frame"
        $rows = $read.rows | ForEach-Object {
            [pscustomobject]@{ method = $_.key; calls = $_.calls; perTick = [math]::Round($_.calls / [math]::Max(1, $ticks), 2); msPerTick = $_.msPerTick; avgUs = $_.avgUs; maxMs = $_.maxMs; percentOfTime = $_.percentOfTime }
        }
    }
    else {
        $patch = Call rimworld/dpa_patch_methods @{ category = 'Tick'; inputMode = 'Method'; preset = 'none'; targets = $all; initialize = $true; resetAfterPatch = $true; previewLimit = 1 }
        "patched $($patch.patchedCount) targets"; $patch.failures | ForEach-Object { "  not found: $($_.target)" }
        if (-not $patch.patchedCount) { throw 'DPA patched nothing' }
        Call rimworld/dpa_reset | Out-Null
        $job = Start-Job -ScriptBlock { param($g, $ms, $speed, $port, $token)
            $json = "{`"durationMs`":$ms,`"speed`":`"$speed`"}"
            if ($token) { & $g rimworld/play_for $json -Port $port -Token $token } else { & $g rimworld/play_for $json }
        } -ArgumentList $gabp, ($Seconds * 1000), $Speed, $Port, $Token
        $began = Get-Date
        $samples = @()
        while ($job.State -eq 'Running' -and ((Get-Date) - $began).TotalSeconds -lt $Seconds + 10) {
            Start-Sleep -Seconds 4
            $samples += , (Call rimworld/dpa_snapshot @{ sortBy = 'total'; limit = 500 }).rows
            Call rimworld/dpa_reset | Out-Null
        }
        Receive-Job $job -Wait | Out-Null
        Remove-Job $job
        $all = $samples | ForEach-Object { $_ }
        $ticks = ($all | Where-Object key -eq 'Verse.TickManager:DoSingleTick' | Measure-Object entries -Sum).Sum
        $rows = $all | Group-Object key | ForEach-Object {
            $total = ($_.Group | Measure-Object totalMilliseconds -Sum).Sum
            $calls = ($_.Group | Measure-Object totalCalls -Sum).Sum
            [pscustomobject]@{ method = $_.Name; calls = $calls; perTick = [math]::Round($calls / [math]::Max(1, $ticks), 2); msPerTick = [math]::Round($total / [math]::Max(1, $ticks), 4); avgUs = if ($calls) { [math]::Round(1000 * $total / $calls, 2) } else { 0 }; maxMs = [math]::Round(($_.Group | Measure-Object maxMilliseconds -Maximum).Maximum, 2); percentOfTime = $null }
        }
    }
}
finally {
    $paused = (Call rimworld/pause_game).state.paused
    if ($Engine -eq 'Timer') {
        Call ordo/perf_timer @{ action = 'stop' } | Out-Null
    }
    else {
        Call rimworld/dpa_cleanup | Out-Null
        for ($i = 0; $i -lt 20 -and ((Call rimworld/dpa_status).dpa.isPatched); $i++) { Start-Sleep -Milliseconds 500 }
        Call rimworld/dpa_stop | Out-Null
    }
    "paused again: $paused, patches removed"
}

$t1 = (Call rimworld/get_game_info).ticksGame
"$($t1 - $t0) ticks in $Seconds s: $([math]::Round(($t1 - $t0) / $Seconds)) TPS (profiled ticks: $ticks)"
if ($frames) { $frames }
if ($OutFile) { $rows | ConvertTo-Json | Set-Content $OutFile; "rows saved to $OutFile" }
'--- by cost per tick'
$rows | Sort-Object msPerTick -Descending | Select-Object -First $Top | Format-Table -AutoSize | Out-String -Width 250
'--- by worst single call'
$rows | Sort-Object maxMs -Descending | Select-Object -First 15 | Format-Table method, calls, avgUs, maxMs -AutoSize | Out-String -Width 250
