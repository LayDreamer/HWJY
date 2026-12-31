namespace HWJY.Marketing.Contracts;

public record Party(string Code, string Parent, int Tier, string Name, string Region, string ManagerId,
    bool Enabled, DateOnly Starts, DateOnly Ends, int Revision);
public record PartyInput(string ExpectedOrgId, Party Party);
public record MovementLine(string Line,string TaskId,int Version,string RefOrder,string RefLine,string[] Aliases)
{
    // Optional assertion against the approved snapshot. Never a client conversion rate.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StandardCheck? Standard {get;init;}
}
public record StandardCheck(string Rule,string ProductId,int Bottles);
public record LineTrial(string Rule,string State,int Returned,int Denominator,long PointsNumerator,long RebateNumerator,
    long Used,bool Claimed,bool Residual,int PostedReturns,int ActualDebit=0);
public record OrderDetail(string Order,string Line,string Doc,string Kind,string RefOrder,string RefLine,string TaskId,
    int Version,string Warehouse,string Bin,string Product,string Batch,string Packaging,string UnitRule,string Unit,
    string Party,string Peer,string[] Physical,string Actor,string At,LineTrial? Trial)
{
    public string Dealer {get;init;}="";
    public string Store {get;init;}="";
    public string StandardId {get;init;}="";
    public string Mapping {get;init;}="";
    public string Evidence {get;init;}="";
    public int Available {get;init;}
    public string? ReviewReason {get;init;}
}
public record EligibilityPreview(int EligibleOrders,int EligibleLines,int EligibleBottles,string Mode,int? Estimate,string Status);
public record ChannelQuery(string ExpectedOrgId, string TaskId = "", string Filter = "", int Page = 1, int Size = 20,string? Order = null,string? Bottle = null)
{
    public string Line {get;init;}="";
    public string Product {get;init;}="";
    public string Mode {get;init;}="";
}
public record ScanInput(string ExpectedOrgId, string TaskId, string Source,
    [property:System.Text.Json.Serialization.JsonConverter(typeof(PrivateCode))] string Alias, string Unit)
{
    public override string ToString()=>nameof(ScanInput);
}
public record Recognition(string Mask, string Source, string Product, string Batch, string Rule, string Relation,
    string AsOf, int Bottles, string[] PhysicalRefs);
public record Movement(string ExpectedOrgId, string TaskId, string Doc, string Kind, string Party, string Peer,
    string RefDoc, string[] Aliases, string Evidence, int Version)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Buyer {get; init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MovementLine[]? Lines {get;init;}
}
public record OrderLine(string Org,string Subject,string Dealer,string Store,string Region,string Product,
    string Batch,string Mapping,string UnitRule,string Packaging,string Task,int Version,string Kind,string Doc,
    string Original,string[] Physical,string? Buyer,string Evidence,string StandardId,string Unit);
public record VerifiedOrder(OrderLine Sale,DateTime SoldAt,string Receipt,OrderLine[] Returns,string[] Opened)
{
    public string[] PriorDocuments { get; init; } = [];
    public bool ResalePending => PriorDocuments.Length>0;
}
public record ChannelNote(ScanInput Scan, string Reason, string Evidence)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public VarianceReview? Variance {get;init;}
}
public record VarianceReview(string Action,string Original);
public record ChannelReceipt(string Doc, int Quantity);
public record ChannelEvent(string Doc,string Kind,string Party,string Peer,string RefDoc,int Quantity,
    string TaskId,string ActorId,string Utc,string? Detail);
public record Balance(string Party,string State,string Peer,int Quantity,string Doc);
public record Account(int Stock,int Transit,int Net,int Opened,int Pending);
public record ChannelPage(int Total,Party[] Parties,ChannelEvent[] Events,Balance[] Balances,Account? Posted)
{
    public EligibilityPreview? Preview {get;init;}
    public OrderDetail[]? Lines {get;init;}
    public int LineCount {get;init;}
}
public record StockFact(string OrgId,string SubjectId,string TaskId,string Doc,string Party,int StockDelta,
    int TransitDelta,int NetSale,int Opened,DateTime Happened);
