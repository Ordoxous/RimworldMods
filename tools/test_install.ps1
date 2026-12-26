<#
.SYNOPSIS
Keeps a test copy of RimWorld whose Mods folder holds the Workshop mods the test profiles use, so test games run without
the Steam client and the player's own game never sees those mods twice.

.DESCRIPTION
Without the Steam client running, RimWorld lists no Workshop mods at all (Verse.Steam.WorkshopItems returns early when
SteamManager isn't initialized), so Harmony and RimBridgeServer, both Workshop mods, don't load. Waylith takes the Mods
folder from the exe's own folder and has no argument to move it, so this builds a second install in -TestDir:

- every file in the game folder is hardlinked into it and every folder (Data, ...) is junctioned, so it costs
  no disk space and always runs the same game build. Steam replaces files when it updates the game, which leaves old
  hardlinks behind, so each run relinks any file whose size or timestamp no longer matches.
- its own Mods folder holds the builds tools/deploy.ps1 put there, as real folders, which this never touches. Any other folder in
  the game's Mods is a junction, so a mod of this repo that was never deployed is the player's build. Then there's a junction
  `ws_<workshopId>` to each Workshop mod that some test profile's mod list needs. Profiles with more than -MaxMods mods
  (the user's whole mod list) are left out, so those still need Steam.
- BridgeTools works the same way: a real Ordo folder once BridgeTools is deployed, junctions for other companions.

The packageIds stay the same, so the profiles' mod lists need no change. With Steam running, the Workshop copy of a
linked mod gets a `_steam` postfix and the linked copy (the same files) is the one that loads.

Run it with no arguments to sync. -Hook is the Claude Code PreToolUse hook for gabs games_start: it reads the tool call
from stdin, blocks the launch while another session has the test slot, syncs, and when Steam isn't running, blocks a launch whose
profile needs a mod the test install lacks. It then notes this session as the slot's owner, and tells Claude which of the profile's
mods were last deployed by another session or checkout.
#>
param(
    # These three default to the build's settings (tools/common.ps1). Hardlinks only work on the game's volume.
    [string]$GameDir,
    [string]$WorkshopDir,
    [string]$TestDir,
    [string]$GabsConfig = (Join-Path $HOME '.gabs\config.json'),
    [string]$ProfilesDir = (Join-Path $HOME '.gabs\rimworld'),
    [int]$MaxMods = 100,
    # Check this profile's mod list against the test install after syncing; exits 2 when a mod is missing.
    [string]$Profile,
    [switch]$Hook,
    # Syncs, then lists those of these profiles (separated by commas) that can't run now, as "BLOCKED <profile>: <why>"
    [string]$Check,
    # Checks -Profile as if the Steam client weren't running.
    [switch]$AssumeNoSteam
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $GameDir) { $GameDir = $LiveGameDir }
if (-not $WorkshopDir) { $WorkshopDir = "$SteamLibrary\steamapps\workshop\content\294100" }
if (-not $TestDir) { $TestDir = $TestGameDir }

# Two Workshop items can declare the same packageId; this picks the folder for such an id. Otherwise the lowest Workshop
# id (usually the original) wins.
$PreferredWorkshopItem = @{}

function Remove-Link([string]$path) {
    if (Test-Link $path) {
        # Non-recursive: removes only the junction, never what it points to.
        [IO.Directory]::Delete($path, $false)
    } elseif (Test-Path -LiteralPath $path -PathType Leaf) {
        [IO.File]::Delete($path)
    } else {
        throw "Refusing to delete $path, which is a real folder, not a link."
    }
}

function Set-Junction([string]$path, [string]$target) {
    $item = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    if ($item) {
        if ((Test-Link $path) -and ($item.Target -eq $target -or $item.LinkTarget -eq $target)) { return $false }
        Remove-Link $path
    }
    New-Item -ItemType Junction -Path $path -Target $target | Out-Null
    return $true
}

function Sync-GameFiles {
    $changed = 0
    $failed = @()
    New-Item -ItemType Directory -Force -Path $TestDir | Out-Null
    $sources = Get-ChildItem -LiteralPath $GameDir -Force | Where-Object Name -notin 'Mods', 'BridgeTools'
    foreach ($source in $sources) {
        $dest = Join-Path $TestDir $source.Name
        try {
            if ($source.PSIsContainer) {
                if (Set-Junction $dest $source.FullName) { $changed++ }
            } else {
                $existing = Get-Item -LiteralPath $dest -Force -ErrorAction SilentlyContinue
                if ($existing -and $existing.Length -eq $source.Length -and $existing.LastWriteTimeUtc -eq $source.LastWriteTimeUtc) { continue }
                if ($existing) { Remove-Link $dest }
                New-Item -ItemType HardLink -Path $dest -Target $source.FullName | Out-Null
                $changed++
            }
        } catch {
            # A running test game keeps its files open, so they can't be relinked until it exits.
            $failed += "$($source.Name): $($_.Exception.Message)"
        }
    }
    $names = @($sources.Name) + 'Mods' + 'BridgeTools'
    foreach ($stale in Get-ChildItem -LiteralPath $TestDir -Force | Where-Object { $_.Name -notin $names }) {
        try { Remove-Link $stale.FullName; $changed++ } catch { $failed += "$($stale.Name): $($_.Exception.Message)" }
    }
    return [pscustomobject]@{ Changed = $changed; Failed = $failed }
}

function Get-ProfileModLists {
    Get-ChildItem -Path (Join-Path $ProfilesDir '*\Config\ModsConfig.xml') -ErrorAction SilentlyContinue | ForEach-Object {
        [pscustomobject]@{ Folder = $_.Directory.Parent.Name; Ids = @(Read-ModList $_.FullName) }
    }
}

function Read-ModList([string]$modsConfig) {
    $xml = [xml][IO.File]::ReadAllText($modsConfig)
    foreach ($li in $xml.ModsConfigData.activeMods.li) { ([string]$li).Trim().ToLowerInvariant() -replace '_steam$', '' }
}

function Get-WorkshopIndex {
    $index = @{}
    foreach ($dir in Get-ChildItem -LiteralPath $WorkshopDir -Directory | Sort-Object { [long]$_.Name }) {
        $id = Get-PackageId $dir.FullName
        if (-not $id) { continue }
        if ($PreferredWorkshopItem[$id]) {
            if ($dir.Name -eq $PreferredWorkshopItem[$id]) { $index[$id] = $dir }
        } elseif (-not $index.ContainsKey($id)) {
            $index[$id] = $dir
        }
    }
    return $index
}

# The RimBridgeServer companions, linked except where a deployed build already is
function Sync-Companions {
    $to = Join-Path $TestDir 'BridgeTools'
    if (Test-Link $to) { Remove-Link $to }
    New-Item -ItemType Directory -Force -Path $to | Out-Null
    $changed = 0
    foreach ($dir in Get-ChildItem -LiteralPath (Join-Path $GameDir 'BridgeTools') -Directory -ErrorAction SilentlyContinue) {
        $path = Join-Path $to $dir.Name
        if ((Test-Path -LiteralPath $path) -and -not (Test-Link $path)) { continue }
        if (Set-Junction $path $dir.FullName) { $changed++ }
    }
    return $changed
}

function Sync-Mods {
    $modsDir = Join-Path $TestDir 'Mods'
    New-Item -ItemType Directory -Force -Path $modsDir | Out-Null

    $wanted = @{}   # junction name -> target
    $localIds = @{}
    foreach ($dir in Get-ChildItem -LiteralPath (Join-Path $GameDir 'Mods') -Directory) {
        $wanted[$dir.Name] = $dir.FullName
        $id = Get-PackageId $dir.FullName
        if ($id) { $localIds[$id] = $true }
    }

    foreach ($dir in Get-ChildItem -LiteralPath $modsDir -Directory | Where-Object { -not (Test-Link $_.FullName) }) {
        $id = Get-PackageId $dir.FullName
        if ($id) { $localIds[$id] = $true }
    }

    $needed = Get-ProfileModLists | Where-Object { $_.Ids.Count -le $MaxMods } | ForEach-Object Ids | Sort-Object -Unique
    $workshop = Get-WorkshopIndex
    $notInstalled = @()
    foreach ($id in $needed) {
        if ($id -like 'ludeon.*' -or $localIds[$id]) { continue }
        $item = $workshop[$id]
        if ($item) { $wanted["ws_$($item.Name)"] = $item.FullName } else { $notInstalled += $id }
    }

    $changed = 0
    $failed = @()
    foreach ($name in $wanted.Keys) {
        $path = Join-Path $modsDir $name
        if ((Test-Path -LiteralPath $path) -and -not (Test-Link $path)) { continue }  # A deployed build
        try { if (Set-Junction $path $wanted[$name]) { $changed++ } }
        catch { $failed += "Mods\$($name): $($_.Exception.Message)" }
    }
    foreach ($extra in Get-ChildItem -LiteralPath $modsDir -Force | Where-Object { -not $wanted.ContainsKey($_.Name) -and (Test-Link $_.FullName) }) {
        try { Remove-Link $extra.FullName; $changed++ } catch { $failed += "Mods\$($extra.Name): $($_.Exception.Message)" }
    }
    return [pscustomobject]@{ Changed = $changed; Failed = $failed; Linked = $wanted.Count; NotInstalled = $notInstalled; Workshop = $workshop }
}

function Get-ProfileModsConfig([string]$profileName) {
    $game = (Get-Content -LiteralPath $GabsConfig -Raw | ConvertFrom-Json).games.rimworld
    if (-not $profileName) { $profileName = $game.defaultProfile }
    $entry = $game.profiles.$profileName
    if (-not $entry) { return $null }
    $arg = @($entry.args) | Where-Object { $_ -like '-savedatafolder=*' } | Select-Object -First 1
    if (-not $arg) { return [pscustomobject]@{ Profile = $profileName; Path = $null } }
    return [pscustomobject]@{ Profile = $profileName; Path = Join-Path ($arg -replace '^-savedatafolder=', '') 'Config\ModsConfig.xml' }
}

function Get-MissingMods([string]$modsConfig, $workshop) {
    $present = @{}
    foreach ($dir in Get-ChildItem -LiteralPath (Join-Path $TestDir 'Mods') -Directory) {
        $id = Get-PackageId $dir.FullName
        if ($id) { $present[$id] = $true }
    }
    foreach ($id in Read-ModList $modsConfig) {
        # Ids that aren't installed anywhere wouldn't load with Steam either, so they don't block.
        if ($id -notlike 'ludeon.*' -and -not $present[$id] -and $workshop.ContainsKey($id)) { $id }
    }
}

function Test-SteamRunning { -not $AssumeNoSteam -and [bool](Get-Process -Name steam -ErrorAction SilentlyContinue) }

if ($Hook) {
    $call = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $gameId = "$($call.tool_input.gameId)"
    if ($gameId -and $gameId -notmatch 'rimworld' -or $gameId -eq 'rimworld-main') { exit 0 }
    $Profile = $call.tool_input.profile
    $me = $call.session_id ?? (Get-Me)
    $problem = Get-SlotProblem $me
    if ($problem) { [Console]::Error.WriteLine($problem); exit 2 }
}

# Tells GABS's hook which builds of ours the game would load that this session or checkout didn't deploy, and takes the slot
function Complete-Hook($target) {
    if (-not $Hook) { return }
    Set-Slot "test game $($target.Profile)" $me -Starting
    if (-not $target.Path -or -not (Test-Path -LiteralPath $target.Path)) { return }
    $ids = @(Read-ModList $target.Path)
    $notes = foreach ($name in @(Get-RepoMods) + 'BridgeTools') {
        if ($name -ne 'BridgeTools' -and $ids -notcontains (Get-ModId $name)) { continue }
        $dir = Get-DeployDir $TestDir $name
        if (-not (Test-Path -LiteralPath $dir) -or (Test-Link $dir)) { "${name}: the player's build (never deployed to the test install)"; continue }
        $dll = Get-DeployedDll $TestDir $name
        $build = if (Test-Path -LiteralPath $dll) { Get-BuildInfo $name (Get-Mvid $dll) }
        if ($build -and ($build.session -ne $me -or $build.root -ne $RepoRoot)) { "${name}: built in $($build.root) at commit $($build.commit)$($build.dirty ? ' with uncommitted changes' : '')$($build.session -ne $me ? ', by another session' : '')" }
    }
    if ($notes) {
        @{ hookSpecificOutput = @{ hookEventName = 'PreToolUse'; additionalContext = "Builds in the test install that this session didn't deploy from this checkout: $($notes -join '; '). Deploy your own first if you're testing one of these." } } | ConvertTo-Json -Compress
    }
}

$files = $mods = $null
Invoke-Exclusive {
    $script:files = Sync-GameFiles
    $script:files.Changed += Sync-Companions
    $script:mods = Sync-Mods
}
$problems = @($files.Failed) + @($mods.Failed)

if (-not $Hook) {
    "Test install $TestDir`: $($files.Changed) game file link(s) and $($mods.Changed) mod link(s) changed; $($mods.Linked) mods linked."
    if ($mods.NotInstalled) { "Not installed locally or on the Workshop (skipped): $($mods.NotInstalled -join ', ')" }
    if ($problems) { "Could not update (is a test game running?):"; $problems | ForEach-Object { "  $_" } }
}

if (-not $Hook -and -not $Profile -and -not $Check) { exit 0 }

# Why a profile's Workshop mods wouldn't load now, or nothing
function Get-Blocker($target) {
    if (Test-SteamRunning) { return }
    if (-not $target.Path) { return "Steam isn't running, and profile '$($target.Profile)' has no data folder of its own, so it uses the player's mod list, which needs Steam for its Workshop mods. Ask the user to start Steam, then retry." }
    if (-not (Test-Path -LiteralPath $target.Path)) { return }
    $missing = @(Get-MissingMods $target.Path $mods.Workshop)
    if (-not $missing) { return }
    $why = if (@(Read-ModList $target.Path).Count -gt $MaxMods) {
        "its mod list has more than $MaxMods mods, so tools/test_install.ps1 doesn't link its Workshop mods"
    } else {
        "the test install's Mods folder lacks them"
    }
    $list = ($missing | Select-Object -First 8) -join ', '
    if ($missing.Count -gt 8) { $list += " and $($missing.Count - 8) more" }
    "Steam isn't running, and profile '$($target.Profile)' needs $($missing.Count) Workshop mod(s) that wouldn't load ($why): $list. Ask the user to start Steam, then retry."
}

if ($Check) {
    foreach ($name in $Check.Split(',')) {
        $target = Get-ProfileModsConfig $name
        $blocker = if ($target) { Get-Blocker $target }
        if ($blocker) { "BLOCKED ${name}: $blocker" }
    }
    exit 0
}
$target = Get-ProfileModsConfig $Profile
if (-not $target) { exit 0 }  # Unknown profile: let GABS report it.
$blocker = Get-Blocker $target
if ($blocker) { [Console]::Error.WriteLine($blocker); exit 2 }
if ($problems) {
    [Console]::Error.WriteLine("Note: tools/test_install.ps1 couldn't update some links: $($problems -join '; ')")
}
Complete-Hook $target
exit 0
