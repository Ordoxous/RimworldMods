<#
.SYNOPSIS
Claude Code PreToolUse hook for gabs games_stop and games_kill: a session may only stop the test game it started.

.DESCRIPTION
Each session has a test slot of its own, with its own GABS game (rimworld, rimworld-2, ...), and GABS stops whatever holds
that game, whoever started it. (It goes by the process id it launched, not by name: checked with GABS 1.1.2 on 2026-12-26, so a
RimWorld it didn't start is safe.)
rimworld-main is the player's own game, which only the player closes.

Reads the tool call from stdin. Exit 2 blocks the call and shows the message to Claude. Anything unexpected blocks too, since other
exit codes would let the call through.
#>
$ErrorActionPreference = 'Stop'
try {
    . (Join-Path $PSScriptRoot 'common.ps1')
    $call = [Console]::In.ReadToEnd() | ConvertFrom-Json
    # The game's id or its launch target
    $gameId = "$($call.tool_input.gameId)"
    if ($gameId -and $gameId -notmatch 'rimworld') { exit 0 }
    if ($gameId -eq 'rimworld-main' -or $gameId -like "$LiveGameDir*") {
        [Console]::Error.WriteLine("Blocked: rimworld-main is the user's own game, with their colony in it. Ask them to save and close it.")
        exit 2
    }
    $me = $call.session_id ?? (Get-Me)
    $slot = Get-Slots | Where-Object { $_.GameId -eq $gameId -or $gameId -like "$($_.Dir)\*" } | Select-Object -First 1
    if (-not $slot) { exit 0 }
    $holder = Get-SlotHolder $slot
    if (-not $holder) { exit 0 }
    # Its owner keeps the slot for a while after the game ends
    if ($holder.Owner -eq $me) { Update-Slot $slot; exit 0 }
    [Console]::Error.WriteLine("Blocked: that's another session's test game. $(Show-Holder $slot $me). Leave it alone.")
    exit 2
} catch {
    [Console]::Error.WriteLine("Blocked: tools/guard_test_slot.ps1 couldn't check who started the test game: $($_.Exception.Message)")
    exit 2
}
