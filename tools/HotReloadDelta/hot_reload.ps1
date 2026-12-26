<#
.SYNOPSIS
Applies C# changes to a running game without a restart, through .NET hot reload: the test game, or the player's own.

.DESCRIPTION
Asks the running game which build it loaded (its MVID), takes that build's exact source from the archive tools/deploy.ps1 keeps,
makes a delta from it to the source in this checkout, and applies it. So it doesn't matter what was built, deployed or promoted
since the game started, and there is nothing to prepare before editing.

Deltas chain per running game, in ~/.gabs/rimworld/sessions/<pid>-<start>/<project>: each run starts from the source the last one
applied. Restarting the game loads the deployed DLL again, without them: deploy (and promote, for the player's game) the change
for the next start. XML changes go through ordo/hot_reload_defs instead.

For the player's game (-Game Live):
- Everything that differs from the build it runs is applied. If this checkout has other work in it, pass -Files with only the
  files to take; the rest stay as the game has them. -DryRun shows what would change without applying it.
- Changes to methods with lambdas, local functions or LINQ queries are refused, since Harmony can break such a method until the
  next restart. -Force applies them anyway.

.EXAMPLE
pwsh -NoProfile -File tools/HotReloadDelta/hot_reload.ps1 -Project Tweaks
pwsh -NoProfile -File tools/HotReloadDelta/hot_reload.ps1 -Project Tweaks -Game Live -DryRun
pwsh -NoProfile -File tools/HotReloadDelta/hot_reload.ps1 -Project Tweaks -Game Live -Files Tweaks/src/GearRules.cs
pwsh -NoProfile -File tools/HotReloadDelta/hot_reload.ps1 -Project BridgeTools
#>
param(
    # The mod's folder in the repo, or BridgeTools
    [Parameter(Mandatory)] [string]$Project,
    [ValidateSet('Test', 'Live')] [string]$Game = 'Test',
    # Take only these files' changes, by path from the repo root, separated by commas
    [string]$Files,
    [switch]$DryRun,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\common.ps1')

$running = if ($Game -eq 'Live') { Get-LiveGame } else { Get-TestGame }
if (-not $running) { throw $(if ($Game -eq 'Live') { "The player's game isn't running, or its bridge can't be reached" } else { "GABS runs no test game in this session's slot" }) }
if ($Game -eq 'Test' -and ($holder = Get-SlotHolder (Get-Slot $SlotNumber)) -and $holder.Owner -ne (Get-Me)) { throw "The running test game isn't this session's: $(Show-Holder (Get-Slot $SlotNumber) (Get-Me))" }

function Invoke-Bridge([string]$tool, [hashtable]$arguments) {
    & (Join-Path $PSScriptRoot '..\gabp.ps1') $tool ($arguments | ConvertTo-Json -Compress) -Port $running.Port -Token $running.Token | Out-String | ConvertFrom-Json -Depth 100
}

# --- The build the game runs ---

$modName = $Project -eq 'BridgeTools' ? 'BridgeTools' : (Get-ModId $Project)
$info = Invoke-Bridge 'ordo/runtime_info' @{ mod = $modName }
if (-not $info.success) { throw "The game doesn't run ${Project}: $($info.message)" }
$mvid = $info.mod.moduleVersionId
if (-not $mvid) { throw "This game's bridge tools are older than this script and don't say which build is loaded. Restart the game with current ones (for the player's game: tools/promote.ps1 -Mod BridgeTools)." }
$build = Get-BuildInfo $Project $mvid
if (-not $build) { throw "The game runs a build of $Project that isn't in the archive ($mvid): it wasn't deployed through CopyToRimworld, or was pruned. Restart the game on a deployed build." }
$archive = Join-Path $BuildsDir "$Project\$mvid"
"$Project in the $($Game.ToLower()) game (pid $($running.Id)): build of $(([datetime]$build.at).ToLocalTime().ToString('yyyy-MM-dd HH:mm')), commit $($build.commit)$($build.dirty ? ' with uncommitted changes' : '')"

if ($info.debuggerAttached) { throw 'A debugger is attached, and the runtime refuses updates while one is. Detach it first.' }

$session = Join-Path $StateDir "sessions\$($running.Id)-$($running.Started.ToUniversalTime().Ticks)\$Project"
[void](New-Item -ItemType Directory -Force -Path $session)
$applied = @(Get-ChildItem -LiteralPath $session -Directory | Where-Object Name -match '^\d+$' | Sort-Object { [int]$_.Name })
$snapshots = @(Join-Path $archive 'src') + @($applied | ForEach-Object { Join-Path $_.FullName 'src' })
$last = $snapshots[-1]

# --- The source to move it to ---

$next = Join-Path $session "$($applied.Count + 1)"
if (Test-Path -LiteralPath $next) { Remove-Item -LiteralPath $next -Recurse -Force }
$to = Join-Path $next 'src'
[void](New-Item -ItemType Directory -Force -Path $to)

function Get-Sources([string]$dir) {
    [IO.Directory]::GetFiles($dir, '*.cs', 'AllDirectories') | ForEach-Object { [IO.Path]::GetRelativePath($dir, $_) } | Where-Object { $_ -notmatch '\\(obj|bin)\\' }
}
function Copy-Source([string]$from, [string]$relative) {
    $target = Join-Path $to $relative
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target))
    Copy-Item -LiteralPath (Join-Path $from $relative) $target -Force
}

$before = @(Get-Sources $last)
if ($Files) {
    foreach ($relative in $before) { Copy-Source $last $relative }
    foreach ($file in $Files.Split(',', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) {
        $relative = [IO.Path]::GetRelativePath($RepoRoot, [IO.Path]::GetFullPath($file, $RepoRoot))
        if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot $relative))) { throw "No $relative in $RepoRoot" }
        Copy-Source $RepoRoot $relative
    }
} else {
    foreach ($relative in $before) { if (Test-Path -LiteralPath (Join-Path $RepoRoot $relative)) { Copy-Source $RepoRoot $relative } }
    # New files, in the folders the project already compiles from (so not Tweaks/tools or the fork's tests)
    $folders = @($before | ForEach-Object { ($_ -split '\\' | Select-Object -SkipLast 1 | Select-Object -First ($_ -like 'tools\*' ? 3 : 2)) -join '\' } | Sort-Object -Unique)
    foreach ($folder in $folders) {
        $path = Join-Path $RepoRoot $folder
        if (-not (Test-Path -LiteralPath $path)) { continue }
        # A project's own top folder holds others that aren't compiled, so only its files are taken
        $depth = $folder -eq "tools\$Project" ? 'TopDirectoryOnly' : 'AllDirectories'
        foreach ($file in [IO.Directory]::GetFiles($path, '*.cs', $depth)) {
            $relative = [IO.Path]::GetRelativePath($RepoRoot, $file)
            if ($relative -notmatch '\\(obj|bin)\\' -and $before -notcontains $relative) { Copy-Source $RepoRoot $relative }
        }
    }
}

$after = @(Get-Sources $to)
$changed = @($after | Where-Object { $before -notcontains $_ -or (Get-FileHash -LiteralPath (Join-Path $to $_)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $last $_)).Hash }) +
    @($before | Where-Object { $after -notcontains $_ } | ForEach-Object { "$_ (removed)" })
if (-not $changed) {
    Remove-Item -LiteralPath $next -Recurse -Force
    'The game already runs this source.'
    exit 0
}
'Files that differ from what the game runs:'
$changed | ForEach-Object { "  $_" }

# --- The delta ---

$tool = Join-Path $PSScriptRoot 'bin\Debug\net10.0\HotReloadDelta.dll'
$dotnet = Get-Dotnet
if (-not (Test-Path -LiteralPath $tool) -or (Get-Item -LiteralPath $tool).LastWriteTime -lt (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'Program.cs')).LastWriteTime) {
    $log = & $dotnet build (Join-Path $PSScriptRoot 'HotReloadDelta.csproj') -nologo -v q 2>&1
    if ($LASTEXITCODE -ne 0) { throw "HotReloadDelta didn't build: $($log -join "`n")" }
}

$delta = Join-Path $next 'delta'
$options = @(if ($Game -eq 'Live' -and -not $Force) { '--refuse-lambdas' })
& $dotnet $tool @options (Join-Path $archive 'csc.args') $build.projectDir $build.root (Join-Path $archive 'loaded.dll') $delta @snapshots $to
$exit = $LASTEXITCODE
if ($exit -ne 0 -or $DryRun) {
    Remove-Item -LiteralPath $next -Recurse -Force
    if ($exit -eq 4) { 'Nothing to apply: no method, field or type changed.'; exit 0 }
    if ($exit -eq 5) { Write-Warning "Not applied. Harmony can break a changed method that has lambdas until the game restarts; leave those out with -Files, or pass -Force."; exit 5 }
    if ($exit -ne 0) { Write-Warning 'Not applied: this change needs a restart, or an error above needs fixing.'; exit $exit }
    'Dry run: nothing was applied.'
    exit 0
}

$result = Invoke-Bridge 'ordo/apply_update' @{ directory = $delta; mod = $modName }
if (-not $result.success) {
    Remove-Item -LiteralPath $next -Recurse -Force
    throw "The game refused the update: $($result.message)"
}
"Applied as update $($applied.Count + 1). It's gone when the game restarts:$($Game -eq 'Live' ? " deploy $Project and run tools/promote.ps1 -Mod $Project for the next start (fine while the game runs)." : " deploy $Project for the next start.")"

# Chains of games that have exited
foreach ($old in Get-ChildItem -LiteralPath (Join-Path $StateDir 'sessions') -Directory) {
    $id, $ticks = $old.Name -split '-'
    $process = Get-Process -Id $id -ErrorAction SilentlyContinue
    if (-not $process -or "$($process.StartTime.ToUniversalTime().Ticks)" -ne $ticks) { Remove-Item -LiteralPath $old.FullName -Recurse -Force }
}
