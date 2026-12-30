param([ValidatePattern('^T[34]j?$')][string]$Run,[string]$Actions)
$ErrorActionPreference='Stop'
$env:DOTNET_PROCESSOR_COUNT=3
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:MSBUILDDISABLENODEREUSE='1'
$base="$PSScriptRoot/$Run"
Set-Location "$base/Source"
if(Test-Path .git){throw 'Requires isolated Source'}
if($Run.EndsWith('j')){$env:HWJY_I01_SAMPLE='split-v1'}
$tool=if($Run[1] -eq '3'){'tools/CodeTrace'}else{'tools/a04-lab'}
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
foreach($a in $Actions.Split(',')){
 switch($a){
 'StopDb' {Step StopDb @('pwsh','-NoProfile','-File',"$PSScriptRoot/StopTrace.ps1")}
 'Build' {
   Step build @('dotnet','build','src/ZhonTai.sln','-c','Release','-m:2','-nr:false','--tl:off')
   if($Run[1] -eq '3'){Step buildtool @('dotnet','build',$tool,'-c','Release','-m:1','-nr:false','--tl:off')}
   Push-Location ui/zhontai.ui.admin.vue3
   try{Step pnpm @('pnpm.cmd','install','--offline','--frozen-lockfile','--package-import-method=copy')}finally{Pop-Location}
 }
 'WebOn' {Step webon @('pwsh','-NoProfile','-File',"$tool/Web.ps1",'Start')}
 'WebOff' {Step weboff @('pwsh','-NoProfile','-File',"$tool/Web.ps1",'Stop')}
 default {Step $a @('pwsh','-NoProfile','-File',"$tool/Lab.ps1",'-Action',$a)}
 }
}
