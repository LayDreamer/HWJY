using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.Stocktake;

internal sealed partial class ChannelStore
{
    internal record Change(string[] Ids,int Stock,int Transit,int Sale,int Open);
    internal static Change Deltas(string kind,string[] ids)
    {
        int n=ids.Length;
        return kind switch
        {
            "opening"=>new(ids,n,0,0,0),
            "ship"=>new(ids,-n,n,0,0),
            "refuse"=>new(ids,0,0,0,0),
            "receive" or "reject" or "reverse" or "back"=>new(ids,n,-n,0,0),
            "sale"=>new(ids,-n,0,n,0),
            "return"=>new(ids,n,0,-n,0),
            "open"=>new(ids,0,0,0,n),
            _=>throw Invalid("不支持该动作")
        };
    }

    private Change Apply(Sheet t,Movement m,StandardCheck? standard)
    {
        if(t.ApprovedVersion!=m.Version || t.BatchKey==null || t.Status!="approved" ||
            t.Approved is not >0 || t.Count?.Coded!=t.Approved || !t.Compare().Eligible ||
            t.BatchKey!=Store.Hash($"v1/{t.Id}/{m.Version}/{t.Snapshot.ScopeKey}/{t.Status}"))
            throw Conflict("须锁定已核准、全码且预检通过的渠道首盘版本");
        if(!Valid(m.Doc) || !Valid(m.Party) || m.Peer==null || m.RefDoc==null ||
            !SampleCatalog.IsReference(m.Evidence) || m.Aliases==null) throw Invalid("请填写单号、渠道及凭据");
        Party Get(string code)=>db.Read(PartySql+" AND Code=@p2 AND Enabled=1 AND UTC_DATE() BETWEEN Starts AND Ends",
            Map,Org,Subject,code).SingleOrDefault() ?? throw Access.Denied();
        var party=Get(m.Party);
        if(t.Plan.Dealer!=null && (m.Party!=t.Plan.Dealer && m.Party!=t.Plan.Shop ||
           m.Peer!="" && m.Peer!=t.Plan.Dealer && m.Peer!=t.Plan.Shop)) throw Access.Denied();
        if(m.Buyer!=null && (m.Kind!="sale" || t.Plan.Shop!=m.Party ||
           !db.Read("SELECT Id FROM base_user WHERE OrgId=@p0 AND Id=@p1 AND Enabled=1 AND IsDeleted=0 AND COALESCE(Status,0)=0 FOR SHARE",
               r=>r.GetInt64(0),Org,Id(m.Buyer)).Any())) throw Access.Denied();
        if(Restricted && (party.ManagerId!=actor.User.ToString() || m.Kind is not ("receive" or "reject" or "sale")))
            throw Access.Denied();
        if(m.Kind is "ship" or "receive" or "reject" or "reverse" or "refuse" or "back")
        {
            var peer=Get(m.Peer);
            if(m.Kind is "ship" or "reverse" or "back" ? peer.Parent!=party.Code : party.Parent!=peer.Code)
                throw Invalid("仅允许直接上下级交接");
        }
        else if(m.Peer!="") throw Invalid("请清空对方渠道");
        if(standard!=null && m.Kind!="return") throw Invalid("仅退货可核对原单标准量");
        if(m.Kind=="opening")
        {
            if(Restricted || m.RefDoc!="" || m.Aliases.Length!=0 || t.Plan.Category!="channel"+party.Tier ||
               party.Tier!=1 || actor.User!=t.Owner || party.ManagerId!=actor.User.ToString()) throw Access.Denied();
            if(db.Read("SELECT Doc FROM mkt_ch_event WHERE "+ScopeSql+" AND TaskId=@p2 AND Kind='opening'",
                r=>true,Org,Subject,t.Id).Any()) throw Conflict("已生成期初");
            if(t.Count!.PhysicalIds.Any(physical=>db.Read(
                "SELECT 1 FROM mkt_ch_item WHERE "+ScopeSql+" AND Physical=@p2 FOR SHARE",
                r=>true,Org,Subject,physical).Any())) throw Conflict("实物已归入其他期初，请核实盘点范围");
            foreach(var physical in t.Count.PhysicalIds)
                db.Write("""
                    INSERT INTO mkt_ch_item(OrgId,SubjectId,Physical,TaskId,Party,Peer,State,LastDoc,Revision)
                    VALUES(@p0,@p1,@p2,@p3,@p4,'','stock',@p5,1)
                    """,Org,Subject,physical,t.Id,m.Party,m.Doc);
            return Deltas(m.Kind,t.Count.PhysicalIds);
        }
        if(!Valid(m.RefDoc) || m.Doc==m.RefDoc || m.Aliases.Length is <1 or >100) throw Invalid("请关联原单并扫码");
        var ids=m.Aliases.SelectMany(alias=>Identify(t,alias,alias?.StartsWith("BOX-",StringComparison.Ordinal)==true?
            "箱":alias?.StartsWith("PACK-",StringComparison.Ordinal)==true?"盒":"瓶")).ToArray();
        if(ids.Distinct().Count()!=ids.Length) throw Conflict("实物重复或箱瓶重叠");
        if(m.Kind=="return" && t.Plan.Dealer!=null) ValidateReturn(t,m,ids,standard);
        var change=Deltas(m.Kind,ids);
        foreach(var id in ids.Order(StringComparer.Ordinal))
        {
            var item=db.Read("""
                SELECT State,Party,Peer,Revision FROM mkt_ch_item
                WHERE OrgId=@p0 AND SubjectId=@p1 AND Physical=@p2 AND TaskId=@p3 AND LastDoc=@p4 FOR UPDATE
                """,r=>(State:r.GetString(0),Party:r.GetString(1),Peer:r.GetString(2),Rev:r.GetInt32(3)),
                Org,Subject,id,t.Id,m.RefDoc).SingleOrDefault();
            bool incoming=m.Kind is "receive" or "reject" or "refuse";
            string expected=m.Kind switch { "receive" or "reject" or "reverse" or "refuse" or "back"=>"transit","open" or "return"=>"sold",_=>"stock" };
            if(item.State!=expected || item.Party!=(incoming?m.Peer:m.Party) ||
                item.Peer!=(incoming?m.Party:m.Kind is "reverse" or "back"?m.Peer:"") || m.Kind=="sale" && party.Tier!=3)
                throw Conflict("原单、实物归属、库存或办理状态不符");
            string next=m.Kind switch { "ship" or "refuse"=>"transit","sale"=>"sold","open"=>"opened",_=>"stock" };
            if(db.Write("""
                UPDATE mkt_ch_item SET State=@p3,Party=@p4,Peer=@p5,LastDoc=@p6,Revision=Revision+1
                WHERE OrgId=@p0 AND SubjectId=@p1 AND Physical=@p2 AND Revision=@p7
                """,Org,Subject,id,next,m.Kind=="receive"?m.Party:item.Party,m.Kind=="ship"?m.Peer:m.Kind=="refuse"?item.Peer:"",m.Doc,item.Rev)!=1)
                throw Conflict("库存版本已变化");
        }
        return change;
    }
}
