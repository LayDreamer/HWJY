# After stopping the normal lab application, leave assembly discovery enabled but omit the candidate switch.
param([switch]$EnableLocal)
$ErrorActionPreference='Stop'
if (!$EnableLocal) {throw 'Explicit local check required'}
. "$PSScriptRoot/Lab.ps1" -Action Check -EnableLocal
. "$PSScriptRoot/App.ps1"
. "$PSScriptRoot/Host.ps1"
Confirm-M02Idle
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:DOTNET_ENVIRONMENT='Development'
$env:HWJY_M02_UUID=$state.uuid
$env:HWJY_M02_LAB='b72f91'
Invoke-M02Host Api -WithoutDesign
try {
    $api="http://127.0.0.1:$($state.api)"
    $spec=Invoke-RestMethod "$api/doc/admin/swagger/admin/swagger.json" -NoProxy
    $routes=@($spec.paths.PSObject.Properties.Name)
    if ($routes -notcontains '/api/admin/auth/login' -or @($routes | Where-Object {$_ -match 'campaign-design'}).Count -gt 0) {throw 'Unconfirmed default closure'}
    $response=Invoke-WebRequest "$api/api/admin/campaign-design/scope" -NoProxy -SkipHttpErrorCheck
    if ($response.StatusCode -ne 404) {throw "Expected unregistered endpoint, received $($response.StatusCode)"}
    Write-Host 'PASS Development without switch: login route present, 0 design routes, scope HTTP 404'
} finally {
    Invoke-M02Host StopApi
}
