using HWJY.Collector.Local;
using HWJY.Data;
using HWJY.Data.Contracts;

internal static class PolicyExercise
{
    public static async Task Run(LocalTarget env)
    {
        if(!env.IsLab || !env.Extended || env.ApiPort!=18502) throw new InvalidOperationException("G1.Target");
        using var data=new LocalData(env);
        var q=new Queries(data,new Actor(726122800002001L,0,data.Settings.Org));
        const string source="b_redeem",table="t_activity_user";
        var worker=new SandboxWorker(env);
        ScopeFilter filter=new(source,table);
        var before=q.Browse(filter);
        if(before.Total!=2) throw new InvalidDataException("G1.Fixture");
        void Set(bool allow)
        {
            var board=q.Board(filter);
            var edit=new PolicyEdit(board.Policy.Revision,true,"R2-SCOPE",table,"2",allow);
            var config=board.Setting with{Policy=edit};
            var key=Guid.NewGuid();
            var result=q.Configure(config,key);
            if(result!=q.Configure(config,key)) throw new InvalidDataException("G1.Retry");
        }
        async Task Full()
        {
            await worker.Capture(source,"policy-"+Guid.NewGuid().ToString("N"));
            new Projector(data).Drain();
        }
        var job=q.Dispatch(new(source,"backfill",Range:new(table,"1","1")),Guid.NewGuid(),false);
        try
        {
            Set(false);
            if(!q.Board(filter).Tasks.Items.Any(t=>t.Id==job && t.State=="Cancelled")) throw new InvalidDataException("G1.Queued");
            try { await worker.Capture(source,"range-"+Guid.NewGuid().ToString("N"),selection:new(table,"1","1")); throw new InvalidDataException("G1.Mixed"); }
            catch(InvalidOperationException ex) when(ex.Message is "G1.Missing" or "G1.Stale"){}
            await Full();
            if(q.Browse(filter).Items.Single().Id!="1") throw new InvalidDataException("G1.Roster");
            foreach(bool export in new[]{false,true})
            {
                try {q.Browse(filter with{Round=before.Round,Historical=true},export);throw new InvalidDataException("G1.Leak");}
                catch(InvalidOperationException ex) when(ex.Message=="G1.Missing"){}
            }
            try {q.Preview(new(source,table,before.Round));throw new InvalidDataException("G1.Preview");}
            catch(InvalidOperationException ex) when(ex.Message=="G1.Missing"){}
            try {q.Dispatch(new(source,"replay",before.Round),Guid.NewGuid(),true);throw new InvalidDataException("G1.Replay");}
            catch(UnauthorizedAccessException){}
            Console.WriteLine("Roster shrink 2 to 1 PASS retired query/export/preview/replay and range denied, queued task cancelled");
        }
        finally { Set(true); await Full(); }
        if(q.Browse(filter).Total!=2) throw new InvalidDataException("G1.Restore");
        Console.WriteLine("Roster restore and full refresh PASS");
    }
}
