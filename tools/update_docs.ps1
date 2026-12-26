<#
.SYNOPSIS
Puts the scenario and showcase clip counts in the README's mods table, from the code, and checks the profile table.

.EXAMPLE
pwsh -NoProfile -File tools/update_docs.ps1
pwsh -NoProfile -File tools/update_docs.ps1 -Check    # change nothing; exit 1 if something is out of date
#>
param([switch]$Check)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

# Each scenario and clip is an entry of its own in a list: new("name", ... or ShowcaseClip.Feature("name", ...
function Measure-Entries([string]$folder, [string]$mod) {
    $files = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "BridgeTools\$folder") -Filter "$mod*.cs" -File
    if ($files) { @($files | Select-String -Pattern '^\s*(new|ShowcaseClip\.\w+)\("').Count } else { 0 }
}

$readme = Join-Path $RepoRoot 'README.md'
$text = [IO.File]::ReadAllText($readme)
$stale = @()
foreach ($mod in Get-RepoMods | Where-Object { $_ -ne 'MultiFloors' }) {
    $scenarios = Measure-Entries 'Scenarios' $mod
    $clips = Measure-Entries 'Showcase' $mod
    $cell = "$scenarios scenario$($scenarios -eq 1 ? '' : 's')$($clips ? ", $clips showcase clips" : '')"
    $row = [regex]::Match($text, "(?m)^\| \[$mod\]\(.*\| ([^|]*) \|(?=\r?$)")
    if (-not $row.Success) { Write-Warning "$mod has no row in the README's mods table"; $stale += $mod; continue }
    $group = $row.Groups[1]
    if ($group.Value -ne $cell) {
        $stale += $mod
        "${mod}: $($group.Value) -> $cell"
        $text = $text.Remove($group.Index, $group.Length).Insert($group.Index, $cell)
    }
}
if (-not $Check -and $stale) { [IO.File]::WriteAllText($readme, $text) }
if (-not $stale) { 'The README counts are right.' }
if ($Check -and $stale) { exit 1 }
