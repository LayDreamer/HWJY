using System.Text.Json;
using MySqlConnector;

static void Require(bool ok){if(!ok)throw new InvalidOperationException();}
var dir=Environment.GetEnvironmentVariable("TEST_SECRETS")!;
var scope=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"fixture.json"))).RootElement;
var uuid=Guid.Parse(scope.GetProperty("uuid").GetString()!);
MySqlConnection Open(string user,string db)
{
    var config=new MySqlConnectionStringBuilder{
        Server="127.0.0.1",Port=33347,UserID=user,Database=db,Pooling=false,
        Password=File.ReadAllText(Path.Combine(dir,user)),PersistSecurityInfo=true,
        SslMode=MySqlSslMode.VerifyCA,SslCa=Path.Combine(dir,"ca.pem")};
    var c=new MySqlConnection(config.ConnectionString);
    c.Open();
    Require(Guid.Parse(new MySqlCommand("SELECT @@server_uuid",c).ExecuteScalar()!.ToString()!)==uuid);
    return c;
}
static string Read(MySqlConnection c,string query)=>new MySqlCommand(query,c).ExecuteScalar()!.ToString()!;
using var from=Open("nd_project","nd_product_ods");
using var to=Open("nd_fault","nd_synthetic");
void CheckOnce()
{
    Require(Read(to,"SELECT COUNT(*) FROM pub_inbox")=="1");
    Require(Read(to,"SELECT COUNT(*) FROM pub_outbox WHERE status='Succeeded'")=="1");
    Require(Read(to,"SELECT COUNT(*) FROM pub_catalog_item WHERE Kind='product'")=="65");
    Require(Read(to,"SELECT COUNT(*) FROM mdm_nd_history")=="65");
}
try{
    await NdDelivery.Process(from,to,scope,s=>{if(s=="Receipt")throw new IOException("BeforeAck");});
    throw new InvalidOperationException("Expected fault");
}catch(IOException e)when(e.Message=="BeforeAck"){
    CheckOnce();
    Require(Read(from,"SELECT state FROM int_projection_work")=="Pending");
    Console.WriteLine("PASS C06 interrupted after durable write, receipt Pending");
}
await NdDelivery.Process(from,to,scope,_=>{});
CheckOnce();
Require(Read(from,"SELECT state FROM int_projection_work")=="Confirmed");
Console.WriteLine("PASS C06 replay confirmed, one Inbox, 65 products and 65 versions");
