using System.Text.Json;
using System.Text.RegularExpressions;
using HWJY.Collector.Core;
using HWJY.Data.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace HWJY.Data;

public partial class NandaService
{
    [HttpPost]
    public Task<List<Dataset>> CatalogAsync() => Request((q,_)=>q.Catalog());
    [HttpPost]
    public Task<string> BackfillAsync([FromBody] TaskCommand input) => Request((q,_)=>
        input.Action=="backfill" ? q.Dispatch(input,Key(),false) : throw new ArgumentException());
    [HttpPost]
    public Task<Center> BoardAsync([FromBody] ScopeFilter input) => Request((q,_)=>q.Board(input));
    [HttpPost]
    public Task<EvidencePage> BrowseAsync([FromBody] ScopeFilter input) => Request((q,_)=>q.Browse(input));
    [HttpPost]
    public Task<EvidencePage> ExportAsync([FromBody] ScopeFilter input) => Request((q,_)=>q.Browse(input,true));
    [HttpPost]
    public Task<string> ConfigureAsync([FromBody] ScopeSetting input) => Request((q,_)=>q.Configure(input,Key()));
    [HttpPost]
    public Task<string> DispatchAsync([FromBody] TaskCommand input) => Request((q,_)=>input.Action!="backfill" ? q.Dispatch(input,Key(),false) : throw new ArgumentException());
    [HttpPost]
    public Task<string> ReplayAsync([FromBody] TaskCommand input) => Request((q,_)=>q.Dispatch(input,Key(),true));
    [HttpPost]
    public Task<string> MaintainAsync([FromBody] MapCommand input) => Request((q,_)=>q.Maintain(input,Key(),false,http.HttpContext!.Request.Headers["X-G1-View"].ToString()));
    [HttpPost]
    public Task<string> ApproveAsync([FromBody] MapCommand input) => Request((q,_)=>q.Maintain(input,Key(),true));
    [HttpPost]
    public Task<string> HandleAsync([FromBody] AuditInput input) => Request((_,actor)=>
        input.Action=="handle" ? new MappingService(data,actor).Resolve(input,Key(),true) : throw new ArgumentException());
    [HttpPost]
    public Task<string> ReviewAsync([FromBody] AuditInput input) => Request((_,actor)=>
        input.Action=="review" ? new MappingService(data,actor).Resolve(input,Key(),true) : throw new ArgumentException());
}

internal sealed partial class Queries
{
    private string Commit(string action,string source,object command,Guid request,Func<Sql,SourceProfile,long> apply)
    {
        var digest=Digests.Hash(action+JsonSerializer.Serialize(command));
        return data.Transact(db=>
        {
            var p=Scope(db,action,source);
            if (request==Guid.Empty) throw new ArgumentException();
            db.Number("SELECT version_no FROM int_nd_setting WHERE alias_name=@p0 FOR UPDATE",source);
            Scope(db,action,source);
            var prior=db.Read("SELECT digest,result_id FROM int_nd_command WHERE actor=@p0 AND request_id=@p1 AND org_id=@p2",
                r=>(r.GetString(0),r.GetString(1)),actor.User,request.ToString(),actor.Org);
            if(prior.Count>0) return prior[0].Item1==digest ? prior[0].Item2 : throw new InvalidOperationException("G1.Conflict");
            var id=apply(db,p).ToString();
            db.Write("INSERT INTO int_nd_command VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,UTC_TIMESTAMP(6))",
                actor.User,request.ToString(),digest,actor.Org,action,source,id);
            return id;
        });
    }

    internal string Configure(ScopeSetting s,Guid request)
    {
        if (request==Guid.Empty || s.Page is <1 or >500 || s.Timeout is <1 or >30 || s.Retries is <0 or >4) throw new ArgumentException();
        if(s.Policy is {} edit)
        {
            using var main=data.Main();
            var profile=Scope(main,"configure",s.Source);
            SourcePolicy.Validate(data.Runtime,profile,edit);
            if(main.Number("SELECT COUNT(*) FROM int_nd_command WHERE actor=@p0 AND request_id=@p1 AND org_id=@p2",
                actor.User,request.ToString(),actor.Org)==0)
            {
                if(main.Number("""
                    SELECT COUNT(*) FROM int_nd_policy p JOIN int_nd_setting s USING(alias_name)
                     WHERE p.alias_name=@p0 AND p.revision=@p1 AND s.version_no=@p2
                    """,s.Source,edit.Revision,s.Version)!=1) throw new InvalidOperationException("G1.Stale");
                using var ods=new Sql(data.Runtime.Open(data.Settings.Ods,"g1_center"));
                SourcePolicy.Fence(ods,profile,actor.Org,checked(edit.Revision+1));
            }
        }
        return Commit("configure",s.Source,s,request,(db,p)=>
        {
            if(db.Write("""
                UPDATE int_nd_setting SET enabled=@p1,page_size=@p2,timeout_sec=@p3,retries=@p4,version_no=version_no+1
                WHERE alias_name=@p0 AND version_no=@p5 AND (@p6 OR NOT EXISTS
                 (SELECT 1 FROM int_nd_task WHERE alias_name=@p0 AND state IN ('Running','Cancelling')))
                """,p.Alias,s.Enabled,s.Page,s.Timeout,s.Retries,s.Version,s.Policy!=null)!=1) throw new InvalidOperationException("G1.Stale");
            if(s.Policy!=null) SourcePolicy.Amend(db,data.Runtime,p,actor.User,s.Policy,s.Version+1);
            return s.Version+1;
        });
    }

    internal string Dispatch(TaskCommand input,Guid request,bool replay) => Commit(replay?"replay":input.Action=="backfill"?"backfill":"dispatch",input.Source,input,request,(db,p)=>
    {
        var id=Guard.OptionalId(input.Id);
        if (input.Range is { } range && (input.Action!="backfill" || p.Objects.Any(o=>o.Budget!=null) || !p.Objects.Any(o=>o.Name==range.Table && o.Budget==null)
            || Guard.Id(range.First)>Guard.Id(range.Last))) throw new ArgumentException();
        if(replay && (input.Action!="replay" || !id.HasValue || db.Number("""
            SELECT COUNT(*) FROM std_projection_applied WHERE projector_id=@p0 AND scope_version_id=@p1 AND subject_key='FULL' AND visible=1
            """,p.Alias,id)!=1)) throw new UnauthorizedAccessException();
        // Commit serializes every operator transition on the setting row. Use a
        // locking read here too, so a waiter never checks an earlier snapshot.
        long PeriodOwner(int seconds) => db.Number("""
            SELECT id FROM int_nd_task WHERE org_id=@p0 AND alias_name=@p1 AND kind='periodic'
              AND period_sec=@p2 AND state IN ('Queued','Running','Paused','Cancelling') LIMIT 1 FOR UPDATE
            """,actor.Org,p.Alias,seconds);
        if(replay || input.Action is "full" or "backfill" or "periodic")
        {
            if(input.Action=="periodic" ? input.Seconds is <30 or >86400 : input.Seconds!=0) throw new ArgumentException();
            if(!replay && id!=null) throw new ArgumentException();
            if(db.Number("SELECT enabled FROM int_nd_setting WHERE alias_name=@p0",p.Alias)!=1) throw new InvalidOperationException("G1.Stale");
            if (input.Action=="periodic")
            {
                long existing=PeriodOwner(input.Seconds);
                if (existing>0) return existing;
            }
            db.Write("""
                INSERT INTO int_nd_task(org_id,alias_name,kind,run_id,state,period_sec,due_at,actor,selection,policy_revision)
                VALUES(@p0,@p1,@p2,@p3,'Queued',@p4,UTC_TIMESTAMP(6),@p5,@p6,@p7)
                """,actor.Org,p.Alias,input.Action,id,input.Seconds,actor.User,input.Range==null?null:JsonSerializer.Serialize(input.Range),SourcePolicy.Revision(db,p,actor.Org));
            return db.Number("SELECT LAST_INSERT_ID()");
        }
        var (from,to)=input.Action switch
        {
            "pause"=>("Queued","Paused"),"resume"=>("Paused","Queued"),"retry"=>("Failed","Queued"),
            "cancel"=>("Queued,Paused,Failed,Running","Cancelled"),_=>throw new ArgumentException()
        };
        if(to=="Queued")
        {
            var period=db.Number("""
                SELECT period_sec FROM int_nd_task WHERE org_id=@p0 AND alias_name=@p1 AND id=@p2
                  AND kind='periodic' FOR UPDATE
                """,actor.Org,p.Alias,id);
            if(period>0 && PeriodOwner(checked((int)period)) is var owner && owner!=0 && owner!=id)
                throw new InvalidOperationException("G1.Conflict");
            if(db.Number("SELECT enabled FROM int_nd_setting WHERE alias_name=@p0 FOR UPDATE",p.Alias)!=1)
                throw new InvalidOperationException("G1.Stale");
        }
        if(db.Write("""
            UPDATE int_nd_task SET state=IF(state='Running','Cancelling',@p3),due_at=UTC_TIMESTAMP(6),last_error=NULL
            WHERE org_id=@p0 AND alias_name=@p1 AND id=@p2 AND FIND_IN_SET(state,@p4)>0
              AND (@p3<>'Queued' OR policy_revision=(SELECT revision FROM int_nd_policy WHERE alias_name=@p1 AND enabled=1))
            """,actor.Org,p.Alias,id,to,from)!=1) throw new InvalidOperationException("G1.Stale");
        return id!.Value;
    });

    internal string Maintain(MapCommand input,Guid request,bool approve,string? view=null) => Commit(approve?"approve":"maintain",input.Source,input,request,(db,p)=>
    {
        var obj=p.Objects.SingleOrDefault(x=>x.Name==input.Table && x.Name is "Company" or "Product" or "Distributer" or "User" or "Point" or "t_activity_user")
            ?? throw new UnauthorizedAccessException();
        var id=Guard.Id(input.Id);
        var round=Guard.Id(input.Round);
        if(db.Number("SELECT COUNT(*) FROM v_nd_fact f JOIN std_projection_applied a ON f.scope_version_id=a.scope_version_id AND a.visible=1 AND a.subject_key='FULL' AND a.projector_id=@p4 WHERE f.org_id=@p0 AND f.object_id=@p1 AND f.row_id=@p2 AND f.scope_version_id=@p3",
            actor.Org,obj.Id,id,round,p.Alias)!=1) throw new UnauthorizedAccessException();
        if(!Regex.IsMatch(input.Basis??"","^[A-Za-z0-9_-]{3,80}$") ||
            input.Target!=null && (!input.Target.StartsWith(data.Runtime.TargetPrefix,StringComparison.Ordinal) || !Regex.IsMatch(input.Target,"^[A-Z0-9_-]{1,40}$") || input.Target.Length==data.Runtime.TargetPrefix.Length)) throw new ArgumentException();
        if(input.Decision is "withdraw" or "reject")
        {
            var application=Guard.Id(input.Application);
            if(approve!=(input.Decision=="reject") || db.Write("""
                UPDATE mdm_nd_link SET disposition=@p0,reviewer=IF(@p1,@p2,NULL)
                WHERE id=@p3 AND slot=0 AND org_id=@p4 AND object_id=@p5 AND row_id=@p6 AND source_round=@p7
                AND IF(@p1,creator<>@p2,creator=@p2) AND basis=@p8 AND target_code<=>@p9
                """,input.Decision,approve,actor.User,application,actor.Org,obj.Id,id,round,input.Basis,input.Target)!=1)
                throw new InvalidOperationException("G1.Stale");
            return application;
        }
        if(input.Decision!=null) throw new ArgumentException();
        if(!approve)
        {
            Scope(db,"browse",input.Source);
            var latest=db.Number("""
                SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p0 AND visible=1
                AND subject_key='FULL' ORDER BY publish_seq DESC LIMIT 1 FOR UPDATE
                """,p.Alias);
            var observation=db.Number("""
                SELECT observation_id FROM v_nd_fact WHERE org_id=@p0 AND object_id=@p1 AND row_id=@p2
                AND scope_version_id=@p3 AND change_kind NOT IN ('DeletedFlag','Cancelled')
                """,actor.Org,obj.Id,id,round);
            if(latest!=round || observation<=0 || view!=$"{ViewRevision(db,p,obj.Id,round)}.{observation}")
                throw new InvalidOperationException("G1.Stale");
            if(input.Target==null && db.Number("SELECT COUNT(*) FROM mdm_nd_link WHERE org_id=@p0 AND object_id=@p1 AND row_id=@p2 AND slot=1 AND target_code IS NOT NULL",actor.Org,obj.Id,id)==0)
                throw new InvalidOperationException("G1.Stale");
            db.Write("""
                INSERT INTO mdm_nd_link(org_id,object_id,row_id,target_code,basis,creator,requested_at,source_round)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,UTC_TIMESTAMP(6),@p6)
                """,actor.Org,obj.Id,id,input.Target,input.Basis,actor.User,round);
            return db.Number("SELECT LAST_INSERT_ID()");
        }
        var pending=db.Number("""
            SELECT id FROM mdm_nd_link WHERE org_id=@p0 AND object_id=@p1 AND row_id=@p2 AND slot=0 AND creator<>@p3
             AND source_round=@p4 AND target_code<=>@p5 AND basis=@p6 FOR UPDATE
            """,actor.Org,obj.Id,id,actor.User,round,input.Target,input.Basis);
        if(pending==0 || pending!=Guard.Id(input.Application) || db.Number("SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p0 AND visible=1 ORDER BY publish_seq DESC LIMIT 1",p.Alias)!=round) throw new InvalidOperationException("G1.Stale");
        var at=db.Read("SELECT UTC_TIMESTAMP(6)",r=>r.GetDateTime(0)).Single();
        db.Write("UPDATE mdm_nd_link SET valid_to=@p3 WHERE org_id=@p0 AND object_id=@p1 AND row_id=@p2 AND slot=1",actor.Org,obj.Id,id,at);
        db.Write("UPDATE mdm_nd_link SET valid_from=@p0,reviewer=@p1 WHERE id=@p2 AND slot=0",at,actor.User,pending);
        db.Write("INSERT INTO mdm_nd_effect(application) VALUES(@p0)",pending);
        return db.Number("SELECT LAST_INSERT_ID()");
    });
}
