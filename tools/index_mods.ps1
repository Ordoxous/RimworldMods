<#
.SYNOPSIS
Catalogues every installed mod and the game into tab-separated tables, for finding which mod defines, patches or
implements something with one grep instead of searching hundreds of folders.

.DESCRIPTION
Writes to <Root>\index (default C:\Users\Ben\RimWorldDecompiled\index):
  mods.tsv         every installed mod (Workshop and local): load order if active, package id, name, author, folder,
                   version folder used, DLLs, counts of defs, XML patches, types and Harmony patches, description
  defs.tsv         every def in the game's Data and every mod's Defs: def type, defName (or Name for an abstract one),
                   ParentName, label, file
  xml_patches.tsv  every PatchOperation in every mod's Patches: operation class, xpath, file
  types.tsv        every type in the decompiled code (<Root>\game and <Root>\mods): full name, kind, base types, file
  harmony.tsv      every Harmony patch target found in the decompiled code: target type, member, file:line. Read from
                   [HarmonyPatch(typeof(X), "Y")] attributes and AccessTools lookups in files that use Harmony, so it's
                   a good guide, not proof: a target built at run time is missed
The tables cover what the game would load: the root folders and the newest version folder up to -GameVersion (and
the folders inside it, such as Mods\<other mod>\Defs for optional content). loadFolders.xml isn't read.
types.tsv and harmony.tsv cover the mods decompile_mods.ps1 decompiled (the active list), the rest every installed mod.

.EXAMPLE
pwsh -NoProfile -File tools/index_mods.ps1
#>
param(
    [string]$Root = "$env:USERPROFILE\RimWorldDecompiled",
    [string]$Game = "D:\SteamLibrary\steamapps\common\RimWorld",
    [string]$Workshop = "D:\SteamLibrary\steamapps\workshop\content\294100",
    [string]$GameVersion = "1.7",
    [int]$Throttle = 8
)

$ErrorActionPreference = 'Stop'
$out = Join-Path $Root 'index'
New-Item -ItemType Directory -Force $out | Out-Null
$watch = [Diagnostics.Stopwatch]::StartNew()
$modsConfig = "$env:USERPROFILE\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config\ModsConfig.xml"
$active = @{}
$i = 0
foreach ($id in ([xml](Get-Content $modsConfig -Raw)).ModsConfigData.activeMods.li) { $active[$id.ToLowerInvariant()] = $i++ }

function Clean([string]$s, [int]$max = 0) {
    if ($null -eq $s) { return '' }
    $s = ($s -replace '[\t\r\n]+', ' ').Trim()
    if ($max -gt 0 -and $s.Length -gt $max) { $s = $s.Substring(0, $max) + '...' }
    return $s
}

# ---- Mods and their folders ----
$mods = [System.Collections.Generic.List[object]]::new()
$dataDirs = Get-ChildItem "$Game\Data" -Directory
foreach ($d in $dataDirs) {
    $mods.Add([pscustomobject]@{ Id = "ludeon.rimworld" + $(if ($d.Name -ne 'Core') { '.' + $d.Name.ToLowerInvariant() } else { '' }); Name = "RimWorld $($d.Name)"; Author = 'Ludeon'; Dir = $d.FullName; Folder = "Data\$($d.Name)"; Version = ''; Description = '' })
}
$want = [version]$GameVersion
foreach ($d in @(Get-ChildItem $Workshop -Directory) + @(Get-ChildItem "$Game\Mods" -Directory -ErrorAction SilentlyContinue)) {
    $about = Join-Path $d.FullName 'About\About.xml'
    if (-not (Test-Path $about)) { continue }
    try { $meta = ([xml](Get-Content $about -Raw)).ModMetaData } catch { continue }
    $id = ([string]$meta.packageId).Trim().ToLowerInvariant()
    if (-not $id) { continue }
    $v = Get-ChildItem $d.FullName -Directory | Where-Object { $_.Name -match '^v?(\d+\.\d+)$' -and [version]$Matches[1] -le $want } |
        Sort-Object { [version]($_.Name.TrimStart('v')) } -Descending | Select-Object -First 1
    $mods.Add([pscustomobject]@{
        Id = $id; Name = Clean $meta.name; Author = Clean ([string]$meta.author + ($meta.authors.li -join ', ')); Dir = $d.FullName
        Folder = $(if ($d.FullName.StartsWith($Workshop)) { "workshop\$($d.Name)" } else { "Mods\$($d.Name)" }); Version = $(if ($v) { $v.Name } else { '' })
        Description = Clean ([string]$meta.description) 240
    })
}

# ---- Defs and XML patches, per mod in parallel ----
$xmlRows = $mods | ForEach-Object -ThrottleLimit $Throttle -Parallel {
    $m = $_
    $defs = [System.Collections.Generic.List[string]]::new()
    $patches = [System.Collections.Generic.List[string]]::new()
    $versionSeg = [regex]'[\\/]v?\d+\.\d+[\\/]'
    $files = Get-ChildItem $m.Dir -Recurse -Filter *.xml -File -ErrorAction SilentlyContinue | Where-Object {
        $rel = $_.FullName.Substring($m.Dir.Length)
        ($rel -match '[\\/](Defs|Patches)[\\/]') -and ($rel -notmatch '[\\/](About|Languages|Source|Textures|Sounds)[\\/]') -and
        (-not $versionSeg.IsMatch($rel) -or ($m.Version -and $rel -match ('^[\\/]' + [regex]::Escape($m.Version) + '[\\/]')))
    }
    $settings = [System.Xml.XmlReaderSettings]::new()
    $settings.IgnoreComments = $true
    $settings.DtdProcessing = 'Ignore'
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($m.Dir.Length + 1)
        try {
            $reader = [System.Xml.XmlReader]::Create($f.FullName, $settings)
            [void]$reader.MoveToContent()
            $rootName = $reader.Name
            if ($rootName -eq 'Defs') {
                while ($reader.Read()) {
                    if ($reader.NodeType -ne 'Element' -or $reader.Depth -ne 1) { continue }
                    $type = $reader.Name; $name = $reader.GetAttribute('Name'); $parent = $reader.GetAttribute('ParentName')
                    $sub = $reader.ReadSubtree()
                    $defName = ''; $label = ''
                    while ($sub.Read()) {
                        if ($sub.NodeType -eq 'Element' -and $sub.Depth -eq 1) {
                            if ($sub.Name -eq 'defName' -and -not $defName) { $defName = $sub.ReadElementContentAsString() }
                            elseif ($sub.Name -eq 'label' -and -not $label) { $label = $sub.ReadElementContentAsString() }
                        }
                    }
                    $sub.Close()
                    $shown = if ($defName) { $defName } elseif ($name) { "($name)" } else { '' }
                    $defs.Add("$($m.Id)`t$type`t$shown`t$parent`t$(($label -replace '\s+', ' ').Trim())`t$rel")
                }
            }
            elseif ($rootName -eq 'Patch') {
                while ($reader.Read()) {
                    if ($reader.NodeType -eq 'Element' -and ($reader.Name -eq 'Operation' -or $reader.Name -eq 'li') -and $reader.GetAttribute('Class')) {
                        $class = $reader.GetAttribute('Class')
                        $sub = $reader.ReadSubtree(); $xpath = ''
                        while ($sub.Read()) { if ($sub.NodeType -eq 'Element' -and $sub.Name -eq 'xpath' -and -not $xpath) { $xpath = $sub.ReadElementContentAsString() } }
                        $sub.Close()
                        if ($xpath -or $class -match 'PatchOperation') { $patches.Add("$($m.Id)`t$class`t$(($xpath -replace '\s+', ' ').Trim())`t$rel") }
                    }
                }
            }
            $reader.Close()
        }
        catch { }
    }
    [pscustomobject]@{ Id = $m.Id; Defs = $defs; Patches = $patches }
}
$defCount = @{}; $patchCount = @{}
$defLines = [System.Collections.Generic.List[string]]::new(); $patchLines = [System.Collections.Generic.List[string]]::new()
foreach ($r in $xmlRows) { $defCount[$r.Id] = $r.Defs.Count; $patchCount[$r.Id] = $r.Patches.Count; $defLines.AddRange($r.Defs); $patchLines.AddRange($r.Patches) }
@("packageId`tdefType`tdefName`tparent`tlabel`tfile") + $defLines | Set-Content "$out\defs.tsv"
@("packageId`tclass`txpath`tfile") + $patchLines | Set-Content "$out\xml_patches.tsv"

# ---- Types and Harmony targets from the decompiled code, per DLL folder in parallel ----
$codeDirs = @(Get-ChildItem "$Root\game" -Directory | ForEach-Object { [pscustomobject]@{ Id = 'game'; Dll = $_.Name; Dir = $_.FullName } })
$codeDirs += Get-ChildItem "$Root\mods" -Directory | ForEach-Object { $id = $_.Name; Get-ChildItem $_.FullName -Directory | ForEach-Object { [pscustomobject]@{ Id = $id; Dll = $_.Name; Dir = $_.FullName } } }
$codeRows = $codeDirs | ForEach-Object -ThrottleLimit $Throttle -Parallel {
    $c = $_
    $typeRe = [regex]'^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|internal|private|protected|static|abstract|sealed|partial|readonly|unsafe|ref|file|new)\s+)*(class|struct|interface|enum|record(?:\s+struct|\s+class)?)\s+([A-Za-z_]\w*)(<[^>{]*>)?(?:\s*\([^)]*\))?(?:\s*:\s*([^{]+?))?\s*(?:where\s.*)?$'
    $nsRe = [regex]'^namespace\s+([\w.]+)\s*;?\s*$'
    $attrRe = [regex]'HarmonyPatch\(\s*typeof\(([\w.<>]+)\)\s*(?:,\s*(?:"(\w+)"|nameof\([\w.]+?\.(\w+)\)))?'
    $methodAttrRe = [regex]'^\s*\[HarmonyPatch\(\s*(?:"(\w+)"|nameof\([\w.]+?\.(\w+)\))'
    $lookupRe = [regex]'AccessTools\.(?:Method|DeclaredMethod|PropertyGetter|PropertySetter|DeclaredPropertyGetter|DeclaredPropertySetter|Constructor)\(\s*typeof\(([\w.<>]+)\)\s*(?:,\s*(?:"(\w+)"|nameof\([\w.]+?\.(\w+)\)))?'
    $types = [System.Collections.Generic.List[string]]::new()
    $patches = [System.Collections.Generic.List[string]]::new()
    foreach ($f in [IO.Directory]::EnumerateFiles($c.Dir, '*.cs', 'AllDirectories')) {
        $rel = $f.Substring($c.Dir.Length + 1)
        if ($rel -match '^Properties[\\/]') { continue }
        $lines = [IO.File]::ReadAllLines($f)
        $ns = ''; $usesHarmony = $false; $classTarget = ''
        for ($n = 0; $n -lt $lines.Length; $n++) {
            $line = $lines[$n]
            if (-not $ns) { $mm = $nsRe.Match($line); if ($mm.Success) { $ns = $mm.Groups[1].Value; continue } }
            if ($line.StartsWith('using HarmonyLib')) { $usesHarmony = $true }
            $t = $typeRe.Match($line)
            if ($t.Success) {
                $full = if ($ns) { "$ns.$($t.Groups[2].Value)" } else { $t.Groups[2].Value }
                $kind = ($t.Groups[1].Value -replace '\s+', ' ')
                $bases = ($t.Groups[4].Value -replace '\s+', ' ').Trim()
                $types.Add("$($c.Id)`t$($c.Dll)`t$full$($t.Groups[3].Value)`t$kind`t$bases`t$rel")
            }
            if (-not $usesHarmony) { continue }
            $a = $attrRe.Match($line)
            if ($a.Success) {
                $member = $a.Groups[2].Value + $a.Groups[3].Value
                if (-not $member) { $classTarget = $a.Groups[1].Value }
                $patches.Add("$($c.Id)`t$($a.Groups[1].Value)`t$member`tattribute`t$rel`:$($n + 1)")
                continue
            }
            $ma = $methodAttrRe.Match($line)
            if ($ma.Success -and $classTarget) { $patches.Add("$($c.Id)`t$classTarget`t$($ma.Groups[1].Value + $ma.Groups[2].Value)`tattribute`t$rel`:$($n + 1)"); continue }
            foreach ($l in $lookupRe.Matches($line)) { $patches.Add("$($c.Id)`t$($l.Groups[1].Value)`t$($l.Groups[2].Value + $l.Groups[3].Value)`tlookup`t$rel`:$($n + 1)") }
        }
    }
    [pscustomobject]@{ Id = $c.Id; Dll = $c.Dll; Folder = $c.Dir.Substring($using:Root.Length + 1); Types = $types; Patches = $patches }
}
$typeCount = @{}; $harmonyCount = @{}; $dllsOf = @{}
$typeLines = [System.Collections.Generic.List[string]]::new(); $harmonyLines = [System.Collections.Generic.List[string]]::new()
foreach ($r in $codeRows) {
    $typeCount[$r.Id] += $r.Types.Count; $harmonyCount[$r.Id] += $r.Patches.Count
    $dllsOf[$r.Id] = @($dllsOf[$r.Id]) + $r.Dll | Where-Object { $_ }
    $typeLines.AddRange($r.Types); $harmonyLines.AddRange($r.Patches)
}
@("packageId`tdll`ttype`tkind`tbases`tfile") + $typeLines | Set-Content "$out\types.tsv"
@("packageId`ttargetType`tmember`tfoundBy`tfile") + $harmonyLines | Set-Content "$out\harmony.tsv"

# ---- The catalogue ----
$rows = foreach ($m in $mods) {
    $order = if ($active.ContainsKey($m.Id)) { $active[$m.Id] } else { '' }
    $id = $m.Id
    "$order`t$id`t$($m.Name)`t$($m.Author)`t$($m.Folder)`t$($m.Version)`t$(($dllsOf[$id]) -join ',')`t$([int]$defCount[$id])`t$([int]$patchCount[$id])`t$([int]$typeCount[$id])`t$([int]$harmonyCount[$id])`t$($m.Description)"
}
@("loadOrder`tpackageId`tname`tauthor`tfolder`tversionFolder`tdecompiledDlls`tdefs`txmlPatches`ttypes`tharmonyPatches`tdescription") +
    ($rows | Sort-Object { $p = ($_ -split "`t")[0]; if ($p -eq '') { [int]::MaxValue } else { [int]$p } }, { ($_ -split "`t")[2] }) | Set-Content "$out\mods.tsv"

@'
# Mod index

Made by `tools/index_mods.ps1` in the RimworldMods repo (rerun by `tools/decompile_mods.ps1`). Tab-separated, one row per
item, header first. Grep these before searching mod folders; open the file a row names under the mod's folder (`mods.tsv`'s
`folder`: `workshop\<id>` is under `D:\SteamLibrary\steamapps\workshop\content\294100`, `Mods\<name>` and `Data\<name>`
under `D:\SteamLibrary\steamapps\common\RimWorld`) or, for code, under `..\game` or `..\mods\<packageId>\<dll>`.

| Table | Row |
|---|---|
| `mods.tsv` | loadOrder (blank = installed, not active), packageId, name, author, folder, versionFolder, decompiledDlls, defs, xmlPatches, types, harmonyPatches, description |
| `defs.tsv` | packageId, defType, defName (`(Name)` for an abstract), parent, label, file |
| `xml_patches.tsv` | packageId, operation class, xpath, file |
| `types.tsv` | packageId (`game` for the base game), dll, full type name, kind, base types, file |
| `harmony.tsv` | packageId, targetType, member, foundBy (`attribute` or `lookup`), file:line. A guide, not proof |

Examples (Git Bash; the Grep tool works the same on these files):
- Which mod adds a def, and where: `grep -P '\tVPE_RockConstruct\t' defs.tsv`
- What a mod is, and whether it's active: `grep -i 'bad hygiene' mods.tsv`
- Every mod that patches a vanilla method: `awk -F'\t' '$2 ~ /JobGiver_GetRest$/' harmony.tsv`
- Every XML patch touching a def or think tree: `grep 'ThinkTreeDef' xml_patches.tsv`
- Every subclass of a type, across mods: `awk -F'\t' '$5 ~ /ThinkNode_JobGiver/' types.tsv`
- Where a type is defined: `grep -P '\.JobGiver_UseToilet\t' types.tsv`
'@ | Set-Content "$out\README.md"

Write-Host ("Indexed {0} mods: {1} defs, {2} XML patches, {3} types, {4} Harmony targets in {5:n0} s -> {6}" -f $mods.Count, $defLines.Count, $patchLines.Count, $typeLines.Count, $harmonyLines.Count, $watch.Elapsed.TotalSeconds, $out)
