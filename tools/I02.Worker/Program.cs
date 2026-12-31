using HWJY.Data;
using HWJY.Data.Data01;
using HWJY.Data.Contracts.Data01;
using HWJY.Collector.Core;
using MySqlConnector;
using System.Text.Json;
using System.Security.Cryptography;

if(args is not ["publish"] || Environment.GetEnvironmentVariable("HWJY_I02")!="split-v1" ||
   Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")!=null ||
   Environment.GetEnvironmentVariable("HWJY_G1_LOCAL")!=null) return 2;
try
{
    var config=JsonSerializer.Deserialize<Access>(Console.ReadLine()!,JsonSerializerOptions.Web)!;
    if(config.Port is <46000 or >47000 || config.Uuid==Guid.Empty || config.Password.Length<16) return 2;
    foreach(int index in new[]{1,2})
    {
        string org=(70+index).ToString(),instance="S"+index,target="SKU"+index,code=index==1?"00018":"00017";
        using var data=new LocalData(new LocalTrial(config,index));
        var governance=new Governance(data);
        var maker=new Scope("T1",org,"maker",["read","edit"]);
        var reviewer=new Scope("T1",org,"review",["read","approve"]);
        var producer=new Scope("T1",org,"worker",["read","run","products"]);
        var product=new Rule("Object","Product",target,"2020-01-01T00:00:00Z","2099-01-01T00:00:00Z",
            "Nanda",instance,Basis:"Trial",Name:target);
        foreach(var rule in new[]{product,product with { Kind="Mapping",Key="1",Code=code },
            product with {Kind="Unit",Spec="B12",Unit="箱",Code="瓶",Numerator=12}})
        {
            var response=governance.Change(maker,new("Submit","","trial",[rule]),Guid.NewGuid());
            string id=JsonSerializer.SerializeToElement(response).GetProperty("ids")[0].GetString()!;
            governance.Change(reviewer,new("Approve",id,"trial"),Guid.NewGuid());
        }
        // Synthetic vouchers only. They have no inventory or entitlement effect.
        var rows=Enumerable.Range(1,201).Select(n=>new Governance.Voucher(n,n==200?"2":"1",code,
            "B12","箱",1,"SIM-"+index+"-"+n,DateTimeOffset.UnixEpoch.AddYears(56))).ToArray();
        string hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rows,JsonSerializerOptions.Web)));
        // D01 scope_version_id is global across organizations, unlike a business order number.
        var batch=9000+index;
        governance.ProjectTrial(producer,instance,batch,rows.Length,hash,rows);
        var feed=new BatchFeed(data,producer);
        var progress=feed.Step(new("Nanda",instance,1,batch.ToString(),"Marketing",true));
        if(progress.Complete || progress.Governed!=200) return 3;
        progress=feed.Step(progress.Version.Key);
        if(!progress.Complete || progress.Governed!=201) return 4;
        Console.WriteLine($"Scope {org} published {progress.Governed} revision {progress.Version.Revision}");
    }
    return 0;
}
catch(Exception e)
{
    Console.Error.WriteLine(e is MySqlException sql?"SQL "+sql.Number:e is Reject?e.Message:e.GetType().Name);
    return 1;
}
record Access(uint Port,Guid Uuid,string Password);
sealed class LocalTrial(Access access,int index):ICollectionRuntime
{
    public RuntimeSettings Settings {get;}=new(70+index,0,0,"collect02_main","","",[],new());
    public int ApiPort=>0;
    public bool Local=>true;
    public bool Extended=>false;
    public string TargetPrefix=>"collect02";
    public string Connection(string db,string account)=>db==Settings.Main && account=="g1_govern" ?
        new MySqlConnectionStringBuilder{Server="127.0.0.1",Port=access.Port,Database=db,
            UserID="i02_worker",Password=access.Password,SslMode=MySqlSslMode.Required,ConnectionTimeout=3}.ConnectionString:throw Deny();
    public void Verify(MySqlConnection c,string db,string account,MySqlTransaction? tx=null)
    {
        _=Connection(db,account);
        using var command=new MySqlCommand("SELECT @@server_uuid=@id AND DATABASE()='collect02_main' AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='i02_worker'",c,tx);
        command.Parameters.AddWithValue("@id",access.Uuid.ToString());
        if(Convert.ToInt32(command.ExecuteScalar())!=1) throw Deny();
    }
    static InvalidOperationException Deny()=>new("I02.WorkerScope");
    public IReadRoster Roster=>throw Deny();
    public Guid Server(SourceProfile p)=>throw Deny();
    public string Family(SourceProfile p)=>throw Deny();
    public string Group(SourceProfile p)=>throw Deny();
    public void Probe(string phase)=>throw Deny();
    public SourceProfile Source(string alias)=>throw Deny();
    public SourceProfile Legacy(SourceProfile profile,string hash)=>throw Deny();
    public MySqlConnection Reader(SourceProfile source)=>throw Deny();
    public MySqlConnection Agent(SourceProfile source)=>throw Deny();
    public MySqlConnection Open(string db,string account)=>throw Deny();
}
