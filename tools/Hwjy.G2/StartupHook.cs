using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// G2 harness only. No special endpoint or process-control code in the delivered Host.
internal sealed class StartupHook : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
{
    public static void Initialize() => DiagnosticListener.AllListeners.Subscribe(new StartupHook());
    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "Microsoft.Extensions.Hosting") listener.Subscribe(this);
    }
    public void OnNext(KeyValuePair<string, object?> e)
    {
        if (e.Key != "HostBuilt" || e.Value is not IHost host) return;
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        _ = Task.Run(() =>
        {
            if (Console.ReadLine() == "stop") lifetime.StopApplication();
        });
    }
    public void OnError(Exception error) { }
    public void OnCompleted() { }
}
