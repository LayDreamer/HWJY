using HWJY.Collector.Core;
using HWJY.Collector.Nanda;
using MySqlConnector;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

// The service manager supplies a private working directory. No network listener.
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
using var signal = OperatingSystem.IsWindows() ? null :
    System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM,
        ctx => { ctx.Cancel = true; stop.Cancel(); });

static string Code(Exception ex) => ex switch
{
    MySqlException db when Regex.IsMatch(db.Message,@"^G1\.[a-zA-Z.]+$") => db.Message,
    MySqlException db => $"MySQL.{db.Number}",
    OperationCanceledException => "G1.Interrupted",
    InvalidDataException when Regex.IsMatch(ex.Message, @"^G1\.[a-zA-Z.]+$") => ex.Message,
    _ => ex.GetType().Name
};
try
{
    var config = ConfiguredRuntime.LoadAgent();
    // Reject mode/configuration errors before opening either database.
    if (args is not (["--check"] or ["--serve"] or [_,_,_,_,_,_,"authorized"]))
        throw new InvalidDataException("G1.Mode");
    if (args is ["--serve"] && !config.LoopbackOnly) throw new InvalidDataException("G1.Environment");
    if (args is not ["--serve"])
        foreach (var source in config.Settings.Sources) config.CheckAgent(source);
    if (args is ["--check"]) { Console.WriteLine("G1.Check OK"); return 0; }
    if (args is [_,_,_,_,_,_,"authorized"])
    {
        stop.CancelAfter(TimeSpan.FromMinutes(15));
        await CaptureSession.Run(config,args,Console.In,Console.Out,Console.IsInputRedirected,stop);
        return 0;
    }

    // Local rehearsal only. Reuse argv, CaptureInput, Permit and cancel over a private local socket.
    if (args is not ["--serve"] || !config.LoopbackOnly ||
        Environment.GetEnvironmentVariable("HWJY_G1_SOCKET") is not { } file ||
        !Path.IsPathFullyQualified(file) || file.StartsWith(@"\\") ||
        !int.TryParse(Environment.GetEnvironmentVariable("HWJY_AGENT_SECONDS"),out int seconds) || seconds is <5 or >3600)
        throw new InvalidDataException("G1.Environment");
    if (File.Exists(file+".stop")) throw new InvalidDataException("G1.Stopped");
    foreach (var source in config.Settings.Sources) config.CheckAgent(source);
    using var listener = new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
    listener.Bind(new UnixDomainSocketEndPoint(file));
    listener.Listen(1);
    var pulses=ProbeContract.Channel();
    var status = file + ".json";
    var marker = file + ".stop";
    var pid = Environment.ProcessId;
    string state = "Ready";
    var activity = DateTime.UtcNow;
    var mutex = new object();
    void Report(string? next = null)
    {
        lock (mutex)
        {
            if (next != null)
            {
                state = next;
                activity = DateTime.UtcNow;
                Console.WriteLine($"{activity:O} {pid} {state}");
            }
            File.WriteAllText(status+".new",JsonSerializer.Serialize(new {pid,state,activity,heartbeat=DateTime.UtcNow}));
            File.Move(status+".new",status,true);
            File.WriteAllText(file+".beat.new",pulses.Heartbeat(config,state=="Stopped"));
            File.Move(file+".beat.new",file+".beat",true);
        }
    }
    Report("Ready");
    async Task Watch()
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(stop.Token))
            {
                if (File.Exists(marker)) { await stop.CancelAsync(); break; }
                Report();
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch { await stop.CancelAsync(); throw; }
    }
    var watcher = Watch();
    try
    {
        while (!stop.IsCancellationRequested)
        {
            using var client = await listener.AcceptAsync(stop.Token);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            using var session = CancellationTokenSource.CreateLinkedTokenSource(stop.Token,limit.Token);
            using var stream = new NetworkStream(client);
            using var reader = new StreamReader(stream);
            await using var writer = new StreamWriter(stream) { AutoFlush=true };
            try
            {
                var header = await reader.ReadLineAsync(session.Token);
                var job = JsonSerializer.Deserialize<string[]>(header ?? "");
                if(job is ["inspect",string frame])
                {
                    var channel=ProbeContract.Channel();
                    var request=channel.Receive(frame);
                    Report("Checking");
                    await writer.WriteLineAsync(await CaptureSession.Inspect(config,channel,request,session.Token));
                    Report("Ready");
                    continue;
                }
                if (job is not [_,_,_,_,_,_,"authorized"] || !Regex.IsMatch(job[1],@"\And-[1-9]\d{0,18}-[1-9]\d{0,9}\z"))
                    throw new InvalidDataException("G1.Task");
                config.CheckAgent(config.Source(job[0]));
                Report("Running");
                await CaptureSession.Run(config,job,reader,writer,true,session);
                Report("Published");
            }
            catch (Exception e)
            {
                var failure=limit.IsCancellationRequested ? "Timeout" : session.IsCancellationRequested ? "Interrupted" : Code(e);
                Report(failure);
                try { await writer.WriteLineAsync("Denied "+failure); } catch(IOException) { }
            }
            finally { await session.CancelAsync(); }
        }
    }
    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    finally { await stop.CancelAsync(); await watcher; Report("Stopped"); }
    return 0;
}
catch (Exception ex) { Console.Error.WriteLine(Code(ex)); return 1; }
