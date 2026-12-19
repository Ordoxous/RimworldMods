<#
.SYNOPSIS
Keeps a decompiled copy of the game and of every mod in the player's active mod list, for searching other mods' code
with grep instead of loading DLLs one at a time.

.DESCRIPTION
Output goes to -Out (default C:\Users\Ben\RimWorldDecompiled), which outlives a session:
  game\<Dll>\...                 Assembly-CSharp and the game's other RimWorld assemblies
  mods\<packageId>\<Dll>\...     one folder per DLL, one .cs file per type (ilspycmd -p)
  manifest.json                  per DLL: its hash, source path and mod name
  index.tsv                      packageId, mod name, DLL, folder: for finding a mod's folder by name
  index\                         tables of every installed mod, def, XML patch, type and Harmony target, rebuilt at
                                 the end by tools/index_mods.ps1 (see index\README.md)
A DLL whose hash is already in the manifest is skipped, so a rerun only decompiles what a Workshop update changed.
The same DLL shipped by several mods (VEF copies, Harmony, libraries) is decompiled once, under the first mod.

For each mod the assemblies the game would load are taken: the root Assemblies folder and every Assemblies folder under
the newest version folder up to -GameVersion (1.7, else 1.6, ...), including DLC or mod subfolders such as
1.7\Odyssey\Assemblies. loadFolders.xml isn't read, so a mod whose loadFolders picks other folders may get extras.

.EXAMPLE
pwsh -NoProfile -File tools/decompile_mods.ps1
pwsh -NoProfile -File tools/decompile_mods.ps1 -All        # every Workshop and local mod, not only active ones
#>
param(
    [string]$Out = "$env:USERPROFILE\RimWorldDecompiled",
    [string]$Game = "D:\SteamLibrary\steamapps\common\RimWorld",
    [string]$Workshop = "D:\SteamLibrary\steamapps\workshop\content\294100",
    [string]$GameVersion = "1.7",
    [int]$Throttle = 8,
    [switch]$All,
    # Skip rebuilding the index (tools/index_mods.ps1) afterwards
    [switch]$NoIndex
)

$ErrorActionPreference = 'Stop'
$ilspy = "$env:USERPROFILE\.dotnet\tools\ilspycmd.cmd"
$modsConfig = "$env:USERPROFILE\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config\ModsConfig.xml"
New-Item -ItemType Directory -Force "$Out\mods", "$Out\game" | Out-Null

# Libraries nobody needs to read
$skip = '^(0Harmony|Harmony|0MultiplayerAPI|Mono\..*|System\..*|Microsoft\..*|Newtonsoft\..*|netstandard|mscorlib|UnityEngine.*|Unity\..*|0PrepatcherAPI|PrepatcherAPI|YamlDotNet|NAudio.*|SharpCompress|ICSharpCode\..*|MonoMod.*|Mono\.Cecil.*)$'

$manifestPath = "$Out\manifest.json"
$manifest = @{}
if (Test-Path $manifestPath) {
    (Get-Content $manifestPath -Raw | ConvertFrom-Json -AsHashtable).GetEnumerator() | ForEach-Object { $manifest[$_.Key] = $_.Value }
}

function Get-PackageId([string]$about) {
    # The mod's own packageId, not one of its dependencies'
    $xml = [xml](Get-Content $about -Raw)
    return ([string]$xml.ModMetaData.packageId).Trim().ToLowerInvariant()
}

function Get-VersionFolder([string]$dir) {
    $want = [version]$GameVersion
    Get-ChildItem $dir -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^v?(\d+\.\d+)$' -and [version]$Matches[1] -le $want } |
        Sort-Object { [version]($_.Name.TrimStart('v')) } -Descending | Select-Object -First 1
}

# Mods: packageId -> folder and name
$mods = @{}
$dirs = @(Get-ChildItem $Workshop -Directory) + @(Get-ChildItem "$Game\Mods" -Directory -ErrorAction SilentlyContinue)
foreach ($d in $dirs) {
    $about = Join-Path $d.FullName 'About\About.xml'
    if (-not (Test-Path $about)) { continue }
    try { $id = Get-PackageId $about } catch { continue }
    if (-not $id -or $mods.ContainsKey($id)) { continue }
    $name = ([xml](Get-Content $about -Raw)).ModMetaData.name
    $mods[$id] = @{ Dir = $d.FullName; Name = [string]$name }
}

$wanted = if ($All) { $mods.Keys } else {
    ([xml](Get-Content $modsConfig -Raw)).ModsConfigData.activeMods.li | ForEach-Object { $_.ToLowerInvariant() } | Where-Object { $mods.ContainsKey($_) }
}

# Work: each DLL to decompile once
$jobs = [System.Collections.Generic.List[object]]::new()
$seen = @{}
function Add-Dll([string]$path, [string]$target, [string]$id, [string]$modName) {
    $base = [IO.Path]::GetFileNameWithoutExtension($path)
    if ($base -match $skip) { return }
    $hash = (Get-FileHash $path -Algorithm SHA256).Hash
    if ($seen.ContainsKey($hash)) { return }
    $seen[$hash] = $true
    $entry = @{ Hash = $hash; Source = $path; Mod = $id; Name = $modName; Folder = $target }
    if ($manifest.ContainsKey($hash) -and (Test-Path $target)) { $script:kept++; $script:entries[$hash] = $entry; return }
    $script:entries[$hash] = $entry
    $jobs.Add($entry)
}

$script:kept = 0
$script:entries = @{}
foreach ($g in 'Assembly-CSharp', 'Assembly-CSharp-firstpass', 'Waylith', 'RimWorld') {
    $p = Get-ChildItem $Game -Recurse -Filter "$g.dll" -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\Mods\\' } | Select-Object -First 1
    if ($p) { Add-Dll $p.FullName "$Out\game\$g" 'game' 'RimWorld' }
}
foreach ($id in $wanted) {
    $m = $mods[$id]
    $roots = @(Join-Path $m.Dir 'Assemblies')
    $v = Get-VersionFolder $m.Dir
    if ($v) { $roots += Get-ChildItem $v.FullName -Recurse -Directory -Filter Assemblies | ForEach-Object FullName }
    foreach ($r in $roots | Where-Object { Test-Path $_ }) {
        foreach ($dll in Get-ChildItem $r -Filter *.dll) {
            Add-Dll $dll.FullName "$Out\mods\$id\$($dll.BaseName)" $id $m.Name
        }
    }
}

Write-Host "$($jobs.Count) DLLs to decompile, $kept unchanged"
$refs = @("$Game") + @(Get-ChildItem $Game -Recurse -Directory -Filter Managed -ErrorAction SilentlyContinue | ForEach-Object FullName)
$failed = $jobs | ForEach-Object -ThrottleLimit $Throttle -Parallel {
    $j = $_
    if (Test-Path $j.Folder) { Remove-Item $j.Folder -Recurse -Force }
    New-Item -ItemType Directory -Force $j.Folder | Out-Null
    $refArgs = foreach ($r in $using:refs) { '-r'; $r }
    $refArgs += '-r'; $refArgs += [IO.Path]::GetDirectoryName($j.Source)
    $log = & $using:ilspy -p -o $j.Folder @refArgs $j.Source 2>&1
    if ($LASTEXITCODE -ne 0) { "$($j.Source): $($log | Select-Object -Last 3 | Out-String)" }
}

# A few DLLs fail only when decompiled alongside others (seen 2026-12-19: 4 of 587); once more, one at a time
$failed = foreach ($j in $jobs | Where-Object { $s = $_.Source; $failed | Where-Object { $_.StartsWith("${s}:") } }) {
    if (Test-Path $j.Folder) { Remove-Item $j.Folder -Recurse -Force }
    New-Item -ItemType Directory -Force $j.Folder | Out-Null
    $refArgs = foreach ($r in $refs) { '-r'; $r }
    $log = & $ilspy -p -o $j.Folder @refArgs -r ([IO.Path]::GetDirectoryName($j.Source)) $j.Source 2>&1
    if ($LASTEXITCODE -ne 0) { "$($j.Source): $($log | Select-Object -Last 3 | Out-String)" }
}

$entries.GetEnumerator() | Where-Object { -not ($failed -match [regex]::Escape($_.Value.Source)) } | ForEach-Object { $manifest[$_.Key] = $_.Value }
# Drop entries of DLLs no longer shipped
foreach ($k in @($manifest.Keys)) { if (-not $entries.ContainsKey($k)) { $manifest.Remove($k) } }
$manifest | ConvertTo-Json -Depth 4 | Set-Content $manifestPath
$manifest.Values | Sort-Object { $_.Mod } | ForEach-Object { "$($_.Mod)`t$($_.Name)`t$([IO.Path]::GetFileName($_.Source))`t$($_.Folder)" } | Set-Content "$Out\index.tsv"

if ($failed) { Write-Warning "Failed:`n$($failed -join "`n")" }
Write-Host "Done: $($manifest.Count) DLLs in $Out"

# The index (mods, defs, XML patches, types, Harmony targets) reads this code, so it's rebuilt after
if (-not $NoIndex) { & "$PSScriptRoot\index_mods.ps1" -Root $Out -Game $Game -Workshop $Workshop -GameVersion $GameVersion -Throttle $Throttle }
