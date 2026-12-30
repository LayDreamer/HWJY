namespace HWJY.Collector.Local;

public static class LocalProbe
{
    public static void Point(string phase)
    {
        if (Environment.GetEnvironmentVariable("HWJY_G1_LAB_SLOT")!="r1" ||
            Environment.GetEnvironmentVariable("HWJY_G1_INTEGRATION")!="isolated-lab" ||
            Environment.GetEnvironmentVariable("HWJY_G103")!="isolated-v3") return;
        if (Environment.GetEnvironmentVariable("HWJY_R1_PROBE")==phase)
        {
            Console.WriteLine($"Interrupt {phase} pid={Environment.ProcessId}");
            Console.Out.Flush();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
        if(Environment.GetEnvironmentVariable("HWJY_R1_HOLD")==phase)
        {
            Console.WriteLine("Barrier "+phase);
            Console.Out.Flush();
            if(Guid.TryParseExact(Environment.GetEnvironmentVariable("HWJY_R3_BARRIER"),"N",out var id))
            {
                var path=Path.Combine(Environment.GetEnvironmentVariable("HWJY_G1_ROOT")!,"lab",id.ToString("N"));
                File.WriteAllText(path+".ready",phase);
                if(!SpinWait.SpinUntil(()=>File.Exists(path+".release"),TimeSpan.FromSeconds(20)))
                    throw new TimeoutException("G1.Barrier");
                return;
            }
            Thread.Sleep(3500);
        }
    }
}
