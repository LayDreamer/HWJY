using System.Globalization;
using System.Text.RegularExpressions;

namespace HWJY.Collector.Offline;

// These synthetic precision limits do not imply a vendor column width or rounding rule.
public static class Finance
{
    public static readonly Shape Header=new("Voucher","Period Number Currency LocalCurrency Document",
        "Draft Posted Red Reversed Corrected Cancelled");
    public static readonly Shape Line=new("Entry","Voucher HeaderVersion Line Account Dimension Side Amount LocalAmount OriginalLine Quantity Unit",
        "Recorded Cancelled","Voucher");
    public static bool Number(string raw,out decimal value)
    {
        value=0;
        return Regex.IsMatch(raw,@"\A-?[0-9]{1,16}(\.[0-9]{1,8})?\z",RegexOptions.CultureInvariant) &&
            decimal.TryParse(raw,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value);
    }
    public static bool InRange(Row r,Plan p) => Adapter.Period(r.Get("Period")) &&
        string.CompareOrdinal(r.Get("Period"),p.FirstPeriod)>=0 &&
        string.CompareOrdinal(r.Get("Period"),p.LastPeriod)<=0;
    public static bool Posted(Row r) => r.Object=="Voucher" && r.Status is "Posted" or "Corrected" or "Red" or "Reversed";
    public static void Check(Row[] rows, Plan plan,Review review)
    {
        var heads=rows.Where(r=>r.Object=="Voucher").ToArray();
        var lines=rows.Where(r=>r.Object=="Entry").ToLookup(r=>(r.Get("Voucher"),r.Get("HeaderVersion")));
        var keys=heads.ToDictionary(h=>(h.Id,h.Version.ToString(CultureInfo.InvariantCulture)));
        review.Duplicates(heads,h=>string.Join("/",h.Get("Period"),h.Get("Number"),h.Version),"Voucher.Duplicate");
        foreach(var group in lines)
        {
            if(!keys.ContainsKey(group.Key)) foreach(var l in group) review.Flag(l,"Entry.Orphan");
            review.Duplicates(group,l=>l.Get("Line"),"Entry.Duplicate");
        }
        foreach(var (key,h) in keys)
        {
            if(!InRange(h,plan)) review.Flag(h,"Voucher.Period");
            if(h.Status is "Red" or "Reversed" or "Corrected")
            {
                var original=heads.Where(x=>x.Id==h.Original && x.Changed<h.Changed && Posted(x))
                    .MaxBy(x=>x.Changed);
                if(original==null) review.Flag(h,"Voucher.MissingOriginal");
                else if(original.Get("Period")!=h.Get("Period")) review.Flag(h,"Voucher.CrossPeriod",false);
            }
            var detail=lines[key].Where(x=>x.Status!="Cancelled").ToArray();
            decimal money=0,local=0;
            foreach(var l in detail)
            {
                if(!Number(l.Get("Amount"),out var amount) || !Number(l.Get("LocalAmount"),out var home) ||
                   !Number(l.Get("Quantity"),out _) || l.Get("Side") is not ("D" or "C"))
                { review.Flag(l,"Entry.PrecisionOrSide"); continue; }
                int sign=l.Get("Side")=="D"?1:-1;
                money+=sign*amount;
                local+=sign*home;
            }
            if(Posted(h) && (money!=0 || local!=0 || !detail.Any(x=>x.Get("Side")=="D") ||
                !detail.Any(x=>x.Get("Side")=="C"))) review.Flag(h,"Voucher.Unbalanced");
        }
    }
}
