#Requires -Version 7.4
param([ValidateSet('channel2','channel3')][string]$Category='channel2',[ValidateSet('00017','00018')][string]$Product='00017',[ValidatePattern('^(0[1-9]|1[0-2])$')][string]$Month='06')
. "$PSScriptRoot/../a05lab/Client.ps1"
. "$PSScriptRoot/../a05lab/Database.ps1"
Assert-A05Db
$tokens=@{}
foreach ($role in 'owner','delegate','expired','finance','region','other','warehouse','sales') {
    $tokens[$role]=Connect-A05 $role
}
$package=@{tokens=$tokens;api=$api;category=$Category;month=$Month;product=$Product}
$file="$evidence/api-$Category-$Product-$Month.log"
$package | ConvertTo-Json -Depth 4 -Compress | node tools/a05verify/spec.mjs *> $file
if ($LASTEXITCODE) {Get-Content $file -Tail 16; throw 'A05 acceptance failed'}
Get-Content $file -Tail 6

