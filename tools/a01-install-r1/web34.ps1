param([ValidateSet('T3','T4')][string]$Run,[string]$Actions)
$ErrorActionPreference='Stop'
$env:DOTNET_PROCESSOR_COUNT=3
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:MSBUILDDISABLENODEREUSE='1'
$base="$PSScriptRoot/$Run"
Set-Location "$base/Source"
if(Test-Path .git){throw 'Requires isolated Source'}
$tool=if($Run[1] -eq '3'){'tools/CodeTrace'}else{'tools/a04-lab'}
$module='A0'+$Run[1]
function Step([string]$tag, [string[]]$commands){
 $file="$base/$tag-$(Get-Date -Format HHmmssff).log"
 $start=Get-Date
 $program=$commands[0]; $params=$commands[1..($commands.Count-1)]
 if($program -eq 'pwsh'){
   $process=Start-Process -FilePath pwsh -ArgumentList $params -PassThru -WindowStyle Hidden -RedirectStandardOutput $file -RedirectStandardError "$file.err"
   $process.WaitForExit()
   $r=$process.ExitCode
 }else{
   & $program @params *> $file
   $r=$LASTEXITCODE
 }
 [pscustomobject]@{trial=$Run;tag=$tag;start=$start;end=(Get-Date);cmd=($commands -join ' ');exit=$r;log=(Split-Path $file -Leaf)}|ConvertTo-Json -Compress|Add-Content "$base/steps.jsonl"
 Write-Host "$Run $tag $r"
 if($r){exit $r}
}
function Get-LocalHash {
 $filter=if($Run -eq 'T3'){'codeTrace'}else{'unit-review'}
 $files=Get-ChildItem "ui/zhontai.ui.admin.vue3/src/api/$filter" -Recurse -File|Sort-Object FullName
 if ($files.Count -lt 2) {throw 'Missing API files'}
 $files|ForEach-Object{[pscustomobject]@{file=$_.Name;sha256=(Get-FileHash $_ -Algorithm SHA256).Hash.ToLowerInvariant()}}
}
$null=New-Item -ItemType Directory -Force "$PSScriptRoot/kit/Web"
foreach($a in $Actions.Split(',')){
 switch($a){
 'Generate' {
   $before=Get-LocalHash
   if($Run -eq 'T3'){Step generate @('pwsh','-NoProfile','-File',"$tool/Lab.ps1",'-Action','Generate')}
   else{
     $port=(Get-Content ../private/state.json -Raw | ConvertFrom-Json).apiPort
     Push-Location ui/zhontai.ui.admin.vue3
     try{Step generate @('node','gen/gen-api.js','--unit-review',"$port")}finally{Pop-Location}
   }
   $after=Get-LocalHash
   $same=($before|ConvertTo-Json -Compress) -ceq ($after|ConvertTo-Json -Compress)
   @{before=$before;after=$after;same=$same}|ConvertTo-Json -Depth 5|Set-Content "$PSScriptRoot/kit/Web/$Run-generate.json" -Encoding utf8NoBOM
   if(!$same){throw 'Generated files changed'}
 }
 'Web' {Step browser @('pwsh','-NoProfile','-File','tools/int/Web.ps1','-Module',$module)}
 'Sessions' {Step sessions @('pwsh','-NoProfile','-File','tools/int/Sessions.ps1','-Module',$module)}
 'Read' {Step read @('pwsh','-NoProfile','-File','tools/int/Web.ps1','-Module',$module,'-Stage','read')}
 'Browse' {Step browse @('pwsh','-NoProfile','-File','tools/int/Web.ps1','-Module',$module,'-Stage','Browse')}
 'WebOn' {Step webon @('pwsh','-NoProfile','-File',"$tool/Web.ps1",'Start')}
 'WebOff' {Step weboff @('pwsh','-NoProfile','-File',"$tool/Web.ps1",'Stop')}
 'LogCheck' {Step logcheck @('pwsh','-NoProfile','-File',"$tool/LogCheck.ps1")}
 'Before' {Step baseline @('node',"$tool/reconcile.cjs",'before')}
 'Recheck' {Step restarted @('node',"$tool/reconcile.cjs",'resume')}
 'Recovery' {Step restore @('python','-B','../../recover34.py',$Run)}
 default {Step $a @('pwsh','-NoProfile','-File',"$tool/Lab.ps1",'-Action',$a)}
 }
}