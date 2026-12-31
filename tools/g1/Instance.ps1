# The immutable LocalTarget accepts two R1 port triplets and a strict runtime suffix.
function Get-G1Instance([bool]$IsLab) {
    $slot=$env:HWJY_G1_LAB_SLOT
    $parallel=$env:HWJY_G1_ACCEPT_SLOT -ceq 'parallel'
    $replica=$env:HWJY_G1_R2_CLONE -ceq 'isolated'
    $name=$env:HWJY_G1_INSTANCE
    if (($env:HWJY_G1_ACCEPT_SLOT -and !$parallel) -or
        (($parallel -or $name) -and (!$IsLab -or $slot -cne 'r1' -or $env:HWJY_G1_R2_CLONE -or $env:HWJY_FORMAL_PROFILE))) {
        throw 'Instance selection requires R1 synthetic lab'
    }
    if(!$name -and $parallel){$name='parallel'}
    $base=[IO.Path]::GetFullPath("$PSScriptRoot/../../../Runtime")
    if($name){
        if($name -cnotmatch '\A[a-z][a-z0-9-]{0,23}\z' -or $name -match '^(con|prn|nul|aux|com[0-9]|lpt[0-9])$'){throw 'Invalid instance'}
        $base="$base/G1Instances/$name/Runtime"
    }
    $leaf=if($replica){'G103-R2-restore'}elseif($slot -ceq 'r1'){'G103-R1'}else{'G1-02'}
    $path=[IO.Path]::GetFullPath("$base/$leaf")
    if($name){
        for($part="$path/lab";$part;$part=[IO.Path]::GetDirectoryName($part)){
            if((Test-Path -LiteralPath $part) -and ((Get-Item -Force -LiteralPath $part).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Redirected instance'}
        }
        foreach($child in 'kit','lab/instances.json','lab/ConfigCenter'){
            if((Test-Path "$path/$child") -and (Get-Item -Force "$path/$child").LinkType){throw 'Redirected state'}
        }
    }
    $api=if($parallel){18522}elseif($replica){18512}elseif($slot -ceq 'r1'){18502}elseif($slot -ceq 'isolated'){18492}elseif($IsLab){18482}else{18472}
    $db=$api+16999
    [pscustomobject]@{Name=$name;Root=$path;Api=$api;Web=$api-1;Grpc=$api+1
        Ports=@{source=$db;ods=$db+1;main=$db+2}
        Artifact=$(if($name){"instance-$name"}elseif($replica){'lab-r2-restore'}elseif($slot -ceq 'r1'){'lab-r1'}elseif($IsLab){'lab'}else{'demo'})}
}
