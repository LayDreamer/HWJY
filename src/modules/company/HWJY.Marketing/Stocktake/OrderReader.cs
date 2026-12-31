using HWJY.Marketing.Contracts;
using HWJY.Marketing.Engagement;

namespace HWJY.Marketing.Stocktake;

internal static class OrderReader
{
    internal static VerifiedOrder Load(Session db,OrderTerms terms,string doc)
    {
        // The immutable event and its inbox projection must agree before downstream use.
        const string sql="""
            SELECT e.Detail,e.AtUtc,e.Kind,e.Doc,e.Qty,e.Party,e.RefDoc,f.NetSale,e.TaskId
            FROM mkt_ch_event e LEFT JOIN mkt_ch_fact f
              ON f.OrgId=e.OrgId AND f.SubjectId=e.SubjectId AND f.TaskId=e.TaskId AND f.Doc=e.Doc
            WHERE e.OrgId=@p0 AND e.SubjectId=@p1 AND
            """;
        (OrderLine Line,DateTime At) Read(MySqlConnector.MySqlDataReader r)
        {
            var line=Session.Decode<OrderLine>(r.GetString(0));
            if(!terms.Accepts(line) || r.IsDBNull(7) || line.Kind!=r.GetString(2) || line.Doc!=r.GetString(3) ||
              line.Physical.Length!=r.GetInt32(4) || line.Store!=r.GetString(5) || line.Original!=r.GetString(6) ||
              line.Task!=r.GetInt64(8).ToString() || r.GetInt32(7)!=(line.Kind switch {
                  "sale"=>line.Physical.Length,"return"=>-line.Physical.Length,_=>0})) throw new Refusal("EvidencePending");
            return (line,DateTime.SpecifyKind(r.GetDateTime(1),DateTimeKind.Utc));
        }
        var sale=db.Read(sql+" e.Doc=@p2 AND e.Kind='sale' FOR SHARE",Read,terms.Org,terms.Subject,doc).SingleOrDefault();
        if(sale.Line==null || sale.Line.Doc!=doc) throw new Refusal("MissingOriginal");
        var child=sale;
        var chain=new List<string>();
        var visited=new HashSet<string>(StringComparer.Ordinal){doc};
        while(true)
        {
            if(!visited.Add(child.Line.Original) || visited.Count>256) throw new Refusal("InvalidChain");
            var parent=db.Read(sql+" e.Doc=@p2 FOR SHARE",Read,terms.Org,terms.Subject,child.Line.Original).SingleOrDefault();
            if(parent.Line==null || parent.At>child.At) throw new Refusal("ReceiptMismatch");
            ValidateParent(child.Line,parent.Line);
            if(parent.Line.Kind=="receive") break;
            chain.Add(parent.Line.Doc);
            child=parent;
        }
        var related=db.Read(sql+" e.RefDoc=@p2 AND e.Kind IN ('return','open') ORDER BY e.Seq FOR SHARE",
            Read,terms.Org,terms.Subject,doc).Select(x=>x.Line).ToArray();
        if(related.Any(x=>x.Original!=sale.Line.Doc || x.Task!=sale.Line.Task || x.Version!=sale.Line.Version) ||
           related.SelectMany(x=>x.Physical).GroupBy(x=>x).Any(g=>g.Count()!=1 || !sale.Line.Physical.Contains(g.Key)))
            throw new Refusal("InconsistentHistory");
        return new(sale.Line,sale.At,child.Line.Original,related.Where(x=>x.Kind=="return").ToArray(),
            related.Where(x=>x.Kind=="open").SelectMany(x=>x.Physical).ToArray()){PriorDocuments=chain.ToArray()};
    }
    internal static void ValidateParent(OrderLine child,OrderLine parent)
    {
        if(child.Original!=parent.Doc || child.Task!=parent.Task || child.Version!=parent.Version ||
           child.Physical.Except(parent.Physical).Any() ||
           (child.Kind,parent.Kind) is not (("sale","receive") or ("sale","return") or ("return","sale")))
            throw new Refusal("ReceiptMismatch");
    }
}
