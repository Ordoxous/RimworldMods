# Applies C# changes to a running game without a restart, through .NET hot reload.
#
#   hot_reload.ps1 -Project <ModFolder> [-Reset]
#   hot_reload.ps1 -Project BridgeTools [-Reset]
#
# -Project is the mod's folder in the repo, which is also its csproj and deployed folder name, or BridgeTools for the bridge
# tools (tools/BridgeTools, deployed to the game's BridgeTools\Ordo folder).
#
#   1. After deploying a build the normal way (and starting the game), run with -Reset. That saves the compiler arguments and
#      snapshots the source the deployed DLL was built from.
#   2. After each edit, run without -Reset. It writes a delta and prints its folder; pass that to the ordo/apply_update
#      bridge tool as directory, with the mod's name as mod when more than one Ordo mod with code is loaded, or
#      mod: BridgeTools for the bridge tools.
#
# Deltas chain, so each run snapshots the source it applied. Restarting the game loads the deployed DLL again, without the
# deltas: deploy a fresh build and -Reset. Defs (XML) changes go through ordo/hot_reload_defs instead.
param(
    [switch]$Reset,
    [Parameter(Mandatory)]
    [string]$Project,
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

# A mod's folder at the repo root, or a tool's under tools (BridgeTools)
$projectDir = Join-Path $root $Project
if (-not (Test-Path (Join-Path $projectDir "$Project.csproj")))
{
    $projectDir = Join-Path $root "tools\$Project"
}

$csproj = Join-Path $projectDir "$Project.csproj"
if (-not (Test-Path $csproj))
{
    throw "No $Project.csproj at the repo root or under tools"
}

# The bridge tools' assembly is Ordo.BridgeTools; a mod's is named after its project
$assemblyName = $Project
$assemblyMatch = Select-String -Path $csproj -Pattern '<AssemblyName>(.*)</AssemblyName>'
if ($assemblyMatch)
{
    $assemblyName = $assemblyMatch.Matches[0].Groups[1].Value
}

$state = Join-Path $PSScriptRoot "state\$Project"
# The first dotnet that has an SDK, as in .run/Deploy.ps1: PATH can put a runtime-only install in Program Files ahead
# of ~/.dotnet, and building with it fails with "SDK not found"
$candidates = @(Join-Path $env:USERPROFILE '.dotnet\dotnet.exe') +
    @(Get-Command dotnet -All -ErrorAction SilentlyContinue | ForEach-Object { $_.Source })
$dotnet = $candidates | Where-Object { (Test-Path $_) -and (& $_ --list-sdks 2>$null) } | Select-Object -First 1
if (-not $dotnet)
{
    throw "No dotnet with an SDK found. Tried: $($candidates -join ', ')"
}

$steamLibrary = 'D:\SteamLibrary'
$localProps = Join-Path $root 'Directory.Build.local.props'
if (Test-Path $localProps)
{
    $match = Select-String -Path $localProps -Pattern '<SteamLibraryDirectory>(.*)</SteamLibraryDirectory>'
    if ($match)
    {
        $steamLibrary = $match.Matches[0].Groups[1].Value
    }
}

# Mods load from Mods; the bridge tools are a RimBridgeServer companion, loaded from the game's BridgeTools folder
$game = Join-Path $steamLibrary 'steamapps\common\RimWorld'
$loadedDll = Join-Path $game "Mods\$Project\Assemblies\$assemblyName.dll"
if (-not (Test-Path $loadedDll))
{
    $loadedDll = Join-Path $game "BridgeTools\Ordo\$assemblyName.dll"
}

if (-not (Test-Path $loadedDll))
{
    throw "Can't find the deployed $assemblyName.dll under Mods\$Project or BridgeTools\Ordo"
}
$tool = Join-Path $PSScriptRoot 'bin\Debug\net10.0\HotReloadDelta.dll'
if (-not (Test-Path $tool))
{
    & $dotnet build (Join-Path $PSScriptRoot 'HotReloadDelta.csproj') -nologo -v q | Out-Null
}

# Every C# file the project compiles, at its path within the repo: the project's own, and files linked in from elsewhere in
# the repo (shared/, the MultiFloors fork's tests in BridgeTools), read from the compiler's command line. Generated files
# under obj and files outside the repo are the same in every version, so they're left out.
function Snapshot([string]$name)
{
    $target = Join-Path $state $name
    New-Item -ItemType Directory -Force $target | Out-Null
    $own = Get-ChildItem $projectDir -Recurse -Filter '*.cs' |
        Where-Object { $_.FullName.Substring($projectDir.Length + 1) -notmatch '^(obj|bin|out)\\' } | ForEach-Object { $_.FullName }
    $linked = [regex]::Matches((Get-Content (Join-Path $state 'csc.args') -Raw), '"?([^"\s]+\.cs)"?') | ForEach-Object {
        $path = $_.Groups[1].Value
        if (-not [System.IO.Path]::IsPathRooted($path)) { $path = Join-Path $projectDir $path }
        [System.IO.Path]::GetFullPath($path)
    }
    $sources = @($own) + @($linked) | Sort-Object -Unique | Where-Object {
        $_.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase) -and $_ -notmatch '\\(obj|bin)\\' -and (Test-Path $_)
    }
    foreach ($source in $sources)
    {
        $relative = $source.Substring($root.Length + 1)
        $copy = Join-Path $target $relative
        New-Item -ItemType Directory -Force (Split-Path $copy) | Out-Null
        Copy-Item $source $copy
    }

    $target
}

if ($Reset)
{
    if (Test-Path $state)
    {
        Remove-Item $state -Recurse -Force
    }

    New-Item -ItemType Directory -Force $state | Out-Null

    # The exact csc command line, so the deltas compile with the same references and options as the deployed DLL
    $log = & $dotnet build (Join-Path $projectDir "$Project.csproj") -c $Configuration --no-incremental -nologo -v n 2>&1
    # This project's own compile: building the bridge tools compiles the mod they reference too
    $outPattern = 'out:"?[^"\s]*\\' + [regex]::Escape($assemblyName) + '\.dll'
    $csc = $log | Where-Object { $_ -match 'csc\.exe ' -and $_ -match $outPattern } | Select-Object -First 1
    if (-not $csc)
    {
        throw "Couldn't find the compiler command line in the build output"
    }

    ($csc -replace '^.*?csc\.exe ', '') | Set-Content (Join-Path $state 'csc.args') -Encoding utf8

    $built = Join-Path $projectDir "out\Assemblies\$assemblyName.dll"
    if ((Get-FileHash $built).Hash -ne (Get-FileHash $loadedDll).Hash)
    {
        Write-Warning "The deployed DLL isn't this build. Deploy it (dotnet build -c $Configuration -t:CopyToRimworld) and restart the game first."
    }

    # Which deployed DLL this baseline belongs to, so a later redeploy without -Reset is caught
    (Get-FileHash $loadedDll).Hash | Set-Content (Join-Path $state 'deployed.hash') -Encoding ascii

    Snapshot '0' | Out-Null
    "Hot reload baseline saved for $Project"
    exit 0
}

if (-not (Test-Path (Join-Path $state 'csc.args')))
{
    throw "No baseline yet: run with -Reset after deploying"
}

# A baseline from an older deploy would make deltas against the wrong DLL, with stale references (such as the Workshop
# MultiFloors from before the fork). Baselines saved before this check have no hash and need one -Reset.
$hashFile = Join-Path $state 'deployed.hash'
if (-not (Test-Path $hashFile) -or (Get-Content $hashFile -Raw).Trim() -ne (Get-FileHash $loadedDll).Hash)
{
    throw "The hot reload baseline for $Project isn't from the deployed DLL (redeployed since the last -Reset). Restart the game on the deployed build and run with -Reset."
}

$missing = [regex]::Matches((Get-Content (Join-Path $state 'csc.args') -Raw), '/reference:"?([^"\s]+)"?') |
    ForEach-Object { $_.Groups[1].Value } |
    Where-Object { -not (Test-Path $(if ([System.IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $projectDir $_ })) }
if ($missing)
{
    throw "References in the baseline no longer exist; run with -Reset: $($missing -join ', ')"
}

$snapshots = Get-ChildItem $state -Directory | Where-Object { $_.Name -match '^\d+$' } | Sort-Object { [int]$_.Name }
$next = [int]$snapshots[-1].Name + 1
$delta = Join-Path $state "delta-$next"

& $dotnet $tool (Join-Path $state 'csc.args') $projectDir $root $loadedDll $delta @($snapshots.FullName)
$exit = $LASTEXITCODE
if ($exit -eq 4)
{
    exit 0
}

if ($exit -ne 0)
{
    if (Test-Path $delta)
    {
        Remove-Item $delta -Recurse -Force
    }

    Write-Warning 'No delta: restart the game to load this change'
    exit $exit
}

Snapshot "$next" | Out-Null
"Delta $next ready. Apply it with ordo/apply_update, directory: $delta"
