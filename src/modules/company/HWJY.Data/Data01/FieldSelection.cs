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
    private static (string Fields,string Reason) FileFields(string source,string name,JsonElement obj)
    {
        var fields=obj.GetProperty("Data");
        var mapped=new Dictionary<string,string>();
        string reason="PendingReview";
        foreach(var f in fields.EnumerateObject())
        {
            var target=(source,f.Name) switch {
                ("NC" or "EAS","Period")=>"period",
                ("NC" or "EAS","Account")=>"account",
                ("NC" or "EAS","Amount")=>"originalAmount",
                ("NC" or "EAS","LocalAmount")=>"localAmount",
                ("NC" or "EAS","Side")=>"debitCredit",
                ("NC" or "EAS","Voucher")=>"voucherKey",
                ("NC" or "EAS","Document")=>"documentKey",
                ("EAS","StockEvidence")=>"stockReference",
                ("EAS","Quantity")=>"quantity",
                ("EAS","Unit")=>"unit",
                ("ETS","CorpCode")=>"companyCode",
                ("ETS","SKU")=>"productCode",
                ("ETS","Parent")=>"parentKey",
                ("ETS","Child")=>"childKey",
                ("ETS","Production")=>"productionKey",
                ("OA","Department")=>"departmentKey",
                ("OA","Position")=>"positionKey",
                ("OA","Person")=>"personKey",
                ("OA","Flow")=>"flowKey",
                _=>null
            };
            if(target!=null) mapped.Add(target,f.Value.GetString()!);
        }
        if(source=="ETS" && name is "Campaign" or "Prize" or "Reward" or "Redemption") reason="HistoricalOnly";
        if(obj.GetProperty("Status").GetString() is "Cancelled" or "Left" or "Void" or "Reversed") reason="ReversalReview";
        return (Encode(new {date=obj.GetProperty("BusinessDate"),status=obj.GetProperty("Status"),
            original=obj.GetProperty("Original"),from=obj.GetProperty("From"),until=obj.GetProperty("Until"),mapped}),reason);
    }
}
