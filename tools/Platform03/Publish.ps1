#requires -Version 7.5
param([Parameter(Mandatory)]$Template,[Parameter(Mandatory)]$Output,[Parameter(Mandatory)]$BuildDirectory)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if(!$env:HWJYSigningRoot -or (Test-Path $Output) -or (Test-Path $BuildDirectory)){throw 'Private signing, new build directory and output required'}
if((git rev-parse HEAD) -ne 'a3bd0f2c6e02e49209e1b7e6ff525b1dfbba60bb'){throw 'Requalify deployment template for changed baseline'}
New-Item -ItemType Directory $BuildDirectory|Out-Null
$projects=@{api='src/modules/admin/ZhonTai.Admin.Host';a05='tools/a05lab';worker='tools/I02.Worker';init='tools/Hwjy.Init'}
foreach($key in $projects.Keys){
    dotnet publish $projects[$key] -c Release -m:1 -nodeReuse:false --tl:off -o "$BuildDirectory/$key"
}
$inventory="$BuildDirectory/source.sha256"
git -c core.quotepath=false ls-files --cached --others --exclude-standard|Sort-Object -CaseSensitive|ForEach-Object {
    (Get-FileHash -LiteralPath $_).Hash.ToLowerInvariant()+'  '+$_
}|Set-Content -LiteralPath $inventory -Encoding utf8NoBOM
python -X utf8 "$PSScriptRoot/Build.py" $Template $BuildDirectory $Output $inventory
