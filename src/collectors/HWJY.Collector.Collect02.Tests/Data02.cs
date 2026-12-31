using System.Diagnostics;
using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Segmented;
using MySqlConnector;
using Nanda.Segments;

internal static partial class Lab
{
    // Local test transport. Only the center can grant the exact claim. Child cannot access main or root accounts.
    private sealed record Job(string Key,long Round,Plan Plan,ApprovedKeys Roster);
    private static async Task<int> Agent()
    {
        if (!Env("SRC_HOST").StartsWith("hwjy-c02-") || !Env("ODS_HOST").StartsWith("hwjy-c02-") ||
            new[]{"SRC_ROOT","ODS_ROOT","MAIN_APP"}.Any(k=>Environment.GetEnvironmentVariable("G103_"+k)!=null)) return 2;
        var job=JsonSerializer.Deserialize<Job>(Console.ReadLine()!)!;
        var session=new SegmentSession(()=>Open(true),Stage);
        var receipt=await session.Run(job.Key,job.Round,job.Plan,job.Roster,claim=>{
            Console.WriteLine(JsonSerializer.Serialize(claim));
            if(Console.ReadLine()!="permit") throw new InvalidDataException("Permit");
        },_=>{},default);
        Console.WriteLine(JsonSerializer.Serialize(receipt));
        return 0;
    }

    private static async Task<Receipt> Independent(string key,long round,Plan plan,ApprovedKeys roster,
        Action<Grant> permit,Action pulse,CancellationToken stop)
    {
        var start=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        start.ArgumentList.Add(typeof(Lab).Assembly.Location);
        start.ArgumentList.Add("segment-agent");
        start.Environment.Clear();
        foreach(var name in new[]{"PATH","SystemRoot","TEMP","TMP","DOTNET_ROOT","G103_SRC","G103_ODS",
            "G103_SRC_HOST","G103_ODS_HOST","G103_SRC_APP","G103_ODS_APP"})
            start.Environment[name]=Environment.GetEnvironmentVariable(name);
        using var child=Process.Start(start)!;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(TimeSpan.FromSeconds(70));
        var ct=deadline.Token;
        var error=child.StandardError.ReadToEndAsync(ct);
        try
        {
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new Job(key,round,plan,roster)));
            var claim=JsonSerializer.Deserialize<Grant>(await child.StandardOutput.ReadLineAsync(ct)??throw new IOException("Agent"));
            pulse();
            permit(claim!);
            await child.StandardInput.WriteLineAsync("permit");
            var line=await child.StandardOutput.ReadLineAsync(ct);
            await child.WaitForExitAsync(ct);
            Check(child.ExitCode==0 && (await error).Length==0,"agent exit");
            var receipt=JsonSerializer.Deserialize<Receipt>(line!)!;
            Check(receipt.Run==round && receipt.Rows>0,"agent receipt");
            Pass($"agent pid={child.Id} schedule={key} round={round} pages={receipt.Pages} segments={receipt.Segments} digest={receipt.Digest}");
            return receipt;
        }
        finally { if(!child.HasExited){child.Kill();await child.WaitForExitAsync();} }
    }

    private static void Periods(MySqlConnection main)
    {
        const string insert="INSERT INTO int_nd_task(org_id,alias_name,kind,state,period_sec,due_at,actor) VALUES(71,'Nanda','periodic','Queued',90,UTC_TIMESTAMP(6),5)";
        Exec(main,insert);
        var old=S(main,"SELECT LAST_INSERT_ID()");
        Exec(main,$"UPDATE int_nd_task SET state='Failed' WHERE id={old}");
        Exec(main,insert);
        var active=S(main,"SELECT LAST_INSERT_ID()");
        void Conflict(string sql)
        {
            try {Exec(main,sql);throw new InvalidDataException("DuplicatePeriod");}
            catch(MySqlException e) when(e.Number==1062){}
        }
        foreach(var state in new[]{"Queued","Running","Paused","Cancelling"})
        {
            Exec(main,$"UPDATE int_nd_task SET state='{state}' WHERE id={active}");
            Conflict(insert);
            Conflict($"UPDATE int_nd_task SET state='Queued' WHERE id={old}");
        }
        Exec(main,$"UPDATE int_nd_task SET state='Cancelled' WHERE id={active}");
        Exec(main,$"UPDATE int_nd_task SET state='Queued' WHERE id={old}");
        Exec(main,$"UPDATE int_nd_task SET state='Cancelled' WHERE id={old}");
        Pass("Data02 periodic creation/retry excluded across four live states, released after cancellation");
    }
}
