using Microsoft.Extensions.Hosting;
using MySqlConnector;
using System.Text.Json;

namespace HWJY.Marketing.Stocktake;

public static class StocktakeLab
{
    public static bool Enabled(IHostEnvironment environment) =>
        environment.IsDevelopment() && Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") is null or "Development" &&
        Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") is null or "Development" && Environment.GetEnvironmentVariable("HWJY_A05_LAB") == "stocktake-v1" &&
        Guid.TryParse(Environment.GetEnvironmentVariable("HWJY_A05_UUID"), out _) &&
        Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE") == null &&
        Environment.GetEnvironmentVariable("HWJY_G1_LOCAL") == null;
}

// Read the bindings and the operation on one live role. A cached platform menu alone never grants access.
internal sealed record Access(long User, long Org, long Subject, long Owner, string Duty, string[] Grants)
{
    public static StockFault Denied() => new("Scope", "expectedOrgId", "当前组织、身份或授权已失效");
    private const long OrgA = 850802000000000001L, OwnerA = 850803000000000001L;
    private static readonly string[] Duties = ["owner","delegate","expired","finance","region","warehouse","sales","other"];

    public static Access Resolve(Session db, long id, long org, string operation, bool channel = false)
    {
        long index = id - OwnerA;
        long owner, subject, role;
        string duty;
        if (IntegrationService.Enabled)
        {
            var mandate = db.Read("""
                SELECT m.owner_id,m.subject_id,m.role_id,m.duty FROM mkt_link_mandate m
                JOIN mkt_link_mandate o ON o.org=m.org AND o.subject_id=m.subject_id
                 AND o.user_id=m.owner_id AND o.owner_id=o.user_id AND o.duty='owner'
                JOIN base_user b ON b.Id=o.user_id AND b.OrgId=o.org AND b.Enabled=1 AND b.IsDeleted=0 AND COALESCE(b.Status,0)=0
                JOIN base_user_role br ON br.UserId=b.Id AND br.RoleId=o.role_id
                WHERE m.user_id=@p0 AND m.org=@p1 AND m.enabled=1 AND o.enabled=1
                  AND UTC_TIMESTAMP(6)>=GREATEST(m.starts,o.starts) AND UTC_TIMESTAMP(6)<LEAST(m.expires,o.expires)
                FOR SHARE
                """, r => (r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetString(3)),id,org);
            if (mandate.Count!=1) throw Denied();
            (owner,subject,role,duty)=mandate.Single();
            if (duty is not ("owner" or "delegate" or "finance" or "region" or "sales" or "warehouse")) throw Denied();
        }
        else
        {
            if (index is < 0 or > 7 || org != (index == 7 ? OrgA + 1 : OrgA)) throw Denied();
            (owner,subject,role,duty)=(org==OrgA?OwnerA:OwnerA+7,org==OrgA?51001:51002,850804000000000001L+index,Duties[index]);
        }
        var grants = db.Read("""
            SELECT SUBSTRING_INDEX(p.Code,':',-1)
            FROM base_user u
            JOIN base_org o ON o.Id=u.OrgId AND o.Enabled=1 AND o.IsDeleted=0 AND COALESCE(o.TenantId,0)=0
            JOIN base_user_org uo ON uo.UserId=u.Id AND uo.OrgId=o.Id
            JOIN base_user_role ur ON ur.UserId=u.Id
            JOIN base_role r ON r.Id=ur.RoleId AND r.IsDeleted=0 AND r.DataScope=3 AND COALESCE(r.TenantId,0)=0
            JOIN base_role_permission rp ON rp.RoleId=r.Id
            JOIN base_permission p ON p.Id=rp.PermissionId AND p.Enabled=1 AND p.IsDeleted=0
            JOIN base_permission menu ON p.ParentId=menu.Id AND menu.Enabled=1 AND menu.IsDeleted=0
            JOIN base_view v ON v.Id=menu.ViewId AND v.Enabled=1 AND v.IsDeleted=0
            JOIN base_permission root ON root.Id=menu.ParentId AND root.Enabled=1 AND root.IsDeleted=0
            JOIN base_role_permission mp ON mp.PermissionId=menu.Id AND mp.RoleId=r.Id
            JOIN base_permission_api pa ON pa.PermissionId=p.Id
            JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0
            WHERE u.Id=@p0 AND COALESCE(u.TenantId,0)=0 AND u.OrgId=@p1 AND u.Enabled=1 AND u.IsDeleted=0 AND COALESCE(u.Status,0)=0
              AND menu.Id=@p3 AND r.Id=@p2
              AND p.Code LIKE CONCAT('api:admin:',@p4,':%')
              AND a.Path=CONCAT('/api/admin/',@p4,'/',SUBSTRING_INDEX(p.Code,':',-1))
              AND a.HttpMethods=IF(SUBSTRING_INDEX(p.Code,':',-1)='scope','GET','POST')
              AND a.EnabledParams=0 AND a.EnabledResult=0 AND a.EnabledLog=1 FOR SHARE
            """, r => r.GetString(0), id, org, role,
            channel ? 850810000000000001L : 850800000000000001L, channel ? "channel" : "stocktake").ToArray();
        if (!grants.Contains(operation) || !grants.Contains("scope")) throw Denied();

        // Synthetic delegated mandates, always checked on the server including retries.
        if (!IntegrationService.Enabled && duty is ("expired" or "delegate" or "sales"))
        {
            DateTimeOffset until = duty == "expired" ? DateTimeOffset.UnixEpoch : DateTimeOffset.Parse("2028-01-01T00:00:00Z");
            if (DateTimeOffset.UtcNow < DateTimeOffset.Parse("2026-01-01T00:00:00Z") || DateTimeOffset.UtcNow >= until)
                throw new StockFault("Expired", "scope", "委托已失效，须重新授权");
        }
        return new(id, org, subject, owner, duty, grants);
    }

    public bool CanSee(string category) => category is ("finished" or "semi" or "material" or "wip" or "channel1" or "channel2" or "channel3") && Duty switch
    {
        "warehouse" => !category.StartsWith("channel",StringComparison.Ordinal),
        "delegate" or "sales" => category.StartsWith("channel",StringComparison.Ordinal),
        "owner" or "other" or "region" or "finance" => true,
        _ => false
    };

    public string[] Actions(Sheet? task = null)
    {
        var actions = new List<string>();
        if (task == null)
        {
            actions.AddRange(Grants.Where(x => x != "review"));
            if (Grants.Contains("review") && Duty is "finance" or "region")
                actions.AddRange([Duty == "finance" ? "finance" : "approve", "return"]);
        }
        else if (CanSee(task.Plan.Category))
        {
            if (Grants.Contains("detail")) actions.Add("detail");
            if (Grants.Contains("report") && task.CanReport) actions.Add("report");
            if (Grants.Contains("precheck") && task.Plan.Cycle == "first") actions.Add("precheck");
            if (Grants.Contains("review") && task.Reporter != User && User != Owner && task.Finance != User)
            {
                if (Duty == "finance" && task.Status == "accepted") actions.AddRange(["finance","return"]);
                if (Duty == "region" && task.Status == "checked") actions.AddRange(["approve","return"]);
            }
        }
        return actions.ToArray();
    }
}

// All statements use the transaction obtained from the Admin FreeSql unit of work.
internal sealed class Session(MySqlTransaction transaction)
{
    public void Verify()
    {
        if (Read("SELECT @@server_uuid, DATABASE(), CURRENT_USER()", r =>
            r.GetString(0)==Environment.GetEnvironmentVariable("HWJY_A05_UUID") &&
            r.GetString(1)=="admincore_host" && r.GetString(2).StartsWith("a05_app@",StringComparison.Ordinal)).Single() != true)
            throw Access.Denied();
    }

    private MySqlCommand Command(string sql, object?[] args)
    {
        var command = new MySqlCommand(sql, transaction.Connection!, transaction);
        for (int i = 0; i < args.Length; ++i) command.Parameters.AddWithValue("@p"+i, args[i] ?? DBNull.Value);
        return command;
    }

    public int Write(string sql, params object?[] args)
    {
        using var command = Command(sql, args);
        return command.ExecuteNonQuery();
    }

    public List<T> Read<T>(string sql, Func<MySqlDataReader,T> map, params object?[] args)
    {
        using var command = Command(sql,args);
        using var r = command.ExecuteReader();
        List<T> results = [];
        while (r.Read()) results.Add(map(r));
        return results;
    }

    public static string Json<T>(T value) => JsonSerializer.Serialize(value);
    public static T Decode<T>(string value) => JsonSerializer.Deserialize<T>(value) ?? throw new InvalidDataException();
}
