<#
.SYNOPSIS
Puts a build into this session's test slot, and archives it for hot reload. The build runs this: dotnet build <Mod> -t:CopyToRimworld.

.DESCRIPTION
The player's own game isn't touched; tools/promote.ps1 copies a deployed build there.

Every build is archived in ~/.gabs/rimworld/builds/<project>/<mvid> with its DLL, compiler arguments and source. A running game
reports the MVID of the DLL it loaded, so hot_reload.ps1 finds the exact source of that build, whatever has been built, deployed,
promoted or edited since.

Takes a test slot when this session has none (see Slots in common.ps1), and refuses when none is free.
#>
param(
    [Parameter(Mandatory)] [string]$Project,
    [Parameter(Mandatory)] [string]$ProjectDir,
    # The build's output: a mod's out folder, or the companion's DLL
    [Parameter(Mandatory)] [string]$Output,
    [Parameter(Mandatory)] [string]$Dll,
    # obj\<configuration>, where the build saved csc.args and compile.list
    [Parameter(Mandatory)] [string]$ObjDir
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$ProjectDir = [IO.Path]::GetFullPath($ProjectDir)

function Save-Build {
    $mvid = Get-Mvid $Dll
    $target = Join-Path $BuildsDir "$Project\$mvid"
    if (Test-Path -LiteralPath (Join-Path $target 'build.json')) { return $mvid }

    $arguments = Join-Path $ObjDir 'csc.args'
    $list = Join-Path $ObjDir 'compile.list'
    if (-not (Test-Path -LiteralPath $arguments) -or -not (Test-Path -LiteralPath $list)) {
        Write-Host "  not archived for hot reload: no saved compiler arguments (build once with -t:Rebuild)"
        return $mvid
    }

    $partial = "$target.partial$PID"   # Another session may be archiving the same build
    if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Recurse -Force }
    [void](New-Item -ItemType Directory -Force -Path (Join-Path $partial 'src'))
    Copy-Item -LiteralPath $Dll (Join-Path $partial 'loaded.dll')

    # Everything compiled from within the repo, generated files too, at its path within it
    foreach ($file in Get-Content -LiteralPath $list) {
        $relative = [IO.Path]::GetRelativePath($RepoRoot, [IO.Path]::GetFullPath($file, $ProjectDir))
        if ($relative.StartsWith('..') -or [IO.Path]::IsPathRooted($relative)) { continue }
        $to = Join-Path $partial "src\$relative"
        [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to))
        Copy-Item -LiteralPath (Join-Path $RepoRoot $relative) $to
    }

    # References built here (the publicized game, other mods) change or go with their folder, so keep a copy of each version
    $refs = Join-Path $BuildsDir 'refs'
    $lines = foreach ($line in Get-Content -LiteralPath $arguments) {
        if ($line -match '^/reference:"?([^"]+)"?$') {
            $path = [IO.Path]::GetFullPath($Matches[1], $ProjectDir)
            if ($path.StartsWith("$RepoRoot\", [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $path)) {
                $kept = Join-Path $refs "$((Get-FileHash -LiteralPath $path).Hash.Substring(0, 16))\$(Split-Path -Leaf $path)"
                if (-not (Test-Path -LiteralPath $kept)) {
                    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $kept))
                    Copy-Item -LiteralPath $path $kept
                }
                $path = $kept
            }
            "/reference:$path"
        } else { $line }
    }
    [IO.File]::WriteAllLines((Join-Path $partial 'csc.args'), [string[]]$lines)

    [ordered]@{
        project = $Project
        mvid = $mvid
        root = $RepoRoot
        projectDir = $ProjectDir
        commit = "$(git -C $ProjectDir rev-parse --short HEAD 2>$null)"
        dirty = [bool](git -C $ProjectDir status --porcelain -- $ProjectDir 2>$null)
        session = Get-Me
        at = (Get-Date).ToUniversalTime().ToString('o')
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $partial 'build.json')
    Invoke-Exclusive -name builds {
        if (Test-Path -LiteralPath (Join-Path $target 'build.json')) { Remove-Item -LiteralPath $partial -Recurse -Force; return }
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
        Move-Item -LiteralPath $partial $target
    }
    return $mvid
}

# Keeps the newest builds, and whatever either game has deployed or a running game may have loaded
function Remove-OldBuilds {
    $keep = @(@($LiveGameDir) + (Get-Slots).Dir | ForEach-Object { Get-DeployedDll $_ $Project } | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Get-Mvid $_ })
    $oldest = Get-Process RimWorld -ErrorAction SilentlyContinue | Sort-Object StartTime | Select-Object -First 1
    if ($oldest) { return }
    Get-ChildItem -LiteralPath (Join-Path $BuildsDir $Project) -Directory -ErrorAction SilentlyContinue | Where-Object { $keep -notcontains $_.Name -and $_.Name -notlike '*.partial*' } |
        Sort-Object LastWriteTime -Descending | Select-Object -Skip 20 | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force }
}

# One hash per mod's scenarios and one for the helpers they share, so a pass can be told from one of an older test
function Write-ScenarioHashes([string]$to) {
    $groups = @{}
    $mods = @(Get-RepoMods) | Sort-Object Length -Descending
    foreach ($file in Get-Content -LiteralPath (Join-Path $ObjDir 'compile.list')) {
        $path = [IO.Path]::GetFullPath($file, $ProjectDir)
        $relative = [IO.Path]::GetRelativePath($RepoRoot, $path).Replace('\', '/')
        $name = Split-Path -Leaf $path
        $key = if ($relative -like 'MultiFloors/tests/*') { Get-ModId 'MultiFloors' }
               elseif ($relative -like 'tools/BridgeTools/Scenarios/*') {
                   $mod = $mods | Where-Object { $name.StartsWith($_) } | Select-Object -First 1
                   $mod ? (Get-ModId $mod) : 'shared'
               } elseif ($name -eq 'Stage.cs') { 'shared' }
        if ($key) { $groups[$key] = @($groups[$key]) + "$name $((Get-FileHash -LiteralPath $path).Hash)" }
    }
    $hashes = [ordered]@{}
    foreach ($key in $groups.Keys | Sort-Object) {
        $text = ($groups[$key] | Where-Object { $_ } | Sort-Object) -join "`n"
        $hashes[$key] = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text))).Substring(0, 16).ToLowerInvariant()
    }
    [IO.File]::WriteAllText($to, ($hashes | ConvertTo-Json))
}

$problem = Use-Slot "deploying $Project"
# In the form MSBuild shows as an error of its own
if ($problem) { Write-Host "deploy.ps1 : error ORDO003: $problem"; exit 1 }
if (-not (Test-Path -LiteralPath (Join-Path $TestGameDir 'Mods'))) {
    $log = & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test_install.ps1') -TestDir $TestGameDir 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Couldn't make the test install ${TestGameDir}: $log" }
}

Invoke-Exclusive -name (Split-Path -Leaf $TestGameDir) {
    $mvid = Save-Build
    $target = Get-DeployDir $TestGameDir $Project
    # Until its first deploy here, a mod in the test install is a link to the player's copy
    foreach ($path in (Split-Path -Parent $target), $target) { if (Test-Link $path) { [IO.Directory]::Delete($path, $false) } }
    if ($Project -eq 'BridgeTools') {
        [void](New-Item -ItemType Directory -Force -Path $target)
        Set-File $Dll (Join-Path $target (Split-Path -Leaf $Dll))
        Write-ScenarioHashes (Join-Path $target 'scenarios.json')
    } else {
        Sync-Folder $Output $target
    }
    Save-Deployer $Project
    Remove-OldBuilds
    Write-Host "$Project -> $target (test slot $SlotNumber; tools/promote.ps1 puts it in your own game)"
}
