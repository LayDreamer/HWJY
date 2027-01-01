if (!$env:HWJY_ND_TASK_ROOT -or !(Test-Path -LiteralPath $env:HWJY_ND_TASK_ROOT -PathType Container)) {throw 'Dedicated task root required'}
# Dedicated local PUB package only. Stop this instance before refreshing artifacts.
$ErrorActionPreference='Stop'
$dest=(Resolve-Path ../Runtime/Product/Stack).Path
if ($dest -ne ([IO.Path]::GetFullPath((Join-Path $env:HWJY_ND_TASK_ROOT 'Runtime\Product\Stack')))) {throw 'Target'}
$trial=Get-Content "$dest/.pub01/identity.json"|ConvertFrom-Json
if ((docker inspect $trial.id --format '{{.Id}}') -ne $trial.id -or (docker ps --filter "label=com.docker.compose.project=$($trial.project)" --format '{{.Names}}'|Where-Object {$_ -match '-(web|api)-1$'})){throw 'Check local service identity and stop before refresh'}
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
New-Item -Force -ItemType Directory "$dest/api/database/mysql" | Out-Null
Copy-PubFiles ui/zhontai.ui.admin.vue3/dist web
Copy-PubFiles artifacts/dev/api/InitData/Admin src/modules/admin/ZhonTai.Admin.Host/InitData/Admin
'window.__ENV_CONFIG__ = {VITE_API_URL: window.location.origin}'|Set-Content "$dest/web/env.config.js"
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

$yaml="$dest/deploy/dev/pub01.yaml"
if (!(Select-String -Path $yaml -Pattern HWJY_PRODUCT_LOCAL)){
 (Get-Content $yaml -Raw).Replace('      TZ: UTC',"      TZ: UTC`n      HWJY_PRODUCT_LOCAL: v1") | Set-Content $yaml
}
# Avoid logging search terms, including restricted codes.
(Get-Content deploy/dev/nginx.conf -Raw).Replace('    listen 80;', "    listen 80;`n    access_log off;") | Set-Content "$dest/deploy/dev/nginx.conf"
Set-Location $dest
pwsh -NoProfile -File deploy/dev/pub01.ps1 Start
