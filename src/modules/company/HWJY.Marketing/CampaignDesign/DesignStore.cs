using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using HWJY.Marketing.CampaignDesign.Rules;
using System.Text.Json;
using HWJY.Marketing.Contracts;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.Exceptions;

namespace HWJY.Marketing.CampaignDesign;

public static partial class DesignLab
{
    public static bool Enabled(IHostEnvironment env) =>
        env.IsDevelopment() && Environment.GetEnvironmentVariable("HWJY_M02_LAB") == "b72f91"
        && Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_M02_UUID"), out var uuid) && uuid != Guid.Empty
        && Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE") == null;
}

internal sealed partial class DesignStore(MySqlTransaction tx, long actor, long org, HWJY.Marketing.Engagement.OrderTerms? terms=null)
{
    const string Rules = "M02.lab.1";
    const string Path = "/api/admin/campaign-design/";
    internal static AppException Denied() => ResultOutput.Exception("组织或授权已变更，请刷新工作台", "M02.Scope", 403);
    static AppException Invalid(string field) => ResultOutput.Exception(field, "M02.Invalid");
    static AppException Stale() => ResultOutput.Exception("版本已变更，请重新打开当前草稿", "M02.Stale");
    static AppException Expired() => ResultOutput.Exception("预览已失效，请关闭并重新确认授权", "M02.Expired");
    static long Id(string? value) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var key)
        && key > 0 && key.ToString() == value ? key : throw Invalid("编号无效");
    static string Utc(DateTime time) => DateTime.SpecifyKind(time, DateTimeKind.Utc).ToString("O");
    static string Digest(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    MySqlCommand Command(string sql, object?[] values)
    {
        var cmd = new MySqlCommand(sql, tx.Connection, tx);
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
        return cmd;
    }
    T[] Read<T>(string sql, Func<MySqlDataReader, T> map, params object?[] values)
    {
        using var cmd = Command(sql, values);
        using var reader = cmd.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows.ToArray();
    }
    void Write(string sql, params object?[] values)
    {
        using var cmd = Command(sql, values);
        if (cmd.ExecuteNonQuery() != 1) throw Stale();
    }

    // Cached platform grants may be older than a disable/revoke. Lock and verify a complete
    // department-scoped grant on the same role, user and tenant for this transaction.
    const string Access = """
        SELECT u.Id,a.Path FROM base_user u
        JOIN base_org o ON o.Id=u.OrgId AND o.Enabled=1 AND o.IsDeleted=0 AND COALESCE(o.TenantId,0)=0
        JOIN base_user_org uo ON uo.UserId=u.Id AND uo.OrgId=o.Id
        JOIN base_user_role ur ON ur.UserId=u.Id
        JOIN base_role r ON r.Id=ur.RoleId AND r.DataScope=3 AND r.IsDeleted=0 AND COALESCE(r.TenantId,0)=0
        JOIN base_role_permission rp ON rp.RoleId=r.Id
        JOIN base_permission p ON p.Id=rp.PermissionId AND p.IsDeleted=0 AND p.Enabled=1
        JOIN base_permission menu ON menu.Id=p.ParentId AND menu.Enabled=1 AND menu.IsDeleted=0
        JOIN base_role_permission mp ON mp.PermissionId=menu.Id AND mp.RoleId=r.Id
        JOIN base_permission_api pa ON pa.PermissionId=p.Id
        JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0
        WHERE COALESCE(u.TenantId,0)=0 AND u.OrgId=@p0 AND u.Enabled=1 AND u.IsDeleted=0
          AND menu.Id=726129602000010 AND a.Path LIKE '/api/admin/campaign-design/%'
          AND p.Code=CONCAT('api:admin:campaign-design:',SUBSTRING_INDEX(a.Path,'/',-1))
        """;
    string[] Actions(long user) => Read(Access + " AND u.Id=@p1 FOR SHARE", r => r.GetString(1)[Path.Length..], org, user)
        .Distinct().ToArray();
    public string[] Verify(string action)
    {
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_M02_UUID"), out var expected)
            || Read("SELECT @@server_uuid WHERE DATABASE()='hwjy_m02_main' AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='m02_app'",
                 r => r.GetString(0)).SingleOrDefault() != expected.ToString()) throw Denied();
        var actions = Actions(actor);
        if (!actions.Contains("scope") || !actions.Contains(action)) throw Denied();
        return actions;
    }
    public DesignScope Scope(string[] actions)
    {
        var recipients = CanGrant(actions)
            ? Read(Access + " AND u.Id<>@p1 AND a.Path=@p2 ORDER BY u.Id LIMIT 100", r => r.GetInt64(0), org, actor, Path+"preview")
                .Distinct().Where(x => CanReceive(Actions(x))).Select(x => new DesignRecipient(x.ToString(), "演示成员 · " + (x % 10000))).ToArray()
            : [];
        string[] kinds = actions.Contains("edit") ? ["cash", "coupon", "bottle", "combo"] : [];
        return new(org.ToString(), actor.ToString(), actions, recipients, actions.Contains("edit") ? DesignRules.Capabilities : [],
            DesignRules.Samples, kinds.ToDictionary(x => x, x => DesignRules.Sample(x)));
    }

    const string Fields = """
        SELECT h.Id,h.Kind,v.Name,v.Status,v.Enabled,v.Revision,h.TemplateId,h.TemplateVersion,
               h.OwnerId,h.UsedCount,v.CreatedAt,v.Operation,v.BasisRevision,v.RuleVersion,v.SourceId,v.SourceRevision
        """;
    const string Current = """
         FROM mkt_cd_head h JOIN mkt_cd_revision v ON v.DesignId=h.Id AND v.Revision=h.Revision
         WHERE h.SubjectId=0 AND h.OrgId=@p0
        """;
    static DesignRow Row(MySqlDataReader r) => new(r.GetInt64(0).ToString(),r.GetString(1),r.GetString(2),
        r.GetString(3),r.GetBoolean(4),r.GetInt32(5),r.GetInt64(6).ToString(),r.GetInt32(7),
        r.GetInt64(8).ToString(),r.GetInt32(9),Utc(r.GetDateTime(10)),r.GetString(11),r.GetInt32(12),
        r.GetString(13),r.GetInt64(14).ToString(),r.GetInt32(15));
    internal record Snapshot(DesignRow Row, DesignConfig Config);
    static Snapshot Map(MySqlDataReader r) => new(Row(r),JsonSerializer.Deserialize<DesignConfig>(r.GetString(16))!);
    Snapshot Load(long id, bool edit = false)
    {
        // Never ask MySQL for an exclusive lock on the insert-only snapshot table.
        if (edit && !Read("SELECT Id FROM mkt_cd_head WHERE SubjectId=0 AND OrgId=@p0 AND Id=@p1 FOR UPDATE",
            r => true,org,id).Any()) throw Denied();
        return Read(Fields + ",v.Config " + Current + " AND h.Id=@p1 FOR SHARE",
            Map,org,id).SingleOrDefault() ?? throw Denied();
    }
    bool TemplateOk(DesignRow row)
    {
        if (row.Kind == "template") return row.Enabled;
        var master = Load(Id(row.TemplateId)).Row;
        return master.Kind == "template" && master.Enabled && master.RuleVersion == Rules
            && Read("SELECT 1 FROM mkt_cd_revision WHERE DesignId=@p0 AND Revision=@p1 AND Status='approved' AND Enabled=1 AND RuleVersion=@p2",
                r => true, Id(row.TemplateId),row.TemplateVersion,Rules).Any();
    }

    public DesignPage List(DesignSearch input)
    {
        var (kind,keyword,status) = (input.Kind ?? "",input.Keyword?.Trim() ?? "",input.Status ?? "");
        if (input.Page is < 1 or > 100000 || input.Size is < 1 or > 100 || keyword.Length > 64 ||
            kind is not ("" or "template" or "plan" or "campaign") ||
            status is not ("" or "pending" or "draft" or "approved")) throw Invalid("分页或筛选条件无效");
        const string where = Current + """
             AND (@p1='' OR h.Kind=@p1) AND (@p2='' OR LOCATE(@p2,v.Name)>0 OR CAST(h.Id AS CHAR)=@p2)
             AND (@p3='' OR v.Status=@p3)
            """;
        var total = Read("SELECT COUNT(*) " + where, r => r.GetInt32(0),org,kind,keyword,status).Single();
        return new(Read(Fields+" "+where+" ORDER BY h.UpdatedAt DESC,h.Id DESC LIMIT @p4 OFFSET @p5",
            Row,org,kind,keyword,status,input.Size,(input.Page-1)*input.Size),total);
    }
    public DesignDetails Detail(DesignQuery input)
    {
        var id = Id(input.Id);
        var current = Load(id);
        const string versions = " FROM mkt_cd_head h JOIN mkt_cd_revision v ON v.DesignId=h.Id WHERE h.SubjectId=0 AND h.OrgId=@p0 AND h.Id=@p1";
        var item = input.Revision == null ? current :
            Read(Fields+",v.Config"+versions+" AND v.Revision=@p2",Map,org,id,input.Revision).SingleOrDefault() ?? throw Stale();
        var history = Read(Fields+versions+" ORDER BY v.Revision DESC",Row,org,id);
        var grants = item.Row.OwnerId == actor.ToString() && current.Row.Revision == item.Row.Revision
            ? Read("SELECT Recipient,ExpiresAt FROM mkt_cd_grant WHERE DesignId=@p0 AND Revision=@p1 AND Revoked=0 AND ExpiresAt>UTC_TIMESTAMP(6)",
                r => new DesignGrant(r.GetInt64(0).ToString(),Utc(r.GetDateTime(1))),id,item.Row.Revision) : [];
        return new(item.Row,item.Config,history,grants);
    }
    public TrialResult Trial(DesignTrial input)
    {
        if (!DesignRules.Safe(input.Config)) throw Invalid("config 含非法参数");
        var current = string.IsNullOrEmpty(input.Id) ? null : Load(Id(input.Id)).Row;
        if (current != null && current.Revision != input.Revision) throw Stale();
        return DesignRules.Evaluate(input.Config,current?.Used ?? 0,current == null || TemplateOk(current));
    }
}
