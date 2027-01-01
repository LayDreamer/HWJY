using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;

namespace ZhonTai.Admin.Core.Db;

/// <summary>Exact release profiles. Never creates history, takes a lock, runs SQL artifacts or repairs data.</summary>
public static class P0ReleasePreflight
{
    // Pin the complete deployment description, including dependency edges, independent of the SQL hashes.
    private static string Digest(string file) => file switch
    {
        "dev-main.json" => "AADF1583961504F93CA3C58B3BE49DCB6B05ADC1FE30A9787BC625559696A705",
        "dev-log.json" => "28AEFC4A0D7D7F0947C1E9173590129C3D98C048C19FB402AB876612F65DFA7E",
        "pub01-main.json" => "8DDA842C54C260D5CB22E3836EFE32F726298B59C4A855CBAB27B840B4F8A425",
        "g2-main.json" => "243D19D89EF00C738036B1CE0BF1D1D000CBC5091F6478886EBFE64DCB0AAEA3",
        "main.v7.json" => "B8EBFDE514D0890F88D0D0492E5825B5A9D07A1C5CDA37E261466ED88DD76CB3",
        "ods.v6.json" => "BEF22BB1FFBE09D24E2F25B5E99A219E7A787B69D630D17E5BA701C4E1131103",
        "manifest.json" => "E86CF9DD59EEFDDFC71AF416C094A2834A62E4994547661C7A3159884AAA39D3",
        _ => throw new InvalidOperationException("Unknown release profile.")
    };

    // These trial descriptions are never eligible for a normal release or for production routing.
    internal sealed record Trial(string Profile, string Digest, string Main, string User, string Log, string Logger, string Migrator);
    internal static Trial Isolated(string file) => file switch
    {
        "i01-a03.json" => new("A03", "B1B5D6DE50C788D8F647953705E0A4A26353759BB68DAF9C3FE58A14813FF9EC", "ct_main", "ct_app@%", "ct_log", "ct_log@%", "ct_migrate@%"),
        "i01-a04.json" => new("A04", "A1170D54EAAB01BC5EEF518FAE7B59E6F7669769892F205787A541EA14AD6C5F", "hwjy_a04_main", "hwjy_a04_app@%", "hwjy_a04_log", "hwjy_a04_log@%", "hwjy_a04_migrate@%"),
        "i01-channel.json" when Environment.GetEnvironmentVariable("HWJY_CHANNEL_LAB") == "synthetic-v1" => new("A05", "E15978EEDF10E3F1D565164E64D94D529F4B83EF258A4D81A487A4F0A5EA7D74", "admincore_host", "a05_app@%", "admincore_host_log", "a05_log@%", "a05_migrate@%"),
        "i01-a05.json" => new("A05", "99D1E6472CADD039FA78A8F74DEB5ED8A1DFC14614807E6515EE284637471E2E", "admincore_host", "a05_app@%", "admincore_host_log", "a05_log@%", "a05_migrate@%"),
        "i01-a06.json" => new("A06", "43A0012A92D76AF221D48B2643F83A33DADAD9CE7E3929146DEBB3645E6EDE28", "hwjy_m02_main", "m02_app@%", "hwjy_m02_log", "m02_log@%", "m02_migrate@%"),
        _ => null
    };

    private static IReadOnlyList<P0MigrationManifestEntry> Read(string path, Trial trial = null)
    {
        var raw = File.ReadAllBytes(path);
        var bytes = Encoding.UTF8.GetString(raw).TrimStart('\uFEFF');
        if (trial == null) raw = Encoding.UTF8.GetBytes(bytes.Replace("\r\n", "\n"));
        if (Convert.ToHexString(SHA256.HashData(raw)) != (trial?.Digest ?? Digest(Path.GetFileName(path))))
            throw new InvalidOperationException("Release manifest drift.");
        var manifest = JsonSerializer.Deserialize<P0MigrationManifest>(bytes, JsonSerializerOptions.Web);
        var root = Path.GetDirectoryName(path)!;
        var entries = manifest.Forward(root);
        foreach (var entry in entries.Where(e => e.RollbackPath != null)) entry.ValidateRollback(root);
        return entries;
    }

    public static string Check(MySqlConnection session, string manifestPath, Guid serverUuid, string database,
        string account, string approvedPrefix = null)
    {
        void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Release preflight rejected: " + reason);
        }
        object Scalar(string sql)
        {
            using var query = new MySqlCommand(sql, session);
            return query.ExecuteScalar();
        }
        long Count(string sql) => Convert.ToInt64(Scalar(sql));
        Require(serverUuid != Guid.Empty && !string.IsNullOrWhiteSpace(database) && !string.IsNullOrWhiteSpace(account)
            && Scalar("select concat(@@server_uuid,'/',database(),'/',current_user())")?.ToString() ==
                $"{serverUuid:D}/{database}/{account}", "identity");
        var path = Path.GetFullPath(manifestPath);
        var profile = Path.GetFileName(path);
        var trial = Isolated(profile);
        if (trial != null)
        {
            var connection = new MySqlConnectionStringBuilder(session.ConnectionString);
            Require(connection.Server == "127.0.0.1" && connection.SslMode == MySqlSslMode.Required &&
                database == trial.Main && (account == trial.Migrator ||
                account == trial.User && Environment.GetEnvironmentVariable("HWJY_I01") == trial.Profile) &&
                (approvedPrefix == null || account == trial.Migrator && approvedPrefix == "20261227.003"), "trial profile");
        }
        var expected = Read(path, trial).ToList();
        if (profile == "main.v7.json")
            expected.InsertRange(0, Read(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(Path.GetDirectoryName(path)) == "access" ? "../../.." : "..", "dev-main.json")));

        if (Count("select count(*) from information_schema.tables where table_schema=database() and table_name='p0_schema_migration' and table_type='BASE TABLE'") == 0)
        {
            Require(Count("select count(*) from information_schema.tables where table_schema=database()") == 0 &&
                Count("select count(*) from information_schema.routines where routine_schema=database()") == 0 &&
                Count("select count(*) from information_schema.events where event_schema=database()") == 0, "untracked objects");
            return "Empty";
        }

        var applied = new HashSet<string>(StringComparer.Ordinal);
        using (var query = new MySqlCommand("select Version,Checksum,Status,FinishedAt,Error from p0_schema_migration order by Id", session))
        using (var reader = query.ExecuteReader())
        {
            while (reader.Read())
            {
                Require(applied.Count < expected.Count, "extra history");
                var next = expected[applied.Count];
                Require(reader.GetString(0) == next.Version && reader.GetString(2) == "Succeeded"
                    && string.Equals(reader.GetString(1), next.Checksum, StringComparison.OrdinalIgnoreCase)
                    && !reader.IsDBNull(3) && reader.IsDBNull(4) && next.DependsOn.All(applied.Contains)
                    && applied.Add(next.Version), "version, order, checksum or status");
            }
        }
        var complete = applied.Count == expected.Count;
        Require(applied.Count > 0 && (complete || expected[applied.Count - 1].Version == approvedPrefix), "unapproved prefix");
        CheckObjects(session, profile, applied);
        return complete ? "Complete" : "Prefix";
    }

    public static void CheckObjects(MySqlConnection session, string profile, IReadOnlySet<string> applied)
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Release preflight rejected: " + reason);
        }
        long Count(string sql)
        {
            using var query = new MySqlCommand(sql, session);
            return Convert.ToInt64(query.ExecuteScalar());
        }
        void Tables(params string[] names)
        {
            foreach (var name in names)
                Require(Count($"select count(*) from information_schema.tables where table_schema=database() and table_name='{name}' and table_type='BASE TABLE'") == 1, $"required release table {name} is missing");
        }
        if (applied.Contains("20260916.002") || applied.Contains("20261227.001"))
            Tables("base_user", "base_permission", "base_api", "base_task", "base_org", "base_role", "base_view",
                "base_permission_api", "base_role_permission", "base_dict", "base_dict_type");
        if (applied.Contains("20261227.002") || applied.Contains("20260916.002"))
            Tables("base_login_log", "base_operation_log");
        if (applied.Contains("20261227.003"))
        {
            Tables("pub_g0_category", "pub_g0_command");
            CheckMenu(726122700000000, "category", 5);
            if (profile is "main.v7.json" or "pub01-main.json")
            {
                Require(Count("select count(*) from base_view where Id=161227168432197 and Enabled=1 and IsDeleted=0") == 1 &&
                    Count("select count(*) from base_permission where Id in (161227168497733,161227168763974) and Enabled=1 and IsDeleted=0") == 2 &&
                    Count("select count(*) from base_permission where Path='/platform/workbench' and Enabled=1 and IsDeleted=0") == 1 &&
                    Count("select count(*) from base_api where Id=373083895201861 and Enabled=1 and IsDeleted=0") == 1, "platform parents");
            }
        }
        if (applied.Contains("20261229.303")) Tables("mkt_ct_case", "mkt_ct_event", "mkt_ct_receipt");
        if (applied.Contains("20261229.403")) Tables("std_ur_scope", "std_ur_line", "std_ur_command", "std_ur_event");
        if (applied.Contains("20261231.701")) Tables("mkt_ch_party","mkt_ch_event","mkt_ch_item","mkt_ch_fact");
        if (applied.Contains("20261229.508")) Tables("mkt_st_source", "mkt_st_task", "mkt_st_history", "mkt_st_receipt", "mkt_st_item");
        if (applied.Contains("20261229.602")) Tables("mkt_cd_head", "mkt_cd_revision", "mkt_cd_grant", "mkt_cd_receipt", "mkt_cd_access");
        if (applied.Contains("20261227.201")) Tables("pub_outbox", "pub_inbox");
        if (applied.Contains("20261229.301"))
        {
            Tables("pub_catalog_item", "pub_catalog_audit");
            CheckMenu(726122930100000, "catalog", 8);
        }
        if (applied.Contains("20261227.102"))
        {
            Tables("pub_worker_lease", "mdm_product", "mdm_mapping_revision", "mdm_product_mapping", "dq_issue", "std_projection_applied");
            Require(Count("select count(*) from base_org where Id in (726122800001001,726122800001002) and IsDeleted=0") == 2 &&
                Count("select count(*) from base_role where Id in (726122800001003,726122800001004) and IsDeleted=0") == 2 &&
                Count("select count(*) from base_dict d join base_dict_type t on d.DictTypeId=t.Id where d.Id in (726122800001021,726122800001022) and d.IsDeleted=0 and t.IsDeleted=0") == 2 &&
                Count("select count(*) from base_view where Id between 726122800000010 and 726122800000013 and ParentId=161227168432197 and IsDeleted=0") == 4, "G1 seeds");
        }
        if (applied.Contains("20261229.115")) Tables("int_nd_policy_log");
        if (applied.Contains("20261229.116"))
            Require(Count("select count(*) from information_schema.routines where routine_schema=database() and routine_name='sp_nd_publish' and routine_type='PROCEDURE'") == 1, "ODS publish");
        if (applied.Contains("20261227.101"))
        {
            Tables("int_source_object", "int_checkpoint", "int_run", "ods_batch", "ods_stage", "ods_observation", "int_projection_work");
            Require(Count("select count(*) from int_checkpoint where source_object_id=0 and scope_key='CENTER'") == 1, "ODS checkpoint");
        }
        void CheckMenu(long key, string module, int size)
        {
            Require(Count($"select count(*) from base_view v join base_permission p on p.ViewId=v.Id where v.Id={key+1} and v.ParentId=161227168432197 and p.Id={key+10} and p.ParentId=161227168763974 and v.IsDeleted=0 and p.IsDeleted=0") == 1 &&
                Count($"select count(*) from base_api where Id={key+30} and ParentId=373083895201861 and Path='{module}' and IsDeleted=0") == 1 &&
                Count($@"select count(*) from base_permission_api r join base_permission p on r.PermissionId=p.Id
                    join base_api a on r.ApiId=a.Id where r.Id between {key+50} and {key+49+size} and r.Id=p.Id+30 and r.Id=a.Id+10
                    and p.ParentId={key+10} and a.ParentId={key+30} and a.Path like '/api/admin/{module}/%'
                    and p.IsDeleted=0 and a.IsDeleted=0") == size, "menu seeds");
        }
    }
}
