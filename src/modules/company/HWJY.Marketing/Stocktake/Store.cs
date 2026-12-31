using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Yitter.IdGenerator;
using static HWJY.Marketing.Stocktake.Session;

namespace HWJY.Marketing.Stocktake;

internal sealed class Store(Session db, Access actor)
{
    private static StockFault Missing() => new("Missing","id","原单不存在或超出可见范围");
    internal static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    internal Sheet Load(string id, bool write)
    {
        if (!long.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out var key) || key<=0 || id!=key.ToString())
            throw Missing();
        var row = db.Read("""
            SELECT Payload FROM mkt_st_task WHERE OrgId=@p0 AND SubjectId=@p1 AND OwnerId=@p2 AND Id=@p3
            """ + (write ? " FOR UPDATE" : " FOR SHARE"), r => Decode<Sheet>(r.GetString(0)),
            actor.Org,actor.Subject,actor.Owner,key).SingleOrDefault();
        if (row == null || !actor.CanSee(row.Plan.Category)) throw Missing();
        CheckParties(row.Plan);
        return row;
    }

    public DetailView Detail(DetailInput input)
    {
        var task = Load(input.Id,false);
        var history = db.Read("SELECT Detail FROM mkt_st_history WHERE TaskId=@p0 ORDER BY Revision",
            r => Decode<HistoryView>(r.GetString(0)),task.Id);
        return new(task.View(actor),history.ToArray());
    }

    public PageView Page(StockPageInput input)
    {
        if (input.Page is <1 or >10000 || input.Size is <1 or >100 || input.Keyword?.Length>32 ||
            input.Status is not (null or "" or "unreported" or "accepted" or "returned" or "checked" or "approved"
                or "zero" or "included" or "missing" or "pending" or "duplicate" or "outside"))
            throw new StockFault("Query","page","请核对状态、关键字与分页（每页至多 100 条）");
        // Lab roster is deliberately bounded. Filter before computing totals and before pagination.
        var keyword = input.Keyword?.Trim() ?? "";
        var rows = db.Read("""
            SELECT Payload FROM mkt_st_task WHERE OrgId=@p0 AND SubjectId=@p1 AND OwnerId=@p2
              AND (@p3='' OR LOCATE(@p3,CONCAT_WS(' ',Id,Period,ProductCode,Warehouse,BatchId,Category,Cycle))>0)
              AND (@p4='all' OR (@p4='channel')=(Category LIKE 'channel%'))
            ORDER BY Id DESC LIMIT 2001
            """,r=>Decode<Sheet>(r.GetString(0)),actor.Org,actor.Subject,actor.Owner,keyword,
            actor.Duty switch { "warehouse"=>"factory","delegate" or "sales"=>"channel", _=>"all" });
        if (rows.Count>2000) throw new StockFault("Limit","keyword","请缩小范围后再查询");
        var visible = rows.Where(x=>{
            if(!actor.CanSee(x.Plan.Category)) return false;
            try { CheckParties(x.Plan); return true; }
            catch(StockFault) { return false; }
        }).ToList();
        var counts = new[] {"included","missing","pending","duplicate","outside"}
            .ToDictionary(state=>state,state=>visible.Count(x=>x.Coverage==state));
        counts["zero"] = visible.Count(x=>x.Count?.Total==0);
        var matches = visible.Where(x=>input.Status is null or "" || input.Status==x.Status ||
            input.Status==x.Coverage || input.Status=="zero" && x.Count?.Total==0).ToArray();
        return new(matches.Length,matches.Skip((input.Page-1)*input.Size).Take(input.Size).Select(x=>x.View(actor)).ToArray(),counts);
    }

    internal void CheckParties(Plan p)
    {
        if(p.Dealer==null && p.Shop==null && (!IntegrationService.Enabled || !p.Category.StartsWith("channel",StringComparison.Ordinal))) return;
        if(!ChannelService.Enabled || p.Category!="channel1" || string.IsNullOrWhiteSpace(p.Dealer) || string.IsNullOrWhiteSpace(p.Shop))
            throw Access.Denied();
        if(!db.Read("""
            SELECT d.Code,s.Code,s.ManagerId FROM mkt_ch_party d JOIN mkt_ch_party s
              ON d.SubjectId=s.SubjectId AND d.OrgId=s.OrgId AND s.ParentCode=d.Code AND s.Region=d.Region
            WHERE d.OrgId=@p0 AND d.SubjectId=@p1 AND d.Code=@p2 AND s.Code=@p3 AND d.ManagerId=@p4
              AND d.Tier=1 AND s.Tier=3 AND d.Enabled=1 AND s.Enabled=1
              AND UTC_DATE() BETWEEN d.Starts AND d.Ends AND UTC_DATE() BETWEEN s.Starts AND s.Ends FOR SHARE
            """,r=>r.GetString(0)==p.Dealer && r.GetString(1)==p.Shop &&
              (actor.Duty is not ("delegate" or "sales") || r.GetInt64(2)==actor.User),
              actor.Org,actor.Subject,p.Dealer,p.Shop,actor.Owner).SingleOrDefault()) throw Access.Denied();
    }

    private Sheet Prepare(Plan p)
    {
        var snapshot = StockRules.Freeze(p, actor.Subject.ToString(), actor.Org.ToString());
        if (!actor.CanSee(p.Category)) throw Access.Denied();
        CheckParties(p);
        // A pending observation is not an authority and must not crowd out an independently verified snapshot.
        if (snapshot.Authority != "PENDING")
        {
            var cutoff = DateTimeOffset.Parse(p.Cutoff,CultureInfo.InvariantCulture).UtcDateTime;
            db.Write("""
                INSERT INTO mkt_st_source (OrgId,SubjectId,Ledger,Category,Period,SourceVersion,Authority,CutoffUtc)
                VALUES (@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7) ON DUPLICATE KEY UPDATE Authority=Authority
                """,actor.Org,actor.Subject,snapshot.Ledger,p.Category,p.Period,snapshot.SourceVersion,snapshot.Authority,cutoff);
            bool matches = db.Read("""
                SELECT SourceVersion,Authority,CutoffUtc FROM mkt_st_source
                WHERE OrgId=@p0 AND SubjectId=@p1 AND Ledger=@p2 AND Category=@p3 AND Period=@p4 FOR UPDATE
                """,r=>r.GetString(0)==snapshot.SourceVersion && r.GetString(1)==snapshot.Authority && r.GetDateTime(2)==cutoff,
                actor.Org,actor.Subject,snapshot.Ledger,p.Category,p.Period).Single();
            if (!matches) throw new StockFault("Authority","plan.cutoff","该主体、账套、对象及期间已有不同权威快照");
        }

        // V1: one initial count per business object. A second period is retained as a duplicate for investigation.
        bool duplicate = p.Cycle=="first" && db.Read("""
            SELECT Id FROM mkt_st_task WHERE OrgId=@p0 AND SubjectId=@p1 AND Cycle='first' AND Category=@p2
            AND ProductCode=@p3 AND BatchId=@p4 AND Warehouse=@p5 AND Period<>@p6
            AND JSON_UNQUOTE(JSON_EXTRACT(Payload,'$.Plan.Bin'))=@p7
            AND JSON_EXTRACT(Payload,'$.Duplicate')=false LIMIT 1
            """,r=>r.GetInt64(0),actor.Org,actor.Subject,p.Category,p.ProductCode,p.BatchId,p.Warehouse,p.Period,p.Bin).Count>0;
        return new Sheet { Id=YitIdHelper.NextId(), Owner=actor.Owner, Plan=p, Snapshot=snapshot, Duplicate=duplicate };
    }

    internal Sheet? Inspect(string operation, Guid key, object input)
    {
        var (id, version) = input switch
        {
            ReviewInput x => (x.Id, x.Version),
            CheckInput x => (x.Id, x.Version),
            _ => throw Access.Denied()
        };
        var task = Load(id, false);
        if (!JointReview.Required(task)) return null;
        // A committed retry is read from the immutable receipt, never a new approval.
        if (Replay(Request(operation, key), Hash(Json(input))) != null) return null;
        if (task.Revision != version) throw new StockFault("Stale","version","原单已更新，请刷新后核对");
        if (input is ReviewInput review && !actor.Actions(task).Contains(review.Decision))
            throw new StockFault("Review","decision","岗位或复核顺序不匹配");
        CheckSource(task);
        return task;
    }

    internal void CheckSource(Sheet task)
    {
        var s = task.Snapshot;
        var p = task.Plan;
        var expected = StockRules.Freeze(p, actor.Subject.ToString(), actor.Org.ToString());
        if (Json(s) != Json(expected) || !db.Read("""
            SELECT Authority,SourceVersion,CutoffUtc FROM mkt_st_source
            WHERE OrgId=@p0 AND SubjectId=@p1 AND Ledger=@p2 AND Category=@p3 AND Period=@p4 FOR SHARE
            """,r => r.GetString(0)==s.Authority && r.GetString(1)==s.SourceVersion &&
                r.GetDateTime(2)==DateTimeOffset.Parse(p.Cutoff,CultureInfo.InvariantCulture).UtcDateTime,
            actor.Org,actor.Subject,s.Ledger,p.Category,p.Period).SingleOrDefault())
            throw JointReview.Changed();
    }

    private string Request(string operation, Guid key) => Hash($"{actor.User}/{actor.Org}/{actor.Subject}/{operation}/{key:D}");
    private Receipt? Replay(string request, string digest)
    {
        var saved = db.Read("SELECT Digest,Result FROM mkt_st_receipt WHERE RequestKey=@p0",
            r=>(Digest:r.GetString(0),Receipt:Decode<Receipt>(r.GetString(1))),request).SingleOrDefault();
        if (saved.Receipt==null) return null;
        if (saved.Digest!=digest) throw new StockFault("Conflict","Idempotency-Key","该请求标识已绑定其他内容");
        return saved.Receipt;
    }

    public Receipt Execute(string operation,Guid key,object input, JointReview? proof = null)
    {
        string request = Request(operation,key);
        string digest = Hash(Json(input));

        // A pending observation has no authoritative source row to lock. If two requests race,
        // restore the pre-write state before looking up the winning receipt under READ COMMITTED.
        db.Write("SAVEPOINT st_before_write");
        try { return Persist(input,request,digest,proof); }
        catch (MySqlConnector.MySqlException e) when (e.Number == 1062)
        {
            db.Write("ROLLBACK TO SAVEPOINT st_before_write");
            if (Replay(request,digest) is Receipt committed) return committed;
            throw;
        }
    }

    private Receipt Persist(object input, string request, string digest, JointReview? proof)
    {
        var (id,version) = input switch
        {
            ReportInput x => (x.Id,x.Version),
            ReviewInput x => (x.Id,x.Version),
            CheckInput x => (x.Id,x.Version),
            _ => ("",0)
        };
        if (input is CreateInput && Replay(request,digest) is Receipt created) return created;
        var task = input is CreateInput create ? Prepare(create.Plan) : Load(id,true);
        if (Replay(request,digest) is Receipt previous) return previous;
        if (task.Revision!=version) throw new StockFault("Stale","version","原单已更新，请刷新后核对");
        if (JointReview.Checks(input))
        {
            CheckSource(task);
            if (JointReview.Required(task) || proof != null) JointReview.RequireMatch(proof, task);
        }
        if (input is not CheckInput || task.BatchKey==null)
        {
            var prior = task.Count;
            task.Apply(actor,input);
            task.Revision++;
            var plan = task.Plan;
            if (input is CreateInput)
            {
                var periodKey = plan.Cycle=="first" && !task.Duplicate ? "opening" : plan.Period;
                string business = Hash($"{plan.Cycle}/{plan.Category}/{periodKey}/{plan.Warehouse}/{plan.Bin}/{plan.ProductCode}/{plan.BatchId}");
                db.Write("""
                    INSERT INTO mkt_st_task
                    (Id,OrgId,SubjectId,OwnerId,BusinessKey,Period,Category,ProductCode,Warehouse,BatchId,Cycle,Revision,State,Payload)
                    VALUES (@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13)
                    """,task.Id,actor.Org,actor.Subject,actor.Owner,business,plan.Period,plan.Category,plan.ProductCode,plan.Warehouse,
                    plan.BatchId,plan.Cycle,task.Revision,task.Status,Json(task));
            }
            else if (db.Write("""
                UPDATE mkt_st_task SET Revision=@p0,State=@p1,Payload=@p2
                WHERE OrgId=@p3 AND SubjectId=@p4 AND Id=@p5 AND Revision=@p6
                """,task.Revision,task.Status,Json(task),actor.Org,actor.Subject,task.Id,version)!=1)
                throw new StockFault("Stale","version","版本已变化");
            if (input is ReportInput && task.Count != null && task.Coverage is not ("outside" or "duplicate") && task.Snapshot.OwnershipClear)
            {
                foreach (var item in task.Count.PhysicalIds.Except(prior?.PhysicalIds ?? []))
                    db.Write("INSERT INTO mkt_st_item (OrgId,SubjectId,Period,PhysicalKey,TaskId) VALUES (@p0,@p1,@p2,@p3,@p4)",
                        actor.Org,actor.Subject,plan.Period,Hash(item),task.Id);
            }
            var history = task.History(actor,input);
            db.Write("""
                INSERT INTO mkt_st_history (TaskId,Revision,Actor,Action,OccurredUtc,Detail,BatchKey)
                VALUES (@p0,@p1,@p2,@p3,UTC_TIMESTAMP(6),@p4,@p5)
                """,task.Id,task.Revision,actor.User,history.Action,Json(history),task.BatchKey);
        }
        var receipt = new Receipt(task.Id.ToString(),task.Revision,task.Status,task.BatchKey);
        db.Write("INSERT INTO mkt_st_receipt (RequestKey,Digest,TaskId,Revision,Result) VALUES (@p0,@p1,@p2,@p3,@p4)",
            request,digest,task.Id,task.Revision,Json(receipt));
        return receipt;
    }
}
