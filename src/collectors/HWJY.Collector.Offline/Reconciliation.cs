namespace HWJY.Collector.Offline;

public sealed record Mapping(Identity Nc,Identity Eas,string First,string Last);
public sealed record Evidence(Identity Scope,string Document,string Line,string Period,DateOnly Date,
    string Currency,string LocalCurrency,string Amount,string Home,string Quantity,string Unit,
    string Original,string OriginalLine,string State,string Locator,int Version,string? Voucher)
{
    // Use one comparable business line, never both debit and credit as two sales.
    public static Evidence From(Row head,Row line,Row? voucher=null)
    {
        bool nc=head.Scope.Source=="Nc";
        if(head.Scope!=line.Scope || (nc ? head.Object!="Voucher" || line.Object!="Entry" :
            head.Scope.Source!="Eas" || head.Object!="Document" || line.Object!="Detail") ||
            head.Id!=line.Get(head.Object) || head.Version.ToString()!=line.Get("HeaderVersion") ||
            (voucher!=null && (voucher.Scope!=head.Scope || voucher.Object!="Voucher" ||
                voucher.Get("Document")!=head.Id))) throw new InvalidDataException("Pair.Link");
        return new(head.Scope,nc?head.Get("Document"):head.Get("Number"),nc?line.Get("OriginalLine"):line.Get("Line"),
            head.Get("Period"),head.BusinessDate,head.Get("Currency"),head.Get("LocalCurrency"),
            line.Get("Amount"),line.Get("LocalAmount"),line.Get("Quantity"),line.Get("Unit"),
            head.Original,line.Get("OriginalLine"),line.Status=="Cancelled"?"Cancelled":head.Status,
            line.Locator,head.Version,nc?head.Locator:voucher?.Locator);
    }
}
public sealed record Finding(Evidence? Nc,Evidence? Eas,string[] Reasons);
public static class Reconciliation
{
    public static Finding[] Compare(IEnumerable<Evidence> input,Mapping scope)
    {
        if(scope.Nc==null || scope.Eas==null || scope.Nc.Source!="Nc" || scope.Eas.Source!="Eas" || !Adapter.Period(scope.First) ||
            !Adapter.Period(scope.Last) || string.CompareOrdinal(scope.First,scope.Last)>0)
            throw new InvalidDataException("Pair.Scope");
        var all=input.ToArray();
        if(all.Any(x=>(x.Scope!=scope.Nc && x.Scope!=scope.Eas) || !Adapter.Period(x.Period) ||
            string.CompareOrdinal(x.Period,scope.First)<0 || string.CompareOrdinal(x.Period,scope.Last)>0 ||
            string.IsNullOrWhiteSpace(x.Document) || string.IsNullOrWhiteSpace(x.Line)))
            throw new InvalidDataException("Pair.Range");
        var result=new List<Finding>();
        var nc=all.Where(x=>x.Scope==scope.Nc).ToLookup(x=>(x.Document,x.Line));
        var eas=all.Where(x=>x.Scope==scope.Eas).ToArray();
        var counts=eas.ToLookup(x=>(x.Document,x.Line));
        var paired=new HashSet<Evidence>();
        foreach(var e in eas)
        {
            var reasons=new List<string>();
            bool reversal=e.State is "Reversed" or "Returned" or "Red";
            var key=reversal?(e.Original,e.OriginalLine):(e.Document,e.Line);
            var matches=nc[key].ToArray();
            if(reversal) reasons.Add("冲销待核");
            if(matches.Length==0)
            {
                reasons.Add(reversal?"原单缺失":"仅EAS");
                result.Add(new(null,e,[..reasons,"权威来源待确认"]));
                continue;
            }
            if(matches.Length>1)
            {
                foreach(var candidate in matches)
                {
                    paired.Add(candidate);
                    result.Add(new(candidate,e,[..reasons,"候选重复","多版本或多行","权威来源待确认"]));
                }
                continue;
            }
            var n=matches[0];
            paired.Add(n);
            if(counts[(e.Document,e.Line)].Skip(1).Any()) reasons.Add("多版本或多行");
            if(e.Scope.Org!=n.Scope.Org || e.Scope.Company!=n.Scope.Company) reasons.Add("组织映射待核");
            if(n.Period!=e.Period) reasons.Add("期间差异");
            if(n.Date!=e.Date) reasons.Add("业务日期差异");
            if(n.Currency!=e.Currency || n.LocalCurrency!=e.LocalCurrency ||
                !Equal(n.Amount,e.Amount) || !Equal(n.Home,e.Home)) reasons.Add("金额差异");
            if(n.Unit!=e.Unit || !Equal(n.Quantity,e.Quantity)) reasons.Add("数量差异");
            if(n.State!="Posted" || e.State!="Confirmed") reasons.Add("状态或更正待核");
            if(n.Original!=e.Original && !reversal) reasons.Add("原单关系待核");
            if(n.Version!=e.Version) reasons.Add("版本待核");
            if(reasons.Count==0) reasons.Add("确认一致");
            if(!reversal) reasons.Add("候选重复");
            result.Add(new(n,e,[..reasons,"权威来源待确认"]));
        }
        foreach(var n in nc.SelectMany(x=>x).Where(n=>!paired.Contains(n)))
            result.Add(new(n,null,["仅NC","权威来源待确认"]));
        return result.ToArray();
    }
    private static bool Equal(string a,string b) => Finance.Number(a,out var x) && Finance.Number(b,out var y) && x==y;
}
