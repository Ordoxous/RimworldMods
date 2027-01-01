<#
.SYNOPSIS
Makes GABS's profiles match tools/profiles/profiles.json: the launch profiles in ~/.gabs/config.json, and each data folder's
mod list. Also rewrites the profile table in the rimworld-mod-dev skill (profiles.md).

.DESCRIPTION
profiles.json holds, per data folder: a description, the mods in load order, and the variants to make ("windowed" is <name>,
"headless" is <name>-headless). "@player" in the mods stands for the player's own active mods as they are at the sync; it keeps
their list out of the repo. "sharedFor" names a mod whose scenarios
our mods in that profile share it for (see Find-Hosts in test_matrix.ps1). "prefs" (test or showcase) and "saveFrom" are only used to create a folder: existing
mod settings, saves and caches are never touched, and of an existing Prefs.xml only the master volume is, so that test games stay
silent and showcases have sound.

Profiles in GABS that the manifest doesn't have are listed, and removed from config.json with -Prune <names> (or All). Their data folders are
always left for you to delete. The config is backed up to config.json.bak before a change. GABS reads its config at startup, so
restart its MCP server after adding a profile.

Each test slot is a GABS game with the same profiles (rimworld, rimworld-2, rimworld-3; see Slots in common.ps1), launching its own
install. The player's own game is a separate one, rimworld-main, launching the real install.

.EXAMPLE
pwsh -NoProfile -File tools/profiles/sync_profiles.ps1 -Check
pwsh -NoProfile -File tools/profiles/sync_profiles.ps1
#>
param(
    # Say what would change, and change nothing. Exits 1 if anything would.
    [switch]$Check,
    # Remove these profiles from config.json: names separated by commas, or All
    [string]$Prune
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\common.ps1')

$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'profiles.json') -Raw | ConvertFrom-Json
$configFile = Join-Path $GabsDir 'config.json'
$config = Get-Content -LiteralPath $configFile -Raw | ConvertFrom-Json
$playerConfig = Join-Path $env:USERPROFILE 'AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config\ModsConfig.xml'
$changes = [Collections.Generic.List[string]]::new()

function Read-Mods([string]$file) { @(([xml][IO.File]::ReadAllText($file)).ModsConfigData.activeMods.li | ForEach-Object { "$_".Trim().ToLowerInvariant() }) }

function Write-Mods([string]$file, [string[]]$mods) {
    $xml = [Xml.XmlDocument]::new()
    if (Test-Path -LiteralPath $file) { $xml.LoadXml([IO.File]::ReadAllText($file)) }
    else {
        $dlcs = 'royalty', 'ideology', 'biotech', 'anomaly', 'odyssey' | ForEach-Object { "<li>ludeon.rimworld.$_</li>" }
        $version = (Get-Content -LiteralPath (Join-Path $LiveGameDir 'Version.txt') -TotalCount 1).Trim()
        $xml.LoadXml("<ModsConfigData><version>$version</version><activeMods/><knownExpansions>$($dlcs -join '')</knownExpansions></ModsConfigData>")
    }
    $active = $xml.DocumentElement.SelectSingleNode('activeMods')
    $active.RemoveAll()
    foreach ($id in $mods) { $li = $xml.CreateElement('li'); $li.InnerText = $id; [void]$active.AppendChild($li) }
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file))
    $settings = [Xml.XmlWriterSettings]@{ Indent = $true; Encoding = [Text.UTF8Encoding]::new($false) }
    $writer = [Xml.XmlWriter]::Create($file, $settings)
    try { $xml.Save($writer) } finally { $writer.Dispose() }
}

# --- Data folders ---

foreach ($entry in $manifest.PSObject.Properties) {
    $name = $entry.Name
    $wanted = @($entry.Value.mods | ForEach-Object { if ($_ -eq '@player') { Read-Mods $playerConfig } else { $_ } } | Select-Object -Unique)
    $folder = Join-Path $StateDir $name
    $file = Join-Path $folder 'Config\ModsConfig.xml'
    $isNew = -not (Test-Path -LiteralPath $file)
    # The player's list changes all the time; a check doesn't nag about it
    if (-not $isNew -and ($Check -and $entry.Value.mods -contains '@player' -or (@(Read-Mods $file) -join ' ') -eq ($wanted -join ' '))) { continue }
    $changes.Add($isNew ? "create $name ($($wanted.Count) mods)" : "mod list of $name")
    if ($Check) { continue }
    Write-Mods $file $wanted
    if ($isNew) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Prefs.$($entry.Value.prefs ?? 'test').xml") (Join-Path $folder 'Config\Prefs.xml')
        $save = Join-Path $StateDir "$($entry.Value.saveFrom ?? 'tweaks')\Saves\autostart.rws"
        if ($entry.Value.saveFrom -ne 'none' -and (Test-Path -LiteralPath $save)) {
            [void](New-Item -ItemType Directory -Force -Path (Join-Path $folder 'Saves'))
            Copy-Item -LiteralPath $save (Join-Path $folder 'Saves\autostart.rws')
        }
    }
}

# --- Sound: a test game is silent, a showcase isn't ---

foreach ($entry in $manifest.PSObject.Properties) {
    $file = Join-Path $StateDir "$($entry.Name)\Config\Prefs.xml"
    if (-not (Test-Path -LiteralPath $file)) { continue }
    $pattern = '(?<=<volumeMaster>)[^<]*'
    $template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "Prefs.$($entry.Value.prefs ?? 'test').xml"))
    $volume = [regex]::Match($template, $pattern).Value
    $text = [IO.File]::ReadAllText($file)
    if ([regex]::Match($text, $pattern).Value -eq $volume) { continue }
    $changes.Add("volume of $($entry.Name)")
    if (-not $Check) { [IO.File]::WriteAllText($file, [regex]::Replace($text, $pattern, $volume), [Text.UTF8Encoding]::new($true)) }
}

# --- GABS's config ---

$profiles = [ordered]@{}
foreach ($entry in $manifest.PSObject.Properties) {
    foreach ($variant in $entry.Value.variants) {
        $headless = $variant -eq 'headless'
        $profiles[$headless ? "$($entry.Name)-headless" : $entry.Name] = [ordered]@{
            description = $headless -and $entry.Value.variants -contains 'windowed' ? "As $($entry.Name), with no window or rendering. Screenshots and recording don't work." : $entry.Value.description
            args = @(if ($headless) { '-Headless' }) + "-savedatafolder=$(Join-Path $StateDir $entry.Name)"
        }
    }
}
$game = $config.games.rimworld
foreach ($existing in $game.profiles.PSObject.Properties | Where-Object { -not $profiles.Contains($_.Name) }) {
    # The player's game moved to rimworld-main: launched as a profile here it would load the test install's builds
    if ($Prune -eq 'All' -or $Prune.Split(',').Trim() -contains $existing.Name -eq 'main') { $changes.Add("remove profile $($existing.Name)") }
    else { $profiles[$existing.Name] = $existing.Value; Write-Host "not in the manifest: $($existing.Name) (remove it with -Prune)" }
}
$main = [ordered]@{
    id = 'rimworld-main'; name = "RimWorld (the user's own game)"
    description = "The user's normal game, with their own mod list, saves and settings, from the real install. Ask before starting it, and never save or run scenarios there. A game they started from Steam is reached with tools/gabp.ps1 instead."
    launchMode = 'DirectPath'; target = (Join-Path $LiveGameDir 'RimWorld.exe'); workingDir = $LiveGameDir; stopProcessName = 'RimWorld'
}
$json = { param($value) $value | ConvertTo-Json -Depth 20 }
$before = & $json $config
$game.target = Join-Path $TestRoot 'RimWorld.exe'
$game.workingDir = $TestRoot
$old = $game.profiles
$game.profiles = [pscustomobject]$profiles
foreach ($slot in Get-Slots | Where-Object Number -ne 1) {
    $copy = $game | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $copy.id = $slot.GameId
    $copy.name = "RimWorld (test slot $($slot.Number))"
    $copy.target = Join-Path $slot.Dir 'RimWorld.exe'
    $copy.workingDir = $slot.Dir
    if ($copy.PSObject.Properties['description']) { $copy.description = "Test slot $($slot.Number): the same profiles as rimworld, on its own test install." }
    if (-not $config.games.($slot.GameId)) { $changes.Add("add game $($slot.GameId)") }
    $config.games | Add-Member -NotePropertyName $slot.GameId -NotePropertyValue $copy -Force
}
$config.games | Add-Member -NotePropertyName 'rimworld-main' -NotePropertyValue ([pscustomobject]$main) -Force
$after = & $json $config
if ($before -ne $after) {
    foreach ($name in $profiles.Keys) { if (-not $old.$name) { $changes.Add("add profile $name") } elseif ((& $json $old.$name) -ne (& $json $profiles[$name])) { $changes.Add("update profile $name") } }
    if (-not $changes) { $changes.Add('config.json') }
    if (-not $Check) {
        Copy-Item -LiteralPath $configFile "$configFile.bak" -Force
        [IO.File]::WriteAllText($configFile, $after)
    }
}

# --- The skill's table ---

$doc = Join-Path $RepoRoot '.claude\skills\rimworld-mod-dev\references\profiles.md'
$rows = foreach ($entry in $manifest.PSObject.Properties) {
    $variants = ($entry.Value.variants -join ', ') -replace 'windowed, headless', 'both'
    "| ``$($entry.Name)`` | $variants | $($entry.Value.mods -contains '@player' ? "the player's" : @($entry.Value.mods).Count) | $($entry.Value.description) |"
}
$table = "<!-- profiles:start, written by tools/profiles/sync_profiles.ps1 -->`n| Profile | Variants | Mods | What it loads and is for |`n|---|---|---|---|`n$($rows -join "`n")`n<!-- profiles:end -->"
$text = [IO.File]::ReadAllText($doc)
$new = [regex]::Replace($text, '(?s)<!-- profiles:start.*?<!-- profiles:end -->', [Text.RegularExpressions.MatchEvaluator] { param($m) $table })
if ($new -ne $text) { $changes.Add('the table in profiles.md'); if (-not $Check) { [IO.File]::WriteAllText($doc, $new) } }

if ($changes) { "$($Check ? 'Would change' : 'Changed'):"; $changes | ForEach-Object { "  $_" }; if ($Check) { exit 1 } } else { 'Everything matches the manifest.' }
