namespace HWJY.Data;

internal sealed record Actor(long User, long Subject, long Org)
{
    // Require the API and source grants on the SAME active role. Re-read even if the host has a cached menu.
    public void Require(Sql db, long org, string action, params string[] sources) => Check(db,org,action,null,sources);
    public void Dataset(Sql db,long org,string action,HWJY.Collector.Core.SourceProfile p) =>
        Check(db,org,action,p,["sandbox"]);
    private void Check(Sql db,long org,string action,HWJY.Collector.Core.SourceProfile? profile,string[] sources)
    {
        if (Org != org || User <= 0 || Subject != 0 || sources.Length == 0 ||
           sources.Any(s => s is not ("product" or "activity" or "sandbox")) ||
           sources.Contains("sandbox") && action is not ("board" or "browse" or "configure" or "export" or "maintain" or "approve" or "dispatch" or "handle" or "review" or "replay" or "backfill" or "preview" or "rebuild" or "catalog" or "chain")) throw new UnauthorizedAccessException();
        if (sources.Contains("sandbox") && profile==null) throw new UnauthorizedAccessException();
        if(profile!=null)
        {
            var duty=action switch {
                "review" or "approve"=>"review",
                "handle" or "maintain" or "configure" or "dispatch" or "backfill" or "rebuild" or "replay"=>"operate", _=>null
            };
            if(duty!=null && db.Number("SELECT COUNT(*) FROM int_nd_duty WHERE org_id=@p0 AND actor=@p1 AND duty=@p2",Org,User,duty)!=1)
                throw new UnauthorizedAccessException("G1.Duty");
        }
        var clause = profile==null ? "" : """
             AND EXISTS(SELECT 1 FROM int_nd_access acl WHERE acl.role_id=r.Id AND acl.org_id=o.Id
                 AND acl.alias_name=@p6 AND acl.instance_name=@p7 AND acl.company_id=@p8)
             AND EXISTS(SELECT 1 FROM int_nd_policy y WHERE y.alias_name=@p6 AND y.org_id=o.Id
                AND y.instance_name=@p7 AND y.company_id=@p8 AND (y.enabled=1 OR @p2 IN ('configure','catalog','board')))
            """;
        var count = db.Number("""
            SELECT COUNT(*) FROM base_user u
            JOIN base_org o ON o.Id=u.OrgId AND o.Enabled=1 AND o.IsDeleted=0 AND COALESCE(o.TenantId,0)=0
            JOIN base_user_org uo ON uo.UserId=u.Id AND uo.OrgId=o.Id
            JOIN base_user_role ur ON ur.UserId=u.Id
            JOIN base_role r ON r.Id=ur.RoleId AND r.IsDeleted=0 AND r.DataScope=3 AND COALESCE(r.TenantId,0)=0
            JOIN base_role_permission rp ON rp.RoleId=r.Id
            JOIN base_permission p ON p.Id=rp.PermissionId AND p.Enabled=1 AND p.IsDeleted=0
            JOIN base_permission menu ON p.ParentId=menu.Id AND menu.Enabled=1 AND menu.IsDeleted=0
            JOIN base_role_permission mp ON mp.PermissionId=menu.Id AND mp.RoleId=r.Id
            JOIN base_permission_api pa ON pa.PermissionId=p.Id
            JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0
            WHERE u.Id=@p0 AND COALESCE(u.TenantId,0)=0 AND u.OrgId=@p1 AND u.Enabled=1 AND u.IsDeleted=0
              AND a.Path=CONCAT('/api/admin/nanda/',@p2) AND p.Code=CONCAT('api:admin:nanda:',@p2)
              AND (SELECT COUNT(DISTINCT g.Code) FROM base_role_permission x JOIN base_permission g ON x.PermissionId=g.Id
                   WHERE x.RoleId=r.Id AND g.Enabled=1 AND g.IsDeleted=0 AND
                    g.Code IN (CONCAT('api:admin:nanda:',@p3,'-scope'),CONCAT('api:admin:nanda:',@p4,'-scope')))=@p5
            """+clause, User, Org, action, sources.First(), sources.Last(), sources.Distinct().Count(),profile?.Alias,profile?.Instance,profile?.Company);
        if (count == 0) throw new UnauthorizedAccessException("G1.Scope");
    }
}

internal static class Guard
{
    internal static long Id(string? input) => long.TryParse(input, out var n) && n > 0 ? n : throw new ArgumentException("G1.Input");
    internal static long? OptionalId(string? input) => string.IsNullOrEmpty(input) ? null : Id(input);
    internal static void Page(int page, int size)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100) throw new ArgumentException("G1.Page");
    }
    internal static void Text(string? input, int max, bool required = false)
    {
        if (input?.Length > max || input?.Any(char.IsControl) == true || required && string.IsNullOrWhiteSpace(input))
            throw new ArgumentException("G1.Input");
    }
}

// The approved local profile has exactly one owner. Match the immutable object and
// its detected version against a real projection, including quarantined rounds.
internal static class IssueScope
{
    public static string Predicate(LocalData data, Actor actor, string source)
    {
        if (actor.Subject != 0 || actor.Org != data.Settings.Org || (source is not ("product" or "activity") && !(data.Extended && data.Managed(source))))
            throw new UnauthorizedAccessException();
        var profile = data.Settings.Sources.Single(x => x.Alias == source);
        var objects = profile.Objects.Select(o =>
        {
            if (!o.Name.All(c => char.IsAsciiLetterOrDigit(c) || c=='_') || data.Settings.Sources.SelectMany(s => s.Objects).Count(x => x.Id == o.Id) != 1)
                throw new UnauthorizedAccessException();
            return $"(dq_issue.source_object_id={o.Id} AND a.inputs->>'$.{o.Name}'=CAST(dq_issue.detected_scope_version_id AS CHAR))";
        });
        return $"""
            EXISTS (SELECT 1 FROM std_projection_applied a
                WHERE a.projector_id='{source}' AND a.projector_version=1 AND a.subject_key='FULL'
                AND a.result_ref<>'Superseded' AND ({string.Join(" OR ", objects)}))
            """;
    }
}
