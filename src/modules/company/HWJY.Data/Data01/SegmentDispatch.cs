using HWJY.Collector.Core;
using MySqlConnector;

namespace HWJY.Data.Data01;

// Dedicated full snapshots. Shared Worker composition stays outside this module.
public sealed class SegmentDispatch(LocalData data)
{
    // One-shot synthetic file tasks share int_nd_task discovery and policy with the segmented stream.
    // The trusted adapter registry supplies both the logical organization and the instance.
    public async Task<long?> FileNext(string source,string instance,int company,string org,
        Func<long,CancellationToken,Task<int>> publish,CancellationToken stop)
    {
        if(!data.Runtime.Local || data.Runtime.TargetPrefix!="collect02" ||
           source is not ("ETS" or "NC" or "EAS" or "OA") || !Governance.Valid(org) ||
           !Governance.Valid(instance) || company<=0) throw new Reject("Isolation");
        using var db=new Sql(data.Runtime.Open(data.Settings.Main,"g1_govern"));
        using var owner=db.Lock("collect02-file-"+source);
        var job=db.Read("""
            SELECT t.id,t.fence+1 FROM int_nd_task t
            JOIN int_nd_policy p ON p.org_id=t.org_id AND p.alias_name=t.alias_name AND p.revision=t.policy_revision
            JOIN int_nd_duty d ON d.org_id=t.org_id AND d.actor=t.actor AND d.duty='operate'
            WHERE t.kind='offline' AND t.alias_name=@p0 AND p.instance_name=@p1 AND p.company_id=@p2
              AND t.org_id=@p3 AND p.enabled=1 AND t.period_sec=0
              AND ((t.state='Queued' AND t.due_at<=UTC_TIMESTAMP(6))
                OR (t.state='Running' AND t.heartbeat<UTC_TIMESTAMP(6)-INTERVAL 120 SECOND))
            ORDER BY t.due_at,t.id LIMIT 1
            """,r=>(Id:r.GetInt64(0),Fence:r.GetInt64(1)),source,instance,company,data.Settings.Org).SingleOrDefault();
        if(job.Id==0) return null;
        if(db.Write("""
            UPDATE int_nd_task SET fence=fence+1,state='Running',heartbeat=UTC_TIMESTAMP(6)
            WHERE id=@p0 AND fence=@p1 AND state IN ('Queued','Running')
            """,job.Id,job.Fence-1)!=1) throw new Reject("Busy");
        try
        {
            int n=await publish(job.Id,stop);
            using var ods=data.Ods();
            if(ods.Number("""
                SELECT COUNT(*) FROM ods_c02_file WHERE source=@p0 AND instance=@p1 AND company=@p2 AND org=@p3
                AND batch=@p4 AND total=@p5 AND published_at IS NOT NULL AND digest IS NOT NULL
                """,source,instance,company,org,job.Id,n)!=1) throw new Reject("Unpublished");
            if(db.Write("""
                UPDATE int_nd_task t JOIN int_nd_policy p ON p.alias_name=t.alias_name AND t.policy_revision=p.revision
                SET t.state='Done',t.run_id=t.id,t.last_error=NULL WHERE t.id=@p0 AND t.fence=@p1
                  AND t.state='Running' AND p.enabled=1 AND p.company_id=@p2 AND p.instance_name=@p3
                """,job.Id,job.Fence,company,instance)!=1) throw new Reject("Revoked");
            return job.Id;
        }
        catch(Exception ex)
        {
            db.Write("UPDATE int_nd_task SET state='Failed',last_error=@p0 WHERE id=@p1 AND fence=@p2 AND state='Running'",
                ex.GetType().Name,job.Id,job.Fence);
            throw;
        }
    }

    public async Task<long?> Next(string alias,string config,int revision,
        Func<string,long,ApprovedKeys,Action<Grant>,Action,CancellationToken,Task> execute,CancellationToken stop)
    {
        var env=data.Runtime;
        var p=env.Source(alias);
        long org=data.Settings.Org;
        if(!env.Local || env.TargetPrefix!="collect02" || p.Objects.Length!=40 ||
           p.Strategy!="Segmented" || p.Retries is <0 or >4) throw new Reject("Isolation");
        using var main=new Sql(env.Open(data.Settings.Main,"g1_govern"));
        using var center=new Sql(env.Open(data.Settings.Ods,"g1_center"));
        using var owner=center.Lock("collect02-"+org+"-"+alias);
        var job=main.Read("""
            SELECT t.id,t.cycle,t.fence+1 FROM int_nd_task t
            JOIN int_nd_duty d ON d.org_id=t.org_id AND d.actor=t.actor AND d.duty='operate'
            WHERE t.org_id=@p0 AND t.alias_name=@p1 AND t.kind='segment' AND t.policy_revision=@p2
              AND ((t.state='Queued' AND t.due_at<=UTC_TIMESTAMP(6)) OR
                  (t.state='Running' AND t.heartbeat<UTC_TIMESTAMP(6)-INTERVAL 120 SECOND))
            ORDER BY t.due_at,t.id LIMIT 1
            """,r=>(Id:r.GetInt64(0),Cycle:r.GetInt32(1),Fence:r.GetInt64(2)),org,alias,revision).SingleOrDefault();
        if(job.Id==0) return null;
        var roster=SourcePolicy.Resolve(main,env,p,revision);
        if(main.Write("""
            UPDATE int_nd_task SET state='Running',heartbeat=UTC_TIMESTAMP(6),fence=fence+1
            WHERE id=@p0 AND fence=@p1 AND state IN ('Queued','Running') AND policy_revision=@p2
            """,job.Id,job.Fence-1,revision)!=1) throw new Reject("Busy");
        void Pulse()
        {
            stop.ThrowIfCancellationRequested();
            if(main.Write("""
                UPDATE int_nd_task t JOIN int_nd_setting s ON s.alias_name=t.alias_name
                JOIN int_nd_policy p ON p.alias_name=t.alias_name
                JOIN int_nd_duty d ON d.org_id=t.org_id AND d.actor=t.actor AND d.duty='operate'
                SET t.heartbeat=UTC_TIMESTAMP(6)
                WHERE t.id=@p0 AND t.fence=@p1 AND t.state='Running' AND p.enabled=1 AND s.enabled=1
                  AND p.revision=@p2 AND s.version_no=@p3 AND p.minimum_version<=s.version_no
                  AND p.org_id=@p4 AND p.instance_name=@p5 AND p.company_id=@p6
                  AND s.page_size=@p7 AND s.retries=@p8 AND s.timeout_sec=@p9
                """,job.Id,job.Fence,revision,p.ProfileVersion,org,p.Instance,p.Company,p.Page,p.Retries,p.Timeout)!=1)
                throw new Reject("Revoked");
        }
        try
        {
            Pulse();
            string key=$"nd-{job.Id}-{job.Cycle}";
            long round=center.Number("CALL sp_nd_schedule(@p0,@p1,0)",p.Instance,key);
            using var guard=center.Lock("r1-"+round);
            center.Write("INSERT INTO int_nd_guard VALUES(@p0,CONNECTION_ID()) ON DUPLICATE KEY UPDATE connection_id=CONNECTION_ID()",round);
            void Permit(Grant claim)
            {
                Pulse();
                var c=claim.Leader;
                if(c.Round!=round || center.Write("""
                    INSERT INTO int_nd_permit(round_id,attempt_no,connection_id,org_id,instance_name,company_id,
                        revision,profile_ref,task_key,task_fence,worker_epoch,claim_token)
                    SELECT id,attempt_no,CONNECTION_ID(),@p0,@p1,@p2,@p3,@p4,schedule_key,@p5,CONNECTION_ID(),fencing_token
                    FROM int_run WHERE id=@p6 AND schedule_key=@p7 AND state='Running'
                    AND attempt_no=@p8 AND fencing_token=@p9 AND profile->>'$.ref'=@p4
                    """,org,p.Instance,p.Company,revision,config,job.Fence,round,key,c.Attempt,c.Token)!=1)
                    throw new Reject("Permit");
            }
            for(int n=0;;n++)
            {
                try { await execute(key,round,roster,Permit,Pulse,stop); break; }
                catch(Exception ex) when(n<p.Retries && ex is IOException or TimeoutException or MySqlException {IsTransient:true})
                { await Task.Delay(100*(1<<n),stop); Pulse(); }
            }
            Pulse();
            if(center.Number("SELECT COUNT(*) FROM int_c02_release WHERE batch=@p0 AND task=@p1 AND org=@p2 AND instance=@p3 AND company=@p4 AND revision=@p5",
                round,key,org,p.Instance,p.Company,revision)!=1) throw new Reject("Unpublished");
            if(main.Write("UPDATE int_nd_task SET state='Done',run_id=@p0,last_error=NULL WHERE id=@p1 AND fence=@p2 AND state='Running'",
                round,job.Id,job.Fence)!=1) throw new Reject("Lost");
            return round;
        }
        catch(Exception ex)
        {
            main.Write("UPDATE int_nd_task SET state='Failed',last_error=@p0 WHERE id=@p1 AND fence=@p2 AND state='Running'",
                ex.GetType().Name,job.Id,job.Fence);
            throw;
        }
    }
}
