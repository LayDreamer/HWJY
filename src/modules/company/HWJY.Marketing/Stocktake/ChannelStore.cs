using System.Globalization;
using System.Text.RegularExpressions;
using HWJY.Marketing.Contracts;
using static HWJY.Marketing.Stocktake.Session;

namespace HWJY.Marketing.Stocktake;

internal sealed partial class ChannelStore(Session db, Access actor, string key, string operation, Action<StockFact> append)
{
    private long Org => actor.Org;
    private long Subject => actor.Subject;
    private const string ScopeSql="OrgId=@p0 AND SubjectId=@p1";
    private static StockFault Invalid(string reason,string field="input")=>new("Input",field,reason);
    private static StockFault Conflict(string reason)=>new("Conflict","doc",reason);
    private static bool Valid(string? value)=>value!=null && Regex.IsMatch(value,@"\A[A-Z0-9][A-Z0-9_-]{0,31}\z");
    private static long Id(string text)=>long.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out long id)
        && id>0 && text==id.ToString() ? id : throw Invalid("请输入有效编号");
    private bool Restricted=>actor.Duty is "delegate" or "sales";
    private static bool Multi=>Environment.GetEnvironmentVariable("HWJY_MKT03")=="trial-v1";
    public ScopeView Scope()
    {
        var scope=StandardScope();
        return Multi && !Restricted && actor.Grants.Contains("detail")
            ? scope with { Actions=[..scope.Actions,"orders"] } : scope;
    }
    private ScopeView StandardScope()=>new(Org.ToString(),Subject.ToString(),actor.Duty,IntegrationService.Enabled &&
        db.Read("""
          SELECT 1 FROM base_user_role ur JOIN base_role_permission rp ON rp.RoleId=ur.RoleId
          JOIN base_permission p ON rp.PermissionId=p.Id WHERE ur.UserId=@p0 AND p.Enabled=1 AND p.IsDeleted=0
          AND p.Code='api:admin:integration:execute'
          """,r=>true,actor.User).Any() ? [..actor.Grants,"integration"] : actor.Grants);
    private const string PartySql="SELECT Code,ParentCode,Tier,Name,Region,ManagerId,Enabled,Starts,Ends,Revision FROM mkt_ch_party WHERE "+ScopeSql;
    private static Party Map(MySqlConnector.MySqlDataReader r)=>new(r.GetString(0),r.GetString(1),r.GetInt32(2),
        r.GetString(3),r.GetString(4),r.GetInt64(5).ToString(),r.GetBoolean(6),r.GetDateOnly(7),r.GetDateOnly(8),r.GetInt32(9));
    private const string EventSql="SELECT Doc,Kind,Party,Peer,RefDoc,Qty,TaskId,ActorId,AtUtc,Detail FROM mkt_ch_event WHERE "+ScopeSql;
    private static ChannelEvent Event(MySqlConnector.MySqlDataReader r,bool detail)=>new(r.GetString(0),r.GetString(1),
        r.GetString(2),r.GetString(3),r.GetString(4),r.GetInt32(5),r.GetInt64(6).ToString(),r.GetInt64(7).ToString(),
        r.GetDateTime(8).ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ"),detail?r.GetString(9):null);
    private string Visible=> Restricted ? " AND Party IN (SELECT Code FROM mkt_ch_party WHERE "+ScopeSql+
        " AND ManagerId=@p2 AND Enabled=1 AND UTC_DATE() BETWEEN Starts AND Ends)" : "";
    public ChannelEvent Detail(string doc)=>db.Read(EventSql+" AND Doc=@p3"+Visible,r=>Event(r,true),
        Org,Subject,actor.User,doc).SingleOrDefault() ?? throw new StockFault("Missing","doc","原单不可见");

    public ChannelPage Page(ChannelQuery q)
    {
        if(q.Page is <1 or >10000 || q.Size is <1 or >100 || q.Filter is null or {Length:>80}) throw Invalid("分页或筛选范围无效");
        if(q.Order!=null || q.Bottle!=null || q.Product!="" || q.Line!="" || q.Mode!="") return Orders(q);
        var task=string.IsNullOrEmpty(q.TaskId)?0:Id(q.TaskId);
        var where=ScopeSql+" AND (LOCATE(@p3,Name)>0 OR LOCATE(@p3,Code)>0 OR LOCATE(@p3,Region)>0)"+
            (Restricted?" AND ManagerId=@p2 AND Enabled=1 AND UTC_DATE() BETWEEN Starts AND Ends":"");
        object[] args=[Org,Subject,actor.User,q.Filter,q.Size,(q.Page-1)*q.Size,task];
        var total=db.Read("SELECT COUNT(*) FROM mkt_ch_party WHERE "+where,r=>r.GetInt32(0),args).Single();
        var parties=db.Read(PartySql.Replace(ScopeSql,where)+" ORDER BY Tier,Code LIMIT @p4 OFFSET @p5",Map,args);
        var events=db.Read(EventSql+Visible+"""
             AND (@p6=0 OR TaskId=@p6) AND (LOCATE(@p3,Party)>0 OR LOCATE(@p3,Peer)>0 OR LOCATE(@p3,Doc)>0 OR LOCATE(@p3,RefDoc)>0)
             ORDER BY Seq DESC LIMIT @p4 OFFSET @p5
            """,r=>Event(r,false),args);
        List<Balance> balances=[];
        Account? posted=null;
        if(task!=0)
        {
            if(!Restricted) CheckTask(q.TaskId);
            balances=db.Read("SELECT Party,State,Peer,LastDoc,COUNT(*) FROM mkt_ch_item WHERE "+ScopeSql+Visible+
                " AND TaskId=@p3 GROUP BY Party,State,Peer,LastDoc ORDER BY Party,State,LastDoc",
                r=>new Balance(r.GetString(0),r.GetString(1),r.GetString(2),r.GetInt32(4),r.GetString(3)),Org,Subject,actor.User,task);
            if(!Restricted)
                posted=db.Read("""
                    SELECT COALESCE(SUM(StockDelta),0),COALESCE(SUM(TransitDelta),0),COALESCE(SUM(NetSale),0),COALESCE(SUM(Opened),0),
                    (SELECT COUNT(*) FROM mkt_ch_event WHERE OrgId=@p0 AND SubjectId=@p1 AND TaskId=@p2 AND Kind<>'note')-COUNT(*)
                    FROM mkt_ch_fact WHERE OrgId=@p0 AND SubjectId=@p1 AND TaskId=@p2
                    """,r=>new Account(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4)),Org,Subject,task).Single();
        }
        return new(total,parties.ToArray(),events.ToArray(),balances.ToArray(),posted);
    }

    private Sheet CheckTask(string id)
    {
        var store=new Store(db,Access.Resolve(db,actor.User,Org,"detail"));
        var task=store.Load(id,false);
        if(!task.Plan.Category.StartsWith("channel",StringComparison.Ordinal)) throw Access.Denied();
        store.CheckSource(task);
        return task;
    }

    private static readonly Lazy<CodeTrace.SampleTraceSource> Samples=new(()=>new());
    public Recognition Trace(ScanInput input)
    {
        if(Restricted) throw Access.Denied();
        var t=CheckTask(input.TaskId);
        if(input.Source is "ETS" or "NANDA")
        {
            // Explicit synthetic crosswalk. Never use a channel hint to choose the source domain.
            if(Org!=850802000000000001L || Subject!=51001 || actor.Duty is not ("owner" or "region"))
                throw Access.Denied();
            var at=DateTimeOffset.Parse(t.Plan.Cutoff,CultureInfo.InvariantCulture);
            var result=Samples.Value.Resolve("A","73031001",input.Alias,at);
            if(result.Status!="Identified") throw Invalid(result.Reason,"scan");
            if(result.SourceInstance!=input.Source+"-A" || result.ProductCode!=t.Plan.ProductCode ||
                result.BatchId!=t.Plan.BatchId || result.CodeType!=input.Unit)
                throw Invalid("来源、商品、批次或包装与任务不符");
            var members=result.Historical.Nodes.Where(n=>n.CodeType=="瓶").Select(n=>n.PhysicalItemId).Distinct().ToArray();
            return new("***",result.SourceInstance,result.ProductCode,result.BatchId,t.Snapshot.UnitRuleVersion,
                result.RelationVersion,result.OccurredAt,members.Length,result.Historical.Nodes.Select(n=>n.CodeType+" / "+n.CodeId).ToArray());
        }
        if(input.Source!="A05") throw Invalid("未知来源");
        var ids=Identify(t,input.Alias,input.Unit);
        return new("***"+input.Alias[^2..],input.Source,t.Plan.ProductCode,t.Plan.BatchId,t.Snapshot.UnitRuleVersion,
            t.Snapshot.RelationVersion,t.Plan.Cutoff,ids.Length,ids.Select(i=>Store.Hash(i)[..16]).ToArray());
    }

    private static string[] Identify(Sheet t,string alias,string unit)
    {
        var line=new CountLine("code",1,unit,alias);
        int units=SampleCatalog.Normalize(t.Plan,t.Snapshot,line,"scan");
        return SampleCatalog.Recognize(t.Plan,t.Snapshot,line,units,"scan").ToArray();
    }

    public ChannelReceipt Write(object input,bool child=false,StandardCheck? standard=null)
    {
        if(!Guid.TryParseExact(key,"D",out var uuid) || uuid==Guid.Empty) throw Invalid("缺少请求号","Idempotency-Key");
        string request=Store.Hash($"{Org}/{Subject}/{actor.User}/{operation}/{uuid:D}");
        string digest=Store.Hash(input is ChannelNote note ? Json(new {note,AliasHash=Store.Hash(note.Scan.Alias??"")}) : Json(input));
        // Lock in stable order before reading a receipt or resolving a hierarchy.
        db.Read("SELECT Code FROM mkt_ch_party WHERE "+ScopeSql+" ORDER BY Code FOR UPDATE",r=>r.GetString(0),Org,Subject);
        if(input is Movement { Lines:not null } batch)
            return Batch(batch,request,digest);
        if(!child && Multi && input is Movement && db.Read(
            "SELECT 1 FROM mkt_m03_order WHERE "+ScopeSql+" AND RequestKey=@p2",r=>true,Org,Subject,request).Any())
            throw Conflict("请求号已用于多行订单");
        if(!child && input is Movement one &&
            (Reserved(one.Doc) || Reserved(one.RefDoc) || one.Kind is "refuse" or "back" ||
             Multi && db.Read("SELECT 1 FROM mkt_m03_order WHERE "+ScopeSql+" AND OrderNo=@p2",r=>true,Org,Subject,one.Doc).Any()))
            throw Conflict("请按多行原单办理");
        var replay=db.Read("SELECT Digest,Doc,Qty FROM mkt_ch_event WHERE RequestKey=@p0",
            r=>(Digest:r.GetString(0),Receipt:new ChannelReceipt(r.GetString(1),r.GetInt32(2))),request).SingleOrDefault();
        if(replay.Receipt!=null)
        {
            if(replay.Digest!=digest) throw Conflict("请求号已绑定不同内容");
            if(Restricted) Detail(replay.Receipt.Doc);
            return replay.Receipt;
        }
        var doc="CH-"+uuid.ToString("N");
        return input switch
        {
            PartyInput p=>Save(p.Party,doc),
            Movement m=>Move(m),
            ChannelNote n=>Note(n,doc),
            _=>throw Invalid("缺少办理内容")
        };

        ChannelReceipt Save(Party p,string id)
        {
            if(p==null || !Valid(p.Code) || p.Tier is <1 or >3 || p.Revision<0 || p.Parent==null ||
                string.IsNullOrWhiteSpace(p.Name) || p.Name.Length>80 || string.IsNullOrWhiteSpace(p.Region) ||
                p.Region.Length>40 || p.Starts.Year<2000 || p.Ends<p.Starts) throw Invalid("请核对档案、层级与有效期");
            var manager=Id(p.ManagerId);
            if(db.Read("SELECT Id FROM base_user WHERE Id=@p0 AND OrgId=@p1 AND Enabled=1 AND IsDeleted=0 AND COALESCE(Status,0)=0 FOR SHARE",
                r=>r.GetInt64(0),manager,Org).Count!=1) throw Access.Denied();
            Party? Find(string code)=>db.Read(PartySql+" AND Code=@p2 FOR UPDATE",Map,Org,Subject,code).SingleOrDefault();
            var old=Find(p.Code);
            if((old?.Revision??0)!=p.Revision) throw new StockFault("Stale","revision","档案版本已变化");
            if(p.Tier==1 ? p.Parent!="" : !Valid(p.Parent) || p.Parent==p.Code || Find(p.Parent) is not { Enabled:true } parent ||
                parent.Tier>=p.Tier || parent.Region!=p.Region || parent.Starts>p.Starts || parent.Ends<p.Ends)
                throw Invalid("上级层级、区域或有效期不匹配");
            if(old!=null && (old.Tier!=p.Tier || old.Parent!=p.Parent || old.Region!=p.Region || old.Enabled!=p.Enabled ||
                old.Starts!=p.Starts || old.Ends!=p.Ends || old.ManagerId!=p.ManagerId))
            {
                if(db.Read("SELECT Code FROM mkt_ch_party WHERE "+ScopeSql+" AND ParentCode=@p2 LIMIT 1",r=>true,Org,Subject,p.Code).Any() ||
                   db.Read("SELECT Doc FROM mkt_ch_event WHERE "+ScopeSql+" AND TaskId>0 AND (Party=@p2 OR Peer=@p2) LIMIT 1",r=>true,Org,Subject,p.Code).Any())
                    throw Conflict("请先核对下级及历史业务引用");
            }
            var next=p with {Revision=p.Revision+1};
            db.Write("""
                INSERT INTO mkt_ch_party(OrgId,SubjectId,Code,ParentCode,Tier,Name,Region,ManagerId,Enabled,Starts,Ends,Revision)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11)
                ON DUPLICATE KEY UPDATE ParentCode=@p3,Tier=@p4,Name=@p5,Region=@p6,ManagerId=@p7,Enabled=@p8,
                    Starts=@p9,Ends=@p10,Revision=@p11
                """,Org,Subject,p.Code,p.Parent,p.Tier,p.Name,p.Region,manager,p.Enabled,p.Starts,p.Ends,next.Revision);
            return Record(id,"save",p.Code,p.Parent,"",0,0,new {Before=old,After=next});
        }

        ChannelReceipt Note(ChannelNote n,string id)
        {
            var task=CheckTask(n.Scan.TaskId);
            if(n.Variance!=null)
            {
                var review=Variance(task,n);
                return Record(id,"note","","",review.Original,0,task.Id,review);
            }
            if(n.Scan.Source is not ("ETS" or "NANDA" or "A05") || n.Scan.Alias is not {Length:>0 and <=128} ||
               n.Reason is not ("冲突" or "失效" or "缺失" or "已复核") || !SampleCatalog.IsReference(n.Evidence)) throw Invalid("核查凭据或原因无效");
            return Record(id,"note","","","",0,task.Id,new {n.Scan.Source,CodeRef=Store.Hash(n.Scan.Alias),n.Reason,n.Evidence});
        }

        ChannelReceipt Move(Movement m)
        {
            var t=CheckTask(m.TaskId);
            var change=Apply(t,m,standard);
            object details=new {t.Plan.ProductCode,t.Plan.BatchId,t.Snapshot.StandardUnit,t.ApprovedVersion,t.BatchKey,
                m.Evidence,Physical=change.Ids.Select(i=>Store.Hash(i)[..16])};
            if(t.Plan.Dealer is {} dealer && t.Plan.Shop is {} shop)
            {
                var region=db.Read(PartySql+" AND Code=@p2",Map,Org,Subject,shop).Single().Region;
                details=new OrderLine(Org.ToString(),Subject.ToString(),dealer,shop,region,t.Plan.ProductCode,
                    t.Plan.BatchId,t.Snapshot.MappingVersion,t.Snapshot.UnitRuleVersion,t.Snapshot.RelationVersion,
                    m.TaskId,m.Version,m.Kind,m.Doc,m.RefDoc,change.Ids.Select(i=>Store.Hash(i)).ToArray(),
                    m.Buyer==null?null:Store.Hash($"{Org}/{Subject}/{m.Buyer}")[..32],m.Evidence,t.Snapshot.ProductId,t.Snapshot.StandardUnit);
            }
            var result=Record(m.Doc,m.Kind,m.Party,m.Peer,m.RefDoc,change.Ids.Length,t.Id,details);
            append(new(Org.ToString(),Subject.ToString(),m.TaskId,m.Doc,m.Party,change.Stock,change.Transit,change.Sale,change.Open,DateTime.UtcNow));
            return result;
        }

        ChannelReceipt Record(string id,string kind,string party,string peer,string reference,int quantity,long taskId,object detail)
        {
            db.Write("""
                INSERT INTO mkt_ch_event(OrgId,SubjectId,ActorId,RequestKey,Digest,Doc,Kind,RefDoc,Party,Peer,Qty,TaskId,Detail,AtUtc)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,UTC_TIMESTAMP(6))
                """,Org,Subject,actor.User,request,digest,id,kind,reference,party,peer,quantity,taskId,Json(detail));
            return new(id,quantity);
        }
    }
}
