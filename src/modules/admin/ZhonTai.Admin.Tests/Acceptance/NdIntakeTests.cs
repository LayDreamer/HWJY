#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using HWJY.Data.Governance;
using Hwjy.Public;
using Hwjy.Public.Contracts;
using MySqlConnector;
using Xunit;

namespace ZhonTai.Admin.Tests.Acceptance;

[Collection("P0T4MySql"), Trait("P0Gate","Required"), Trait("P0Dependency","MySql"), Trait("NdProduct","MySql")]
public sealed class NdIntakeTests
{
    static string Ddl(string path)
    {
        for(var dir=new DirectoryInfo(Directory.GetCurrentDirectory());dir!=null;dir=dir.Parent){
            var file=Path.Combine(dir.FullName,"database","mysql",path);
            if(File.Exists(file))return File.ReadAllText(file).Split("START TRANSACTION;",StringSplitOptions.None)[0];
        }
        throw new FileNotFoundException();
    }

    [P0T4MySqlFact]
    public async Task IsolatedProjectionAndMappingLifecycle()
    {
        var cs=P0MySqlAcceptanceEnvironment.RequireConnection("ADMINCORE_T4_MYSQL");
        using var db=new MySqlConnection(cs);db.Open();
        Assert.Equal("admincore_p0_t4_acceptance",db.Database);
        long Number(string sql)=>Convert.ToInt64(new MySqlCommand(sql,db).ExecuteScalar());
        Assert.Equal(0,Number("""
            SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=database() AND table_name IN
            ('pub_catalog_item','pub_catalog_audit','mdm_nd_run','mdm_nd_mapping','mdm_nd_history')
            """));
        new MySqlCommand(Ddl("dev/pub01.sql")+Ddl("experiments/product/adoption/20261231.951.up.sql"),db).ExecuteNonQuery();
        try{
            var governance=new NdProducts();var writer=new CatalogIntake();
            static (ProductSource,string,string) Line(int id,string pure,int deleted=0)
            {
                var raw=new ProductSource(id,8,2,"测试"+id,"00"+id,null,null,null,"1:4",pure,deleted,1);
                string body=JsonSerializer.Serialize(new {v=raw});
                return (raw,body,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))));
            }
            var time=DateTime.UtcNow;
            var batch=new NdBatch("LOCAL",2,"Nanda-Product-Dev",8,1,time,time,time,3,3,0,new string('A',64),
                [Line(1,"500ml"),Line(2,"?"),Line(3,"200ml",1)]);
            using(var tx=db.BeginTransaction()){
                Assert.Throws<InvalidDataException>(()=>governance.Project(tx,batch with {Expected=4},writer));
                governance.Project(tx,batch,writer);
                tx.Rollback();
            }
            Assert.Equal(0,Number("SELECT COUNT(*) FROM pub_catalog_item"));
            Assert.Equal(0,Number("SELECT COUNT(*) FROM mdm_nd_mapping"));
            using(var tx=db.BeginTransaction()){
                governance.Project(tx,batch,writer);tx.Commit();
            }
            var id=Number("SELECT id FROM mdm_nd_mapping WHERE status='Pending'").ToString();
            var archived=Number("SELECT id FROM mdm_nd_mapping WHERE status='Archived'").ToString();
            Assert.Equal(1,Number("SELECT COUNT(*) FROM pub_catalog_item WHERE Kind='product'"));
            Assert.Equal(1,Number("SELECT COUNT(*) FROM mdm_nd_mapping WHERE normalized_code='002' AND item IS NULL"));
            var unit=Number("SELECT Id FROM pub_catalog_item WHERE Kind='unit'");
            new MySqlCommand($"INSERT INTO pub_catalog_item(Id,SubjectId,OrgId,Kind,Code,Name,Spec,UnitId,Enabled,Revision,CreatedUserId,CreatedTime,IsDeleted) VALUES(81,0,2,'product','KEEP','手工商品','200ml',{unit},1,5,17,UTC_TIMESTAMP(3),0)",db).ExecuteNonQuery();
            string Decide(NdDecision input,long actor,Guid? request=null,long org=2)
            {
                using var connection=new MySqlConnection(cs);connection.Open();
                using var tx=connection.BeginTransaction();
                var value=governance.Decide(tx,org,actor,input,request??Guid.NewGuid(),writer);
                tx.Commit();return value;
            }
            var submit=new NdDecision(id,1,"submit","fixture","200ml","个","81","盒",2);
            Assert.Throws<UnauthorizedAccessException>(()=>Decide(submit,21,org:3));
            Assert.Throws<ArgumentException>(()=>Decide(submit with {Id=archived},21));
            var key=Guid.NewGuid();
            Assert.Equal(id,Decide(submit,21,key));
            Assert.Equal(id,Decide(submit,21,key));
            Assert.Throws<ArgumentException>(()=>Decide(submit with {Spec="300ml"},21,key));
            var approve=new NdDecision(id,2,"approve","fixture");
            Assert.Throws<ArgumentException>(()=>Decide(approve,21));
            using(var check=db.BeginTransaction()){
                Assert.Single(governance.Page(check,2,null,"Outstanding",null,null,1,20,null,null).Rows);
                check.Rollback();
            }
            Decide(approve with {Action="reject"},22);
            Assert.Throws<ArgumentException>(()=>Decide(approve,22));
            Decide(submit with {Revision=3},21);
            var attempts=await Task.WhenAll(Enumerable.Range(1,2).Select(i=>Task.Run(()=>{
                try{Decide(approve with {Revision=4},22);return true;}catch(ArgumentException){return false;}
            })));
            Assert.Single(attempts,x=>x);
            Assert.Equal(1,Number("SELECT COUNT(*) FROM mdm_nd_mapping WHERE item=81 AND rev=5 AND factor=2"));
            Assert.Equal(1,Number("SELECT COUNT(*) FROM pub_catalog_item WHERE Id=81 AND Name='手工商品' AND Revision=5"));
            using(var tx=db.BeginTransaction()){
                var view=governance.Page(tx,2,null,null,null,id,1,1,null,null);
                Assert.Equal(5,view.History.Length);
                Assert.True(governance.Governed(tx,2,81));
                tx.Commit();
            }
            Decide(new(id,5,"hold","fixture"),21);
            Assert.Equal(0,Number("SELECT COUNT(*) FROM pub_catalog_item WHERE Id=81 AND Enabled=1"));
            Assert.Equal(0,Number("SELECT COUNT(*) FROM mdm_nd_mapping WHERE item=81"));
            Decide(submit with {Revision=6},21);
            Assert.Throws<ArgumentException>(()=>Decide(approve with {Revision=7},21));
            Decide(approve with {Revision=7},22);
            Assert.Equal(1,Number("SELECT COUNT(*) FROM mdm_nd_mapping WHERE item=81 AND rev=8"));
            Assert.Equal(1,Number("SELECT COUNT(*) FROM pub_catalog_item WHERE Id=81 AND Enabled=1 AND Revision=7 AND Name='手工商品'"));
        }finally{
            new MySqlCommand("DROP TABLE mdm_nd_history,mdm_nd_mapping,mdm_nd_run,pub_catalog_audit,pub_catalog_item",db).ExecuteNonQuery();
        }
    }
}
