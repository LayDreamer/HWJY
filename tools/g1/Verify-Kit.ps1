#requires -Version 7.2
param([string]$Kit = $env:HWJY_G1_KIT)
$ErrorActionPreference = 'Stop'
$root = if ($env:HWJY_G1_R2_CLONE -ceq 'isolated') {[IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime/G103-R2-restore/kit")} elseif ($env:HWJY_G1_LAB_SLOT -ceq 'r1') {[IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime/G103-R1/kit")} else {[IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime/G1-02/kit")}
if(!$Kit){
    $parent=Get-Item -LiteralPath $PSScriptRoot
    while($parent -and !$Kit){
        $file=Join-Path $parent.FullName 'G1-02_Mock_Kit_V1.0.zip'
        if(Test-Path -LiteralPath $file -PathType Leaf){$Kit=$file}
        $parent=$parent.Parent
    }
    if(!$Kit){throw 'Set HWJY_G1_KIT or supply -Kit with the approved external sample archive'}
}
$expected = 'a931d1a9f65f3d119bfc496107d6f71fb359d730ee93f56d11f85d9b4206624a'
if ((Get-FileHash -LiteralPath $Kit -Algorithm SHA256).Hash -ne $expected) { throw 'Invalid G1-02 package' }
"Kit SHA256 $expected"
function Test-KitArchive([IO.Stream]$Stream, [int]$Count, [string]$Folder) {
    $archive = [IO.Compression.ZipArchive]::new($Stream)
    try {
        $hashes = @{}
        foreach ($entry in $archive.Entries) {
            if (!$entry.Name -or $entry.Name -ne $entry.FullName -or $entry.Name -match '[:/\\]' -or $hashes.ContainsKey($entry.Name)) { throw 'Invalid archive path' }
            $s = $entry.Open()
            try { $hashes[$entry.Name] = (Get-FileHash -InputStream $s -Algorithm SHA256).Hash } finally { $s.Dispose() }
        }
        if ($hashes.Count -ne $Count) { throw 'Invalid file count' }
        if ($Count -ne 4) {
            $reader = [IO.StreamReader]::new($archive.GetEntry('SHA256SUMS.txt').Open())
            $checked = @{}
            try {
                while ($null -ne ($line = $reader.ReadLine())) {
                    if (!$line.Trim()) { continue }
                    if ($line -notmatch '^([a-f0-9]{64})\s+\*?(.+)$' -or $hashes[$Matches[2]] -ne $Matches[1]) { throw 'Checksum mismatch' }
                    $checked[$Matches[2]] = $true
                }
            } finally { $reader.Dispose() }
            if ($checked.Count -ne $Count - 1) { throw 'Incomplete checksum coverage' }
        }
        if ($Count -eq 5) {
            foreach ($name in 'Product','Activity15') {
                $s = $archive.GetEntry("ndb_" + $name + "_Mock_V1.0.zip").Open()
                Test-KitArchive $s $(if ($name -eq 'Product') { 4 } else { 9 }) $name
            }
        }
        $dir = [IO.Directory]::CreateDirectory("$root/$Folder")
        foreach ($entry in $archive.Entries) {
            $file = Join-Path $dir.FullName $entry.Name
            if (!(Test-Path -LiteralPath $file)) { [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$file,$false) }
            if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hashes[$entry.Name]) { throw 'Existing file differs. Refusing overwrite.' }
            "$Folder/$($entry.Name) $($hashes[$entry.Name]) OK"
        }
    } finally { $archive.Dispose() }
}
Test-KitArchive ([IO.File]::OpenRead((Resolve-Path -LiteralPath $Kit))) 5 'Outer'
