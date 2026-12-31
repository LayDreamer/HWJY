using HWJY.Data.Contracts;
using Microsoft.Extensions.DependencyInjection;
using static HWJY.Data.Data01.Governance;
using Scope = HWJY.Data.Contracts.Data01.Scope;

namespace HWJY.Data.Data01;

public static class BatchRegistration
{
    // The caller must resolve an authenticated, server-side scope on each request.
    public static IServiceCollection AddCollect02(this IServiceCollection services,Func<IServiceProvider,Scope> current)
    {
        services.AddScoped<SegmentDispatch>();
        services.AddScoped(sp=>new BatchFeed(sp.GetRequiredService<LocalData>(),current(sp)));
        services.AddScoped<IBatchFeed>(sp=>sp.GetRequiredService<BatchFeed>());
        return services;
    }
}

public sealed partial class BatchFeed
{
    // Existing D01 already owns mapping, unit conversion and historical effective dates.
    // Pin the visible D01 ticket and never fall back to a different producer.
    private Header ProductHeader(Sql db,FeedKey k,long revision)
    {
        var h=db.Read("""
            SELECT inputs->>'$.declared',result_ref,applied_at FROM std_projection_applied
            WHERE projector_id='D01' AND visible=1 AND projector_version=1 AND subject_key='FULL'
              AND scope_version_id=@p5 AND mapping_version=@p8 AND inputs->>'$.tenant'=@p0
              AND inputs->>'$.org'=@p1 AND inputs->>'$.version'=CONCAT('G1-',@p5)
              AND result_ref=inputs->>'$.digest' FOR SHARE
            """,r=>new Header(int.Parse(r.GetString(0)),r.GetString(1),r.GetDateTime(2)),[..Key(k),revision])
            .SingleOrDefault()??throw new Reject("Unpublished");
        Need(h.Total>0 && h.Digest.Length==64,"Ticket");
        return h;
    }
    private FeedProgress ProductStep(FeedKey k,CancellationToken ct)=>data.Transact(db=>{
        Authorize(db,k,"run");
        long rev=db.Read("SELECT revision FROM mdm_d01_scope WHERE tenant=@p0 AND org=@p1 FOR UPDATE",
            r=>r.GetInt64(0),scope.Tenant,scope.Org).SingleOrDefault(-1);
        Need(rev>=0,"Forbidden");
        var h=ProductHeader(db,k,rev);
        var state=Get(db,k,"run",h,true);
        if(state.Progress.Complete) return state.Progress;
        int offset=state.Progress.Governed;
        // observation_no is one-based, unique within this tenant/org/batch/revision.
        int n=db.Write("""
            INSERT INTO std_c02_line(job,seq,obj,pk,native_key,raw_hash,code,standard_id,mapping,reason,fields_json)
            SELECT @p8,observation_no,'Product',observation_no,input_line->>'$.fields.sourceKey',
              SHA2(CAST(input_line AS CHAR),256),input_line->>'$.code',standard_id,map_version,
              COALESCE(reason,CASE WHEN standard_id IS NULL OR map_version IS NULL THEN 'MissingMapping'
                WHEN unit_version IS NULL OR output_line->>'$.standardUnit' IS NULL
                OR JSON_TYPE(output_line->'$.quantity') NOT IN ('INTEGER','DOUBLE','DECIMAL')
                OR output_line->'$.quantity' IS NULL THEN 'MissingUnit' END),
              JSON_OBJECT('objectId',input_line->>'$.fields.sourceObject','rowId',row_key,
                'unitVersion',CAST(unit_version AS CHAR),'unit',output_line->>'$.standardUnit',
                'quantity',output_line->>'$.quantity')
            FROM std_d01_fact
            WHERE tenant=@p0 AND org=@p1 AND instance=@p4 AND batch=@p5 AND revision=@p9
              AND source='Nanda' AND object_type='Product' AND input_line->>'$.fields.company'=CAST(@p2 AS CHAR)
              AND original_version=CONCAT('G1-',batch) AND observation_no>@p10 AND observation_no<=@p11
            ORDER BY observation_no LIMIT 200
            """,[..Key(k),state.Id,rev,offset,Math.Min(offset+200,h.Total)]);
        Need(n==Math.Min(200,h.Total-offset),"Incomplete");
        ct.ThrowIfCancellationRequested();
        int done=offset+n;
        if(done==h.Total)
            Need(db.Number("""
                SELECT COUNT(*) FROM std_d01_fact WHERE tenant=@p0 AND org=@p1 AND batch=@p5 AND revision=@p8
                """,[..Key(k),rev])==done,"CountDrift");
        db.Write("UPDATE std_c02_batch SET done=@p1,complete=@p2 WHERE id=@p0",state.Id,done,done==h.Total);
        return state.Progress with { Governed=done,Complete=done==h.Total };
    });
}
