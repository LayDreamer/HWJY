using System.Text.Json;
using MySqlConnector;

static void Require(bool ok){if(!ok)throw new InvalidDataException();}
var stage="Identity";
try{
    var state=Path.GetFullPath("../Runtime/Product");
    Require(state==Path.GetFullPath(Path.Combine(Environment.GetEnvironmentVariable("HWJY_ND_TASK_ROOT") ?? throw new InvalidDataException(),"Runtime","Product")));
    string Secret(string path)=>File.ReadAllText(Path.Combine(state,path)).Trim();
    JsonElement Config(string file)=>JsonDocument.Parse(Secret(file)).RootElement;
    var main=Config("Stack/.pub01/identity.json");var ods=Config("ods.json");var scope=Config("intake.json");
    var project=main.GetProperty("project").GetString()!;
    Require(System.Text.RegularExpressions.Regex.IsMatch(project,"^hwjyt[a-f0-9]{32}$") && ods.GetProperty("project").GetString()=="hwjyndproduct01ods");
    MySqlConnection Open(JsonElement proof,string db,string user,string file,uint port){
        var b=new MySqlConnectionStringBuilder{Server="127.0.0.1",Database=db,UserID=user,Password=Secret(file),Port=port,
            SslMode=MySqlSslMode.VerifyCA,SslCa=Path.Combine(state,port==33307?"main-ca.pem":"ods/ca.pem"),PersistSecurityInfo=true};
        var c=new MySqlConnection(b.ConnectionString);c.Open();
        Require(Convert.ToInt32(new MySqlCommand("SELECT @@server_uuid=@uuid AND CURRENT_USER()=@who AND @@port=@port",c)
            {Parameters={new("@uuid",proof.GetProperty("serverUuid").GetString()),new("@who",user+"@%"),new("@port",(int)port)}}.ExecuteScalar())==1);
        return c;
    }
    using var from=Open(ods,"nd_product_ods","nd_project","ods/nd_project",33327);
    using var to=Open(main,"admincore_host","hwjy_app","Stack/.pub01/"+project+"/app",33307);
    await NdDelivery.Process(from,to,scope,value=>stage=value);
    return 0;
}catch(Exception e){
    Console.Error.WriteLine($"{stage} {e.GetType().Name} {e.GetBaseException().GetType().Name} {(e.GetBaseException() as MySqlException)?.Number} at {new System.Diagnostics.StackTrace(e,true).GetFrames().LastOrDefault()?.GetFileLineNumber()}");
    return 1;
}
