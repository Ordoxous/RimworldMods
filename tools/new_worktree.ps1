<#
.SYNOPSIS
Makes a checkout of its own for one piece of work, with the MultiFloors fork in it, so sessions don't edit, build or commit each
other's files.

.DESCRIPTION
Creates ../RimworldMods.worktrees/<name> on a new branch <name> from main, with a worktree of the fork inside (on a branch of the same
name), and this machine's Directory.Build.local.props. Uncommitted changes stay behind in the checkout they were made in.

Builds deploy to the same test install from anywhere: tools/deploy.ps1 and test_matrix.ps1 keep sessions apart there.

When the work is done, commit in the worktree and fast-forward main from the main checkout (git merge --ff-only <name>), in the fork too
if it changed. -Remove then takes the worktree and its merged branches away; git refuses while something in it isn't committed or merged.

.EXAMPLE
pwsh -NoProfile -File tools/new_worktree.ps1 -Name trade-dialog
pwsh -NoProfile -File tools/new_worktree.ps1 -Name trade-dialog -Remove
#>
param(
    [Parameter(Mandatory)] [ValidatePattern('^[a-z0-9][a-z0-9-]*$')] [string]$Name,
    [switch]$Remove
)
$ErrorActionPreference = 'Stop'

function Invoke-Git { & git @args; if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed" } }

# The main checkout, from any worktree
$main = Split-Path -Parent (Resolve-Path (git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir)).Path
$path = Join-Path "$main.worktrees" $Name
$fork = Join-Path $main 'MultiFloors'
$hasFork = Test-Path -LiteralPath (Join-Path $fork '.git')

if ($Remove) {
    if ($hasFork -and (Test-Path -LiteralPath (Join-Path $path 'MultiFloors'))) {
        Invoke-Git -C $fork worktree remove (Join-Path $path 'MultiFloors')
        Invoke-Git -C $fork branch -d $Name
    }
    Invoke-Git -C $main worktree remove $path
    Invoke-Git -C $main branch -d $Name
    "Removed $path"
    exit 0
}

Invoke-Git -C $main worktree add -b $Name $path main
if ($hasFork) { Invoke-Git -C $fork worktree add -b $Name (Join-Path $path 'MultiFloors') main }
$local = Join-Path $main 'Directory.Build.local.props'
if (Test-Path -LiteralPath $local) { Copy-Item -LiteralPath $local $path }
"Ready: $path"
