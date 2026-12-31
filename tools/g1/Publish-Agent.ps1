#requires -Version 7.5
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$out=[IO.Path]::GetFullPath($OutputDirectory)
if((Test-Path -LiteralPath $out) -or $out.StartsWith("$root\",[StringComparison]::OrdinalIgnoreCase)){throw 'Use a fresh external directory'}
$project="$root/src/collectors/HWJY.Collector.Nanda.Agent"
dotnet publish $project -c Release --no-restore -o $out -p:CopyOutputSymbolsToPublishDirectory=false -p:AllowedReferenceRelatedFileExtensions=.xml
if($LASTEXITCODE){throw 'Publish failed'}
$stem='HWJY.Collector.Nanda.Agent'
$expected=@("$stem.exe","$stem.dll","$stem.deps.json","$stem.runtimeconfig.json",'HWJY.Collector.Core.dll',
 'Microsoft.Extensions.DependencyInjection.Abstractions.dll','Microsoft.Extensions.Logging.Abstractions.dll','MySqlConnector.dll')
$actual=Get-ChildItem -LiteralPath $out -Force
if((Compare-Object $expected $actual.Name -CaseSensitive) -or ($actual|Where-Object {$_.PSIsContainer -or $_.LinkType})){throw 'Unexpected publish content'}
if((Get-Content "$out/$stem.deps.json" -Raw) -match 'Collector.Local|Admin.Host|HWJY.Data'){throw 'Unexpected agent dependency'}
$actual | Sort-Object Name | ForEach-Object {"$((Get-FileHash $_.FullName).Hash.ToLowerInvariant())  $($_.Name)"}