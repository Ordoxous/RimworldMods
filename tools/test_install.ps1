<#
.SYNOPSIS
Keeps a test copy of RimWorld whose Mods folder holds the Workshop mods the test profiles use, so test games run without
the Steam client and the player's own game never sees those mods twice.

.DESCRIPTION
Without the Steam client running, RimWorld lists no Workshop mods at all (Verse.Steam.WorkshopItems returns early when
SteamManager isn't initialized), so Harmony and RimBridgeServer, both Workshop mods, don't load. Waylith takes the Mods
folder from the exe's own folder and has no argument to move it, so this builds a second install in -TestDir:

- every file in the game folder is hardlinked into it and every folder (Data, BridgeTools, ...) is junctioned, so it costs
  no disk space and always runs the same game build. Steam replaces files when it updates the game, which leaves old
  hardlinks behind, so each run relinks any file whose size or timestamp no longer matches.
- its own Mods folder holds a junction to each folder in the game's Mods (the deployed dev mods) and a junction
  `ws_<workshopId>` to each Workshop mod that some test profile's mod list needs. Profiles with more than -MaxMods mods
  (the user's whole mod list) are left out, so those still need Steam.

The packageIds stay the same, so the profiles' mod lists need no change. With Steam running, the Workshop copy of a
linked mod gets a `_steam` postfix and the linked copy (the same files) is the one that loads.

Run it with no arguments to sync. -Hook is the Claude Code PreToolUse hook for gabs games_start: it reads the tool call
from stdin, syncs, and when Steam isn't running, blocks a launch whose profile needs a mod the test install lacks.
#>
param(
    [string]$GameDir = 'D:\SteamLibrary\steamapps\common\RimWorld',
    [string]$WorkshopDir = 'D:\SteamLibrary\steamapps\workshop\content\294100',
    # Hardlinks only work on the game's volume.
    [string]$TestDir = 'D:\RimWorldTest',
    [string]$GabsConfig = (Join-Path $HOME '.gabs\config.json'),
    [string]$ProfilesDir = (Join-Path $HOME '.gabs\rimworld'),
    [int]$MaxMods = 100,
    # Check this profile's mod list against the test install after syncing; exits 2 when a mod is missing.
    [string]$Profile,
    [switch]$Hook,
    # Checks -Profile as if the Steam client weren't running.
    [switch]$AssumeNoSteam
)

$ErrorActionPreference = 'Stop'

# Two Workshop items can declare the same packageId; this picks the folder for such an id. Otherwise the lowest Workshop
# id (usually the original) wins.
$PreferredWorkshopItem = @{}

function Get-PackageId([string]$modDir) {
    $about = Join-Path $modDir 'About\About.xml'
    if (-not (Test-Path -LiteralPath $about)) { return $null }
    try {
        $xml = [xml][IO.File]::ReadAllText($about)
        $id = $xml.ModMetaData.packageId
        if ($id -is [string] -and $id.Trim()) { return $id.Trim().ToLowerInvariant() }
    } catch { }
    return $null
}

function Test-Junction([string]$path) {
    $item = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    return $item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)
}

function Remove-Link([string]$path) {
    if (Test-Junction $path) {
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
        if ((Test-Junction $path) -and ($item.Target -eq $target -or $item.LinkTarget -eq $target)) { return $false }
        Remove-Link $path
    }
    New-Item -ItemType Junction -Path $path -Target $target | Out-Null
    return $true
}

function Sync-GameFiles {
    $changed = 0
    $failed = @()
    New-Item -ItemType Directory -Force -Path $TestDir | Out-Null
    $sources = Get-ChildItem -LiteralPath $GameDir -Force | Where-Object Name -ne 'Mods'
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
    $names = @($sources.Name) + 'Mods'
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
        try { if (Set-Junction (Join-Path $modsDir $name) $wanted[$name]) { $changed++ } }
        catch { $failed += "Mods\$($name): $($_.Exception.Message)" }
    }
    foreach ($extra in Get-ChildItem -LiteralPath $modsDir -Force | Where-Object { -not $wanted.ContainsKey($_.Name) }) {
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
    $gameId = $call.tool_input.gameId
    if ($gameId -and $gameId -ne 'rimworld') { exit 0 }
    $Profile = $call.tool_input.profile
}

$files = Sync-GameFiles
$mods = Sync-Mods
$problems = @($files.Failed) + @($mods.Failed)

if (-not $Hook) {
    "Test install $TestDir`: $($files.Changed) game file link(s) and $($mods.Changed) mod link(s) changed; $($mods.Linked) mods linked."
    if ($mods.NotInstalled) { "Not installed locally or on the Workshop (skipped): $($mods.NotInstalled -join ', ')" }
    if ($problems) { "Could not update (is a test game running?):"; $problems | ForEach-Object { "  $_" } }
}

if (-not $Hook -and -not $Profile) { exit 0 }

$target = Get-ProfileModsConfig $Profile
if (-not $target) { exit 0 }  # Unknown profile: let GABS report it.
if (Test-SteamRunning) { exit 0 }

if (-not $target.Path) {
    [Console]::Error.WriteLine("Steam isn't running, and profile '$($target.Profile)' uses the player's own mod list, which needs Steam for its Workshop mods. Ask the user to start Steam, then retry.")
    exit 2
}
if (-not (Test-Path -LiteralPath $target.Path)) { exit 0 }

$missing = @(Get-MissingMods $target.Path $mods.Workshop)
if ($missing) {
    $why = if (@(Read-ModList $target.Path).Count -gt $MaxMods) {
        "its mod list has more than $MaxMods mods, so tools/test_install.ps1 doesn't link its Workshop mods"
    } else {
        "the test install's Mods folder lacks them"
    }
    $list = ($missing | Select-Object -First 8) -join ', '
    if ($missing.Count -gt 8) { $list += " and $($missing.Count - 8) more" }
    [Console]::Error.WriteLine("Steam isn't running, and profile '$($target.Profile)' needs $($missing.Count) Workshop mod(s) that wouldn't load ($why): $list. Ask the user to start Steam, then retry.")
    exit 2
}
if ($problems) {
    [Console]::Error.WriteLine("Note: tools/test_install.ps1 couldn't update some links: $($problems -join '; ')")
}
exit 0
