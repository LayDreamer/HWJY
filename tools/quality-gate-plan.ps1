[CmdletBinding()]
param(
    [string]$EventName = $env:GITHUB_EVENT_NAME,
    [string]$EventPath = $env:GITHUB_EVENT_PATH,
    [string]$RepositoryRoot = (Split-Path $PSScriptRoot -Parent),
    [switch]$LibraryOnly
)

. "$PSScriptRoot/quality/quality-gate-plan.ps1" @PSBoundParameters
