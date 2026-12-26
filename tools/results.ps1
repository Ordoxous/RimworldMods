# What the scenario results BridgeTools records say about the builds in the test install. Dot-source after common.ps1.

$GameVersion = (Get-Content -LiteralPath (Join-Path $TestGameDir 'Version.txt') -TotalCount 1).Trim()
$script:ModDirs = $null
$script:Prints = @{}

# The fingerprint a mod in the test install has now
function Get-CurrentPrint([string]$packageId) {
    if (-not $script:ModDirs) {
        $script:ModDirs = @{}
        # The deployed copy of one of ours wins over a Workshop one
        foreach ($dir in Get-ChildItem -LiteralPath (Join-Path $TestGameDir 'Mods') -Directory | Sort-Object { $_.Name -like 'ws_*' }) {
            $id = Get-PackageId $dir.FullName
            if ($id -and -not $script:ModDirs[$id]) { $script:ModDirs[$id] = $dir.FullName }
        }
    }
    if (-not $script:Prints.ContainsKey($packageId)) {
        $dir = $script:ModDirs[$packageId]
        $script:Prints[$packageId] = if (-not $dir) { $null } elseif (Test-OurMod $packageId) { Get-Fingerprint $dir } else { Get-StampFingerprint $dir }
    }
    return $script:Prints[$packageId]
}

$testCode = @{}
$testCodeFile = Join-Path $TestGameDir 'BridgeTools\Ordo\scenarios.json'
if (Test-Path -LiteralPath $testCodeFile) { $testCode = Get-Content -LiteralPath $testCodeFile -Raw | ConvertFrom-Json -AsHashtable }

# Each scenario's standing, grouped. A pass is current only on the installed game, the deployed mod, the deployed versions of the
# mods it needs, and the scenarios as they are now. Changed shared helpers are only counted: they rarely change a result.
function Get-Results([string]$name) {
    $id = Get-ModId $name
    $file = Join-Path $StateDir "results\$id.json"
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    $saved = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable
    $deployed = Get-CurrentPrint $id
    $groups = [ordered]@{ current = @(); failing = @(); 'older game' = @(); 'older mod files' = @(); 'older scenarios' = @(); 'other mods changed' = @(); 'never run' = @() }
    $partial = @()
    $helpers = 0
    foreach ($scenario in $saved.Scenarios) {
        $entry = $saved.Results[$scenario]
        $run = $entry.LastRun
        if (-not $run) { $groups['never run'] += "$scenario ($($entry.LastSkip ?? 'not reached'))"; continue }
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
        if ($run.NotChecked) { $partial += "$scenario ($($run.NotChecked -join '; '))" }
    }
    return [pscustomobject]@{ Total = $saved.Scenarios.Count; Groups = $groups; Partial = $partial; Helpers = $helpers }
}

function Format-Results([string]$name, $results) {
    $counts = @($results.Groups.Keys | Where-Object { $_ -ne 'current' -and $results.Groups[$_] } | ForEach-Object { "$($results.Groups[$_].Count) $_" })
    if ($results.Helpers) { $counts += "$($results.Helpers) before the shared test helpers last changed" }
    '{0,-18} {1}/{2} passed on the current builds{3}' -f $name, $results.Groups.current.Count, $results.Total, $(if ($counts) { ': ' + ($counts -join ', ') })
}
