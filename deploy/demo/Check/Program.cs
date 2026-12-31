using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,UseProxy=false});
var checks=new (int port,string actor,string[] calls)[]{
    (18492,"operator",["nanda/catalog|{}","nanda/board|{\"source\":\"master\",\"page\":1,\"size\":10}","nanda/runs?source=product","nanda/products?source=product","nanda/unified?source=product"]),
    (42010,"ctalpha",["code-trace/scope|{}"]),
    (42020,"maker",["unit-review/scope|{}"]),
    (42030,"owner",["stocktake/scope","channel/scope","integration/scope"]),
    (42040,"editor",["campaign-design/scope"]),
    (42050,"catalogdemo",["catalog/scope"]),
    (19641,"data01",["me","query|{\"view\":\"facts\",\"size\":10}"])};
int errors=0;
foreach(var (port,actor,calls) in checks){
    if(args.Length>0&&!args.Contains(actor))continue;
    var root=$"http://127.0.0.1:{port}/api/";
    var secret=File.ReadAllText("/keys/"+actor);
    client.DefaultRequestHeaders.Authorization=null;
    try{
        if(port!=19641){
            root+="admin/";
            using var login=await client.PostAsJsonAsync(root+"auth/login",new{userName=actor,password=secret,accountType=1});
            using var auth=JsonDocument.Parse(await login.Content.ReadAsStreamAsync());
            var result=auth.RootElement;
            if(!result.TryGetProperty("success",out var ok)||ok.ValueKind!=JsonValueKind.True){
                Console.WriteLine($"{port} login rejected {(int)login.StatusCode} {Reason(result)}");errors++;continue;
            }
            secret=result.GetProperty("data").GetProperty("accessToken").GetString();
        }else root+="data01/v1/";
        client.DefaultRequestHeaders.Authorization=new("Bearer",secret);
        foreach(var q in calls){
            var path=q.Split('|')[0];
            using var resp=q.Contains('|')?await client.PostAsync(root+path,new StringContent(q.Split('|')[1],System.Text.Encoding.UTF8,"application/json")):await client.GetAsync(root+path);
            try{
                using var json=JsonDocument.Parse(await resp.Content.ReadAsStreamAsync());
                var value=json.RootElement;
                var passed=resp.IsSuccessStatusCode&&value.TryGetProperty("data",out var d)&&d.ValueKind!=JsonValueKind.Null&&(!value.TryGetProperty("success",out var ok)||ok.ValueKind==JsonValueKind.True);
                if(!passed) errors++;
                Console.WriteLine($"{port} {path} {(int)resp.StatusCode} {passed} "+(passed?"":Reason(value)));
            }catch(JsonException){Console.WriteLine($"{port} {path} {(int)resp.StatusCode} non-json");errors++;}
        }
    }catch(Exception ex){Console.WriteLine($"{port} {ex.GetType().Name}");errors++;}
}
return errors;
static string Reason(JsonElement v){
    if(v.ValueKind!=JsonValueKind.Object)return "shape";
    return string.Join(' ',v.EnumerateObject().Where(p=>p.Name is "msg" or "message" or "code" or "errorCode").Select(p=>p.Value.ToString()).Where(s=>System.Text.RegularExpressions.Regex.IsMatch(s,@"^[\u4e00-\u9fffA-Za-z .0-9_，。！-]{1,65}$")));
}
