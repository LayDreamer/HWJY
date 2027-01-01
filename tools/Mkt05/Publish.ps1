$ErrorActionPreference='Stop'
$src=(Resolve-Path "$PSScriptRoot/../..").Path
Set-Location $src
$r=(Resolve-Path ../Runtime).Path
$env:HWJYSigningRoot="$r/DevSigning"
$hostDir='src/modules/admin/ZhonTai.Admin.Host'
dotnet publish $hostDir -c Release -o "$r/api"
exit $LASTEXITCODE
