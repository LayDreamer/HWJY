# Compatibility entry point
#requires -Version 7.2
param([Parameter(Mandatory)][string]$OutputDirectory)
. "$PSScriptRoot/build/New-DevSigning.ps1" @PSBoundParameters
