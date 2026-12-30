using System.Diagnostics;
using HWJY.Collector.Local;
using HWJY.Data;
using HWJY.Data.Contracts;

// Dedicated G103 Lab only. A two-way barrier holds a real agent or projector
// until the policy transaction has returned, not for an estimated duration.
internal static class RaceExercise
{
    public static async Task Run(LocalTarget env)
    {
        if(!env.IsLab || !env.Extended || env.ApiPort!=18502 ||
           Environment.GetEnvironmentVariable("HWJY_G1_INTEGRATION")!="isolated-lab")
            throw new InvalidOperationException("G1.Target");
        const string alias="b_redeem", table="t_activity_user";
        using var data=new LocalData(env);
        using var db=data.Main();
        using var ods=new Sql(env.Open(env.Settings.Ods,"g1_migrate"));
        var q=new Queries(data,new Actor(726122800002001L,0,data.Settings.Org));
        var filter=new ScopeFilter(alias,table);
        static void Require(bool ok,string check)
        {
            if(!ok) throw new InvalidDataException("G1.Race."+check);
        }
        static void Denied(Action action)
        {
            try {action();}
            catch(UnauthorizedAccessException){return;}
            catch(InvalidOperationException e) when(e.Message is "G1.Missing" or "G1.Stale"){return;}
            throw new InvalidDataException("G1.Race.Leak");
        }
        int Change(bool enabled,bool roster=false,bool allow=false)
        {
            var state=q.Board(filter);
            var edit=new PolicyEdit(state.Policy.Revision,enabled,"R3-RACE",roster?table:null,roster?"2":null,allow);
            var config=state.Setting with{Policy=edit};
            var key=Guid.NewGuid();
            Require(q.Configure(config,key)==q.Configure(config,key),"idempotency");
            int next=edit.Revision+1;
            Require(db.Number("SELECT COUNT(*) FROM int_nd_policy_log WHERE alias_name=@p0 AND revision=@p1 AND enabled=@p2",
                alias,next,enabled)==1 && ods.Number("SELECT revision FROM int_nd_floor WHERE alias_name=@p0",alias)==next,"audit");
            return next;
        }
        long Checkpoint()=>ods.Number("SELECT r.round_id FROM int_checkpoint c JOIN int_run r ON r.id=c.scope_version_id WHERE c.source_object_id=530");
        async Task Full()
        {
            await new SandboxWorker(env).Capture(alias,"race-"+Guid.NewGuid().ToString("N"));
            new Projector(data).Drain();
            Require(q.Browse(filter).Total==2,"restore");
        }
        Require(db.Number("SELECT IS_FREE_LOCK('hwjy-g103-worker')")==1,"busy");
        foreach(var pass in new[]{1,2})
        foreach(var phase in new[]{"queued","reading","staged","permitted","after-publish","governing","range"})
        {
            var range=phase=="range";
            var prior=Checkpoint();
            var previous=q.Browse(filter);
            var job=q.Dispatch(new(alias,range?"backfill":"full",Range:range?new(table,"1","1"):null),Guid.NewGuid(),false);
            var token=Guid.NewGuid().ToString("N");
            var marker=Path.Combine(Environment.GetEnvironmentVariable("HWJY_G1_ROOT")!,"lab",token);
            var start=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true};
            start.ArgumentList.Add(typeof(RaceExercise).Assembly.Location);
            start.ArgumentList.Add("tick");
            start.Environment["HWJY_R3_BARRIER"]=token;
            start.Environment["HWJY_R1_HOLD"]=range?"staged":phase;
            using var proc=phase=="queued"?null:Process.Start(start);
            bool changed=false;
            try
            {
                if(proc!=null)
                {
                    Require(SpinWait.SpinUntil(()=>File.Exists(marker+".ready")||proc.HasExited,30000)
                        && !proc.HasExited,"barrier-"+phase);
                }
                var revision=Change(range,range);
                changed=true;
                File.WriteAllText(marker+".release","resume");
                if(proc!=null) Require(proc.WaitForExit(30000),"exit");
                Require(db.Number("SELECT COUNT(*) FROM int_nd_task WHERE id=@p0 AND policy_revision=@p1 AND state='Cancelled' AND last_error='G1.Scope'",
                    job,revision-1)==1,"terminal");
                var key="nd-"+job+"-1";
                long published=ods.Number("SELECT COUNT(*) FROM int_run WHERE schedule_key=@p0 AND state='Published'",key);
                var won=phase is "after-publish" or "governing";
                Require(published==(won?10:0) && (Checkpoint()!=prior)==won,"publication");
                var tickets=ods.Number("SELECT COUNT(*) FROM int_nd_permit WHERE task_key=@p0 AND revision=@p1 AND task_fence=1 AND worker_epoch>0",key,revision-1);
                Require(tickets==(won || phase=="permitted"?1:0),"permit");
                new Projector(data).Drain();
                Require(db.Number("SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0 AND visible=1",alias)==0,"visible");
                var old=filter with{Round=previous.Round,Historical=true};
                Denied(()=>q.Browse(old));
                Denied(()=>q.Browse(old,true));
                Denied(()=>q.Rebuild(new(alias,table,previous.Round),Guid.NewGuid()));
                Console.WriteLine($"Race pass={pass} phase={phase} task={job} cancelled revision={revision} permits={tickets} published={published} checkpoint={prior}->{Checkpoint()} visible=0 audit=1 history/export/rebuild denied PASS");
            }
            finally
            {
                File.WriteAllText(marker+".release","resume");
                if(proc!=null && !proc.WaitForExit(30000)) throw new TimeoutException();
                if(changed)
                {
                    Change(true,range,true);
                    Denied(()=>q.Dispatch(new(alias,"retry",job),Guid.NewGuid(),false));
                    Denied(()=>q.Browse(filter with{Round=previous.Round,Historical=true}));
                    await Full();
                    Console.WriteLine($"Regrant task={job} old retry denied full={Checkpoint()} PASS");
                }
            }
        }
    }
}
