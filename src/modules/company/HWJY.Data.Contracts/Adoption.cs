namespace HWJY.Data.Contracts;

public record AdoptionFact(string Tenant,string Org,string Instance,string Company,string ObjectId,string SourceKey,
    string Row,string Batch,string Revision,string OriginalVersion,string Code,string? Standard,string? Mapping,
    string? UnitVersion,string? Unit,decimal? Quantity,string? Reason,string Digest);
public interface IGovernedProducts
{
    AdoptionFact[] Load(string tenant,string org,string instance,string company,long batch);
}

public record PublishedItem(string Source,string Instance,string Company,string ObjectId,string RowId,
    string ScopeVersion,string Observation,string SourceKey,string StandardId,string MappingVersion,
    string Org,string ProductCode,string ObservedAt,string PublicationDigest);
public interface IPublishedProducts
{
    IReadOnlyList<PublishedItem> Read(string org,string alias,long round,long revision);
}
