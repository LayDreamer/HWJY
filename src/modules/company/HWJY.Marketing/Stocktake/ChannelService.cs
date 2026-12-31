using System.Data;
using System.Net;
using HWJY.Marketing.Contracts;
using Hwjy.Messaging.Contracts;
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

/// <summary>渠道与库存 v1，仅在绑定 A05 的合成验收环境启用。</summary>
[DynamicApi(Area = AdminConsts.AreaName)]
public class ChannelService(UnitOfWorkManagerCloud manager, IUserService users, IHttpContextAccessor http,
    IHostEnvironment environment, IOutboxWriter outbox) : BaseService, IDynamicApi
{
    public static bool Enabled => Environment.GetEnvironmentVariable("HWJY_CHANNEL_LAB") == "synthetic-v1";

    [HttpGet]
    public Task<ScopeView> ScopeAsync() => Run("scope",null,x => x.Scope());

    [HttpPost]
    public Task<ChannelPage> PageAsync([FromBody] ChannelQuery query) =>
        Run("page",query?.ExpectedOrgId,x => x.Page(query!));

    [HttpPost]
    public Task<ChannelEvent> DetailAsync([FromBody] ChannelQuery query) =>
        Run("detail",query?.ExpectedOrgId,x => x.Detail(query!.Filter));

    [HttpPost]
    public Task<Recognition> TraceAsync([FromBody] ScanInput input) =>
        Run("trace",input?.ExpectedOrgId,x => x.Trace(input!));

    [HttpPost]
    public Task<ChannelReceipt> SaveAsync([FromBody] PartyInput input) =>
        Run("save",input?.ExpectedOrgId,x => x.Write(input!));

    [HttpPost]
    public Task<ChannelReceipt> MoveAsync([FromBody] Movement input) =>
        Run("move",input?.ExpectedOrgId,x => x.Write(input!));

    [HttpPost]
    public Task<ChannelReceipt> NoteAsync([FromBody] ChannelNote input) =>
        Run("note",input?.Scan?.ExpectedOrgId,x => x.Write(input!));

    private async Task<T> Run<T>(string op,string? expected,Func<ChannelStore,T> work)
    {
        var ctx=http.HttpContext!;
        ctx.Response.Headers.CacheControl="private, no-store";
        try
        {
            if (!Enabled || !StocktakeLab.Enabled(environment) || User.Id<=0 || (User.TenantId??0)!=0 ||
                ctx.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip)) throw Access.Denied();
            var scope=await users.GetDataPermissionAsync(ctx.Request.Path.Value);
            if (scope==null || scope.OrgId<=0 || scope.DataScope!=DataScope.Dept ||
                scope.OrgIds?.Contains(scope.OrgId)!=true || op!="scope" && expected!=scope.OrgId.ToString())
                throw Access.Denied();
            ctx.Items["P0.AuthorizedOrg"]=scope.OrgId;
            using var unit=manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted);
            try
            {
                var db=new Session((MySqlTransaction)unit.GetOrBeginTransaction());
                db.Verify();
                var actor=Access.Resolve(db,User.Id,scope.OrgId,op,true);
                var key=ctx.Request.Headers["Idempotency-Key"].ToString();
                var result=work(new ChannelStore(db,actor,key,op,fact =>
                    outbox.Append(unit,new Message("channel-"+Store.Hash(Session.Json(fact)),"ChannelStock",1,
                        fact.TaskId,fact.Doc,Session.Json(fact),ctx.TraceIdentifier),StockProjection.Consumer)));
                unit.Commit();
                return result;
            }
            catch { unit.Rollback(); throw; }
        }
        catch (StockFault e)
        {
            var status=e.Code switch { "Scope" or "Expired"=>403,"Missing"=>404,
                "Stale" or "Conflict" or "Authority" or "Duplicate"=>409,_=>400 };
            throw ResultOutput.Exception(e.Field+" · "+e.Message,"ST."+e.Code,status);
        }
        catch (MySqlException e) when (e.Number is 1062 or 1213 or 1205)
        {
            throw ResultOutput.Exception("单号重复或并发冲突，请核对原单并沿用请求号","ST.Busy",409);
        }
        catch (MySqlException dbError)
        {
            Console.Error.WriteLine($"Channel database error {dbError.Number} trace {ctx.TraceIdentifier}");
            throw ResultOutput.Exception("办理失败，请按追踪号核对","ST.Unavailable",500);
        }
        catch (Exception) { throw ResultOutput.Exception("办理失败，请按追踪号核对","ST.Unavailable",500); }
    }
}

public sealed class StockProjection : ILocalConsumer
{
    public const string Consumer="channel-stock-v1";
    public string Key=>Consumer;
    public bool Supports(string type,int version)=>type=="ChannelStock" && version==1;
    internal static bool Matches(StockFact fact,long org,long subject,long task,string doc,string party,string kind,int quantity)
    {
        if(org<=0 || subject<=0 || task<=0 || quantity<=0 || fact.OrgId!=org.ToString() ||
           fact.SubjectId!=subject.ToString() || fact.TaskId!=task.ToString() || fact.Doc!=doc || fact.Party!=party)
            return false;
        var unit=ChannelStore.Deltas(kind,["unit"]);
        return fact.StockDelta==unit.Stock*quantity && fact.TransitDelta==unit.Transit*quantity &&
            fact.NetSale==unit.Sale*quantity && fact.Opened==unit.Open*quantity;
    }

    public Task ApplyAsync(FreeSql.IUnitOfWork unit,Message message,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var db=new Session((MySqlTransaction)unit.GetOrBeginTransaction(false)!);
        db.Verify();
        var f=Session.Decode<StockFact>(message.Payload);
        if (!ChannelService.Enabled || !Supports(message.EventType,message.Version) ||
            message.BusinessId!=f.Doc || message.AggregateKey!=f.TaskId ||
            message.EventId!="channel-"+Store.Hash(Session.Json(f))) throw new BusinessRejectedException();
        // A valid envelope alone does not establish which partition owns the stock.
        // Look up the immutable event, independent of arrival order and current possession.
        if(!db.Read("""
            SELECT OrgId,SubjectId,TaskId,Doc,Party,Kind,Qty FROM mkt_ch_event
            WHERE OrgId=@p0 AND SubjectId=@p1 AND Doc=@p2 AND TaskId=@p3 FOR SHARE
            """,r=>Matches(f,r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetString(3),
                r.GetString(4),r.GetString(5),r.GetInt32(6)),f.OrgId,f.SubjectId,f.Doc,f.TaskId).SingleOrDefault())
            throw new BusinessRejectedException();
        db.Write("""
            INSERT INTO mkt_ch_fact(EventId,OrgId,SubjectId,TaskId,Doc,Party,StockDelta,TransitDelta,NetSale,Opened,Happened)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10)
            """,message.EventId,f.OrgId,f.SubjectId,f.TaskId,f.Doc,f.Party,f.StockDelta,f.TransitDelta,
            f.NetSale,f.Opened,f.Happened);
        if(ChannelStore.Reserved(f.Doc))
            ChannelStore.ProjectReturn(db,f,message.EventId);
        return Task.CompletedTask;
    }
}
