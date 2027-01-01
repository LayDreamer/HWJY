#requires -Version 7.2
# Run with dot sourcing to keep the setting in the current process.
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$path=[IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $path) { throw 'Choose a new private directory outside the checkout.' }
$top=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($path.StartsWith($top+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Do not store keys in this worktree.' }
$parent=Get-Item -LiteralPath (Split-Path -Parent $path)
while ($parent) {
    if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked parent' }
    $parent=$parent.Parent
}
New-Item -ItemType Directory -Path $path -ErrorAction Stop | Out-Null
icacls $path /inheritance:r /grant:r "$([Security.Principal.WindowsIdentity]::GetCurrent().Name):(OI)(CI)F" | Out-Null
if ($LASTEXITCODE) { throw 'Cannot protect local key folder' }
foreach ($project in 'ZhonTai.ApiUI','ZhonTai.Common','ZhonTai.DynamicApi','ZhonTai.Plugin.Lazy.SlideCaptcha.Core','ZhonTai.Admin','ZhonTai.Admin.Core','ZhonTai.Admin.Contracts') {
    $rsa=[Security.Cryptography.RSACryptoServiceProvider]::new(2048)
    try {
        $rsa.PersistKeyInCsp=$false
        $stream=[IO.File]::Open((Join-Path $path "$project.snk"),'CreateNew','Write','None')
        try { $bytes=$rsa.ExportCspBlob($true); $stream.Write($bytes,0,$bytes.Length) } finally { $stream.Dispose() }
    } finally { $rsa.Dispose() }
}
$env:HWJYSigningRoot=$path
