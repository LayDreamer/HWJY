using HWJY.Collector.Core;
using HWJY.Data.Contracts;
namespace HWJY.Data;

internal static class SourcePolicy
{
    internal static int Revision(Sql db,SourceProfile p,long org)
    {
        var version=db.Number("""
            SELECT revision FROM int_nd_policy WHERE org_id=@p0 AND alias_name=@p1
              AND company_id=@p2 AND instance_name=@p3 AND enabled=1
            """,org,p.Alias,p.Company,p.Instance);
        return version>0?checked((int)version):throw new UnauthorizedAccessException("G1.Scope");
    }

    internal static bool Listed(ObjectProfile o)=>o.Scope is "roster" or "mock_scope" || o.Name=="User";
    internal static ApprovedKeys Resolve(Sql db,ICollectionRuntime runtime,SourceProfile p,int version)
    {
        if(Revision(db,p,runtime.Settings.Org)!=version) throw new UnauthorizedAccessException("G1.Scope");
        Dictionary<long,long[]> keys=[];
        foreach(var o in p.Objects.Where(Listed))
        {
            var approved=runtime.Roster.Allowed(p,o).ToHashSet();
            var ids=db.Read("""
                SELECT r.row_id FROM int_nd_roster r WHERE r.alias_name=@p0 AND r.object_id=@p1
                 AND r.revision<=@p2 AND r.allowed=1 AND NOT EXISTS(SELECT 1 FROM int_nd_roster x
                   WHERE x.alias_name=r.alias_name AND x.object_id=r.object_id AND x.row_id=r.row_id
                    AND x.revision>r.revision AND x.revision<=@p2)
                 ORDER BY r.row_id LIMIT 100001
                """,r=>r.GetInt64(0),p.Alias,o.Id,version);
            if(ids.Count is 0 or >100000 || ids.Any(id=>!approved.Contains(id))) throw new UnauthorizedAccessException("G1.Scope");
            keys.Add(o.Id,ids.ToArray());
        }
        return new(p.Alias,p.Instance,p.Company,p.Database,keys,runtime.Roster.PhysicalScope(p));
    }

    // Autocommit on ODS, never inside a main UoW. On ambiguous completion the
    // higher floor stays in force. Retry the policy command, never lower it.
    internal static void Fence(Sql ods,SourceProfile p,long org,int revision)
    {
        ods.Write("""
            INSERT INTO int_nd_floor(instance_name,org_id,company_id,alias_name,revision)
            VALUES(@p0,@p1,@p2,@p3,@p4)
            ON DUPLICATE KEY UPDATE revision=IF(org_id=@p1 AND company_id=@p2 AND alias_name=@p3,
                GREATEST(revision,@p4),revision)
            """,p.Instance,org,p.Company,p.Alias,revision);
        if(ods.Number("""
            SELECT COUNT(*) FROM int_nd_floor WHERE instance_name=@p0 AND org_id=@p1 AND company_id=@p2
             AND alias_name=@p3 AND revision=@p4
            """,p.Instance,org,p.Company,p.Alias,revision)!=1) throw new InvalidOperationException("G1.Retired");
    }

    internal static void Validate(ICollectionRuntime runtime,SourceProfile p,PolicyEdit edit)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(edit.Basis??"","^[A-Za-z0-9_-]{3,64}$")) throw new ArgumentException();
        if(edit.Table==null && edit.Key==null) return;
        var obj=p.Objects.SingleOrDefault(o=>o.Name==edit.Table && Listed(o))??throw new UnauthorizedAccessException();
        if(!runtime.Roster.Allowed(p,obj).Contains(Guard.Id(edit.Key))) throw new UnauthorizedAccessException();
    }

    internal static void Amend(Sql db,ICollectionRuntime runtime,SourceProfile p,long user,PolicyEdit edit,int profileVersion)
    {
        Validate(runtime,p,edit);
        if(db.Write("""
            UPDATE int_nd_policy SET revision=revision+1,enabled=@p0,minimum_version=@p1 WHERE alias_name=@p2
             AND revision=@p3 AND org_id=@p4 AND company_id=@p5 AND instance_name=@p6
            """,edit.Enabled,profileVersion,p.Alias,edit.Revision,runtime.Settings.Org,p.Company,p.Instance)!=1)
            throw new InvalidOperationException("G1.Stale");
        db.Write("INSERT INTO int_nd_policy_log VALUES(@p0,@p1,@p2,@p3,@p4,UTC_TIMESTAMP(6))",
            p.Alias,edit.Revision+1,user,edit.Enabled,edit.Basis);
        if(edit.Table!=null || edit.Key!=null)
        {
            var obj=p.Objects.SingleOrDefault(o=>o.Name==edit.Table && Listed(o))??throw new UnauthorizedAccessException();
            var key=Guard.Id(edit.Key);
            if(!runtime.Roster.Allowed(p,obj).Contains(key)) throw new UnauthorizedAccessException();
            db.Write("""
                INSERT INTO int_nd_roster(alias_name,object_id,row_id,revision,allowed,actor,basis)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
                """,p.Alias,obj.Id,key,edit.Revision+1,edit.Allow,user,edit.Basis);
        }
        // Retain the immutable facts, retire the entire group and invalidate all queued work.
        db.Write("UPDATE std_projection_applied SET visible=0,result_ref='Superseded' WHERE projector_id=@p0 AND visible=1",p.Alias);
        db.Write("UPDATE int_nd_task SET state='Cancelled',last_error='G1.Scope' WHERE alias_name=@p0 AND state IN ('Queued','Paused','Failed','Running','Cancelling')",p.Alias);
        db.Write("""
            UPDATE mdm_nd_link SET disposition='withdraw' WHERE org_id=@p0 AND slot=0
            AND source_round IN (SELECT scope_version_id FROM std_projection_applied WHERE projector_id=@p1)
            """,runtime.Settings.Org,p.Alias);
    }
}
