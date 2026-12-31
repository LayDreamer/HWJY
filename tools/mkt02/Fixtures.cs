using HWJY.Marketing.Engagement;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

internal sealed class Fixtures : IEvidence
{
    public static readonly ConcurrentDictionary<string,string> Active=new();
    public static readonly Dictionary<string,Actor> Users=new()
    {
        ["alice"]=new("alice",1,"member",602,"0"),["bob"]=new("bob",2,"member",602,"0"),
        ["editor"]=new("alice",3,"editor",602,"0"),["reviewer"]=new("review",4,"reviewer",602,"0"),
        ["manager"]=new("ops",5,"manager",602,"0"),["store"]=new("store-a",6,"store",602,"0"),
        ["dealer"]=new("dealer",7,"dealer",602,"0"),["channel"]=new("channel",8,"channel",602,"0"),
        ["foreign"]=new("foreign",9,"manager",603,"0")
    };
    public bool Available=>true;
    public BindingProof? Verify(Actor actor,string ticket)=>ticket switch
    {
        "mini" or "official" or "legacy"=>new(ticket,"fixture-"+actor.Person,actor.Person),
        "conflict"=>new("mini","fixture-alice",actor.Person),
        _=>null
    };
    public bool Qualified(string person,string criterion)=>criterion is "silver" or "gold";
    public ScanFact? Resolve(Actor actor,string receipt)
    {
        var match=Regex.Match(receipt,@"^(cap|bottle|pending|conflict|other|region)-(\d{1,5})$");
        if(!match.Success)return null;
        var n=int.Parse(match.Groups[2].Value).ToString();
        var kind=match.Groups[1].Value;
        return new(new(receipt,"P-"+n,kind,"R1"),kind=="other"?"someone":actor.Person,"P17","OLD-01",
            kind=="region"?"B":"A","retail","bottle","O-"+n,"R1/M1/confirmed-sale/"+n,
            kind is "pending" or "conflict"?kind:"verified");
    }
    public Trade? Trade(string source)=>source switch
    {
        "S1" or "S2" or "R0" or "R1" or "I1" or "I2"=>new(source,"D01",source[0] switch {'S'=>"sale",'R'=>"receipt",_=>"count"},
            4,25000,"A",1,source!="I2",false),
        "return-R0"=>new("R0","D01","receipt",4,25000,"A",1,true,true),
        "return-S2"=>new("S2","D01","sale",4,25000,"A",1,true,true),
        "return-S1"=>new("S1","D01","sale",4,25000,"A",1,true,false),
        _=>null
    };
    public string QueryPayment(string originalId)=>originalId.EndsWith('f')?"failed":"confirmed";
}
