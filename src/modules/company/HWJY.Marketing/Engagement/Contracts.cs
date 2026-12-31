using System.Text.Json.Serialization;
using HWJY.Marketing.Contracts;

namespace HWJY.Marketing.Engagement;

public sealed record Actor(string Person, long User, string Role, long Org, string Subject);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Command(string Op, string Id = "", string Value = "", int Version = 0,
    int Units = 0, int Rate = 0, string Name = "", string Start = "", string End = "",
    int Limit = 1, int Miss = 0, string Period = "campaign", string Level = "base", string Store = "store-a", int Bonus = 0, int Budget = 1500000);
public sealed record Reply(string Code, string Id = "", int Version = 0, string Detail = "");
public sealed record BindingProof(string App, string VerifiedSubject, string Person);
public sealed record ScanFact(TraceNode Node, string Owner, string Product, string Batch, string Region,
    string Channel, string Pack, string Order, string Evidence, string Status);
public sealed record Trade(string SourceId, string Dealer, string Kind, int Quantity, long Cents,
    string Region, int Tier, bool Approved, bool Returned);
public interface IEvidence
{
    BindingProof? Verify(Actor actor, string ticket);
    ScanFact? Resolve(Actor actor, string receipt);
    Trade? Trade(string source);
    bool Qualified(string person, string criterion);
    bool Available { get; }
    string QueryPayment(string originalId);
}
public sealed class Refusal(string reason) : Exception(reason);
public static class Access
{
    public static bool Can(Actor a,string op) => a is { Org:602, Subject:"0", User:>0 } && a.Person.Length>0 &&
        RoleAllows(a.Role,op);
    internal static bool RoleAllows(string role,string op) =>
        (role,op) switch
        {
            ("member","register" or "bind" or "unbind" or "scan" or "claim" or "freeze" or "mine") => true,
            ("editor","create" or "copy" or "save" or "submit" or "revise" or "trial") => true,
            ("reviewer","approve" or "reject" or "publish" or "pause" or "resume" or "end") => true,
            ("manager","level" or "grade" or "disable" or "enable" or "rule" or "reverse" or "void" or "query" or "settle" or "release") => true,
            ("channel","estimate" or "credit") => true,
            ("dealer","mine" or "freeze") => true,
            ("store","redeem") => true,
            ("manager" or "editor" or "reviewer" or "channel" or "store","desk") => true,
            _ => false
        };
}
