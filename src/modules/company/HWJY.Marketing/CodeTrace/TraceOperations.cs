using System.Globalization;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.CodeTrace;

internal sealed class TraceOperations(TraceAccess access,SampleTraceSource source,Probes probes) : ICodeTrace
{
    private CaseStore Store => new(access.Main);
    internal static DateTimeOffset Time(string raw,string time)
    {
        if(string.IsNullOrWhiteSpace(raw) || raw.Length>256 || raw.Any(char.IsControl))
            throw new TraceFault("CT.Input","请检查原码，长度限 1 至 256 个字符");
        if(string.IsNullOrEmpty(time) || !DateTimeOffset.TryParseExact(time,
            ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var at))
            throw new TraceFault("CT.Input","业务时点须为含时区的 ISO 8601 时间");
        return at;
    }

    private TraceResult Resolve(Actor actor,string raw,string time)
    {
        var at=Time(raw,time);
        var result=source.Resolve(actor.SubjectId,actor.OrgId,raw,at);
        if(result.Status=="MissingMapping" && Store.IsAdopted(actor,result.CodeId))
            result=source.Adopted(actor.SubjectId,actor.OrgId,result.CodeId,at);
        if(result.Status=="Identified" && Store.IsHeld(actor,result.PhysicalItemId,result.CodeId))
            result=result with {Status="Restricted",Reason="原工单尚有限制，请查阅核查进度。"};
        return result;
    }

    public async Task<Identification> IdentifyAsync(SceneInput input)
    {
        if(input?.Scene is not ("M03" or "M06" or "M08" or "P11" or "Wechat"))
            throw new TraceFault("CT.Scene","未授权的业务场景");
        var (actor,_)=await access.Current(input.ExpectedOrgId,input.Scene);
        var r=Resolve(actor,input.RawCode,input.OccurredAt);
        // A consumer receives no graph, source key, historical activity or ticket details.
        return new(r.CodeId,r.PhysicalItemId,r.RootCodeId,r.ProductId,r.BatchId,r.RelationVersion,r.ObservedAt,
            r.Status,r.Reason,input.Scene=="Wechat"?"":r.EvidenceRef,r.SourceInstance,r.OccurredAt,r.CodeType,r.MappingVersion);
    }

    internal async Task<TraceScope> Scope()
    {
        var (actor,rights)=await access.Current(null,"scope");
        return new(actor.OrgId,actor.SubjectId,rights.Select(a=>a switch {
            "resolve"=>"Resolve","detail"=>"Detail","list"=>"List",_=>a }).ToArray());
    }

    internal async Task<TraceResult> Query(TraceInput input)
    {
        var (actor,rights)=await access.Current(input.ExpectedOrgId,"resolve");
        var result=Resolve(actor,input.RawCode,input.OccurredAt);
        return rights.Contains("open") ? probes.Issue(actor,result,input.RawCode) : result;
    }

    internal async Task<CasePage> List(CaseFilter input)
    {
        var (actor,rights)=await access.Current(input.ExpectedOrgId,"list");
        var result=Store.List(actor,input);
        return result with { Items=result.Items.Select(row=>Trim(row,rights)).ToList() };
    }

    private static CaseRow Trim(CaseRow row,string[] rights) =>
        row with {Actions=row.Actions.Intersect(rights,StringComparer.Ordinal).ToArray()};

    internal async Task<CaseDetail> Detail(DetailInput input)
    {
        var (actor,rights)=await access.Current(input.ExpectedOrgId,"detail");
        var result=Store.Detail(actor,input.CaseId);
        return result with {Row=Trim(result.Row,rights)};
    }

    internal async Task<CaseDetail> Execute(CaseCommand input,Guid key)
    {
        if(input.Action is not ("open" or "supplement" or "submit" or "return" or "review" or "adopt" or "recheck" or "correct" or "appeal"))
            throw new TraceFault("CT.Input","未知工单动作");
        var (actor,rights)=await access.Current(input.ExpectedOrgId,input.Action);
        var probe=probes.Get(actor,input.ProbeId);
        var result=Store.Execute(actor,input,key,probe,
            (code,at)=>source.Adopted(actor.SubjectId,actor.OrgId,code,at),
            tx=>TraceAccess.Lock(tx,actor,input.Action));
        return result with {Row=Trim(result.Row,rights)};
    }
}
