using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HWJY.Data.Contracts.Data01;
using HWJY.Data.UnitReview;

namespace HWJY.Data.Data01;

public sealed class Reject(string reason) : Exception(reason);
public sealed partial class Governance(LocalData data, CaptureScope? capture=null) : IData01
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static string Encode(object x) => JsonSerializer.Serialize(x,Json);
    internal static string Hash(string x) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(x)));
    internal static void Need(bool condition, string code)
    {
        if(!condition) throw new Reject(code);
    }
    private static void Permit(Scope s,string grant)
    {
        Need(s.Grants!=null && Valid(s.Tenant) && Valid(s.Org) && Valid(s.Actor) && s.Grants.Contains("read") && s.Grants.Contains(grant),"Forbidden");
    }
    internal static bool Valid(string? value) => value != null && Regex.IsMatch(value,@"\A[\p{L}0-9._/-]{1,40}\z");
    internal static DateTime Time(string text)
    {
        Need(text != null && Regex.IsMatch(text,@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,6})?(Z|[+-]\d\d:\d\d)$"),"TimeZone");
        Need(DateTimeOffset.TryParse(text,CultureInfo.InvariantCulture,DateTimeStyles.None,out var value)
            && value.Ticks%10==0 && value.Year is > 1000 and < 9999,"Time");
        return value.UtcDateTime;
    }
    internal sealed record Entry(string Id,Rule Rule,string State,string Maker,string? Reviewer,string? Revision)
    {
        public bool Active(DateTime at) => State=="Approved" && Time(Rule.From)<=at && at<Time(Rule.Until);
    }
    private static List<Entry> Entries(Sql db,Scope s) => db.Read("""
        SELECT id,spec,state,maker,reviewer,revision FROM mdm_d01_rule WHERE tenant=@p0 AND org=@p1 ORDER BY id DESC
        """,r=>new Entry(r.GetInt64(0).ToString(),JsonSerializer.Deserialize<Rule>(r.GetString(1),Json)!,
            r.GetString(2),r.GetString(3),Sql.Optional(r,4),Sql.Optional(r,5)),s.Tenant,s.Org);

    internal static string Identity(Rule r) => Hash(Encode(r.Kind switch {
        "Object" => new[]{r.Kind,r.ObjectType,r.Target},
        "Mapping" => [r.Kind,r.Source,r.Instance,r.ObjectType,r.Key],
        "Unit" => [r.Kind,r.ObjectType,r.Target,r.Spec,r.Unit],
        "Field" => [r.Kind,r.Source,r.Instance,r.ObjectType,r.Field],
        "Merge" => [r.Kind,r.ObjectType,r.Key,r.Target],
        _ => throw new Reject("RuleKind")
    }));
    internal static void Validate(Rule r)
    {
        Need(r is not null,"Rule");
        Need(r!.ObjectType is "Product" or "Spec" or "Uom" or "Org" or "Dealer" or "Store" or "Warehouse"
            or "Region" or "Person" or "Batch","ObjectType");
        Need(Valid(r.Target) && Valid(r.Basis) && Time(r.From)<Time(r.Until),"PeriodOrBasis");
        Need(r.Kind=="Unit" || (r.Source is "Nanda" or "ETS" or "NC" or "EAS" or "OA") && Valid(r.Instance),"Source");
        switch(r.Kind)
        {
            case "Object": Need(Valid(r.Name),"Name"); break;
            case "Merge": Need(Valid(r.Key) && r.Key!=r.Target,"Merge"); break;
            case "Mapping":
                Need(Valid(r.Key) && Valid(r.Code) && r.Method is "Manual" or "Exact" or "Rule" or "Candidate","Mapping");
                if(!string.IsNullOrEmpty(r.Spec)) Need(Valid(r.Spec),"Spec");
                if(r.Method=="Exact") Need(r.Code==r.Target,"Exact");
                break;
            case "Unit":
                Need(r.ObjectType=="Product" && Valid(r.Unit) && Valid(r.Spec) && Valid(r.Code) &&
                    r.Numerator is >0 and <=1000000 && r.Denominator is >0 and <=1000000 &&
                    decimal.Round(r.Numerator/r.Denominator,4)*r.Denominator==r.Numerator,"Factor");
                break;
            case "Field":
                Need(Valid(r.Field) && r.Conversion is "Text" or "Integer" or "Enum" or "Code" or "Money" or "Quantity" or "Date" or "Instant","Conversion");
                if(r.Conversion is "Enum" or "Code")
                    Need(r.Dictionary is {Count:>0 and <=100} && r.Dictionary.All(x=>Valid(x.Key)&&Valid(x.Value)),"Dictionary");
                break;
            default: throw new Reject("RuleKind");
        }
    }
    private static string Submit(Sql db,Scope s,Rule rule)
    {
        Validate(rule);
        db.Write("""
            INSERT INTO mdm_d01_rule(tenant,org,kind,identity_key,target,valid_from,valid_to,state,maker,spec)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,'Pending',@p7,@p8)
            """,s.Tenant,s.Org,rule.Kind,Identity(rule),rule.Target,Time(rule.From),Time(rule.Until),s.Actor,Encode(rule));
        return db.Number("SELECT LAST_INSERT_ID()").ToString();
    }
    private static long Lock(Sql db,Scope s) => db.Read("""
        SELECT revision FROM mdm_d01_scope WHERE tenant=@p0 AND org=@p1 FOR UPDATE
        """,r=>r.GetInt64(0),s.Tenant,s.Org).SingleOrDefault(-1);
    public object Change(Scope scope, Change input, Guid request)
    {
        var s=scope;
        var c=input;
        Permit(s,c.Action switch {
            "Approve" or "Return" or "Expire" or "Close" or "Review" => "approve",
            "Check" or "Retest" or "Rebuild" => "run",
            _ => "edit"
        });
        Need(request!=Guid.Empty && Valid(c.Evidence) && (c.Id=="" || Valid(c.Id)),"Evidence");
        var digest=Hash(Encode(c));
        return data.Transact<object>(db=>{
            var rev=Lock(db,s);
            Need(rev>=0,"Forbidden");
            var prior=db.Read("""
                SELECT digest,result FROM std_d01_audit WHERE tenant=@p0 AND org=@p1 AND actor=@p2 AND request_id=@p3
                """,r=>(hash:r.GetString(0),result:r.GetString(1)),s.Tenant,s.Org,s.Actor,request.ToString()).SingleOrDefault();
            if(prior.hash!=null)
            {
                Need(digest==prior.hash,"RequestConflict");
                return JsonSerializer.Deserialize<JsonElement>(prior.result);
            }
            string[] ids=[c.Id];
            Entry? previous=null;
            switch(c.Action)
            {
                case "Submit":
                    Need(c.Rules is {Length:>0 and <=200} && c.Rules.All(x=>x!=null),"BatchSize");
                    ids=c.Rules!.Select(x=>Submit(db,s,x)).ToArray();
                    break;
                case "Withdraw":
                    previous=Entries(db,s).SingleOrDefault(x=>x.Id==c.Id)??throw new Reject("NotFound");
                    Need(previous.Maker==s.Actor && previous.State=="Pending","State");
                    Need(db.Write("""
                        UPDATE mdm_d01_rule SET state='Withdrawn' WHERE tenant=@p0 AND org=@p1
                        AND id=@p2 AND maker=@p3 AND state='Pending' AND reviewer IS NULL
                        """,s.Tenant,s.Org,c.Id,s.Actor)==1,"State");
                    break;
                case "Approve": case "Return": case "Expire":
                    var all=Entries(db,s);
                    var current=all.SingleOrDefault(x=>x.Id==c.Id)??throw new Reject("NotFound");
                    Need(current.Maker!=s.Actor,"FourEyes");
                    previous=current;
                    var rule=current.Rule;
                    var end=Time(rule.Until);
                    string state;
                    if(c.Action=="Expire")
                    {
                        Need(current.State=="Approved","State");
                        end=Time(c.At!);
                        Need(end>Time(rule.From) && end<Time(rule.Until) && end>=DateTime.UtcNow,"Expiry");
                        rule=rule with {Until=c.At!};
                        state="Approved";
                    }
                    else
                    {
                        Need(current.State=="Pending","State");
                        state=c.Action=="Return"?"Returned":"Approved";
                        if(state=="Approved")
                        {
                            Need(!all.Any(x=>x.State=="Approved" && Identity(x.Rule)==Identity(rule)
                                && MappingService.Overlaps(Time(x.Rule.From),Time(x.Rule.Until),Time(rule.From),end)),"Overlap");
                            bool Covers(string id)=>all.Any(x=>x.Rule.Kind=="Object" && x.Rule.Target==id &&
                                x.Rule.ObjectType==rule.ObjectType && x.Active(Time(rule.From)) && Time(x.Rule.Until)>=end);
                            if(rule.Kind is "Unit" or "Mapping" or "Merge") Need(Covers(rule.Target),"ObjectMissing");
                            if(rule.Kind=="Merge") Need(Covers(rule.Key),"ObjectMissing");
                        }
                    }
                    if(state=="Approved")
                    {
                        rev++;
                        db.Write("UPDATE mdm_d01_scope SET revision=@p2 WHERE tenant=@p0 AND org=@p1",s.Tenant,s.Org,rev);
                    }
                    db.Write("""
                        UPDATE mdm_d01_rule SET state=@p0,reviewer=@p1,revision=@p2,valid_to=@p3,spec=@p4 WHERE id=@p5
                        """,state,s.Actor,state=="Approved"?rev:null,end,Encode(rule),current.Id);
                    break;
                case "Review":
                    Need(db.Write("""
                        UPDATE std_d01_check SET reviewer=@p0 WHERE id=@p1 AND tenant=@p2 AND org=@p3 AND maker<>@p0 AND reviewer IS NULL
                        """,s.Actor,c.Id,s.Tenant,s.Org)==1,"Review");
                    break;
                case "Rebuild":
                    // A scoped version barrier allows a deliberate new projection for comparison.
                    Need(db.Number("SELECT COUNT(*) FROM std_d01_fact WHERE tenant=@p0 AND org=@p1 AND batch=@p2",s.Tenant,s.Org,c.Id)>0,"NotFound");
                    db.Write("UPDATE mdm_d01_scope SET revision=@p2 WHERE tenant=@p0 AND org=@p1",s.Tenant,s.Org,++rev);
                    break;
                case "Check": ids=[Check(db,s,c.Id)]; break;
                default: Handle(db,s,c); break;
            }
            var result=new {ids,version=rev.ToString(),action=c.Action,request=request.ToString(),details=c.Rules,previous,until=c.At};
            db.Write("""
                INSERT INTO std_d01_audit(tenant,org,actor,request_id,digest,action,ref_id,evidence,result)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8)
                """,s.Tenant,s.Org,s.Actor,request.ToString(),digest,c.Action,ids[0],c.Evidence,Encode(result));
            return result;
        });
    }
}
