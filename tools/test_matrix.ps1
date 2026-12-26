<#
.SYNOPSIS
Runs a mod's whole scenario suite, over as many headless GABS profiles as it takes, and reports what has passed on the
current builds.

.DESCRIPTION
No single profile runs a whole suite: scenarios for an optional mod or DLC skip without it. This starts the mod's own
headless profile, runs everything, then starts the profile that covers the most of what was skipped, and so on until no
profile covers any more. Later profiles run only the scenarios still missing.

BridgeTools records every scenario's last run and last pass in ~/.gabs/rimworld/results, from any GABS game, with the game
version and a fingerprint of the mod's files. -Report reads those and starts nothing. A pass counts as current only when it
was on the installed game version and the mod files deployed now.

It uses GABS's one RimWorld slot, so it refuses to start while another session's test game runs, and it stops only the
games it started, by process id. Deploy the mod and BridgeTools first.

Exit codes: 0 nothing failed, 1 a scenario failed or a run broke, 3 the slot was taken.

.EXAMPLE
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod NatureTab
pwsh -NoProfile -File tools/test_matrix.ps1 -Report            # every mod
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod Tweaks -PlanOnly
#>
param(
    # Mod folder names in this repo, separated by commas. -Report without it covers every mod.
    [string]$Mod,
    [switch]$Report,
    # List the profiles that could be used, without starting any
    [switch]$PlanOnly,
    # Start with this profile instead of <mod>-headless
    [string]$FirstProfile,
    # Profiles with longer mod lists (the player's whole list) take minutes to start and are left out
    [int]$MaxMods = 100,
    [int]$MaxProfiles = 20,
    [int]$StartTimeoutSeconds = 300,
    [int]$RunTimeoutSeconds = 900
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$gabsDir = Join-Path $HOME '.gabs'
$gabs = Join-Path $gabsDir 'gabs.exe'
$stateDir = Join-Path $gabsDir 'rimworld'
$gameDir = 'D:\SteamLibrary\steamapps\common\RimWorld'
$testDir = 'D:\RimWorldTest'
# Mods whose packageId isn't Ordo.<folder>, or whose own profile isn't <folder>-headless
$packageIds = @{ MultiFloors = 'telardo.multifloors' }
$firstProfiles = @{ MultiFloors = 'tweaks-multifloors-headless' }

function Get-ModId([string]$name) { $packageIds[$name] ?? "ordo.$($name.ToLowerInvariant())" }

# Must match ResultStore.Fingerprint in BridgeTools
function Get-Fingerprint([string]$dir) {
    if (-not (Test-Path -LiteralPath $dir)) { return $null }
    $files = [Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($file in [IO.Directory]::GetFiles($dir, '*', 'AllDirectories')) {
        $files[[IO.Path]::GetRelativePath($dir, $file).Replace('\', '/').ToLowerInvariant()] = $file
    }
    $hash = [Security.Cryptography.IncrementalHash]::CreateHash('SHA256')
    foreach ($entry in $files.GetEnumerator()) {
        $hash.AppendData([Text.Encoding]::UTF8.GetBytes($entry.Key + "`n"))
        $hash.AppendData([IO.File]::ReadAllBytes($entry.Value))
    }
    return [Convert]::ToHexString($hash.GetHashAndReset()).Substring(0, 16).ToLowerInvariant()
}

function Get-Profiles {
    $config = (Get-Content -LiteralPath (Join-Path $gabsDir 'config.json') -Raw | ConvertFrom-Json).games.rimworld.profiles
    foreach ($entry in $config.PSObject.Properties) {
        $data = @($entry.Value.args) -like '-savedatafolder=*' | Select-Object -First 1
        if (-not $data -or @($entry.Value.args) -notcontains '-Headless') { continue }
        $list = Join-Path ($data -replace '^-savedatafolder=', '') 'Config\ModsConfig.xml'
        if (-not (Test-Path -LiteralPath $list)) { continue }
        $mods = @(([xml][IO.File]::ReadAllText($list)).ModsConfigData.activeMods.li | ForEach-Object { ([string]$_).Trim().ToLowerInvariant() -replace '_steam$', '' })
        [pscustomobject]@{ Name = $entry.Name; Mods = $mods }
    }
}

# Whether a profile has every mod a scenario needs: "a,b" needs both, "a|b" either
function Test-Requires($profile, [string]$requires) {
    foreach ($group in $requires.ToLowerInvariant().Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) {
        if (-not ($group.Split('|', [StringSplitOptions]'TrimEntries') | Where-Object { $profile.Mods -contains $_ })) { return $false }
    }
    return $true
}

function Get-TestGame {
    $file = Join-Path $stateDir 'runtime.json'
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    $state = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if (-not $state.gamePid) { return $null }
    $process = Get-Process -Id $state.gamePid -ErrorAction SilentlyContinue
    if (-not $process -or $process.Path -notlike "$testDir\*") { return $null }
    return [pscustomobject]@{ Id = $process.Id; Profile = $state.profile; Port = $state.endpoint.port; Token = $state.endpoint.token; Started = $process.StartTime }
}

function Invoke-Bridge($game, [string]$tool, [hashtable]$arguments, [int]$seconds) {
    $arguments._rimBridgeTimeoutMs = $seconds * 1000
    & (Join-Path $PSScriptRoot 'gabp.ps1') $tool ($arguments | ConvertTo-Json -Compress) -Port $game.Port -Token $game.Token -TimeoutSeconds ($seconds + 30) |
        Out-String | ConvertFrom-Json -Depth 100
}

function Stop-TestGame($game) {
    # The id could have been reused, so check it is still the game started here
    $process = Get-Process -Id $game.Id -ErrorAction SilentlyContinue
    if ($process -and $process.Path -like "$testDir\*" -and $process.StartTime -eq $game.Started) {
        Stop-Process -Id $game.Id -Force -Confirm:$false
        [void]$process.WaitForExit(15000)
    }
}

# Starts a profile and waits for its test map. Returns nothing when the profile can't run now, such as without Steam.
function Start-TestGame([string]$profileName) {
    $sync = & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test_install.ps1') -Profile $profileName 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { Write-Host "  ${profileName}: $($sync.Trim())"; return $null }

    $before = Get-Date
    $output = & $gabs games start rimworld --profile $profileName 2>&1 | Out-String
    $game = $null
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try {
        while ($clock.Elapsed.TotalSeconds -lt $StartTimeoutSeconds) {
            $game = Get-TestGame
            if (-not $game -and $clock.Elapsed.TotalSeconds -gt 45) { throw "the game never started, or exited: $($output.Trim())" }
            if ($game -and ($game.Profile -ne $profileName -or $game.Started -lt $before.AddSeconds(-5))) {
                $other = $game; $game = $null
                throw "another session has the test game ($($other.Profile), pid $($other.Id))"
            }
            if ($game.Port) {
                try {
                    $state = Invoke-Bridge $game 'rimbridge/get_bridge_status' @{} 10
                    if ($state.state.programState -eq 'Playing' -and $state.state.playable -and -not $state.state.longEventPending) { return $game }
                } catch { }  # Not listening yet
            }
            Start-Sleep -Milliseconds 500
        }
        throw "no test map after $StartTimeoutSeconds s; see ~/.gabs/rimworld/launch.log"
    } catch {
        if ($game) { Stop-TestGame $game }
        throw
    }
}

function Invoke-Matrix([string]$name) {
    $id = Get-ModId $name
    $profiles = @(Get-Profiles | Where-Object { $_.Mods -contains $id -and $_.Mods.Count -le $MaxMods })
    if (-not $profiles) { Write-Host "${name}: no headless profile loads $id"; return $false }

    $first = if ($FirstProfile) { $FirstProfile } else { $firstProfiles[$name] ?? "$($name.ToLowerInvariant())-headless" }
    $next = $profiles | Where-Object Name -eq $first | Select-Object -First 1
    if (-not $next) {
        if ($FirstProfile) { throw "$FirstProfile isn't a headless profile that loads $id" }
        $next = $profiles | Sort-Object { $_.Mods.Count } | Select-Object -First 1
    }
    if ($PlanOnly) {
        Write-Host "${name}: starts with $($next.Name); may add: $(($profiles.Name | Where-Object { $_ -ne $next.Name }) -join ', ')"
        return $true
    }

    $ok = $true
    $tried = @()
    $missing = $null   # name -> its skipped result; null before the first run
    while ($next -and $tried.Count -lt $MaxProfiles) {
        $tried += $next.Name
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $game = $null
        try {
            $game = Start-TestGame $next.Name
            if ($game) {
                $started = [int]$clock.Elapsed.TotalSeconds
                $arguments = @{ mod = $id; details = $true }
                if ($missing) { $arguments.names = $missing.Keys -join ' ' }
                $run = Invoke-Bridge $game 'ordo/run_scenarios' $arguments $RunTimeoutSeconds
                if (-not $run.results) { throw "the run returned no results: $($run.message)" }

                $leaks = if ($run.leaked) { ", $($run.leaked) leaked" }
                Write-Host "  $($next.Name): $($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped$leaks (ready in $started s, ran $([int]$clock.Elapsed.TotalSeconds - $started) s)"
                foreach ($unsaved in @($run.recorded.PSObject.Properties.Value) -like 'not recorded*') { Write-Host "    results $unsaved"; $ok = $false }
                foreach ($failure in $run.results | Where-Object status -eq 'FAIL') {
                    $ok = $false
                    Write-Host "    FAIL $($failure.name): $(($failure.failures | ForEach-Object { ($_ -split "`n")[0] }) -join '; ')"
                }
                $missing = @{}
                foreach ($skip in $run.results | Where-Object status -eq 'skip') { $missing[$skip.name] = $skip }
            }
        } catch {
            $ok = $false
            Write-Host "  $($next.Name): $($_.Exception.Message)"
        } finally {
            if ($game) { Stop-TestGame $game }
        }

        # The profile that can run the most of what's missing. An ability's DLC isn't known from its name, so any DLC not
        # tried yet might bring it.
        $rest = $profiles | Where-Object { $tried -notcontains $_.Name }
        if ($null -eq $missing) { $next = $rest | Sort-Object { $_.Mods.Count } | Select-Object -First 1; continue }
        $triedDlcs = @($profiles | Where-Object { $tried -contains $_.Name } | ForEach-Object Mods | Where-Object { $_ -like 'ludeon.*' })
        $next = $rest | ForEach-Object {
            $candidate = $_
            $newDlc = [bool]($candidate.Mods | Where-Object { $_ -like 'ludeon.*' -and $triedDlcs -notcontains $_ })
            $covers = @($missing.Values | Where-Object {
                -not $_.needsWindow -and (Test-Requires $candidate ([string]$_.requiresMod)) -and (-not $_.requiresAbility -or $newDlc)
            }).Count
            [pscustomobject]@{ Profile = $candidate; Covers = $covers }
        } | Where-Object Covers -gt 0 | Sort-Object @{ e = 'Covers'; Descending = $true }, { $_.Profile.Mods.Count } | Select-Object -First 1 -ExpandProperty Profile
    }
    return $ok
}

function Show-Report([string]$name, [string]$version, [switch]$Full) {
    $id = Get-ModId $name
    $file = Join-Path $stateDir "results\$id.json"
    if (-not (Test-Path -LiteralPath $file)) { Write-Host ('{0,-18} no recorded runs' -f $name); return }
    $saved = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable
    $deployed = Get-Fingerprint (Join-Path $gameDir "Mods\$name")
    $groups = [ordered]@{ current = @(); failing = @(); 'older game' = @(); 'older mod files' = @(); 'never run' = @() }
    $partial = @()
    foreach ($scenario in $saved.Scenarios) {
        $entry = $saved.Results[$scenario]
        $run = $entry.LastRun
        if (-not $run) { $groups['never run'] += "$scenario ($($entry.LastSkip ?? 'not reached'))"; continue }
        $when = "$(([datetime]$run.At).ToLocalTime().ToString('yyyy-MM-dd')), $($run.Profile)"
        if ($run.Status -ne 'pass') { $groups.failing += "$scenario ($when)" }
        elseif ($run.Game -ne $version) { $groups['older game'] += "$scenario ($when, $($run.Game))" }
        elseif ($run.Fingerprint -ne $deployed) { $groups['older mod files'] += "$scenario ($when)" }
        else { $groups.current += $scenario }
        if ($run.NotChecked) { $partial += "$scenario ($($run.NotChecked -join '; '))" }
    }
    $counts = $groups.Keys | Where-Object { $_ -ne 'current' -and $groups[$_] } | ForEach-Object { "$($groups[$_].Count) $_" }
    Write-Host ('{0,-18} {1}/{2} passed on the current builds{3}' -f $name, $groups.current.Count, $saved.Scenarios.Count, $(if ($counts) { ': ' + ($counts -join ', ') }))
    if ($Full) {
        foreach ($key in $groups.Keys | Where-Object { $_ -ne 'current' }) { $groups[$key] | ForEach-Object { Write-Host "    ${key}: $_" } }
        $partial | ForEach-Object { Write-Host "    passed in part: $_" }
    }
}

$version = (Get-Content -LiteralPath (Join-Path $gameDir 'Version.txt') -TotalCount 1).Trim()
$names = if ($Mod) { $Mod.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries') } else {
    Get-ChildItem -LiteralPath $root -Directory | Where-Object { Test-Path (Join-Path $_.FullName "$($_.Name).csproj") } | ForEach-Object Name
}
foreach ($name in $names) {
    if (-not (Test-Path (Join-Path $root "$name\$name.csproj"))) { throw "No mod folder called $name" }
}

$passed = $true
if (-not $Report) {
    if (-not $Mod) { throw 'Pass -Mod, or -Report for every mod.' }
    if (-not $PlanOnly -and ($busy = Get-TestGame)) {
        Write-Host "The test slot is taken: $($busy.Profile), pid $($busy.Id), since $($busy.Started.ToString('HH:mm')). It may be another session's, so it was left alone."
        exit 3
    }
    foreach ($name in $names) {
        if (-not $PlanOnly) { Write-Host "=== $name" }
        if (-not (Invoke-Matrix $name)) { $passed = $false }
    }
    if ($PlanOnly) { exit 0 }
    Write-Host ''
}

Write-Host "Game $version"
foreach ($name in $names) { Show-Report $name $version -Full:([bool]$Mod) }
exit ($passed ? 0 : 1)
