using HWJY.Collector.Offline;

namespace HWJY.Collector.Eas;

public sealed class EasAdapter() : Adapter("Eas",
    new Shape("Document","Period Number Kind Currency LocalCurrency","Draft Confirmed Returned Reversed Corrected Cancelled"),
    new Shape("Detail","Document HeaderVersion Line Amount LocalAmount Quantity Unit StockEvidence OriginalLine",
        "Recorded Cancelled","Document"),
    Finance.Header with {Depends="Document"},Finance.Line)
{
    public static bool ConfirmedSale(Row row) => row.Object=="Document" && row.Get("Kind")=="Sale" &&
        row.Status=="Confirmed";
    public override void Check(Row[] rows,Plan plan,Review review)
    {
        Finance.Check(rows,plan,review);
        var heads=rows.Where(r=>r.Object=="Document").ToDictionary(r=>(r.Id,r.Version.ToString()));
        review.Duplicates(heads.Values,r=>r.Get("Number")+"/"+r.Version,"Document.Duplicate");
        var details=rows.Where(r=>r.Object=="Detail").ToLookup(r=>(r.Get("Document"),r.Get("HeaderVersion")));
        foreach(var (key,h) in heads)
        {
            if(!Finance.InRange(h,plan) || h.Get("Kind") is not ("Sale" or "Cost" or "Expense" or "StockIn" or "StockOut" or "Return"))
                review.Flag(h,"Document.Scope");
            if(h.Status is "Returned" or "Reversed" or "Corrected" || h.Get("Kind")=="Return")
            {
                var prior=heads.Values.Where(x=>x.Id==h.Original && x.Changed<h.Changed).MaxBy(x=>x.Changed);
                if(string.IsNullOrWhiteSpace(h.Original)) review.Flag(h,"Document.MissingOriginal");
                else if(prior==null) review.Flag(h,"Document.ExternalOriginal",false);
                else if(prior.Status is "Draft" or "Cancelled") review.Flag(h,"Document.OriginalState");
                else if(prior.Get("Period")!=h.Get("Period")) review.Flag(h,"Document.CrossPeriod",false);
            }
            if(h.Status is not ("Cancelled" or "Draft") && !details[key].Any(l=>l.Status=="Recorded"))
                review.Flag(h,"Document.Incomplete");
        }
        foreach(var group in details)
        {
            review.Duplicates(group,x=>x.Get("Line"),"Detail.Duplicate");
            foreach(var line in group)
            {
                if(!heads.TryGetValue(group.Key,out var h)) review.Flag(line,"Detail.Orphan");
                else if(h.Get("Kind") is "StockIn" or "StockOut" && line.Get("StockEvidence")=="-")
                    review.Flag(line,"Detail.StockEvidence");
                if(!Finance.Number(line.Get("Amount"),out _) || !Finance.Number(line.Get("LocalAmount"),out _) ||
                    !Finance.Number(line.Get("Quantity"),out _)) review.Flag(line,"Detail.Precision");
            }
        }
        foreach(var v in rows.Where(x=>x.Object=="Voucher"))
            if(heads.Values.Where(h=>h.Id==v.Get("Document") && h.Changed<=v.Changed)
                .MaxBy(h=>h.Version) is not {Status:not ("Draft" or "Cancelled")})
                review.Flag(v,"Voucher.Document");
    }
}
