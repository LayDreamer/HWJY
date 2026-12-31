using System.Data;
using HWJY.Data.Contracts;
using System.Net;
using HWJY.Marketing.Engagement;
using HWJY.Marketing.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db.Transaction;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Domain.Role;
using ZhonTai.Admin.Services;
using ZhonTai.Admin.Services.User;
using ZhonTai.DynamicApi;
using ZhonTai.DynamicApi.Attributes;

namespace HWJY.Marketing.Stocktake;

public interface ILinkRuntime
{
    IFreeSql Database {get;}
    Hwjy.Messaging.Contracts.IOutboxWriter Writer {get;}
}
public sealed record LinkPartition(string Uuid,long Org,string Subject,string Binding,IFreeSql Database,
    Hwjy.Messaging.Contracts.IOutboxWriter Writer);
public interface ILinkDirectory : ILinkRuntime
{
    IReadOnlyList<LinkPartition> Partitions { get; }
}
public sealed record WorkspaceOption(string Org,string Subject,string Shop,string Identity,string[] Actions);
public record LinkRequest(string ExpectedOrgId,string Subject,string Identity,Command Action,string Sale="",string Bottle="",int? After=null,
    string? Revision=null,string? Digest=null,string Line="")
{
    public string Member { get; init; } = "";
    public int Page { get; init; } = 1;
}

[DynamicApi(Area=AdminConsts.AreaName)]
public class IntegrationService(UnitOfWorkManagerCloud manager,IUserService users,IHttpContextAccessor http,
    IHostEnvironment environment,ILinkRuntime runtime,HWJY.Data.Contracts.IGovernedProducts catalog) : BaseService,IDynamicApi
{
    public static bool Enabled=>ChannelService.Enabled &&
        Environment.GetEnvironmentVariable("HWJY_INTEGRATION")=="split-review-v1";

    private IReadOnlyList<LinkPartition> Partitions => ((ILinkDirectory)runtime).Partitions;

    // Require menu, scope, operation and API on the same live department role.
    private string[] Buttons(Session db,long org) => db.Read("""
        SELECT p.Code FROM base_user u
        JOIN base_org o ON o.Id=u.OrgId AND o.Enabled=1 AND o.IsDeleted=0 AND COALESCE(o.TenantId,0)=0
        JOIN base_user_org uo ON uo.UserId=u.Id AND uo.OrgId=o.Id
        JOIN base_user_role ur ON ur.UserId=u.Id
        JOIN base_role r ON r.Id=ur.RoleId AND r.IsDeleted=0 AND r.DataScope=3 AND COALESCE(r.TenantId,0)=0
        JOIN base_role_permission rp ON rp.RoleId=r.Id
        JOIN base_permission p ON p.Id=rp.PermissionId AND p.Enabled=1 AND p.IsDeleted=0
        JOIN base_permission menu ON menu.Id=p.ParentId AND menu.Enabled=1 AND menu.IsDeleted=0
        JOIN base_view v ON v.Id=menu.ViewId AND v.Enabled=1 AND v.IsDeleted=0
        JOIN base_permission root ON root.Id=menu.ParentId AND root.Enabled=1 AND root.IsDeleted=0
        JOIN base_role_permission mp ON mp.PermissionId=menu.Id AND mp.RoleId=r.Id
        JOIN base_role_permission sp ON sp.RoleId=r.Id AND sp.PermissionId=850820000000000002
        JOIN base_permission s ON s.Id=sp.PermissionId AND s.ParentId=menu.Id AND s.Enabled=1 AND s.IsDeleted=0
        JOIN base_permission_api sa ON sa.PermissionId=s.Id
        JOIN base_api lookup ON lookup.Id=sa.ApiId AND lookup.Path='/api/admin/integration/scope'
          AND lookup.HttpMethods='GET' AND lookup.Enabled=1 AND lookup.IsDeleted=0
          AND lookup.EnabledLog=1 AND lookup.EnabledParams=0 AND lookup.EnabledResult=0
        JOIN base_permission_api pa ON pa.PermissionId=p.Id
        JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0
        WHERE u.Id=@p0 AND u.OrgId=@p1 AND COALESCE(u.TenantId,0)=0 AND COALESCE(u.Status,0)=0 AND u.Enabled=1 AND u.IsDeleted=0
          AND menu.Id=850820000000000001 AND v.Path='marketing/workspace/index'
          AND s.Code='api:admin:integration:scope' AND p.Code LIKE 'api:admin:integration:%'
          AND a.Path='/api/admin/integration/execute' AND a.HttpMethods='POST'
          AND a.EnabledLog=1 AND a.EnabledParams=0 AND a.EnabledResult=0 FOR SHARE
        """,r=>r.GetString(0),User.Id,org).Distinct().ToArray();

    private static string Button(string identity,string op) => $"api:admin:integration:{identity}:{op}";

    [HttpGet]
    public async Task<WorkspaceOption[]> ScopeAsync()
    {
        var ctx=http.HttpContext!;
        ctx.Response.Headers.CacheControl="private, no-store";
        var permission=await users.GetDataPermissionAsync(ctx.Request.Path.Value);
        if(!Enabled || !StocktakeLab.Enabled(environment) || User.Id<=0 || (User.TenantId??0)!=0 ||
           ctx.Connection.RemoteIpAddress is not {} ip || !IPAddress.IsLoopback(ip) || permission==null ||
           permission.OrgId<=0 || permission.DataScope!=DataScope.Dept || permission.OrgIds?.Contains(permission.OrgId)!=true)
            throw ResultOutput.Exception("授权已失效","ST.Denied",403);
        var org=permission.OrgId;
        ctx.Items["P0.AuthorizedOrg"]=org;
        string[] buttons;
        using(var unit=manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted))
        {
            var db=new Session((MySqlTransaction)unit.GetOrBeginTransaction());
            db.Verify();
            buttons=Buttons(db,org);
            unit.Commit();
        }
        var result=new List<WorkspaceOption>();
        foreach(var route in Partitions.Where(p=>p.Org==org))
        {
            try
            {
                var terms=ReadTerms(route,org,route.Subject);
                using var unit=route.Database.CreateUnitOfWork();
                var db=new Session((MySqlTransaction)unit.GetOrBeginTransaction());
                var roles=db.Read("""
                    SELECT role_name FROM mkt_link_grant WHERE user_id=@p0 AND enabled=1
                    AND expires>UTC_TIMESTAMP(6) ORDER BY role_name FOR SHARE
                    """,r=>r.GetString(0),User.Id);
                foreach(var role in roles)
                {
                    var actions=buttons.Where(b=>b.StartsWith(Button(role,""),StringComparison.Ordinal))
                        .Select(b=>b.Split(':').Last()).Where(op=>Engagement.Access.RoleAllows(role,op)).ToArray();
                    if(actions.Contains(role is "member" or "dealer"?"mine":"desk"))
                        result.Add(new(org.ToString(),route.Subject,terms.Shop,role,actions));
                }
                unit.Commit();
            }
            catch(StockFault) { /* disabled binding */ }
            catch(MySqlException) { /* an unavailable partition cannot authorize a request */ }
        }
        if(result.Count==0) throw ResultOutput.Exception("没有可用的业务身份","ST.Denied",403);
        return result.ToArray();
    }

    [HttpPost]
    public async Task<object> ExecuteAsync([FromBody] LinkRequest input)
    {
        var ctx=http.HttpContext!;
        ctx.Response.Headers.CacheControl="private, no-store";
        try
        {
            if(!Enabled || !StocktakeLab.Enabled(environment) || User.Id<=0 || (User.TenantId??0)!=0 ||
               ctx.Connection.RemoteIpAddress is not {} ip || !IPAddress.IsLoopback(ip) ||
               !Guid.TryParseExact(ctx.Request.Headers["Idempotency-Key"],"D",out var key) || key==Guid.Empty)
                throw Access.Denied();
            var permission=await users.GetDataPermissionAsync(ctx.Request.Path.Value);
            if(permission==null || permission.OrgId<=0 || permission.DataScope!=DataScope.Dept ||
                permission.OrgIds?.Contains(permission.OrgId)!=true || input.ExpectedOrgId!=permission.OrgId.ToString())
                throw Access.Denied();
            var org=permission.OrgId;
            ctx.Items["P0.AuthorizedOrg"]=org;
            var route=Partitions.SingleOrDefault(p=>p.Org==org && p.Subject==input.Subject)??throw Access.Denied();
            var link=route.Database;
            var terms=ReadTerms(route,org,input.Subject);
            var cmd=input.Action??throw Access.Denied();
            if(cmd.Op is "mine" or "desk" && cmd.Op!=(input.Identity is "member" or "dealer"?"mine":"desk"))
                throw Access.Denied();
            // Resolve the reward from the authenticated partition, never a client supplied sale.
            // This read precedes the stock transaction. The reward transaction checks returns again.
            var reward=cmd.Op is "claim" or "redeem" ? RewardOrigin(link,cmd.Id) : null;
            VerifiedOrder? order=null;
            string? physical=null;
            using(var unit=manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted))
            {
                var db=new Session((MySqlTransaction)unit.GetOrBeginTransaction());
                db.Verify();
                if(cmd.Op is "adopt" or "returns" or "batch" or "page" or "results" or "trace")
                {
                    if(input.Identity!="manager") throw Access.Denied();
                    var grant=Access.Resolve(db,User.Id,org,"detail",true);
                    if(grant.Duty!="owner" || grant.Subject.ToString()!=input.Subject || !db.Read("""
                        SELECT 1 FROM base_user_role ur JOIN base_role_permission rp ON rp.RoleId=ur.RoleId
                        JOIN base_permission p ON rp.PermissionId=p.Id AND p.Enabled=1 AND p.IsDeleted=0
                        JOIN base_permission_api pa ON pa.PermissionId=p.Id
                        JOIN base_api a ON a.Id=pa.ApiId AND a.Enabled=1 AND a.IsDeleted=0
                        JOIN mkt_link_mandate m ON m.user_id=ur.UserId AND m.role_id=ur.RoleId AND m.org=@p1
                        WHERE ur.UserId=@p0 AND p.Code='api:admin:integration:execute' AND p.ParentId=850810000000000001
                        AND a.Path='/api/admin/integration/execute' AND a.HttpMethods='POST'
                        AND a.EnabledLog=1 AND a.EnabledParams=0 AND a.EnabledResult=0 FOR SHARE
                        """,r=>true,User.Id,org).Any()) throw Access.Denied();
                }
                else
                {
                    var buttons=Buttons(db,org);
                    if(!buttons.Contains(Button(input.Identity,cmd.Op)) ||
                       !buttons.Contains(Button(input.Identity,input.Identity is "member" or "dealer"?"mine":"desk")) ||
                       !Engagement.Access.RoleAllows(input.Identity,cmd.Op)) throw Access.Denied();
                }
                if(!db.Read("""
                    SELECT 1 FROM mkt_ch_party d JOIN mkt_ch_party s ON d.OrgId=s.OrgId AND d.SubjectId=s.SubjectId
                    AND d.Code=s.ParentCode AND s.Region=d.Region WHERE d.OrgId=@p0 AND d.SubjectId=@p1 AND
                    d.Code=@p2 AND s.Code=@p3 AND d.Tier=1 AND s.Tier=3 AND d.Region=@p4 AND d.Enabled=1 AND s.Enabled=1
                    AND UTC_DATE() BETWEEN d.Starts AND d.Ends AND UTC_DATE() BETWEEN s.Starts AND s.Ends
                    AND (@p5<>'dealer' OR d.ManagerId=@p6) AND (@p5<>'store' OR s.ManagerId=@p6) FOR SHARE
                    """,r=>true,org,terms.Subject,terms.Dealer,terms.Shop,terms.Region,input.Identity,User.Id).Any())
                    throw Access.Denied();
                if(reward!=null)
                {
                    var purchase=OrderReader.Load(db,terms,reward.Value.Doc);
                    if(!purchase.Sale.Physical.Contains(reward.Value.Bottle) || purchase.ResalePending ||
                       purchase.Returns.Any(r=>r.Physical.Contains(reward.Value.Bottle)) ||
                       purchase.Opened.Contains(reward.Value.Bottle)) throw new Refusal("RewardReview");
                }
                if(cmd.Op is "scan" or "returns")
                {
                    var saleDoc=input.Sale;
                    if(input.Line!="")
                    {
                        if(Environment.GetEnvironmentVariable("HWJY_MKT03")!="trial-v1") throw Access.Denied();
                        saleDoc=db.Read("""
                            SELECT Doc FROM mkt_m03_line WHERE OrgId=@p0 AND SubjectId=@p1 AND OrderNo=@p2 AND LineId=@p3 FOR SHARE
                            """,r=>r.GetString(0),org,terms.Subject,input.Sale,input.Line).SingleOrDefault()??throw Access.Denied();
                    }
                    order=OrderReader.Load(db,terms,saleDoc);
                    if(cmd.Op=="scan")
                    {
                        if(cmd.Value!=input.Sale || input.Bottle.Length!=64) throw Access.Denied();
                        if(order.ResalePending) throw new Refusal("ResaleReview");
                        if(ChannelStore.Reserved(saleDoc) && !Mkt04Rights.PhysicalTrial)
                            throw new Refusal("ParticipationRulePending");
                        cmd=cmd with {Value=saleDoc};
                        physical=input.Bottle;
                    }
                }
                unit.Commit();
            }
            var person=input.Identity=="store"?terms.Shop:Store.Hash($"{org}/{terms.Subject}/{User.Id}")[..32];
            var actor=new Actor(person,User.Id,input.Identity,org,terms.Subject);
            var evidence=new OrderEvidence(terms,actor,order,physical);
            if(Environment.GetEnvironmentVariable("HWJY_I02")=="split-v1" &&
               cmd.Op is "adopt" or "batch" or "page" or "results" or "trace" or "create" or "save" or "approve" or "publish" or "scan")
            {
                var binding=Local(link,evidence,(_,b)=>b);
                ctx.Items["I02.Org"]=org;
                ctx.Items["I02.Scope"]=new HWJY.Data.Contracts.Data01.Scope(binding.Tenant,binding.Org,
                    route.Binding+"/"+User.Id,["products","read","adopt","audit"]);
                if(cmd.Op is "batch" or "page" or "results" or "trace")
                {
                    if(!long.TryParse(cmd.Id,out var id) || id<=0) throw Access.Denied();
                    var feed=(IBatchFeed?)ctx.RequestServices.GetService(typeof(IBatchFeed))??throw Access.Denied();
                    var state=feed.Status(CollectPages.Key(binding.Key(id)));
                    var version=state.Version;
                    if(cmd.Op=="batch") return state;
                    if(version.Revision!=input.Revision || version.Digest!=input.Digest || input.After is not int offset)
                        throw Access.Denied();
                    return cmd.Op switch {
                        "page"=>feed.Read(version,offset,50),
                        "results"=>feed.Results(version,offset,50),
                        "trace"=>feed.Trace(version,offset),
                        _=>throw Access.Denied()
                    };
                }
            }
            if(cmd.Op=="returns" && input.Identity=="manager" && order!=null)
                return Review(link,evidence,order,key,actor,input.Page);
            if(cmd.Op=="adopt" && actor.Role=="manager" && long.TryParse(cmd.Id,out var batch) && batch>0)
                return Adopt(link,evidence,actor,batch,key,input);
            if(cmd.Op is "create" or "save" or "approve" or "publish" or "scan")
            {
                RequireCurrent(link,evidence);
            }
            var service=new EngagementService(link,route.Writer,evidence);
            if(cmd.Op is "mine" or "desk") return service.Read(actor,input.Member,input.Page);
            return service.Execute(actor,key,cmd);
        }
        catch(Exception e) when(e is StockFault or Refusal)
        { throw ResultOutput.Exception("身份、权限、版本或原单证据不满足要求","ST.Denied",403); }
        catch(MySqlException error)
        {
            Console.Error.WriteLine($"Link database error {error.Number} trace {ctx.TraceIdentifier}");
            throw ResultOutput.Exception("依赖未就绪，请按原键核对","ST.Unavailable",503);
        }
        catch(Exception) { throw ResultOutput.Exception("依赖未就绪，请按原键核对","ST.Unavailable",503); }
    }

    private static FeedBinding Binding(Session db,OrderTerms terms)=>db.Read("""
        SELECT tenant,source_org,instance,company,object_id,standard_id FROM mkt_link_feed
        WHERE binding=@p0 AND enabled=1 FOR SHARE
        """,r=>new FeedBinding(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),
            r.GetString(4),r.GetString(5),terms.Product),terms.Binding).SingleOrDefault()??throw Access.Denied();

    private static T Local<T>(IFreeSql link,OrderEvidence evidence,Func<Session,FeedBinding,T> operation)
    {
        using var unit=link.CreateUnitOfWork();
        var tx=(MySqlTransaction)unit.GetOrBeginTransaction();
        evidence.Check(tx);
        var db=new Session(tx);
        var result=operation(db,Binding(db,evidence.Terms));
        unit.Commit();
        return result;
    }

    private record Historical(AdoptionFact fact,string disposition,string? reason,string StandardId,
        int? sequence=null,string? proof=null);

    private void RequireCurrent(IFreeSql link,OrderEvidence evidence)
    {
        var terms=evidence.Terms;
        var (scope,saved)=Local(link,evidence,(db,binding)=>
        {
            var history=db.Read("""
                SELECT payload FROM mkt_link_adoption
                WHERE binding=@p0 AND payload->>'$.disposition'='Adopted' AND payload->>'$.fact.Code'=@p1
                AND payload->>'$.StandardId'=@p2 ORDER BY recorded DESC,origin DESC LIMIT 1
                """,r=>Session.Decode<Historical>(r.GetString(0)),terms.Binding,terms.Product,terms.StandardId)
                .SingleOrDefault()??throw new Refusal("AdoptionRequired");
            return (binding,history);
        });
        var f=saved.fact;
        if(scope.Reject(f)!=null || !long.TryParse(f.Batch,out long batch)) throw new Refusal("StaleMapping");
        var feed=CollectPages.Resolve(http.HttpContext!.RequestServices);
        if(saved.sequence is int seq && feed!=null)
        {
            var key=scope.Key(batch);
            var status=feed.Status(key);
            var v=status.Version;
            if(!status.Complete || v.Key!=key || status.Governed!=v.Total || status.Acknowledged!=v.Total ||
                v.Revision!=f.Revision || v.Digest!=f.Digest || seq<1 || seq>v.Total) throw new Refusal("Superseded");
            var after=(seq-1)/200*200;
            var page=feed.Read(v,after);
            if(page.Version!=v || page.After!=after || page.Proof!=saved.proof ||
                !BatchAdoption.Evaluate(scope,page).SequenceEqual(feed.Results(v,after)) || page.Items[seq-after-1].Fact!=f ||
                feed.Status(key)!=status) throw new Refusal("Revoked");
        }
        else
        {
            // Legacy visibility alone does not certify a live mapping in the new trial.
            if(feed!=null || saved.sequence!=null || Environment.GetEnvironmentVariable("HWJY_MKT03")=="trial-v1")
                throw new Refusal("CurrentProofRequired");
            var live=catalog.Load(scope.Tenant,scope.Org,scope.Instance,scope.Company,batch);
            if(live.Length>200 || !live.Contains(f)) throw new Refusal("Revoked");
        }
        Local(link,evidence,(_,current)=>current==scope?true:throw Access.Denied());
    }

    internal static void PersistPage(Session db,string binding,string standardId,long user,Guid key,long batch,
        FeedBinding scope,AdoptionFact[] facts,ProductPage? page,Decision[]? decisions,List<object> results)
    {
                var seen=new HashSet<string>();
                for(int i=0;i<facts.Length;i++)
                {
                    var fact=facts[i];
                    if(fact.Batch!=batch.ToString()) throw new Refusal("FeedBatch");
                    var reason=scope.Reject(fact);
                    var disposition=decisions?[i].DecisionCode??(reason==null?"Adopted":"Rejected");
                    var origin=Store.Hash(Session.Json(new {Binding=binding,fact.Instance,fact.Company,fact.ObjectId,
                        fact.SourceKey,fact.Batch,fact.Row,fact.Revision}));
                    if(!seen.Add(origin)) throw new Refusal("DuplicateRow");
                    var payload=page==null ? Session.Json(new {fact,disposition,reason,StandardId=standardId})
                        : Session.Json(new Historical(fact,disposition,reason,standardId,decisions![i].Sequence,page.Proof));
                    var digest=Store.Hash(payload);
                    db.Write("""
                        INSERT INTO mkt_link_adoption(origin,binding,digest,payload,actor,request_id)
                        VALUES(@p0,@p1,@p2,@p3,@p4,@p5) ON DUPLICATE KEY UPDATE digest=digest
                        """,origin,binding,digest,payload,user,key.ToString());
                    if(db.Read("SELECT digest FROM mkt_link_adoption WHERE origin=@p0",r=>r.GetString(0),origin).Single()!=digest)
                        throw new Refusal("AdoptionConflict");
                    results.Add(new {origin,after=page?.After??0,proof=page?.Proof,sequence=decisions?[i].Sequence,
                        fact.SourceKey,fact.OriginalVersion,fact.Code,fact.Row,fact.Batch,fact.Revision,fact.Mapping,fact.UnitVersion,
                        fact.Quantity,fact.Unit,fact.Standard,disposition,reason,fact.Digest,
                        next=page?.Next??facts.Length,total=page?.Version.Total??facts.Length});
                }
    }

    private object Adopt(IFreeSql link,OrderEvidence evidence,Actor actor,long batch,Guid key,LinkRequest input)
    {
        var terms=evidence.Terms;
        var scope=Local(link,evidence,(_,binding)=>binding);
        var results=new List<object>();
        void Persist(AdoptionFact[] facts,ProductPage? page,Decision[]? decisions)
        {
            Local(link,evidence,(db,current)=>{
                if(scope!=current) throw Access.Denied();
                PersistPage(db,terms.Binding,terms.StandardId,actor.User,key,batch,scope,facts,page,decisions,results);
                return true;
            });
        }
        var feed=CollectPages.Resolve(http.HttpContext!.RequestServices);
        if(feed!=null)
            BatchAdoption.Consume(feed,scope,batch,input.After??0,input.Revision,input.Digest,
                (page,decisions)=>Persist(page.Items.Select(x=>x.Fact).ToArray(),page,decisions));
        else
        {
            var facts=catalog.Load(scope.Tenant,scope.Org,scope.Instance,scope.Company,batch);
            if(input.After is >0 or <0 || facts.Length is 0 or >200) throw new Refusal("PagingRequired");
            Persist(facts,null,null);
        }
        return results;
    }

    private static OrderTerms ReadTerms(LinkPartition route,long org,string subject)
    {
        var db=route.Database;
        using var unit=db.CreateUnitOfWork();
        var tx=(MySqlTransaction)unit.GetOrBeginTransaction();
        var session=new Session(tx);
        var terms=session.Read("""
            SELECT @@server_uuid,dealer,shop,region,product,batch,mapping,packaging,unit_rule,standard_id,binding
            FROM mkt_link_scope WHERE org=@p0 AND subject_id=@p1 AND enabled=1
            """,r=>new OrderTerms(r.GetString(0),org,subject,r.GetString(1),r.GetString(2),r.GetString(3),
                r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetString(8),r.GetString(9),r.GetString(10)),
                org,subject).SingleOrDefault()??throw Access.Denied();
        if(terms.Uuid!=route.Uuid || terms.Binding!=route.Binding) throw Access.Denied();
        unit.Commit();
        return terms;
    }

    private static (string Doc,string Bottle)? RewardOrigin(IFreeSql link,string id)
    {
        using var unit=link.CreateUnitOfWork();
        var db=new Session((MySqlTransaction)unit.GetOrBeginTransaction());
        var rows=db.Read("SELECT order_no,physical FROM mkt02_entry WHERE id=@p0",
            r=>(r.GetString(0),r.GetString(1)),id);
        unit.Commit();
        return rows.Count==1 ? rows[0] : throw new Refusal("MissingReward");
    }

    private static object Review(IFreeSql db,OrderEvidence evidence,VerifiedOrder order,Guid key,Actor actor,int page)
    {
        if(page is <1 or >10000) throw new Refusal("Page");
        using var unit=db.CreateUnitOfWork();
        var tx=(MySqlTransaction)unit.GetOrBeginTransaction();
        evidence.Check(tx);
        var store=new Session(tx);
        var sale=order.Sale;
        var basis=store.Read("""
            SELECT rule_version,points_per_unit,rebate_per_unit,used FROM mkt_link_basis
            WHERE binding=@p0 AND sale=@p1 AND task=@p2 FOR SHARE
            """,r=>(Rule:r.GetString(0),Points:r.GetInt32(1),Rebate:r.GetInt32(2),Used:r.GetInt32(3)),
            evidence.Terms.Binding,sale.Doc,sale.Task).SingleOrDefault();
        // Missing terms must not hide a redeemed or claimed benefit. The return remains
        // in the stock journal. Do not manufacture a financial basis to satisfy the FK.
        bool missing=basis.Rule==null;
        var trial=ReturnReview.Calculate(evidence.Terms,order,checked((long)basis.Points*sale.Physical.Length),
            checked((long)basis.Rebate*sale.Physical.Length),basis.Used,basis.Rule??"PENDING");
        if(missing) trial=trial with {State="MissingBasis"};
        foreach(var row in order.Returns.Where(_=>!missing))
        {
            var digest=Store.Hash(Session.Json(row));
            store.Write("""
                INSERT INTO mkt_link_review(sale,return_doc,qty,digest,rule_version,actor,request_id,return_lines)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7) ON DUPLICATE KEY UPDATE digest=digest
                """,sale.Doc,row.Doc,row.Physical.Length,digest,basis.Rule,actor.User,key.ToString(),Session.Json(row));
            if(store.Read("SELECT digest FROM mkt_link_review WHERE sale=@p0 AND return_doc=@p1",
                r=>r.GetString(0),sale.Doc,row.Doc).Single()!=digest) throw new Refusal("KeyConflict");
        }
        var affected=order.Returns.SelectMany(row=>row.Physical).ToHashSet();
        var rights=store.Read("""
            SELECT e.id,e.campaign,e.revision,e.physical,e.outcome,r.state,r.kind
            FROM mkt02_entry e LEFT JOIN mkt02_reward r USING(id)
            WHERE e.order_no=@p0 ORDER BY e.campaign,e.id LIMIT 51 OFFSET @p1 FOR SHARE
            """,r=>{
                var physical=r.GetString(3);
                string state=r.IsDBNull(5)?"none":r.GetString(5);
                return new {entry=r.GetString(0),campaign=r.GetInt64(1).ToString(),version=r.GetInt32(2),
                    physical,outcome=r.GetString(4),state,kind=r.IsDBNull(6)?"":r.GetString(6),
                    reason=Mkt04Rights.Reason(state,affected.Contains(physical),order.Opened.Contains(physical))};
            },sale.Doc,(page-1)*50);
        unit.Commit();
        return new {rights=rights.Take(50),more=rights.Count>50,trial,actualPointsDebit=0,actualRebateDebit=0,byOrder=ReturnReview.Eligibility(order,true),
            byPhysical=ReturnReview.Eligibility(order,false),sale=sale.Doc,receipt=order.Receipt,order.PriorDocuments,order.ResalePending,task=sale.Task};
    }
}
