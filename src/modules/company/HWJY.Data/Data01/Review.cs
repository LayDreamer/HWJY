using System.Text.Json;
using HWJY.Data.Contracts.Data01;
namespace HWJY.Data.Data01;

public sealed partial class Governance
{
    private static void Observe(Sql db,Scope s,Batch b,Line line,long fact,int n,string? reason)
    {
        var prefix="D01/"+Hash(Encode(new[]{s.Tenant,s.Org,b.Source,b.Instance,b.Type,line.Row,line.Key}))+"/";
        if(reason==null)
        {
            db.Write("""
                UPDATE dq_d01_case c JOIN dq_issue i ON i.id=c.issue_id
                JOIN std_d01_fact old ON old.id=c.latest_fact SET c.tested_fact=@p1
                WHERE i.issue_key LIKE CONCAT(@p0,'%') AND old.published_at<=@p2 AND i.state<>'Closed'
                """,prefix,fact,b.Published);
            return;
        }
        db.Write("""
            INSERT INTO dq_issue(issue_key,reason_code,detected_scope_version_id,observation_id,source_object_id,details)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5) ON DUPLICATE KEY UPDATE id=LAST_INSERT_ID(id)
            """,prefix+reason,reason,b.Id,n,b.Id,b.Type);
        var issue=db.Number("SELECT LAST_INSERT_ID()");
        db.Write("UPDATE std_d01_fact SET issue_id=@p0 WHERE id=@p1",issue,fact);
        db.Write("""
            INSERT INTO dq_d01_case(issue_id,tenant,org,first_fact,latest_fact,severity)
            VALUES(@p0,@p1,@p2,@p3,@p3,@p4) ON DUPLICATE KEY UPDATE issue_id=issue_id
            """,issue,s.Tenant,s.Org,fact,reason is "WrongOrg" or "CodeDrift" or "ResultMismatch"?"P1":"P2");
        db.Write("""
            UPDATE dq_d01_case c JOIN dq_issue i ON i.id=c.issue_id
            JOIN std_d01_fact old ON old.id=COALESCE(c.tested_fact,c.latest_fact)
            SET c.latest_fact=@p0,c.tested_fact=NULL,i.state=IF(i.state='Closed','Reopened',i.state)
            WHERE c.issue_id=@p1 AND old.published_at<=@p2
            """,fact,issue,b.Published);
    }

    private static void Handle(Sql db,Scope s,Change c)
    {
        var item=db.Read("""
            SELECT i.state,c.handler,c.tested_fact FROM dq_d01_case c JOIN dq_issue i ON i.id=c.issue_id
            WHERE c.tenant=@p0 AND c.org=@p1 AND c.issue_id=@p2 FOR UPDATE
            """,r=>(state:r.GetString(0),handler:Sql.Optional(r,1),test:Sql.Optional(r,2)),s.Tenant,s.Org,c.Id).SingleOrDefault();
        var next=(item.state,c.Action) switch {
            ("Pending" or "Reopened","Investigate")=>"Investigating",
            ("Investigating" or "Handled","Evidence")=>"Handled",
            ("Handled","Retest") when item.test!=null=>"Retested",
            ("Retested","Close") when item.test!=null && item.handler!=s.Actor=>"Closed",
            ("Closed","Reopen")=>"Reopened",
            _=>throw new Reject("Transition")
        };
        db.Write("""
            UPDATE dq_d01_case c JOIN dq_issue i ON i.id=c.issue_id SET i.state=@p0,i.evidence_ref=@p1,
              c.handler=IF(@p0 IN ('Handled','Investigating'),@p2,c.handler),
              c.tested_fact=IF(@p0='Reopened',NULL,c.tested_fact),c.last_action=UTC_TIMESTAMP(6)
            WHERE c.issue_id=@p3
            """,next,c.Evidence,s.Actor,c.Id);
    }

    private static string Check(Sql db,Scope s,string batch)
    {
        var applied=db.Read("""
            SELECT mapping_version,inputs FROM std_projection_applied WHERE projector_id='D01' AND visible=1
            AND scope_version_id=@p0 AND inputs->>'$.tenant'=@p1 AND inputs->>'$.org'=@p2
            """,r=>(rev:r.GetInt64(0),ticket:JsonSerializer.Deserialize<Ticket>(r.GetString(1),Json)!),batch,s.Tenant,s.Org)
            .SingleOrDefault();
        Need(applied.ticket!=null,"NotGoverned");
        var delta=db.Read("""
            SELECT MAX(p.revision),COUNT(*),COALESCE(SUM(NOT (p.standard_id<=>f.standard_id)
              OR NOT (p.reason<=>f.reason) OR NOT (p.output_line<=>f.output_line)),0)
            FROM std_d01_fact f JOIN std_d01_fact p ON p.batch=f.batch AND p.observation_no=f.observation_no
            WHERE f.tenant=@p0 AND f.org=@p1 AND p.tenant=f.tenant AND p.org=f.org AND f.batch=@p2 AND f.revision=@p3
              AND p.revision=(SELECT MAX(revision) FROM std_d01_fact WHERE tenant=@p0 AND org=@p1 AND batch=@p2 AND revision<@p3)
            """,r=>new {prior=Sql.Optional(r,0),compared=r.GetInt32(1),changed=r.GetInt32(2)},s.Tenant,s.Org,batch,applied.rev).Single();
        var summary=db.Read("""
            SELECT COUNT(*), COUNT(standard_id), COUNT(reason), COUNT(map_version),
              COUNT(IF(reason='Duplicate',1,NULL)),COUNT(IF(input_line->>'$.previous'<>'null',1,NULL)),
              COUNT(DISTINCT standard_id),COUNT(DISTINCT doc)
              FROM std_d01_fact WHERE tenant=@p0 AND org=@p1 AND batch=@p2 AND revision=@p3
            """,r=>new {delta,sourceCount=applied.ticket!.Declared,published=applied.ticket.Declared,governed=r.GetInt32(0),
                valid=r.GetInt32(1),exceptions=r.GetInt32(2),mapped=r.GetInt32(3),duplicates=r.GetInt32(4),
                corrections=r.GetInt32(5),targets=r.GetInt32(6),documents=r.GetInt32(7),
                coverage=r.GetInt32(0)==0?(decimal?)null:decimal.Round(100m*r.GetInt32(3)/r.GetInt32(0),2),
                pendingAdoption=r.GetInt32(1),standardRows=r.GetInt32(1),adopted=(int?)null,
                unprocessed=applied.ticket.Declared-r.GetInt32(0)},s.Tenant,s.Org,batch,applied.rev).Single();
        db.Write("""
            INSERT INTO std_d01_check(tenant,org,batch,revision,summary,maker) VALUES(@p0,@p1,@p2,@p3,@p4,@p5)
            """,s.Tenant,s.Org,batch,applied.rev,Encode(summary),s.Actor);
        return db.Number("SELECT LAST_INSERT_ID()").ToString();
    }
}
