namespace HWJY.Data.Contracts;

// Scope and Consumer are resolved by the service, never accepted as caller credentials.
public sealed record FeedKey(string Source,string Instance,int Company,string Batch,string Consumer,bool Projected=false);
public sealed record FeedVersion(FeedKey Key,string Revision,string Digest,int Total);
public sealed record FeedLine(int Sequence,string Object,string Status,AdoptionFact Fact);
public sealed record FeedPage(FeedVersion Version,int After,int Next,FeedLine[] Items,string Proof);
public sealed record FeedDecision(int Sequence,string Decision,string? Reason);
public sealed record FeedTrace(string Object,string SourceKey,string EvidenceHash,string? Mapping,
    string? Issue,string? Decision,string? Reason,string? RecordedUtc);
public sealed record FeedProgress(FeedVersion Version,int Governed,int Acknowledged,bool Complete);
public interface IBatchFeed
{
    FeedProgress Status(FeedKey key);
    FeedPage Read(FeedVersion version,int after,int size=200);
    int Confirm(FeedPage page,FeedDecision[] decisions);
    FeedDecision[] Results(FeedVersion version,int after,int size=200);
    FeedTrace Trace(FeedVersion version,int sequence);
}
