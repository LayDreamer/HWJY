using HWJY.Collector.Core;
using HWJY.Collector.Local;
using HWJY.Collector.Nanda;
using MySqlConnector;

if (args.Length is not (2 or 6 or 7)) { Console.Error.WriteLine("HWJY.Collector.Nanda <profile> <schedule>"); return 2; }
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
try
{
    ICollectionRuntime target = RuntimeFactory.Create();
    await CaptureSession.Run(target,args,Console.In,Console.Out,Console.IsInputRedirected,shutdown);
    Console.WriteLine($"CollectorPeakBytes={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex is MySqlException db ? $"MySQL {db.Number} {Safe(db)}" :
        ex.Message.StartsWith("G1.") ? ex.Message : ex.GetType().Name);
    return 1;
}
static string Safe(MySqlException e) => e.Message.StartsWith("G1.") ? e.Message : "G1.Database";
