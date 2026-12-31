using System.Text.Json;
using HWJY.Collector.Core;

namespace HWJY.Data;

// No monetary, fulfilment, stock or points postings. Local observations only.
internal static class SandboxProjection
{
    internal static string Mask(string value) => "标识-" + Digests.Hash(value)[..16];
    internal static bool Protected(string key) => key is "acode" or "bcode" or "code" or "mch_id" or "trade_no" or "order_no";
    internal static string Compare(long leftProduct,long rightProduct,long? left,long? right,string? unit,string? other)
    {
        if (leftProduct!=rightProduct) return "商品不一致";
        if (left is null or <=0 || right is null or <=0) return "数量缺失或非正";
        if (left!=right) return "数量不匹配";
        if (string.IsNullOrWhiteSpace(unit) || unit!=other) return "数量相同但单位不可比";
        return "严格匹配";
    }

    internal static List<Finding> Inspect(Publication pub)
    {
        var findings = new List<Finding>();
        var byId = pub.Tables.ToDictionary(x => x.Key, x => x.Value.ToDictionary(y => y.SourceId));
        Observation? Get(string table,string? id) => byId.GetValueOrDefault(table)?.GetValueOrDefault(id ?? "");
        IEnumerable<Observation> Rows(string table) => pub.Tables.GetValueOrDefault(table) ?? [];
        static long? Num(Observation row,string field) => long.TryParse(row.Field(field),out var n) ? n : null;
        var stock = Rows("StockItem").ToLookup(x => x.Field("product_id"));
        var details = Rows("StockDetail").ToLookup(x => (x.Field("product_id"), x.Field("batchno")));
        var detailLines=Rows("SheetDetail").ToLookup(x => (x.Field("sheet_id"),x.Field("product_id"),x.Field("batchno")));
        var items = Rows("SheetItem").ToLookup(x => (x.Field("sheet_id"),x.Field("product_id"),x.Field("batchno")));
        var pack = Rows("CodeRelation").ToLookup(x => x.Field("code"));
        var orders = Rows("t_activity_order").ToLookup(x => x.Field("order_no"));
        var payments = Rows("wx_mch_pay_log").ToLookup(x => (x.Field("mch_id"),x.Field("trade_no")));
        var scans = Rows("SailsScanLog").ToLookup(x => (x.Field("awardSailsID"),x.Field("code")));
        foreach (var (name,rows) in pub.Tables)
        foreach (var row in rows)
        {
            string? V(string k) => row.Field(k);
            var warnings = new HashSet<string>();
            void Check(string table, string key)
            {
                if (Get(table,V(key)) == null) warnings.Add(table + " 引用缺失或超出企业范围");
            }
            if (V("delete")=="1" || V("del_flag")=="1") warnings.Add("逻辑删除，保留证据");
            if (V("status") == "cancel") warnings.Add("撤销待核");
            if (name is "Catgory" or "DCatgory" or "CodeRelation")
            {
                var visited = new HashSet<string>{row.SourceId};
                var parent = V("parent_id");
                while (parent is not (null or "0"))
                {
                    if (!visited.Add(parent) || visited.Count>128) { warnings.Add("层级循环或超深"); break; }
                    var prior = Get(name,parent);
                    if (prior==null) { warnings.Add("父级缺失"); break; }
                    if (V("ptask_id") != prior.Field("ptask_id")) warnings.Add("跨任务包装");
                    parent=prior.Field("parent_id");
                }
            }
            switch(name)
            {
                case "Company": if (V("active")!="1") warnings.Add("企业状态待核"); break;
                case "Product":
                    if (Num(row,"catgory_id") is null or <=0) warnings.Add("无正分类编号");
                    else if (Get("Catgory",V("catgory_id")) is not { } cat) warnings.Add("正编号未匹配");
                    else if (cat.Field("parent_id")==cat.SourceId) warnings.Add("分类层级异常");
                    if (string.IsNullOrEmpty(V("pcode"))) warnings.Add("商品编码缺失");
                    break;
                case "Distributer":
                    Check("DCatgory","dcatgory_id");
                    if (V("company_p_id")==V("company_b_id") || V("company_b_id")==null) warnings.Add("渠道主体冲突");
                    break;
                case "ApplyCode": Check("ApplyCodeCfgRule","ruleID"); break;
                case "ApplyCodeCfgRule": if (Num(row,"length") is null or <=0) warnings.Add("码长待核"); break;
                case "GenCodeResult": Check("ApplyCode","orderID"); Check("ApplyCodeCfgRule","cfgID"); break;
                case "PTask": Check("Line","line_id"); if (V("batchno")==null) warnings.Add("批次缺失"); break;
                case "Line": if (V("line_id")==null) warnings.Add("产线编号缺失"); break;
                case "CodeRelation":
                    Check("PTask","ptask_id");
                    if (string.IsNullOrEmpty(V("code"))) warnings.Add("孤码");
                    if (pack[V("code")].Count()>1) warnings.Add("重复码，父级候选待核");
                    if (V("unpack")=="1") warnings.Add("拆箱或重包待核");
                    break;
                case "Sheet":
                    if (V("status")!="finish") warnings.Add("单据未完成");
                    if (string.IsNullOrEmpty(V("unit"))) warnings.Add("单位不可比");
                    Check("User","user_id");
                    break;
                case "SheetItem": case "SheetDetail":
                    Check("Sheet","sheet_id");
                    var head = Get("Sheet",V("sheet_id"));
                    if (head?.Field("product_id")!=V("product_id")) warnings.Add("单据商品不一致");
                    if (head?.Field("unit")==null) warnings.Add("单位不可比");
                    if (name=="SheetDetail")
                    {
                        var candidates=items[(V("sheet_id"),V("product_id"),V("batchno"))].ToArray();
                        if (candidates.Length!=1) warnings.Add("商品行缺失或多候选");
                        else if (candidates[0].Field("pack_rate")!=V("pack_rate")) warnings.Add("包装比例不同");
                    }
                    if (name=="SheetItem" && head!=null)
                    {
                        var match=Compare(Num(head,"product_id")??-1,Num(row,"product_id")??-2,Num(head,"count"),Num(row,"count"),head.Field("unit"),null /* SheetItem has no independently observed unit */);
                        if (match!="严格匹配") warnings.Add(match);
                        var codeRows=detailLines[(V("sheet_id"),V("product_id"),V("batchno"))];
                        if (codeRows.Any(x=>x.Field("pack_rate")!=V("pack_rate")) || codeRows.Sum(x=>Num(x,"count"))!=Num(row,"count"))
                            warnings.Add("码行覆盖或数量差异，换算待核");
                    }
                    break;
                case "Stock": case "StockItem": case "StockDetail":
                    if (Num(row,"count")<0) warnings.Add("负库存");
                    if (Num(row,"incount")-Num(row,"outcount") != Num(row,"count")) warnings.Add("入减出与结存不符");
                    if (name!="Stock" && string.IsNullOrEmpty(V("batchno"))) warnings.Add("缺失批次");
                    if (name=="Stock" && stock[V("product_id")].Sum(x => Num(x,"count"))!=Num(row,"count")) warnings.Add("商品与批次差异");
                    if (name=="StockItem" && details[(V("product_id"),V("batchno"))].Count()==0) warnings.Add("逐码未覆盖");
                    break;
                case "Sails":
                    Check("SRule","srule_id");
                    if (V("sheet_type")=="4") warnings.Add("类型 4 引用待签认，禁止推定范围");
                    break;
                case "SailsDetail": case "SRule": Check("Sails","sails_id"); break;
                case "SailsPolicy": case "RateDistPlan": Check("Sails","sails_id"); Check("Prize","prize_id"); break;
                case "SRuleDetail": Check("SRule","srule_id"); Check("Prize","prize_id"); break;
                case "Prize": if (V("type")==null) warnings.Add("奖项类型未知"); break;
                case "SailsScanLog": if (scans[(V("awardSailsID"),V("code"))].Count()>1) warnings.Add("重复扫码"); break;
                case "SailsCodeQuery": if (V("win")=="1") warnings.Add("查码命中，中奖待核"); break;
                case "Winner": warnings.Add(V("fetch_date")==null ? "未见领取证据" : "有领取时间，到账未确认"); break;
                case "FailCodeRecords": warnings.Add("发奖失败待核"); break;
                case "wx_mch_pay_log":
                    if (payments[(V("mch_id"),V("trade_no"))].Count()>1) warnings.Add("同交易多次尝试，不累加");
                    warnings.Add(V("status") switch {"0"=>"来源报成功，到账未确认","1"=>"支付失败",_=>"支付状态未知"});
                    break;
                case "t_activity_user": Check("t_activity_channel","channel_id"); break;
                case "t_activity_region": if (V("name")==null) warnings.Add("区域待核"); break;
                case "t_activity_channel": Check("t_activity_region","region_id"); break;
                case "t_activity_writeoff_channel": Check("t_activity_user","activity_user_id"); Check("t_activity_channel","channel_id"); break;
                case "t_activity_exchange_record": if (V("status")!="2") warnings.Add("兑换待核销或未确认"); break;
                case "t_activity_order": if (orders[V("order_no")].Count()>1) warnings.Add("同号多单，禁止合并"); break;
                case "t_activity_order_item": Check("t_activity_order","order_id"); break;
                case "Point": if (V("delete")==null) warnings.Add("网点状态未知"); break;
                case "WriteOffDetail": warnings.Add("核销单头未采，履约未知"); break;
                case "WriteOffItem": Check("Point","point_id"); if (V("writeoff_date")==null) warnings.Add("核销时间缺失"); break;
                case "User": if (row.Fields.Length!=2) throw new InvalidDataException("G1.UserFields"); break;
            }
            if (name.StartsWith("Sheet") && Num(row,"count") is null or <=0) warnings.Add("数量为空或非正");
            if (warnings.Count>0) findings.Add(new(row,"ND_"+name,string.Join("、",warnings)));
        }
        return findings;
    }

    internal static Dictionary<string,string?> Fields(Publication pub,string name,Observation row,Dictionary<long,string> notes)
    {
        var fields = row.Fields.Where(k=>k is not ("mock_scope" or "roster") && !(name=="Company" && k=="code")).ToDictionary(k=>k,k=>
            Protected(k) && row.Field(k) is { } value ? Mask(value) : row.Field(k));
        if (name.StartsWith("Stock"))
            fields["入减出差额"] = long.TryParse(row.Field("incount"),out var a) && long.TryParse(row.Field("outcount"),out var b) &&
                long.TryParse(row.Field("count"),out var c) ? (a-b-c).ToString() : "不可比";
        if(name=="Stock")
        {
            var values=pub.Rows("StockItem").Where(x=>x.Field("product_id")==row.Field("product_id")).ToList();
            fields["批次差额"]=values.Count>0 && values.All(x=>x.Field("batchno")!=null && long.TryParse(x.Field("count"),out _)) &&
                long.TryParse(row.Field("count"),out var balance) ? (balance-values.Sum(x=>long.Parse(x.Field("count")!))).ToString() : "批次缺失或数量不可比";
        }
        if(name=="StockItem") fields["逐码覆盖行数"]=pub.Rows("StockDetail").Count(x=>x.Field("product_id")==row.Field("product_id") && x.Field("batchno")==row.Field("batchno")).ToString();
        if(name=="Winner") fields["金额口径"]="浮点原值，精度待核，禁止结算";
        if (name=="Product") fields["分类核对"]=notes.GetValueOrDefault(row.Id,"已匹配，启停未提供");
        return fields;
    }

    // The caller holds the dataset row lock until projection and input proofs commit together.
    internal static bool Materialize(Sql db,long org,Publication pub,string table,long oid,int count,string proof)
    {
        var existing=db.Number("""
            SELECT material_round FROM std_nd_slice
             WHERE org_id=@p0 AND object_id=@p1 AND proof=@p2 AND row_count=@p3
             ORDER BY material_round LIMIT 1
            """,org,oid,proof,count);
        if(existing!=0 && db.Number("""
            SELECT COUNT(*) FROM std_nd_fact WHERE org_id=@p0 AND scope_version_id=@p1 AND object_id=@p2
            """,org,existing,oid)!=count) throw new InvalidDataException("G1.Incomplete");
        db.Write("""
            INSERT INTO std_nd_slice(org_id,scope_version_id,object_id,material_round,input_id,row_count,proof)
             VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
            """,org,pub.Round,oid,existing==0?pub.Round:existing,long.Parse(pub.Inputs[table]),count,proof);
        return existing==0;
    }

    internal static string Change(Observation row) =>
        row.Field("delete")=="1" || row.Field("del_flag")=="1" ? "DeletedFlag" :
        row.Field("status")=="cancel" ? "Cancelled" : row.Origin==row.Version ? row.Change : "Unchanged";

    internal static void Save(Sql db,long org,Publication pub,List<Finding> findings,bool block=false)
    {
        var notes = findings.ToDictionary(x=>x.Row.Id,x=>x.Details);
        foreach (var (name,rows) in pub.Tables)
        {
            if(rows.Count==0) continue;
            if(!block)
            {
                var proof=Digests.Combine(rows.Select(row=>Digests.Hash(JsonSerializer.Serialize(new {
                    row.Id, fields=Fields(pub,name,row,notes),note=notes.GetValueOrDefault(row.Id,"")
                }))));
                if(!Materialize(db,org,pub,name,rows[0].ObjectId,rows.Count,proof)) continue;
            }
            foreach (var chunk in rows.Chunk(100))
            {
                var payload = chunk.Select(row =>
                {
                    var fields=Fields(pub,name,row,notes);
                    return new {oid=row.ObjectId, id=row.SourceId, obs=row.Id, ver=row.Version,
                        change=Change(row), fields, note=notes.GetValueOrDefault(row.Id,""), at=row.ObservedAt};
                });
                db.Write("""
                    INSERT INTO std_nd_fact(org_id,scope_version_id,object_id,row_id,observation_id,input_id,change_kind,fields_json,review_note,observed_at)
                    SELECT @p0,@p1,j.oid,j.rid,j.obs,j.ver,j.kind,j.fields,j.note,j.at_utc FROM JSON_TABLE(@p2,'$[*]' COLUMNS(
                     oid BIGINT PATH '$.oid',rid BIGINT PATH '$.id',obs BIGINT PATH '$.obs',ver BIGINT PATH '$.ver',
                     kind VARCHAR(24) PATH '$.change',fields JSON PATH '$.fields',note VARCHAR(512) PATH '$.note',at_utc DATETIME(6) PATH '$.at')) j
                    """,org,pub.Round,JsonSerializer.Serialize(payload));
            }
        }
    }
}
