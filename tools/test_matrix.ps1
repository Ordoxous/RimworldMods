<#
.SYNOPSIS
Runs a mod's whole scenario suite, over as many headless GABS profiles as it takes, and reports what has passed on the
current builds.

.DESCRIPTION
No single profile runs a whole suite: scenarios for an optional mod or DLC skip without it. What each scenario needs is
declared in its code, and every test game writes that for its mods to ~/.gabs/rimworld/requirements. This reads it to choose
the fewest profiles before starting any: the one that can run the most, then the one that adds the most, and so on. Later
profiles run only the scenarios still missing. Scenarios that no headless profile can run are listed first, with what they
need, and no game is started for them. After the first start the file is current, so scenarios just added are planned too.

BridgeTools records every scenario's last run and last pass in ~/.gabs/rimworld/results, from any GABS game, with the game
version and a fingerprint of the mod's files. -Report reads those and starts nothing. A pass counts as current only when it
was on the installed game version and the mod files deployed now.

It uses GABS's one RimWorld slot, so it refuses to start while another session's test game runs, and it stops only the
games it started, by process id. Deploy the mod and BridgeTools first.

Exit codes: 0 nothing failed, 1 a scenario failed or a run broke, 3 the slot was taken.

.EXAMPLE
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod NatureTab
pwsh -NoProfile -File tools/test_matrix.ps1 -Report            # every mod
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod Tweaks -PlanOnly       # the profiles it would start, and what can't run
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod Tweaks -Requirements   # every requirement, with the profiles that meet it
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod MultiFloors -Only 'levels_mech_zone*,levels_wvc*'
#>
param(
    # Mod folder names in this repo, separated by commas. -Report without it covers every mod.
    [string]$Mod,
    [switch]$Report,
    # List the profiles that would be started and what can't run, without starting any
    [switch]$PlanOnly,
    # List what the scenarios need, by requirement, with the profiles that meet it. Starts nothing
    [switch]$Requirements,
    # Only scenarios with these names, or in these suites: separated by commas, * allowed
    [string]$Only,
    [string]$Suite,
    # Start with this profile, whatever the plan. The mod's own <mod>-headless checks it without its optional mods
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

# What each scenario needs, from the last test game that ran the mod, or nothing when none has
function Get-Requirements([string]$name) {
    $file = Join-Path $stateDir "requirements\$(Get-ModId $name).json"
    if (-not (Test-Path -LiteralPath $file)) { return }
    foreach ($scenario in (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json).Scenarios) {
        if (-not (Test-Wanted $scenario)) { continue }
        # An ability's mod is unknown until a game with it has run
        $needs = @($scenario.RequiresMod, $scenario.AbilityMod | Where-Object { $_ }) -join ','
        $unknown = if ($scenario.RequiresAbility -and -not $scenario.AbilityMod) { "whatever adds the ability $($scenario.RequiresAbility)" }
        [pscustomobject]@{ Name = $scenario.Name; Needs = $needs; Unknown = $unknown; NeedsWindow = $scenario.NeedsWindow }
    }
}

function Test-Wanted($scenario) {
    if (-not $Only -and -not $Suite) { return $true }
    foreach ($pattern in $Only.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) { if ($scenario.Name -like $pattern) { return $true } }
    foreach ($pattern in $Suite.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) { if ($scenario.Suites -like $pattern) { return $true } }
    return $false
}

function Test-Runs($profile, $scenario) { -not $scenario.NeedsWindow -and -not $scenario.Unknown -and (Test-Requires $profile $scenario.Needs) }

# The profiles to start, in order: each adds the most scenarios to those before it. On a tie, the shorter mod list.
function Get-Plan($profiles, $scenarios, [string]$first) {
    $left = @($scenarios)
    $rest = @($profiles)
    while ($left -and $rest) {
        $best = if ($first) { $rest | Where-Object Name -eq $first | ForEach-Object { $p = $_; [pscustomobject]@{ Profile = $p; Runs = @($left | Where-Object { Test-Runs $p $_ }) } } }
                else {
                    $rest | ForEach-Object { $p = $_; [pscustomobject]@{ Profile = $p; Runs = @($left | Where-Object { Test-Runs $p $_ }) } } |
                        Sort-Object @{ e = { $_.Runs.Count }; Descending = $true }, @{ e = { $_.Profile.Mods.Count } } | Select-Object -First 1
                }
        if (-not $first -and -not $best.Runs.Count) { break }
        $first = $null
        $best
        $ran = @($best.Runs.Name)
        $left = @($left | Where-Object { $ran -notcontains $_.Name })
        $rest = @($rest | Where-Object Name -ne $best.Profile.Name)
    }
}

# The scenarios no headless profile can run, by what they need
function Show-Blocked($profiles, $scenarios) {
    $long = @(Get-Profiles | Where-Object { $_.Mods.Count -gt $MaxMods })
    $blocked = foreach ($scenario in $scenarios) {
        if ($profiles | Where-Object { Test-Runs $_ $scenario }) { continue }
        # The requirements nothing meets are the ones to add to a profile; when each is met somewhere, it's the combination
        $alone = @($scenario.Needs.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries') | Where-Object { $need = $_; -not ($profiles | Where-Object { Test-Requires $_ $need }) })
        $why = if ($scenario.NeedsWindow) { 'a window' } elseif ($scenario.Unknown) { $scenario.Unknown }
               elseif ($alone) { $alone -join ' and ' } else { "$($scenario.Needs) together" }
        $has = $long | Where-Object { Test-Runs $_ $scenario } | Sort-Object { $_.Mods.Count } | Select-Object -Last 1
        if ($has) { $why += " (only $($has.Name) does, with $($has.Mods.Count) mods: pass -MaxMods to use it)" }
        [pscustomobject]@{ Why = $why; Name = $scenario.Name }
    }
    foreach ($group in $blocked | Group-Object Why) { Write-Host "  no headless profile has $($group.Name): $($group.Group.Name -join ', ')" }
}

function Show-Requirements([string]$name) {
    $id = Get-ModId $name
    $scenarios = @(Get-Requirements $name)
    if (-not $scenarios) { Write-Host "${name}: no requirements recorded yet; any test game with $id writes them"; return }
    $profiles = @(Get-Profiles | Where-Object { $_.Mods -contains $id })
    Write-Host "=== $name ($($scenarios.Count) scenarios)"
    foreach ($group in $scenarios | Group-Object { "$($_.Needs)|$($_.Unknown)|$($_.NeedsWindow)" } | Sort-Object Count -Descending) {
        $one = $group.Group[0]
        $needs = @($one.Needs -replace ',', ' + ' -replace '\|', ' or '; $one.Unknown; if ($one.NeedsWindow) { 'a window' }) | Where-Object { $_ }
        $met = @($profiles | Where-Object { Test-Runs $_ $one } | Sort-Object { $_.Mods.Count } | ForEach-Object Name)
        Write-Host ('  {0,3}  {1}' -f $group.Count, $(if ($needs) { $needs -join ' + ' } else { 'nothing but the mod' }))
        Write-Host "         profiles: $(if ($met) { $met -join ', ' } else { 'NONE' })"
        if (-not $met -or $group.Count -le 4) { Write-Host "         scenarios: $($group.Group.Name -join ', ')" }
    }
}

function Invoke-Matrix([string]$name) {
    $id = Get-ModId $name
    $profiles = @(Get-Profiles | Where-Object { $_.Mods -contains $id -and $_.Mods.Count -le $MaxMods })
    if (-not $profiles) { Write-Host "${name}: no headless profile loads $id"; return $false }
    if ($FirstProfile -and $profiles.Name -notcontains $FirstProfile) { throw "$FirstProfile isn't a headless profile that loads $id" }

    $scenarios = @(Get-Requirements $name)
    $known = Test-Path -LiteralPath (Join-Path $stateDir "requirements\$id.json")
    # Without the file, or for names it doesn't have yet, a first start is needed to learn what they need
    $fallback = $FirstProfile ? $FirstProfile : ($firstProfiles[$name] ?? "$($name.ToLowerInvariant())-headless")
    if ($profiles.Name -notcontains $fallback) { $fallback = ($profiles | Sort-Object { $_.Mods.Count } | Select-Object -First 1).Name }
    $plan = @(Get-Plan $profiles $scenarios $FirstProfile)
    if ($PlanOnly) {
        if (-not $known) { Write-Host "${name}: no requirements recorded yet; would start $fallback to learn them"; return $true }
        Write-Host "=== $name ($($scenarios.Count) scenarios)"
        $plan | ForEach-Object { Write-Host "  $($_.Profile.Name): $($_.Runs.Count) scenarios$(if ($_.Runs.Count -le 5) { " ($($_.Runs.Name -join ', '))" })" }
        Show-Blocked $profiles $scenarios
        return $true
    }

    $next = $plan ? $plan[0].Profile : $null
    if (-not $next -and (-not $known -or -not $scenarios)) { $next = $profiles | Where-Object Name -eq $fallback }
    if (-not $next) { Show-Blocked $profiles $scenarios; Write-Host '  nothing to run'; return $false }

    $ok = $true
    $tried = @()
    $done = @()        # names that ran, whatever the result
    while ($next -and $tried.Count -lt $MaxProfiles) {
        $tried += $next.Name
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $game = $null
        try {
            $game = Start-TestGame $next.Name
            if ($game) {
                $started = [int]$clock.Elapsed.TotalSeconds
                # Written by the game as it started, so scenarios just added or changed count from here on
                $scenarios = @(Get-Requirements $name)
                if ($tried.Count -eq 1) { Show-Blocked $profiles $scenarios }
                $arguments = @{ mod = $id; details = $true }
                $now = $next
                $wanted = @($scenarios | Where-Object { $done -notcontains $_.Name -and (Test-Runs $now $_) })
                if (-not $wanted) { Write-Host "  $($next.Name): nothing to run after all"; }
                else {
                    $arguments.names = $wanted.Name -join ' '
                    $run = Invoke-Bridge $game 'ordo/run_scenarios' $arguments $RunTimeoutSeconds
                    if (-not $run.results) { throw "the run returned no results: $($run.message)" }

                    $leaks = if ($run.leaked) { ", $($run.leaked) leaked" }
                    Write-Host "  $($next.Name): $($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped$leaks (ready in $started s, ran $([int]$clock.Elapsed.TotalSeconds - $started) s)"
                    foreach ($leak in $run.results | Where-Object leaks) { Write-Host "    LEAKED $($leak.name): $($leak.leaks -join '; ')" }
                    foreach ($unsaved in @($run.recorded.PSObject.Properties.Value) -like 'not recorded*') { Write-Host "    results $unsaved"; $ok = $false }
                    foreach ($failure in $run.results | Where-Object status -eq 'FAIL') {
                        $ok = $false
                        Write-Host "    FAIL $($failure.name): $(($failure.failures | ForEach-Object { ($_ -split "`n")[0] }) -join '; ')"
                    }
                    # A skip here means the requirement recorded is wrong: say so rather than try other profiles for it
                    foreach ($skip in $run.results | Where-Object status -eq 'skip') { $ok = $false; Write-Host "    SKIPPED $($skip.name): $($skip.reason), though its requirements are met" }
                    $done += $run.results.name
                }
            }
        } catch {
            $ok = $false
            Write-Host "  $($next.Name): $($_.Exception.Message)"
        } finally {
            if ($game) { Stop-TestGame $game }
        }

        $left = @($scenarios | Where-Object { $done -notcontains $_.Name })
        $next = Get-Plan @($profiles | Where-Object { $tried -notcontains $_.Name }) $left | Select-Object -First 1 -ExpandProperty Profile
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

if ($Requirements) {
    foreach ($name in $names) { Show-Requirements $name }
    exit 0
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
