using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Nanda;

internal static class HistoryProbe
{
    public static async Task Run(bool pressure)
    {
        var config=JsonSerializer.Deserialize<RuntimeProfile>(Console.In.ReadToEnd(),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var runtime=new ConfiguredRuntime(config,true);
        if(pressure)
        {
            var master=runtime.Settings.Sources.Single(p=>runtime.Group(p)=="Company");
            var large=master.Objects.Single(o=>o.Name=="Distributer");
            await using var scan=await NandaSnapshot.Open(runtime.Reader(master),master,default,runtime);
            try
            {
                var (_,count)=await scan.Inspect(large,default);
                if(count>large.Limits.Rows) throw new InvalidDataException("G1.Budget");
                throw new InvalidOperationException("G1.UnsafePlan");
            }
            catch(InvalidDataException ex) when(ex.Message=="G1.Budget" || ex.Message.StartsWith("G1.PlanBudget."))
            { Console.WriteLine("Pressure Distributer disabled "+ex.Message+" master incomplete, no publication"); }
            return;
        }
        int tables=0,disabled=0;
        foreach(var p in runtime.Settings.Sources)
        {
            foreach(var obj in p.Objects)
            {
                tables++;
                try
                {
                    foreach(bool range in new[]{false,true})
                    {
                        Window? window=range?new(obj.Name,1,10000,[],[]):null;
                        await using var snap=(NandaSnapshot)await NandaSnapshot.Open(runtime.Reader(p),p,default,runtime,window);
                        var (_,count)=await snap.Inspect(obj,default);
                        if(count>obj.Limits.Rows) throw new InvalidDataException("G1.Budget");
                        int seen=0,batches=0;
                        await foreach(var b in snap.Read(obj,default)){seen+=b.Rows.Length;batches++;}
                        await snap.Verify(default);
                        if(count!=seen || seen!=(obj.Name=="t_activity_user"?299:1)) throw new InvalidDataException("G1.Rows");
                        Console.WriteLine($"History {p.Alias} {obj.Name} {(range?"range":"full")} {snap.Plans[obj.Name]} rows={seen} batches={batches}");
                    }
                }
                catch(InvalidDataException ex){Console.WriteLine($"Disabled {p.Alias} {obj.Name} {ex.Message}"); disabled++;}
            }
        }
        if(tables!=40 || disabled!=0) throw new InvalidDataException("G1.History");
        var first=runtime.Settings.Sources[0];
        var other=Guid.NewGuid();
        var wrong=new ConfiguredRuntime(config with {Connections=config.Connections.Select(b=>b with{ServerId=other}).ToArray()},true);
        try { using var unexpected=wrong.Reader(first);throw new InvalidOperationException("G1.ExpectedDenial"); }
        catch(InvalidDataException ex) when(ex.Message=="G1.Identity"){Console.WriteLine("Identity mismatch denied");}
        try { using var unexpected=runtime.Reader(first with{Company=1});throw new InvalidOperationException("G1.ExpectedDenial"); }
        catch(InvalidDataException ex) when(ex.Message=="G1.Source"){Console.WriteLine("Company mismatch denied");}
    }
}
