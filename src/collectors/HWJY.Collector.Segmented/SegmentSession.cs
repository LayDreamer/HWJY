using HWJY.Collector.Core;
using HWJY.Collector.Nanda;
using Nanda.Segments;
using MySqlConnector;

namespace HWJY.Collector.Segmented;

// The callback is implemented by the center. The writer has no grant to issue its own permits.
public sealed class SegmentSession(Func<MySqlConnection> source, Func<MySqlConnection> agent)
{
    public async Task<Receipt> Run(string key, long round, Plan plan, ApprovedKeys roster,
        Action<Grant> permit, Action<Progress> progress, CancellationToken ct)
    {
        var tables=Plan.Catalog();
        var profile=new SourceProfile("Nanda",plan.Instance,plan.Company,"hwjy_g103_source",tables,
            plan.ConfigVersion,plan.Limits.Page,30,0,"ConsistentKeyset");
        foreach(var t in tables.Where(o=>o.Scope=="roster" || o.Name=="User"))
            if(!roster.Allowed(profile,t).SequenceEqual(plan.Scope[t.Name].Keys??[]))
                throw new InvalidDataException("G1.Roster");
        var store=new NandaStore(agent);
        var grant=await store.Claim(key,ct);
        var leader=grant.Leader;
        try
        {
            if(grant.Runs.Count!=40 || leader.Round!=round || grant.Runs.Where((r,i)=>
                r.Name!=tables[i].Name || r.Scope!=plan.Company.ToString() || r.Instance!=plan.Instance ||
                r.Version!=plan.ConfigVersion || r.Config!=plan.Fingerprint || r.Database!=profile.Database ||
                r.Round!=round || r.Token!=leader.Token || r.Attempt!=leader.Attempt).Any())
                throw new InvalidDataException("G1.Identity");
            MySqlConnection Bind()
            {
                var db=agent();
                try
                {
                    using var q=new MySqlCommand("SET @c_worker=@w,@c_token=@t,@c_attempt=@a,@c_snapshot=@s",db);
                    q.Parameters.AddWithValue("@w",grant.Worker);
                    q.Parameters.AddWithValue("@t",leader.Token);
                    q.Parameters.AddWithValue("@a",leader.Attempt);
                    q.Parameters.AddWithValue("@s",grant.Snapshot);
                    q.ExecuteNonQuery();
                    return db;
                }
                catch { db.Dispose(); throw; }
            }
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var runner=new Runner(source,Bind) {
                Report=x=>{
                    progress(x);
                    if(watch.Elapsed.TotalSeconds<10) return;
                    store.Renew(grant,ct).GetAwaiter().GetResult();
                    watch.Restart();
                },
                RequestPermit=(_,token)=>{
                    store.Renew(grant,token).GetAwaiter().GetResult();
                    permit(grant);
                }
            };
            var result=runner.Run(round,plan,ct);
            if(result.Reconciled!=(leader.State=="Published")) throw new InvalidDataException("G1.SplitReceipt");
            return result;
        }
        catch
        {
            if(leader.State=="Running")
                try { await store.Fail(grant,"Interrupted",CancellationToken.None); }
                catch(MySqlException) { /* expired or committed. Resolve on the next claim. */ }
            throw;
        }
    }
}
