param([ValidateSet('smoke','flow','controls','loss','read','screens')][string]$Mode='smoke')
$ErrorActionPreference='Stop'
& pwsh -NoProfile -File tools/a04-lab/Lab.ps1 -Action Check
if ($LASTEXITCODE){exit $LASTEXITCODE}
$base=(Resolve-Path ../private).Path
$state=Get-Content "$base/state.json" -Raw | ConvertFrom-Json
foreach($file in 'web','api'){
    $record=Get-Content "$base/$file.json" -Raw | ConvertFrom-Json
    $p=Get-Process -Id $record.pid
    if ($p.StartTime.ToUniversalTime().Ticks.ToString() -ne $record.start -or $record.name -ne $state.name){throw 'Wrong process'}
    $port=if($file -eq 'web'){$state.webPort}else{$state.apiPort}
    if (!(Get-NetTCPConnection -OwningProcess $p.Id -LocalAddress '127.0.0.1' -LocalPort $port -State Listen)){throw 'Loopback only'}
}
if(!$env:NODE_PATH){
    $pkg=Get-ChildItem "$env:LOCALAPPDATA/npm-cache/_npx" -Directory | Where-Object {Test-Path "$($_.FullName)/node_modules/playwright-core/package.json"} | Select-Object -First 1
    if (!$pkg) {throw 'Set NODE_PATH to the offline playwright-core parent'}
    $env:NODE_PATH="$($pkg.FullName)/node_modules"
}
node tools/a04-lab/accept.cjs $Mode
exit $LASTEXITCODE
