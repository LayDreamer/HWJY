using HWJY.Collector.Core;
using HWJY.Data.Contracts;

namespace HWJY.Data;

internal sealed partial class Queries
{
    internal SourceProfile Scope(Sql db,string action,string source)
    {
        if (!data.Extended || !data.Managed(source)) throw new UnauthorizedAccessException();
        var profile=data.Settings.Sources.Single(p=>p.Alias==source);
        actor.Dataset(db,data.Settings.Org,action,profile);
        return profile;
    }

    internal Center Board(ScopeFilter filter)
    {
        using var main=data.Main();
        var p=Scope(main,"board",filter.Source);
        Guard.Page(filter.Page,filter.Size);
        int offset=(filter.Page-1)*filter.Size;
        var revision=main.Number("SELECT revision FROM int_nd_policy WHERE alias_name=@p0",p.Alias);
        var settings=main.Read("""
            SELECT version_no,enabled,page_size,timeout_sec,retries FROM int_nd_setting WHERE alias_name=@p0
            """,r=>new ScopeSetting(p.Alias,r.GetInt32(0),r.GetBoolean(1),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4)),p.Alias).Single();
        using var ods=data.Ods();
        var info=ods.Read("""
            SELECT s.id,s.schema_digest,r.row_count,r.changed,r.round_id,r.published_at,
             (SELECT SUM(b.row_count) FROM ods_batch b WHERE b.run_id=r.id AND b.attempt_no=r.attempt_no)
            FROM int_source_object s JOIN int_checkpoint c ON c.source_object_id=s.id AND c.scope_key=s.scope_key
            LEFT JOIN int_run r ON r.id=c.scope_version_id AND r.state='Published'
            WHERE s.source_instance_id=@p0 AND s.scope_key=@p1 ORDER BY s.id
            """,r=>{
                var obj=p.Objects.Single(x=>x.Id==r.GetInt64(0));
                return new ObjectInfo(obj.Name,obj.Scope,string.Join(", ",obj.Fields.Select(k=>k+" "+obj.Columns![k][0]+
                    (obj.Columns[k][1]=="YES"?"?":""))),r.GetString(1),r.IsDBNull(2)?0:r.GetInt32(2),r.IsDBNull(6)?0:r.GetInt32(6),
                    r.IsDBNull(3)?0:r.GetInt32(3),Sql.Optional(r,4),Sql.Utc(r,5));
            },p.Instance,p.Company.ToString());
        if(info.Count!=p.Objects.Length) throw new UnauthorizedAccessException();
        var tasks=main.Read("""
            SELECT id,kind,state,run_id,period_sec,cycle,heartbeat,last_error,due_at FROM int_nd_task
            WHERE org_id=@p0 AND alias_name=@p1 ORDER BY id DESC LIMIT @p2 OFFSET @p3
            """,r=>new TaskState(r.GetInt64(0).ToString(),r.GetString(1),r.GetString(2),Sql.Optional(r,3),r.GetInt32(4),
                r.GetInt32(5),Sql.Utc(r,6),Sql.Optional(r,7),Sql.Utc(r,8)!),actor.Org,p.Alias,filter.Size,offset);
        var total=(int)main.Number("SELECT COUNT(*) FROM int_nd_task WHERE org_id=@p0 AND alias_name=@p1",actor.Org,p.Alias);
        var ids=string.Join(',',p.Objects.Select(o=>o.Id));
        var links=main.Read($"""
            SELECT id,object_id,row_id,target_code,basis,valid_from,valid_to,creator,reviewer,source_round,disposition,(SELECT revision FROM mdm_nd_effect WHERE application=mdm_nd_link.id)
            FROM mdm_nd_link WHERE org_id=@p0 AND object_id IN ({ids}) AND source_round IN (SELECT scope_version_id FROM std_projection_applied WHERE visible=1) ORDER BY id DESC LIMIT @p1 OFFSET @p2
            """,r=>new LinkInfo(r.GetInt64(0).ToString(),p.Objects.Single(x=>x.Id==r.GetInt64(1)).Name,r.GetInt64(2).ToString(),
            Sql.Optional(r,3),r.GetString(4),Sql.Utc(r,5),Sql.Utc(r,6),r.GetInt64(7).ToString(),Sql.Optional(r,8),r.GetInt64(9).ToString(),Sql.Optional(r,10),Sql.Optional(r,11)),actor.Org,filter.Size,offset);
        var linkTotal=(int)main.Number($"SELECT COUNT(*) FROM mdm_nd_link WHERE org_id=@p0 AND object_id IN ({ids}) AND source_round IN (SELECT scope_version_id FROM std_projection_applied WHERE visible=1)",actor.Org);
        var round=info[0].Round;
        var counts=main.Read("""
            SELECT COUNT(*),COUNT(q.id),COALESCE(SUM(q.state<>'Reviewed'),0) FROM v_nd_fact f
            LEFT JOIN dq_issue q ON q.detected_scope_version_id=f.input_id AND q.observation_id=f.observation_id
            WHERE f.org_id=@p0 AND f.scope_version_id=@p1
            """,r=>(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2)),actor.Org,round).Single();
        var backlog=ods.Number("SELECT COUNT(*) FROM int_projection_work WHERE projector_id=@p0 AND state IN ('Pending','Running')",p.Alias);
        var failed=main.Number("SELECT COUNT(*) FROM int_nd_task WHERE org_id=@p0 AND alias_name=@p1 AND state='Failed'",actor.Org,p.Alias);
        var pulse=main.Read("SELECT expires_at FROM pub_worker_lease WHERE resource_key='sandbox'",r=>Sql.Utc(r,0)).SingleOrDefault();
        var duty=main.Read("SELECT duty FROM int_nd_duty WHERE actor=@p0 AND org_id=@p1",r=>r.GetString(0),actor.User,actor.Org).SingleOrDefault()??"read";
        var plans=main.Read("SELECT object_id,result,profile_version FROM int_nd_plan WHERE alias_name=@p0 ORDER BY object_id",
            r=>p.Objects.Single(o=>o.Id==r.GetInt64(0)).Name+" V"+r.GetInt32(2)+" "+r.GetString(1),p.Alias);
        var audit=main.Read("SELECT action_name,actor FROM int_nd_command WHERE org_id=@p0 AND alias_name=@p1 ORDER BY at_utc DESC LIMIT 10",
            r=>r.GetString(0)+" · "+r.GetInt64(1),actor.Org,p.Alias);
        audit.AddRange(main.Read("SELECT revision,enabled FROM int_nd_policy_log WHERE alias_name=@p0 ORDER BY revision DESC LIMIT 5",
            r=>$"授权 V{r.GetInt32(0)} · {(r.GetBoolean(1)?"启用":"撤销")}",p.Alias));
        var policy=main.Read("SELECT revision,enabled FROM int_nd_policy WHERE alias_name=@p0",
            r=>new PolicyInfo(r.GetInt32(0),r.GetBoolean(1),duty,data.Runtime.Budget.Export,
                p.Objects.Where(SourcePolicy.Listed).Select(o=>o.Name).ToList(),audit,plans),p.Alias).Single();
        // Supervisor liveness is not proof of an agent. Only report an active, unexpired ODS lease.
        var lease=ods.Read("""
            SELECT MAX(c.lease_until),MAX(c.lease_until>UTC_TIMESTAMP(6))
            FROM int_checkpoint c JOIN int_source_object s ON s.id=c.source_object_id AND s.scope_key=c.scope_key
            WHERE s.source_instance_id=@p0 AND s.scope_key=@p1 AND c.holder_id IS NOT NULL
            """,r=>(Until:Sql.Utc(r,0),Active:!r.IsDBNull(1)&&r.GetBoolean(1)),p.Instance,p.Company.ToString()).Single();
        var timing=main.Read("""
            SELECT MIN(IF(state='Queued',due_at,NULL)),MAX(heartbeat)
            FROM int_nd_task WHERE org_id=@p0 AND alias_name=@p1
            """,r=>(Next:Sql.Utc(r,0),Last:Sql.Utc(r,1)),actor.Org,p.Alias).Single();
        var probe=main.Read("""
            SELECT MIN(checked_at), COUNT(*),
               SUM(profile_version<>@p1 OR result NOT LIKE CONCAT('R',@p2,' %')),
               SUM(result LIKE '% Disabled %'),MIN(checked_at)>=UTC_TIMESTAMP(6)-INTERVAL 60 SECOND
              FROM int_nd_plan WHERE alias_name=@p0
            """,r=>(At:Sql.Utc(r,0),Count:r.GetInt32(1),Stale:!r.IsDBNull(2)&&r.GetInt32(2)>0,
                Failed:!r.IsDBNull(3)&&r.GetInt32(3)>0,Fresh:!r.IsDBNull(4)&&r.GetBoolean(4)),
                p.Alias,settings.Version,revision).Single();
        var beat=ProbeContract.ReadBeat(data.Runtime,p);
        Center Summarize(Center value) => !policy.Enabled ? value : value with
        {
            AgentState=beat.State,AgentHeartbeat=beat.At,CheckedAt=probe.At,
            Preflight=!settings.Enabled?"Paused":probe.Count!=p.Objects.Length?"Missing":probe.Stale?"Version":
                probe.Failed?"Failed":probe.Fresh?"Verified":"Expired",
            Collector=lease.Active?"Running":lease.Until!=null?"Expired":"Unknown",
            LeaseUntil=lease.Until,NextDue=settings.Enabled?timing.Next:null,LastActivity=timing.Last
        };
        var runs=policy.Enabled && main.Number("SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0 AND visible=1",p.Alias)>0
            ? RunPage(ods,p.Alias,filter.Page,filter.Size,(int)main.Number("SELECT minimum_version FROM int_nd_policy WHERE alias_name=@p0",p.Alias))
            : null;
        if(runs is {Items.Count:>0})
        {
            // IDs originate in the authorized, version-filtered page. Never accept a run id from the client.
            var runIds=string.Join(',',runs.Items.Select(item=>Guard.Id(item.Id)));
            var batches=ods.Read($"""
                SELECT run_id,attempt_no,batch_seq,row_count,content_digest,state,staged_at FROM (
                  SELECT run_id,attempt_no,batch_seq,row_count,content_digest,state,staged_at,ROW_NUMBER() OVER(PARTITION BY run_id ORDER BY attempt_no DESC,batch_seq DESC) AS rn
                  FROM ods_batch b WHERE run_id IN ({runIds})
                ) ranked WHERE rn<=10 ORDER BY run_id,rn
                """,r=>(Id:r.GetInt64(0).ToString(),Batch:new BatchInfo(r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),
                    r.GetString(4),r.GetString(5),Sql.Utc(r,6)!))).ToLookup(x=>x.Id,x=>x.Batch);
            runs=runs with {Items=runs.Items.Select(item=>item with {RecentBatches=batches[item.Id].ToList()}).ToList()};
        }
        Scope(main,"board",p.Alias);
        if(revision!=policy.Revision) throw new InvalidOperationException("G1.Stale");
        if(runs==null)
        {
            links.Clear();linkTotal=0;
            info=info.Select(o=>o with{Rows=0,Staged=0,Changed=0,Round=null,Published=null}).ToList();
            return Summarize(new(p.Instance,p.Company.ToString(),settings,info,policy.Enabled?new(total,tasks):new(0,[]),new(0,[]),new(0,[]),0,0,policy.Enabled?(int)failed:0,0,0,pulse,policy));
        }
        return Summarize(new(p.Instance,p.Company.ToString(),settings,info,new(total,tasks),runs,
            new(linkTotal,links),counts.Item3,(int)backlog,(int)failed,counts.Item1,counts.Item2,pulse,policy));
    }

    private string ViewRevision(Sql db,SourceProfile p,long oid,long round)
    {
        var epoch=SourcePolicy.Revision(db,p,actor.Org);
        var effect=db.Number("SELECT COALESCE(MAX(e.revision),0) FROM mdm_nd_effect e JOIN mdm_nd_link l ON l.id=e.application WHERE l.org_id=@p0 AND l.object_id=@p1",actor.Org,oid);
        var rebuild=db.Number("SELECT COUNT(*) FROM int_nd_command WHERE org_id=@p0 AND alias_name=@p1 AND action_name='rebuild'",actor.Org,p.Alias);
        var setting=db.Number("SELECT version_no FROM int_nd_setting WHERE alias_name=@p0",p.Alias);
        return Digests.Hash(System.Text.Json.JsonSerializer.Serialize(new {actor.User,actor.Subject,actor.Org,
            p.Instance,p.Company,p.Alias,oid,round,epoch,effect,rebuild,setting}));
    }

    internal EvidencePage Browse(ScopeFilter filter,bool export=false)
    {
        using var db=data.Main();
        var p=Scope(db,export?"export":"browse",filter.Source);
        if(export) Scope(db,"browse",p.Alias);
        var obj=p.Objects.SingleOrDefault(o=>o.Name==filter.Table) ?? throw new UnauthorizedAccessException();
        Guard.Page(filter.Page,filter.Size);
        Guard.Text(filter.Keyword,100);
        var requested=Guard.OptionalId(filter.Round);
        var round=db.Number("""
            SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p0 AND visible=1 AND subject_key='FULL'
             AND (@p1 IS NULL OR scope_version_id=@p1) ORDER BY publish_seq DESC LIMIT 1
            """,p.Alias,requested);
        if(round==0) throw new InvalidOperationException("G1.Missing");
        string Stamp()
        {
            var revision=ViewRevision(db,p,obj.Id,round);
            var issues=db.Number("""
                SELECT COALESCE(SUM((q.handled_at IS NOT NULL)+(q.resolved_at IS NOT NULL)),0)
                FROM dq_issue q JOIN std_nd_slice s ON s.input_id=q.detected_scope_version_id AND s.object_id=q.source_object_id
                WHERE s.org_id=@p0 AND s.object_id=@p1 AND s.scope_version_id=@p2
                """,actor.Org,obj.Id,round);
            return revision+"."+Digests.Hash(System.Text.Json.JsonSerializer.Serialize(new {
                filter.Keyword,filter.Field,filter.Exceptions,filter.Historical,issues }));
        }
        var stamp=Stamp();
        var field=filter.Field;
        if(!string.IsNullOrEmpty(field) && (!obj.Fields.Contains(field) || field is "mock_scope" or "roster")) throw new ArgumentException();
        var keyword=filter.Keyword;
        var exact=!string.IsNullOrEmpty(field);
        if(exact && SandboxProjection.Protected(field!) && keyword!=null && !keyword.StartsWith("标识-")) keyword=SandboxProjection.Mask(keyword);
        var where="""
             FROM v_nd_fact f
             LEFT JOIN std_nd_rebuild b ON b.org_id=f.org_id AND b.object_id=f.object_id
              AND b.scope_version_id=f.scope_version_id AND b.row_id=f.row_id AND @p6=0
             WHERE f.org_id=@p0 AND f.scope_version_id=@p1 AND f.object_id=@p2
             AND (@p3='' OR IF(@p4='',LOCATE(BINARY @p3,BINARY CAST(COALESCE(b.payload->'$.fields',f.fields_json) AS CHAR))>0,
                BINARY JSON_UNQUOTE(JSON_EXTRACT(COALESCE(b.payload->'$.fields',f.fields_json),CONCAT('$.',IF(@p4='','id',@p4))))=BINARY @p3))
             AND (@p5=0 OR COALESCE(b.payload->>'$.note',f.review_note)<>'')
            """;

        object[] args=[actor.Org,round,obj.Id,keyword??"",field??"",filter.Exceptions,filter.Historical];
        var total=(int)db.Number("SELECT COUNT(*) "+where,args);
        if(export && total>data.Runtime.Budget.Export) throw new InvalidOperationException("G1.Budget");
        var rows=db.Read("""
            SELECT f.row_id,f.observation_id,f.fields_json,f.review_note,
             (SELECT l.target_code FROM mdm_nd_link l WHERE l.org_id=f.org_id AND l.object_id=f.object_id AND l.row_id=f.row_id
                AND IF(@p6,l.valid_from<=a.applied_at AND (l.valid_to IS NULL OR l.valid_to>a.applied_at),l.valid_from IS NOT NULL AND l.valid_to IS NULL)
                ORDER BY l.valid_from DESC LIMIT 1),q.id,q.state,f.observed_at,f.change_kind,f.mapping_version,
             (SELECT e.revision FROM mdm_nd_link l JOIN mdm_nd_effect e ON e.application=l.id
              WHERE l.org_id=f.org_id AND l.object_id=f.object_id AND l.row_id=f.row_id
              AND IF(@p6,l.valid_from<=a.applied_at AND (l.valid_to IS NULL OR l.valid_to>a.applied_at),l.slot=1)
              ORDER BY e.revision DESC LIMIT 1),f.rebuilt_target
            FROM (
            """+" SELECT f.org_id,f.scope_version_id,f.object_id,f.row_id,f.observation_id,f.input_id,f.change_kind,COALESCE(b.payload->'$.fields',f.fields_json) fields_json,COALESCE(b.payload->>'$.note',f.review_note) review_note,b.mapping_version,b.target_code rebuilt_target,f.observed_at "+where+"""
             ORDER BY f.row_id LIMIT @p7 OFFSET @p8) f
             JOIN std_projection_applied a ON a.scope_version_id=f.scope_version_id AND a.projector_id=@p9 AND a.visible=1 AND a.subject_key='FULL'
             LEFT JOIN dq_issue q ON q.detected_scope_version_id=f.input_id AND q.observation_id=f.observation_id AND q.source_object_id=f.object_id
             ORDER BY f.row_id
            """,r=>new Fact(r.GetInt64(0).ToString(),r.GetInt64(1).ToString(),r.GetString(2),r.GetString(3),Sql.Optional(r,4),
                Sql.Optional(r,5),Sql.Optional(r,6),Sql.Utc(r,7)!,r.GetString(8),Sql.Optional(r,9),Sql.Optional(r,10),Sql.Optional(r,11)),[..args,filter.Size,(filter.Page-1)*filter.Size,p.Alias]);
        string? summary=null;
        if(obj.Name=="SheetDetail") summary="码行观察数 "+total+"，各单据单位与状态未统一，不折算出库数量。";
        Scope(db,export?"export":"browse",filter.Source);
        if(export) Scope(db,"browse",p.Alias);
        if(db.Number("SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0 AND scope_version_id=@p1 AND visible=1 AND subject_key='FULL'",p.Alias,round)!=1 || stamp!=Stamp()) throw new InvalidOperationException("G1.Stale");
        return new(round.ToString(),total,rows,summary,stamp);
    }

    internal List<Dataset> Catalog()
    {
        using var db=data.Main();
        List<Dataset> result=[];
        foreach(var p in data.Settings.Sources.Where(x=>data.Managed(x.Alias)))
        {
            try { Scope(db,"catalog",p.Alias); Scope(db,"board",p.Alias); }
            catch(UnauthorizedAccessException) { continue; }
            var current=db.Number("""
                SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p0 AND visible=1 AND subject_key='FULL'
                ORDER BY publish_seq DESC LIMIT 1
                """,p.Alias);
            result.Add(new(p.Alias,p.Company.ToString(),p.Instance,data.Runtime.Group(p),current.ToString(),data.Runtime.TargetPrefix,data.Runtime.Family(p)));
        }
        return result.Count>0 ? result : throw new UnauthorizedAccessException();
    }
}
