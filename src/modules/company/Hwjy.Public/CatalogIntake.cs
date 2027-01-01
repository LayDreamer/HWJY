using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Hwjy.Public.Contracts;

namespace Hwjy.Public;

// All catalog changes belong to Public and share the caller's active transaction.
public sealed class CatalogIntake : ICatalogIntake
{
    private static DbCommand Command(DbTransaction tx, string sql, params object?[] values)
    {
        var cmd=tx.Connection!.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText=sql;
        for(int i=0;i<values.Length;i++){
            var p=cmd.CreateParameter();p.ParameterName="@v"+i;p.Value=values[i]??DBNull.Value;cmd.Parameters.Add(p);
        }
        return cmd;
    }
    static void Audit(DbTransaction tx,long org,long actor,long id,string op,int rev)
    {
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"ND/{org}/{actor}/{id}/{op}/{rev}")));
        using var a=Command(tx,"""
          INSERT INTO pub_catalog_audit(RequestId,Digest,SubjectId,OrgId,ActorId,ItemId,Kind,Operation,Revision,OccurredUtc)
          SELECT @v0,@v0,0,@v1,@v2,Id,Kind,@v4,Revision,UTC_TIMESTAMP(3) FROM pub_catalog_item
          WHERE Id=@v3 AND OrgId=@v1 AND SubjectId=0 AND Revision=@v5
          """,hash,org,actor,id,op,rev);
        if(a.ExecuteNonQuery()!=1)throw new InvalidOperationException();
    }
    public long Adopt(DbTransaction tx,long org,long actor,string code,string name,string spec,string unit,long? match)
    {
        if(new[]{name,spec,unit}.Any(s=>string.IsNullOrWhiteSpace(s)||s.Length>60||s.Any(char.IsControl)))throw new ArgumentException();
        if(match!=null){
            using var find=Command(tx,"""
              SELECT p.Id FROM pub_catalog_item p JOIN pub_catalog_item u ON u.Id=p.UnitId AND u.OrgId=p.OrgId AND u.SubjectId=p.SubjectId
              WHERE p.Id=@v0 AND p.SubjectId=0 AND p.OrgId=@v1 AND p.Kind='product' AND p.Enabled AND NOT p.IsDeleted
              AND u.Kind='unit' AND u.Enabled AND NOT u.IsDeleted AND BINARY p.Spec=@v2 AND BINARY u.Name=@v3 FOR UPDATE
              """,match,org,spec,unit);
            return find.ExecuteScalar() is long item ? item : throw new ArgumentException();
        }
        long Create(string kind,string itemCode,string title,string detail,long? unitId)
        {
            using var next=Command(tx,"SELECT UUID_SHORT() & 9223372036854775807");
            long id=Convert.ToInt64(next.ExecuteScalar());
            using var add=Command(tx,"""
              INSERT INTO pub_catalog_item(Id,SubjectId,OrgId,Kind,Code,Name,Spec,UnitId,Enabled,Revision,CreatedUserId,CreatedTime,IsDeleted)
              VALUES(@v0,0,@v1,@v2,@v3,@v4,@v5,@v6,1,1,@v7,UTC_TIMESTAMP(3),0)
              """,id,org,kind,itemCode,title,detail,unitId,actor);
            add.ExecuteNonQuery();Audit(tx,org,actor,id,"create",1);return id;
        }
        using var existing=Command(tx,"""
          SELECT Id FROM pub_catalog_item WHERE SubjectId=0 AND OrgId=@v0 AND Kind='product'
          AND (Code=@v1 OR Name=@v2) FOR UPDATE
          """,org,code,name);
        if(existing.ExecuteScalar()!=null)throw new ArgumentException();
        using var units=Command(tx,"""
          SELECT Id FROM pub_catalog_item WHERE SubjectId=0 AND OrgId=@v0 AND Kind='unit'
          AND BINARY Name=@v1 AND Enabled AND NOT IsDeleted ORDER BY Id LIMIT 2 FOR UPDATE
          """,org,unit);
        long? uid=null;
        using(var rows=units.ExecuteReader()){
            if(rows.Read())uid=rows.GetInt64(0);
            if(rows.Read())throw new ArgumentException();
        }
        uid??=Create("unit","UN_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(unit)))[..16],unit,"",null);
        return Create("product",code,name,spec,uid);
    }
    public void RestoreHeld(DbTransaction tx,long org,long actor,long item,string spec,string unit)
    {
        using var update=Command(tx,"""
          UPDATE pub_catalog_item p JOIN pub_catalog_item u ON u.Id=p.UnitId AND u.OrgId=p.OrgId AND u.SubjectId=p.SubjectId
          JOIN pub_catalog_audit a ON a.ItemId=p.Id AND a.OrgId=p.OrgId AND a.Revision=p.Revision AND a.Operation='disable'
          SET p.Enabled=1,p.Revision=p.Revision+1,p.ModifiedUserId=@v0,p.ModifiedTime=UTC_TIMESTAMP(3)
          WHERE p.Id=@v1 AND p.OrgId=@v2 AND p.SubjectId=0 AND p.Kind='product' AND NOT p.Enabled AND NOT p.IsDeleted
          AND u.Kind='unit' AND u.Enabled AND NOT u.IsDeleted AND BINARY p.Spec=@v3 AND BINARY u.Name=@v4
          """,actor,item,org,spec,unit);
        if(update.ExecuteNonQuery()!=1)throw new ArgumentException();
        using var rev=Command(tx,"SELECT Revision FROM pub_catalog_item WHERE Id=@v0",item);
        Audit(tx,org,actor,item,"enable",Convert.ToInt32(rev.ExecuteScalar()));
    }
    public void Withdraw(DbTransaction tx,long org,long actor,long item)
    {
        using var update=Command(tx,"""
          UPDATE pub_catalog_item SET Enabled=0,Revision=Revision+1,ModifiedUserId=@v0,ModifiedTime=UTC_TIMESTAMP(3)
          WHERE Id=@v1 AND OrgId=@v2 AND SubjectId=0 AND Kind='product' AND Enabled AND NOT IsDeleted
          """,actor,item,org);
        if(update.ExecuteNonQuery()==1){
            using var rev=Command(tx,"SELECT Revision FROM pub_catalog_item WHERE Id=@v0",item);
            Audit(tx,org,actor,item,"disable",Convert.ToInt32(rev.ExecuteScalar()));
        }
    }
}
