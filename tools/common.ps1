# Shared by the scripts in tools/: where things are, which build is where, and who has which test slot. Dot-source it.

$RepoRoot = Split-Path -Parent $PSScriptRoot
$GabsDir = Join-Path $env:USERPROFILE '.gabs'
$StateDir = Join-Path $GabsDir 'rimworld'
# Every deployed build, by project and module version id (MVID), with its source: what hot_reload.ps1 makes deltas against
$BuildsDir = Join-Path $StateDir 'builds'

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
# The first test slot's install; the others are beside it, with -2, -3 (see Slots below). $TestGameDir is the one this session uses.
$TestRoot = Get-BuildSetting 'RimWorldTestDirectory' 'D:\RimWorldTest'
$TestGameDir = $TestRoot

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

# A mod folder's content as one hash with only the code of our DLLs, which test results go by. The same source file is in BridgeTools.
function Get-CodePrint([string]$dir) {
    if (-not (Test-Path -LiteralPath $dir)) { return $null }
    if (-not ('Ordo.BridgeTools.CodePrint' -as [type])) {
        Add-Type -Path (Join-Path $PSScriptRoot 'BridgeTools\CodePrint.cs') -ReferencedAssemblies 'System.Runtime', 'System.Linq', 'System.Collections', 'System.Security.Cryptography', 'System.Reflection.Metadata', 'System.Collections.Immutable', 'System.Memory', 'System.Runtime.Extensions'
    }
    return [Ordo.BridgeTools.CodePrint]::OfFolder($dir)
}

# A mod folder's exact content as one hash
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

# Every running test game, in any slot, however it was started
function Get-TestGames {
    $kept = @((Get-Slots | ForEach-Object { Get-KeptGame $_ }).Id)
    foreach ($process in Get-CimInstance Win32_Process -Filter "Name='RimWorld.exe'") {
        $slot = Get-Slots | Where-Object { "$($process.ExecutablePath)" -like "$($_.Dir)\*" }
        if (-not $slot) { continue }
        $data = if ($process.CommandLine -match '-savedatafolder=([^"]+?)"?(\s+-|\s*$)') { $Matches[1].Trim() }
        [pscustomobject]@{ Id = $process.ProcessId; Slot = $slot.Number; Data = $data; Profile = $data ? (Split-Path -Leaf $data) : 'unknown'; Started = $process.CreationDate; Kept = $kept -contains $process.ProcessId }
    }
}

# A game test_matrix.ps1 -Keep left running in a slot for its next run, or nothing. It ends itself when that doesn't come
# (ordo/keep_game), and anything else that wants its slot, profile folder or place among the games stops it.
function Get-KeptGame($slot) {
    $file = Join-Path $StateDir "slots\$($slot.Number)-kept.json"
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    try { $note = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch { return $null }
    $process = Get-Process -Id $note.Id -ErrorAction SilentlyContinue
    if (-not $process -or $process.ProcessName -ne 'RimWorld' -or $process.StartTime.ToUniversalTime().Ticks -ne $note.Started) { return $null }
    return $note
}

function Set-KeptGame($slot, $note) { [IO.File]::WriteAllText((Join-Path $StateDir "slots\$($slot.Number)-kept.json"), ($note | ConvertTo-Json)) }
function Clear-KeptGame($slot) { [IO.File]::Delete((Join-Path $StateDir "slots\$($slot.Number)-kept.json")) }

function Stop-KeptGame($slot) {
    $game = Get-KeptGame $slot
    Clear-KeptGame $slot
    if (-not $game) { return }
    $process = Get-Process -Id $game.Id -ErrorAction SilentlyContinue
    if ($process) { try { $process.Kill(); [void]$process.WaitForExit(15000) } catch { } }
}

# The test game GABS runs in this session's slot, with its bridge, or nothing
function Get-TestGame($slot = (Get-Slot $script:SlotNumber)) {
    $file = Join-Path $GabsDir "$($slot.GameId)\runtime.json"
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    try { $state = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch { return $null }  # GABS is writing it
    if (-not $state.gamePid) { return $null }
    $process = Get-Process -Id $state.gamePid -ErrorAction SilentlyContinue
    if (-not $process -or $process.Path -notlike "$($slot.Dir)\*") { return $null }
    return [pscustomobject]@{ Id = $process.Id; Profile = $state.profile; Port = $state.endpoint.port; Token = $state.endpoint.token; Started = $process.StartTime }
}

# Why another test game can't start now, or nothing. Ask and start within one Invoke-Exclusive.
function Get-GameProblem([string]$data) {
    $games = @(Get-TestGames)
    # Kept games make room
    $full = $games.Count -ge (Get-GameLimit)
    foreach ($game in $games | Where-Object Kept) { if ($full -or $game.Data -eq $data) { Stop-KeptGame (Get-Slot $game.Slot); $stopped = $true } }
    if ($stopped) { $games = @(Get-TestGames) }
    if ($data -and ($same = $games | Where-Object Data -eq $data | Select-Object -First 1)) { return "profile folder $($same.Profile) is in use by the test game in slot $($same.Slot) (pid $($same.Id))" }
    # Starts through GABS whose game isn't there yet
    $starting = @(Get-Slots | Where-Object { $slot = $_; ($games.Slot -notcontains $slot.Number) -and (Get-SlotHolder $slot).Starting }).Count
    $limit = Get-GameLimit
    if ($games.Count + $starting -ge $limit) { return "$($games.Count + $starting) test games are running, of $limit at most$($limit -lt $MaxGames ? " while the player's own game runs" : '')" }
    if ($games.Count -and (Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory).FreePhysicalMemory -lt 3MB) { return 'less than 3 GB of memory is free' }
    return $null
}

function Get-GameLimit { (Get-Process -Name RimWorld -ErrorAction SilentlyContinue | Where-Object Path -like "$LiveGameDir\*") ? 1 : $MaxGames }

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

# --- Slots ---
# A slot is a test install with a GABS game of its own, so sessions can deploy and test different builds at the same time. A
# session gets one when it first deploys or starts a game, and keeps it while a game or script of its runs there, and for
# $SlotMinutes after. Then another session may take it, and the first gets another one, with other builds in it.
# ~/.gabs/rimworld/slots/<n>.json says who used each last. All slots together run at most $MaxGames games.

$SlotCount = 3
$MaxGames = 4
$SlotMinutes = 10

function Get-Slot([int]$number) {
    $suffix = $number -eq 1 ? '' : "-$number"
    [pscustomobject]@{ Number = $number; Dir = "$TestRoot$suffix"; GameId = "rimworld$suffix"; File = (Join-Path $StateDir "slots\$number.json") }
}
function Get-Slots { 1..$SlotCount | ForEach-Object { Get-Slot $_ } }

function Get-Me { $env:CLAUDE_CODE_SESSION_ID ? $env:CLAUDE_CODE_SESSION_ID : 'user' }

# For what must not be interleaved with other sessions: the slots and starting games, or with a name, one slot's files
function Invoke-Exclusive([scriptblock]$body, [string]$name = '') {
    $mutex = [Threading.Mutex]::new($false, "Local\RimWorldTestInstall$name")
    $held = $false
    try {
        try { $held = $mutex.WaitOne(60000) } catch [Threading.AbandonedMutexException] { $held = $true }
        if (-not $held) { throw 'Another session has been changing the test installs for over a minute' }
        & $body
    } finally {
        if ($held) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}

function Read-Slot($slot) { if (Test-Path -LiteralPath $slot.File) { try { Get-Content -LiteralPath $slot.File -Raw | ConvertFrom-Json } catch { } } }

function Write-Slot($slot, $note) {
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $slot.File))
    [IO.File]::WriteAllText($slot.File, ($note | ConvertTo-Json))
}

# Who holds a slot, or nothing when anyone may take it
function Get-SlotHolder($slot) {
    $note = Read-Slot $slot
    if ($note.pid) {
        $process = Get-Process -Id $note.pid -ErrorAction SilentlyContinue
        if ($process -and $process.StartTime.ToUniversalTime().Ticks -eq $note.pidStarted) { return [pscustomobject]@{ Owner = $note.owner; What = $note.what; Script = $note.id; Starting = $false } }
    }
    $kept = (Get-KeptGame $slot).Id
    $game = Get-Process -Name RimWorld -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$($slot.Dir)\*" -and $_.Id -ne $kept } | Select-Object -First 1
    if ($game) { return [pscustomobject]@{ Owner = $note ? $note.owner : 'unknown'; What = "a test game, pid $($game.Id), since $($game.StartTime.ToString('HH:mm'))"; Script = $null; Starting = $false } }
    if (-not $note) { return $null }
    $idle = ((Get-Date).ToUniversalTime() - ([datetime]$note.at).ToUniversalTime()).TotalSeconds
    if ($note.starting -and $idle -lt 45) { return [pscustomobject]@{ Owner = $note.owner; What = $note.what; Script = $null; Starting = $true } }
    if ($idle -lt $SlotMinutes * 60) { return [pscustomobject]@{ Owner = $note.owner; What = "$($note.what), $([int]($idle / 60)) min ago"; Script = $null; Starting = $false } }
    return $null
}

# The slot this session used last, unless another took it since
function Get-MySlot([string]$me = (Get-Me)) { Get-Slots | Where-Object { (Read-Slot $_).owner -eq $me } | Select-Object -First 1 }

# Makes this script work on a slot's install
function Select-Slot($slot) { $script:SlotNumber = $slot.Number; $script:TestGameDir = $slot.Dir }

function Show-Holder($slot, [string]$me) {
    $holder = Get-SlotHolder $slot
    "slot $($slot.Number): $($holder.Owner -eq $me ? 'this session' : $holder.Owner -eq 'user' ? 'the user' : $holder.Owner), $($holder.What)"
}

# Takes this session's slot, or a free one, and selects it. Returns why it can't, or nothing. -Script holds it until this process
# ends, against its own session too, but not against what the script itself starts, which has its id in RIMWORLD_SLOT.
function Use-Slot([string]$what, [string]$me = (Get-Me), [int]$only = 0, [switch]$Script, [switch]$Starting) {
    Invoke-Exclusive {
        $slot = Get-MySlot $me
        if ($slot -and $only -and $slot.Number -ne $only) {
            if (Get-SlotHolder $slot) { return "This session's builds and slot are $($slot.GameId) (slot $($slot.Number)), not slot $only. Use that game id; if GABS doesn't know it, its MCP server needs a restart." }
            $slot = $null
        }
        if ($slot) {
            $holder = Get-SlotHolder $slot
            if ($holder.Script -and $holder.Script -ne $env:RIMWORLD_SLOT) { return "This session's own $($holder.What) is running in its slot ($($slot.Number)). Wait until it's done." }
        } else {
            # The user's Rider configurations launch the first install, so the user always gets that one, and others take it last
            $order = $only ? @($only) : $me -eq 'user' ? @(1) : @(2..$SlotCount) + 1
            $free = @($order | ForEach-Object { Get-Slot $_ } | Where-Object { -not (Get-SlotHolder $_) })
            $slot = $free | Sort-Object { $note = Read-Slot $_; $note ? ([datetime]$note.at).ToUniversalTime().Ticks : 0 } -Stable | Select-Object -First 1
            if (-not $slot) { return "No test slot is free. $(($order | ForEach-Object { Show-Holder (Get-Slot $_) $me }) -join '; '). Leave them alone and wait: a slot is free $SlotMinutes minutes after its last use." }
        }
        if ($Starting -or (Read-Slot $slot).owner -ne $me) { Stop-KeptGame $slot }
        $note = [ordered]@{ owner = $me; what = $what; root = $RepoRoot; at = (Get-Date).ToUniversalTime().ToString('o'); starting = [bool]$Starting }
        if ($Script) {
            $note.id = [guid]::NewGuid().ToString()
            $note.pid = $PID
            $note.pidStarted = (Get-Process -Id $PID).StartTime.ToUniversalTime().Ticks
            $env:RIMWORLD_SLOT = $note.id
        }
        # What a script starts leaves the script's note alone
        if ($Script -or -not (Get-SlotHolder $slot).Script) { Write-Slot $slot $note }
        Select-Slot $slot
    }
}

# Starts the slot's $SlotMinutes again, when its owner has just finished something
function Update-Slot($slot) {
    $note = Read-Slot $slot
    if (-not $note) { return }
    $note.at = (Get-Date).ToUniversalTime().ToString('o')
    $note.starting = $false
    Write-Slot $slot $note
}

# Builds of ours in the selected slot that this session didn't deploy from this checkout, among these mods and the bridge tools
function Get-ForeignBuilds([string[]]$packageIds, [string]$me = (Get-Me)) {
    foreach ($name in @(Get-RepoMods) + 'BridgeTools') {
        if ($name -ne 'BridgeTools' -and $packageIds -notcontains (Get-ModId $name)) { continue }
        $dir = Get-DeployDir $TestGameDir $name
        if (-not (Test-Path -LiteralPath $dir) -or (Test-Link $dir) -or (Test-Link (Split-Path -Parent $dir))) { "${name}: the player's build (never deployed to this slot)"; continue }
        $dll = Get-DeployedDll $TestGameDir $name
        $note = Join-Path $StateDir "slots\$($script:SlotNumber)-deployed.json"
        $by = if (Test-Path -LiteralPath $note) { (Get-Content -LiteralPath $note -Raw | ConvertFrom-Json).$name }
        $build = if (Test-Path -LiteralPath $dll) { Get-BuildInfo $name (Get-Mvid $dll) }
        if (-not $by) { $by = $build }
        if ($by -and ($by.session -ne $me -or $by.root -ne $RepoRoot)) { "${name}: built in $($by.root) at commit $($build.commit)$($build.dirty ? ' with uncommitted changes' : '')$($by.session -ne $me ? ', by another session' : '')" }
    }
}

# Who deployed a project to the selected slot. The archive only knows who first made that exact build.
function Save-Deployer([string]$project) {
    $file = Join-Path $StateDir "slots\$($script:SlotNumber)-deployed.json"
    $notes = (Test-Path -LiteralPath $file) ? (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable) : @{}
    $notes[$project] = @{ session = Get-Me; root = $RepoRoot; at = (Get-Date).ToUniversalTime().ToString('o') }
    [IO.File]::WriteAllText($file, ($notes | ConvertTo-Json))
}

Select-Slot ((Get-MySlot) ?? (Get-Slot 1))
