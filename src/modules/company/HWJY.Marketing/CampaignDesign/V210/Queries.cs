using HWJY.Marketing.Contracts;
using System.Text.Json;
using MySqlConnector;
using static HWJY.Marketing.CampaignDesign.Rules.CampaignPolicy;

namespace HWJY.Marketing.CampaignDesign;

internal sealed partial class DesignStore
{
    internal string[] Verify210(string action)
    {
        if(!Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_PUB01_SERVER"),out var uuid) || uuid==Guid.Empty ||
            Read("SELECT @@server_uuid WHERE DATABASE()='admincore_host' AND CURRENT_USER()='hwjy_app@%' AND @@port=33307",r=>r.GetString(0))
                .SingleOrDefault()!=uuid.ToString()) throw Denied();
        var query=Access.Replace("menu.Id=726129602000010","menu.Id BETWEEN 705210000000010 AND 705210000000014")
            .Replace("campaign-design","campaign-ops");
        var actions=Read(query+" AND u.Id=@p1 FOR SHARE",r=>r.GetString(1).Split('/').Last(),org,actor).Distinct().ToArray();
        if(!actions.Contains("scope") || !actions.Contains(action))throw Denied();
        return actions;
    }
    // One subject (zero) is enforced by the lab schema. Read evidence under the organization lock
    // before re-reading occupancy under READ COMMITTED. Keep own spent slots in the
    // original capacity on resume, never admit their physical IDs a second time.
    Allocation[] Allocations(long campaign=0,string? product=null)
    {
        if(product!=null)
            Read("SELECT physical FROM mkt_210_evidence WHERE org=@p0 AND product=@p1 ORDER BY physical FOR SHARE",
                r=>r.GetString(0),org,Id(product));
        var occupied=Read(Cards+" AND h.kind='campaign' AND h.id<>@p1 AND h.phase IN ('执行中','待生效','已暂停')",
            Card,org,campaign).Where(h=>h.Phase!="已结束").Select(h=>h.Plan).ToArray();
        var proofs=Read("""
            SELECT e.product,e.batch,e.region,e.dealer,e.shop,e.origin,e.verdict
            FROM mkt_210_evidence e WHERE e.org=@p0
              AND NOT EXISTS (SELECT 1 FROM mkt_210_fact f
                  WHERE f.org=e.org AND f.physical=e.physical AND f.id<>@p1)
            """,r=>new { Key=(Product:Number(r,0),Batch:r.GetString(1),Region:r.GetString(2),Dealer:r.GetString(3),Shop:r.GetString(4)),
                Origin=r.GetString(5), Verdict=r.GetString(6) },org,campaign);
        return proofs.GroupBy(x=>x.Key).OrderBy(g=>g.Key).Select(group=>{
            var k=group.Key;
            // No authoritative inventory reservation exists. Block a competing scope in full.
            bool blocked=occupied.Any(p=>p.Item==null ||
                (p.Item.Product,p.Item.Batch,p.Region,p.Dealer,p.Shop)==k);
            int Count(bool legacy)=>blocked ? 0 : group.Count(x=>Eligible(x.Verdict,x.Origin,legacy));
            return new Allocation(k.Product,k.Batch,k.Region,k.Dealer,k.Shop,Count(false),Count(true));
        }).ToArray();
    }
    internal OpsScope Scope210(string[] actions)=>new(org.ToString(),actor.ToString(),actions,Allocations(),Members,Scenarios);
    static string Number(MySqlDataReader r,int index)=>r.IsDBNull(index)?"":r.GetInt64(index).ToString();
    static T Decode<T>(MySqlDataReader r,int index)=>JsonSerializer.Deserialize<T>(r.GetString(index))!;
    const string Cards="""
        SELECT h.id,h.code,h.kind,h.rev,h.stamp,
          CASE WHEN h.phase IN ('执行中','已暂停','待生效') AND JSON_UNQUOTE(v.body->'$.End')<=DATE_FORMAT(UTC_TIMESTAMP()+INTERVAL 8 HOUR,'%Y-%m-%d %H:%i:%s') THEN '已结束'
               WHEN h.phase='待生效' AND JSON_UNQUOTE(v.body->'$.Start')<=DATE_FORMAT(UTC_TIMESTAMP()+INTERVAL 8 HOUR,'%Y-%m-%d %H:%i:%s') THEN '执行中'
               ELSE h.phase END AS stage,
          h.owner,h.reviewer,h.publisher,h.template,h.templateRev,v.body,h.touched,
          IFNULL(JSON_UNQUOTE(t.body->'$.Name'),''),
          (SELECT COUNT(*) FROM mkt_210_head c WHERE c.template=h.id),
          (SELECT MAX(created) FROM mkt_210_event e JOIN mkt_210_head c ON c.id=e.id WHERE c.template=h.id AND e.op IN ('create','copy'))
        FROM mkt_210_head h JOIN mkt_210_revision v ON h.id=v.id AND h.rev=v.rev
        LEFT JOIN mkt_210_revision t ON h.template=t.id AND h.templateRev=t.rev
        WHERE h.org=@p0 AND h.tenant=0 AND h.subject=0
        """;
    static CampaignCard Card(MySqlDataReader r)=>new(Number(r,0),r.GetString(1),r.GetString(2),r.GetInt32(3),r.GetInt32(4),
        r.GetString(5),Number(r,6),Number(r,7),Number(r,8),Number(r,9),r.IsDBNull(10)?0:r.GetInt32(10),
        Decode<CampaignPlan>(r,11),Utc(r.GetDateTime(12)),r.GetString(13),r.GetInt32(14),r.IsDBNull(15)?"":Utc(r.GetDateTime(15)));
    CampaignCard Current210(string id,bool update=false)
    {
        if(update && !Read("SELECT id FROM mkt_210_head WHERE org=@p0 AND id=@p1 FOR UPDATE",r=>true,org,Id(id)).Any())throw Denied();
        return Read(Cards+" AND h.id=@p1",Card,org,Id(id)).SingleOrDefault()??throw Denied();
    }
    const string FactJoin="""
         FROM mkt_210_fact f JOIN mkt_210_head h ON f.id=h.id AND f.org=h.org
         JOIN mkt_210_revision v ON f.id=v.id AND f.rev=v.rev
         JOIN mkt_210_evidence b ON b.org=f.org AND b.physical=f.physical
         LEFT JOIN mkt_210_fulfillment c ON c.fact=f.seq AND c.op='claim'
         LEFT JOIN mkt_210_fulfillment d ON d.fact=f.seq AND d.op='redeem'
         LEFT JOIN mkt_210_fulfillment p ON p.fact=f.seq AND p.op='pay'
         WHERE f.org=@p0
        """;
    CampaignRow Summary(CampaignCard h)
    {
        var slots=h.Plan.Prizes.Sum(a=>a.Count)+h.Plan.Miss;
        var totals=Read("""
            SELECT COUNT(*),COUNT(NULLIF(f.prize,'miss')),COUNT(c.fact),COUNT(d.fact),COUNT(p.fact),
                   COALESCE(SUM(f.cents),0),COALESCE(SUM(IF(p.fact IS NOT NULL,f.cents,0)),0),
                   COUNT(IF(b.verdict<>'正常',1,NULL))
            """+" "+FactJoin+" AND f.id=@p1",r=>new CampaignTotals(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),
            r.GetInt32(3),r.GetInt32(4),r.GetInt32(5),r.GetInt32(6),slots-r.GetInt32(0),h.Plan.Budget-r.GetInt32(5),r.GetInt32(7)),org,Id(h.Id)).Single();
        return new(h,totals);
    }
    static void Paging(CampaignRequest q)=>Require(q.Page is >=1 and <=10000 && q.Size is >=1 and <=100 && q.Search.Length<=80,"分页或筛选无效");
    internal CampaignList List210(CampaignRequest q)
    {
        Paging(q);
        Require(q.Kind is "template" or "campaign","请选择业务类型");
        string source=" FROM ("+Cards+"""
             AND h.kind=@p1 AND (@p2='' OR LOCATE(@p2,h.code)>0 OR LOCATE(@p2,JSON_UNQUOTE(v.body->'$.Name'))>0)
             AND (@p3='' OR JSON_UNQUOTE(v.body->'$.Play')=@p3)
             AND (@p9='' OR JSON_UNQUOTE(v.body->'$.Region') IN (@p9,'全部区域'))
             AND (@p4='' OR h.touched>=NULLIF(@p4,'')) AND (@p5='' OR h.touched<NULLIF(@p5,''))
            ) x WHERE (@p6='' OR stage=@p6)
            """;
        object[] args=[org,q.Kind,q.Search,q.Scenario,q.From,q.Until,q.State,q.Size,(q.Page-1)*q.Size,q.Region];
        var counts=Read("SELECT stage,COUNT(*)"+source+" GROUP BY stage",r=>(r.GetString(0),r.GetInt32(1)),args)
            .ToDictionary(t=>t.Item1,t=>t.Item2);
        var cards=Read("SELECT *"+source+" ORDER BY touched DESC,id DESC LIMIT @p7 OFFSET @p8",Card,args);
        return new(counts.Values.Sum(),cards.Select(Summary).ToArray(),counts);
    }
    internal CampaignDetail Detail210(CampaignRequest q)
    {
        var h=Current210(q.Id);
        var events=Read("""
            SELECT actor,created,op,prior,phase,reason,rev,receipt FROM mkt_210_event WHERE org=@p0 AND id=@p1 ORDER BY seq DESC
            """,r=>new CampaignEvent(Number(r,0),Utc(r.GetDateTime(1)),r.GetString(2),r.GetString(3),r.GetString(4),
            r.GetString(5),r.GetInt32(6),Decode<CampaignResult>(r,7)),org,Id(h.Id));
        var versions=Read("SELECT body FROM mkt_210_revision WHERE id=@p0 ORDER BY rev",r=>Decode<CampaignPlan>(r,0),Id(h.Id));
        var refs=Read("SELECT code FROM mkt_210_head WHERE org=@p0 AND template=@p1 ORDER BY touched DESC",r=>r.GetString(0),org,Id(h.Id));
        return new(Summary(h),events,versions,refs);
    }
    internal OpeningList Facts210(CampaignRequest q)
    {
        Paging(q);
        if(q.Id!="")Current210(q.Id);
        string filter=FactJoin+"""
             AND (@p1='' OR CAST(f.id AS CHAR)=@p1)
             AND (@p2='' OR LOCATE(@p2,h.code)>0 OR LOCATE(@p2,JSON_UNQUOTE(v.body->'$.Name'))>0 OR CONCAT('HY',f.seq)=@p2)
             AND (@p3='' OR f.created>=NULLIF(@p3,'')) AND (@p4='' OR f.created<NULLIF(@p4,'')) AND (@p5='' OR f.prize=@p5)
            """;
        object[] args=[org,q.Id,q.Search,q.From,q.Until,q.State,q.Size,(q.Page-1)*q.Size];
        var total=Read("SELECT COUNT(*) "+filter,r=>r.GetInt32(0),args).Single();
        var rows=Read("""
            SELECT f.seq,f.id,h.code,v.body,f.rev,b.batch,b.origin,b.physical,b.dealer,b.shop,f.member,f.created,f.entry,f.prize,
            f.cents,f.quantity,c.fact,d.fact,p.fact,b.verdict
            """+" "+filter+" ORDER BY f.seq DESC LIMIT @p6 OFFSET @p7",r=>{
                var plan=Decode<CampaignPlan>(r,3);
                return new CampaignFact("HY"+Number(r,0),Number(r,1),r.GetString(2),plan.Name,r.GetInt32(4),plan.Item!.Name,
                    plan.Item.Spec,r.GetString(5),r.GetString(6),"***"+r.GetString(7)[^4..],r.GetString(8),r.GetString(9),
                    "M***"+r.GetString(10)[..5],Utc(r.GetDateTime(11)),r.GetString(12),r.GetString(13),r.GetInt32(14),
                    r.GetInt32(15),!r.IsDBNull(16),!r.IsDBNull(17),!r.IsDBNull(18),r.GetString(19)=="正常"?"":r.GetString(19));
            },args);
        return new(total,rows);
    }
}
