using HWJY.Collector.Core;
using System.Diagnostics;
using System.Text.Json;
using HWJY.Data.Contracts;
using HWJY.Collector.Nanda;
using HWJY.Data;
using MySqlConnector;

// A dedicated host owns the loop. SQL owns the durable queue.
internal sealed class SandboxWorker(ICollectionRuntime env)
{
    private (SourceProfile Profile,int Version,ApprovedKeys Roster) Load(string alias)
    {
        using var db=new Sql(env.Open(env.Settings.Main,"g1_query"));
        var source=env.Source(alias);
        var p=db.Read("""
            SELECT page_size,timeout_sec,retries,version_no FROM int_nd_setting
            WHERE alias_name=@p0 AND enabled=1
            """,r=>source with{Page=r.GetInt32(0),Timeout=r.GetInt32(1),Retries=r.GetInt32(2),ProfileVersion=r.GetInt32(3)},alias).Single();
        var rev=SourcePolicy.Revision(db,p,env.Settings.Org);
        if(!env.Local && p.ProfileVersion<source.ProfileVersion) throw new InvalidDataException("G1.Profile");
        var roster=SourcePolicy.Resolve(db,env,p,rev);
        return (roster.Bind(env,p,rev),rev,roster);
    }
    public void Health()
    {
        using var main=new Sql(env.Open(env.Settings.Main,"g1_query"));
        using var ods=new Sql(env.Open(env.Settings.Ods,"g1_ods_query"));
        if(main.Number("""
            SELECT COUNT(*) FROM pub_worker_lease WHERE resource_key='sandbox'
              AND holder_id=IS_USED_LOCK('hwjy-g103-worker') AND expires_at>UTC_TIMESTAMP(6)
            """)!=1 || ods.Number("SELECT 1")!=1) throw new InvalidOperationException("G1.Unhealthy");
        Console.WriteLine("Worker healthy");
    }
    public async Task Preflight()
    {
        using var main=new Sql(env.Open(env.Settings.Main,"g1_govern"));
        foreach(var source in env.Settings.Sources.Where(p=>p.Objects.All(o=>o.Columns!=null)))
        {
            var (p,revision,roster)=Load(source.Alias);
            try
            {
                var rows=await SourceCheck.Inspect(env,p,roster,revision,"preflight",default);
                if(Load(p.Alias).Profile.Fingerprint!=p.Fingerprint) throw new InvalidDataException("G1.StaleProof");
                SourceCheck.Record(main,env.Settings.Org,p,revision,rows);
                foreach(var (obj,row) in p.Objects.Zip(rows))
                    Console.WriteLine($"Plan {p.Alias}/{obj.Name} {row.Plan}");
            }
            catch(Exception e)
            {
                SourceCheck.Record(main,env.Settings.Org,p,revision,null,e is InvalidDataException && e.Message.StartsWith("G1.")?e.Message:"Unavailable");
                throw;
            }
        }
    }

    public void Run(bool once)
    {
        if (!env.Extended) throw new InvalidOperationException("G1.Disabled");
        using var data = new LocalData(env);
        using var control = new Sql(env.Open(env.Settings.Main,"g1_govern"));
        if (control.Number("SELECT GET_LOCK('hwjy-g103-worker',0)")!=1) throw new InvalidOperationException("G1.Busy");
        control.Write("""
            INSERT INTO pub_worker_lease(resource_key,holder_id,fencing_token,expires_at)
            VALUES('sandbox',CONNECTION_ID(),1,UTC_TIMESTAMP(6)+INTERVAL 90 SECOND)
            ON DUPLICATE KEY UPDATE holder_id=CONNECTION_ID(),fencing_token=fencing_token+1,expires_at=UTC_TIMESTAMP(6)+INTERVAL 90 SECOND
            """);
        using var stopping=new CancellationTokenSource();
        var epoch=control.Number("SELECT fencing_token FROM pub_worker_lease WHERE resource_key='sandbox'");
        void Ownership()
        {
            if (control.Write("""
                UPDATE pub_worker_lease SET expires_at=UTC_TIMESTAMP(6)+INTERVAL 90 SECOND
                 WHERE resource_key='sandbox' AND holder_id=CONNECTION_ID() AND fencing_token=@p0
                  AND expires_at>UTC_TIMESTAMP(6) AND IS_USED_LOCK('hwjy-g103-worker')=CONNECTION_ID()
                """,epoch)!=1) throw new InvalidOperationException("G1.Fenced");
        }
        void Tick()
        {
            if (control.Number("SELECT IS_USED_LOCK('hwjy-g103-worker')=CONNECTION_ID()")!=1) throw new InvalidOperationException("G1.Busy");
            Ownership();
            control.Write("UPDATE int_nd_task SET state='Cancelled' WHERE state='Cancelling' AND heartbeat<UTC_TIMESTAMP(6)-INTERVAL 90 SECOND");
            var job=data.Transact(db=>
            {
                var row=db.Read("""
                    SELECT t.id,t.alias_name,t.kind,t.actor,t.run_id,t.fence,t.cycle,t.selection,t.policy_revision
                    FROM int_nd_task t JOIN int_nd_setting s ON t.alias_name=s.alias_name AND s.enabled=1
                    WHERE t.org_id=@p0 AND ((t.state='Queued' AND t.due_at<=UTC_TIMESTAMP(6))
                       OR (t.state='Running' AND t.heartbeat<UTC_TIMESTAMP(6)-INTERVAL 90 SECOND))
                    ORDER BY t.due_at,t.id LIMIT 1 FOR UPDATE
                    """,r=>(Id:r.GetInt64(0),Alias:r.GetString(1),Kind:r.GetString(2),Actor:r.GetInt64(3),
                        Round:Sql.Optional(r,4),Fence:r.GetInt64(5)+1,Cycle:r.GetInt32(6),Range:Sql.Optional(r,7),Policy:r.GetInt32(8)),data.Settings.Org).SingleOrDefault();
                if(row.Id!=0) db.Write("UPDATE int_nd_task SET state='Running',fence=@p1,heartbeat=UTC_TIMESTAMP(6) WHERE id=@p0",row.Id,row.Fence);
                return row;
            });
            if(job.Id==0)
            {
                using var ods=data.Ods();
                if(ods.Number("SELECT EXISTS(SELECT 1 FROM int_projection_work WHERE state='Pending' OR state='Running' AND lease_until<UTC_TIMESTAMP(6))")==1)
                    new Projector(data,epoch).Drain();
                return;
            }
            long round=0;
            try
            {
                var actor=new Actor(job.Actor,0,data.Settings.Org);
                void Authorize()
                {
                    using var check=data.Main();
                    var scope=new Queries(data,actor).Scope(check,job.Kind switch {"replay"=>"replay","backfill"=>"backfill",_=>"dispatch"},job.Alias);
                    if(SourcePolicy.Revision(check,scope,actor.Org)!=job.Policy) throw new UnauthorizedAccessException();
                }
                Authorize();
                if(job.Kind=="replay")
                {
                    round=Guard.Id(job.Round);
                    ProjectionAudit.Verify(data,job.Alias,round,()=>{Ownership();Authorize();});
                }
                else
                {
                    var key=$"nd-{job.Id}-{job.Cycle}";
                    var selection=job.Range==null?null:JsonSerializer.Deserialize<Selection>(job.Range) ?? throw new InvalidDataException("G1.Range");
                    var proof=Digests.Hash(JsonSerializer.Serialize(new {job.Kind,job.Policy,job.Actor,selection}));
                    // Persist scope before the agent is started. A later fence can only resume the same command.
                    var bindings=control.Read("""
                        SELECT digest FROM int_nd_command WHERE org_id=@p0 AND alias_name=@p1
                          AND action_name='captureScope' AND result_id=@p2
                        """,r=>r.GetString(0),actor.Org,job.Alias,key);
                    if(bindings.Count==0)
                    {
                        using var ods=data.Ods();
                        if(ods.Number("""
                            SELECT COUNT(*) FROM int_run r JOIN int_source_object o ON r.source_object_id=o.id
                            WHERE o.source_instance_id=@p0 AND r.schedule_key=@p1 AND r.state='Published'
                            """,env.Source(job.Alias).Instance,key)!=0) throw new InvalidOperationException("G1.Unbound");
                        control.Write("""
                            INSERT INTO int_nd_command VALUES(@p0,@p1,@p2,@p3,'captureScope',@p4,@p5,UTC_TIMESTAMP(6))
                            """,job.Actor,Guid.NewGuid().ToString(),proof,actor.Org,job.Alias,key);
                    }
                    else if(bindings.Count!=1 || bindings[0]!=proof) throw new InvalidOperationException("G1.Stale");
                    round=Capture(job.Alias,key,()=>
                    {
                        Ownership();
                        Authorize();
                        return control.Write("UPDATE int_nd_task SET heartbeat=UTC_TIMESTAMP(6) WHERE id=@p0 AND fence=@p1 AND state='Running'",job.Id,job.Fence)==1;
                    },selection,stopping.Token,job.Fence,epoch,job.Policy).GetAwaiter().GetResult();
                }
                Ownership();
                Authorize();
                env.Probe("data02-published");
                new Projector(data,epoch).Drain();
                Ownership();
                Authorize();
                // A committed main row does not acknowledge a still-leased ODS work item.
                using (var queue=data.Ods())
                {
                    if(queue.Number("""
                        SELECT COUNT(*) FROM int_projection_work WHERE projector_id=@p0 AND scope_version_id=@p1
                        AND state IN ('Running','Pending') AND subject_key='FULL'
                        """,job.Alias,round)==1)
                    {
                        control.Write("""
                            UPDATE int_nd_task SET state='Queued',due_at=UTC_TIMESTAMP(6)+INTERVAL 5 SECOND,
                            run_id=@p2,last_error='G1.Pending' WHERE id=@p0 AND fence=@p1 AND state='Running'
                            """,job.Id,job.Fence,round);
                        return;
                    }
                    if (control.Number("SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0 AND scope_version_id=@p1 AND visible=1",job.Alias,round)!=1 ||
                        queue.Number("SELECT COUNT(*) FROM int_projection_work WHERE projector_id=@p0 AND scope_version_id=@p1 AND subject_key='FULL' AND state='Done'",job.Alias,round)!=1)
                        throw new InvalidDataException("G1.Superseded");
                }
                if(control.Write("""
                    UPDATE int_nd_task SET run_id=@p2,last_error=IF(state='Cancelling','PublishedBeforeCancel',NULL),state=IF(state='Cancelling','Cancelled',IF(period_sec>0,'Queued','Done')),heartbeat=UTC_TIMESTAMP(6),
                    due_at=UTC_TIMESTAMP(6)+INTERVAL period_sec SECOND,cycle=cycle+(period_sec>0 AND state='Queued')
                    WHERE id=@p0 AND fence=@p1 AND state IN ('Running','Cancelling')
                    """,job.Id,job.Fence,round)!=1) throw new InvalidOperationException("G1.Fenced");
                Console.WriteLine($"Task {job.Id} completed round={round}");
            }
            catch(Exception ex)
            {
                Ownership();
                var code=ex.GetBaseException() is System.Net.Sockets.SocketException ? "G1.AgentDisconnected" :
                    ex is OperationCanceledException ? "G1.Interrupted" :
                    ex is MySqlException sql ? $"MySql.{sql.Number}" : ex is UnauthorizedAccessException ? "G1.Scope" :
                    ex.Message.StartsWith("G1.") && ex.Message.Length<50 ? ex.Message : "G1.Worker";
                control.Write("""
                    UPDATE int_nd_task SET state=IF(state='Cancelling','Cancelled','Failed'),last_error=@p2,heartbeat=UTC_TIMESTAMP(6)
                    WHERE id=@p0 AND fence=@p1 AND state IN ('Running','Cancelling')
                    """,job.Id,job.Fence,code);
                Console.Error.WriteLine($"Task {job.Id} {code}");
                if(once) throw;
            }
        }
        try
        {
            if(once) { Tick(); return; }
            Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stopping.Cancel();};
            using var signal=OperatingSystem.IsWindows()?null:System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM,ctx=>{ctx.Cancel=true; stopping.Cancel();});
            var marker=env.Local?Path.Combine(Environment.GetEnvironmentVariable("HWJY_G1_ROOT")!,"lab","stop-"+Environment.ProcessId+"-"+System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks):null;
            using var watcher=new Timer(_=>{ if(File.Exists(marker)) stopping.Cancel(); },null,0,250);
            while(!stopping.IsCancellationRequested)
            {
                try { Tick(); }
                catch(Exception e) { Console.Error.WriteLine($"G1.Tick {e.GetType().Name}"); Ownership(); }
                stopping.Token.WaitHandle.WaitOne(2000);
            }
        }
        finally {control.Number("SELECT RELEASE_LOCK('hwjy-g103-worker')");}
    }

    public async Task<long> Capture(string alias,string key,Func<bool>? pulse=null,Selection? selection=null,CancellationToken stop=default,
        long taskFence=0,long epoch=0,int? expectedRevision=null)
    {
        if (!env.Extended) throw new InvalidOperationException("G1.Disabled");
        var (p,revision,roster)=Load(alias);
        using var center=new Sql(env.Open(env.Settings.Ods,"g1_center"));
        using var instanceLock=center.Lock("capture-"+p.Instance);
        if(expectedRevision!=null && expectedRevision!=revision) throw new UnauthorizedAccessException();
        SourcePolicy.Fence(center,p,env.Settings.Org,revision);
        if(center.Number("SELECT MIN(profile_ver) FROM int_source_object WHERE source_instance_id=@p0",p.Instance)<p.ProfileVersion)
        {
            var rows=await SourceCheck.Inspect(env,p,roster,revision,"upgrade/"+key,stop);
            if(Load(alias).Profile.Fingerprint!=p.Fingerprint) throw new InvalidDataException("G1.StaleProof");
            var configs=new Dictionary<long,string>();
            foreach(var obj in p.Objects)
            {
                var schema=rows.Single(r=>r.Id==obj.Id);
                if(center.Number("SELECT COUNT(*) FROM int_source_object WHERE id=@p0 AND schema_digest=@p1 AND source_instance_id=@p2",obj.Id,schema.Schema,p.Instance)!=1)
                    throw new InvalidDataException("G1.Schema");
                configs[obj.Id]=NandaSnapshot.Configuration(p,obj);
            }
            using var policy=new Sql(env.Open(env.Settings.Main,"g1_query"));
            var minimum=policy.Number("SELECT minimum_version FROM int_nd_policy WHERE alias_name=@p0 AND enabled=1 AND revision=@p1",alias,revision);
            center.Write("START TRANSACTION");
            try
            {
                foreach(var entry in configs)
                    if(center.Write("""
                        UPDATE int_source_object SET profile=@p1,profile_ref=@p2,profile_ver=@p3 WHERE id=@p0 AND profile_ver<@p3
                        AND NOT EXISTS(SELECT 1 FROM int_run r WHERE r.source_object_id=@p0 AND r.state IN ('Queued','Running')
                          AND r.profile_ver>=@p4)
                        """,entry.Key,entry.Value,p.Fingerprint,p.ProfileVersion,minimum)!=1) throw new InvalidOperationException("G1.Busy");
                center.Write("COMMIT");
            }
            catch {center.Write("ROLLBACK");throw;}
        }
        using var authorization=new Sql(env.Open(env.Settings.Main,"g1_query"));
        bool Authorized()=>SourcePolicy.Revision(authorization,p,env.Settings.Org)==revision &&
            authorization.Number("SELECT COUNT(*) FROM int_nd_setting WHERE alias_name=@p0 AND enabled=1 AND version_no=@p1",alias,p.ProfileVersion)==1;
        if(!Authorized()) throw new UnauthorizedAccessException();
        // An already committed range is its own checkpoint. Never reconstruct its
        // old window against the new head or schedule another round.
        if(taskFence>0)
        {
            stop.ThrowIfCancellationRequested();
            if(pulse?.Invoke()!=true || epoch<=0) throw new InvalidOperationException("G1.Fenced");
            var published=center.Number("""
                SELECT r.id FROM int_run r JOIN int_source_object o ON o.id=r.source_object_id
                 WHERE o.source_instance_id=@p0 AND r.schedule_key=@p1 AND r.id=r.round_id AND r.state='Published'
                """,p.Instance,key);
            if(published>0)
            {
                var ids=center.Read("""
                    SELECT r.source_object_id FROM int_run r JOIN int_source_object o ON o.id=r.source_object_id
                    JOIN int_run leader ON leader.id=r.round_id
                    JOIN int_nd_permit a ON a.round_id=leader.id AND a.attempt_no=leader.attempt_no
                    WHERE r.round_id=@p0 AND r.state='Published' AND r.schedule_key=@p1 AND r.scope_key=@p2
                      AND o.projector_id=@p3 AND o.enabled=1 AND o.source_instance_id=@p4
                      AND r.schema_digest=o.schema_digest AND r.profile_ver=@p5 AND o.profile_ver=@p5
                      AND r.profile->>'$.ref'=@p6 AND o.profile_ref=@p6 AND a.profile_ref=@p6
                      AND a.org_id=@p7 AND a.instance_name=@p4 AND a.company_id=@p8 AND a.revision=@p9
                      AND a.task_key=@p1 AND a.task_fence>0 AND a.task_fence<@p10
                      AND a.worker_epoch>0 AND a.worker_epoch<=@p11 AND a.claim_token=leader.fencing_token
                    ORDER BY r.source_object_id
                    """,r=>r.GetInt64(0),published,key,p.Company.ToString(),alias,p.Instance,p.ProfileVersion,
                    p.Fingerprint,env.Settings.Org,p.Company,revision,taskFence,epoch);
                if(!ids.SequenceEqual(p.Objects.Select(o=>o.Id).Order()) || !Authorized() || pulse?.Invoke()!=true)
                    throw new InvalidOperationException("G1.Stale");
                Console.WriteLine($"Resume published round={published} fence={taskFence}");
                return published;
            }
        }
        Window? range=null;
        if(selection!=null)
        {
            using var data=new LocalData(env);
            var prior=new PublishedReader(data).Current(alias) ?? throw new InvalidOperationException("G1.Missing");
            if(center.Number("SELECT COUNT(*) FROM int_run WHERE id=@p0 AND state='Published' AND id=(SELECT MAX(id) FROM int_run WHERE source_object_id=@p1 AND state='Published')",prior.Round,p.Objects[0].Id)!=1)
                throw new InvalidOperationException("G1.Stale");
            using var checkpoint=data.Ods();
            if(prior.Contract!=p.Fingerprint || p.Objects.Any(o=>o.Budget!=null) ||
                !p.Objects.Any(o=>o.Name==selection.Table) ||
                checkpoint.Number("""
                    SELECT COUNT(*) FROM int_run r JOIN int_source_object o ON r.source_object_id=o.id
                    JOIN int_checkpoint c ON c.source_object_id=o.id AND c.scope_key=r.scope_key
                    WHERE r.round_id=@p0 AND r.state='Published' AND o.source_instance_id=@p1 AND r.scope_key=@p2
                    AND c.scope_version_id=r.id AND o.schema_digest=r.schema_digest AND r.profile->>'$.ref'=@p3
                    AND o.profile_ref=@p3 AND o.profile_ver=@p4 AND o.enabled=1
                    """,prior.Round,p.Instance,p.Company.ToString(),p.Fingerprint,p.ProfileVersion)!=p.Objects.Length)
                throw new InvalidOperationException("G1.Stale");
            var first=Guard.Id(selection.First);
            var last=Guard.Id(selection.Last);
            var rows=prior.Rows(selection.Table);
            range=new(selection.Table,first,last,rows.Where(x=>long.Parse(x.SourceId)<first).Select(x=>x.Payload).ToArray(),
                rows.Where(x=>long.Parse(x.SourceId)>last).Select(x=>x.Payload).ToArray());
        }
        var round=center.Number("CALL sp_nd_schedule(@p0,@p1,0)",p.Instance,key);
        if (center.Number("SELECT COUNT(*) FROM int_run WHERE id=@p0 AND state='Published'",round)==1)
            return taskFence==0 ? round : throw new InvalidOperationException("G1.Stale");
        var start=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
        foreach (var arg in new[]{Path.Combine(AppContext.BaseDirectory,"HWJY.Collector.Nanda.dll"),alias,key,
            p.Page.ToString(),p.Timeout.ToString(),p.Retries.ToString(),p.ProfileVersion.ToString()}) start.ArgumentList.Add(arg);
        using var roundLock=center.Lock("r1-"+round);
        center.Write("INSERT INTO int_nd_guard VALUES(@p0,CONNECTION_ID()) ON DUPLICATE KEY UPDATE connection_id=CONNECTION_ID()",round);
        start.ArgumentList.Add("authorized");
        if(pulse!=null && !pulse()) throw new OperationCanceledException();
        var socketPath=env.Local?null:SourceCheck.PathFor(env);
        var channel=env.Local?null:ProbeContract.Channel();
        var request=ProbeContract.Issue(p,key,revision,roster,Digests.Hash(JsonSerializer.Serialize(range)));
        // Independent, local-only rehearsal. Never fall back to spawning a collector on connection loss.
        using var socket=socketPath==null?null:new System.Net.Sockets.Socket(
            System.Net.Sockets.AddressFamily.Unix,System.Net.Sockets.SocketType.Stream,System.Net.Sockets.ProtocolType.Unspecified);
        if(socket!=null)
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(socketPath!),deadline.Token);
        }
        using var child=socket==null?Process.Start(start)!:null;
        using var stream=socket==null?null:new System.Net.Sockets.NetworkStream(socket);
        using var input=child?.StandardInput??new StreamWriter(stream!){AutoFlush=true};
        using var output=child?.StandardOutput??new StreamReader(stream!);
        var exit=child?.WaitForExitAsync()??Task.CompletedTask;
        try
        {
            if(socket!=null) await input.WriteLineAsync(JsonSerializer.Serialize(start.ArgumentList.Skip(1)));
            await input.WriteLineAsync(JsonSerializer.Serialize(new CaptureInput(roster,range,revision,channel?.Request(request))));
            var line=output.ReadLineAsync();
            var heartbeat=Task.Delay(250);
            while(true)
            {
                if(await Task.WhenAny(line,heartbeat)==heartbeat)
                {
                    if(!Authorized() || stop.IsCancellationRequested || pulse?.Invoke()==false) break;
                    heartbeat=Task.Delay(250);
                    continue;
                }
                var message=await line;
                if(message==null) break;
                line=output.ReadLineAsync();
                SourceCheck.CheckFailure(message);
                if(!message.StartsWith("Permit ",StringComparison.Ordinal))
                {
                    if(socket==null) Console.WriteLine(message);
                    continue;
                }
                // The agent cannot grant itself permission. Bind a fresh grant
                // to this exact claim, attempt, supervisor and frozen contract.
                var parts=message[7..].Split(' ',2);
                var ticket=parts[0];
                if(channel!=null)
                {
                    if(parts.Length!=2 || Load(alias).Profile.Fingerprint!=p.Fingerprint) throw new InvalidDataException("G1.StaleProof");
                    var checks=channel.Accept(request,ticket,parts[1],p,ProbeContract.Now);
                    using var audit=new Sql(env.Open(env.Settings.Main,"g1_govern"));
                    SourceCheck.Record(audit,env.Settings.Org,p,revision,checks);
                }
                if(!Authorized() || stop.IsCancellationRequested || pulse?.Invoke()==false) break;
                if(center.Write("""
                    INSERT INTO int_nd_permit(round_id,attempt_no,connection_id,org_id,instance_name,company_id,
                        revision,profile_ref,task_key,task_fence,worker_epoch,claim_token)
                    SELECT id,attempt_no,CONNECTION_ID(),@p0,@p1,@p2,@p3,@p4,schedule_key,@p5,@p6,fencing_token
                     FROM int_run WHERE id=@p7 AND schedule_key=@p8 AND state='Running'
                      AND CONCAT(id,'/',attempt_no,'/',fencing_token)=@p9 AND profile->>'$.ref'=@p4
                    """,env.Settings.Org,p.Instance,p.Company,revision,p.Fingerprint,taskFence,epoch,round,key,ticket)!=1)
                    throw new InvalidOperationException("G1.Permit");
                await input.WriteLineAsync(ticket);
            }
            if(line.IsCompletedSuccessfully && line.Result==null) await exit;
            else if(socket!=null)
            {
                roundLock.Dispose();
                await input.WriteLineAsync("cancel");
            }
        }
        finally
        {
            if(child is {HasExited:false})
            {
                roundLock.Dispose();
                try { await input.WriteLineAsync("cancel"); } catch(IOException) {}
                if(await Task.WhenAny(exit,Task.Delay(8000))!=exit && !child.HasExited) child.Kill(true);
            }
            await exit;
        }
        if(center.Number("SELECT COUNT(*) FROM int_run WHERE round_id=@p0 AND state='Published'",round)!=p.Objects.Length)
            throw new InvalidOperationException("G1.Collection");
        return round;
    }
}
