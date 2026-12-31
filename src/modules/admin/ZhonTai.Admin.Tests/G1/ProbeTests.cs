using System;
using System.IO;
using System.Text.Json;
using HWJY.Collector.Core;
using HWJY.Collector.Nanda;
using Xunit;

namespace ZhonTai.Admin.Tests.G1;

[Trait("P0Gate","Required"), Trait("G1","Unit")]
public class ProbeTests
{
    private readonly ObjectProfile table=new(2,"StockDetail","id","company_id","no_time",["id"],
        new(){["id"]=["int(11)","NO",""]});
    private readonly ApprovedKeys keys=new("nd_flow","flow",12,"sample",new());
    private SourceProfile Profile => new("nd_flow","flow",12,"sample",[table],3,32,10,1,"ConsistentKeyset");
    private static ProbeRow Row=>new(2,Digests.Hash(JsonSerializer.Serialize(new[]{new Column("id","int(11)","NO","","PRI")})),
        32,"Restricted cursor range/PRIMARY max=32 cap=20064 chunks=1");

    [Fact]
    public void ChallengeIsOneUseAndBoundToPeerJobClaimPolicyVersionAndLifetime()
    {
        var key=System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var channel=new ProbeContract(key);
        var r=ProbeContract.Issue(Profile,"nd-10-1",4,keys);
        var req=channel.Receive(channel.Request(r));
        var frame=channel.Reply(req,"12/3/1",[Row]);
        void Denied(ProbeRequest request,SourceProfile profile,string ticket,long now) =>
            Assert.Throws<InvalidDataException>(()=>new ProbeContract(key).Accept(request,ticket,frame,profile,now));
        var now=ProbeContract.Now;
        Denied(r with{TaskKey="nd-10-2"},Profile,"12/3/1",now);
        Denied(r with{Revision=5},Profile,"12/3/1",now);
        Denied(r with{Nonce="wrong"},Profile,"12/3/1",now);
        Denied(r,Profile with{Company=13},"12/3/1",now);
        Denied(r,Profile with{ProfileVersion=4},"12/3/1",now);
        Denied(r,Profile,"12/3/2",now);
        Denied(r,Profile,"12/3/1",now+61);
        Denied(r,Profile,"12/3/1",now-10);
        Assert.Throws<InvalidDataException>(()=>new ProbeContract(new byte[32]).Accept(r,"12/3/1",frame,Profile,now));
        Assert.Single(channel.Accept(r,"12/3/1",frame,Profile,now));
        Assert.Throws<InvalidDataException>(()=>channel.Accept(r,"12/3/1",frame,Profile,now));
    }

    [Fact]
    public void RejectMissingChangedExtraAndOverBudgetObjects()
    {
        var r=ProbeContract.Issue(Profile,"register",1,keys);
        foreach(var rows in new ProbeRow[][]{[],[Row,Row],[Row with{Id=3}],[Row with{Schema="drift"}],
            [Row with{Count=10001}],[Row with{Plan="Disabled"}]})
        {
            var c=new ProbeContract(new byte[32]);
            Assert.Throws<InvalidDataException>(()=>c.Accept(r,"",c.Reply(r,"",rows),Profile,ProbeContract.Now));
        }
    }
}
