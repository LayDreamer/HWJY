using HWJY.Data.Contracts;
using HWJY.Marketing.Engagement;
using System.Text.Json;

namespace HWJY.Marketing.Stocktake;

// Compatibility surface for existing callers and tests.
internal record FeedId(string Source,string Instance,int Company,string Batch,string Consumer,bool Projected);
internal record Publication(FeedId Key,string Revision,string Digest,int Total);
internal record Progress(Publication Version,int Governed,int Acknowledged,bool Complete);
internal record ProductRow(int Sequence,string Object,string Status,AdoptionFact Fact);
internal record ProductPage(Publication Version,int After,int Next,ProductRow[] Items,string Proof);
internal record Decision(int Sequence,[property:System.Text.Json.Serialization.JsonPropertyName("Decision")] string DecisionCode,string? Reason);
internal interface IProductPages
{
    Progress Status(FeedId key);
    ProductPage Read(Publication version,int after);
    int Confirm(ProductPage page,Decision[] decisions);
    Decision[] Results(Publication version,int after);
}

internal sealed class CollectPages(IBatchFeed feed) : IProductPages
{
    internal static IProductPages? Resolve(IServiceProvider services)
    {
        if(services.GetService(typeof(IBatchFeed)) is IBatchFeed provider) return new CollectPages(provider);
        if(Environment.GetEnvironmentVariable("HWJY_MKT03")=="trial-v1" ||
           Environment.GetEnvironmentVariable("HWJY_I02")!=null) throw new Refusal("FeedDisabled");
        return null;
    }
    internal static FeedKey Key(FeedId k)=>new(k.Source,k.Instance,k.Company,k.Batch,k.Consumer,k.Projected);
    internal static FeedVersion Version(Publication v)=>new(Key(v.Key),v.Revision,v.Digest,v.Total);
    static Publication ConvertVersion(FeedVersion v)
    {
        var k=v.Key;
        return new(new(k.Source,k.Instance,k.Company,k.Batch,k.Consumer,k.Projected),v.Revision,v.Digest,v.Total);
    }
    public Progress Status(FeedId key)
    {
        var s=feed.Status(Key(key));
        return new(ConvertVersion(s.Version),s.Governed,s.Acknowledged,s.Complete);
    }
    public ProductPage Read(Publication version,int after)
    {
        var p=feed.Read(Version(version),after,200);
        VerifyProof(p);
        return new(ConvertVersion(p.Version),p.After,p.Next,p.Items.Select(i=>
            new ProductRow(i.Sequence,i.Object,i.Status,i.Fact)).ToArray(),p.Proof);
    }
    // Mirror the published Data01 page envelope, never calculate conversion locally.
    internal static void VerifyProof(FeedPage page)
    {
        var v=page.Version;
        var after=page.After;
        var items=page.Items;
        if(items==null || items.Length>200 || items.Any(i=>i?.Fact==null) ||
           after<0 || page.Next!=after+items.Length || page.Next>v.Total || page.Proof!=Store.Hash(JsonSerializer.Serialize(new {v,after,items},JsonSerializerOptions.Web)))
            throw new Refusal("FeedProof");
    }
    public int Confirm(ProductPage page,Decision[] decisions)=>feed.Confirm(
        new(Version(page.Version),page.After,page.Next,page.Items.Select(i=>
            new FeedLine(i.Sequence,i.Object,i.Status,i.Fact)).ToArray(),page.Proof),
        decisions.Select(d=>new FeedDecision(d.Sequence,d.DecisionCode,d.Reason)).ToArray());
    public Decision[] Results(Publication version,int after)=>feed.Results(Version(version),after,200)
        .Select(d=>new Decision(d.Sequence,d.Decision,d.Reason)).ToArray();
}

internal sealed record FeedBinding(string Tenant,string Org,string Instance,string Company,string ObjectId,string Standard,string Product)
{
    internal FeedId Key(long batch)=>new("Nanda",Instance,int.Parse(Company),batch.ToString(),"Marketing",true);
    internal string? Reject(AdoptionFact f)
    {
        if(f.Tenant!=Tenant || f.Org!=Org || f.Instance!=Instance || f.Company!=Company ||
            string.IsNullOrWhiteSpace(f.SourceKey) || string.IsNullOrWhiteSpace(f.Row) ||
            string.IsNullOrWhiteSpace(f.Digest) || string.IsNullOrWhiteSpace(f.Revision))
            throw new Refusal("FeedScope");
        if(f.Reason!=null) return f.Reason;
        if(ObjectId!=f.ObjectId || Standard!=f.Standard || Product!=f.Code || string.IsNullOrWhiteSpace(f.Mapping))
            return "BindingMismatch";
        if(string.IsNullOrWhiteSpace(f.UnitVersion) || f.Unit!="瓶" || f.Quantity is null or <=0 ||
           decimal.Truncate(f.Quantity.Value)!=f.Quantity) return "UnitMissing";
        return null;
    }
}

internal static class BatchAdoption
{
    internal static Decision[] Evaluate(FeedBinding scope,ProductPage page)
    {
        var version=page.Version;
        if(page.After<0 || page.After%200!=0 || version.Total<=page.After ||
            page.Items.Length!=Math.Min(200,version.Total-page.After) || page.Next!=page.After+page.Items.Length ||
            string.IsNullOrWhiteSpace(page.Proof)) throw new Refusal("FeedGap");
        return page.Items.Select((row,i)=>{
            var f=row.Fact;
            if(row.Sequence!=page.After+i+1 || string.IsNullOrWhiteSpace(row.Object) || f.Batch!=version.Key.Batch || f.OriginalVersion!="G1-"+f.Batch ||
               f.Revision!=version.Revision || f.Digest!=version.Digest ||
               row.Status!=(f.Reason==null?"Ready":"Pending")) throw new Refusal("FeedMismatch");
            var reason=scope.Reject(f);
            return new Decision(row.Sequence,row.Status=="Pending"?"Pending":reason==null?"Adopted":"Rejected",reason);
        }).ToArray();
    }

    // Local commit precedes acknowledgement. The same page may be retried after either connection fails.
    internal static ProductPage Consume(IProductPages feed,FeedBinding scope,long batch,int after,
        string? revision,string? digest,Action<ProductPage,Decision[]> commit)
    {
        var key=scope.Key(batch);
        var state=feed.Status(key);
        var v=state.Version;
        if(state.Acknowledged<0 || state.Acknowledged>v.Total ||
            state.Acknowledged!=v.Total && state.Acknowledged%200!=0 ||
            string.IsNullOrWhiteSpace(v.Digest) || string.IsNullOrWhiteSpace(v.Revision) ||
            (revision!=null || digest!=null) && (revision!=v.Revision || digest!=v.Digest) ||
            !state.Complete || state.Governed!=v.Total || v.Key!=key || after<0 || after%200!=0 ||
            after>state.Acknowledged || after>=v.Total || after>0 && (revision!=v.Revision || digest!=v.Digest))
            throw new Refusal("FeedCursor");
        var page=feed.Read(v,after);
        if(page.Version!=v || page.After!=after) throw new Refusal("FeedVersion");
        var decisions=Evaluate(scope,page);
        commit(page,decisions);
        if(feed.Confirm(page,decisions)!=page.Next || !feed.Results(v,after).SequenceEqual(decisions))
            throw new Refusal("AcknowledgementMismatch");
        var current=feed.Status(key);
        if(current.Version!=v || !current.Complete || current.Governed!=v.Total || current.Acknowledged>v.Total || current.Acknowledged<Math.Max(state.Acknowledged,page.Next)) throw new Refusal("FeedChanged");
        return page;
    }
}