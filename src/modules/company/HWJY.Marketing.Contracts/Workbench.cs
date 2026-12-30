using System.Text.Json.Serialization;

namespace HWJY.Marketing.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignSearch(string ExpectedOrgId, string? Kind = null, string? Keyword = null,
    int Page = 1, int Size = 20, string? Status = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignQuery(string ExpectedOrgId, string Id, int? Revision = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignInbox(string ExpectedOrgId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignTrial(string ExpectedOrgId, DesignConfig Config, string? Id = null, int? Revision = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignEdit(string ExpectedOrgId, string Action, string? Id = null, int? Revision = null,
    string? Kind = null, string? Name = null, DesignConfig? Config = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignReview(string ExpectedOrgId, string Action, string Id, int Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignAuthorization(string ExpectedOrgId, string Action, string Id, int Revision, string UserId, string? Until = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record DesignPreview(string ExpectedOrgId, string Id, int Revision, string? Sample = null);

public record DesignRecipient(string Id, string Label);
public record DesignScope(string OrgId, string UserId, string[] Permissions, DesignRecipient[] Recipients,
    Capability[] Capabilities, string[] Samples, Dictionary<string, DesignConfig> Examples);
public record DesignRow(string Id, string Kind, string Name, string Status, bool Enabled, int Revision,
    string TemplateId, int TemplateVersion, string OwnerId, int Used, string UpdatedAt,
    string Operation, int BasisRevision, string RuleVersion, string SourceId, int SourceRevision);
public record DesignPage(DesignRow[] Items, int Total);
public record DesignGrant(string UserId, string Until);
public record DesignDetails : DesignRow
{
    public DesignConfig Config { get; }
    public DesignRow[] History { get; }
    public DesignGrant[] Grants { get; }
    public DesignDetails(DesignRow row, DesignConfig config, DesignRow[] history, DesignGrant[] grants) : base(row)
        => (Config, History, Grants) = (config, history, grants);
}
public record DesignReceipt(string Id, int Revision);
// A viewer receives only the fields shown by the PC preview, never the editor snapshot.
public record DesignInvitation(string Id, string Name, string Kind, string Status, bool Enabled, int Revision, string Until);
public record PreviewPrize(string Kind, int Count, int PriceCents);
public record PreviewPool(string Key, int Rounds, PreviewPrize[] Prizes);
public record PreviewTarget(string Product, string Batch, string Roster, bool RequireSale);
public record PreviewRules(string Material, string Start, string End, string Identity, string Period,
    int ParticipationLimit, int WinLimit, int ClaimLimit, string ClaimStart, string ClaimEnd,
    string RedeemStart, string RedeemEnd, string RedeemStore, PreviewPool[] Pools, PreviewTarget[] Groups);
public record PreviewTrial(bool Valid, DesignIssue[] Issues, GroupResult[] Groups);
public record PreviewPage(string Id, string Name, int Revision, PreviewRules Config, PreviewTrial Trial,
    string Author, string? Until);
