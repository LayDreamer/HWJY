$ErrorActionPreference = 'Stop'
$dir = Join-Path (Split-Path $PSScriptRoot -Parent) '.secrets'
$file = Join-Path $dir 'mysql_root'
if (Test-Path -LiteralPath $file) { throw 'Secret already exists. Do not overwrite it.' }
if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
if ((Get-Item -Force -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected link.' }
$identity = [Security.Principal.WindowsIdentity]::GetCurrent().User
$acl = [Security.AccessControl.DirectorySecurity]::new()
$acl.SetAccessRuleProtection($true, $false)
foreach ($sid in @($identity, [Security.Principal.SecurityIdentifier]::new('S-1-5-18'))) {
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
        $sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
}
Set-Acl -LiteralPath $dir -AclObject $acl
if (!(Get-Acl -LiteralPath $dir).AreAccessRulesProtected) { throw 'ACL not protected.' }
$bytes = [byte[]]::new(32)
[Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
$stream = [IO.File]::Open($file, 'CreateNew', 'Write', 'None')
try {
    $data = [Text.Encoding]::ASCII.GetBytes([Convert]::ToHexString($bytes).ToLowerInvariant())
    $stream.Write($data, 0, $data.Length)
} finally {
    $stream.Dispose()
    [Array]::Clear($bytes, 0, $bytes.Length)
    if ($data) { [Array]::Clear($data, 0, $data.Length) }
}
