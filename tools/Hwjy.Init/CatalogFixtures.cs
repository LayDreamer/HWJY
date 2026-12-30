using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using ZhonTai.Admin.Domain.User;

// Rehearsal identities only, never part of migration or production seeds.
internal static class CatalogFixtures
{
    internal static void Seed(MySqlConnection conn, Func<string,string> secret)
    {
        using var tx = conn.BeginTransaction();
        new MySqlCommand("""
            INSERT INTO base_org (Id,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted)
            VALUES (726122930110001,0,'样例甲厂','PUB01A',3,1,1,0),(726122930110002,0,'样例乙厂','PUB01B',1,1,2,0)
            """, conn, tx).ExecuteNonQuery();
        foreach (var (name, number, org, max) in new[] { ("pubalpha",1,1,27), ("pubbeta",2,2,27),
                     ("pubview",3,1,23), ("pubnone",4,1,0) })
        {
            using var command = new MySqlCommand("""
                INSERT INTO base_user(Id,UserName,Name,Password,PasswordEncryptType,OrgId,Type,Enabled,IsDeleted)
                VALUES (@id,@name,@name,@hash,1,@org,1,1,0);
                INSERT INTO base_user_org(Id,UserId,OrgId,IsManager) VALUES (@id,@id,@org,0);
                INSERT INTO base_role(Id,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted)
                VALUES (@id,0,@name,@name,2,3,0,10,0);
                INSERT INTO base_user_role(Id,UserId,RoleId) VALUES (@id,@id,@id);
                INSERT INTO base_role_permission(Id,RoleId,PermissionId)
                SELECT @offset+Id,@id,Id FROM base_permission
                WHERE Id=161227168497733 OR Path='/platform/workbench' OR (@max>0 AND
                    (Id IN (161227168763974,726122930100010) OR Id BETWEEN 726122930100020 AND 726122930100000+@max));
                """,conn,tx);
            command.Parameters.AddWithValue("@id", 726122930120000L + number);
            command.Parameters.AddWithValue("@offset", 2000000000000000L * number);
            command.Parameters.AddWithValue("@org", 726122930110000L + org);
            command.Parameters.AddWithValue("@max", max);
            command.Parameters.AddWithValue("@name", name);
            command.Parameters.AddWithValue("@hash",new PasswordHasher<UserEntity>().HashPassword(new UserEntity { UserName = name }, secret(name)));
            command.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
