#requires -Version 7.5
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]{1,36}$')][string]$Run,
    [switch]$EnableLocal,
    [switch]$SkipBuild,
    [string]$Actions='All'
)
$ErrorActionPreference='Stop'
if (!$EnableLocal -or $Run -in 'Source','Pre6','Base','Common','A06','kit' -or $env:DOCKER_HOST -or
    $env:HWJY_FORMAL_PROFILE -or $env:HWJY_G1_LOCAL) {throw 'Explicit standalone I01 A06 only'}
$root=(Resolve-Path "$PSScriptRoot/$Run").Path
$source=(Resolve-Path "$root/Source").Path
if ($source -ne "$PSScriptRoot\$Run\Source" -or (Test-Path "$source/.git") -or
    !(Test-Path "$source/database/i01-a06.json") -or !(Test-Path "$source/tools/m02lab/Realtime.ps1")) {throw 'Expected isolated A06 candidate'}
foreach ($item in $root,$source) {
  if ((Get-Item $item -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected junction'}
}
Set-Location -LiteralPath $source
$env:DOTNET_PROCESSOR_COUNT='3'
$env:MSBUILDDISABLENODEREUSE='1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$logs="$root/Checks/accept-$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
New-Item -ItemType Directory -Path $logs | Out-Null
$web="$source/ui/zhontai.ui.admin.vue3"
$index=0
function Invoke-A06Step([string]$Name,[string[]]$Command,[string]$Folder=$source) {
    $script:index++
    $tag='{0:D2}-{1}' -f $script:index,$Name
    $file="$logs/$tag.log"
    $start=[datetime]::UtcNow
    $binary=$Command[0]
    $arguments=$Command[1..($Command.Count-1)]
    if($binary -eq 'pwsh'){
        $process=Start-Process -FilePath pwsh -ArgumentList $arguments -WorkingDirectory $Folder -WindowStyle Hidden -PassThru -RedirectStandardOutput $file -RedirectStandardError "$file.err"
        $process.WaitForExit()
        $code=$process.ExitCode
    }else{
        Push-Location $Folder
        try {& $binary @arguments *> $file; $code=$LASTEXITCODE}finally{Pop-Location}
    }
    [ordered]@{step=$tag;utc=$start;seconds=([datetime]::UtcNow-$start).TotalSeconds;cmd=(($Command -join ' ').Replace($env:USERPROFILE,'~'));exit=$code}|ConvertTo-Json -Compress|Add-Content "$logs/steps.jsonl"
    Write-Host "$Run $tag exit=$code"
    if ($code -ne 0) {throw "A06 failed $tag"}
}
function Invoke-A06Lab([string]$Op) {
    Invoke-A06Step $Op @('pwsh','-NoProfile','-File','tools/m02lab/Lab.ps1','-Action',$Op,'-EnableLocal')
}
$default=$Actions -eq 'All'
$sequence=if($default){'Build,Init,Api,TestLogin,Test,Matrix,Gen,Realtime,APIchecks,Probe,Guard,WebOn,Chrome,Sessions,WebOff,Reconcile,Before,StopApi,Repeat,Pause,Resume,Api,TestLogin,After,StopApi,Closed,Reconcile,Pause'}else{$Actions}
$db=$api=$ui=$false
try {
    foreach($action in $sequence.Split(',')){
        switch ($action){
            'Build' {
                if($SkipBuild) {continue}
                Invoke-A06Step restore @('dotnet','restore','src/ZhonTai.sln','-p:NuGetAudit=false','--source',"$env:USERPROFILE/.nuget/packages",'-m:1','--tl:off')
                Invoke-A06Step build @('dotnet','build','src/ZhonTai.sln','-c','Release','--no-restore','-m:1','-nodeReuse:false','--tl:off')
                Invoke-A06Step pnpm @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy') $web
            }
            'Test' {
                Invoke-A06Step campaign @('dotnet','test','src/modules/admin/ZhonTai.Admin.Tests','-c','Release','--no-build','--no-restore','--filter','FullyQualifiedName~CampaignDesign','--logger','trx;LogFileName=Campaign.trx','--results-directory',$logs)
                Invoke-A06Step client @('node','--test','tests/campaign-design.test.mjs') $web
            }
            'Matrix' {
                if($Run -match '^[A-Za-z]6' -and (Test-Path "$PSScriptRoot/matrix.py")){
                    Invoke-A06Step matrix @('python','matrix.py',$Run) $PSScriptRoot
                } else {throw 'Expected I01 matrix runner and A06 directory'}
            }
            'Gen' {
                $files="$web/src/api/marketing/CampaignDesign.ts","$web/src/api/marketing/data-contracts.ts"
                $before=Get-FileHash $files
                Invoke-A06Step generate @('npm.cmd','run','gen:api','--','--m02-local') $web
                if(Compare-Object $before (Get-FileHash $files) -Property Hash,Path){throw 'M02 generated files changed'}
                Write-Host 'M02 generated files byte-identical'
                Invoke-A06Step typecheck @('npm.cmd','run','typecheck') $web
            }
            'Init' {Invoke-A06Lab Init; $db=$true}
            'Repeat' {Invoke-A06Lab Init}
            'Api' {Invoke-A06Lab Api; $api=$true}
            'StopApi' {Invoke-A06Lab StopApi; $api=$false}
            'Pause' {Invoke-A06Lab Pause; $db=$false}
            'Resume' {Invoke-A06Lab Resume; $db=$true}
            'Realtime' {Invoke-A06Step Realtime @('pwsh','-NoProfile','-File','tools/m02lab/Realtime.ps1','-EnableLocal')}
            'APIchecks' {Invoke-A06Step APIchecks @('node','tools/m02lab/API.cjs','--local')}
            'WebOn' {Invoke-A06Step WebOn @('pwsh','-NoProfile','-File','tools/m02lab/Web.ps1','-EnableLocal'); $ui=$true}
            'Chrome' {Invoke-A06Step Chrome @('pwsh','-NoProfile','-File','tools/int/Web.ps1','-Module','A06')}
            'Sessions' {Invoke-A06Step Sessions @('pwsh','-NoProfile','-File','tools/int/Sessions.ps1','-Module','A06')}
            'WebOff' {Invoke-A06Step WebOff @('pwsh','-NoProfile','-File','tools/m02lab/Web.ps1','-Stop','-EnableLocal'); $ui=$false}
            'Before' {Invoke-A06Step Before @('node','tools/m02lab/continuity.cjs','--local','--before')}
            'After' {Invoke-A06Step After @('node','tools/m02lab/continuity.cjs','--local','--after')}
            'Closed' {Invoke-A06Step Closed @('pwsh','-NoProfile','-File','tools/m02lab/ClosedCheck.ps1','-EnableLocal')}
            default {
                if($action -notin 'TestLogin','Probe','Guard','Reconcile','Report','Check') {throw "Unknown A06 action $action"}
                Invoke-A06Lab $action
            }
        }
    }
}finally{
    if($default){
        if($ui){Invoke-A06Step WebOff @('pwsh','-NoProfile','-File','tools/m02lab/Web.ps1','-Stop','-EnableLocal')}
        if($api){Invoke-A06Lab StopApi}
        if($db){Invoke-A06Lab Pause}
    }
}
