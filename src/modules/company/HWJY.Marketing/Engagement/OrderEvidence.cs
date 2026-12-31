using HWJY.Marketing.Contracts;
using MySqlConnector;

namespace HWJY.Marketing.Engagement;

// Every database is pinned to one scope. No client-supplied role or product crosswalk.
public sealed record OrderTerms(string Uuid,long Org,string Subject,string Dealer,string Shop,string Region,
    string Product,string Batch,string Mapping,string Packaging,string UnitRule,string StandardId,string Binding)
{
    public string AreaKey=>EngagementService.Hash(Region)[..24];
    public bool Matches(DesignGroup group)=>group.Product==Product && group.Batch==Batch &&
        group.Region==AreaKey && group.Roster==Binding;
    public bool Accepts(OrderLine line)=>line.Org==Org.ToString() && line.Subject==Subject &&
        line.Dealer==Dealer && line.Store==Shop && line.Region==Region && line.Product==Product &&
        line.Batch==Batch && line.Mapping==Mapping && line.Mapping!="" && line.Packaging==Packaging &&
        line.UnitRule==UnitRule && line.StandardId==StandardId && line.Unit=="瓶" && line.Version>0 &&
        line.Evidence!="" && line.Task!="" && line.Physical.Length>0 &&
        line.Physical.Distinct().Count()==line.Physical.Length && line.Physical.All(x=>x.Length==64);
}

internal sealed class OrderEvidence(OrderTerms terms, Actor principal,VerifiedOrder? order,string? physical) : IEvidence
{
    internal OrderTerms Terms=>terms;
    internal string? Physical=>physical;
    internal bool Allows(Actor actor,string op)=>principal==actor && actor.User>0 && actor.Subject==terms.Subject &&
        actor.Org==terms.Org && Access.RoleAllows(actor.Role,op) &&
        op is "desk" or "mine" or "register" or "bind" or "unbind" or "create" or "save" or "copy" or "submit" or "approve" or "reject" or
            "publish" or "scan" or "claim" or "redeem";
    internal void Check(MySqlTransaction tx)
    {
        using var cmd=new MySqlCommand("""
            SELECT COUNT(*) FROM mkt_link_scope WHERE @@server_uuid=@uuid AND DATABASE()='hwjy_i01'
              AND SUBSTRING_INDEX(CURRENT_USER(),'@',1)='link_app' AND binding=@binding
              AND org=@org AND subject_id=@subject AND enabled=1
              AND product=@product AND batch=@batch AND mapping=@mapping AND standard_id=@standard
              AND dealer=@dealer AND shop=@shop AND region=@region AND unit_rule=@unit AND packaging=@pack
              AND EXISTS (SELECT 1 FROM mkt_link_grant WHERE user_id=@user AND role_name=@role
                AND enabled=1 AND expires>UTC_TIMESTAMP(6) FOR SHARE) FOR SHARE
            """,tx.Connection,tx);
        cmd.Parameters.AddWithValue("@uuid",terms.Uuid);
        cmd.Parameters.AddWithValue("@binding",terms.Binding);
        cmd.Parameters.AddWithValue("@org",terms.Org);
        cmd.Parameters.AddWithValue("@subject",terms.Subject);
        cmd.Parameters.AddWithValue("@product",terms.Product);
        cmd.Parameters.AddWithValue("@batch",terms.Batch);
        cmd.Parameters.AddWithValue("@mapping",terms.Mapping);
        cmd.Parameters.AddWithValue("@standard",terms.StandardId);
        cmd.Parameters.AddWithValue("@dealer",terms.Dealer);
        cmd.Parameters.AddWithValue("@shop",terms.Shop);
        cmd.Parameters.AddWithValue("@region",terms.Region);
        cmd.Parameters.AddWithValue("@unit",terms.UnitRule);
        cmd.Parameters.AddWithValue("@pack",terms.Packaging);
        cmd.Parameters.AddWithValue("@user",principal.User);
        cmd.Parameters.AddWithValue("@role",principal.Role);
        if(Convert.ToInt32(cmd.ExecuteScalar())!=1) throw new Refusal("Unbound");
    }
    public BindingProof? Verify(Actor actor,string ticket)=>Allows(actor,"bind") && ticket=="" ?
        new("platform",actor.Person,actor.Person) : null;
    public ScanFact? Resolve(Actor actor,string receipt)
    {
        if(!Allows(actor,"scan") || order==null || order.ResalePending || physical==null) return null;
        var line=order.Sale;
        if(!terms.Accepts(line) || receipt!=line.Doc || line.Buyer!=actor.Person || !line.Physical.Contains(physical) ||
           order.Returns.Any(r=>r.Physical.Contains(physical)) || order.Opened.Contains(physical)) return null;
        return new(new(physical,physical,"瓶",line.Evidence),actor.Person,line.Product,line.Batch,
            terms.AreaKey,"retail","bottle",line.Doc,line.Evidence,"verified");
    }
    public Trade? Trade(string source)=>null;
    public bool Qualified(string person,string criterion)=>false;
    public bool Available=>true;
    public string QueryPayment(string originalId)=>throw new Refusal("Disabled");
}

public sealed record TrialBalance(int Sold,int Returned,int Remaining,long OriginalPoints,long OriginalRebate,
    long PointsNumerator,long RebateNumerator,int Denominator,long Used,string Rule,string State);
public static class ReturnReview
{
    // Preserve rational amounts. No rounding, allocation of residuals, negative balances or actual debit.
    public static TrialBalance Calculate(OrderTerms terms,VerifiedOrder order,long points,long rebate,long used,string rule)
    {
        var sale=order.Sale;
        if(!terms.Accepts(sale) || sale.Kind!="sale" || sale.Original!=(order.PriorDocuments.FirstOrDefault()??order.Receipt) || order.Receipt=="" ||
            points<0 || rebate<0 || used<0 || used>points || string.IsNullOrWhiteSpace(rule))
            throw new Refusal("MissingOriginal");
        var sold=sale.Physical.ToHashSet();
        var returned=new HashSet<string>();
        var docs=new Dictionary<string,OrderLine>();
        foreach(var row in order.Returns)
        {
            if(row.Doc=="" || row.Kind!="return" || row.Original!=sale.Doc || row.Task!=sale.Task ||
                row.Version!=sale.Version || !terms.Accepts(row)) throw new Refusal("OriginalMismatch");
            if(docs.TryGetValue(row.Doc,out var previous))
            {
                if(!previous.Physical.SequenceEqual(row.Physical) || previous.Evidence!=row.Evidence)
                    throw new Refusal("KeyConflict");
                continue;
            }
            docs.Add(row.Doc,row);
            if(row.Physical.Any(p=>!sold.Contains(p) || !returned.Add(p) || order.Opened.Contains(p)))
                throw new Refusal("ExcessReturn");
        }
        int n=sold.Count,k=returned.Count;
        return new(n,k,n-k,points,rebate,checked(points*k),checked(rebate*k),n,used,rule,
            order.ResalePending?"ResaleReview":k==0?"Observed":checked((points-used)*n)<checked(points*k)?"BalanceReview":"FrozenReview");
    }
    public static int Eligibility(VerifiedOrder order,bool byOrder)
    {
        if(order.ResalePending) return 0;
        int available=order.Sale.Physical.Except(order.Opened).Except(order.Returns.SelectMany(r=>r.Physical)).Count();
        return byOrder?Math.Min(1,available):available;
    }
}
