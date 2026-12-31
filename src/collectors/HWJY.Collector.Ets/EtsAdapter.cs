using System.Text.Json;
using HWJY.Collector.Offline;

namespace HWJY.Collector.Ets;

// Historical catalogue, ordered keys only. Never interpolate these labels into a query.
public static class EtsKeys
{
    public static readonly IReadOnlyDictionary<string,string> Ordered =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>{
            ["CBO.CBO_Inv"]="CorpCode Code",
            ["APS.APS_Batch"]="CorpCode BatchCode InvCode LineCode",
            ["APS.APS_CodeData"]="CorpCode Code ResCode",
            ["RES.Res_CodeData"]="CorpCode ResCode Code",
            ["RES.Res_CodeRelation"]="ResCode Code",
            ["RES.Res_ResData"]="ResCode",
            ["APS.APS_Bill_Batch_D"]="HCode ResCode AutoCode",
            ["WES.WES_Bill"]="CorpCode Code BizTypeCode",
            ["WES.WES_Bill_D"]="HCode ResCode AutoCode",
            ["WDS.WES_Bill_D"]="CorpCode BillCode Code",
            ["KPS.KPS_Daily"]="CorpCode Code",
            ["KPS.KPS_Vip_Prize"]="Id",
            ["KPS.KPS_Engine_Transaction"]="Id"
        });
    public static string Locate(string partition,IReadOnlyDictionary<string,string> columns,string company)
    {
        if(!Ordered.TryGetValue(partition,out var spec) ||
            !columns.TryGetValue("CorpCode",out var owner) || owner!=company)
            throw new InvalidDataException("ETS.Partition");
        var parts=spec.Split(' ').Select(k=>columns.TryGetValue(k,out var v)&&!string.IsNullOrWhiteSpace(v)
            ? v : throw new InvalidDataException("ETS.Key")).ToArray();
        return JsonSerializer.Serialize(new {partition,company,parts});
    }
}
public sealed class EtsAdapter() : Adapter("Ets",
    new("Product","CorpCode Code SKU Spec","Active Void"),
    new("Production","CorpCode BatchCode InvCode LineCode Product","Active Void","Product"),
    new("Segment","CorpCode ResCode Partition","Active Void"),
    new("Code","CorpCode Code ResCode Partition Level Item Production Charset","Active Void","Segment Production"),
    new("Packing","Parent Child","Active Void","Code"),
    new("Pair","Outer Inner","Active Void","Code"),
    new("Replacement","Old New","Active Void","Code"),
    new("Receipt","CodeRef Production Bill","Recorded Cancelled","Production Code"),
    new("Shipment","CodeRef Channel Bill","Recorded Cancelled","Code"),
    new("Scan","CodeRef","Observed","Code"),
    new("Campaign","RuleVersion","Historical Void"),
    new("Prize","Scan Campaign","Won Cancelled","Scan Campaign"),
    new("Reward","Prize Kind","Recorded Cancelled","Prize"),
    new("Redemption","Reward Evidence","Recorded Cancelled","Reward"))
{
    public static string Search(string raw) => raw.TrimEnd(' ').ToUpperInvariant();
    public static string[] Conflicts(IEnumerable<Row> codes,IEnumerable<string> nanda)
    {
        var other=nanda.ToHashSet(StringComparer.Ordinal);
        return codes.Where(r=>r.Scope.Source=="Ets" && r.Object=="Code" && other.Contains(r.Get("Code")))
            .Select(x=>x.Locator).ToArray();
    }
    private static bool Outlives(Row link,Row code) =>
        code.Until!=null && (link.Until==null || link.Until>code.Until);
    private static int Level(Row r) => Array.IndexOf(new[]{"Case","Box","Bottle","CapOuter","CapInner"},r.Get("Level"));
    public override void Check(Row[] rows,Plan plan,Review review)
    {
        var index=rows.ToLookup(r=>(r.Object,r.Id));
        var company=plan.Scope.Company.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach(var r in rows)
        {
            Row? Find(string type,string id,DateOnly? at=null)
            {
                var match=index[(type,id)].Where(x=>x.From<=(at??r.From))
                    .OrderByDescending(x=>x.Version).FirstOrDefault();
                if(match==null || !match.Active(at??r.From)) {review.Flag(r,"ETS.MissingOrInactive"); return null;}
                return match;
            }
            string F(string key)=>r.Get(key);
            var table=r.Object switch {
                "Product"=>"CBO.CBO_Inv","Production"=>"APS.APS_Batch","Segment"=>"RES.Res_ResData",
                "Code"=>F("Partition"),_=>null };
            if(table!=null)
            {
                if(r.Object is "Code" or "Segment" && F("Partition") is not ("APS.APS_CodeData" or "RES.Res_CodeData"))
                { review.Flag(r,"ETS.Shard"); continue; }
                if(F("CorpCode")!=company || EtsKeys.Locate(table,r.Data,company)!=r.Id)
                    review.Flag(r,"ETS.PhysicalKey");
            }
            if(r.Status is "Void" or "Cancelled") continue;
            if(r.Object=="Replacement" && r.From==DateOnly.MinValue)
            { review.Flag(r,"ETS.InvalidTime"); continue; }
            switch(r.Object)
            {
                case "Production":
                    if(Find("Product",F("Product"))?.Get("Code")!=F("InvCode")) review.Flag(r,"ETS.Product");
                    break;
                case "Code":
                    var segment=EtsKeys.Locate("RES.Res_ResData",r.Data,company);
                    if(Find("Segment",segment)?.Get("Partition")!=F("Partition") || Level(r)<0 || F("Charset")!="UTF-8")
                        review.Flag(r,"ETS.Segment");
                    Find("Production",F("Production"));
                    break;
                case "Packing":
                    var parent=Find("Code",F("Parent"));
                    var child=Find("Code",F("Child"));
                    if(parent!=null && child!=null && (Outlives(r,parent) || Outlives(r,child) || Level(parent)+1!=Level(child) || Level(child)>3 ||
                        parent.Get("Production")!=child.Get("Production"))) review.Flag(r,"ETS.Level");
                    break;
                case "Pair":
                case "Replacement":
                    bool pair=r.Object=="Pair";
                    var a=Find("Code",F(pair?"Outer":"Old"),pair?r.From:r.From.AddDays(-1));
                    var b=Find("Code",F(pair?"Inner":"New"));
                    if(a!=null && b!=null && (a.Id==b.Id || a.Get("Item")!=b.Get("Item") ||
                        a.Get("Production")!=b.Get("Production") ||
                        (pair ? Outlives(r,a)||Outlives(r,b)||Level(a)!=3||Level(b)!=4 : Level(a)!=Level(b))))
                        review.Flag(r,"ETS.Relation");
                    if(!pair && a!=null && a.Until!=r.From &&
                        !index[("Code",a.Id)].Any(x=>x.Status=="Void" && x.From==r.From))
                        review.Flag(r,"ETS.OldStillActive");
                    break;
                case "Receipt":
                    if(Find("Code",F("CodeRef"))?.Get("Production")!=F("Production")) review.Flag(r,"ETS.Receipt");
                    break;
                case "Shipment": case "Scan": Find("Code",F("CodeRef"),r.BusinessDate); break;
                case "Prize": Find("Scan",F("Scan")); Find("Campaign",F("Campaign")); break;
                case "Reward": Find("Prize",F("Prize")); break;
                case "Redemption": Find("Reward",F("Reward")); break;
            }
        }
        foreach(var g in rows.Where(x=>x.Object=="Packing" && x.Status=="Active").GroupBy(x=>x.Get("Child")))
            foreach(var link in g)
                if(g.Any(x=>x.Id!=link.Id && x.Get("Parent")!=link.Get("Parent") && x.Overlaps(link)))
                    review.Flag(link,"ETS.AmbiguousParent");
        foreach(var g in rows.Where(x=>x.Object=="Code").GroupBy(x=>Search(x.Get("Code"))))
            if(g.Select(x=>x.Get("Code")).Distinct().Count()>1) review.Flag(g.First(),"ETS.SearchCollision",false);
    }
}
