#Requires -Version 7.4
$ErrorActionPreference='Stop'
if (!$IsWindows) { throw 'Local Windows / Docker Desktop only' }
$source=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
if ($source -ne (Get-Location).Path -or (Test-Path "$source/.git")) { throw 'Run from an isolated exported Source only' }
$lab=[IO.Path]::GetFullPath("$source/../Lab")
$evidence=[IO.Path]::GetFullPath("$source/../Evidence")
# This file is dot-sourced. Keep temporary variables out of the calling recovery loop.
& {
    foreach ($directory in $lab,$evidence) {
        if ([IO.Directory]::CreateDirectory($directory).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Refuse redirected directory'
        }
    }
    foreach ($environmentName in $env:ASPNETCORE_ENVIRONMENT,$env:DOTNET_ENVIRONMENT) {
        if ($environmentName -and $environmentName -ne 'Development') { throw 'Development only' }
    }
}
if ($env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL -or $env:DOCKER_HOST -or $env:ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES) { throw 'Conflicting session' }
function Save-A05State {
    $a05 | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$lab/instance.json" -Encoding utf8NoBOM
}
function New-A05Key([int]$Length=32) {
    [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes($Length))
}
function Save-A05Secret {
    $bytes=[Text.Encoding]::UTF8.GetBytes(($secrets | ConvertTo-Json -Compress -Depth 3))
    $protected=[Security.Cryptography.ProtectedData]::Protect($bytes,[Text.Encoding]::UTF8.GetBytes($a05.tag),'CurrentUser')
    [IO.File]::WriteAllBytes("$lab/credentials.dpapi",$protected)
}
function Read-A05Secret {
    $bytes=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes("$lab/credentials.dpapi"),[Text.Encoding]::UTF8.GetBytes($a05.tag),'CurrentUser')
    [Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json -AsHashtable
}
$a05=$secrets=$accounts=$api=$web=$grpc=$null
if (Test-Path "$lab/instance.json") {
    $a05=Get-Content -LiteralPath "$lab/instance.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($a05.tag -notmatch '^a05m08[0-9a-f]{20}$' -or $a05.source -ne $source) { throw 'Foreign lab' }
    $api="http://127.0.0.1:$([int]$a05.apiPort)"
    $web="http://127.0.0.1:$([int]$a05.webPort)"
    $grpc="http://127.0.0.1:$([int]$a05.grpcPort)"
    $secrets=Read-A05Secret
    $accounts=$secrets.accounts
}
function Write-A05Evidence([string]$Message) {
    $line=(Get-Date -Format o)+' '+$Message
    Add-Content -LiteralPath "$evidence/lab.log" -Value $line -Encoding utf8NoBOM
    Write-Host $Message
}
function Assert-A05Process([string]$Kind) {
    $meta=Get-Content -LiteralPath "$lab/$Kind.pid.json" -Raw | ConvertFrom-Json
    $process=Get-Process -Id $meta.id -ErrorAction Stop
    if ($process.StartTime.ToUniversalTime().Ticks.ToString() -ne $meta.started -or $meta.tag -ne $a05.tag -or $meta.port -ne $a05["$($Kind)Port"]) {throw "Unverified $Kind process"}
    $listeners=@(Get-NetTCPConnection -State Listen -OwningProcess $process.Id -ErrorAction Stop)
    if ($listeners.LocalPort -notcontains $meta.port -or @($listeners | Where-Object LocalAddress -ne '127.0.0.1').Count -ne 0) {throw "Unverified $Kind binding"}
    return $process
}
