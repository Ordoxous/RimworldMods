<#
.SYNOPSIS
Shows the test slots: who has each, which games run there, and when each is free again.

.DESCRIPTION
How slots work is described in common.ps1. -Release gives this session's slot back at once, when nothing runs in it, instead of
after its idle time. The builds in it stay until another session deploys over them.

.EXAMPLE
pwsh -NoProfile -File tools/slots.ps1
pwsh -NoProfile -File tools/slots.ps1 -Release
#>
param([switch]$Release)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$me = Get-Me

if ($Release) {
    Invoke-Exclusive {
        $slot = Get-MySlot $me
        if (-not $slot) { 'This session has no slot.'; return }
        $holder = Get-SlotHolder $slot
        if ($holder.Script -or (Get-TestGames | Where-Object { $_.Slot -eq $slot.Number -and -not $_.Kept })) { "Slot $($slot.Number) is still in use: $($holder.What)"; exit 1 }
        Stop-KeptGame $slot
        [IO.File]::Delete($slot.File)
        "Slot $($slot.Number) is free."
    }
    exit 0
}

$games = @(Get-TestGames)
foreach ($slot in Get-Slots) {
    $holder = Get-SlotHolder $slot
    $who = -not $holder ? 'free' : (Show-Holder $slot $me) -replace '^slot \d+: ', ''
    "slot $($slot.Number)  $($slot.GameId.PadRight(10))  $($slot.Dir)$((Test-Path -LiteralPath $slot.Dir) ? '' : ' (made on first use)')  $who"
    $games | Where-Object Slot -eq $slot.Number | ForEach-Object { "          $($_.Profile), pid $($_.Id), since $($_.Started.ToString('HH:mm:ss'))$($_.Kept ? ', kept for the next run' : '')" }
}
"$($games.Count) of $(Get-GameLimit) test games running"
