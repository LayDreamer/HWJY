using System.Text.Json.Serialization;

namespace HWJY.Marketing.Contracts;

// Closed schema. Input never supplies the acting user, organisation, signed balance or historical usage.
// Authorization, availableCents and stackApproval refer solely to synthetic scenarios in the local adapter.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DesignConfig
{
    public string[] Components { get; init; } = [];
    public string Start { get; init; } = "";
    public string End { get; init; } = "";
    public string Identity { get; init; } = "";
    public string Channel { get; init; } = "";
    public string Period { get; init; } = "";
    public int ParticipationLimit { get; init; }
    public int WinLimit { get; init; }
    public int ClaimLimit { get; init; }
    public string ClaimStart { get; init; } = "";
    public string ClaimEnd { get; init; } = "";
    public string RedeemStart { get; init; } = "";
    public string RedeemEnd { get; init; } = "";
    public string RedeemStore { get; init; } = "";
    public bool AllowReuse { get; init; }
    public string Material { get; init; } = "";
    public string MaterialUntil { get; init; } = "";
    public DesignGroup[] Groups { get; init; } = [];
    public DesignPool[] Pools { get; init; } = [];
    public int TargetCount { get; init; }
    public int UnitCents { get; init; }
    public int ChannelCents { get; init; }
    public int FeeBps { get; init; }
    public int RequestedCents { get; init; }
    public int AvailableCents { get; init; }
    public string Account { get; init; } = "";
    public string Merchant { get; init; } = "";
    public string Payer { get; init; } = "";
    public string Authorization { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DesignGroup(string Product, string Batch, string Region, string Roster, bool RequireSale,
    int Priority, string Pool, bool Stack, string StackApproval);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DesignPool(string Key, string Mode, int Rounds, int Slots, int MissCount, int MissValue,
    int SealedSlots, bool ContinueOnExhaust, DesignPrize[] Prizes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DesignPrize(string Kind, int Count, int PriceCents, int Value);

public sealed record Capability(string Key, string Label, bool Enabled, string Reason);
public sealed record DesignIssue(string Field, string Code, string Reason);
public sealed record GroupResult(int Index, string Status, string Reason, string EvidenceRef);
public sealed record TrialResult(bool Valid, DesignIssue[] Issues, BudgetResult Budget, GroupResult[] Groups);
public sealed record BudgetResult(int TargetCount, int TheoreticalCount, int CurrentCount, int GuaranteedCount,
    int PrizeCents, int ChannelCents, int TotalCents, int ExpectedCents, int PolicyCents, int RequestedCents,
    int AvailableCents, int GapCents, int RemainingCents, int PolicyGapCents, int AllocationGapCents,
    int MissCount, int Used)
{
    // Pool result slots include misses. PrizeSlots counts reward quotas only.
    // A missing deduplicated eligibility roster has no numeric value.
    public int PoolSlots { get; init; }
    public int PrizeSlots { get; init; }
    public int? DistinctItems { get; init; }
}

