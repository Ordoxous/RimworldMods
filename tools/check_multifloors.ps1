<#
.SYNOPSIS
Builds every mod that integrates with MultiFloors against MultiFloors as its author released it, not our fork.

.DESCRIPTION
Players have the Workshop MultiFloors, but with the fork checked out everything compiles against the fork, so a mod can come to need
something only the fork has without anyone noticing. This builds the mods, as they are in this checkout, in a temporary folder with
the fork's first buildable commit: MultiFloors 1.6.1.3 decompiled, changed only to build on 1.7.

It proves that they compile, not that they behave the same there.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$original = '6935cd1'
$fork = Join-Path $RepoRoot 'MultiFloors'
if (-not (Test-Path -LiteralPath (Join-Path $fork 'MultiFloors.csproj'))) { throw 'The MultiFloors fork is not checked out here' }

$mods = @(Get-RepoMods | Where-Object { $_ -ne 'MultiFloors' -and (Get-Content -LiteralPath (Join-Path $RepoRoot "$_\mod\About\About.xml") -Raw).Contains('telardo.MultiFloors') })
$temp = Join-Path ([IO.Path]::GetTempPath()) "multifloors-check-$PID"
$failed = @()
try {
    [void](New-Item -ItemType Directory -Path (Join-Path $temp 'MultiFloors'))
    foreach ($item in 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Build.local.props', 'global.json', 'build', 'shared') {
        $from = Join-Path $RepoRoot $item
        if (Test-Path -LiteralPath $from) { Copy-Item -LiteralPath $from $temp -Recurse }
    }
    foreach ($mod in $mods) {
        $to = Join-Path $temp $mod
        [void](New-Item -ItemType Directory -Path $to)
        Get-ChildItem -LiteralPath (Join-Path $RepoRoot $mod) | Where-Object Name -notin 'obj', 'bin', 'out' | Copy-Item -Destination $to -Recurse
    }
    $archive = Join-Path $temp 'fork.zip'
    git -C $fork archive --format=zip -o $archive $original
    if ($LASTEXITCODE -ne 0) { throw "The fork has no commit $original" }
    Expand-Archive -LiteralPath $archive (Join-Path $temp 'MultiFloors')
    $tests = Join-Path $temp 'MultiFloors\tests'
    if (Test-Path -LiteralPath $tests) { Remove-Item -LiteralPath $tests -Recurse -Force }

    $dotnet = Get-Dotnet
    # One solution, so the original is built once and the mods side by side
    $projects = @('MultiFloors') + $mods | ForEach-Object { "  <Project Path=`"$_/$_.csproj`" />" }
    Set-Content -LiteralPath (Join-Path $temp 'check.slnx') "<Solution>`n$($projects -join "`n")`n</Solution>"
    $log = @(& $dotnet build (Join-Path $temp 'check.slnx') -nologo -v:q 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $errors = @($log | Where-Object { $_ -match '\berror\b' } | Sort-Object -Unique)
    if ($errors | Where-Object { $_ -match 'MultiFloors\.csproj\]' }) { throw "The original MultiFloors didn't build: $($errors[0])" }
    foreach ($mod in $mods) {
        $own = @($errors | Where-Object { $_ -like "*\$mod.csproj]*" })
        if ($own) { $failed += $mod; "FAIL  $mod"; $own | Select-Object -First 5 | ForEach-Object { "      $($_.Replace("$temp\", ''))" } } else { "ok    $mod" }
    }
    if ($exit -ne 0 -and -not $failed) { throw "The build failed: $($log | Select-Object -Last 5)" }
} finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force } }
if ($failed) { exit 1 }
