# What the scenario results BridgeTools records say about the builds in the selected test slot. Dot-source after common.ps1.

$GameVersion = (Get-Content -LiteralPath (Join-Path $LiveGameDir 'Version.txt') -TotalCount 1).Trim()
$script:Installs = @{}

# The fingerprint a mod in the test install has now
function Get-CurrentPrint([string]$packageId) {
    $install = Get-Install
    if (-not $install.Prints.ContainsKey($packageId)) {
        $dir = $install.ModDirs[$packageId]
        $install.Prints[$packageId] = if (-not $dir) { $null } elseif (Test-OurMod $packageId) { Get-Fingerprint $dir } else { Get-StampFingerprint $dir }
    }
    return $install.Prints[$packageId]
}

# What the selected slot holds, read once: where each mod is, their fingerprints, and hashes of the test code
function Get-Install {
    if (-not $script:Installs[$TestGameDir]) {
        $dirs = @{}
        # The deployed copy of one of ours wins over a Workshop one
        foreach ($dir in Get-ChildItem -LiteralPath (Join-Path $TestGameDir 'Mods') -Directory -ErrorAction SilentlyContinue | Sort-Object { $_.Name -like 'ws_*' }) {
            $id = Get-PackageId $dir.FullName
            if ($id -and -not $dirs[$id]) { $dirs[$id] = $dir.FullName }
        }
        $file = Join-Path $TestGameDir 'BridgeTools\Ordo\scenarios.json'
        $script:Installs[$TestGameDir] = @{ ModDirs = $dirs; Prints = @{}; TestCode = (Test-Path -LiteralPath $file) ? (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable) : @{} }
    }
    return $script:Installs[$TestGameDir]
}

# Each scenario's standing, grouped. A pass is current only on the installed game, the deployed mod, the deployed versions of the
# mods it needs, and the scenarios as they are now. Changed shared helpers are only counted: they rarely change a result.
# Every slot's games record here, so each scenario keeps its last run on each of several builds.
function Get-Results([string]$name) {
    $id = Get-ModId $name
    $file = Join-Path $StateDir "results\$id.json"
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    $saved = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable
    $deployed = Get-CurrentPrint $id
    $testCode = (Get-Install).TestCode
    $listed = $testCode[$id] -and $saved.ScenarioLists ? $saved.ScenarioLists[$testCode[$id]] : $null
    $names = $listed ? $listed.Names : $saved.Scenarios
    $groups = [ordered]@{ current = @(); failing = @(); 'older game' = @(); 'older mod files' = @(); 'older scenarios' = @(); 'other mods changed' = @(); 'never run' = @() }
    $partial = @()
    $flaky = @()
    $times = @()
    $helpers = 0
    foreach ($scenario in $names) {
        $entry = $saved.Results[$scenario]
        $run = $entry.Runs | Where-Object {
            $one = $_
            $one.Fingerprint -eq $deployed -and $one.Scenarios -eq $testCode[$id] -and $one.Game -eq $GameVersion -and -not ($one.Needs.Keys | Where-Object { $one.Needs[$_] -ne (Get-CurrentPrint $_) })
        } | Select-Object -First 1
        if (-not $run) { $run = $entry.LastRun }
        if (-not $run) { $groups['never run'] += "$scenario ($($entry.LastSkip ?? 'not reached'))"; continue }
        # Passed and failed with the same build and the test code as it is now, on this build of the mod or an earlier one
        foreach ($one in $entry.Runs | Where-Object { $_.Passes -and $_.Fails -and $_.Scenarios -eq $testCode[$id] -and $_.Helpers -eq $testCode['shared'] } | Select-Object -First 1) {
            $flaky += "$scenario (failed $($one.Fails) of $($one.Passes + $one.Fails) runs$(if ($one.Fingerprint -ne $deployed) { ' on another build' }), last in $($one.LastFailure.Profile): $((@($one.LastFailure.Messages)[0] -split "`n")[0]))"
        }
        $when = "$(([datetime]$run.At).ToLocalTime().ToString('yyyy-MM-dd')), $($run.Profile)"
        $changed = if ($null -eq $run.Needs) { 'not recorded' } else { ($run.Needs.Keys | Where-Object { $run.Needs[$_] -ne (Get-CurrentPrint $_) } | Sort-Object) -join ', ' }
        if ($run.Fingerprint -ne $deployed) {
            # A failure of an older build says nothing about this one, but it hasn't passed either
            $groups['older mod files'] += "$scenario ($when$(if ($run.Status -ne 'pass') { ', failed' }))"
        }
        elseif ($run.Status -ne 'pass') { $groups.failing += "$scenario ($when)" }
        elseif ($run.Game -ne $GameVersion) { $groups['older game'] += "$scenario ($when, $($run.Game))" }
        elseif ($run.Scenarios -ne $testCode[$id]) { $groups['older scenarios'] += "$scenario ($when)" }
        elseif ($changed) { $groups['other mods changed'] += "$scenario ($when; $changed)" }
        else { $groups.current += $scenario; if ($run.Helpers -ne $testCode['shared']) { $helpers++ } }
        if ($null -ne $run.Seconds) {
            # Against the runs on earlier builds, windowed or not alike: a slow run now and then is only a busy computer
            $before = @($entry.Runs | Where-Object { $_.At -lt $run.At -and $null -ne $_.Seconds -and $_.Status -eq 'pass' -and [bool]$_.Windowed -eq [bool]$run.Windowed } | ForEach-Object Seconds | Sort-Object)
            $usual = if ($before) { $before[[math]::Floor($before.Count / 2)] }
            $times += [pscustomobject]@{ Name = $scenario; Seconds = $run.Seconds; Usual = $usual; Slower = $null -ne $usual -and $run.Seconds -gt 2 * $usual -and $run.Seconds -gt $usual + 5 }
        }
        if ($run.NotChecked) { $partial += "$scenario ($($run.NotChecked -join '; '))" }
    }
    return [pscustomobject]@{ Total = @($names).Count; Groups = $groups; Partial = $partial; Helpers = $helpers; Flaky = $flaky; Times = $times }
}

function Format-Results([string]$name, $results) {
    $counts = @($results.Groups.Keys | Where-Object { $_ -ne 'current' -and $results.Groups[$_] } | ForEach-Object { "$($results.Groups[$_].Count) $_" })
    if ($results.Helpers) { $counts += "$($results.Helpers) before the shared test helpers last changed" }
    if ($results.Flaky) { $counts += "$($results.Flaky.Count) flaky" }
    $slower = @($results.Times | Where-Object Slower).Count
    if ($slower) { $counts += "$slower much slower than before" }
    $time = if ($results.Times) { ' ({0:0} s)' -f ($results.Times | Measure-Object Seconds -Sum).Sum }
    '{0,-18} {1}/{2} passed on the current builds{3}{4}' -f $name, $results.Groups.current.Count, $results.Total, $time, $(if ($counts) { ': ' + ($counts -join ', ') })
}
