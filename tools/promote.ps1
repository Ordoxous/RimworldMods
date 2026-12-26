<#
.SYNOPSIS
Copies builds from a test slot into the player's own game, where they load at its next start.

.DESCRIPTION
Promotes exactly what is deployed (and was tested) in a test slot, not a new build: this session's slot when it deployed the mod
there, or else the slot it was deployed to last. Shows what the scenario results say about
that build first: a failing scenario stops it, unless -Force; ones never run, or run against something older, only warn.

Fine while the player's game runs: it keeps the DLLs it loaded, and hot_reload.ps1 -Game Live still finds their source. For XML
alone, promote and then call ordo/hot_reload_defs in the running game.

.EXAMPLE
pwsh -NoProfile -File tools/promote.ps1 -Status
pwsh -NoProfile -File tools/promote.ps1 -Mod Tweaks,MultiFloors
pwsh -NoProfile -File tools/promote.ps1 -Mod BridgeTools
#>
param(
    # Mod folder names in this repo, or BridgeTools, separated by commas; All for everything that differs
    [string]$Mod,
    # Only compare the player's game with the test slots
    [switch]$Status,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
. (Join-Path $PSScriptRoot 'results.ps1')

# Selects the slot to promote a project from
function Select-Source([string]$project) {
    $deployed = foreach ($slot in Get-Slots) {
        $dir = Get-DeployDir $slot.Dir $project
        if (-not (Test-Path -LiteralPath $dir) -or (Test-Link $dir) -or (Test-Link (Split-Path -Parent $dir))) { continue }
        $file = Join-Path $StateDir "slots\$($slot.Number)-deployed.json"
        $by = if (Test-Path -LiteralPath $file) { (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json).$project }
        [pscustomobject]@{ Slot = $slot; Mine = $by -and $by.session -eq (Get-Me) -and (Read-Slot $slot).owner -eq (Get-Me); At = $by ? ([datetime]$by.at).ToUniversalTime() : [datetime]::MinValue }
    }
    $best = $deployed | Sort-Object Mine, At -Descending | Select-Object -First 1
    Select-Slot ($best ? $best.Slot : (Get-Slot 1))
}

function Get-State([string]$project) {
    Select-Source $project
    $test = Get-DeployDir $TestGameDir $project
    $live = Get-DeployDir $LiveGameDir $project
    $isolated = (Test-Path -LiteralPath $test) -and -not (Test-Link $test) -and -not (Test-Link (Split-Path -Parent $test))
    $testDll = Get-DeployedDll $TestGameDir $project
    $liveDll = Get-DeployedDll $LiveGameDir $project
    [pscustomobject]@{
        Project = $project
        Slot = $SlotNumber
        Test = $test
        Live = $live
        Deployed = $isolated
        Same = $isolated -and (Get-Fingerprint $test) -eq (Get-Fingerprint $live)
        TestBuild = $isolated -and (Test-Path -LiteralPath $testDll) ? (Get-BuildInfo $project (Get-Mvid $testDll)) : $null
        LiveBuild = (Test-Path -LiteralPath $liveDll) ? (Get-BuildInfo $project (Get-Mvid $liveDll)) : $null
    }
}
function Show-Build($build) { $build ? "$($build.commit)$($build.dirty ? '+edits' : '') $(([datetime]$build.at).ToLocalTime().ToString('MM-dd HH:mm'))" : 'unknown build' }

$projects = @(Get-RepoMods) + 'BridgeTools'
if ($Status -or -not $Mod) {
    foreach ($project in $projects) {
        $state = Get-State $project
        $text = if (-not $state.Deployed) { 'not deployed to a test slot yet' } elseif ($state.Same) { "same ($(Show-Build $state.LiveBuild))" } else { "your game: $(Show-Build $state.LiveBuild); slot $($state.Slot): $(Show-Build $state.TestBuild)" }
        '{0,-20} {1}' -f $project, $text
    }
    exit 0
}

$wanted = if ($Mod -eq 'All') { $projects | Where-Object { $s = Get-State $_; $s.Deployed -and -not $s.Same } } else { $Mod.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries') }
$blocked = $false
$ready = foreach ($project in $wanted) {
    if ($projects -notcontains $project) { throw "No mod folder called $project" }
    $state = Get-State $project
    if (-not $state.Deployed) { throw "$project isn't deployed to a test slot: dotnet build $project/$project.csproj -t:CopyToRimworld" }
    if ($state.Same) { Write-Host "${project}: your game already has this build"; continue }
    if ($project -ne 'BridgeTools') {
        $results = Get-Results $project
        if (-not $results) { Write-Host "${project}: no scenario results" }
        else {
            Write-Host (Format-Results $project $results)
            if ($results.Groups.failing) {
                $results.Groups.failing | ForEach-Object { Write-Host "    failing: $_" }
                if (-not $Force) { $blocked = $true }
            }
        }
        # Code built against a newer MultiFloors can call what the player's doesn't have
        $about = Join-Path $RepoRoot "$project\mod\About\About.xml"
        if ($project -ne 'MultiFloors' -and $wanted -notcontains 'MultiFloors' -and (Get-Content -LiteralPath $about -Raw).Contains('telardo.MultiFloors')) {
            $from = Get-Slot $state.Slot
            $fork = Get-State 'MultiFloors'
            Select-Slot $from
            if ($fork.Deployed -and -not $fork.Same) { Write-Host "    note: your game has another build of MultiFloors than slot $($fork.Slot); promote it too if $project relies on its changes" }
        }
    }
    $state
}
if ($blocked) { Write-Host 'Nothing promoted, because scenarios fail on this build. Fix them, or pass -Force.'; exit 1 }
if (-not $ready) { exit 0 }

Invoke-Exclusive -name live {
    foreach ($state in $ready) {
        if ($state.Project -eq 'BridgeTools') {
            [void](New-Item -ItemType Directory -Force -Path $state.Live)
            foreach ($file in [IO.Directory]::GetFiles($state.Test)) { Set-File $file (Join-Path $state.Live (Split-Path -Leaf $file)) }
        } else { Sync-Folder $state.Test $state.Live }
        Write-Host "$($state.Project) -> $($state.Live) ($(Show-Build $state.TestBuild), from slot $($state.Slot))"
    }
}
if ($game = Get-Process RimWorld -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$LiveGameDir\*" }) { Write-Host "Your game is running (pid $($game.Id)); this loads at its next start." }
