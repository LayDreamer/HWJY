if (!$env:HWJY_ND_TASK_ROOT -or !(Test-Path -LiteralPath $env:HWJY_ND_TASK_ROOT -PathType Container)) {throw 'Dedicated task root required'}
# Synthetic-only G1 + G2 fault test. Run in pwsh from this task's Source.
. ./deploy/dev/common.ps1
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if ($root -ne ([IO.Path]::GetFullPath((Join-Path $env:HWJY_ND_TASK_ROOT 'Source')))){throw 'Task root required'}
dotnet build tools/ndproduct/Faults -c Release --nologo -v:q
$project="hwjyndfault$([guid]::NewGuid().ToString('N'))"
$env:TEST_PORT='33347'
$state=(New-Item -ItemType Directory "../Runtime/Product/$project").FullName
$env:TEST_SECRETS="$state/ods"
New-Item -ItemType Directory $env:TEST_SECRETS|Out-Null
foreach($key in 'mysql_root','nd_runner','nd_project','nd_center','nd_fault'){New-LocalKey $env:TEST_SECRETS $key}
$pre=@(docker ps -aq --no-trunc)
$vols=@(docker volume ls -q)
$nets=@(docker network ls --no-trunc -q)
New-Item -ItemType Directory -Force "$root/artifacts" | Out-Null
$log="$root/artifacts/$project"
@{project=$project;type='disposable synthetic A07 C06';vols=$vols;nets=$nets;pre=$pre;volumes=Get-PSDrive C,D,E|Select-Object Name,Free;budgetGiB=1}|ConvertTo-Json -Depth 5|Set-Content "$log-plan.json"
if ((docker ps -aq --filter "label=com.docker.compose.project=$project") -or "${project}_data" -in $vols){throw 'Collision'}
$proof=$null
try {
 docker compose -p $project -f deploy/dev/isolated.yaml up -d --wait db
 $proof=Get-DbProof $project db 33347 "${project}_data"
 $proof|ConvertTo-Json|Set-Content "$env:TEST_SECRETS/trial.json" -Encoding utf8
 $proof|ConvertTo-Json|Set-Content "$log-proof.json"
 if ((Read-Db $proof.id 'show databases') -join ',' -ne 'information_schema,mysql,performance_schema,sys'){throw 'Not empty'}
 . ./tools/ndproduct/ods-schema.ps1
 $val=[IO.File]::ReadAllText("$env:TEST_SECRETS/nd_fault")
 try {Read-Db $proof.id "CREATE DATABASE nd_synthetic; CREATE USER 'nd_fault'@'%' IDENTIFIED BY '$val' REQUIRE SSL; GRANT SELECT,INSERT,UPDATE ON ``nd\_synthetic``.* TO 'nd_fault'@'%';" 2>$null} catch { throw 'Synthetic initialization failed' }
 foreach($file in 'dev/pub01.sql','experiments/product/adoption/20261231.951.up.sql','experiments/messaging/messages.sql'){
    $schema=(Get-Content "database/mysql/$file" -Raw -Encoding utf8).Split('START TRANSACTION;')[0]
    Read-Db $proof.id ("USE nd_synthetic;`n"+$schema)
 }
 python -I -B tools/ndproduct/Faults/half.py
 dotnet tools/ndproduct/Faults/bin/Release/net10.0/Faults.dll
 Read-Db $proof.id "SELECT state,count(*) FROM nd_product_ods.ods_batch GROUP BY state"
}finally{
 if(!$proof){$proof=Get-DbProof $project db 33347 "${project}_data"}
 $g=Get-DbProof $project db 33347 "${project}_data"
 if($proof.id -ne $g.id -or $proof.serverUuid -ne $g.serverUuid){throw 'Trial changed'}
 Assert-TrialDrained $g.id
 Stop-VerifiedTrialDatabase $g.id $project
 $ct=(docker inspect $g.id |ConvertFrom-Json)[0]
 $net=(docker network inspect $g.network|ConvertFrom-Json)[0]
 $v=(docker volume inspect $g.volume|ConvertFrom-Json)[0]
 $g|ConvertTo-Json|Set-Content "$log-proof.json"
 if($g.id -in $pre -or $ct.Id -ne $g.id -or $ct.State.Status -ne 'exited' -or $ct.State.ExitCode -ne 0 -or $ct.State.OOMKilled -or
 $ct.Config.Labels.'com.docker.compose.project.working_dir' -ne (Resolve-Path deploy/dev).Path -or $ct.Config.Labels.'com.docker.compose.project' -ne $g.project -or
 $g.project -ne $project -or $g.volume -in $vols -or $g.volume -ne "$($g.project)_data" -or $v.Labels.'com.docker.compose.project' -ne $g.project -or
 $g.network -ne "$($g.project)_default" -or $net.Id -in $nets -or $net.Labels.'com.docker.compose.project' -ne $g.project -or
 ($ct.Mounts|Where-Object Destination -eq '/var/lib/mysql').Name -ne $g.volume -or
 @(docker ps -aq --no-trunc --filter "volume=$($g.volume)") -join ',' -ne $g.id){throw 'Ownership mismatch'}
 docker diff $g.id > "$log-diff.txt"
 $ct.Mounts|Select-Object Type,Name,Destination,RW|ConvertTo-Json|Set-Content "$log-mounts.json"
 if((Get-Content "$log-diff.txt"|Where-Object {$_ -notmatch ' /(var/(run|log|lib/mysql)|run|tmp|etc/mysql|opt$|opt/hwjy$|opt/hwjy/mysql-local.sh$|var$|etc$|root)' })){throw 'Inspect layer'}
 docker rm $g.id
 if($LASTEXITCODE -ne 0 -or (docker ps -aq --filter "volume=$($g.volume)") -or (docker ps -aq --filter "network=$($g.network)")){throw 'Referenced'}
 docker network rm $net.Id
 docker volume rm $g.volume
}
