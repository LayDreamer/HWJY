# Source this script, capture the return value, and do NOT print credentials or bearer headers.
. "$PSScriptRoot/Common.ps1"
function Connect-A05([Parameter(Mandatory)][string]$Name) {
    if (!$accounts.ContainsKey($Name)) {throw 'Unknown A05 identity'}
    $null=Assert-A05Process api
    $body=@{userName=$Name;password=$accounts[$Name];accountType=1} | ConvertTo-Json -Compress
    try {
        $login=Invoke-RestMethod "$api/api/admin/auth/login" -Method Post -Body $body -ContentType application/json -NoProxy -SkipHttpErrorCheck -MaximumRedirection 0 -TimeoutSec 15
    } catch {throw 'A05 login transport failed'}
    if (!$login.data.accessToken -or !$login.success) {throw 'A05 login rejected'}
    return 'Bearer '+$login.data.accessToken
}
