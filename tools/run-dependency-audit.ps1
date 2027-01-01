# Compatibility entry point
[CmdletBinding()]
param()
& "$PSScriptRoot/quality/run-dependency-audit.ps1"
exit $LASTEXITCODE
