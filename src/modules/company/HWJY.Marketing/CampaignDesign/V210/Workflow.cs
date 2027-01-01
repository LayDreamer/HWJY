using HWJY.Marketing.Contracts;
using Hwjy.Public.Contracts;
using System.Text.Json;
using System.Text.RegularExpressions;
using ZhonTai.Admin.Core.Dto;
using static HWJY.Marketing.CampaignDesign.Rules.CampaignPolicy;

namespace HWJY.Marketing.CampaignDesign;

internal sealed partial class DesignStore
{
    static void Version210(bool ok)
    {
        if(!ok)throw ResultOutput.Exception("状态或版本已变化，请刷新后重试","Mkt05.Conflict",409);
    }
    static void Match(CampaignPlan plan,CatalogRow? row)
    {
        Require(row!=null && plan.Item is {} p && p.Product==row.Id && p.Spec==row.Spec && p.UnitId==row.UnitId &&
            p.Unit==row.UnitName && p.Name==row.Name && p.Revision==row.Revision,"目录版本或组织不匹配，请重新选品");
    }
    Projection Cost(CampaignPlan p,long id)
    {
        var evidence=Allocations(id,p.Item?.Product).SingleOrDefault(b=>b.Product==p.Item?.Product && b.Batch==p.Item.Batch &&
            b.Dealer==p.Dealer && b.Shop==p.Shop && b.Region==p.Region);
        return Evaluate(p,p.Item?.Unit=="瓶" ? evidence?.Capacity(p.Legacy) : null);
    }
    void Basis(string template,int rev,string play,bool latest)
    {
        var basis=Current210(template,true);
        Require(basis.Kind=="template" && basis.Phase=="已启用" && (!latest || basis.Rev==rev) &&
            Read("SELECT body FROM mkt_210_revision WHERE id=@p0 AND rev=@p1",r=>Decode<CampaignPlan>(r,0),Id(template),rev)
                .SingleOrDefault()?.Play==play,"模板已停用、版本或玩法不符");
    }
    void Revision210(long id,int rev,CampaignPlan p)
    {
        Write("INSERT INTO mkt_210_revision VALUES(@p0,@p1,@p2,@p3,UTC_TIMESTAMP(6))",id,rev,JsonSerializer.Serialize(p),actor);
    }
    internal CampaignResult Execute210(string action,CampaignRequest q,Guid key,string trace,CatalogRow? product)
    {
        var operation=q.Op;
        Require(action switch {
            "edit"=>operation is "create" or "save" or "enable" or "disable" or "copy" or "submit" or "delete",
            "review"=>operation is "approve" or "reject",
            "release"=>operation is "publish" or "pause" or "resume" or "terminate" or "settle",
            "scan"=>operation=="scan","fulfill"=>operation is "claim" or "redeem" or "pay",
            "trial"=>operation is "calculate" or "simulate",_=>false},"操作与权限不符");
        Require(q.Reason.Length<=240,"原因最多240字");
        var hash=Digest(new {action,q});
        var token=key.ToString();
        CampaignResult? Prior()=>Read("SELECT digest,receipt FROM mkt_210_event WHERE org=@p0 AND actor=@p1 AND requestId=@p2",r=>{
            Version210(r.GetString(0)==hash);
            return Decode<CampaignResult>(r,1);
        },org,actor,token).SingleOrDefault();
        if(Prior() is {} prior)return prior;
        // Every campaign has a template. Template heads are retained even on soft delete.
        // Lock the same oldest head first, before any campaign-specific locks. This
        // serializes allocation decisions per lab organization without write grants on evidence.
        if(operation is "submit" or "publish" or "resume" or "scan")
            Require(Read("SELECT id FROM mkt_210_head WHERE org=@p0 AND kind='template' ORDER BY id LIMIT 1 FOR UPDATE",
                r=>r.GetInt64(0),org).Length==1,"缺少模板依据");
        var h=operation=="create"?null:Current210(q.Id,true);
        if(Prior() is {} same)return same;
        if(h!=null)Version210(h.Stamp==q.Stamp);
        var before=h?.Phase??"";
        var phase=before;
        long id=h==null?0:Id(h.Id);
        var rev=h?.Rev??1;
        var stamp=h?.Stamp??1;
        var decision="通过";
        var fact="";
        Projection? cost=null;
        if(operation is "create" or "copy")
        {
            var kind=h?.Kind??q.Kind;
            bool template=kind=="template";
            Require((template || kind=="campaign") && Regex.IsMatch(q.Code,template?@"\AFA-[A-Z0-9-]{1,32}\z":@"\AHD-[A-Z0-9-]{1,32}\z"),"编号使用 FA- 或 HD- 加大写字母、数字");
            Require(h?.Phase!="已删除","不能复制已删除模板");
            var plan=h!=null?h.Plan with{Name=h.Plan.Name+" 副本"}:q.Plan??throw Invalid("缺少配置");
            ValidateDraft(plan,template);
            if(h==null && plan.Item!=null)Match(plan,product);
            string tid=h?.Template??q.Template;
            int tr=h?.TemplateRev??q.TemplateRev;
            if(!template)Basis(tid,tr,plan.Play,h==null);
            phase="草稿";
            rev=stamp=1;
            Write("""
                INSERT INTO mkt_210_head(org,kind,code,owner,template,templateRev,rev,stamp,phase,touched)
                VALUES(@p0,@p1,@p2,@p3,@p4,@p5,1,1,@p6,UTC_TIMESTAMP(6))
                """,org,kind,q.Code,actor,template?null:Id(tid),template?null:tr,phase);
            id=Read("SELECT LAST_INSERT_ID()",r=>r.GetInt64(0)).Single();
            Revision210(id,rev,plan);
        }
        else
        {
            var card=h!;
            var p=card.Plan;
            var template=card.Kind=="template";
            var reviewer=card.Reviewer;
            var publisher=card.Publisher;
            bool own=actor.ToString()==card.Owner;
            if(action=="edit" && !own)throw Denied();
            if(action=="review" && own || action=="release" && (own || actor.ToString()==reviewer))throw Denied();
            if(action=="review" && card.Publisher!="")throw Denied();
            if(operation is "reject" or "pause" or "terminate")Require(!string.IsNullOrWhiteSpace(q.Reason),"必须填写原因");
            switch(operation)
            {
                case "save":
                    Version210(template?phase!="已删除":phase is "草稿" or "已驳回" or "待发布" or "待审批" or "预算复核");
                    p=q.Plan??throw Invalid("缺少配置");
                    ValidateDraft(p,template);
                    if(p.Item!=null)Match(p,product);
                    if(!template)Basis(card.Template,card.TemplateRev,p.Play,false);
                    Revision210(id,++rev,p);
                    phase="草稿";reviewer="";
                    break;
                case "enable":
                    Version210(template && phase is "草稿" or "已停用");
                    var errors=Evaluate(p,null,true).Issues;
                    Require(errors.Length==0,errors.FirstOrDefault()?.Reason??"模板无效");
                    phase="已启用";break;
                case "disable":
                    Version210(template && phase=="已启用");phase="已停用";break;
                case "delete":
                    Version210(template && card.Uses==0 && phase is "草稿" or "已停用");phase="已删除";break;
                case "calculate":case "simulate":
                    Version210(!template);
                    cost=Cost(p,id);
                    if(p.Item!=null)Match(p,product);
                    if(operation=="simulate")
                    {
                        Match(p,product);
                        decision=cost.Issues.FirstOrDefault()?.Reason??Simulate(p,q.Scenario);
                    }
                    else decision=cost.Issues.FirstOrDefault()?.Reason??"通过";
                    break;
                case "submit":case "publish":case "resume":
                    Version210(!template && operation switch {
                        "submit"=>phase is "草稿" or "已驳回",
                        "publish"=>phase=="待发布" && reviewer!="",
                        _=>phase=="已暂停" && reviewer!="" && publisher!=""});
                    Match(p,product);
                    Basis(card.Template,card.TemplateRev,p.Play,false);
                    cost=Cost(p,id);
                    var issues=cost.Issues.Where(x=>operation!="submit" || !x.Reason.Contains("超预算")).ToArray();
                    Require(issues.Length==0,issues.FirstOrDefault()?.Reason??"配置不完整");
                    var now=DateTimeOffset.UtcNow;
                    Require(Time(p.End)>now,"活动已结束");
                    if(operation=="submit")
                    {
                        if(cost.Issues.Length>0){phase="预算复核";break;}
                        var passed=Read("""
                            SELECT DISTINCT op FROM mkt_210_event WHERE id=@p0 AND rev=@p1 AND op IN ('simulate','calculate')
                            AND JSON_UNQUOTE(receipt->'$.Decision')='通过'
                            """,r=>r.GetString(0),id,rev);
                        Require(passed.Length==2,"本版本须完成试算及有效码试扫");
                        phase="待审批";
                    }
                    else
                    {
                        if(operation=="publish")publisher=actor.ToString();
                        phase=Time(p.Start)>now?"待生效":"执行中";
                    }
                    break;
                case "approve":case "reject":
                    Version210(!template && (phase=="待审批" || phase=="预算复核" && operation=="reject"));
                    reviewer=actor.ToString();
                    phase=operation=="approve"?"待发布":"已驳回";break;
                case "pause":Version210(phase=="执行中");phase="已暂停";break;
                case "terminate":Version210(phase is "已暂停" or "执行中" or "待生效");phase="已终止";break;
                case "settle":
                    Version210(phase is "已结束" or "已终止" or "待结算");
                    var totals=Summary(card).Totals;
                    phase=totals.Awards==totals.Paid?"已结算":"待结算";break;
                case "scan":
                    Match(p,product);
                    Require(Cost(p,id).Issues.Length==0,"投放凭据或数量已失效");
                    fact=Enter(card,q);
                    break;
                default:
                    fact=Fulfill210(card,q);break;
            }
            if(action is "edit" or "review" or "release")
                Write("""
                    UPDATE mkt_210_head SET rev=@p0,stamp=@p1,phase=@p2,reviewer=@p3,publisher=@p4,touched=UTC_TIMESTAMP(6)
                    WHERE org=@p5 AND id=@p6 AND stamp=@p7
                    """,rev,++stamp,phase,reviewer==""?null:Id(reviewer),publisher==""?null:Id(publisher),org,id,q.Stamp);
        }
        var result=new CampaignResult(id.ToString(),stamp,rev,phase,decision,cost,fact,trace);
        Write("""
            INSERT INTO mkt_210_event(org,id,rev,actor,requestId,digest,trace,op,prior,phase,reason,receipt,created)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,UTC_TIMESTAMP(6))
            """,org,id,rev,actor,token,hash,trace,operation,operation=="copy"?"":before,phase,
            operation=="simulate"?q.Scenario:operation=="copy"?h!.Code:q.Reason,JsonSerializer.Serialize(result));
        return result;
    }
    static void ValidateDraft(CampaignPlan p,bool template)
    {
        Require(!string.IsNullOrWhiteSpace(p.Name) && p.Name.Length<=80 && (!template || p.Item==null),"核对名称或清除模板库存");
        _=Evaluate(p,null,template);
    }
}
