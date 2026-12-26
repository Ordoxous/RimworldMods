<#
.SYNOPSIS
Claude Code PreToolUse hook for gabs games_kill: blocks it while a RimWorld other than a test game is running.

.DESCRIPTION
games_kill stops games by process name, so it could close the player's own game along with, or instead of, the test game.
Test games run from -TestDir; any other RimWorld counts as the player's. Reads the tool call from stdin. Exit 2 blocks the
call and shows the message to Claude. Anything unexpected blocks too, since other exit codes would let the call through.
#>
param(
    [string]$TestDir = 'D:\RimWorldTest'
)

$ErrorActionPreference = 'Stop'

try {
    $call = [Console]::In.ReadToEnd() | ConvertFrom-Json
    # gameId may be the id or the launch target, and both name RimWorld
    $gameId = $call.tool_input.gameId
    if ($gameId -and $gameId -notmatch 'rimworld') { exit 0 }

    $games = @(Get-Process -Name RimWorld -ErrorAction SilentlyContinue)
    # A path that can't be read (a game run as administrator) counts as the player's
    $others = @($games | Where-Object { -not $_.Path -or $_.Path -notlike "$TestDir\*" })
    if (-not $others) { exit 0 }

    $tests = @($games | Where-Object { $_.Path -like "$TestDir\*" })
    $message = "Blocked: games_kill stops games by process name, and a RimWorld that isn't a test game is running (pid $($others.Id -join ', ')), probably the user's own. Leave it alone."
    if ($tests) {
        $message += " Test games running: pid $($tests.Id -join ', '). If this session started one, stop it by that id with Stop-Process, after checking its Path is under $TestDir."
    }
    [Console]::Error.WriteLine($message)
    exit 2
} catch {
    [Console]::Error.WriteLine("Blocked: tools/guard_games_kill.ps1 couldn't check which games are running: $($_.Exception.Message)")
    exit 2
}
