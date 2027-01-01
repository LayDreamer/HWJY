using HWJY.Collector.Local;
using MySqlConnector;

try
{
    if(args is ["history" or "pressure"] && Environment.GetEnvironmentVariable("HWJY_G1_LAB_SLOT")=="r1" &&
        Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")==null)
    {
        await HistoryProbe.Run(args[0]=="pressure");
        return 0;
    }
    var configured=RuntimeFactory.Create();
    if(!configured.Local)
    {
        var worker=new SandboxWorker(configured);
        switch(args)
        {
            case ["--worker"]: worker.Run(false); break;
            case ["tick"]: worker.Run(true); break;
            case ["health"]: worker.Health(); break;
            case ["preflight"]: await worker.Preflight(); break;
            default: throw new InvalidOperationException("G1.Disabled");
        }
        return 0;
    }
    var target = (LocalTarget)configured;
    var cfg = target.Settings;
    switch (args)
    {
        case ["register-local-demo"] when target.IsLab && !target.Extended && target.ApiPort==18492 &&
            Environment.GetEnvironmentVariable("HWJY_LOCAL_DEMO")=="synthetic-v1":
            using(var ods=target.Open(cfg.Ods,"g1_migrate"))
            {
                var folder=Path.GetFullPath("database/mysql/experiments/collection/access");
                var plan=Path.Combine(folder,"ods.v6.json");
                var executor=new ZhonTai.Admin.Core.Db.P0MigrationExecutor(target.Connection(cfg.Ods,"g1_migrate"),folder);
                executor.Apply(plan,"HWJY-LOCAL-DEMO");
                executor.Verify(plan);
                await Bootstrap.Register(target,ods);
            }
            break;
        case ["race-test"]: await RaceExercise.Run(target);break;
        case ["policy-test"]: await PolicyExercise.Run(target);break;
        case ["map"] or ["unmap"]:
            using (var data = new HWJY.Data.LocalData(target)) new Demo(data).Map(args[0] == "map");
            break;
        case ["verify"]:
            using (var data = new HWJY.Data.LocalData(target)) new Demo(data).Verify();
            break;
        case ["govern"]:
            using (var data = new HWJY.Data.LocalData(target)) Console.WriteLine($"Processed {new HWJY.Data.Projector(data).Drain()}");
            break;
        case ["health"]: new SandboxWorker(target).Health(); break;
        case ["preflight"]: await new SandboxWorker(target).Preflight(); break;
        case ["--worker"]: new SandboxWorker(target).Run(false); break;
        case ["tick"]: new SandboxWorker(target).Run(true); break;
        case ["restore",var source,var id]:
            using(var data=new HWJY.Data.LocalData(target))
            {
                int seen=0,blocks=0;
                var pub=new HWJY.Data.PublishedReader(data).Restore(source,long.Parse(id),consume:(_,batch)=>{seen+=batch.Length;blocks++;});
                Console.WriteLine($"Restored {source} round={id} rows={seen} blocks={blocks} digest=verified");
            }
            break;
        case ["capture",var dataset,var job]:
            await new SandboxWorker(target).Capture(dataset,job);
            using (var data = new HWJY.Data.LocalData(target)) new HWJY.Data.Projector(data).Drain();
            break;
        case ["upgrade"]: await new Bootstrap(target).Upgrade(); break;
        case ["init"]: await new Bootstrap(target).Initialize(); break;
        case ["schedule", var alias, var schedule]:
            using (var main = target.Open(cfg.Main, "g1_query"))
            using (var center = target.Open(cfg.Ods, "g1_center"))
            using (var command = new MySqlCommand("CALL sp_nd_schedule(@src,@job,@ver)", center))
            {
                command.Parameters.AddWithValue("@src", target.Source(alias).Instance);
                command.Parameters.AddWithValue("@job", schedule);
                command.Parameters.AddWithValue("@ver", target.Source(alias).Objects.All(o=>o.Columns!=null) ? 0 : new MySqlCommand("SELECT COALESCE(MAX(id),0) FROM mdm_mapping_revision", main).ExecuteScalar());
                Console.WriteLine($"Scheduled {alias} round={command.ExecuteScalar()}");
            }
            break;
        default: throw new ArgumentException("G1.Command");
    }
    Console.WriteLine($"CenterPeakBytes={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}");
    return 0;
}
catch (Exception ex)
{
    var root = ex.GetBaseException();
    var code = root is MySqlException db ? $"MySQL {db.Number} {db.SqlState}" : root.GetType().Name;
    Console.Error.WriteLine($"{code} {(root.Message.StartsWith("G1.") ? root.Message : "")} {root.TargetSite?.Name}");
    return 1;
}
