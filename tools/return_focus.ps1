<#
.SYNOPSIS
Gives focus back to whatever had it when a windowed test game takes it on launch.

.DESCRIPTION
Waylith creates its window through GLFW with focus-on-show on and has no option to turn it off, so a windowed game takes
the keyboard when its window appears. Start this in the background just before games_start: it keeps note of the window
in use, and when a test game's window takes focus, gives it back. It keeps watching for -GraceSeconds afterwards, because
the game can take focus again as it finishes loading, so clicking into the test game in that time is undone too. It exits
after -TimeoutSeconds if no test game takes focus. A minimized game stops drawing, so this restores focus rather than
minimizing the game.

Only games run from a test install count. The player's own game has the same process name, and is a window like any other
here: they can switch to it at any time, and it gets focus back if a test game takes it.
#>
param(
    [int]$TimeoutSeconds = 240,
    [int]$GraceSeconds = 30
)

. "$PSScriptRoot\common.ps1"

Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class FocusNative
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}
"@

function Describe([IntPtr]$window) {
    $id = [uint32]0
    [void][FocusNative]::GetWindowThreadProcessId($window, [ref]$id)
    $process = Get-Process -Id $id -ErrorAction SilentlyContinue
    $title = New-Object System.Text.StringBuilder 256
    [void][FocusNative]::GetWindowText($window, $title, 256)
    # Slot 1 runs from $TestRoot, the others from $TestRoot-2, -3
    $isTestGame = $process.ProcessName -eq "RimWorld" -and ($process.Path -like "$TestRoot\*" -or $process.Path -like "$TestRoot-*\*")
    return @{ Process = $process.ProcessName; Title = $title.ToString(); IsTestGame = $isTestGame }
}

function Restore([IntPtr]$window) {
    # Windows only lets a background process set the foreground window just after a key event, so tap Alt first
    [FocusNative]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
    [FocusNative]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
    return [FocusNative]::SetForegroundWindow($window)
}

# The last window in use that isn't a test game
$previous = [IntPtr]::Zero
Write-Output "Watching for a test game to take focus"
$clock = [System.Diagnostics.Stopwatch]::StartNew()
$firstTaken = $null
$restores = 0
while ($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
    if ($firstTaken -ne $null -and ($clock.Elapsed.TotalSeconds - $firstTaken) -gt $GraceSeconds) {
        break
    }

    $current = [FocusNative]::GetForegroundWindow()
    if ($current -eq [IntPtr]::Zero -or $current -eq $previous) {
        # Nothing has changed, or Windows is between windows
    }
    elseif (-not (Describe $current).IsTestGame) {
        $previous = $current
    }
    elseif ([FocusNative]::IsWindow($previous)) {
        if ($firstTaken -eq $null) {
            $firstTaken = $clock.Elapsed.TotalSeconds
        }

        $owner = Describe $previous
        $given = Restore $previous
        $restores++
        Write-Output ("{0:N1}s: a test game took focus; given back to $($owner.Process): {1}" -f $clock.Elapsed.TotalSeconds, $given)
    }

    Start-Sleep -Milliseconds 100
}

if ($restores -eq 0) {
    Write-Output "No test game took focus within $TimeoutSeconds s"
}
else {
    Write-Output "Gave focus back $restores time(s)"
}
