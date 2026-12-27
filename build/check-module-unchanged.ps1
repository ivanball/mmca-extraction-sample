<#
.SYNOPSIS
    Shows whether a module's code changed while it moved into a service of its own.
.DESCRIPTION
    Compares every file under Source/Modules/<Module> at the monolith tag with the same folder at a
    later commit. Prints each file that was changed, added or removed, and exits 1 if there is one.
.PARAMETER Ref
    The commit to compare with the monolith: a tag, a branch or a commit id. HEAD by default.
.PARAMETER Baseline
    The commit the module is compared against.
.PARAMETER Module
    The module's folder name.
.EXAMPLE
    pwsh build/check-module-unchanged.ps1 -Ref 4-own-database
#>
[CmdletBinding()]
param(
    [string] $Ref = 'HEAD',
    [string] $Baseline = '1-monolith',
    [string] $Module = 'Orders'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$path = "Source/Modules/$Module"

function Invoke-Git {
    $output = & git -C $root @args
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed. A shallow clone has no tags: fetch them with 'git fetch --tags --unshallow'."
    }
    return $output
}

foreach ($commit in $Baseline, $Ref) {
    Invoke-Git rev-parse --verify --quiet "$commit^{commit}" | Out-Null
}

$files = @(Invoke-Git ls-tree -r --name-only $Baseline -- $path)
if ($files.Count -eq 0) {
    throw "There are no files under $path at $Baseline, so there is nothing to compare."
}

# Without rename detection a moved file shows as one removed and one added, which is what it is.
$changes = @(Invoke-Git diff --name-status --no-renames $Baseline $Ref -- $path)
if ($changes.Count -gt 0) {
    Write-Output "$path is NOT the same at $Baseline and $Ref. Changed (M), added (A) or removed (D):"
    $changes | ForEach-Object { Write-Output "  $_" }
    exit 1
}

Write-Output "$path is the same at $Baseline and $Ref ($($files.Count) files, 0 changed)."
exit 0
