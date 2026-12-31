#requires -Version 7.4
param([ValidateSet('Build','Start','Restore','Status')]$Action='Status')
. "$PSScriptRoot/../dev/common.ps1"
$env:HWJYSigningRoot="$root/../Runtime/DevSigning"
$proof=Get-DevProof
$env:KEYS="$runtime/.secrets"
$env:DB_HOST='mysql'
$env:DB_NETWORK='hwjy_db'
$env:DB_PORT='3306'
$env:DB_UUID=$proof.serverUuid
$main=@('compose','-p','hwjydev','-f',"$root/deploy/dev/apps.yaml")
$demo=$main+@('-f',"$root/deploy/demo/demo.yaml")
if($env:WEB_PORT -or $env:API_PORT){throw 'Expected standard local ports'}
switch($Action) {
    'Build' {
        if ((git -c safe.directory=D:/Code/HWJY/Source rev-parse HEAD) -ne 'a3bd0f2c6e02e49209e1b7e6ff525b1dfbba60bb'){ throw 'Check base' }
        dotnet publish src/modules/admin/ZhonTai.Admin.Host -c Release -o artifacts/dev/api -v:q
        docker @demo build api
        Push-Location ui/zhontai.ui.admin.vue3
        try {
            $env:VITE_G1_LOCAL_MOCK='true'
            $env:VITE_HWJY_DEMO='synthetic-v1'
            pnpm.cmd install --frozen-lockfile
            pnpm.cmd run build
        } finally { Pop-Location }
        docker @demo build web
    }
    'Start' { docker @demo up -d --no-build --wait --wait-timeout 110 api web }
    'Restore' { docker @main up -d --no-build --wait --wait-timeout 110 api web }
    'Status' { docker @demo ps }
}
