# Shared by the scripts in tools/: where things are, which build is where, and who has the test slot. Dot-source it.

$RepoRoot = Split-Path -Parent $PSScriptRoot
$GabsDir = Join-Path $env:USERPROFILE '.gabs'
$StateDir = Join-Path $GabsDir 'rimworld'
# Every deployed build, by project and module version id (MVID), with its source: what hot_reload.ps1 makes deltas against
$BuildsDir = Join-Path $StateDir 'builds'
$SlotFile = Join-Path $StateDir 'slot.json'

# The same overrides the build reads, from the git-ignored Directory.Build.local.props
function Get-BuildSetting([string]$name, [string]$default) {
    $file = Join-Path $RepoRoot 'Directory.Build.local.props'
    if (Test-Path -LiteralPath $file) {
        $match = Select-String -LiteralPath $file -Pattern "<$name>(.*)</$name>" | Select-Object -First 1
        if ($match) { return $match.Matches[0].Groups[1].Value }
    }
    return $default
}

$SteamLibrary = Get-BuildSetting 'SteamLibraryDirectory' 'D:\SteamLibrary'
$LiveGameDir = Get-BuildSetting 'RimWorldDirectory' "$SteamLibrary\steamapps\common\RimWorld"
$TestGameDir = Get-BuildSetting 'RimWorldTestDirectory' 'D:\RimWorldTest'

# Mods whose packageId isn't Ordo.<folder>
$PackageIds = @{ MultiFloors = 'telardo.multifloors' }
function Get-ModId([string]$name) { $PackageIds[$name] ?? "ordo.$($name.ToLowerInvariant())" }

# Mods built here are told apart by their content; anyone else's by its files' sizes and times, since they can be huge
function Test-OurMod([string]$packageId) { $packageId -like 'ordo.*' -or $PackageIds.Values -contains $packageId }

function Get-RepoMods {
    Get-ChildItem -LiteralPath $RepoRoot -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName "$($_.Name).csproj") } | ForEach-Object Name
}

# Where a project is deployed in a game folder. BridgeTools is a RimBridgeServer companion, not a mod.
function Get-DeployDir([string]$gameDir, [string]$project) {
    if ($project -eq 'BridgeTools') { Join-Path $gameDir 'BridgeTools\Ordo' } else { Join-Path $gameDir "Mods\$project" }
}

function Get-DeployedDll([string]$gameDir, [string]$project) {
    if ($project -eq 'BridgeTools') { Join-Path $gameDir 'BridgeTools\Ordo\Ordo.BridgeTools.dll' } else { Join-Path $gameDir "Mods\$project\Assemblies\$project.dll" }
}

function Get-Dotnet {
    # The first dotnet that has an SDK: PATH can put a runtime-only install in Program Files ahead of ~/.dotnet
    $candidates = @(Join-Path $env:USERPROFILE '.dotnet\dotnet.exe') + @(Get-Command dotnet -All -ErrorAction SilentlyContinue | ForEach-Object { $_.Source })
    $dotnet = $candidates | Where-Object { (Test-Path $_) -and (& $_ --list-sdks 2>$null) } | Select-Object -First 1
    if (-not $dotnet) { throw "No dotnet with an SDK found. Tried: $($candidates -join ', ')" }
    return $dotnet
}

# --- Builds ---

# The module version id the compiler gave a DLL. Builds are deterministic, so the same source gives the same id.
function Get-Mvid([string]$dll) {
    $stream = [IO.MemoryStream]::new([IO.File]::ReadAllBytes($dll))
    $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        return $metadata.GetGuid($metadata.GetModuleDefinition().Mvid).ToString()
    } finally { $pe.Dispose() }
}

function Get-BuildInfo([string]$project, [string]$mvid) {
    $file = Join-Path $BuildsDir "$project\$mvid\build.json"
    if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw | ConvertFrom-Json }
}

# A mod folder's content as one hash. Must match ResultStore.ContentFingerprint in BridgeTools.
function Get-Fingerprint([string]$dir) {
    if (-not (Test-Path -LiteralPath $dir)) { return $null }
    $files = [Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($file in [IO.Directory]::GetFiles($dir, '*', 'AllDirectories')) {
        $files[[IO.Path]::GetRelativePath($dir, $file).Replace('\', '/').ToLowerInvariant()] = $file
    }
    $hash = [Security.Cryptography.IncrementalHash]::CreateHash('SHA256')
    foreach ($entry in $files.GetEnumerator()) {
        $hash.AppendData([Text.Encoding]::UTF8.GetBytes($entry.Key + "`n"))
        $hash.AppendData([IO.File]::ReadAllBytes($entry.Value))
    }
    return [Convert]::ToHexString($hash.GetHashAndReset()).Substring(0, 16).ToLowerInvariant()
}

# Names, sizes and times only. Must match ResultStore.StampFingerprint in BridgeTools.
function Get-StampFingerprint([string]$dir) {
    if (-not (Test-Path -LiteralPath $dir)) { return $null }
    $lines = foreach ($file in [IO.DirectoryInfo]::new($dir).GetFiles('*', 'AllDirectories')) {
        "$([IO.Path]::GetRelativePath($dir, $file.FullName).Replace('\', '/').ToLowerInvariant())|$($file.Length)|$($file.LastWriteTimeUtc.Ticks)"
    }
    $sorted = [string[]]@($lines)
    [Array]::Sort($sorted, [StringComparer]::Ordinal)
    $bytes = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($sorted -join "`n")))
    return [Convert]::ToHexString($bytes).Substring(0, 16).ToLowerInvariant()
}

function Get-PackageId([string]$modDir) {
    $about = Join-Path $modDir 'About\About.xml'
    if (-not (Test-Path -LiteralPath $about)) { return $null }
    try {
        $id = ([xml][IO.File]::ReadAllText($about)).ModMetaData.packageId
        if ($id -is [string] -and $id.Trim()) { return $id.Trim().ToLowerInvariant() }
    } catch { }
    return $null
}

# --- Files ---

function Test-Link([string]$path) {
    $item = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    return $item -and [bool]($item.Attributes -band [IO.FileAttributes]::ReparsePoint)
}

# Replaces one file even while a game has it loaded: a loaded DLL can't be overwritten, but it can be renamed out of the way
function Set-File([string]$source, [string]$target) {
    $new = "$target.new"
    [IO.File]::Copy($source, $new, $true)
    try { [IO.File]::Move($new, $target, $true) }
    catch {
        $aside = Join-Path ([IO.Path]::GetPathRoot($target)) 'RimWorldReplaced'
        [void](New-Item -ItemType Directory -Force -Path $aside)
        # What earlier replacements left, once no game has it open
        foreach ($old in [IO.Directory]::GetFiles($aside)) { try { [IO.File]::Delete($old) } catch { } }
        [IO.File]::Move($target, (Join-Path $aside "$([guid]::NewGuid().ToString('N')).old"))
        [IO.File]::Move($new, $target)
    }
}

# Makes a folder of ours hold exactly the source's files, touching only those that differ
function Sync-Folder([string]$source, [string]$target) {
    if (Test-Link $target) { throw "$target is a link; refusing to write through it" }
    [void](New-Item -ItemType Directory -Force -Path $target)
    $wanted = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in [IO.Directory]::GetFiles($source, '*', 'AllDirectories')) {
        $relative = [IO.Path]::GetRelativePath($source, $file)
        [void]$wanted.Add($relative)
        $to = Join-Path $target $relative
        if ((Test-Path -LiteralPath $to) -and [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($file), [byte[]][IO.File]::ReadAllBytes($to))) { continue }
        [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to))
        Set-File $file $to
    }
    foreach ($file in [IO.Directory]::GetFiles($target, '*', 'AllDirectories')) {
        if (-not $wanted.Contains([IO.Path]::GetRelativePath($target, $file))) { [IO.File]::Delete($file) }
    }
    foreach ($dir in [IO.Directory]::GetDirectories($target, '*', 'AllDirectories') | Sort-Object Length -Descending) {
        if (-not [IO.Directory]::EnumerateFileSystemEntries($dir).GetEnumerator().MoveNext()) { [IO.Directory]::Delete($dir) }
    }
}

# --- Games ---

# The running test game, from GABS's claim, or nothing
function Get-TestGame {
    $file = Join-Path $StateDir 'runtime.json'
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    try { $state = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch { return $null }  # GABS is writing it
    if (-not $state.gamePid) { return $null }
    $process = Get-Process -Id $state.gamePid -ErrorAction SilentlyContinue
    if (-not $process -or $process.Path -notlike "$TestGameDir\*") { return $null }
    return [pscustomobject]@{ Id = $process.Id; Profile = $state.profile; Port = $state.endpoint.port; Token = $state.endpoint.token; Started = $process.StartTime }
}

# The player's own game when its bridge can be reached: started from Steam (the bridge runs standalone and BridgeTools saves its
# port and token), or through GABS as rimworld-main
function Get-LiveGame {
    $file = Join-Path $StateDir 'standalone.json'
    if (Test-Path -LiteralPath $file) {
        $saved = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $process = Get-Process -Id $saved.pid -ErrorAction SilentlyContinue
        if ($process -and $process.ProcessName -eq 'RimWorld') {
            return [pscustomobject]@{ Id = $process.Id; Port = $saved.port; Token = $saved.token; Started = $process.StartTime }
        }
    }
    $file = Join-Path $GabsDir 'rimworld-main\runtime.json'
    if (Test-Path -LiteralPath $file) {
        $state = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $process = if ($state.gamePid) { Get-Process -Id $state.gamePid -ErrorAction SilentlyContinue }
        if ($process -and $process.ProcessName -eq 'RimWorld') {
            return [pscustomobject]@{ Id = $process.Id; Port = $state.endpoint.port; Token = $state.endpoint.token; Started = $process.StartTime }
        }
    }
    return $null
}

# --- The test slot ---
# Sessions share one test install and GABS's one RimWorld slot. slot.json says who used it last and for what; the slot is held
# while that session's script or test game runs. Work that must not be interleaved goes through Invoke-Exclusive.

function Get-Me { $env:CLAUDE_CODE_SESSION_ID ? $env:CLAUDE_CODE_SESSION_ID : 'user' }

function Invoke-Exclusive([scriptblock]$body) {
    $mutex = [Threading.Mutex]::new($false, 'Local\RimWorldTestInstall')
    $held = $false
    try {
        try { $held = $mutex.WaitOne(60000) } catch [Threading.AbandonedMutexException] { $held = $true }
        if (-not $held) { throw 'Another session has been changing the test install for over a minute' }
        & $body
    } finally {
        if ($held) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}

# Who holds the slot, or nothing when it's free
function Get-SlotHolder {
    $slot = if (Test-Path -LiteralPath $SlotFile) { try { Get-Content -LiteralPath $SlotFile -Raw | ConvertFrom-Json } catch { } }
    if ($slot.pid) {
        $process = Get-Process -Id $slot.pid -ErrorAction SilentlyContinue
        if ($process -and $process.StartTime.ToUniversalTime().Ticks -eq $slot.pidStarted) { return [pscustomobject]@{ Owner = $slot.owner; Id = $slot.id; What = $slot.what; Script = $true } }
    }
    $game = Get-TestGame
    if ($game) {
        # A game older than the note was started by something that leaves none
        $known = $slot -and $game.Started -gt ([datetime]$slot.at).ToLocalTime().AddSeconds(-5)
        return [pscustomobject]@{ Owner = $known ? $slot.owner : 'unknown'; Id = $null; What = "test game $($game.Profile), pid $($game.Id), since $($game.Started.ToString('HH:mm'))"; Script = $false }
    }
    # GABS is still starting the game
    if ($slot -and -not $slot.pid -and $slot.starting -and ((Get-Date).ToUniversalTime() - ([datetime]$slot.at).ToUniversalTime()).TotalSeconds -lt 45) {
        return [pscustomobject]@{ Owner = $slot.owner; Id = $null; What = $slot.what; Script = $false }
    }
    return $null
}

# Why this session can't use the slot now, or nothing. A running script holds it against its own session too, but not against
# what the script itself starts, which has its id in RIMWORLD_SLOT.
function Get-SlotProblem([string]$me = (Get-Me)) {
    $holder = Get-SlotHolder
    if (-not $holder) { return $null }
    if ($holder.Script) { if ($holder.Id -eq $env:RIMWORLD_SLOT) { return $null } }
    elseif ($holder.Owner -eq $me) { return $null }
    $who = $holder.Owner -eq $me ? 'this session' : $holder.Owner -eq 'unknown' ? 'an unknown session' : "another session ($($holder.Owner))"
    return "The test slot is taken by ${who}: $($holder.What). Leave it alone, and wait until it's done."
}

function Set-Slot([string]$what, [string]$me = (Get-Me), [switch]$Script, [switch]$Starting) {
    $slot = [ordered]@{ owner = $me; what = $what; root = $RepoRoot; at = (Get-Date).ToUniversalTime().ToString('o'); starting = [bool]$Starting }
    if ($Script) {
        $slot.id = [guid]::NewGuid().ToString()
        $slot.pid = $PID
        $slot.pidStarted = (Get-Process -Id $PID).StartTime.ToUniversalTime().Ticks
        $env:RIMWORLD_SLOT = $slot.id
    }
    [void](New-Item -ItemType Directory -Force -Path $StateDir)
    [IO.File]::WriteAllText($SlotFile, ($slot | ConvertTo-Json))
}
