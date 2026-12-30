using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HWJY.Data.Contracts;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.Stocktake;

// Private, local-only adapter. Never forward the A05 user's credentials or accept an endpoint from a request.
internal sealed class JointClient : ICodeTrace, IUnitReviewLookup
{
    private sealed class Peer
    {
        public int Port { get; init; }
        public int Pid { get; init; }
        public long Start { get; init; }
        public required string Authorization { get; init; }

        internal void Validate()
        {
            using var process = Process.GetProcessById(Pid);
            if (Port is < 1024 or > 65535 || Pid == Environment.ProcessId || process.ProcessName != "dotnet" ||
                process.StartTime.ToUniversalTime().Ticks != Start || process.HasExited ||
                !Authorization.StartsWith("Bearer ",StringComparison.Ordinal)) throw JointReview.Unavailable();
        }
    }

    private sealed class Binding
    {
        public long Until { get; init; }
        public required Peer Trace { get; init; }
        public required Peer Units { get; init; }

        internal void Validate()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (Until <= now || Until > now + 900 || Trace.Port == Units.Port || Trace.Pid == Units.Pid)
                throw JointReview.Unavailable();
            Trace.Validate();
            Units.Validate();
        }
    }

    private readonly Binding _binding;
    private readonly CancellationToken _cancellation;
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        UseProxy = false, AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromSeconds(30)
    }) { MaxResponseContentBufferSize = 65536, Timeout = TimeSpan.FromSeconds(4) };

    private JointClient(CancellationToken cancellation)
    {
        if (!OperatingSystem.IsWindows() || !SamplePacking.Enabled("A05")) throw JointReview.Unavailable();
        _cancellation = cancellation;
        using var host = Process.GetCurrentProcess();
        string uuid = Environment.GetEnvironmentVariable("HWJY_A05_UUID") ?? throw JointReview.Unavailable();
        long started = host.StartTime.ToUniversalTime().Ticks;
        string name = $"joint-{host.Id}-{started}.dpapi";
        var path = new FileInfo(Path.Combine(AppContext.BaseDirectory,"..","config",name));
        if (path.Directory?.Parent?.Name != "Lab" || path.Length is < 1 or > 65536 ||
            path.Directory.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            path.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw JointReview.Unavailable();
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path.FullName),
            Encoding.UTF8.GetBytes($"{uuid}/{name}"), DataProtectionScope.CurrentUser);
        try
        {
            _binding = JsonSerializer.Deserialize<Binding>(bytes,JsonSerializerOptions.Web) ?? throw JointReview.Unavailable();
            _binding.Validate();
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private async Task<T> Post<T>(Peer peer, string route, object payload) where T : class
    {
        peer.Validate();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{peer.Port}/api/admin/{route}");
        // P0 otherwise reuses the enclosing Activity.TraceId across all child requests.
        string correlation = Guid.NewGuid().ToString("N");
        request.Headers.Add("X-Trace-Id",correlation);
        request.Headers.Add("Authorization",peer.Authorization);
        request.Content = JsonContent.Create(payload);
        using var response = await Client.SendAsync(request,_cancellation);
        if (response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
            throw Access.Denied();
        response.EnsureSuccessStatusCode();
        if (!response.Headers.TryGetValues("X-Trace-Id",out var values) || values.SingleOrDefault() != correlation)
            throw JointReview.Unavailable();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(_cancellation));
        var root = document.RootElement;
        if (!root.GetProperty("success").GetBoolean()) throw JointReview.Changed();
        return root.GetProperty("data").Deserialize<T>(JsonSerializerOptions.Web) ?? throw JointReview.Unavailable();
    }

    public Task<Identification> IdentifyAsync(SceneInput input) =>
        // SceneInput intentionally redacts the code when logged. Only this transport sends the generated lab alias.
        Post<Identification>(_binding.Trace,"code-trace/identify",
            new { input.ExpectedOrgId,input.RawCode,input.OccurredAt,input.Scene });

    public Task<ReviewRow> LookupAsync(ReviewLookup input) =>
        Post<ReviewRow>(_binding.Units,"unit-review/lookup",input);

    private async Task Scope()
    {
        var trace = await Post<TraceScope>(_binding.Trace,"code-trace/scope",new {});
        var units = await Post<ReviewScope>(_binding.Units,"unit-review/scope",new {});
        if (trace.OrgId != "73031001" || trace.SubjectId != "A" || !trace.Actions.Contains("M08") ||
            units.OrgId != "189097691009093" || units.SubjectId != "401" || !units.Actions.Contains("lookup"))
            throw Access.Denied();
    }

    internal static async Task<JointReview> VerifyAsync(Sheet task, CancellationToken cancellation)
    {
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(12));
            var client = new JointClient(deadline.Token);
            await client.Scope();
            var proof = await JointReview.VerifyAsync(task,client,client,deadline.Token);
            await client.Scope();
            client._binding.Validate();
            deadline.Token.ThrowIfCancellationRequested();
            return proof;
        }
        catch (StockFault) { throw; }
        catch (Exception) { throw JointReview.Unavailable(); }
    }
}
