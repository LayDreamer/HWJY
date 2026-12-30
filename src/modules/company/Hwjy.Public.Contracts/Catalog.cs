namespace Hwjy.Public.Contracts;

/// <summary>Internal candidate v1-r1. IDs and codes are opaque strings. No conversion factors.</summary>
public record CatalogOrganization(string OrgId, string OrgName);
public record CatalogRow(string Id, string Code, string Name, string Spec, string? UnitId, string? UnitName, bool Enabled, int Revision);
public record CatalogPage(int Total, List<CatalogRow> Items);
public sealed class CatalogEdit
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Spec { get; set; } = "";
    public string? UnitId { get; set; }
}

/// <summary>Authenticated internal reads. kind = unit | product. expectedOrgId must be the unchanged scope returned when opening the page.</summary>
public interface ICatalog
{
    Task<CatalogOrganization> ScopeAsync();
    Task<CatalogPage> OptionsAsync(string kind, string expectedOrgId, int page = 1, int size = 20, string? keyword = null);
    Task<CatalogRow> DetailAsync(string kind, string id, string expectedOrgId);
}
