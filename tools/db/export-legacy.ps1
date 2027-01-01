#requires -Version 7.2
# Reconstruct immutable package inputs only. No connection and no database operations.
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$dest=[IO.Path]::GetFullPath($Destination)
$repo=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
if((Test-Path -LiteralPath $dest) -or $dest.StartsWith($repo+'\',[StringComparison]::OrdinalIgnoreCase) -or
   $dest.StartsWith($repo+'/',[StringComparison]::OrdinalIgnoreCase)){throw '需要仓库之外的新目录'}
$parent=Get-Item -LiteralPath (Split-Path $dest)
while($parent){
    if($parent.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '目录链接'}
    $parent=$parent.Parent
}
& pwsh -NoProfile -File "$PSScriptRoot/../database.ps1" validate
if($LASTEXITCODE){throw '登记校验失败'}
$items=Get-Content -LiteralPath "$repo/database/mysql/manifests/history.json" -Raw | ConvertFrom-Json -AsHashtable
New-Item -ItemType Directory -Path $dest | Out-Null
$count=0
foreach($entry in $items.GetEnumerator()){
    if(!$entry.Key.StartsWith('database/')){continue}
    $src=[IO.Path]::GetFullPath("$repo/$($entry.Value[0])")
    $out=[IO.Path]::GetFullPath("$dest/$($entry.Key)")
    if(![IO.Path]::GetRelativePath($repo,$src).Replace('\','/').StartsWith('database/') -or
       ![IO.Path]::GetRelativePath($dest,$out).Replace('\','/').StartsWith('database/')){throw '越界'}
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($out))|Out-Null
    [IO.File]::Copy($src,$out,$false)
    if((Get-FileHash -LiteralPath $out).Hash -ne $entry.Value[1]){throw '原包摘要不匹配'}
    $count++
}
Write-Output "历史安装输入已核对 $count 个文件，仅供旧版打包和恢复复核。"
