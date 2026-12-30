using System.Threading.Tasks;

namespace ZhonTai.Admin.Services.User;

public sealed record CatalogAccess(long Subject, long Org, string OrgName, long Actor, bool SelfOnly);

/// <summary>Rechecks grants against the current authenticated HTTP operation without a cached scope.</summary>
public interface ICatalogScope
{
    Task<CatalogAccess> ResolveAsync(long actor, long? tenant);
}
