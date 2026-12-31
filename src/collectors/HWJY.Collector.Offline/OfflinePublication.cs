using HWJY.Collector.Core;
using System.Text.Json;
using MySqlConnector;

namespace HWJY.Collector.Offline;

// SyntheticFile is bounded by the original offline import policy. No external connector.
public sealed class OfflinePublication(Func<MySqlConnection> open)
{
    public async Task<int> Publish(Adapter adapter,long batch,CancellationToken ct)
    {
        if(batch<=0) throw new ArgumentOutOfRangeException(nameof(batch));
        var plan=Wire.Load<Plan>(adapter.Source,"synthetic");
        await using var snapshot=await FixtureSnapshot.Open(adapter,plan,new SyntheticFile(adapter),FixtureSnapshot.Full,ct);
        var id=plan.Scope;
        var source=id.Source.ToUpperInvariant();
        if(source is not ("ETS" or "EAS" or "NC" or "OA")) throw new InvalidDataException("SRC.Scope");
        using var db=open();
        if(db.Database!="hwjy_g103_ods" || new MySqlConnectionStringBuilder(db.ConnectionString).Server!="127.0.0.1")
            throw new InvalidDataException("SRC.Isolation");
        using var tx=db.BeginTransaction();
        MySqlCommand Query(string sql,params object[] args)
        {
            var q=new MySqlCommand(sql,db,tx);
            object[] values=[source,id.Instance,id.Company,id.Org,batch,..args];
            for(int i=0;i<values.Length;i++) q.Parameters.AddWithValue("@p"+i,values[i]);
            return q;
        }
        const string scope="source=@p0 AND instance=@p1 AND company=@p2 AND org=@p3 AND batch=@p4";
        using(var start=Query("""
            INSERT INTO ods_c02_file(source,instance,company,org,batch,config,total)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6) ON DUPLICATE KEY UPDATE batch=batch
            """,snapshot.Profile.Fingerprint,snapshot.Selected)) await start.ExecuteNonQueryAsync(ct);
        using var existing=Query("SELECT digest FROM ods_c02_file WHERE "+scope+" AND config=@p5 AND total=@p6 FOR UPDATE",
            snapshot.Profile.Fingerprint,snapshot.Selected);
        object value=await existing.ExecuteScalarAsync(ct)??throw new InvalidDataException("SRC.Conflict");
        string hash=snapshot.Profile.Fingerprint;
        int count=0;
        foreach(var table in snapshot.Profile.Objects)
        {
            var (_,expected)=await snapshot.Inspect(table,ct);
            int seen=0;
            await foreach(var slice in snapshot.Read(table,ct))
            {
                foreach(var raw in slice.Rows)
                {
                    seen++; count++;
                    var row=Wire.Parse<Row>(raw);
                    string locator=Digests.Hash(row.Locator);
                    string issue=string.Join(",",snapshot.Review.Issues.Where(x=>x.Key==locator).Select(x=>x.Code).Distinct().Order());
                    hash=Digests.Hash(hash+Digests.Hash(raw)+Digests.Hash(issue));
                    if(value is string) continue;
                    using var put=Query("INSERT INTO ods_c02_raw VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,NULLIF(@p9,''))",
                        count,table.Name,locator,raw,issue);
                    await put.ExecuteNonQueryAsync(ct);
                }
            }
            if(seen!=expected) throw new InvalidDataException("SRC.Count");
        }
        await snapshot.Verify(ct);
        if(count!=snapshot.Selected || (value is string old && old!=hash)) throw new InvalidDataException("SRC.Conflict");
        if(value is DBNull)
        {
            using var publish=Query("UPDATE ods_c02_file SET digest=@p5,published_at=UTC_TIMESTAMP(6) WHERE "+scope+
                " AND published_at IS NULL AND total=(SELECT COUNT(*) FROM ods_c02_raw WHERE "+scope+")",hash);
            if(await publish.ExecuteNonQueryAsync(ct)!=1) throw new InvalidDataException("SRC.Incomplete");
        }
        await tx.CommitAsync(ct);
        return count;
    }
}
