using System.Text.Json;
using static HWJY.Data.Data01.Governance;

namespace HWJY.Data.Data01;

public sealed partial class BatchFeed
{
    // READY-03 E objects carry provenance and exceptions only. No payment or reward projection.
    private static readonly HashSet<string> Evidence=[
        "User","SailsDetail","SailsScanLog","SailsCodeQuery","Winner","FailCodeRecords","wx_mch_pay_log",
        "t_activity_exchange_record","t_activity_order","t_activity_order_item","WriteOffDetail","WriteOffItem"];
    private static readonly HashSet<string> AllowedFields=[
        "id","active","status","delete","del_flag","parent_id","pcode","spec","pack_level","pack_rate","product_id",
        "catgory_id","dcatgory_id","ptask_id","sheet_id","sails_id","prize_id","line_id","unit","unitcount","count",
        "incount","outcount","batchno","io_time","pack_time","start_time","end_time","channel_id","region_id","unpack"];

    // These names come only from the reviewed offline Shape definitions. Preserve exact text, including zeros.
    internal static (string Fields,string Reason) FileFields(string source,string name,JsonElement obj)
    {
        var fields=obj.GetProperty("Data");
        if(source is not ("ETS" or "NC" or "EAS" or "OA") || fields.ValueKind!=JsonValueKind.Object ||
            obj.GetProperty("Version").GetInt32()<1 || string.IsNullOrWhiteSpace(obj.GetProperty("Id").GetString()))
            return ("{}","InvalidSourceRow");
        var mapped=new Dictionary<string,string>();
        string reason="PendingReview";
        foreach(var f in fields.EnumerateObject())
        {
            var target=(source,f.Name) switch {
                ("NC" or "EAS","Currency")=>"currency",
                ("NC" or "EAS","LocalCurrency")=>"localCurrency",
                ("NC" or "EAS","HeaderVersion")=>"headerVersion",
                ("NC" or "EAS","OriginalLine")=>"originalLine",
                ("NC" or "EAS","Line")=>"line",
                ("NC" or "EAS","Number")=>"documentNumber",
                ("NC" or "EAS","Period")=>"period",
                ("NC" or "EAS","Account")=>"account",
                ("NC" or "EAS","Amount")=>"originalAmount",
                ("NC" or "EAS","LocalAmount")=>"localAmount",
                ("NC" or "EAS","Side")=>"debitCredit",
                ("NC" or "EAS","Voucher")=>"voucherKey",
                ("NC" or "EAS","Document")=>"documentKey",
                ("EAS","StockEvidence")=>"stockReference",
                ("NC" or "EAS","Quantity")=>"quantity",
                ("NC" or "EAS","Unit")=>"unit",
                ("ETS","CorpCode")=>"companyCode",
                ("ETS","Spec")=>"specification",
                ("ETS","BatchCode")=>"batchCode",
                ("ETS","InvCode")=>"inventoryCode",
                ("ETS","LineCode")=>"lineCode",
                ("ETS","Product")=>"productKey",
                ("ETS","SKU")=>"productCode",
                ("ETS","Parent")=>"parentKey",
                ("ETS","Child")=>"childKey",
                ("ETS","Production")=>"productionKey",
                ("OA","Parent")=>"parentDepartment",
                ("OA","Kind")=>"assignmentKind",
                ("OA","Department")=>"departmentKey",
                ("OA","Position")=>"positionKey",
                ("OA","Person")=>"personKey",
                ("OA","Flow")=>"flowKey",
                _=>null
            };
            if(target==null) continue;
            if(f.Value.ValueKind!=JsonValueKind.String) return ("{}","FieldType");
            var value=f.Value.GetString()!;
            if(target is "quantity" or "originalAmount" or "localAmount" && value.Length>0 &&
                (!System.Text.RegularExpressions.Regex.IsMatch(value,@"\A-?[0-9]{1,16}(\.[0-9]{1,8})?\z",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
                return ("{}","InvalidNumber");
            if(!mapped.TryAdd(target,value)) return ("{}","FieldConflict");
        }
        if(source=="ETS" && name is "Campaign" or "Prize" or "Reward" or "Redemption") reason="HistoricalOnly";
        if(obj.GetProperty("Status").GetString() is "Cancelled" or "Left" or "Void" or "Reversed") reason="ReversalReview";
        return (Encode(new {date=obj.GetProperty("BusinessDate"),status=obj.GetProperty("Status"),
            original=obj.GetProperty("Original"),from=obj.GetProperty("From"),until=obj.GetProperty("Until"),mapped}),reason);
    }
}
