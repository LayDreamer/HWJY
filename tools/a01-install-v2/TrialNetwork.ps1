# Local Docker only. Never reuse or change a network. Docker still rejects a racing allocation.
function Select-TrialSubnet {
    param([Parameter(Mandatory)][ValidateSet(226,227,228)][int]$Pool,
          [Parameter(Mandatory)][AllowEmptyCollection()][string[]]$Occupied)
    $available=[Collections.Generic.List[int]]::new()
    $available.AddRange([int[]](1..253))
    foreach($cidr in $Occupied){
        if([string]::IsNullOrWhiteSpace($cidr)){continue}
        if($cidr -notmatch '^([^/]+)/([0-9]{1,3})$'){throw 'Invalid Docker CIDR'}
        $prefix=[int]$Matches[2]
        $ip=[Net.IPAddress]::Parse($Matches[1])
        if($ip.AddressFamily -eq [Net.Sockets.AddressFamily]::InterNetworkV6){
            if($prefix -gt 128 -or $ip.IsIPv4MappedToIPv6){throw 'Unexpected IPv6 subnet'}
            continue
        }
        if($prefix -gt 32){throw 'Invalid IPv4 prefix'}
        $bytes=$ip.GetAddressBytes()
        $net=[long]$bytes[0]*16777216+[long]$bytes[1]*65536+[long]$bytes[2]*256+[long]$bytes[3]
        $size=[long]1 -shl (32-$prefix)
        $low=$net-($net%$size)
        foreach($seq in $available.ToArray()){
            $start=[long]10*16777216+$Pool*65536+$seq*256
            if($start -lt ($low+$size) -and ($start+16) -gt $low){$null=$available.Remove($seq)}
        }
    }
    if(!$available.Count){throw 'No non-overlapping trial subnet available'}
    "10.$Pool.$($available[0]).0/28"
}
function Get-TrialSubnet([ValidateSet(226,227,228)][int]$Pool) {
    $ids=@(docker --context desktop-linux network ls --no-trunc --quiet)
    if($LASTEXITCODE -or !$ids.Count -or ($ids | Where-Object {$_ -cnotmatch '^[0-9a-f]{64}$'})){throw 'Cannot inventory local networks'}
    $occupied=foreach($group in 0..[math]::Floor(($ids.Count-1)/60)){
        $batch=$ids[($group*60)..[math]::Min($group*60+59,$ids.Count-1)]
        $data=@(docker --context desktop-linux network inspect --format '{{json .IPAM.Config}}' @batch)
        if($LASTEXITCODE -or $data.Count -ne $batch.Count){throw 'Incomplete local Docker subnet inventory'}
        foreach($row in $data){foreach($config in ($row | ConvertFrom-Json)){if($config.Subnet){$config.Subnet}}}
    }
    Select-TrialSubnet -Pool $Pool -Occupied @($occupied)
}

# Keep Windows TCP client ports out of new labs. The final bind and ownership
# checks remain mandatory: a probe cannot reserve an address after it returns.
function Get-TrialPort {
    [CmdletBinding()]
    param([ValidateRange(36000,48999)][int]$Low,[ValidateRange(36001,49000)][int]$High,
          [int[]]$Exclude=@(),[switch]$Pair)
    if(!$IsWindows -or $Low -lt 36000 -or $High -le $Low){throw 'Invalid Windows trial range'}
    $occupied=[Collections.Generic.HashSet[int]]::new()
    foreach($p in $Exclude){$null=$occupied.Add($p)}
    $transport=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties()
    foreach($ep in $transport.GetActiveTcpListeners()){$null=$occupied.Add($ep.Port)}
    foreach($tcp in $transport.GetActiveTcpConnections()){$null=$occupied.Add($tcp.LocalEndPoint.Port)}
    $ranges=& "$env:SystemRoot\System32\netsh.exe" interface ipv4 show excludedportrange protocol=tcp
    if($LASTEXITCODE){throw 'Windows excluded port query failed'}
    foreach($line in $ranges){
        if($line -match '^\s*(\d+)\s+(\d+)\s*\*?\s*$'){
            $begin=[Math]::Max([int]$Matches[1],$Low)
            $end=[Math]::Min([int]$Matches[2],$High-1)
            for($p=$begin;$p -le $end;$p++){$null=$occupied.Add($p)}
        }
    }
    $width=if($Pair){2}else{1}
    $length=$High-$Low-$width+1
    if($length -lt 1){throw 'Trial interval too short'}
    $offset=Get-Random -Minimum 0 -Maximum $length
    for($i=0;$i -lt $length;$i++){
        $candidate=$Low+(($i+$offset)%$length)
        if($occupied.Contains($candidate) -or ($Pair -and $occupied.Contains($candidate+1))){continue}
        $probes=@()
        try{
            for($n=0;$n -lt $width;$n++){
                $probe=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,($candidate+$n))
                $probes+=$probe
                $probe.ExclusiveAddressUse=$true
                $probe.Start()
            }
            return $candidate
        }catch [Net.Sockets.SocketException]{
            if($_.Exception.ErrorCode -notin 10013,10048){throw}
        }finally{
            foreach($probe in $probes){$probe.Stop()}
        }
    }
    throw 'No idle loopback ports available in the trial interval'
}
