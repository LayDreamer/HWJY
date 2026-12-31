namespace HWJY.Marketing.Engagement;

internal sealed partial class Session
{
    Dictionary<string,object?>[] Table(string sql,params object?[] args)=>Rows(sql,r=>
        Enumerable.Range(0,r.FieldCount).ToDictionary(r.GetName,i=>r.IsDBNull(i)?null:
            r.GetValue(i) is long n?n.ToString():r.GetValue(i)),args);

    internal object Desk(string filter,int offset)
    {
        bool manager=actor.Role=="manager",member=actor.Role=="member",dealer=actor.Role=="dealer";
        bool design=actor.Role is "editor" or "reviewer",finance=manager || actor.Role=="channel";
        var owner=member?Self():dealer?(terms?.Dealer??"D01"):filter;
        if((member || dealer) && filter!="" && filter!=owner) throw new Refusal("Denied");
        var privateRead=manager || member && owner!="";
        return new {
            actor=actor.Person,role=actor.Role,owner,
            notices=member && owner!=""?Table("""
                SELECT e.id, v.Name name, e.outcome, r.state, v.Config->>'$.ClaimEnd' claimEnd
                FROM mkt02_entry e JOIN mkt_cd_revision v ON v.DesignId=e.campaign AND v.Revision=e.revision
                LEFT JOIN mkt02_reward r ON r.id=e.id WHERE e.member=@p0 ORDER BY e.business_day DESC,e.id LIMIT 50 OFFSET @p1
                """,owner,offset):[],
            members=privateRead?Table("""
                SELECT id,source,registered,active,grade FROM mkt02_member
                WHERE (@p0='' OR id=@p0) ORDER BY registered DESC,id LIMIT 50 OFFSET @p1
                """,owner,offset):[],
            bindings=privateRead?Table("""
                SELECT member,app,active FROM mkt02_binding WHERE (@p0='' OR member=@p0) ORDER BY member,app LIMIT 50 OFFSET @p1
                """,owner,offset):[],
            designs=design?Table("""
                SELECT CAST(h.Id AS CHAR) id,h.Kind kind,v.Name name,v.Revision version,v.Status status,v.Operation operation,
                   t.prize,t.bonus,v.Config->>'$.RequestedCents' budget,v.Config->>'$.Pools[0].MissCount' misses,v.Config->>'$.Period' period,v.Config->>'$.Pools[0].Prizes[0].Count' quota,
                   v.Config->>'$.Pools[0].Prizes[0].PriceCents' cents,v.Config->>'$.ParticipationLimit' maxUses,
                   t.grade,v.Config->>'$.Start' starts,v.Config->>'$.End' ends,h.Revision=v.Revision currentVersion
                FROM mkt_cd_head h JOIN mkt_cd_revision v ON h.Id=v.DesignId
                JOIN mkt02_terms t ON t.campaign=h.Id AND t.revision=v.Revision WHERE h.OrgId=@p1 AND h.SubjectId=0
                ORDER BY v.CreatedAt DESC LIMIT 50 OFFSET @p0
                """,offset,actor.Org):[],
            campaigns=design || member || manager?Table("""
                SELECT CAST(campaign AS CHAR) id,l.revision version,v.Name name,
                  CASE WHEN phase='ended' OR v.Config->>'$.End'<=DATE_FORMAT(UTC_TIMESTAMP()+INTERVAL 8 HOUR,'%Y-%m-%d %H:%i:%s') THEN 'ended'
                  WHEN phase='paused' THEN phase WHEN v.Config->>'$.Start'>DATE_FORMAT(UTC_TIMESTAMP()+INTERVAL 8 HOUR,'%Y-%m-%d %H:%i:%s') THEN 'scheduled' ELSE phase END phase,
                  IF(@p0,NULL,budget) budget,IF(@p0,NULL,held) held,IF(@p0,NULL,spent) spent,IF(@p0,NULL,budget-held-spent) remaining,
                  IF(@p0,NULL,quota-issued) stock FROM mkt02_release l JOIN mkt_cd_revision v ON v.DesignId=l.campaign AND v.Revision=l.revision
                  WHERE @p0=0 OR phase='live' ORDER BY campaign DESC LIMIT 50 OFFSET @p1
                """,member,offset):[],
            entries=privateRead?Table("""
                SELECT e.id,CAST(e.campaign AS CHAR) campaign,e.revision version,e.member,e.business_day day,e.grade,e.outcome,
                  IF(@p2,NULL,e.order_no) sale,IF(@p2,NULL,e.physical) physical,
                  r.kind,r.state,r.cents,r.claimed,IF(@p2,r.voucher,NULL) voucher,IF(@p2,NULL,e.evidence) evidence,
                  v.Config->>'$.ClaimEnd' claimEnd,v.Config->>'$.RedeemEnd' redeemEnd
                FROM mkt02_entry e LEFT JOIN mkt02_reward r ON r.id=e.id
                JOIN mkt_cd_revision v ON v.DesignId=e.campaign AND v.Revision=e.revision
                WHERE (@p0='' OR member=@p0) ORDER BY day DESC,e.id LIMIT 50 OFFSET @p1
                """,owner,offset,member):[],
            policies=finance?Table("SELECT * FROM mkt02_policy ORDER BY effective DESC LIMIT 50 OFFSET @p0",offset):[],
            wallets=finance || dealer || member && owner!=""?Table("SELECT * FROM mkt02_wallet WHERE (@p0='' OR owner=@p0) LIMIT 50 OFFSET @p1",owner,offset):[],
            ledger=finance || dealer || member && owner!=""?Table("SELECT * FROM mkt02_ledger WHERE (@p0='' OR owner=@p0) ORDER BY at_utc DESC LIMIT 50 OFFSET @p1",owner,offset):[],
            audit=member && MemberInactive()?[]:Table("""
                SELECT event_id trace,op,target,status,at_utc,IF(@p0,actor,NULL) actor,
                    result->>'$.Id' receipt,result->>'$.Version' version,
                    IF(op IN ('bind','register','grade','enable','disable'),result->>'$.Detail',NULL) changeNote
                FROM mkt02_audit WHERE @p0 OR (actor=@p1 AND role_name=@p2) ORDER BY seq DESC LIMIT 50 OFFSET @p3
                """,manager,actor.Person,actor.Role,offset),
            differences=manager?Table("""
                SELECT 'wallet' kind,w.owner ref FROM mkt02_wallet w LEFT JOIN
                 (SELECT owner,SUM(points) a,SUM(frozen) f,SUM(redeemed) d,SUM(rebate) b FROM mkt02_ledger GROUP BY owner) l USING(owner)
                WHERE l.a IS NULL OR w.available<>l.a OR w.frozen<>l.f OR w.redeemed<>l.d OR w.rebate<>l.b
                UNION ALL SELECT 'budget',CAST(l.campaign AS CHAR) FROM mkt02_release l LEFT JOIN
                 (SELECT campaign,SUM(IF(state IN ('won','unknown','failed','claimed'),cents,0)) h,
                  SUM(IF(state IN ('redeemed','confirmed'),cents,0)) s,COUNT(*) n FROM mkt02_entry JOIN mkt02_reward USING(id) GROUP BY campaign) r USING(campaign)
                WHERE l.held<>COALESCE(h,0) OR l.spent<>COALESCE(s,0) OR l.issued<>COALESCE(n,0)
                UNION ALL SELECT 'delivery',a.event_id FROM mkt02_audit a LEFT JOIN mkt02_projection p USING(event_id)
                 WHERE p.event_id IS NULL OR p.result_code<>a.status LIMIT 50 OFFSET @p0
                """,offset):[]
        };
    }
}
