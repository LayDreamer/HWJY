#requires -Version 7.5
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$dest=[IO.Path]::GetFullPath($Destination)
if ((Test-Path $dest) -or (Test-Path "$dest.zip")) {throw 'Use a new empty package location.'}
function Copy-PubFiles($src,$target,$exclude=@()) {
    $base=(Resolve-Path $src).Path
    Get-ChildItem -LiteralPath $base -Recurse -File | ForEach-Object {
        $path=[IO.Path]::GetRelativePath($base,$_.FullName)
        if ($path.Split([IO.Path]::DirectorySeparatorChar)[0] -notin $exclude -and $_.Extension -notin '.map','.pdb','.exe','.sqlite','.db','.gz') {
            $file=[IO.Path]::Combine($dest,$target,$path)
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))|Out-Null
            Copy-Item -LiteralPath $_.FullName -Destination $file
        }
    }
}
Copy-PubFiles artifacts/dev/api api @('ConfigCenter','InitData')
New-Item -ItemType Directory "$dest/api/database/mysql" | Out-Null
Copy-PubFiles artifacts/dev/init tools/Hwjy.Init/bin/Release/net10.0
Copy-PubFiles ui/zhontai.ui.admin.vue3/dist web
Copy-PubFiles artifacts/dev/api/InitData/Admin src/modules/admin/ZhonTai.Admin.Host/InitData/Admin
'window.__ENV_CONFIG__ = {VITE_API_URL: window.location.origin}'|Set-Content "$dest/web/env.config.js"
New-Item -ItemType Directory "$dest/deploy/dev","$dest/config","$dest/database/mysql/bootstrap","$dest/database/mysql/dev" |Out-Null
foreach ($name in 'common.ps1','pub01.ps1','isolated.yaml','pub01.yaml','start.sh','nginx.conf','mysql-local.sh','PUB01.md') {
    Copy-Item "deploy/dev/$name" "$dest/deploy/dev/"
}
Copy-Item deploy/dev/PUB01.md "$dest/README.md"
foreach ($name in 'dev-main.json','pub01-main.json','dev-log.json') {
    Copy-Item "database/mysql/$name" "$dest/database/mysql/"
    foreach ($entry in (Get-Content "database/mysql/$name" -Raw | ConvertFrom-Json).migrations) {
        foreach ($path in $entry.path,$entry.rollbackPath) {
            if ($path) { Copy-Item "database/mysql/$path" "$dest/database/mysql/$path" }
        }
    }
}
function Remove-EmbeddedValues($value) {
    if ($value -is [Collections.IDictionary]) {
        foreach ($k in @($value.psbase.Keys)) {
            if ($k -eq 'nickName') {
                $value[$k]='本地管理员'
            } elseif ($k -match 'password$|secretkey$|accesskey$|securitykey$|connectionstring$|^mobile$|^email$|^lastlogin|^workwechatcard$|^jobnumber$|^introduce$') {
                $value[$k]=$null
            } else { Remove-EmbeddedValues $value[$k] }
        }
    } elseif ($value -is [array]) {foreach ($item in $value) { Remove-EmbeddedValues $item }}
}
foreach ($file in (Get-ChildItem artifacts/dev/api/ConfigCenter/*.json,"$dest/api/appsettings*.json","$dest/src/modules/admin/ZhonTai.Admin.Host/InitData/Admin/*.json")) {
    $j=Get-Content $file.FullName -Raw|ConvertFrom-Json -Depth 100 -AsHashtable -NoEnumerate -DateKind String
    Remove-EmbeddedValues $j
    $to=if ($file.Directory.Name -eq 'ConfigCenter') {"$dest/config/$($file.Name)"} else {$file.FullName}
    if ($file.Name -eq 'appconfig.Development.json') {
        $j.AppConfig.assemblyNames+=@('Hwjy.Public')
        $j.AppConfig['varifyCode']=@{enable=$false}
    }
    ConvertTo-Json -InputObject $j -Depth 100 -Compress |Set-Content $to
}
[IO.Compression.ZipFile]::CreateFromDirectory($dest,"$dest.zip",[IO.Compression.CompressionLevel]::Fastest,$false)
Get-FileHash "$dest.zip"
