function Invoke-Suites($Layout,$Mode){
    $quality=Join-Path $Layout.Artifacts 'quality'
    Assert-PlainPath $quality
    $batch=Join-Path $quality ([guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $batch
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $existing=@(Get-ChildItem -LiteralPath $quality -File -Filter '*.trx').Name
    $exitCode=1
    $rows=@()
    try{
        if($Mode -eq 'Special'){
            Invoke-Checked python @('-B','tools/quality/test_engineering.py')
            Invoke-Checked pwsh @('-NoProfile','-File','tools/testing/test-paths.ps1')
            Invoke-Checked pwsh @('-NoProfile','-File','tools/test-gate-report.ps1')
            $rows+=@{module='工程规则、路径、门禁解析';passed=3;unit='suite'}
        }elseif($Mode -eq 'Browser'){
            Invoke-Checked node @('tools/testing/browser.cjs')
            $rows+=@{module='离线浏览器';passed=1;unit='suite'}
        }else{
            $scope=switch($Mode){'Frontend'{'Frontend'};{$_ -in 'Backend','Database','Integration'}{'Backend'};default{'All'}}
            $level=if($Mode -in 'Full','Database','Integration'){'Full'}else{'Local'}
            $gate=@('-NoProfile','-File','tools/run-quality-gate.ps1','-Mode',$level,'-Scope',$scope)
            if($level -eq 'Full'){$gate+=@('-MySqlWorkingDirectory',(Join-Path $Layout.Temp ('gate-'+(Split-Path $batch -Leaf))))}
            & pwsh @gate 2>&1 | Tee-Object "$batch/console.log" | Out-Host
            if($LASTEXITCODE){throw "质量门禁退出 $LASTEXITCODE"}
            foreach($file in Get-ChildItem -LiteralPath $quality -File -Filter '*.trx'){
                if($file.Name -in $existing){continue}
                $trx=([xml](Get-Content $file.FullName -Raw)).TestRun
                $c=$trx.ResultSummary.Counters
                $rows+=@{module=$file.Name;report=$file.FullName;total=[int]$c.total;passed=[int]$c.passed;failed=[int]$c.failed
                    skipped=[int]$c.notExecuted;unexecuted=([int]$c.total-[int]$c.executed);duration=([datetime]$trx.Times.finish-[datetime]$trx.Times.start).TotalSeconds}
                if([int]$c.total -le 0 -or $c.passed -ne $c.total -or $c.executed -ne $c.total){throw '空测试或非全通过'}
            }
            if($scope -ne 'Frontend'){
                if($rows.Count -lt 3){throw '缺少本轮测试报告'}
                $console=Get-Content "$batch/console.log" -Raw
                if($console -notmatch '(?m)^TOTAL PASS ([1-9]\d*)\s*$'){throw '缺少离线采集非零统计'}
                $rows+=@{module='Collector.Offline';passed=[int]$Matches[1];failed=0;skipped=0;unexecuted=0;report="$batch/console.log"}
            }
            if($scope -ne 'Backend'){
                $log=Get-Content "$quality/frontend-test.log" -Raw
                $node=Get-NodeTotals $log
                $node.report="$batch/console.log"
                $rows+=$node
            }
        }
        $exitCode=0
    }finally{
        $why=if($exitCode){'执行中断，缺失模块未获通过证据，查看本批控制台'}else{''}
        @{mode=$Mode;seconds=$timer.Elapsed.TotalSeconds;exitCode=$exitCode;reason=$why;results=$rows} |
            ConvertTo-Json -Depth 5 | Set-Content "$batch/summary.json"
        Write-Host "结果 $batch/summary.json"
    }
}
function Get-NodeTotals([string]$Text){
    $row=@{module='Frontend'}
    foreach($key in 'tests','pass','fail','skipped','cancelled','todo'){
        if($Text -notmatch "(?m)^[^a-zA-Z]*$key\s+(\d+)\s*$"){throw "Node 测试统计缺少 $key"}
        $row[$key]=[int]$Matches[1]
    }
    if(!$row.tests -or $row.tests -ne $row.pass -or $row.fail -or $row.skipped -or $row.cancelled -or $row.todo){throw '前端测试必须非空且全部通过'}
    $row.passed=$row.pass
    $row.failed=$row.fail
    $row.unexecuted=$row.skipped+$row.cancelled+$row.todo
    if($Text -match '(?m)duration_ms\s+([\d.]+)'){$row.duration=[double]$Matches[1]/1000}
    $row
}
