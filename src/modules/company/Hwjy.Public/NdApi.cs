using System.Data;
using Hwjy.Public.Contracts;
using Microsoft.AspNetCore.Mvc;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Dto;

namespace Hwjy.Public;

public partial class CatalogService
{
    private INdProducts Products=>Context.RequestServices.GetService(typeof(INdProducts)) as INdProducts
        ?? throw ResultOutput.Exception("当前环境未开放来源治理","Pub.Scope",403);

    [HttpGet]
    public async Task<NdResult> NdpageAsync([FromQuery]string expectedOrgId,int page=1,int size=20,string? keyword=null,
        string? status=null,string? anomaly=null,string? id=null,string? source=null,string? condition=null)
    {
        using var tx=manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.RepeatableRead);
        var a=await Access("ndpage",expectedOrgId);
        if(a.SelfOnly)throw ResultOutput.Exception("需要组织范围","Pub.Scope",403);
        try{
            var data=Products.Page(tx.GetOrBeginTransaction()!,a.Org,keyword,status,anomaly,id,page,size,source,condition);
            tx.Commit();return data;
        }
        catch(UnauthorizedAccessException){throw ResultOutput.Exception("组织无该来源","Pub.Scope",403);}
        catch(ArgumentException){throw ResultOutput.Exception("查询条件无效","Pub.Query");}
    }
    [HttpPost]
    public Task<string> NdsubmitAsync([FromQuery]string expectedOrgId,[FromBody]NdDecision input,
        [FromHeader(Name="Idempotency-Key")]string requestId)=>Decide("ndsubmit",expectedOrgId,input,requestId);

    [HttpPost]
    public Task<string> NdreviewAsync([FromQuery]string expectedOrgId,[FromBody]NdDecision input,
        [FromHeader(Name="Idempotency-Key")]string requestId)=>Decide("ndreview",expectedOrgId,input,requestId);

    private async Task<string> Decide(string action,string org,NdDecision input,string key)
    {
        using var tx=manager.Begin(DbKeys.AdminDb,isolationLevel:IsolationLevel.ReadCommitted);
        var a=await Access(action,org);
        if(a.SelfOnly || !Guid.TryParseExact(key,"D",out var request) ||
           (action=="ndsubmit"?input.Action is not ("submit" or "hold"):input.Action is not ("approve" or "reject")))
            throw ResultOutput.Exception("操作或范围无效","Pub.Scope",403);
        try{
            var result=Products.Decide(tx.GetOrBeginTransaction()!,a.Org,a.Actor,input,request,new CatalogIntake());
            tx.Commit();return result;
        }
        catch(UnauthorizedAccessException){throw ResultOutput.Exception("范围无效","Pub.Scope",403);}
        catch(Exception ex) when(ex is ArgumentException or FormatException or OverflowException or MySqlConnector.MySqlException){
            throw ResultOutput.Exception("核验来源状态、版本、复核人、规格单位和关联冲突后重试","Nd.Conflict");
        }
    }
}
