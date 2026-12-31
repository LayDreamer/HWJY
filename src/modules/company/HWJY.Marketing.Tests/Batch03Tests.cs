using AdoptionFact=HWJY.Data.Contracts.AdoptionFact;
using HWJY.Marketing.Engagement;
using HWJY.Marketing.Stocktake;
using Xunit;

namespace HWJY.Marketing.Tests;

public sealed class Batch03Tests
{
    private static readonly FeedBinding Scope=new("T","O","S2","71","717","P17","00017");

    private sealed class Feed(int total) : IProductPages
    {
        internal readonly Dictionary<int,Decision> Journal=[];
        internal Publication V=new(Scope.Key(9001),"17","A",total);
        internal bool Disconnect;
        internal bool Revoked;
        internal string UnitVersion="U1";

        public Progress Status(FeedId key)=>new(V,V.Total,Journal.Count,true);
        public ProductPage Read(Publication version,int after)
        {
            var rows=Enumerable.Range(after+1,Math.Min(200,V.Total-after)).Select(n=>
                new ProductRow(n,"Product",Revoked?"Pending":"Ready",new AdoptionFact("T","O","S2","71","717",
                    "key-"+n,n.ToString(),"9001",V.Revision,"G1-9001","00017","P17","M1",UnitVersion,"瓶",12,
                    Revoked?"Revoked":null,V.Digest))).ToArray();
            return new(V,after,after+rows.Length,rows,"Proof"+after);
        }
        public int Confirm(ProductPage page,Decision[] decisions)
        {
            foreach(var d in decisions)
                if(!Journal.TryAdd(d.Sequence,d)) Assert.Equal(Journal[d.Sequence],d);
            if(Disconnect) throw new IOException("ack lost");
            return page.Next;
        }
        public Decision[] Results(Publication version,int after)=>Journal.Values.Where(x=>x.Sequence>after).Take(200).ToArray();
    }

    [Theory]
    [InlineData(199,1)]
    [InlineData(200,1)]
    [InlineData(201,2)]
    [InlineData(10001,51)]
    public void PagedReconciliationAndLostResponse(int count,int pages)
    {
        var feed=new Feed(count);
        Dictionary<int,AdoptionFact> history=[];
        void Commit(ProductPage p,Decision[] d)
        {
            foreach(var row in p.Items)
                if(!history.TryAdd(row.Sequence,row.Fact)) Assert.Equal(history[row.Sequence],row.Fact);
            Assert.All(d,x=>Assert.Equal("Adopted",x.DecisionCode));
        }
        ProductPage Page(int offset)=>BatchAdoption.Consume(feed,Scope,9001,offset,"17","A",Commit);
        feed.Disconnect=true;
        Assert.Throws<IOException>(()=>Page(0));
        feed.Disconnect=false;
        int next=0,n=0;
        while(next<count)
        {
            next=Page(next).Next;
            n++;
        }
        Assert.Equal(pages,n);
        Assert.Equal(count,history.Count);
        Assert.Equal(count,feed.Journal.Count);
        Assert.Equal(count,Page((pages-1)*200).Next);
        Assert.Equal(count,history.Count);
    }

    [Fact]
    public void NewRevisionCannotContinuePriorPageOrOverwriteHistoricalUnit()
    {
        var feed=new Feed(201);
        var prior=BatchAdoption.Consume(feed,Scope,9001,0,null,null,(_,_)=>{});
        feed.V=feed.V with {Revision="18",Digest="B"};
        feed.UnitVersion="U2";
        Assert.Throws<Refusal>(()=>BatchAdoption.Consume(feed,Scope,9001,200,"17","A",(_,_)=>{}));
        Assert.Equal("U1",prior.Items[0].Fact.UnitVersion);
        Assert.Equal("U2",feed.Read(feed.V,0).Items[0].Fact.UnitVersion);
        feed.Revoked=true;
        Assert.All(BatchAdoption.Evaluate(Scope,feed.Read(feed.V,0)),d=>Assert.Equal("Pending",d.DecisionCode));
    }

    [Fact]
    public void WrongBindingOrMissingUnitsCannotAdopt()
    {
        var feed=new Feed(1);
        var page=feed.Read(feed.V,0);
        var row=page.Items.Single();
        Assert.Throws<Refusal>(()=>BatchAdoption.Evaluate(Scope,page with {Next=2}));
        Assert.Throws<Refusal>(()=>BatchAdoption.Evaluate(Scope with {Org="X"},page));
        foreach(var bad in new[]{row.Fact with {Mapping=null},row.Fact with {UnitVersion=null},
            row.Fact with {Quantity=1.5m},row.Fact with {Standard="foreign"}})
            Assert.Equal("Rejected",BatchAdoption.Evaluate(Scope,page with {Items=[row with {Fact=bad}]}).Single().DecisionCode);
    }

    [Fact]
    public void SameOrderAcrossStoresSubjectsAndBatchesIsNotALineIdentity()
    {
        string Doc(long org,long subject,string line)=>ChannelStore.LineDoc(org,subject,"SALE",line);
        Assert.Equal(Doc(1,1,"A"),Doc(1,1,"A"));
        Assert.Equal(4,new[]{Doc(1,1,"A"),Doc(1,2,"A"),Doc(2,1,"A"),Doc(1,1,"B")}.Distinct().Count());
        var plan=new Plan("first","channel1","2026-09","V1","W01","B01","00017","OLD-01","2026-09-30T15:59:59Z","TEST-REF-01");
        string Bottle(Plan p,string subject)=>SampleCatalog.Recognize(p,StockRules.Freeze(p,subject,"1"),
            new("code",1,"瓶","BOT-01"),1,"code").Single();
        Assert.Equal(4,new[]{Bottle(plan,"1"),Bottle(plan,"2"),Bottle(plan with {ProductCode="00018"},"1"),
            Bottle(plan with {BatchId="NEW-01"},"1")}.Distinct().Count());
    }

    [Fact]
    public void RefusalMustRemainInTransitUntilBack()
    {
        Assert.True(ChannelStore.Follows("back","refuse"));
        Assert.False(ChannelStore.Follows("receive","refuse"));
        Assert.False(ChannelStore.Follows("return","receive"));
        Assert.False(ChannelStore.Follows("back","ship"));
        var noCredit=ChannelStore.Deltas("refuse",["a","b"]);
        Assert.Equal((0,0),(noCredit.Stock,noCredit.Transit));
        var back=ChannelStore.Deltas("back",["a","b"]);
        Assert.Equal((2,-2),(back.Stock,back.Transit));
    }
}