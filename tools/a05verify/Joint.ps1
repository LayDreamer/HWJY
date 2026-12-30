#Requires -Version 7.4
param([ValidateSet('Read','Confirm')][string]$Phase='Read')
. "$PSScriptRoot/../a05lab/Client.ps1"
. "$PSScriptRoot/../a05lab/Database.ps1"
Assert-A05Db
if ((Split-Path (Split-Path $source) -Leaf) -ne 'T5') {throw 'Use the exclusive T5/Source only'}
$payload=@{phase=$Phase;api=$api;actor=Connect-A05 owner}
function Initialize-JointActors {
    function Assert-I01Loopback($processRecord,[int]$port) {
        $p=Get-Process -Id $processRecord.pid
        if ($p.ProcessName -ne 'dotnet' -or $p.StartTime.ToUniversalTime().Ticks.ToString() -ne $processRecord.start -or
            $port -lt 1024 -or !(Get-NetTCPConnection -State Listen -LocalAddress 127.0.0.1 -LocalPort $port -OwningProcess $p.Id)) {
            throw 'Foreign process or unverified binding'
        }
    }
    function Connect-I01Actor($port, $name, $path) {
        $login=@{userName=$name;accountType=1;password=[IO.File]::ReadAllText($path).Trim()} | ConvertTo-Json -Compress
        try {
            $auth=Invoke-RestMethod "http://127.0.0.1:$port/api/admin/auth/login" -Method Post -Body $login -ContentType application/json -NoProxy -SkipHttpErrorCheck -MaximumRedirection 0 -TimeoutSec 20
        } catch {throw 'I01 login transport failed'}
        if (!$auth.data.accessToken -or !$auth.success) {throw 'I01 isolated login rejected'}
        'Bearer '+$auth.data.accessToken
    }
    $trace=[IO.Path]::GetFullPath("$source/../../T3j/Lab")
    $unit=[IO.Path]::GetFullPath("$source/../../T4j/private")
    $ct=Get-Content "$trace/proof.json" -Raw | ConvertFrom-Json
    $ur=Get-Content "$unit/state.json" -Raw | ConvertFrom-Json
    if ($ct.project -cnotmatch '^ct[a-f0-9]{32}$' -or $ur.name -cnotmatch '^a04d03-[a-f0-9]{14}$') {throw 'Unknown lab'}
    $ctProcess=Get-Content "$trace/api.pid" -Raw | ConvertFrom-Json
    $urProcess=Get-Content "$unit/api.json" -Raw | ConvertFrom-Json
    if ($ctProcess.port -ne $ct.api -or $urProcess.apiPort -ne $ur.apiPort -or $urProcess.name -ne $ur.name) {throw 'Lab routing mismatch'}
    Assert-I01Loopback $ctProcess $ct.api
    Assert-I01Loopback $urProcess $ur.apiPort
    $payload.trace="http://127.0.0.1:$($ct.api)"
    $payload.unit="http://127.0.0.1:$($ur.apiPort)"
    foreach ($name in 'ctalpha','ctreader','ctother') { $payload[$name]=Connect-I01Actor $ct.api $name "$trace/$($ct.project)/$name" }
    $payload.maker=Connect-I01Actor $ur.apiPort maker "$unit/maker.key"
    $hostProcess=Assert-A05Process api
    $bindingName="joint-$($hostProcess.Id)-$($hostProcess.StartTime.ToUniversalTime().Ticks).dpapi"
    $folder=Get-Item -LiteralPath "$lab/config"
    if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Invalid private directory'}
    $bindingPath=Join-Path $folder.FullName $bindingName
    # Only a scoped, short-lived pair of lab identities goes to the host. Never pass upstream data or results.
    function Set-JointActors([string]$role,[int]$seconds) {
        $session=@{
            until=[DateTimeOffset]::UtcNow.AddSeconds($seconds).ToUnixTimeSeconds()
            trace=@{port=[int]$ct.api;pid=[int]$ctProcess.pid;start=[long]$ctProcess.start;authorization=$payload[$role]}
            units=@{port=[int]$ur.apiPort;pid=[int]$urProcess.pid;start=[long]$urProcess.start;authorization=$payload.maker}
        }
        $bytes=[Text.Encoding]::UTF8.GetBytes(($session | ConvertTo-Json -Depth 5 -Compress))
        try {
            $cipher=[Security.Cryptography.ProtectedData]::Protect($bytes,[Text.Encoding]::UTF8.GetBytes("$($a05.uuid)/$bindingName"),'CurrentUser')
            $temp=Join-Path $folder.FullName ([Guid]::NewGuid().ToString('N')+'.tmp')
            $stream=[IO.File]::Open($temp,'CreateNew','Write','None')
            try {$stream.Write($cipher)} finally {$stream.Dispose()}
            [IO.File]::Move($temp,$bindingPath,$true)
        } finally {[Array]::Clear($bytes)}
    }
    if ($Phase -eq 'Read') {
        Set-JointActors ctalpha 900
        return
    }
    $headers=@{Authorization=Connect-A05 region}
    $org='850802000000000001'
    $query=@{expectedOrgId=$org;keyword='2026-10';page=1;size=100} | ConvertTo-Json
    $page=Invoke-RestMethod "$api/api/admin/stocktake/page" -Headers $headers -Method Post -Body $query -ContentType application/json -NoProxy -MaximumRedirection 0 -TimeoutSec 15
    $task=@($page.data.items | Where-Object {$_.plan.category -eq 'channel1' -and $_.plan.warehouse -eq 'W01' -and $_.plan.cycle -eq 'first' -and $_.plan.batchId -eq 'OLD-01'})
    if ($task.Count -ne 1 -or $task[0].version -ne 5 -or $task[0].status -ne 'approved') {throw 'Approved lab row required'}
    $body=@{expectedOrgId=$org;id=$task[0].id;version=5} | ConvertTo-Json
    function Test-JointRefusal([string]$caseName,[string]$expected,[int]$status) {
        $headers['Idempotency-Key']=[Guid]::NewGuid().ToString()
        $reply=Invoke-RestMethod "$api/api/admin/stocktake/precheck" -Headers $headers -Method Post -Body $body -ContentType application/json -NoProxy -MaximumRedirection 0 -TimeoutSec 20 -SkipHttpErrorCheck -StatusCodeVariable observed
        if ($observed -ne $status -or $reply.success -or $reply.data -or $reply.code -ne $expected -or !$reply.traceId) {
            throw "Unexpected precheck: $caseName HTTP $observed $($reply.code)"
        }
        Write-A05Evidence "PASS A05 application precheck denied $caseName HTTP $observed $expected"
    }
    foreach ($case in @(@('ctreader',300,'ST.Scope',403),@('ctother',300,'ST.Scope',403),@('ctalpha',-1,'ST.Upstream',503))) {
        Set-JointActors $case[0] $case[1]
        Test-JointRefusal $case[0] $case[2] $case[3]
    }
    # Exercise live role withdrawal after login using only the sibling A03 lab's guarded operations.
    $traceSource=[IO.Path]::GetFullPath("$trace/../Source")
    if ($traceSource -notmatch '^D:\\Code\\HWJY\\Temp\\A01-INT-02\\[A-Za-z0-9]{1,8}\\Run[A-Za-z0-9_-]{1,12}\\T3j\\Source$' -or
        (Test-Path -LiteralPath "$traceSource/.git")) {throw 'Expected a private split rehearsal'}
    foreach ($entry in 'tools/CodeTrace/Lab.ps1','tools/CodeTrace/Verify.ps1','deploy/dev/common.ps1') {
        if ((Get-FileHash "$traceSource/$entry").Hash -ne (Get-FileHash "$source/$entry").Hash) {throw 'A03 profile differs'}
    }
    function Assert-JointScope {
        $scope=Invoke-RestMethod "$($payload.trace)/api/admin/code-trace/scope" -Method Post -Headers @{Authorization=$payload.ctalpha} -Body '{}' -ContentType application/json -NoProxy -MaximumRedirection 0 -TimeoutSec 10 -SkipHttpErrorCheck
        if (!$scope.success -or $scope.data.orgId -ne '73031001' -or 'M08' -notin $scope.data.actions) {throw 'Expected isolated M08 role'}
    }
    Set-JointActors ctalpha 300
    Assert-JointScope
    Push-Location $traceSource
    try {
        & pwsh -NoProfile -File tools/CodeTrace/Lab.ps1 Revoke
        if ($LASTEXITCODE) {throw 'A03 revocation failed'}
        try {Test-JointRefusal 'live-revocation' 'ST.Scope' 403}
        finally {
            & pwsh -NoProfile -File tools/CodeTrace/Lab.ps1 Restore
            if ($LASTEXITCODE) {throw 'A03 role restoration failed'}
        }
        Assert-JointScope
    } finally {Pop-Location}
    Set-JointActors ctalpha -1
}
Initialize-JointActors
$log="$evidence/joint-$Phase.log"
$payload | ConvertTo-Json -Compress | node tools/a05verify/joint.mjs *> $log
if ($LASTEXITCODE) { Get-Content $log -Tail 5; throw 'Split verification failed' }
Get-Content $log -Tail 12
if ($Phase -eq 'Confirm') {
    $rows=Invoke-A05Sql @"
SELECT t.BatchId,t.Revision,t.Payload->>'$.Count.Total',t.Payload->>'$.Count.Coded',t.Payload->>'$.Approved',
 t.Payload->>'$.Snapshot.EtsCodes',t.Payload->>'$.Snapshot.EtsComparable',h.Detail->>'$.Check.AfterCutoff',
 (SELECT COUNT(*) FROM mkt_st_history i WHERE i.TaskId=t.Id),
 (SELECT COUNT(*) FROM mkt_st_item i WHERE i.TaskId=t.Id),
 (SELECT COUNT(*) FROM mkt_st_receipt i WHERE i.TaskId=t.Id)
 FROM mkt_st_task t JOIN mkt_st_history h ON t.Id=h.TaskId AND t.Revision=h.Revision
 WHERE t.Category='channel1' AND t.Period='2026-10' AND t.Warehouse='W01' AND t.Cycle='first' AND t.State='approved' AND h.Action='precheck'
 ORDER BY t.BatchId;
"@
    $rows | Set-Content "$evidence/joint-db.tsv"
    if ($rows.Count -ne 2 -or ($rows[0] -split '\s+' -join '/') -ne 'NEW-01/5/100/24/100/108/100/99/5/24/6' -or
        ($rows[1] -split '\s+' -join '/') -ne 'OLD-01/5/100/12/100/108/100/99/5/12/6') {throw 'Browser database reconciliation failed'}
}
