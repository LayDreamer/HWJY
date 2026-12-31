using HWJY.Marketing.CampaignDesign.Rules;

namespace HWJY.Marketing.Engagement;

internal sealed partial class Session
{
    internal Reply Bind(Command c,BindingProof? proof)
    {
        if(proof==null || proof.Person!=actor.Person || (terms==null ? proof.App is not ("mini" or "official" or "legacy") : proof.App!="platform")
            || string.IsNullOrWhiteSpace(proof.VerifiedSubject)) throw new Refusal("ProofRequired");
        var hash=EngagementService.Hash(proof.App+"|"+proof.VerifiedSubject);
        var old=Rows("SELECT member,active FROM mkt02_binding WHERE subject_hash=@p0 FOR UPDATE",
            r=>new {Member=r.GetString(0),Active=r.GetBoolean(1)},hash).SingleOrDefault();
        var self=Self();
        Require(old==null || old.Member==self,"BindingConflict");
        if(c.Op=="register")
        {
            if(self!="") return new("Matched",self);
            self="M"+NewId();
            if(terms==null) Sql("INSERT INTO mkt02_member(id,person,source,registered) VALUES(@p0,@p1,@p2,UTC_TIMESTAMP(6))",self,actor.Person,proof.App);
            else Sql("INSERT INTO mkt02_member(id,person,source,registered,org,subject_id) VALUES(@p0,@p1,@p2,UTC_TIMESTAMP(6),@p3,@p4)",
                self,actor.Person,proof.App,actor.Org,actor.Subject);
        }
        Require(self!="" && (c.Id=="" || c.Id==self),"Denied");
        if(c.Op=="unbind")
        {
            Require(old?.Active==true,"NotBound");
            Sql("UPDATE mkt02_binding SET active=0 WHERE subject_hash=@p0",hash);
            return new("Unbound",self);
        }
        Require(old?.Active!=true,"AlreadyBound");
        if(old!=null) Sql("UPDATE mkt02_binding SET active=1 WHERE subject_hash=@p0",hash);
        else Sql("INSERT INTO mkt02_binding VALUES(@p0,@p1,@p2,1)",hash,self,proof.App);
        return new(c.Op=="register"?"Registered":"Bound",self,0,proof.App);
    }
    internal Reply Policy(Command c)
    {
        var level=c.Op=="level";
        Require(level ? c.Id is "silver" or "gold" && c.Value=="verified" && c.Units==0 && c.Rate==0 :
            c.Id is "sale" or "receipt" or "count" && c.Value=="A-1" && c.Units is >0 and <=10000 &&
            c.Rate is >=0 and <=10000,"InvalidRule");
        Require(DesignRules.Beijing(c.Start,out var at),"InvalidDate");
        var previous=Rows("SELECT version,effective FROM mkt02_policy WHERE kind=@p0 AND code=@p1 ORDER BY version DESC LIMIT 1 FOR UPDATE",
            r=>new {V=r.GetInt32(0),At=r.GetDateTime(1)},c.Op,c.Id).SingleOrDefault();
        Require((previous?.V??0)==c.Version && (previous==null || previous.At<at.UtcDateTime),"Stale");
        Sql("INSERT INTO mkt02_policy VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)",c.Op,c.Id,c.Version+1,at.UtcDateTime,c.Value,c.Units,c.Rate);
        return new("Configured",c.Id,c.Version+1);
    }
    internal Reply Change(Command c,bool qualified)
    {
        var version=0;
        if(c.Op=="grade")
        {
            var v=Scalar("SELECT version FROM mkt02_policy WHERE kind='level' AND code=@p0 AND effective<=UTC_TIMESTAMP() ORDER BY version DESC LIMIT 1 FOR SHARE",c.Value);
            Require(qualified && v!="" && v==c.Version.ToString(),"NotQualified");
            version=c.Version;
            Require(Sql("UPDATE mkt02_member SET grade=@p0 WHERE id=@p1 AND active=1",c.Value,c.Id)==1,"NotFound");
        }
        else Require(Sql("UPDATE mkt02_member SET active=@p0 WHERE id=@p1",c.Op=="enable",c.Id)==1,"NotFound");
        return new("Updated",c.Id,version,c.Op=="grade"?c.Value:c.Op);
    }

    void Post(string owner,string origin,string step,long points,long frozen,long redeemed,long rebate,string basis)
    {
        Sql("INSERT INTO mkt02_wallet(owner) VALUES(@p0) ON DUPLICATE KEY UPDATE owner=owner",owner);
        Sql("INSERT INTO mkt02_ledger VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,UTC_TIMESTAMP(6))",
            origin,step,owner,points,frozen,redeemed,rebate,basis);
        Require(Sql("""
            UPDATE mkt02_wallet SET available=available+@p0,frozen=frozen+@p1,redeemed=redeemed+@p2,rebate=rebate+@p3
            WHERE owner=@p4 AND available+@p0>=0 AND frozen+@p1>=0 AND rebate+@p3>=0
            """,points,frozen,redeemed,rebate,owner)==1,"BalanceReview");
    }
    internal Reply Credit(Command c,Trade? trade)
    {
        if(terms!=null) throw new Refusal("ReturnReview");
        if(trade is not {Approved:true,Region:"A",Tier:1,Quantity:>0,Cents:>=0,Dealer:"D01"} || trade.SourceId!=c.Id)
            throw new Refusal("UpstreamReview");
        if(c.Op=="reverse")
        {
            Require(trade.Returned,"ReturnRequired");
            var entry=Rows("SELECT points,rebate,basis FROM mkt02_ledger WHERE origin=@p0 AND step='credit' AND owner=@p1 FOR UPDATE",
                r=>new {P=r.GetInt64(0),R=r.GetInt64(1),Basis=r.GetString(2)},c.Id,trade.Dealer).SingleOrDefault()??throw new Refusal("MissingOriginal");
            Post(trade.Dealer,c.Id,"reverse",-entry.P,0,0,-entry.R,entry.Basis);
            return new("Reversed",c.Id);
        }
        Require(!trade.Returned,"ReturnReview");
        var rule=Rows("""
            SELECT version,points,bps FROM mkt02_policy WHERE kind='rule' AND code=@p0 AND criterion='A-1'
            AND effective<=UTC_TIMESTAMP() ORDER BY version DESC LIMIT 1 FOR SHARE
            """,r=>new {V=r.GetInt32(0),P=r.GetInt32(1),Rate=r.GetInt32(2)},trade.Kind).SingleOrDefault()??throw new Refusal("NoRule");
        Require(c.Version==rule.V,"Stale");
        var points=checked((long)trade.Quantity*rule.P);
        var rebate=checked(trade.Cents*rule.Rate)/10000;
        var basis=$"{trade.Kind} v{rule.V} · {trade.Quantity}×{rule.P}={points} · {trade.Cents}×{rule.Rate}/10000={rebate}";
        if(c.Op=="credit") Post(trade.Dealer,c.Id,"credit",points,0,0,rebate,basis);
        return new(c.Op=="credit"?"Credited":"Estimate",c.Id,rule.V,basis);
    }
    internal Reply Exchange(Command c,string request)
    {
        if(c.Op=="freeze")
        {
            var owner=actor.Role=="dealer"?"D01":Self();
            Require(owner!="" && c.Units>0 && c.Id==owner,"Denied");
            Post(owner,request,"freeze",-c.Units,c.Units,0,0,"request");
            return new("Frozen",request);
        }
        var row=Rows("SELECT owner,frozen FROM mkt02_ledger WHERE origin=@p0 AND step='freeze' FOR UPDATE",
            r=>new {Owner=r.GetString(0),N=r.GetInt64(1)},c.Id).SingleOrDefault()??throw new Refusal("MissingOriginal");
        var release=c.Op=="release";
        Post(row.Owner,c.Id,"close",release?row.N:0,-row.N,release?0:row.N,0,c.Op);
        return new(release?"Released":"Settled",c.Id);
    }
}
