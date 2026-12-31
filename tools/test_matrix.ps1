<#
.SYNOPSIS
Runs the whole scenario suites of one or more mods, over as few headless profiles as it takes and several games at a time, and
reports what has passed on the current builds.

.DESCRIPTION
No single profile runs a whole suite: scenarios for an optional mod or DLC skip without it. What each scenario needs is
declared in its code, and every test game writes that for its mods to ~/.gabs/rimworld/requirements. This reads it to choose
the fewest profiles for all the mods asked for, before starting any: the one that can run the most, then the one that adds the
most, and so on. A scenario runs where the fewest of our other mods are loaded, so a mod is still tested on its own. Scenarios
that no profile can run are listed with what they need, and no game is started for them. Those that need a window only run with
-Windowed, in a windowed game, one of those at a time; tools/return_focus.ps1 gives focus back when its window takes it. As a game starts it brings
the file up to date, so scenarios just added are planned too.

Starting a game takes 15 to 45 s and most runs a few, so up to 4 games run at once, over all sessions together (1 while the
player's own game runs, and fewer when memory is short). Sessions running this at the same time share them. The games are started
directly, not through GABS, each with its own port, profile and output file (~/.gabs/rimworld/logs/launch-<profile>.<slot>.log),
and end with this script even when it's killed.

BridgeTools records every scenario's last runs in ~/.gabs/rimworld/results, from any test game in any slot, one for each of the last
builds. -Report reads those and starts nothing. A pass counts as current only when it was on the installed game version, the
builds deployed to this slot now (the mod, and the mods the scenario needs), and the scenarios as they are now.

It uses this session's test slot (its own install; see Slots in common.ps1) and holds it from start to end. Two games can't share a
profile's data folder, so a profile in use in another slot is run later. Deploy the mod and BridgeTools first, or pass -Deploy to
build and deploy both from this checkout; it says which builds in the slot aren't from this session and checkout.

Exit codes: 0 nothing failed, 1 a scenario failed or a run broke, 3 no slot was free.

.EXAMPLE
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod NatureTab
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod NatureTab -Only new_scenario -Repeat 10
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod NatureTab -Only new_scenario -Seed 7
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod All -Stale          # whatever hasn't passed on the current builds
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod All -Stale -Windowed   # the same, with the scenarios that need a window
pwsh -NoProfile -File tools/test_matrix.ps1 -Changed -Deploy   # what the work since master affects
pwsh -NoProfile -File tools/test_matrix.ps1 -Report            # every mod
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod Tweaks -PlanOnly       # the profiles it would start, and what can't run
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod Tweaks -Requirements   # every requirement, with the profiles that meet it
pwsh -NoProfile -File tools/test_matrix.ps1 -Mod MultiFloors -Only 'levels_mech_zone*,levels_wvc*'
#>
param(
    # Mod folder names in this repo, separated by commas, or All. -Report without it covers every mod.
    [string]$Mod,
    [switch]$Report,
    # Build and deploy the mods and BridgeTools from this checkout first
    [switch]$Deploy,
    # Only scenarios that haven't passed on the current builds
    [switch]$Stale,
    # Only what differs from master affects, committed or not: every scenario of the mods changed and of those that depend on them,
    # and other mods' scenarios that need one of them. Without -Mod, looks at every mod
    [switch]$Changed,
    # Also run the scenarios that need a window, in windowed games
    [switch]$Windowed,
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
    # For the test adapter in tools/ScenarioTests: only the scenarios in this file, one <Mod>/<name> a line, with what happens written
    # to the other as a line of JSON each
    [string]$TestsFile,
    [string]$EventsFile,
    # Leave the game running after a run that took just one, headless, and passed, for the next run with -Keep on the same builds. It
    # ends after $KeepMinutes unused, or when anything else needs its place
    [switch]$Keep,
    # Runs one game at a time, without a time limit, and holds its scenarios until a debugger is attached to it
    [switch]$WaitForDebugger,
    # Run each scenario this many times in its game, to find one that only fails now and then. Do it for new and changed ones
    [ValidateRange(1, 1000)] [int]$Repeat = 1,
    # The random seed of each scenario's first run; every repeat takes the next. Replays a failure that names its seed
    [ValidateRange(1, 1000000)] [int]$Seed = 1,
    # At most this many games at a time, below the limit for all sessions. Each takes one or two cores and under 1 GB
    [int]$Parallel = 0,
    [int]$StartTimeoutSeconds = 300,
    [int]$RunTimeoutSeconds = 900
)

if ($WaitForDebugger) { $Parallel = 1; $RunTimeoutSeconds = 86400 }   # Time stands still at a breakpoint
$testKeys = if ($TestsFile) { [Collections.Generic.HashSet[string]]::new([string[]]@(Get-Content -LiteralPath $TestsFile)) }
function Write-Event($what) { if ($EventsFile) { [IO.File]::AppendAllText($EventsFile, ($what | ConvertTo-Json -Compress -Depth 10) + "`n") } }

# Repeats take longer, up to an hour
if (-not $WaitForDebugger -and -not $PSBoundParameters.ContainsKey("RunTimeoutSeconds")) { $RunTimeoutSeconds = [math]::Min(3600, $RunTimeoutSeconds * $Repeat) }

$KeepMinutes = 10
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
. (Join-Path $PSScriptRoot 'results.ps1')
# Mods whose own profile isn't <folder>-headless
$firstProfiles = @{ MultiFloors = 'tweaks-multifloors-headless' }

function Get-Profiles {
    $config = (Get-Content -LiteralPath (Join-Path $GabsDir 'config.json') -Raw | ConvertFrom-Json).games.rimworld.profiles
    foreach ($entry in $config.PSObject.Properties) {
        $data = @($entry.Value.args) -like '-savedatafolder=*' | Select-Object -First 1
        $window = @($entry.Value.args) -notcontains '-Headless'
        # Those with only a windowed variant are for profiling and showcases
        if (-not $data -or ($window -and -not (($Windowed -or $Requirements) -and $config."$($entry.Name)-headless"))) { continue }
        $list = Join-Path ($data -replace '^-savedatafolder=', '') 'Config\ModsConfig.xml'
        if (-not (Test-Path -LiteralPath $list)) { continue }
        $mods = @(([xml][IO.File]::ReadAllText($list)).ModsConfigData.activeMods.li | ForEach-Object { ([string]$_).Trim().ToLowerInvariant() -replace '_steam$', '' })
        [pscustomobject]@{ Name = $entry.Name; Windowed = $window; Mods = $mods; Args = @($entry.Value.args); Data = ($data -replace '^-savedatafolder=', '') }
    }
}

# Whether a profile has every mod a scenario needs: "a,b" needs both, "a|b" either
function Test-Requires($profile, [string]$requires) {
    foreach ($group in $requires.ToLowerInvariant().Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) {
        if (-not ($group.Split('|', [StringSplitOptions]'TrimEntries') | Where-Object { $profile.Mods -contains $_ })) { return $false }
    }
    return $true
}

# What each scenario needs, from the last test game that ran the mod, or nothing when none has
function Get-Requirements([string]$name) {
    # As in the slot's bridge tools; before a game has run with those, as in the last that ran anywhere
    $id = Get-ModId $name
    $file = Join-Path $StateDir "requirements\$id@$((Get-Install).TestCode[$id]).json"
    if (-not (Test-Path -LiteralPath $file)) { $file = Join-Path $StateDir "requirements\$id.json" }
    if (-not (Test-Path -LiteralPath $file)) { return }
    $current = if ($Stale) { $results = Get-Results $name; if ($results) { $results.Groups.current } }
    foreach ($scenario in (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json).Scenarios) {
        if ($current -contains $scenario.Name) { continue }
        if (-not (Test-Wanted $scenario $name)) { continue }
        # An ability's mod is unknown until a game with it has run, unless the scenario names it
        $needs = @($scenario.RequiresMod, $scenario.AbilityMod | Where-Object { $_ }) -join ','
        $unknown = if ($scenario.RequiresAbility -and -not $scenario.AbilityMod -and -not $scenario.RequiresMod) { "whatever adds the ability $($scenario.RequiresAbility)" }
        if ($Changed -and $changes.Mods -notcontains $name -and -not ($needs.ToLowerInvariant().Split(',|'.ToCharArray(), [StringSplitOptions]'RemoveEmptyEntries, TrimEntries') | Where-Object { $changes.Ids -contains $_ })) { continue }
        [pscustomobject]@{ Mod = $name; Id = (Get-ModId $name); Key = "$name/$($scenario.Name)"; Hosts = $null; Name = $scenario.Name; Needs = $needs; Unknown = $unknown; NeedsWindow = $scenario.NeedsWindow }
    }
}

function Test-Wanted($scenario, [string]$mod) {
    if ($testKeys) { return $testKeys.Contains("$mod/$($scenario.Name)") }
    if (-not $Only -and -not $Suite) { return $true }
    foreach ($pattern in $Only.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) { if ($scenario.Name -like $pattern) { return $true } }
    foreach ($pattern in $Suite.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) { if ($scenario.Suites -like $pattern) { return $true } }
    return $false
}

# Whether a profile can run a scenario at all
function Test-Runs($profile, $scenario) { [bool]$scenario.NeedsWindow -eq $profile.Windowed -and -not $scenario.Unknown -and (Test-Requires $profile "$($scenario.Id),$($scenario.Needs)") }

# The profiles to run a scenario in: of those that can, the ones with the fewest of our own mods that it doesn't need
# In a profile that several of our mods share, by "sharedFor" in profiles.json, they don't count for scenarios of
# others that need that mod
$hosts = @{}
$sharedFor = @{}
(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'profiles\profiles.json') -Raw | ConvertFrom-Json).PSObject.Properties | Where-Object { $_.Value.sharedFor } | ForEach-Object { $sharedFor[$_.Name] = $_.Value.sharedFor }
function Get-Hosts($profiles, $scenario) {
    if ($scenario.Unknown) { return }
    $key = "$($scenario.Id)|$($scenario.Needs)|$($scenario.NeedsWindow)"
    if (-not $hosts.ContainsKey($key)) { $hosts[$key] = @(Find-Hosts $profiles $scenario) }
    $hosts[$key]
}
function Find-Hosts($profiles, $scenario) {
    $able = @($profiles | Where-Object { Test-Runs $_ $scenario })
    if (-not $able) { return }
    $needed = @($scenario.Id) + ($scenario.Needs.ToLowerInvariant() -split '[,|]' | ForEach-Object Trim)
    $extra = @{}
    foreach ($profile in $able) { $extra[$profile.Name] = $needed[1..99] -contains $sharedFor[$profile.Name -replace '-headless$', ''] ? 0 : @($profile.Mods | Where-Object { (Test-OurMod $_) -and $needed -notcontains $_ }).Count }
    $least = ($extra.Values | Measure-Object -Minimum).Minimum
    $able.Name | Where-Object { $extra[$_] -eq $least }
}

# The profile that runs the most of these scenarios, and those. On a tie, the shorter mod list.
function Get-Best($profiles, $scenarios) {
    $best = $null
    foreach ($profile in $profiles) {
        $runs = @($scenarios | Where-Object { $_.Hosts -contains $profile.Name })
        if ($runs -and (-not $best -or $runs.Count -gt $best.Runs.Count -or ($runs.Count -eq $best.Runs.Count -and $profile.Mods.Count -lt $best.Profile.Mods.Count))) {
            $best = [pscustomobject]@{ Profile = $profile; Runs = $runs }
        }
    }
    return $best
}

# The scenarios no profile can run, by what they need
function Show-Blocked($profiles, $scenarios, [string]$name) {
    $kind = $Windowed ? 'profile' : 'headless profile'
    $long = @(Get-Profiles | Where-Object { $_.Mods.Count -gt $MaxMods })
    $blocked = foreach ($scenario in $scenarios) {
        if ($profiles | Where-Object { Test-Runs $_ $scenario }) { continue }
        # The requirements nothing meets are the ones to add to a profile; when each is met somewhere, it's the combination
        $alone = @($scenario.Needs.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries') | Where-Object { $need = $_; -not ($profiles | Where-Object { Test-Requires $_ $need }) })
        $why = if ($scenario.NeedsWindow -and -not $Windowed) { 'a window (pass -Windowed)' } elseif ($scenario.Unknown) { $scenario.Unknown }
               elseif ($alone) { $alone -join ' and ' } else { "$($scenario.Needs) together" }
        $has = $long | Where-Object { Test-Runs $_ $scenario } | Sort-Object { $_.Mods.Count } | Select-Object -Last 1
        if ($has) { $why += " (only $($has.Name) does, with $($has.Mods.Count) mods: pass -MaxMods to use it)" }
        Write-Event @{ event = 'result'; test = $scenario.Key; status = 'skip'; reason = "No $kind has $why" }
        [pscustomobject]@{ Why = $why; Name = $scenario.Name }
    }
    foreach ($group in $blocked | Group-Object Why) { Write-Host "  ${name}: no $kind has $($group.Name): $($group.Group.Name -join ', ')" }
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

# --- Games ---

# A process put in a job here ends when this script does, however it ends, so no test game is left behind
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class GameJob
{
    [StructLayout(LayoutKind.Sequential)] struct Basic { public long A, B; public uint Flags; public UIntPtr C, D; public uint E; public UIntPtr F; public uint G, H; }
    [StructLayout(LayoutKind.Sequential)] struct Extended { public Basic Basic; public ulong I1, I2, I3, I4, I5, I6; public UIntPtr M1, M2, M3, M4; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int kind, ref Extended info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    static void Limit(IntPtr job, uint flags)
    {
        var info = new Extended();
        info.Basic.Flags = flags;
        if (!SetInformationJobObject(job, 9, ref info, Marshal.SizeOf<Extended>())) throw new System.ComponentModel.Win32Exception();
    }
    public static IntPtr Add(IntPtr process)
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        Limit(job, 0x2000); // Kill on close
        if (!AssignProcessToJobObject(job, process)) throw new System.ComponentModel.Win32Exception();
        return job;
    }
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);
    // Whether processes started now get this script's output. A game that is kept would hold it open, and whoever reads it would wait
    public static void ShareOutput(bool share) { for (var which = -12; which <= -10; which++) SetHandleInformation(GetStdHandle(which), 1, share ? 1u : 0u); }
    // Lets the game outlive the script
    public static void Release(IntPtr job) { Limit(job, 0); }
}
'@

function Get-FreePort {
    $used = @([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port) + @($script:running.Port)
    # Below the range Windows hands out by itself, and past the bridge's own 5174
    (5100 + 100 * $SlotNumber)..(5199 + 100 * $SlotNumber) | Where-Object { $used -notcontains $_ } | Select-Object -First 1
}

# What a profile's game loads now: a kept game with the same is as good as a new one
function Get-LoadPrint($profile) {
    $parts = @($GameVersion, [IO.File]::ReadAllText((Join-Path $profile.Data 'Config\ModsConfig.xml')), (Get-Fingerprint (Join-Path $TestGameDir 'BridgeTools\Ordo')))
    foreach ($id in $profile.Mods | Where-Object { $_ -notlike 'ludeon.*' }) { $parts += "$id $((Test-OurMod $id) -and (Get-Install).ModDirs[$id] ? (Get-Fingerprint (Get-Install).ModDirs[$id]) : (Get-CurrentPrint $id))" }
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($parts -join "`n")))
}

# The game kept in this slot, when it loaded what is deployed now and can run some of these scenarios. Stops it otherwise.
function Use-KeptGame($profiles, $scenarios) {
    $slot = Get-Slot $SlotNumber
    $kept = Get-KeptGame $slot
    if (-not $kept) { return }
    $profile = $profiles | Where-Object Name -eq $kept.Profile
    $runs = @($scenarios | Where-Object { $_.Hosts -contains $kept.Profile })
    if (-not $Keep -or -not $runs -or -not $profile -or (Get-LoadPrint $profile) -ne $kept.Print) { Invoke-Exclusive { Stop-KeptGame $slot }; return }
    $process = Get-Process -Id $kept.Id
    $job = [GameJob]::Add($process.Handle)   # From here it ends with this script
    Invoke-Exclusive { Clear-KeptGame $slot }
    try { [void](& (Join-Path $PSScriptRoot 'gabp.ps1') 'ordo/keep_game' '{"minutes":0}' -Port $kept.Port -Token $kept.Token -TimeoutSeconds 10) }
    catch { if (-not $process.HasExited) { $process.Kill() }; return }
    Write-Host "  $($profile.Name) is still running (pid $($kept.Id)) with these builds"
    [pscustomobject]@{ Process = $process; GameJob = $job; Print = $kept.Print; Profile = $profile; Port = $kept.Port; Token = $kept.Token; Log = $kept.Log; Runs = $runs; Clock = [Diagnostics.Stopwatch]::StartNew(); Started = 0; Job = (Start-ThreadJob { }); Waiting = $true; Failed = $false; Progress = $null; Read = 0; Sent = [Collections.Generic.HashSet[string]]::new() }
}

function Save-Game($game) {
    [void](& (Join-Path $PSScriptRoot 'gabp.ps1') 'ordo/keep_game' "{`"minutes`":$KeepMinutes}" -Port $game.Port -Token $game.Token -TimeoutSeconds 10)
    Set-KeptGame (Get-Slot $SlotNumber) ([ordered]@{ Id = $game.Process.Id; Started = $game.Process.StartTime.ToUniversalTime().Ticks; Profile = $game.Profile.Name; Port = $game.Port; Token = $game.Token; Log = $game.Log; Print = $game.Print })
    [GameJob]::Release($game.GameJob)
    Remove-Job $game.Job -Force
    Remove-Progress $game
    Write-Host "  $($game.Profile.Name) stays running for $KeepMinutes minutes, for the next run"
}

# Starts a profile the way GABS does: the bridge takes its port and token from these variables
function Start-Game($best) {
    $port = Get-FreePort
    $token = [guid]::NewGuid().ToString('N')
    $logs = Join-Path $StateDir 'logs'
    [void](New-Item -ItemType Directory -Force -Path $logs)
    $log = Join-Path $logs "launch-$($best.Profile.Name).$SlotNumber.log"
    # Counted and started in one go, so sessions together stay within the limit
    $process = Invoke-Exclusive {
        $script:why = Get-GameProblem $best.Profile.Data
        # Watching before the window appears; it ends by itself, up to 4 minutes later. Not in this folder, which a process working
        # in it keeps from being deleted: removing a worktree soon after a windowed run failed
        if (-not $why -and $best.Profile.Windowed) { [void](Start-Process pwsh -ArgumentList '-NoProfile', '-File', "`"$(Join-Path $PSScriptRoot 'return_focus.ps1')`"" -WorkingDirectory $StateDir -WindowStyle Hidden -PassThru) }
        if ($why) { return }
        [GameJob]::ShareOutput($false)
        try { Start-Process (Join-Path $TestGameDir 'RimWorld.exe') -ArgumentList ($best.Profile.Args | ForEach-Object { "`"$_`"" }) -WorkingDirectory $TestGameDir -PassThru -WindowStyle ($best.Profile.Windowed ? 'Normal' : 'Hidden') `
        -Environment @{ GABS_GAME_ID = 'rimworld'; GABP_SERVER_PORT = "$port"; GABP_TOKEN = $token; ORDO_TEST_GAME = '1' } -RedirectStandardOutput $log -RedirectStandardError "$log.err" } finally { [GameJob]::ShareOutput($true) }
    }
    if (-not $process) { return $null }
    $game = [pscustomobject]@{ Process = $process; Profile = $best.Profile; Port = $port; Token = $token; Log = $log; Runs = @($best.Runs); Clock = [Diagnostics.Stopwatch]::StartNew(); Started = 0; Job = $null; Waiting = $true; GameJob = $null; Print = $(if ($Keep) { Get-LoadPrint $best.Profile }); Failed = $false; Progress = $null; Read = 0; Sent = [Collections.Generic.HashSet[string]]::new() }
    try {
        $game.GameJob = [GameJob]::Add($process.Handle)
        $game.Job = Start-ThreadJob -ThrottleLimit 32 -ArgumentList $PSScriptRoot, $port, $token, $process, $StartTimeoutSeconds, $log -ScriptBlock {
            param($tools, $port, $token, $process, $seconds, $log)
            $ErrorActionPreference = 'Stop'
            $clock = [Diagnostics.Stopwatch]::StartNew()
            while ($clock.Elapsed.TotalSeconds -lt $seconds) {
                if ($process.HasExited) { throw "the game exited; see $log" }
                try {
                    $state = (& (Join-Path $tools 'gabp.ps1') 'rimbridge/get_bridge_status' '{"_rimBridgeTimeoutMs":10000}' -Port $port -Token $token -TimeoutSeconds 40 | Out-String | ConvertFrom-Json -Depth 100).state
                    if ($state.programState -eq 'Playing' -and $state.playable -and -not $state.longEventPending) { return }
                } catch { }  # Not listening yet
                Start-Sleep -Milliseconds 300
            }
            throw "no test map after $seconds s; see $log"
        }
    } catch { Stop-Game $game; throw }
    return $game
}

function Remove-Progress($game) {
    if ($game.Progress) { [IO.Directory]::GetFiles((Split-Path $game.Progress), "$(Split-Path -Leaf $game.Progress).*") | ForEach-Object { [IO.File]::Delete($_) } }
}

function Stop-Game($game) {
    if ($game.Job) { Remove-Job $game.Job -Force }
    if (-not $game.Process.HasExited) { $game.Process.Kill(); [void]$game.Process.WaitForExit(15000) }
    Remove-Progress $game
}

function Wait-Debugger($game) {
    Write-Event @{ event = 'debug'; pid = $game.Process.Id }
    Write-Host "  $($game.Profile.Name) is ready; waiting for a debugger on pid $($game.Process.Id)"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $game.Process.HasExited -and $clock.Elapsed.TotalSeconds -lt 120) {
        if ((& (Join-Path $PSScriptRoot 'gabp.ps1') 'ordo/runtime_info' '{"mod":"BridgeTools"}' -Port $game.Port -Token $game.Token -TimeoutSeconds 40 | Out-String | ConvertFrom-Json -Depth 100).debuggerAttached) { return }
        Start-Sleep -Milliseconds 300
    }
    Write-Host "  no debugger was attached to $($game.Profile.Name) in time; running without"
}

# Runs the scenarios, one mod after another, in the background. Each output is a mod's result.
function Start-Run($game) {
    $game.Progress = Join-Path $StateDir "logs\progress-$PID-$($game.Profile.Name)"
    $requests = foreach ($group in $game.Runs | Group-Object Mod) {
        $file = "$($game.Progress).$($group.Name).jsonl"
        [IO.File]::WriteAllText($file, '')
        [pscustomobject]@{ Mod = $group.Name; Arguments = @{ progressFile = $file; mod = $group.Group[0].Id; details = $true; names = $group.Group.Name -join ' '; repeat = $Repeat; seed = $Seed; _rimBridgeTimeoutMs = $RunTimeoutSeconds * 1000 } | ConvertTo-Json -Compress }
    }
    $game.Waiting = $false
    Remove-Job $game.Job -Force
    $game.Job = Start-ThreadJob -ThrottleLimit 32 -ArgumentList $PSScriptRoot, $game.Port, $game.Token, $requests, ($RunTimeoutSeconds + 30) -ScriptBlock {
        param($tools, $port, $token, $requests, $seconds)
        $ErrorActionPreference = 'Stop'
        foreach ($request in $requests) {
            $run = & (Join-Path $tools 'gabp.ps1') 'ordo/run_scenarios' $request.Arguments -Port $port -Token $token -TimeoutSeconds $seconds | Out-String | ConvertFrom-Json -Depth 100
            [pscustomobject]@{ Mod = $request.Mod; Run = $run }
        }
    }
}

# --- The matrix ---

# Every scenario asked for, with the profiles to run it in
function Get-Scenarios($profiles, [string[]]$mods) {
    foreach ($name in $mods) {
        foreach ($scenario in Get-Requirements $name) { $scenario.Hosts = @(Get-Hosts $profiles $scenario); $scenario }
    }
}

# Profiles to start only to learn what a mod's scenarios need: it has no file yet, or no scenario by the names asked for
function Get-Unknown($profiles, $scenarios) {
    foreach ($name in $names) {
        $id = Get-ModId $name
        $known = Test-Path -LiteralPath (Join-Path $StateDir "requirements\$id.json")
        if ($known -and ($Stale -or -not ($Only -or $Suite -or $TestsFile) -or @($scenarios.Mod) -contains $name)) { continue }
        $able = @($profiles | Where-Object { $_.Mods -contains $id -and -not $_.Windowed })
        if (-not $able) { continue }
        $usual = $firstProfiles[$name] ?? "$($name.ToLowerInvariant())-headless"
        [pscustomobject]@{ Mod = $name; Profile = ($able | Where-Object Name -eq $usual) ?? ($able | Sort-Object { $_.Mods.Count } | Select-Object -First 1); Runs = @() }
    }
}

function Show-Plan($profiles, $scenarios) {
    Get-Unknown $profiles $scenarios | ForEach-Object { Write-Host "$($_.Mod): no such requirements recorded yet; would start $($_.Profile.Name) to learn them" }
    $left = @($scenarios); $rest = @($profiles); $count = 0
    while ($best = Get-Best $rest $left) {
        $count++
        $mods = ($best.Runs | Group-Object Mod | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', '
        Write-Host "  $($best.Profile.Name): $mods$(if ($best.Runs.Count -le 5) { " ($($best.Runs.Name -join ', '))" })"
        $left = @($left | Where-Object { $best.Runs.Key -notcontains $_.Key })
        $rest = @($rest | Where-Object Name -ne $best.Profile.Name)
    }
    Write-Host "$count games for $(@($scenarios).Count - $left.Count) scenarios"
}

function Write-Result($game, [string]$mod, $one) {
    if (-not $game.Sent.Add("$mod/$($one.name)")) { return }
    Write-Event @{ event = 'result'; test = "$mod/$($one.name)"; status = $one.status; seconds = $one.seconds; profile = $game.Profile.Name; reason = $one.reason
        failures = @($one.failures | Where-Object { $_ }); leaks = @($one.leaks | Where-Object { $_ }); notChecked = @($one.notChecked | Where-Object { $_ }) }
}

# Passes on what each scenario did as it ends, from the file the game writes for each mod
function Read-Progress($game) {
    if (-not $EventsFile -or -not $game.Progress) { return }
    $lines = foreach ($mod in @($game.Runs.Mod | Select-Object -Unique)) {
        $stream = [IO.File]::Open("$($game.Progress).$mod.jsonl", 'Open', 'Read', 'ReadWrite, Delete')
        try { $text = [IO.StreamReader]::new($stream).ReadToEnd() } finally { $stream.Dispose() }
        # The last line may still be being written
        $text.Substring(0, $text.LastIndexOf("`n") + 1).Split("`n", [StringSplitOptions]::RemoveEmptyEntries) | ForEach-Object { [pscustomobject]@{ Mod = $mod; Line = $_ } }
    }
    foreach ($line in @($lines | Where-Object { $_ }) | Select-Object -Skip $game.Read) {
        $game.Read++
        $one = $line.Line | ConvertFrom-Json
        if ($one.status -eq 'running') { Write-Event @{ event = 'start'; test = "$($line.Mod)/$($one.name)" } } else { Write-Result $game $line.Mod $one }
    }
}

function Write-Run($game, $result) {
    $run = $result.Run
    if (-not $run.results) {
        # What it did finish, and which one was cut off, which the game writes just after it answers
        Start-Sleep -Milliseconds 500
        Read-Progress $game
        Write-Host "    $($result.Mod): the run returned no results: $($run.message)"; $script:ok = $false; $game.Failed = $true; return
    }
    $leaks = if ($run.leaked) { ", $($run.leaked) leaked" }
    Write-Host "    $($result.Mod): $($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped$leaks"
    foreach ($leak in $run.results | Where-Object leaks) { Write-Host "      LEAKED $($leak.name): $($leak.leaks -join '; ')" }
    foreach ($unsaved in @($run.recorded.PSObject.Properties.Value) -like 'not recorded*') { Write-Host "      results $unsaved"; $script:ok = $false }
    foreach ($one in $run.results) { Write-Result $game $result.Mod $one }
    if ($run.failed -or $run.leaked) { $game.Failed = $true }
    foreach ($failure in $run.results | Where-Object status -eq 'FAIL') {
        $script:ok = $false
        Write-Host "      FAIL $($failure.name)$(if ($failure.runs) { " in $($failure.failedRuns) of $($failure.runs) runs" }): $(($failure.failures | ForEach-Object { ($_ -split "`n")[0] }) -join '; ')"
    }
    # A skip here means the requirement recorded is wrong: say so rather than try other profiles for it
    foreach ($skip in $run.results | Where-Object status -eq 'skip') { $script:ok = $false; Write-Host "      SKIPPED $($skip.name): $($skip.reason), though its requirements are met" }
}

# Runs everything, several games at a time. Each profile starts at most once.
function Invoke-Matrix($profiles) {
    $script:ok = $true
    $script:running = [Collections.Generic.List[object]]::new()
    $scenarios = @(Get-Scenarios $profiles $names)
    $queue = [Collections.Generic.Queue[object]]::new()
    if ($FirstProfile) {
        $first = $profiles | Where-Object Name -eq $FirstProfile
        $queue.Enqueue([pscustomobject]@{ Profile = $first; Runs = @($scenarios | Where-Object { Test-Runs $first $_ }) })
    }
    Get-Unknown $profiles $scenarios | Group-Object { $_.Profile.Name } | ForEach-Object { if ($_.Name -ne $FirstProfile) { $queue.Enqueue($_.Group[0]) } }
    $tried = [Collections.Generic.HashSet[string]]::new()
    $taken = [Collections.Generic.HashSet[string]]::new()   # scenarios given to a game, whatever came of them
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $games = 0; $startSeconds = 0
    $look = $true   # whether there may be another game to start
    $retry = [Diagnostics.Stopwatch]::StartNew(); $pause = 0   # when to look again after finding no room
    $said = $null
    if ($game = Use-KeptGame $profiles $scenarios) {
        [void]$tried.Add($game.Profile.Name)
        $game.Runs | ForEach-Object { [void]$taken.Add($_.Key) }
        $running.Add($game)
        $games++
    }
    try {
        while ($true) {
            while ($look -and $running.Count -lt $Parallel -and $retry.Elapsed.TotalSeconds -ge $pause) {
                $pause = 0
                # Sessions running this at once share the games
                $sharing = @(Get-Slots | Where-Object { (Get-SlotHolder $_).Script }).Count
                if ($running.Count -and $running.Count -ge [math]::Ceiling((Get-GameLimit) / [math]::Max(1, $sharing))) { $retry.Restart(); $pause = 3; break }
                # Profiles in use in another slot wait their turn
                $busy = @((Get-TestGames | Where-Object { -not $_.Kept }).Data)
                # One window at a time, so none covers another
                if ($running.Profile.Windowed -contains $true) { $busy += @($profiles | Where-Object Windowed).Data }
                $next = if ($queue.Count -and $busy -notcontains $queue.Peek().Profile.Data) { $queue.Dequeue() } else {
                    Get-Best @($profiles | Where-Object { -not $tried.Contains($_.Name) -and $busy -notcontains $_.Data }) @($scenarios | Where-Object { -not $taken.Contains($_.Key) })
                }
                if (-not $next) {
                    $waiting = $queue.Count -or (Get-Best @($profiles | Where-Object { -not $tried.Contains($_.Name) }) @($scenarios | Where-Object { -not $taken.Contains($_.Key) }))
                    if (-not $waiting) { $look = $false } else { $retry.Restart(); $pause = 3 }
                    break
                }
                $next.Runs = @($next.Runs | Where-Object { -not $taken.Contains($_.Key) })
                $game = Start-Game $next
                if (-not $game) {
                    if ($next.Runs.Count -eq 0) { $queue.Enqueue($next) }
                    if (-not $running.Count -and $said -ne $why) { Write-Host "  waiting: $why"; $said = $why }
                    $retry.Restart(); $pause = 3
                    break
                }
                [void]$tried.Add($next.Profile.Name)
                $next.Runs | ForEach-Object { [void]$taken.Add($_.Key) }
                $running.Add($game)
                $games++
            }
            if (-not $running.Count -and -not $look) { break }

            Start-Sleep -Milliseconds 200
            foreach ($game in @($running)) {
                Read-Progress $game
                if ($game.Job.State -in 'NotStarted', 'Running') { continue }
                if ($game.Waiting -and $game.Job.State -eq 'Completed') {
                    $game.Started = $game.Clock.Elapsed.TotalSeconds
                    $startSeconds += $game.Started
                    # The game just wrote what its mods' scenarios need now: take the ones that are new, and drop those that are gone
                    $here = @($names | Where-Object { $game.Profile.Mods -contains (Get-ModId $_) })
                    $scenarios = @($scenarios | Where-Object { $here -notcontains $_.Mod }) + @(Get-Scenarios $profiles $here)
                    $look = $true
                    $mine = @($game.Runs.Key)
                    $game.Runs = @($scenarios | Where-Object { $here -contains $_.Mod -and ($mine -contains $_.Key -or ($_.Hosts -contains $game.Profile.Name -and $taken.Add($_.Key))) } | Where-Object { Test-Runs $game.Profile $_ })
                    if ($game.Runs) {
                        if ($WaitForDebugger) { Wait-Debugger $game }
                        Write-Event @{ event = 'run'; profile = $game.Profile.Name; tests = @($game.Runs.Key) }
                        Start-Run $game
                        continue
                    }
                    Write-Host "  $($game.Profile.Name): nothing to run after all"
                } elseif ($game.Job.State -eq 'Completed') {
                    Write-Host ('  {0} (ready in {1:0} s, ran {2:0} s)' -f $game.Profile.Name, $game.Started, ($game.Clock.Elapsed.TotalSeconds - $game.Started))
                    Receive-Job $game.Job | ForEach-Object { Write-Run $game $_ }
                    if ($Keep -and -not $WaitForDebugger -and $games -eq 1 -and -not $game.Failed -and -not $game.Profile.Windowed -and -not $queue.Count -and
                        -not (Get-Best @($profiles | Where-Object { -not $tried.Contains($_.Name) }) @($scenarios | Where-Object { -not $taken.Contains($_.Key) }))) {
                        Save-Game $game
                        [void]$running.Remove($game)
                        $look = $false
                        continue
                    }
                } else {
                    $script:ok = $false
                    $problem = $null
                    Read-Progress $game
                    Receive-Job $game.Job -ErrorAction SilentlyContinue -ErrorVariable problem | ForEach-Object { Write-Run $game $_ }
                    Write-Host "  $($game.Profile.Name): $($problem | Select-Object -Last 1)"
                }
                Stop-Game $game
                [void]$running.Remove($game)
                $look = $true
            }
        }
    } finally { foreach ($game in @($running)) { Stop-Game $game } }
    foreach ($name in $names) {
        $own = @($scenarios | Where-Object Mod -eq $name)
        Show-Blocked @($profiles | Where-Object { $_.Mods -contains (Get-ModId $name) }) $own $name
    }
    Write-Host ('{0} games in {1:0} s, {2:0} s of starting them' -f $games, $clock.Elapsed.TotalSeconds, $startSeconds)
    return $ok
}

function Show-Report([string]$name, [switch]$Full) {
    $results = Get-Results $name
    if (-not $results) { Write-Host ('{0,-18} no recorded runs' -f $name); return }
    Write-Host (Format-Results $name $results)
    if ($Full) {
        foreach ($key in $results.Groups.Keys | Where-Object { $_ -ne 'current' }) { $results.Groups[$key] | ForEach-Object { Write-Host "    ${key}: $_" } }
        $results.Flaky | ForEach-Object { Write-Host "    FLAKY: $_" }
        $results.Partial | ForEach-Object { Write-Host "    passed in part: $_" }
        $results.Times | Where-Object Slower | ForEach-Object { Write-Host "    SLOWER: $($_.Name) took $($_.Seconds) s, usually $($_.Usual) s" }
        $slow = @($results.Times | Where-Object Seconds -ge 5 | Sort-Object Seconds -Descending | Select-Object -First 5)
        if ($slow) { Write-Host "    slowest: $(($slow | ForEach-Object { '{0} {1:0} s' -f $_.Name, $_.Seconds }) -join ', ')" }
    }
}

# The mods whose build or scenarios differ from master, in the working tree too, with those that depend on them
function Get-Changes {
    $all = @(Get-RepoMods)
    $files = foreach ($repo in @($RepoRoot) + (Join-Path $RepoRoot 'MultiFloors' | Where-Object { Test-Path -LiteralPath (Join-Path $_ '.git') })) {
        $prefix = $repo -eq $RepoRoot ? '' : "$(Split-Path -Leaf $repo)/"
        $master = 'base/master', 'origin/master', 'origin/main' | Where-Object { git -C $repo rev-parse --verify --quiet "refs/remotes/$_" } | Select-Object -First 1
        if (-not $master) { throw "No master or main branch of a remote found in $repo" }
        $from = git -C $repo merge-base HEAD $master
        @(git -C $repo -c core.quotePath=false diff --name-only $from) + @(git -C $repo -c core.quotePath=false ls-files --others --exclude-standard) | Where-Object { $_ } | ForEach-Object { "$prefix$_" }
        if ($LASTEXITCODE -ne 0) { throw "git failed in $repo" }
    }
    $direct = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $built = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $helpers = @()
    foreach ($file in $files | Where-Object { $_ -notmatch '\.(md|run\.xml|DotSettings)$' }) {
        $top, $rest = $file -split '/', 2
        # As Write-ScenarioHashes in deploy.ps1 tells whose scenarios a file holds
        if ($file -like 'MultiFloors/tests/*') { [void]$direct.Add('MultiFloors') }
        elseif ($file -like 'tools/BridgeTools/*') {
            $leaf = Split-Path -Leaf $file
            $owner = $all | Where-Object { $file -like 'tools/BridgeTools/Scenarios/*' -and $leaf.StartsWith($_) } | Sort-Object Length -Descending | Select-Object -First 1
            if ($owner) { [void]$direct.Add($owner) } else { $helpers += $leaf }
        }
        elseif ($all -contains $top) { if ($rest -notlike 'Showcase/*') { [void]$direct.Add($top); [void]$built.Add($top) } }
        elseif ($top -in 'shared', 'build' -or $file -like 'Directory.*') { $all | ForEach-Object { [void]$direct.Add($_); [void]$built.Add($_) } }
    }
    # Mods that load only with a changed one, by their About.xml
    do {
        $more = @($all | Where-Object { -not $built.Contains($_) } | Where-Object {
            $about = Join-Path $RepoRoot "$_\mod\About\About.xml"
            $needs = if (Test-Path -LiteralPath $about) { @(([xml][IO.File]::ReadAllText($about)).ModMetaData.modDependencies.li.packageId | Where-Object { $_ } | ForEach-Object { $_.Trim().ToLowerInvariant() }) }
            $needs | Where-Object { ($built | ForEach-Object { Get-ModId $_ }) -contains $_ }
        })
        $more | ForEach-Object { [void]$direct.Add($_); [void]$built.Add($_) }
    } while ($more)
    [pscustomobject]@{ Mods = @($direct); Ids = @($built | ForEach-Object { Get-ModId $_ }); Helpers = $helpers }
}

if ($Changed) {
    if (-not $Mod) { $Mod = 'All' }
    $changes = Get-Changes
    Write-Host "Changed since master: $($changes.Mods ? (($changes.Mods | Sort-Object) -join ', ') : 'no mod')"
    if ($changes.Helpers) { Write-Host "  and test code that every mod shares ($($changes.Helpers -join ', ')), which this doesn't run every scenario for" }
    if (-not $changes.Mods) { exit 0 }
}

$names = if ($Mod -and $Mod -ne 'All') { $Mod.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries') } else {
    Get-RepoMods
}
foreach ($name in $names) {
    if (-not (Test-Path (Join-Path $RepoRoot "$name\$name.csproj"))) { throw "No mod folder called $name" }
}

if ($Requirements) {
    foreach ($name in $names) { Show-Requirements $name }
    exit 0
}

$passed = $true
$profiles = @(Get-Profiles | Where-Object { $_.Mods.Count -le $MaxMods })
if ($FirstProfile -and $profiles.Name -notcontains $FirstProfile) { throw "$FirstProfile isn't a profile this can run (windowed ones need -Windowed)" }
if (-not $Parallel) { $Parallel = $MaxGames }
if (-not $Report) {
    if (-not $Mod) { throw 'Pass -Mod (All for every mod), or -Report.' }
    if (-not $PlanOnly) {
        # GABS's game in this slot has files open that a deploy replaces, and only one of the two can be tested
        if ((Get-MySlot) -and ($mine = Get-TestGame (Get-MySlot))) { Write-Host "This session's test game ($($mine.Profile), pid $($mine.Id)) is running; stop it first."; exit 3 }
        $problem = Use-Slot "test_matrix.ps1 -Mod $Mod" -Script
        if ($problem) { Write-Host $problem; exit 3 }
        Write-Host "Test slot $SlotNumber, $TestGameDir"
    }
    if ($Deploy -and -not $PlanOnly) {
        $dotnet = Get-Dotnet
        # With -Changed, the other mods stay as they are in the slot
        foreach ($project in @($names | Where-Object { -not $Changed -or $changes.Mods -contains $_ } | ForEach-Object { "$_/$_.csproj" }) + 'tools/BridgeTools/BridgeTools.csproj') {
            Write-Host "Deploying $project"
            $log = & $dotnet build (Join-Path $RepoRoot $project) -t:CopyToRimworld -nologo -v:q 2>&1
            if ($LASTEXITCODE -ne 0) { $log | Select-Object -Last 15 | ForEach-Object { Write-Host "  $_" }; exit 1 }
        }
        $script:Installs = @{}   # Read again what is deployed now
    }
    if ($PlanOnly) {
        $scenarios = @(Get-Scenarios $profiles $names)
        Show-Plan $profiles $scenarios
        foreach ($name in $names) { Show-Blocked @($profiles | Where-Object { $_.Mods -contains (Get-ModId $name) }) @($scenarios | Where-Object Mod -eq $name) $name }
        exit 0
    }
    # The test install's links once, for every profile. Those that can't run now, such as without Steam, are left out
    $blocked = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test_install.ps1') -Check ($profiles.Name -join ',') 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -like 'BLOCKED *' })
    if ($LASTEXITCODE -ne 0) { throw 'tools/test_install.ps1 failed; run it by itself to see why' }
    foreach ($line in $blocked) { Write-Host "  $line"; $name = ($line -split ' ')[1].TrimEnd(':'); $profiles = @($profiles | Where-Object Name -ne $name) }
    $foreign = @(Get-ForeignBuilds @($names | ForEach-Object { Get-ModId $_ }))
    if ($foreign) { Write-Host "Note: tested as they are in this slot, not deployed by this session from this checkout (-Deploy does): $($foreign -join '; ')" }
    try { $passed = Invoke-Matrix $profiles } finally { Update-Slot (Get-Slot $SlotNumber) }
    Write-Host ''
}

Write-Host "Game $GameVersion, builds in test slot $SlotNumber"
foreach ($name in $names) { Show-Report $name -Full:($Mod -and $Mod -ne 'All') }
exit ($passed ? 0 : 1)
