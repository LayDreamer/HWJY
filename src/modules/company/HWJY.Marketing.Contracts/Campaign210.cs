using System.Text.Json.Serialization;

namespace HWJY.Marketing.Contracts;

public record MobilePage(string Title, string Intro, string Rules, string Button, string Reward,
    string Material, string[] Tips, string Component = "mobile.210.1");
public record Incentive(int Dealer, int Shop, int Extra, bool Reverse, int Amount, string Tier,
    string Condition, string Range, string Payer, int Budget, string Product);
public record Offer(string Type, string Terms, string Stores, int Days, string Exchange);
public record Selection(string Product, string Name, string Spec, string Unit, string UnitId, int Revision,
    string Batch, int Quantity);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record CampaignPlan(string Name, string Play, string Intro, string Owner, string Start, string End,
    string Region, int Shops, int Target, int Wins, Selection? Item, string Participant, string Grade,
    string Dealer, string Shop, int ParticipationLimit, int WinLimit, int ClaimLimit, string Period,
    bool Legacy, string History, string Pending, string Abnormal, DesignPrize[] Prizes, int Miss,
    int Cap, int Budget, Offer Offer, Incentive Channel, MobilePage Page);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record CampaignRequest(string Org = "", string Op = "", string Id = "", int Stamp = 0,
    string Code = "", string Template = "", int TemplateRev = 0, CampaignPlan? Plan = null,
    string Reason = "", string Scenario = "", string Product = "", string Ticket = "", string Member = "",
    string Fact = "", string Kind = "", string Search = "", string State = "", int Page = 1,
    int Size = 20, string From = "", string Until = "", string Region = "");
public record Projection(int Slots, int Awards, int Unit, int Maximum, int Balance, int Channel,
    int Reverse, int Gap, int? Available, DesignIssue[] Issues);
public record CampaignCard(string Id, string Code, string Kind, int Rev, int Stamp, string Phase,
    string Owner, string Reviewer, string Publisher, string Template, int TemplateRev, CampaignPlan Plan,
    string Updated, string TemplateName, int Uses, string LastUse);
public record CampaignFact(string Fact, string Id, string Code, string Name, int Revision, string Product,
    string Spec, string Batch, string Source, string Physical, string Dealer, string Shop, string Member,
    string Time, string Entry, string Prize, int Cents, int Quantity, bool Claimed, bool Redeemed,
    bool Paid, string Exception, bool Opened = true, bool Participated = true);
public record CampaignResult(string Id, int Stamp, int Rev, string Phase, string Decision,
    Projection? Cost = null, string Fact = "", string Trace = "");
public record CampaignTotals(int Participants, int Awards, int Claims, int Redeemed, int Paid, int Occupied,
    int Disbursed, int Remaining, int Balance, int Exceptions);
public record CampaignRow(CampaignCard Card, CampaignTotals Totals);
public record TrialMember(string Id, string Grade);
public record Allocation(string Product, string Batch, string Region, string Dealer, string Shop, int Available, int WithLegacy)
{
    public int Capacity(bool legacy) => legacy ? WithLegacy : Available;
}
public record OpsScope(string Org, string Actor, string[] Actions, Allocation[] Batches, TrialMember[] Members, string[] Scenarios);
public record CampaignList(int Total, CampaignRow[] Rows, Dictionary<string,int> Counts);
public record OpeningList(int Total, CampaignFact[] Rows);
public record CampaignEvent(string Actor, string Time, string Op, string Before, string After, string Reason,
    int Revision, CampaignResult Receipt);
public record CampaignDetail(CampaignRow Row, CampaignEvent[] Events, CampaignPlan[] Versions, string[] References);
