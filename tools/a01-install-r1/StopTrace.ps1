#requires -Version 7.4
# Preserve the original ownership and zero-connection guards, then verify the actual exit status.
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if($PWD.Path -notmatch '^D:\\Code\\HWJY\\I01\\(?:[a-zA-Z0-9_-]+\\){1,2}T3j?\\Source$' -or
   (Test-Path .git) -or $env:DOCKER_HOST -or (docker context show) -ne 'desktop-linux' -or
   (docker context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -ne 'npipe:////./pipe/dockerDesktopLinuxEngine'){
    throw 'Use a local A03 trial only'
}
. ./tools/CodeTrace/Lab.ps1 Proof
Assert-Quiescent
$targetId=$p.id
docker stop --timeout 120 $targetId | Out-Null
$result=(docker inspect $targetId|ConvertFrom-Json)[0]
Write-Host "Database status=$($result.State.Status) exit=$($result.State.ExitCode) OOM=$($result.State.OOMKilled)"
if($result.Id -cne $targetId -or $result.State.Status -ne 'exited' -or $result.State.ExitCode -ne 0 -or $result.State.OOMKilled){throw 'Dedicated MySQL shutdown was not clean'}
Write-Host 'Dedicated db stopped, volume retained'
