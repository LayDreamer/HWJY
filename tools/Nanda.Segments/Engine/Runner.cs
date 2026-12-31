using System.Diagnostics;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using HWJY.Collector.Core;

namespace Nanda.Segments;

public record Progress(int Segment, int Page, int Rows, long Bytes, int Reused, int Attempt, long ElapsedMs, bool Warning);
public sealed class Runner(Func<MySqlConnection> source, Func<MySqlConnection> ods)
{
    internal Action<string, Journal>? Probe { get; init; }
    public Action<Progress>? Report { get; init; }
    public Action<Receipt,CancellationToken>? RequestPermit { get; init; }
    public Receipt Run(long run, Plan request, CancellationToken token)
    {
        var plan = JsonSerializer.Deserialize<Plan>(JsonSerializer.Serialize(request))!;
        var parts = plan.Parts().ToArray();
        var limit = plan.Limits;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(limit.Seconds));
        var ct = timeout.Token;
        ct.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        using var target = ods();
        var ledger = new Journal(target, plan, run);
        if (ledger.Claim(parts.Length) is { } receipt) return receipt;
        try
        {
            List<string> manifests = [];
            int total = 0, pages = 0;
            long bytes = 0;
            using (var db = source())
            using (var tx = db.BeginTransaction(System.Data.IsolationLevel.RepeatableRead, true))
            {
                var reader = new Reader(db, tx, plan);
                reader.Inspect(parts);
                foreach (var part in parts)
                {
                    ct.ThrowIfCancellationRequested();
                    List<string> hashes = [];
                    int n = 0;
                    long written = 0;
                    var budget = part.Table.Limits;
                    foreach (var slice in reader.Read(part, ct))
                    {
                        var size = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(slice.Data.Rows));
                        if (size > budget.BatchBytes || (written += size) > budget.WriteBytes ||
                            (n += slice.Data.Rows.Length) > budget.Rows || slice.Page > budget.MaxBatches ||
                            (total += slice.Data.Rows.Length) > limit.Rows || ++pages > limit.Pages || (bytes += size) > limit.Bytes)
                            throw new InvalidDataException("Budget");
                        string hash = slice.Data.Digest;
                        ledger.Save(part, slice, size, hash);
                        hashes.Add(hash);
                        Report?.Invoke(new(part.Number, slice.Page, total, bytes, ledger.Reused, ledger.Epoch,
                            watch.ElapsedMilliseconds, total >= limit.Rows * .8 || bytes >= limit.Bytes * .8 || pages >= limit.Pages * .8));
                        Probe?.Invoke("page", ledger);
                        ct.ThrowIfCancellationRequested();
                    }
                    string digest = Digests.Combine(hashes);
                    ledger.Complete(part, n, hashes.Count, digest);
                    manifests.Add(Journal.Stamp(part.Number, part.Table.Name, part.Low, part.High, n, hashes.Count, digest));
                    Probe?.Invoke("part", ledger);
                }
            }
            var result = new Receipt(run, ledger.Prior, parts.Length, pages, total, bytes, Journal.Seal(plan.Fingerprint, run, ledger.Prior, manifests), false);
            ct.ThrowIfCancellationRequested();
            Probe?.Invoke("permit", ledger);
            RequestPermit?.Invoke(result, ct);
            ct.ThrowIfCancellationRequested();
            ledger.Publish(result, ct);
            Probe?.Invoke("ack", ledger);
            return result;
        }
        catch (Exception ex)
        {
            try { ledger.Fail(ex is MySqlException m ? "MySQL." + m.Number : ex.GetType().Name); }
            catch (Exception failure) when (failure is MySqlException or InvalidOperationException)
            {
                // Do not obscure the first error. The database clock fences a disconnected owner.
            }
            throw;
        }
    }
}
